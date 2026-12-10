using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// DTO del Cuadro de asignación, la Hoja de Tareas y el tablero de Especialistas.
// Son también el contenido de los cortes: un corte guarda la "base" y el tablero se arma igual.
// =====================================================================================

public record FilaAsignacion(
    string IdAsignacion, string IdPersona, string Especialista, string Proyecto, string? IdCliente, string TipoTrabajo,
    string CodigoTrabajo, string? TituloTrabajo, string Detalle, string? IdOrigen, string Frente, string LiderResponsable, string? Rol,
    decimal HhEstimada, DateOnly FInicioPlan, DateOnly FCierrePlan, bool Aprobada, string? AprobadaPor,
    DateOnly? FInicioReal, DateOnly? FCierreEstimada, DateOnly? FCierreReal, string Estado, string? MotivoReprogramacion,
    DateOnly FechaUltimaActualizacion,
    decimal HhConsumidas, decimal Saldo, decimal? PctConsumido, int? DiasDesvio, string Situacion, string Alertas, bool Abierta);

public record FilaRegistro(
    long Id, string IdHt, DateOnly Fecha, string IdPersona, string Especialista, string Proyecto, string CodigoTrabajo,
    string Detalle, decimal Horas, string? Comentarios, string TipoRegistro, bool Planificada, string? IdCliente,
    bool HorasValidas, string Naturaleza, string Categoria, decimal HorasDelDia, string Alertas, string Fuente,
    bool Anulado, string? MotivoAnulacion, string? MotivoCorreccion);

public record CargaSemana(DateOnly Semana, decimal HorasNetas, decimal HorasAsignables, decimal HhPendientes, decimal? PctCarga,
    decimal HorasRegistradas, decimal? Utilizacion, string Situacion);

public record FilaEspecialista(
    string IdPersona, string Especialista, string? Rol, string Frente, decimal CapacidadAsignable,
    int DiasHabilesTranscurridos, int DiasConRegistro, decimal? PctRegistro, decimal HorasRegistradas,
    decimal HorasPlanificadas, decimal HorasNoPlanificadas, decimal HorasTickets, decimal HorasAdministrativas,
    decimal HorasDisponiblesTranscurridas, decimal? Utilizacion, int AsignacionesAbiertas, int AsignacionesEnAlerta,
    decimal HhEstimadasAbiertas, decimal HhConsumidasAbiertas, int RegistrosNoValidos, string SituacionRegistro,
    decimal ExcesoMensual, int DiasSobreJornada, decimal HorasAsignablesMes, decimal? ProyeccionMes,
    Dictionary<string, decimal> HorasPorDia, Dictionary<string, decimal> HorasPorGrupo, List<CargaSemana> Carga);

/// <summary>Datos "crudos" del tablero de Especialistas en una fecha: es lo que guarda un corte (RF-COR-05).</summary>
public record BaseEspecialistas(
    DateOnly Mes, DateOnly Hoy, int DiasHabilesMes, int DiasHabilesTranscurridos, List<DateOnly> DiasHabiles,
    List<DateOnly> Semanas, decimal HorasMes, decimal Jornada, decimal MetaRegistro, decimal UmbralCalidad,
    List<FilaEspecialista> Filas, List<FilaAsignacion> Asignaciones, List<FilaRegistro> Registros,
    int CamposEvaluados, int CamposCompletos);

public record Indicador(string Id, string Nombre, string Valor, string Semaforo, string? Detalle, string? Enlace);

public record TableroEspecialistas(
    string Fuente, long? IdCorte, DateTime? FechaCorteUtc, string? TipoCorte, BaseEspecialistas Base,
    List<Indicador> Indicadores, decimal? IndiceCalidad, string Titular);

/// <summary>
/// Cálculos del MOD-03 (Cuadro de asignación), MOD-04 (Hoja de Tareas) y del tablero de Especialistas (RF-TAB-07),
/// con las mismas fórmulas de la plantilla v3.1 (ASG_Asignaciones, HT_Tareas, CAR_Carga, TAB_Especialistas).
/// </summary>
public class ServicioEspecialistas
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    public ServicioEspecialistas(AppDbContext db) => _db = db;

    /// <summary>Todo lo necesario para calcular, leído una sola vez.</summary>
    public sealed class Datos
    {
        public required DateOnly Hoy { get; init; }
        public required Config Cfg { get; init; }
        public required Calendario Cal { get; init; }
        public required Dictionary<string, Persona> Personas { get; init; }
        public required Dictionary<string, Trabajo> Trabajos { get; init; }
        public required Dictionary<string, Servicio> Servicios { get; init; }
        public required HashSet<string> CodigosAdm { get; init; }
        public required List<Asignacion> Asignaciones { get; init; }
        public required List<RegistroTarea> Registros { get; init; }
        public required List<AusenciaSemanal> Ausencias { get; init; }

        private Dictionary<(string, string), decimal>? _consumidas;
        private HashSet<(string, string)>? _planificadas;
        private Dictionary<(string, DateOnly), decimal>? _horasDia;

        public decimal Consumidas(string persona, string codigo)
        {
            _consumidas ??= Registros.Where(r => !r.Anulado).GroupBy(r => (r.IdPersona, r.CodigoTrabajo.ToUpperInvariant()))
                .ToDictionary(g => g.Key, g => g.Sum(r => r.Horas));
            return _consumidas.TryGetValue((persona, codigo.ToUpperInvariant()), out var h) ? h : 0;
        }

        /// <summary>RN-09: la tarea es planificada si su código está en el Cuadro de asignación del especialista.</summary>
        public bool Planificada(string persona, string codigo)
        {
            _planificadas ??= Asignaciones.Select(a => (a.IdPersona, a.CodigoTrabajo.ToUpperInvariant())).ToHashSet();
            return _planificadas.Contains((persona, codigo.ToUpperInvariant()));
        }

        public decimal HorasDelDia(string persona, DateOnly fecha)
        {
            _horasDia ??= Registros.Where(r => !r.Anulado).GroupBy(r => (r.IdPersona, r.Fecha)).ToDictionary(g => g.Key, g => g.Sum(r => r.Horas));
            return _horasDia.TryGetValue((persona, fecha), out var h) ? h : 0;
        }
    }

    public async Task<Datos> CargarAsync(DateOnly? hoy = null, CancellationToken ct = default) => new Datos
    {
        Hoy = hoy ?? Reloj.Hoy(),
        Cfg = await Config.CargarAsync(_db, ct),
        Cal = new Calendario(await _db.Feriados.AsNoTracking().Select(f => f.Fecha).ToListAsync(ct)),
        Personas = await _db.Personas.AsNoTracking().ToDictionaryAsync(p => p.IdPersona, ct),
        Trabajos = (await _db.Trabajos.AsNoTracking().ToListAsync(ct)).ToDictionary(t => t.Codigo.ToUpperInvariant()),
        Servicios = await _db.Servicios.AsNoTracking().ToDictionaryAsync(s => s.Nombre, ct),
        CodigosAdm = (await _db.Catalogos.AsNoTracking().Where(c => c.Catalogo == "Actividad administrativa (ADM-)")
            .Select(c => c.Valor).ToListAsync(ct)).Select(v => v.ToUpperInvariant()).ToHashSet(),
        Asignaciones = await _db.Asignaciones.AsNoTracking().OrderBy(a => a.IdAsignacion).ToListAsync(ct),
        Registros = await _db.HojaTareas.AsNoTracking().OrderBy(r => r.Fecha).ThenBy(r => r.Id).ToListAsync(ct),
        Ausencias = await _db.Ausencias.AsNoTracking().ToListAsync(ct)
    };

    // ------------------------------------------------------------------ Cuadro de asignación

    public static FilaAsignacion Fila(Asignacion a, Datos d)
    {
        var c = Reglas.Calcular(a, d.Consumidas(a.IdPersona, a.CodigoTrabajo), d.Hoy, d.Cal, d.Cfg);
        d.Personas.TryGetValue(a.IdPersona, out var p);
        d.Servicios.TryGetValue(a.Proyecto, out var s);
        d.Trabajos.TryGetValue(a.CodigoTrabajo.ToUpperInvariant(), out var t);
        return new FilaAsignacion(a.IdAsignacion, a.IdPersona, p?.Nombre ?? "No existe", a.Proyecto, s?.IdCliente, a.TipoTrabajo,
            a.CodigoTrabajo, t?.Titulo, a.Detalle, a.IdOrigen, a.Frente, a.LiderResponsable, a.Rol, a.HhEstimada, a.FInicioPlan,
            a.FCierrePlan, a.Aprobada, a.AprobadaPor, a.FInicioReal, a.FCierreEstimada, a.FCierreReal, a.Estado,
            a.MotivoReprogramacion, a.FechaUltimaActualizacion, c.HhConsumidas, c.Saldo, c.PctConsumido, c.DiasDesvio,
            c.Situacion, c.Alertas, c.Abierta);
    }

    // ------------------------------------------------------------------ Hoja de Tareas

    public static FilaRegistro Fila(RegistroTarea r, Datos d)
    {
        d.Personas.TryGetValue(r.IdPersona, out var p);
        d.Servicios.TryGetValue(r.Proyecto, out var s);
        var codigo = r.CodigoTrabajo.ToUpperInvariant();
        d.Trabajos.TryGetValue(codigo, out var t);
        var tipo = Reglas.TipoRegistro(codigo);
        var validas = d.Cfg.HorasValidas(r.Horas);
        var delDia = d.HorasDelDia(r.IdPersona, r.Fecha);

        var alertas = new List<string>();
        if (!r.Anulado)
        {
            if (!validas) alertas.Add("Horas no válidas.");
            if (tipo is "Ticket" or "Actividad de proyecto" or "Ítem" or "Requerimiento" && t is null) alertas.Add("Código no encontrado en el registro de trabajos.");
            if (s is null) alertas.Add("Proyecto no registrado en el maestro de servicios.");
            if (tipo == "Sin código (usar ADM-)") alertas.Add("Sin código: usar un código ADM-.");
            if (tipo == "Otro código") alertas.Add("Código con prefijo no reconocido.");
            if (tipo == "Actividad administrativa" && d.CodigosAdm.Count > 0 && !d.CodigosAdm.Contains(codigo)) alertas.Add("Código ADM- no existe en el catálogo.");
            if (delDia > d.Cfg.Jornada) alertas.Add($"Día con más de {d.Cfg.Jornada.ToString("0.##", Es)} h.");
        }

        return new FilaRegistro(r.Id, Reglas.IdHt(r.Id), r.Fecha, r.IdPersona, p?.Nombre ?? "No existe", r.Proyecto, r.CodigoTrabajo,
            r.Detalle, r.Horas, r.Comentarios, tipo, d.Planificada(r.IdPersona, codigo), s?.IdCliente, validas,
            Reglas.Naturaleza(codigo), Reglas.Categoria(codigo, t), delDia, string.Join(" ", alertas), r.Fuente,
            r.Anulado, r.MotivoAnulacion, r.MotivoCorreccion);
    }

    // ------------------------------------------------------------------ Carga (RF-ASG-07, RN-13)

    public static List<CargaSemana> Carga(Persona p, Datos d, IReadOnlyList<DateOnly> semanas,
        IReadOnlyList<(Asignacion a, AsignacionCalc c)> abiertas)
    {
        var lista = new List<CargaSemana>();
        var capacidad = p.CapacidadAsignable == 0 ? 1 : p.CapacidadAsignable;
        foreach (var lunes in semanas)
        {
            var ausencia = d.Ausencias.Where(x => x.IdPersona == p.IdPersona && x.Semana == lunes).Sum(x => x.HorasAusencia);
            var netas = (p.HorasSemanales == 0 ? d.Cfg.HorasSemanaEstandar : p.HorasSemanales) - ausencia;
            var asignables = netas * capacidad;
            var pendientes = abiertas.Where(x => x.a.IdPersona == p.IdPersona).Sum(x => Reglas.HorasEnSemana(x.c, lunes));
            decimal? pct = asignables == 0 ? null : pendientes / asignables;
            var registradas = d.Registros.Where(r => !r.Anulado && r.IdPersona == p.IdPersona && Calendario.Lunes(r.Fecha) == lunes).Sum(r => r.Horas);
            decimal? util = netas == 0 ? null : registradas / netas;
            lista.Add(new CargaSemana(lunes, R(netas), R(asignables), R(pendientes), pct, registradas, util, Reglas.SituacionCarga(pct, d.Cfg)));
        }
        return lista;
    }

    public static List<DateOnly> SemanasDesde(DateOnly hoy, int n) =>
        Enumerable.Range(0, n).Select(i => Calendario.Lunes(hoy).AddDays(7 * i)).ToList();

    // ------------------------------------------------------------------ Tablero de Especialistas (RF-TAB-07)

    public BaseEspecialistas ArmarBase(Datos d, DateOnly mes)
    {
        mes = Calendario.PrimerDia(mes);
        var fin = Calendario.UltimoDia(mes);
        var hasta = d.Hoy < fin ? d.Hoy : fin;
        var diasMes = d.Cal.DiasHabiles(mes, fin);
        var transcurridos = mes > d.Hoy ? 0 : d.Cal.DiasHabiles(mes, hasta);
        var semanas = SemanasDesde(d.Hoy, d.Cfg.SemanasCarga);

        var calc = d.Asignaciones.Select(a => (a, c: Reglas.Calcular(a, d.Consumidas(a.IdPersona, a.CodigoTrabajo), d.Hoy, d.Cal, d.Cfg))).ToList();
        var abiertas = calc.Where(x => x.c.Abierta).ToList();
        var delMes = d.Registros.Where(r => !r.Anulado && r.Fecha >= mes && r.Fecha <= fin).ToList();

        var filas = new List<FilaEspecialista>();
        foreach (var p in d.Personas.Values.Where(per => per.RegistraHojaTareas && (per.Activo || delMes.Any(r => r.IdPersona == per.IdPersona)))
                     .OrderBy(p => p.IdPersona))
        {
            var regs = delMes.Where(r => r.IdPersona == p.IdPersona).ToList();
            var horas = regs.Sum(r => r.Horas);
            var plan = regs.Where(r => d.Planificada(p.IdPersona, r.CodigoTrabajo)).Sum(r => r.Horas);
            var porDia = regs.GroupBy(r => r.Fecha).ToDictionary(g => g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), g => g.Sum(r => r.Horas));
            var diasCon = porDia.Count;
            var grupos = regs.GroupBy(r => Reglas.GrupoHoras(r.CodigoTrabajo, d.Planificada(p.IdPersona, r.CodigoTrabajo)))
                .ToDictionary(g => g.Key, g => g.Sum(r => r.Horas));
            var suyas = calc.Where(x => x.a.IdPersona == p.IdPersona).ToList();
            var abiertasP = suyas.Where(x => x.c.Abierta).ToList();
            var capacidad = p.CapacidadAsignable == 0 ? 1 : p.CapacidadAsignable;
            decimal? pctReg = transcurridos == 0 ? null : Math.Min(1, (decimal)diasCon / transcurridos);
            var disponibles = d.Cfg.HorasMes * transcurridos / Math.Max(1, diasMes);

            filas.Add(new FilaEspecialista(
                p.IdPersona, p.Nombre, p.Especialidad ?? p.Cargo, p.Frente, p.CapacidadAsignable,
                transcurridos, diasCon, pctReg, horas, plan, horas - plan,
                regs.Where(r => Reglas.TipoRegistro(r.CodigoTrabajo) == "Ticket").Sum(r => r.Horas),
                regs.Where(r => Reglas.Naturaleza(r.CodigoTrabajo) == "Administrativa").Sum(r => r.Horas),
                R(disponibles), disponibles == 0 ? null : horas / disponibles,
                abiertasP.Count, suyas.Count(x => Reglas.EnAlerta(x.c.Situacion)),
                abiertasP.Sum(x => x.a.HhEstimada), abiertasP.Sum(x => x.c.HhConsumidas),
                regs.Count(r => !d.Cfg.HorasValidas(r.Horas)), Reglas.SituacionRegistro(pctReg, d.Cfg),
                Math.Max(0, horas - d.Cfg.HorasMes), porDia.Count(x => x.Value > d.Cfg.Jornada),
                d.Cfg.HorasMes * capacidad, transcurridos == 0 ? null : R(horas / transcurridos * diasMes),
                porDia, grupos, Carga(p, d, semanas, abiertas)));
        }

        // Índice de calidad del dato (RN-19): campos obligatorios completos según el estado de cada registro
        int evaluados = 0, completos = 0;
        void Campo(bool ok) { evaluados++; if (ok) completos++; }
        foreach (var r in delMes)
        {
            Campo(d.Cfg.HorasValidas(r.Horas));
            var tipo = Reglas.TipoRegistro(r.CodigoTrabajo);
            Campo(tipo == "Actividad administrativa" ? d.CodigosAdm.Count == 0 || d.CodigosAdm.Contains(r.CodigoTrabajo.ToUpperInvariant())
                : d.Trabajos.ContainsKey(r.CodigoTrabajo.ToUpperInvariant()));
            Campo(d.Servicios.ContainsKey(r.Proyecto));
            Campo(r.Detalle.Trim().Length > 0);
        }
        foreach (var (a, c) in abiertas)
        {
            Campo(a.Estado != "En proceso" || a.FInicioReal is not null);
            Campo(a.FCierreEstimada is not { } fe || fe <= a.FCierrePlan || !string.IsNullOrWhiteSpace(a.MotivoReprogramacion));
            Campo(d.Hoy.DayNumber - a.FechaUltimaActualizacion.DayNumber <= d.Cfg.DiasSinActualizar);
        }
        foreach (var (a, _) in calc.Where(x => a_Terminada(x.a)))
            Campo(a.FCierreReal is not null);

        var personasEnFilas = filas.Select(f => f.IdPersona).ToHashSet();
        return new BaseEspecialistas(mes, d.Hoy, diasMes, transcurridos, d.Cal.Habiles(mes, fin).ToList(), semanas,
            d.Cfg.HorasMes, d.Cfg.Jornada, d.Cfg.MetaRegistro, d.Cfg.Num("umbral_calidad_dato", 0.9m), filas,
            calc.Select(x => Fila(x.a, d)).ToList(),
            d.Registros.Where(r => r.Fecha >= mes && r.Fecha <= fin && personasEnFilas.Contains(r.IdPersona)).Select(r => Fila(r, d)).ToList(),
            evaluados, completos);

        static bool a_Terminada(Asignacion a) => a.Estado == "Terminado";
    }

    /// <summary>Filtra la base a lo que el usuario puede ver y calcula los indicadores del nivel 1.</summary>
    public static TableroEspecialistas Armar(BaseEspecialistas b, Func<string, string?, bool> vePersona, string fuente,
        long? idCorte = null, DateTime? fechaCorte = null, string? tipoCorte = null, string? frente = null, string? persona = null)
    {
        bool Incluir(string id, string? fr) => vePersona(id, fr) && (frente is null || fr == frente) && (persona is null || id == persona);
        var filas = b.Filas.Where(f => Incluir(f.IdPersona, f.Frente)).ToList();
        var ids = filas.Select(f => f.IdPersona).ToHashSet();
        var asig = b.Asignaciones.Where(a => ids.Contains(a.IdPersona)).ToList();
        var regs = b.Registros.Where(r => ids.Contains(r.IdPersona)).ToList();
        var fb = b with { Filas = filas, Asignaciones = asig, Registros = regs };

        var n = filas.Count;
        var c = b.DiasHabilesTranscurridos;
        var htot = filas.Sum(f => f.HorasRegistradas);
        var hpl = filas.Sum(f => f.HorasPlanificadas);
        var diasCon = filas.Sum(f => Math.Min(f.DiasConRegistro, c));
        decimal? regp = n == 0 || c == 0 ? null : (decimal)diasCon / (n * c);
        var alDia = filas.Count(f => f.PctRegistro >= b.MetaRegistro);
        var abiertas = asig.Where(a => a.Abierta).ToList();
        var riesgo = abiertas.Count(a => Reglas.EnAlerta(a.Situacion));
        var invalidos = filas.Sum(f => f.RegistrosNoValidos);
        var d8 = filas.Sum(f => f.DiasSobreJornada);
        var ref160 = b.DiasHabilesMes == 0 ? 0 : b.HorasMes * c / b.DiasHabilesMes;
        var sobre = filas.Count(f => f.Carga.FirstOrDefault()?.PctCarga > 1);
        decimal? calidad = b.CamposEvaluados == 0 ? null : (decimal)b.CamposCompletos / b.CamposEvaluados;

        string P(decimal? v) => v is null ? "—" : (v.Value * 100).ToString("0", Es) + " %";
        string H(decimal v) => v.ToString("0.#", Es);
        string Sem(decimal? v, decimal verde, decimal ambar) => v is null ? "n" : v >= verde ? "g" : v >= ambar ? "a" : "r";

        var ind = new List<Indicador>
        {
            new("registro", "Cumplimiento del registro diario", P(regp), Sem(regp, b.MetaRegistro, 0.85m),
                $"{alDia} de {n} especialistas al día (≥ {P(b.MetaRegistro)})", "registro"),
            new("horas", "Horas registradas en el mes", H(htot) + " h", "n",
                n == 0 || c == 0 ? null : $"Promedio de {H(htot / n / c)} h por especialista y día hábil", null),
            new("planificadas", "Horas en tareas planificadas", htot == 0 ? "—" : P(hpl / htot), "n",
                "El resto: tickets, reuniones y otras tareas no planificadas", null),
            new("riesgo", "Asignaciones vencidas, en riesgo o con inicio atrasado", riesgo.ToString(Es),
                riesgo > 4 ? "r" : riesgo > 0 ? "a" : "g", $"De {abiertas.Count} abiertas en el Cuadro de asignación", "asignaciones"),
            new("invalidos", "Registros con horas no válidas", invalidos.ToString(Es), invalidos > 0 ? "a" : "g",
                "Mínimo 0,50 h y tramos de 0,25 h", "registro"),
            new("jornada", $"Días con más de {H(b.Jornada)} h registradas", d8.ToString(Es), d8 > 0 ? "a" : "g",
                $"Jornada de referencia: {H(b.Jornada)} h · {filas.Count(f => f.DiasSobreJornada > 0)} especialistas", "registro"),
            new("referencia", $"Horas frente a la referencia de {H(b.HorasMes)} h", n == 0 || ref160 == 0 ? "—" : P(htot / (n * ref160)), "n",
                $"Referencia al corte: {H(ref160)} h por especialista ({H(b.HorasMes)} h × {c}/{b.DiasHabilesMes} días hábiles)", null),
            new("sobreasignados", "Especialistas sobreasignados (KRI)", sobre.ToString(Es), sobre > 0 ? "r" : "g",
                "Carga mayor a la capacidad asignable esta semana", "carga"),
        };

        var noRegistran = n - alDia;
        var titular = n == 0
            ? "No hay especialistas que registren Hoja de Tareas en este alcance"
            : $"{noRegistran} {(noRegistran == 1 ? "especialista no registra" : "especialistas no registran")} a diario su Hoja de Tareas; " +
              $"el registro promedio cubre el {P(regp)} de los días hábiles";

        return new TableroEspecialistas(fuente, idCorte, fechaCorte, tipoCorte, fb, ind, calidad, titular);
    }

    private static decimal R(decimal v) => Math.Round(v, 2);
}
