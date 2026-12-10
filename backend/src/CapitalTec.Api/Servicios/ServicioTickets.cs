using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// MOD-05 y MOD-06 · Tickets y SLA. Mismas fórmulas que MAT_Tickets de la plantilla v3.1,
// con el calendario 5×8 hábil (09:00 a 17:00, sin fines de semana ni feriados) de RF-SLA-02.
// Las fechas de los DTO están en hora de Lima.
// =====================================================================================

/// <summary>Medición de un compromiso SLA sobre un ticket (RN-04, RN-06).</summary>
public record MedicionSla(
    string IdSla, string Tipo, string Compromiso, string Calendario, decimal ValorHoras,
    decimal? HorasTranscurridas, decimal? Pct, DateTime FechaObjetivo, string Resultado, string Semaforo);

public record FilaTicket(
    string IdTicket, DateTime FechaRecepcion, DateTime FechaRegistro, string Canal, string RegistradoPor,
    string IdCliente, string Cliente, string Solicitante, string Descripcion, string? Servicio, string? Origen,
    string? TipoTicket, string? Categoria, string? Impacto, string? Urgencia, string? Prioridad,
    string? Frente, string? IdEjecutor, string? Ejecutor, string? DuenoSeguimiento, string Estado, bool Abierto,
    DateTime? FechaCalificacion, DateTime? FechaDerivacion, DateTime? FechaAsignacion, DateTime? FechaAcuse,
    DateTime? FechaInicioAtencion, DateTime? FechaAtencion, DateTime? FechaCierre, DateTime FechaUltimoCambioEstado,
    decimal? HorasEnEstado, decimal? HorasMaximasEstado, string? Bloqueo,
    MedicionSla? SlaAtencion, MedicionSla? SlaContractual, MedicionSla? SlaInternoAtencion,
    MedicionSla? SlaAcuse, MedicionSla? SlaAsignacion, string VentanaServicio,
    decimal HorasPausaDescontadas, decimal HorasPausaNoDescontadas,
    decimal? HorasHastaAcuse, decimal? HorasHastaAtencion, decimal? HorasHastaCierre, decimal DemoraRegistro,
    int Reaperturas, bool PosibleIncidenteSeguridad, string? IdHallazgo,
    DateTime? FechaComprometidaOriginal, DateTime? FechaComprometidaVigente, int Reprogramaciones,
    decimal HhRegistradas, List<string> Alertas, int CamposEvaluados, int CamposCompletos);

public record AlertaTicket(string IdTicket, string Tipo, string Nivel, string Texto, string? Frente, string? Cliente, string Responsable);

/// <summary>Base de un tablero de frente (Infraestructura o Mantenimiento y Soporte): es lo que guarda un corte.</summary>
public record BaseFrente(string Frente, DateOnly Mes, DateTime Hoy, decimal UmbralAmarillo, decimal UmbralRojo, decimal UmbralCalidad,
    List<FilaTicket> Tickets);

public record FilaCumplimiento(string Clave, string Nombre, int Evaluados, int Cumplidos, decimal? Pct, string? Detalle);

public record Metrica(string Grupo, string Valor, int N, decimal? Promedio, decimal? Mediana, decimal? P90);

public record TableroFrente(
    string Fuente, long? IdCorte, DateTime? FechaCorteUtc, string? TipoCorte, BaseFrente Base,
    List<Indicador> Indicadores, decimal? IndiceCalidad, string Titular, List<AlertaTicket> Alertas,
    List<FilaCumplimiento> PorCliente, List<FilaCumplimiento> PorSemana, List<FilaCumplimiento> PorCompromiso,
    List<FilaCumplimiento> Antiguedad, List<FilaCumplimiento> PorResponsable, List<Metrica> Metricas);

public static class ReglasTicket
{
    public static readonly string[] Estados =
    {
        "Registrado", "Clasificado", "Asignado", "En atención", "Escalado", "Pendiente del cliente", "Pendiente de tercero",
        "En espera de despliegue", "Resuelto", "Cerrado", "Reabierto", "Cancelado"
    };

    /// <summary>Transiciones cerradas del diagrama (FSD 5.1, RF-TCK-06).</summary>
    public static readonly Dictionary<string, string[]> Transiciones = new()
    {
        ["Registrado"] = new[] { "Clasificado", "Cancelado" },
        ["Clasificado"] = new[] { "Asignado", "Cancelado" },
        ["Asignado"] = new[] { "En atención", "Cancelado" },
        ["En atención"] = new[] { "Escalado", "Pendiente del cliente", "Pendiente de tercero", "En espera de despliegue", "Resuelto" },
        ["Escalado"] = new[] { "En atención" },
        ["Pendiente del cliente"] = new[] { "En atención" },
        ["Pendiente de tercero"] = new[] { "En atención" },
        ["En espera de despliegue"] = new[] { "En atención", "Resuelto" },
        ["Resuelto"] = new[] { "Cerrado", "Reabierto" },
        ["Cerrado"] = new[] { "Reabierto" },
        ["Reabierto"] = new[] { "En atención" },
        ["Cancelado"] = Array.Empty<string>()
    };

    public static bool Abierto(string estado) => estado is not ("Cerrado" or "Cancelado");
    public static bool Atendido(Ticket t) => t.FechaAtencionUtc is not null;

    /// <summary>El especialista ejecutor mueve la atención; el resto lo hace el líder del frente o la mesa de ayuda.</summary>
    public static readonly HashSet<string> EstadosDelEjecutor = new()
    {
        "En atención", "Escalado", "Pendiente del cliente", "Pendiente de tercero", "En espera de despliegue", "Resuelto"
    };
}

/// <summary>Calendarios SLA: 7×24 (horas calendario) y 5×8 hábil (RF-SLA-02).</summary>
public sealed class RelojSla
{
    private readonly Calendario _cal;
    private readonly TimeSpan _ini, _fin;

    public RelojSla(Calendario cal, TimeOnly inicio, TimeOnly fin)
    {
        _cal = cal;
        _ini = inicio.ToTimeSpan();
        _fin = fin > inicio ? fin.ToTimeSpan() : new TimeSpan(17, 0, 0);
    }

    public static bool EsHabil(string calendario) => calendario.Contains("5×8") || calendario.Contains("hábil", StringComparison.OrdinalIgnoreCase);

    /// <summary>Horas entre dos instantes de Lima en el calendario indicado.</summary>
    public decimal Horas(DateTime desde, DateTime hasta, bool habil)
    {
        if (hasta <= desde) return 0;
        if (!habil) return (decimal)(hasta - desde).TotalHours;
        double total = 0;
        for (var dia = desde.Date; dia <= hasta.Date; dia = dia.AddDays(1))
        {
            if (!_cal.EsHabil(DateOnly.FromDateTime(dia))) continue;
            var a = Max(desde, dia + _ini);
            var b = Min(hasta, dia + _fin);
            if (b > a) total += (b - a).TotalHours;
        }
        return (decimal)total;
    }

    /// <summary>Instante en que se cumplen las horas desde el inicio (RN-04). 5×8: viernes 16:00 + 4 h = lunes 12:00.</summary>
    public DateTime Sumar(DateTime inicio, decimal horas, bool habil)
    {
        if (!habil) return inicio.AddHours((double)horas);
        var restante = TimeSpan.FromHours((double)horas);
        var t = inicio;
        for (var guarda = 0; guarda < 3660; guarda++)
        {
            var dia = t.Date;
            if (_cal.EsHabil(DateOnly.FromDateTime(dia)))
            {
                var a = Max(t, dia + _ini);
                var b = dia + _fin;
                if (b > a)
                {
                    var disponible = b - a;
                    if (disponible >= restante) return a + restante;
                    restante -= disponible;
                }
            }
            t = dia.AddDays(1) + _ini;
        }
        return t;
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}

public class ServicioTickets
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    public ServicioTickets(AppDbContext db) => _db = db;

    public sealed class Datos
    {
        public required DateTime AhoraLima { get; init; }
        public required Config Cfg { get; init; }
        public required RelojSla Reloj { get; init; }
        public required List<Ticket> Tickets { get; init; }
        public required ILookup<string, PausaTicket> Pausas { get; init; }
        public required List<CompromisoSla> Reglas { get; init; }
        public required Dictionary<string, Cliente> Clientes { get; init; }
        public required Dictionary<string, Persona> Personas { get; init; }
        public required List<CeldaMatrizPrioridad> Matriz { get; init; }
        public required Dictionary<string, decimal?> HorasEstado { get; init; }
        public required Dictionary<string, decimal> HhPorCodigo { get; init; }
    }

    public async Task<Datos> CargarAsync(DateTime? ahoraLima = null, CancellationToken ct = default)
    {
        var cfg = await Config.CargarAsync(_db, ct);
        var cal = new Calendario(await _db.Feriados.AsNoTracking().Select(f => f.Fecha).ToListAsync(ct));
        TimeOnly Hora(string clave, TimeOnly d) => TimeOnly.TryParse(cfg.Texto(clave, ""), CultureInfo.InvariantCulture, out var h) ? h : d;
        var registros = await _db.HojaTareas.AsNoTracking().Where(r => !r.Anulado && r.CodigoTrabajo.StartsWith("TCK-"))
            .GroupBy(r => r.CodigoTrabajo).Select(g => new { g.Key, H = g.Sum(r => r.Horas) }).ToListAsync(ct);
        return new Datos
        {
            AhoraLima = ahoraLima ?? Reloj.AhoraLima(),
            Cfg = cfg,
            Reloj = new RelojSla(cal, Hora("jornada_inicio", new TimeOnly(9, 0)), Hora("jornada_fin", new TimeOnly(17, 0))),
            Tickets = await _db.Tickets.AsNoTracking().OrderBy(t => t.IdTicket).ToListAsync(ct),
            Pausas = (await _db.PausasTicket.AsNoTracking().ToListAsync(ct)).ToLookup(p => p.IdTicket),
            Reglas = await _db.CompromisosSla.AsNoTracking().Where(s => s.Estado != "Inactiva").ToListAsync(ct),
            Clientes = await _db.Clientes.AsNoTracking().ToDictionaryAsync(c => c.IdCliente, ct),
            Personas = await _db.Personas.AsNoTracking().ToDictionaryAsync(p => p.IdPersona, ct),
            Matriz = await _db.MatrizPrioridad.AsNoTracking().ToListAsync(ct),
            HorasEstado = await _db.HorasPorEstado.AsNoTracking().ToDictionaryAsync(h => h.Estado, h => h.HorasMaximas, ct),
            HhPorCodigo = registros.ToDictionary(x => x.Key.ToUpperInvariant(), x => x.H)
        };
    }

    // ------------------------------------------------------------------ reglas SLA

    /// <summary>RN-03: prioridad de la matriz impacto × urgencia.</summary>
    public static string? Prioridad(IEnumerable<CeldaMatrizPrioridad> matriz, string? impacto, string? urgencia) =>
        impacto is null || urgencia is null ? null
        : matriz.FirstOrDefault(c => c.Impacto == impacto && c.Urgencia == urgencia)?.Prioridad;

    /// <summary>RF-SLA-01: compromiso aplicable (el más específico: cliente, tipo y prioridad).</summary>
    public static CompromisoSla? Regla(IEnumerable<CompromisoSla> reglas, string tipo, string compromiso, string idCliente,
        string? tipoTicket, string? prioridad, DateOnly fecha)
    {
        if (prioridad is null) return null;
        return reglas
            .Where(r => r.Tipo == tipo && r.Compromiso == compromiso)
            .Where(r => r.IdCliente == idCliente || r.IdCliente == "TODOS")
            .Where(r => string.IsNullOrEmpty(r.TipoItem) || r.TipoItem == "Todos" || r.TipoItem == tipoTicket)
            .Where(r => r.Prioridad == prioridad || r.Prioridad == "Todas")
            .Where(r => (r.VigenteDesde is null || r.VigenteDesde <= fecha) && (r.VigenteHasta is null || r.VigenteHasta >= fecha))
            .OrderByDescending(r => (r.IdCliente == idCliente ? 4 : 0) + (r.TipoItem == tipoTicket ? 2 : 0) + (r.Prioridad == prioridad ? 1 : 0))
            .ThenBy(r => r.IdSla)
            .FirstOrDefault();
    }

    public static string CalendarioDe(CompromisoSla r) => r.Tipo == "Interno" ? "7×24" : RelojSla.EsHabil(r.Unidad) ? "5×8 hábil" : "7×24";

    /// <summary>Fecha objetivo del SLA de atención (RN-04), con el compromiso interno (el que dispara las alertas) o, si no hay, el contractual. En hora de Lima.</summary>
    public static (CompromisoSla? contractual, CompromisoSla? interno, DateTime? objetivo) ObjetivoAtencion(Ticket t, Datos d)
    {
        var fecha = DateOnly.FromDateTime(ServicioTicketsUtil.Lima(t.FechaRecepcionUtc));
        var c = Regla(d.Reglas, "Contractual", "Atención", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);
        var i = Regla(d.Reglas, "Interno", "Atención", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);
        var r = i ?? c;
        if (r is null) return (c, i, null);
        var recepcion = ServicioTicketsUtil.Lima(t.FechaRecepcionUtc);
        return (c, i, d.Reloj.Sumar(recepcion, r.ValorHoras, RelojSla.EsHabil(CalendarioDe(r))));
    }

    private static MedicionSla? Medir(CompromisoSla? r, Ticket t, DateTime? finLima, decimal pausa, Datos d, bool cancelado)
    {
        if (r is null) return null;
        var cal = CalendarioDe(r);
        var habil = RelojSla.EsHabil(cal);
        var recepcion = ServicioTicketsUtil.Lima(t.FechaRecepcionUtc);
        var objetivo = d.Reloj.Sumar(recepcion, r.ValorHoras, habil);
        if (finLima is null && (cancelado || !ReglasTicket.Abierto(t.Estado)))
            return new MedicionSla(r.IdSla, r.Tipo, r.Compromiso, cal, r.ValorHoras, null, null, objetivo, "Sin medición", "n");
        var hasta = finLima ?? d.AhoraLima;
        var horas = Math.Max(0, d.Reloj.Horas(recepcion, hasta, habil) - pausa);
        decimal? pct = r.ValorHoras == 0 ? null : horas / r.ValorHoras;
        string resultado, semaforo;
        if (finLima is not null)
        {
            var ok = r.ValorHoras == 0 || horas <= r.ValorHoras;
            resultado = ok ? "Cumplido" : "Incumplido";
            semaforo = ok ? "g" : "r";
        }
        else if (pct > 1) { resultado = "Vencido"; semaforo = "r"; }
        else if (pct >= d.Cfg.Num("sla_umbral_rojo", 0.9m)) { resultado = "Rojo"; semaforo = "r"; }
        else if (pct >= d.Cfg.Num("sla_umbral_amarillo", 0.75m)) { resultado = "Amarillo"; semaforo = "a"; }
        else { resultado = "Verde"; semaforo = "g"; }
        return new MedicionSla(r.IdSla, r.Tipo, r.Compromiso, cal, r.ValorHoras, Math.Round(horas, 2), pct, objetivo, resultado, semaforo);
    }

    /// <summary>Horas de pausa a descontar en un calendario: solo las permitidas y con motivo (RN-05).</summary>
    private static (decimal descontadas, decimal noDescontadas, bool sinMotivo) Pausas(Ticket t, Datos d, bool habil)
    {
        decimal si = 0, no = 0;
        var sinMotivo = false;
        var finTicket = t.FechaAtencionUtc is { } fa ? ServicioTicketsUtil.Lima(fa) : d.AhoraLima;
        foreach (var p in d.Pausas[t.IdTicket])
        {
            decimal h;
            if (p.HorasRegistradas is { } hr) h = hr;
            else
            {
                var ini = ServicioTicketsUtil.Lima(p.InicioUtc);
                var fin = p.FinUtc is { } f ? ServicioTicketsUtil.Lima(f) : d.AhoraLima;
                if (fin > finTicket) fin = finTicket;
                h = d.Reloj.Horas(ini, fin, habil);
            }
            var motivo = !string.IsNullOrWhiteSpace(p.Motivo);
            if (!motivo) sinMotivo = true;
            if (p.Permitida && motivo) si += h; else no += h;
        }
        return (si, no, sinMotivo);
    }

    public static FilaTicket Fila(Ticket t, Datos d)
    {
        var L = ServicioTicketsUtil.Lima;
        var recepcion = L(t.FechaRecepcionUtc);
        var fecha = DateOnly.FromDateTime(recepcion);
        var cancelado = t.Estado == "Cancelado";
        d.Clientes.TryGetValue(t.IdCliente, out var cli);
        var ventana = cli?.VentanaServicio ?? "7×24";
        var ejecutor = t.IdEjecutor is null ? null : d.Personas.GetValueOrDefault(t.IdEjecutor)?.Nombre;

        var rContractual = Regla(d.Reglas, "Contractual", "Atención", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);
        var rInterno = Regla(d.Reglas, "Interno", "Atención", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);
        var rAcuse = Regla(d.Reglas, "Interno", "Acuse", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);
        var rAsig = Regla(d.Reglas, "Interno", "Asignación", t.IdCliente, t.TipoTicket, t.Prioridad, fecha);

        var fin = t.FechaAtencionUtc is { } fa ? L(fa) : (DateTime?)null;
        var pausaCal = Pausas(t, d, false);
        var pausaContr = rContractual is null ? pausaCal : Pausas(t, d, RelojSla.EsHabil(CalendarioDe(rContractual)));
        var mContr = Medir(rContractual, t, fin, pausaContr.descontadas, d, cancelado);
        var mInt = Medir(rInterno, t, fin, pausaCal.descontadas, d, cancelado);
        var mAcuse = Medir(rAcuse, t, t.FechaAcuseUtc is { } x ? L(x) : null, 0, d, cancelado);
        var mAsig = Medir(rAsig, t, t.FechaAsignacionUtc is { } y ? L(y) : null, 0, d, cancelado);
        // Semáforo y alertas con el SLA interno de atención, como la plantilla (MAT_Tickets); el contractual se mide aparte
        var mAtencion = mInt ?? mContr;

        decimal? Hasta(DateTime? f) => f is { } v ? Math.Round((decimal)(L(v) - recepcion).TotalHours, 2) : null;
        var abierto = ReglasTicket.Abierto(t.Estado);
        decimal? enEstado = abierto ? Math.Round((decimal)(d.AhoraLima - L(t.FechaUltimoCambioEstadoUtc)).TotalHours, 2) : null;
        var maxEstado = d.HorasEstado.GetValueOrDefault(t.Estado);
        var hAtencion = t.FechaAtencionUtc is { } fat ? Math.Round((decimal)(L(fat) - recepcion).TotalHours - pausaCal.descontadas, 2) : (decimal?)null;

        // RF-ALE-01 · alertas del ticket (mismas reglas que la columna Alertas de MAT_Tickets)
        var alertas = new List<string>();
        if (t.PosibleIncidenteSeguridad && string.IsNullOrWhiteSpace(t.IdHallazgo)) alertas.Add("Posible incidente de seguridad sin hallazgo vinculado.");
        if (pausaCal.sinMotivo) alertas.Add("Pausa sin motivo.");
        if (abierto && !cancelado)
        {
            var horasDesdeRecepcion = (decimal)(d.AhoraLima - recepcion).TotalHours;
            if (t.FechaCalificacionUtc is null && horasDesdeRecepcion > d.Cfg.Num("horas_sin_calificar", 2)) alertas.Add("Sin calificar.");
            if (t.FechaCalificacionUtc is { } fc && t.FechaAsignacionUtc is null &&
                (decimal)(d.AhoraLima - L(fc)).TotalHours > d.Cfg.Num("horas_sin_asignar", 4)) alertas.Add("Sin asignar.");
            if (maxEstado is > 0 && enEstado > maxEstado)
                alertas.Add(t.Estado switch
                {
                    "Asignado" => "Asignado sin iniciar.",
                    "Escalado" => "Escalado sin respuesta.",
                    "Pendiente del cliente" or "Pendiente de tercero" => "Espera prolongada.",
                    "En espera de despliegue" => "Corrección sin desplegar.",
                    "Resuelto" => "Resuelto sin cerrar.",
                    "Reabierto" => "Reabierto sin atención.",
                    _ => $"Estancado en {t.Estado}."
                });
            if (fin is null && mAtencion is { Resultado: "Rojo" or "Vencido" }) alertas.Add($"SLA de atención {(mAtencion.Resultado == "Vencido" ? "vencido" : "en riesgo")}.");
        }

        // RN-19 · calidad del dato: campos obligatorios por estado (FSD 5.2)
        int ev = 0, ok = 0;
        void C(bool v) { ev++; if (v) ok++; }
        C(t.Canal.Length > 0); C(t.Solicitante.Length > 0); C(t.Descripcion.Length > 0); C(!string.IsNullOrWhiteSpace(t.EvidenciaInicial));
        var orden = Array.IndexOf(ReglasTicket.Estados, t.Estado);
        if (orden >= 1 && !cancelado)
        {
            C(t.TipoTicket is not null); C(!string.IsNullOrWhiteSpace(t.Categoria)); C(t.Impacto is not null); C(t.Urgencia is not null);
            C(t.Prioridad is not null); C(t.IdSla is not null);
        }
        if (orden >= 2 && !cancelado) { C(t.IdEjecutor is not null); C(!string.IsNullOrWhiteSpace(t.DuenoSeguimiento)); }
        if (t.Estado is "Resuelto" or "Cerrado")
        {
            C(!string.IsNullOrWhiteSpace(t.CodigoResolucion)); C(!string.IsNullOrWhiteSpace(t.EvidenciaResolucion)); C(t.FechaAtencionUtc is not null);
        }
        if (t.Estado == "Cerrado") { C(!string.IsNullOrWhiteSpace(t.ValidadoPor)); C(t.FechaCierreUtc is not null); }
        if (cancelado) { C(!string.IsNullOrWhiteSpace(t.MotivoCancelacion)); C(!string.IsNullOrWhiteSpace(t.AutorizadoCancelacionPor)); }
        foreach (var p in d.Pausas[t.IdTicket]) C(!string.IsNullOrWhiteSpace(p.Motivo));

        DateTime? O(DateTime? u) => u is { } v ? L(v) : null;
        return new FilaTicket(
            t.IdTicket, recepcion, L(t.FechaRegistroUtc), t.Canal, t.RegistradoPor, t.IdCliente, cli?.Nombre ?? t.IdCliente,
            t.Solicitante, t.Descripcion, t.Servicio, t.Origen, t.TipoTicket, t.Categoria, t.Impacto, t.Urgencia, t.Prioridad,
            t.Frente, t.IdEjecutor, ejecutor, t.DuenoSeguimiento, t.Estado, abierto,
            O(t.FechaCalificacionUtc), O(t.FechaDerivacionUtc), O(t.FechaAsignacionUtc), O(t.FechaAcuseUtc),
            O(t.FechaInicioAtencionUtc), O(t.FechaAtencionUtc), O(t.FechaCierreUtc), L(t.FechaUltimoCambioEstadoUtc),
            enEstado, maxEstado, t.Bloqueo,
            mAtencion, mContr, mInt, mAcuse, mAsig, ventana,
            Math.Round(pausaCal.descontadas, 2), Math.Round(pausaCal.noDescontadas, 2),
            Hasta(t.FechaAcuseUtc), hAtencion, Hasta(t.FechaCierreUtc),
            Math.Max(0, Math.Round((decimal)(L(t.FechaRegistroUtc) - recepcion).TotalHours, 2)),
            t.Reaperturas, t.PosibleIncidenteSeguridad, t.IdHallazgo,
            O(t.FechaComprometidaOriginalUtc), O(t.FechaComprometidaVigenteUtc), t.Reprogramaciones,
            d.HhPorCodigo.GetValueOrDefault(t.IdTicket.ToUpperInvariant()), alertas, ev, ok);
    }

    // ------------------------------------------------------------------ tableros de frente

    public BaseFrente ArmarBase(Datos d, string frente, DateOnly mes) =>
        new(frente, Calendario_.PrimerDia(mes), d.AhoraLima, d.Cfg.Num("sla_umbral_amarillo", 0.75m), d.Cfg.Num("sla_umbral_rojo", 0.9m),
            d.Cfg.Num("umbral_calidad_dato", 0.9m),
            // Los tickets sin frente (sin calificar) aparecen en los dos tableros: los atiende Luis Moreno o Luigi Limaylla
            d.Tickets.Where(t => t.Frente == frente || t.Frente is null).Select(t => Fila(t, d)).ToList());

    public static TableroFrente Armar(BaseFrente b, string fuente, long? idCorte, DateTime? fechaCorte, string? tipoCorte,
        string? cliente, string? prioridad)
    {
        var todos = b.Tickets.Where(t => (cliente is null || t.IdCliente == cliente) && (prioridad is null || t.Prioridad == prioridad)).ToList();
        var fb = b with { Tickets = todos };
        var ini = b.Mes.ToDateTime(TimeOnly.MinValue);
        var fin = ini.AddMonths(1);
        bool EnMes(DateTime? f) => f is { } v && v >= ini && v < fin;

        var abiertos = todos.Where(t => t.Abierto && t.Estado != "Cancelado").ToList();
        var atendidosMes = todos.Where(t => EnMes(t.FechaAtencion)).ToList();
        var contr = atendidosMes.Where(t => t.SlaContractual is { Resultado: "Cumplido" or "Incumplido" }).ToList();
        var inter = atendidosMes.Where(t => t.SlaInternoAtencion is { Resultado: "Cumplido" or "Incumplido" }).ToList();
        decimal? Pct(int a, int n) => n == 0 ? null : (decimal)a / n;
        var pctContr = Pct(contr.Count(t => t.SlaContractual!.Resultado == "Cumplido"), contr.Count);
        var pctInt = Pct(inter.Count(t => t.SlaInternoAtencion!.Resultado == "Cumplido"), inter.Count);
        var acuses = todos.Where(t => EnMes(t.FechaAcuse) && t.HorasHastaAcuse is not null).Select(t => t.HorasHastaAcuse!.Value).ToList();
        var atenciones = atendidosMes.Where(t => t.HorasHastaAtencion is not null).Select(t => t.HorasHastaAtencion!.Value).ToList();
        var kri75 = abiertos.Count(t => t.FechaAtencion is null && t.SlaAtencion?.Pct >= b.UmbralAmarillo);
        var cerradosMes = todos.Where(t => EnMes(t.FechaCierre)).ToList();
        var reabiertos = cerradosMes.Count(t => t.Reaperturas > 0);
        var vencidos = abiertos.Count(t => t.FechaAtencion is null && t.SlaAtencion?.Resultado == "Vencido");

        string P(decimal? v) => v is null ? "—" : (v.Value * 100).ToString("0", Es) + " %";
        string H(decimal? v) => v is null ? "—" : v.Value.ToString("0.#", Es) + " h";
        string Sem(decimal? v, decimal verde, decimal ambar) => v is null ? "n" : v >= verde ? "g" : v >= ambar ? "a" : "r";
        var esInfra = b.Frente == "Infraestructura";

        var ind = new List<Indicador>
        {
            new("abiertos", esInfra ? "Tickets abiertos" : "Backlog abierto", abiertos.Count.ToString(Es), "n",
                $"{vencidos} con el SLA de atención vencido", "tickets"),
            new("contractual", "SLA contractual cumplido", P(pctContr), Sem(pctContr, 0.95m, 0.85m),
                $"{contr.Count} tickets atendidos en el mes con SLA contractual", "compromisos"),
            new("interno", "SLA interno cumplido", P(pctInt), Sem(pctInt, 0.95m, 0.85m),
                $"{inter.Count} tickets atendidos en el mes", "compromisos"),
            new("acuse", "Tiempo de acuse (mediana)", H(Mediana(acuses)), "n", $"P90: {H(Percentil(acuses, 0.9m))} · {acuses.Count} tickets", "metricas"),
            new("atencion", "Tiempo de atención (mediana)", H(Mediana(atenciones)), "n",
                $"P90: {H(Percentil(atenciones, 0.9m))} · pausas permitidas descontadas", "metricas"),
            new("kri75", "Abiertos con más del 75 % del SLA consumido (KRI)", kri75.ToString(Es), kri75 > 0 ? "r" : "g",
                "Sin atender y con el reloj SLA sobre el umbral amarillo", "riesgo"),
        };
        if (!esInfra)
            ind.Add(new("reapertura", "Tasa de reapertura", P(Pct(reabiertos, cerradosMes.Count)), reabiertos > 0 ? "a" : "g",
                $"{reabiertos} de {cerradosMes.Count} tickets cerrados en el mes", "tickets"));

        // RF-SLA-04 · cumplimiento por cliente, por semana y por ID de compromiso (sin sumar porcentajes de reglas distintas)
        // Por cliente: el SLA contractual de su contrato (según su ventana) o, si no tiene, el interno
        static MedicionSla? DelCliente(FilaTicket t) => t.SlaContractual ?? t.SlaInternoAtencion;
        var medidos = atendidosMes.Where(t => DelCliente(t) is { Resultado: "Cumplido" or "Incumplido" }).ToList();
        var porCliente = medidos.GroupBy(t => (t.IdCliente, t.Cliente))
            .Select(g => new FilaCumplimiento(g.Key.IdCliente, g.Key.Cliente, g.Count(), g.Count(t => DelCliente(t)!.Resultado == "Cumplido"),
                Pct(g.Count(t => DelCliente(t)!.Resultado == "Cumplido"), g.Count()),
                $"Ventana {g.First().VentanaServicio} · {abiertos.Count(t => t.IdCliente == g.Key.IdCliente)} abiertos"))
            .OrderBy(x => x.Pct).ToList();
        foreach (var c in abiertos.Select(t => (t.IdCliente, t.Cliente)).Distinct().Where(c => porCliente.All(p => p.Clave != c.IdCliente)))
            porCliente.Add(new FilaCumplimiento(c.IdCliente, c.Cliente, 0, 0, null, $"{abiertos.Count(t => t.IdCliente == c.IdCliente)} abiertos, sin atenciones en el mes"));

        var lunesHoy = Calendario_.Lunes(DateOnly.FromDateTime(b.Hoy));
        var porSemana = Enumerable.Range(0, 8).Select(i => lunesHoy.AddDays(-7 * (7 - i))).Select(l =>
        {
            var a = l.ToDateTime(TimeOnly.MinValue);
            var z = a.AddDays(7);
            var g = todos.Where(t => t.FechaAtencion >= a && t.FechaAtencion < z && DelCliente(t) is { Resultado: "Cumplido" or "Incumplido" }).ToList();
            var cumple = g.Count(t => DelCliente(t)!.Resultado == "Cumplido");
            return new FilaCumplimiento(l.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Semana del " + l.ToString("dd/MM", Es), g.Count, cumple, Pct(cumple, g.Count), null);
        }).ToList();

        var porCompromiso = todos.SelectMany(t => new[] { t.SlaContractual, t.SlaInternoAtencion, t.SlaAcuse, t.SlaAsignacion }
                .Where(m => m is { Resultado: "Cumplido" or "Incumplido" } && (EnMes(t.FechaAtencion) || EnMes(t.FechaAcuse) || EnMes(t.FechaAsignacion)))
                .Select(m => (t, m: m!)))
            .GroupBy(x => x.m.IdSla)
            .Select(g => new FilaCumplimiento(g.Key, $"{g.First().m.Tipo} · {g.First().m.Compromiso} · {g.First().m.ValorHoras.ToString("0.##", Es)} h {g.First().m.Calendario}",
                g.Count(), g.Count(x => x.m.Resultado == "Cumplido"), Pct(g.Count(x => x.m.Resultado == "Cumplido"), g.Count()),
                "Clientes: " + string.Join(", ", g.Select(x => x.t.IdCliente).Distinct())))
            .OrderBy(x => x.Clave).ToList();

        var tramos = new (string clave, string nombre, double desde, double hasta)[]
            { ("0-1", "Menos de 1 día", 0, 24), ("1-3", "1 a 3 días", 24, 72), ("3-7", "3 a 7 días", 72, 168), ("7+", "Más de 7 días", 168, double.MaxValue) };
        var antiguedad = new List<FilaCumplimiento>();
        foreach (var pr in new[] { "P1 Crítica", "P2 Alta", "P3 Media", "P4 Baja", (string?)null })
            foreach (var tr in tramos)
            {
                var n = abiertos.Count(t => t.Prioridad == pr && (b.Hoy - t.FechaRecepcion).TotalHours >= tr.desde && (b.Hoy - t.FechaRecepcion).TotalHours < tr.hasta);
                antiguedad.Add(new FilaCumplimiento(tr.clave, pr ?? "Sin calificar", n, 0, null, tr.nombre));
            }

        var porResponsable = abiertos.GroupBy(t => (t.IdEjecutor, t.Ejecutor))
            .Select(g => new FilaCumplimiento(g.Key.IdEjecutor ?? "", g.Key.Ejecutor ?? "Sin asignar", g.Count(),
                g.Count(t => t.SlaAtencion?.Semaforo == "r"), null,
                $"{g.Count(t => t.Alertas.Count > 0)} con alertas · {g.Sum(t => t.HhRegistradas).ToString("0.#", Es)} h registradas"))
            .OrderByDescending(x => x.Evaluados).ToList();

        // RF-SLA-05 · métricas de tiempo con promedio, mediana y P90
        var metricas = new List<Metrica>();
        void Grupo(string nombre, Func<FilaTicket, string?> clave)
        {
            foreach (var g in todos.Where(t => clave(t) is not null).GroupBy(t => clave(t)!).OrderBy(g => g.Key))
            {
                void M(string valor, IEnumerable<decimal?> xs)
                {
                    var l = xs.Where(x => x is not null).Select(x => x!.Value).ToList();
                    if (l.Count > 0) metricas.Add(new Metrica($"{nombre}: {g.Key}", valor, l.Count, Math.Round(l.Average(), 2), Mediana(l), Percentil(l, 0.9m)));
                }
                M("Acuse", g.Where(t => EnMes(t.FechaAcuse)).Select(t => t.HorasHastaAcuse));
                M("Atención", g.Where(t => EnMes(t.FechaAtencion)).Select(t => t.HorasHastaAtencion));
                M("Hasta cierre", g.Where(t => EnMes(t.FechaCierre)).Select(t => t.HorasHastaCierre));
                M("Demora de registro", g.Where(t => EnMes(t.FechaRecepcion)).Select(t => (decimal?)t.DemoraRegistro));
            }
        }
        Grupo("Cliente", t => t.Cliente);
        Grupo("Prioridad", t => t.Prioridad);
        Grupo("Tipo", t => t.TipoTicket);

        var alertas = todos.SelectMany(t => t.Alertas.Select(a => new AlertaTicket(t.IdTicket, a.TrimEnd('.'),
                a.StartsWith("SLA de atención vencido") || a.StartsWith("Posible incidente") ? "r" : "a",
                $"{t.Descripcion}", t.Frente, t.Cliente,
                a.StartsWith("Posible incidente") ? "Juan Ramirez (Calidad)" : t.Frente is null ? "Luis Moreno o Luigi Limaylla" : t.DuenoSeguimiento ?? $"Responsable de {t.Frente}")))
            .OrderBy(a => a.Nivel == "r" ? 0 : 1).ThenBy(a => a.IdTicket).ToList();

        var ev = todos.Sum(t => t.CamposEvaluados);
        decimal? calidad = ev == 0 ? null : (decimal)todos.Sum(t => t.CamposCompletos) / ev;
        var enRiesgo = abiertos.Count(t => t.FechaAtencion is null && t.SlaAtencion?.Semaforo == "r");
        var titular = enRiesgo == 0
            ? $"Ningún ticket abierto tiene el SLA de atención en rojo; {abiertos.Count} abiertos"
            : $"{enRiesgo} {(enRiesgo == 1 ? "ticket abierto tiene" : "tickets abiertos tienen")} el SLA de atención en rojo o vencido";

        return new TableroFrente(fuente, idCorte, fechaCorte, tipoCorte, fb, ind, calidad, titular, alertas,
            porCliente, porSemana, porCompromiso, antiguedad, porResponsable, metricas);
    }

    public static decimal? Mediana(List<decimal> xs) => Percentil(xs, 0.5m);

    /// <summary>Percentil con interpolación lineal (como PERCENTIL.INC de Excel).</summary>
    public static decimal? Percentil(List<decimal> xs, decimal p)
    {
        if (xs.Count == 0) return null;
        var o = xs.OrderBy(x => x).ToList();
        var pos = (o.Count - 1) * p;
        var i = (int)Math.Floor(pos);
        var f = pos - i;
        var v = i + 1 < o.Count ? o[i] + (o[i + 1] - o[i]) * f : o[i];
        return Math.Round(v, 2);
    }
}

/// <summary>Atajos: conversión a hora de Lima y calendario (evita el choque con el método Calendario de ServicioTickets).</summary>
public static class ServicioTicketsUtil
{
    public static DateTime Lima(DateTime utc) => Reloj.ALima(utc);
}

internal static class Calendario_
{
    public static DateOnly PrimerDia(DateOnly d) => Servicios.Calendario.PrimerDia(d);
    public static DateOnly Lunes(DateOnly d) => Servicios.Calendario.Lunes(d);
}
