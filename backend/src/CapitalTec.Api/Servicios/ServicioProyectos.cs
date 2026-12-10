using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// MOD-07 · Proyectos, backlog por cliente y operación recurrente. Mismas fórmulas que
// PRY_Proyectos y PRY_Actividades de la plantilla v3.1 (RF-PRY-06).
// =====================================================================================

public record FilaActividad(
    string IdActividad, string IdProyecto, string? Proyecto, string TipoProyecto, string Tipo, string? Grupo, string Nombre, string? Dueno,
    DateOnly? InicioPlan, DateOnly? FinPlan, DateOnly? InicioReal, DateOnly? FinEstimado, DateOnly? FinReal,
    decimal HorasPlanificadas, decimal HorasReales, decimal? HorasPorCompletar, decimal? PctAvance,
    string Estado, string? EstadoRequerimiento, string? Bloqueo, string? MotivoCambioFin, DateOnly? FechaUltimaActualizacion,
    int Especialistas, int? DiasDesvio, DateOnly? FinProyectado, decimal HorasGanadas, string Situacion, decimal HorasExceso,
    string Alertas, bool Abierta, string? IdCliente, string? Frente,
    string? Solicitante, string? IdContrato, DateOnly? FechaSolicitud, DateOnly? FechaEsperada, string? Necesidad,
    string? IdTicketOrigen, string? IdProyectoEscalado);

public record FilaProyecto(
    string IdProyecto, string Nombre, string Tipo, string? IdCliente, string? Cliente, string? Sponsor, string? Responsable,
    string Frente, string Estado, DateOnly? InicioPlan, DateOnly? FinPlan, bool LineaBaseAprobada, string? AcuerdoLineaBase,
    int VersionLineaBase, string? Okr, DateOnly? FinProyectado, int? DiasDesvio, decimal HorasPlanificadas, decimal HorasReales,
    decimal HorasPorCompletar, decimal HorasExceso, decimal? PctAvance, decimal? PctEsperado, int Actividades,
    int ActividadesAbiertas, int ActividadesVencidas, int ActividadesBloqueadas, string Situacion, string Alertas,
    string? IdTicketOrigen, string? IdRequerimientoOrigen, string? DecididoPor, DateTime? FechaDecision, string? Justificacion,
    string? Descripcion, DateOnly FechaUltimaActualizacion, string Fuente);

/// <summary>Carga de un especialista que trabaja en proyectos, para las próximas semanas (RN-13).</summary>
public record CargaPersona(string IdPersona, string Nombre, string Frente, List<CargaSemana> Carga, List<string> Codigos);

/// <summary>Base del tablero de Proyectos Estratégicos: es lo que guarda un corte.</summary>
public record BaseProyectos(DateOnly Hoy, int DiasSinActualizar, decimal UmbralCalidad, List<FilaProyecto> Proyectos,
    List<FilaActividad> Actividades, List<DateOnly> Semanas, List<CargaPersona> Carga);

public record AlertaProyecto(string Id, string IdProyecto, string Tipo, string Nivel, string Texto, string? Responsable, string Enlace);

public record FilaOkr(string Okr, int Proyectos, decimal? Avance, decimal? Esperado, string Detalle);

public record TableroProyectos(
    string Fuente, long? IdCorte, DateTime? FechaCorteUtc, string? TipoCorte, BaseProyectos Base,
    List<Indicador> Indicadores, decimal? IndiceCalidad, string Titular, List<AlertaProyecto> Alertas,
    List<FilaOkr> Okrs, int CamposEvaluados, int CamposCompletos, List<FilaCumplimiento> DefectosCalidad);

public static class ReglasProyecto
{
    public const string TipoProyecto = "Proyecto";
    public const string TipoBacklog = "Backlog";
    public const string TipoOperacion = "Operación recurrente";

    public static string TipoDe(string id) =>
        id.StartsWith("BKL-", StringComparison.OrdinalIgnoreCase) ? TipoBacklog
        : id.StartsWith("OPS-", StringComparison.OrdinalIgnoreCase) ? TipoOperacion
        : TipoProyecto;

    public static readonly string[] EstadosProyecto = { "Propuesto", "Aprobado", "En planificación", "En ejecución", "Suspendido", "En cierre", "Cerrado" };

    public static readonly Dictionary<string, string[]> TransicionesProyecto = new()
    {
        ["Propuesto"] = new[] { "Aprobado", "Cerrado" },
        ["Aprobado"] = new[] { "En planificación", "Cerrado" },
        ["En planificación"] = new[] { "En ejecución", "Suspendido" },
        ["En ejecución"] = new[] { "Suspendido", "En cierre" },
        ["Suspendido"] = new[] { "En ejecución", "En cierre" },
        ["En cierre"] = new[] { "Cerrado", "En ejecución" },
        ["Cerrado"] = Array.Empty<string>()
    };

    public static readonly string[] EstadosActividad = { "No iniciada", "En curso", "Bloqueada", "Terminada", "Aceptada", "Cancelada" };

    public static readonly Dictionary<string, string[]> TransicionesActividad = new()
    {
        ["No iniciada"] = new[] { "En curso", "Cancelada" },
        ["En curso"] = new[] { "Bloqueada", "Terminada", "Cancelada" },
        ["Bloqueada"] = new[] { "En curso", "Cancelada" },
        ["Terminada"] = new[] { "Aceptada", "En curso" },
        ["Aceptada"] = Array.Empty<string>(),
        ["Cancelada"] = Array.Empty<string>()
    };

    public static readonly string[] EstadosRequerimiento =
        { "Recibido", "En análisis", "Estimado", "Aprobado", "Rechazado", "Planificado", "En desarrollo", "En pruebas", "Entregado", "Cerrado" };

    public static readonly Dictionary<string, string[]> TransicionesRequerimiento = new()
    {
        ["Recibido"] = new[] { "En análisis", "Rechazado" },
        ["En análisis"] = new[] { "Estimado", "Rechazado" },
        ["Estimado"] = new[] { "Aprobado", "Rechazado" },
        ["Aprobado"] = new[] { "Planificado" },
        ["Rechazado"] = Array.Empty<string>(),
        ["Planificado"] = new[] { "En desarrollo" },
        ["En desarrollo"] = new[] { "En pruebas" },
        ["En pruebas"] = new[] { "En desarrollo", "Entregado" },
        ["Entregado"] = new[] { "Cerrado", "En desarrollo" },
        ["Cerrado"] = Array.Empty<string>()
    };

    /// <summary>El requerimiento es una actividad de su backlog: su estado de actividad se deriva del flujo del requerimiento.</summary>
    public static string EstadoActividadDe(string estadoRq) => estadoRq switch
    {
        "En desarrollo" or "En pruebas" => "En curso",
        "Entregado" => "Terminada",
        "Cerrado" => "Aceptada",
        "Rechazado" => "Cancelada",
        _ => "No iniciada"
    };

    /// <summary>Estado de requerimiento equivalente a un estado de actividad (migración de la plantilla).</summary>
    public static string EstadoRequerimientoDe(string estadoAct) => estadoAct switch
    {
        "En curso" or "Bloqueada" => "En desarrollo",
        "Terminada" => "Entregado",
        "Aceptada" => "Cerrado",
        "Cancelada" => "Rechazado",
        _ => "Planificado"
    };

    public static bool Cerrada(string estado) => estado is "Terminada" or "Aceptada" or "Cancelada";
    public static bool ProyectoAbierto(string estado) => estado != "Cerrado";
    public static bool EnAlerta(string situacion) => situacion is "Vencida" or "En riesgo" or "Inicio atrasado";
}

/// <summary>Cálculos de proyectos y actividades (PRY_Proyectos, PRY_Actividades) y tablero de Proyectos Estratégicos.</summary>
public class ServicioProyectos
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;

    public ServicioProyectos(AppDbContext db, ServicioEspecialistas esp)
    {
        _db = db;
        _esp = esp;
    }

    public sealed class Datos
    {
        public required DateOnly Hoy { get; init; }
        public required Config Cfg { get; init; }
        public required List<Proyecto> Proyectos { get; init; }
        public required List<Actividad> Actividades { get; init; }
        public required Dictionary<string, decimal> HorasPlan { get; init; }
        public required Dictionary<string, int> Asignados { get; init; }
        public required Dictionary<string, decimal> HorasReales { get; init; }
        public required Dictionary<string, string> Clientes { get; init; }
    }

    public async Task<Datos> CargarAsync(DateOnly? hoy = null, CancellationToken ct = default)
    {
        var asg = await _db.Asignaciones.AsNoTracking()
            .GroupBy(a => a.CodigoTrabajo)
            .Select(g => new { Codigo = g.Key, Horas = g.Sum(a => a.HhEstimada), N = g.Count() })
            .ToListAsync(ct);
        var ht = await _db.HojaTareas.AsNoTracking().Where(r => !r.Anulado)
            .GroupBy(r => r.CodigoTrabajo)
            .Select(g => new { Codigo = g.Key, Horas = g.Sum(r => r.Horas) })
            .ToListAsync(ct);
        var horasPlan = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var asignados = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in asg)
        {
            horasPlan[x.Codigo] = horasPlan.GetValueOrDefault(x.Codigo) + x.Horas;
            asignados[x.Codigo] = asignados.GetValueOrDefault(x.Codigo) + x.N;
        }
        var reales = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in ht) reales[x.Codigo.Trim()] = reales.GetValueOrDefault(x.Codigo.Trim()) + x.Horas;

        return new Datos
        {
            Hoy = hoy ?? Reloj.Hoy(),
            Cfg = await Config.CargarAsync(_db, ct),
            Proyectos = await _db.Proyectos.AsNoTracking().OrderBy(p => p.IdProyecto).ToListAsync(ct),
            Actividades = await _db.Actividades.AsNoTracking().OrderBy(a => a.IdProyecto).ThenBy(a => a.IdActividad).ToListAsync(ct),
            HorasPlan = horasPlan,
            Asignados = asignados,
            HorasReales = reales,
            Clientes = await _db.Clientes.AsNoTracking().ToDictionaryAsync(c => c.IdCliente, c => c.Nombre, ct)
        };
    }

    // ------------------------------------------------------------------ actividad (columnas K a Y de PRY_Actividades)

    public static FilaActividad Fila(Actividad a, Datos d)
    {
        var hoy = d.Hoy;
        var p = d.Proyectos.FirstOrDefault(x => x.IdProyecto == a.IdProyecto);
        var plan = d.HorasPlan.GetValueOrDefault(a.IdActividad);
        var reales = d.HorasReales.GetValueOrDefault(a.IdActividad);
        var nEsp = d.Asignados.GetValueOrDefault(a.IdActividad);
        var cerrada = ReglasProyecto.Cerrada(a.Estado);

        // Días de desvío = fin real (o el mayor entre el fin estimado y hoy, o entre hoy y el plan) − fin planificado
        int? desvio = null;
        if (a.FinPlan is { } fp)
        {
            var referencia = a.FinReal
                             ?? (a.FinEstimado is { } fe ? (fe > hoy ? fe : hoy) : (hoy > fp ? hoy : fp));
            desvio = referencia.DayNumber - fp.DayNumber;
        }
        var finProyectado = a.FinReal ?? a.FinEstimado ?? a.FinPlan;
        var ganadas = (a.PctAvance ?? 0) * plan;

        string situacion;
        if (cerrada)
            situacion = a.FinReal is null || a.FinPlan is null ? a.Estado
                : a.FinReal <= a.FinPlan ? "Terminada a tiempo" : "Terminada con desvío";
        else if (a.FinPlan is null) situacion = "Sin línea base";
        else if (hoy > a.FinPlan) situacion = "Vencida";
        else if (a.FinEstimado is { } est && est > a.FinPlan) situacion = "En riesgo";
        else if (a.InicioReal is null && a.InicioPlan is { } ip && hoy > ip) situacion = "Inicio atrasado";
        else situacion = "En plazo";

        var alertas = new List<string>();
        if (!cerrada)
        {
            if (ReglasProyecto.EnAlerta(situacion)) alertas.Add(situacion + ".");
            if (nEsp == 0) alertas.Add("Sin especialista asignado.");
            if (a.FechaUltimaActualizacion is null || hoy.DayNumber - a.FechaUltimaActualizacion.Value.DayNumber > d.Cfg.DiasSinActualizar)
                alertas.Add("Sin actualizar.");
            if (a.Bloqueo is { Length: > 0 } b && b != "Ninguno") alertas.Add($"Bloqueada ({b}).");
            if (a.FinEstimado is { } fe2 && a.FinPlan is { } fp2 && fe2 > fp2 && string.IsNullOrWhiteSpace(a.MotivoCambioFin))
                alertas.Add("Fin estimado cambiado sin motivo.");
        }

        return new FilaActividad(a.IdActividad, a.IdProyecto, p?.Nombre, p?.Tipo ?? ReglasProyecto.TipoDe(a.IdProyecto),
            a.IdActividad.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase) ? "Requerimiento" : "Actividad de proyecto",
            a.Grupo, a.Nombre, a.Dueno, a.InicioPlan, a.FinPlan, a.InicioReal, a.FinEstimado, a.FinReal,
            plan, reales, a.HorasPorCompletar, a.PctAvance, a.Estado, a.EstadoRequerimiento, a.Bloqueo, a.MotivoCambioFin,
            a.FechaUltimaActualizacion, nEsp, desvio, finProyectado, R(ganadas), situacion, R(reales + (a.HorasPorCompletar ?? 0) - plan),
            string.Join(" ", alertas), !cerrada, p?.IdCliente, p?.Frente,
            a.Solicitante, a.IdContrato, a.FechaSolicitud, a.FechaEsperada, a.Necesidad, a.IdTicketOrigen, a.IdProyectoEscalado);
    }

    // ------------------------------------------------------------------ proyecto (columnas K a R de PRY_Proyectos)

    public static FilaProyecto Fila(Proyecto p, Datos d) =>
        Fila(p, d.Actividades.Where(a => a.IdProyecto == p.IdProyecto).Select(a => Fila(a, d)).ToList(), d.Hoy,
            p.IdCliente is { } c && d.Clientes.TryGetValue(c, out var n) ? n : null);

    public static FilaProyecto Fila(Proyecto p, List<FilaActividad> acts, DateOnly hoy, string? cliente)
    {
        DateOnly? finProy = acts.Count == 0 ? null : acts.Max(a => a.FinProyectado);
        int? desvio = finProy is { } f && p.FinPlan is { } fp ? f.DayNumber - fp.DayNumber : null;
        var plan = acts.Sum(a => a.HorasPlanificadas);
        var reales = acts.Sum(a => a.HorasReales);
        var porCompletar = acts.Sum(a => a.HorasPorCompletar ?? 0);
        var ganadas = acts.Sum(a => a.HorasGanadas);
        decimal? avance = plan == 0 ? null : ganadas / plan;

        // Avance esperado: fracción transcurrida de la línea base de cada actividad, ponderada por sus horas planificadas
        decimal? esperado = null;
        if (plan > 0)
        {
            decimal suma = 0;
            foreach (var a in acts.Where(x => x.InicioPlan is not null && x.FinPlan is not null && x.HorasPlanificadas > 0))
            {
                var total = a.FinPlan!.Value.DayNumber - a.InicioPlan!.Value.DayNumber + 1;
                var corridos = hoy.DayNumber - a.InicioPlan.Value.DayNumber + 1;
                var frac = total <= 0 ? 1m : Math.Clamp((decimal)corridos / total, 0m, 1m);
                suma += frac * a.HorasPlanificadas;
            }
            esperado = suma / plan;
        }

        var vencidas = acts.Count(a => a.Situacion == "Vencida");
        var bloqueadas = acts.Count(a => a.Abierta && (a.Estado == "Bloqueada" || (a.Bloqueo is { Length: > 0 } b && b != "Ninguno")));
        var abiertas = acts.Count(a => a.Abierta);

        string situacion;
        if (p.Estado == "Cerrado") situacion = "Cerrado";
        else if (p.Estado == "Suspendido") situacion = "Suspendido";
        else if (vencidas > 0) situacion = "Con actividades vencidas";
        else if (desvio > 0) situacion = "Con desvío";
        else situacion = "En plazo";

        var alertas = new List<string>();
        if (ReglasProyecto.ProyectoAbierto(p.Estado))
        {
            if (p.Tipo == ReglasProyecto.TipoProyecto && !p.LineaBaseAprobada && p.Estado is not ("Propuesto" or "Aprobado"))
                alertas.Add("Sin línea base aprobada.");
            if (acts.Count == 0) alertas.Add("Sin actividades.");
            if (vencidas > 0) alertas.Add($"{vencidas} {(vencidas == 1 ? "actividad vencida" : "actividades vencidas")}.");
            if (desvio > 0) alertas.Add($"Fin proyectado {desvio} d después de la línea base.");
            if (bloqueadas > 0) alertas.Add($"{bloqueadas} {(bloqueadas == 1 ? "actividad bloqueada" : "actividades bloqueadas")}.");
        }

        return new FilaProyecto(p.IdProyecto, p.Nombre, p.Tipo, p.IdCliente, cliente, p.Sponsor, p.Responsable, p.Frente, p.Estado,
            p.InicioPlan, p.FinPlan, p.LineaBaseAprobada, p.AcuerdoLineaBase, p.VersionLineaBase, p.Okr, finProy, desvio,
            R(plan), R(reales), R(porCompletar), R(reales + porCompletar - plan), avance, esperado, acts.Count, abiertas, vencidas,
            bloqueadas, situacion, string.Join(" ", alertas), p.IdTicketOrigen, p.IdRequerimientoOrigen, p.DecididoPor,
            p.FechaDecisionUtc is { } fd ? Reloj.ALima(fd) : null, p.Justificacion, p.Descripcion, p.FechaUltimaActualizacion, p.Fuente);
    }

    private static decimal R(decimal x) => Math.Round(x, 2);

    // ------------------------------------------------------------------ tablero de Proyectos Estratégicos

    public async Task<BaseProyectos> ArmarBaseAsync(Datos d, CancellationToken ct)
    {
        var filasAct = d.Actividades.Select(a => Fila(a, d)).ToList();
        var filasPry = d.Proyectos.Select(p => Fila(p, filasAct.Where(a => a.IdProyecto == p.IdProyecto).ToList(), d.Hoy,
            p.IdCliente is { } c && d.Clientes.TryGetValue(c, out var n) ? n : null)).ToList();

        // Carga de los especialistas con asignaciones abiertas en actividades de proyectos (RN-13)
        var de = await _esp.CargarAsync(d.Hoy, ct);
        var semanas = ServicioEspecialistas.SemanasDesde(d.Hoy, de.Cfg.SemanasCarga);
        var codigos = d.Actividades.Where(a => ReglasProyecto.TipoDe(a.IdProyecto) == ReglasProyecto.TipoProyecto)
            .Select(a => a.IdActividad).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var abiertas = de.Asignaciones.Select(a => (a, c: Reglas.Calcular(a, de.Consumidas(a.IdPersona, a.CodigoTrabajo), de.Hoy, de.Cal, de.Cfg)))
            .Where(x => x.c.Abierta).ToList();
        var carga = new List<CargaPersona>();
        foreach (var g in abiertas.Where(x => codigos.Contains(x.a.CodigoTrabajo)).GroupBy(x => x.a.IdPersona))
        {
            if (!de.Personas.TryGetValue(g.Key, out var per) || !per.Activo) continue;
            carga.Add(new CargaPersona(per.IdPersona, per.Nombre, per.Frente, ServicioEspecialistas.Carga(per, de, semanas, abiertas),
                g.Select(x => x.a.CodigoTrabajo).Distinct().OrderBy(x => x).ToList()));
        }

        return new BaseProyectos(d.Hoy, d.Cfg.DiasSinActualizar, d.Cfg.Num("umbral_calidad_dato", 0.9m), filasPry, filasAct, semanas,
            carga.OrderBy(x => x.Nombre).ToList());
    }

    public static TableroProyectos Armar(BaseProyectos b, string fuente, long? idCorte, DateTime? fechaCorte, string? tipoCorte,
        string? cliente, string? tipo)
    {
        var pry = b.Proyectos.Where(p => (cliente is null || p.IdCliente == cliente) && (tipo is null || p.Tipo == tipo)).ToList();
        var ids = pry.Select(p => p.IdProyecto).ToHashSet();
        var act = b.Actividades.Where(a => ids.Contains(a.IdProyecto)).ToList();
        var fb = b with { Proyectos = pry, Actividades = act };

        // Indicadores de la sección 6.9 del documento v3.1 sobre los proyectos (no el backlog ni la operación)
        var proyectos = pry.Where(p => p.Tipo == ReglasProyecto.TipoProyecto).ToList();
        var idsProy = proyectos.Select(p => p.IdProyecto).ToHashSet();
        var actProy = act.Where(a => idsProy.Contains(a.IdProyecto) && a.FinPlan is not null).ToList();
        var enEjecucion = proyectos.Count(p => p.Estado == "En ejecución");
        var abiertasProy = actProy.Where(a => a.Abierta).ToList();
        var vencidas = abiertasProy.Count(a => a.Situacion == "Vencida");
        decimal? pctVencidas = abiertasProy.Count == 0 ? null : (decimal)vencidas / abiertasProy.Count;
        decimal? desvioProm = actProy.Count == 0 ? null : (decimal)actProy.Average(a => Math.Max(0, a.DiasDesvio ?? 0));
        var exceso = proyectos.Where(p => ReglasProyecto.ProyectoAbierto(p.Estado)).Sum(p => Math.Max(0, p.HorasExceso));
        var sobre = b.Carga.Count(c => c.Carga.Any(s => s.PctCarga > 1));

        var okrs = proyectos.Where(p => !string.IsNullOrWhiteSpace(p.Okr)).GroupBy(p => p.Okr!)
            .Select(g =>
            {
                var plan = g.Sum(p => p.HorasPlanificadas);
                var gan = g.Sum(p => (p.PctAvance ?? 0) * p.HorasPlanificadas);
                var esp = g.Sum(p => (p.PctEsperado ?? 0) * p.HorasPlanificadas);
                return new FilaOkr(g.Key, g.Count(), plan == 0 ? null : gan / plan, plan == 0 ? null : esp / plan,
                    string.Join(", ", g.Select(p => p.IdProyecto)));
            }).OrderBy(o => o.Okr).ToList();
        var okrPlan = proyectos.Where(p => !string.IsNullOrWhiteSpace(p.Okr)).Sum(p => p.HorasPlanificadas);
        decimal? okrAvance = okrPlan == 0 ? null : proyectos.Where(p => !string.IsNullOrWhiteSpace(p.Okr)).Sum(p => (p.PctAvance ?? 0) * p.HorasPlanificadas) / okrPlan;

        string P(decimal? x) => x is null ? "—" : (x.Value * 100).ToString("0", Es) + " %";
        var ind = new List<Indicador>
        {
            new("enEjecucion", "Proyectos en ejecución", enEjecucion.ToString(Es), "n",
                $"{proyectos.Count(p => ReglasProyecto.ProyectoAbierto(p.Estado))} proyectos abiertos · {proyectos.Count(p => !p.LineaBaseAprobada && ReglasProyecto.ProyectoAbierto(p.Estado))} sin línea base aprobada", "/proyectos"),
            new("vencidas", "Actividades vencidas frente a la línea base", P(pctVencidas),
                vencidas == 0 ? "g" : pctVencidas <= 0.1m ? "a" : "r", $"{vencidas} de {abiertasProy.Count} actividades abiertas", "actividades?situacion=Vencida"),
            new("desvio", "Días promedio de desvío", desvioProm is null ? "—" : desvioProm.Value.ToString("0.#", Es) + " d",
                desvioProm is null || desvioProm == 0 ? "g" : desvioProm <= 3 ? "a" : "r", $"Sobre {actProy.Count} actividades con línea base (las adelantadas cuentan 0)", "actividades?orden=desvio"),
            new("exceso", "Horas de exceso sobre lo planificado", exceso.ToString("0.#", Es) + " h", exceso == 0 ? "g" : "a",
                "Horas reales + por completar − planificadas, en proyectos abiertos", "actividades?orden=exceso"),
            new("sobreasignados", "Especialistas sobreasignados (KRI)", sobre.ToString(Es), sobre == 0 ? "g" : "r",
                $"De {b.Carga.Count} especialistas con asignaciones abiertas en proyectos · carga sobre el 100 % en alguna de las próximas {b.Semanas.Count} semanas", "#carga"),
            new("okr", "Avance de OKR", okrs.Count == 0 ? "Sin OKR" : P(okrAvance), "n",
                okrs.Count == 0 ? "Ningún proyecto tiene OKR vinculado" : $"{okrs.Count} OKR · avance ponderado por horas", "#okr")
        };

        // Excepciones (agenda por excepción): actividades y proyectos con alertas
        var alertas = new List<AlertaProyecto>();
        foreach (var a in act.Where(x => x.Abierta && x.Alertas.Length > 0))
            alertas.Add(new AlertaProyecto(a.IdActividad, a.IdProyecto, ReglasProyecto.EnAlerta(a.Situacion) ? a.Situacion : "Seguimiento",
                a.Situacion == "Vencida" || a.Alertas.Contains("Bloqueada") ? "r" : "a", $"{a.IdActividad} · {a.Nombre}: {a.Alertas}", a.Dueno,
                $"/proyectos/actividades/{a.IdActividad}"));
        foreach (var p in pry.Where(x => x.Alertas.Contains("Sin línea base") || x.Alertas.Contains("Sin actividades")))
            alertas.Add(new AlertaProyecto(p.IdProyecto, p.IdProyecto, "Proyecto", "a", $"{p.IdProyecto} · {p.Nombre}: {p.Alertas}", p.Responsable,
                $"/proyectos/{p.IdProyecto}"));

        // Calidad del dato (RN-19): campos obligatorios de proyectos y actividades abiertos
        var defectos = new Dictionary<string, int>();
        int evaluados = 0, completos = 0;
        void Campo(string nombre, bool ok)
        {
            evaluados++;
            if (ok) completos++;
            else defectos[nombre] = defectos.GetValueOrDefault(nombre) + 1;
        }
        foreach (var p in pry.Where(x => ReglasProyecto.ProyectoAbierto(x.Estado)))
        {
            Campo("Responsable del proyecto", !string.IsNullOrWhiteSpace(p.Responsable));
            Campo("Fechas planificadas del proyecto", p.InicioPlan is not null && p.FinPlan is not null);
            if (p.Tipo == ReglasProyecto.TipoProyecto && p.Estado is not ("Propuesto" or "Aprobado"))
                Campo("Línea base aprobada en comité", p.LineaBaseAprobada);
        }
        foreach (var a in act.Where(x => x.Abierta))
        {
            Campo("Dueño del seguimiento", !string.IsNullOrWhiteSpace(a.Dueno));
            Campo("Fechas planificadas (línea base)", a.InicioPlan is not null && a.FinPlan is not null);
            Campo("Horas por completar", a.HorasPorCompletar is not null);
            Campo("% de avance", a.PctAvance is not null);
            Campo($"Actualización en los últimos {b.DiasSinActualizar} días",
                a.FechaUltimaActualizacion is { } f && b.Hoy.DayNumber - f.DayNumber <= b.DiasSinActualizar);
            if (a.FinEstimado is { } fe && a.FinPlan is { } fp && fe > fp) Campo("Motivo del cambio de fin estimado", !string.IsNullOrWhiteSpace(a.MotivoCambioFin));
        }
        decimal? calidad = evaluados == 0 ? null : (decimal)completos / evaluados;

        var titular = proyectos.Count == 0 ? "Aún no hay proyectos registrados."
            : vencidas == 0 && sobre == 0 ? $"{enEjecucion} proyectos en ejecución sin actividades vencidas."
            : $"{vencidas} {(vencidas == 1 ? "actividad vencida" : "actividades vencidas")} frente a la línea base" +
              (sobre > 0 ? $" y {sobre} {(sobre == 1 ? "especialista sobreasignado" : "especialistas sobreasignados")}." : ".");

        return new TableroProyectos(fuente, idCorte, fechaCorte, tipoCorte, fb, ind, calidad, titular,
            alertas.OrderBy(x => x.Nivel == "r" ? 0 : 1).ThenBy(x => x.IdProyecto).ToList(), okrs, evaluados, completos,
            defectos.OrderByDescending(x => x.Value).Select(x => new FilaCumplimiento(x.Key, x.Key, x.Value, 0, null, null)).ToList());
    }

    // ------------------------------------------------------------------ alertas por usuario (RF-ALE-03, parte de proyectos)

    public static IEnumerable<Alerta> Alertas(Datos d, Func<FilaProyecto, bool> ve)
    {
        var acts = d.Actividades.Select(a => Fila(a, d)).ToList();
        foreach (var p in d.Proyectos)
        {
            var fp = Fila(p, acts.Where(a => a.IdProyecto == p.IdProyecto).ToList(), d.Hoy, null);
            if (!ve(fp) || !ReglasProyecto.ProyectoAbierto(p.Estado)) continue;
            if (fp.Alertas.Contains("Sin línea base"))
                yield return new Alerta("Proyecto sin línea base", "a", $"{p.IdProyecto} · {p.Nombre}: sin línea base aprobada en comité",
                    null, p.Responsable, p.Frente, p.IdProyecto, $"/proyectos/{p.IdProyecto}", d.Hoy);
            foreach (var a in acts.Where(x => x.IdProyecto == p.IdProyecto && x.Abierta && x.Alertas.Length > 0))
            {
                var tipo = a.Situacion == "Vencida" ? "Actividad vencida"
                    : a.Alertas.Contains("Sin actualizar") ? "Actividad sin actualizar"
                    : ReglasProyecto.EnAlerta(a.Situacion) ? "Actividad " + a.Situacion.ToLowerInvariant()
                    : "Actividad";
                yield return new Alerta(tipo, a.Situacion == "Vencida" ? "r" : "a", $"{a.IdActividad} · {a.Nombre}: {a.Alertas}", null,
                    a.Dueno, p.Frente, a.IdActividad, $"/proyectos/actividades/{a.IdActividad}", a.FinProyectado ?? d.Hoy);
            }
        }
    }
}
