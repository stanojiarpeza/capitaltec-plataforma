using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// MOD-08 y MOD-09 · Ítems de Infraestructura y Calidad, acuerdos de comité y tablero de
// Calidad y Mejora Continua. Mismas fórmulas que MAT_Items y ACU_Acuerdos de la plantilla v3.1.
// =====================================================================================

public record FilaItem(
    string IdItem, string Frente, string TipoItem, string? Origen, string? IdOrigen, string Titulo, string? IdCliente,
    string? Prioridad, string? Severidad, string? ControlIso, string? Lider, string? DuenoSeguimiento, string? Ejecutor,
    DateOnly FechaRegistro, DateOnly? FechaComprometidaOriginal, DateOnly? FechaComprometidaVigente, int Reprogramaciones,
    string? MotivoUltimaReprogramacion, DateOnly? FechaInicioReal, DateOnly? FechaFinReal, string Estado, decimal? PctAvance,
    string? Bloqueo, bool RequiereDecision, string? DecisionSolicitada, string? ProximoPaso, DateOnly? FechaUltimaActualizacion,
    string? CausaRaiz, DateOnly? FechaVerificacion, string? ResultadoVerificacion, string? EvidenciaVerificacion, string? IdAcuerdo,
    decimal HhRegistradas, DateOnly? LimiteRemediacion, int? DiasDesvio, string Situacion, string Alertas, string? AlertaEficacia,
    bool Abierto, bool EsAccion, int CamposEvaluados, int CamposCompletos, string Fuente);

public record FilaAcuerdo(
    string IdAcuerdo, string Comite, DateOnly FechaSesion, string? NumeroActa, string? EnlaceActa, string Texto, string Responsable,
    DateOnly? FechaComprometidaOriginal, DateOnly? FechaComprometidaVigente, int Reprogramaciones, string Estado,
    DateOnly? FechaCumplimiento, string? Evidencia, string? ItemRelacionado, bool Migrado, DateOnly? FechaUltimaActualizacion,
    string Situacion, int? DiasDesvio, string Alertas, bool Abierto, int CamposEvaluados, int CamposCompletos, string Fuente);

/// <summary>Ticket marcado como posible incidente de seguridad (RF-TCK-11, RF-ITM-05).</summary>
public record TicketSeguridad(string IdTicket, string IdCliente, string Descripcion, string Estado, string? IdHallazgo, DateTime FechaRecepcion);

/// <summary>Base del tablero de Calidad y Mejora Continua: es lo que guarda un corte.</summary>
public record BaseCalidad(DateOnly Hoy, int DiasSinActualizar, decimal UmbralCalidad, List<FilaItem> Items, List<FilaAcuerdo> Acuerdos,
    List<TicketSeguridad> TicketsSeguridad, List<FilaCumplimiento> CalidadTickets);

public record AlertaCalidad(string Id, string Tipo, string Nivel, string Texto, string? Responsable, string? Frente, string Enlace);

public record TableroCalidad(
    string Fuente, long? IdCorte, DateTime? FechaCorteUtc, string? TipoCorte, BaseCalidad Base, List<Indicador> Indicadores,
    decimal? IndiceCalidad, string Titular, List<AlertaCalidad> Alertas, List<FilaCumplimiento> HallazgosPorOrigen,
    List<FilaCumplimiento> AcuerdosPorFrente, List<FilaCumplimiento> VencidosPorSeveridad, List<FilaCumplimiento> OrigenTemas,
    List<FilaCumplimiento> CalidadPorResponsable, List<FilaCumplimiento> CalidadPorModulo, List<FilaCumplimiento> DefectosCalidad);

public static class ReglasCalidad
{
    public static readonly string[] EstadosItem = { "Propuesta", "Pendiente", "En curso", "Bloqueado", "Terminado", "Cerrado", "Cancelado" };

    public static readonly Dictionary<string, string[]> TransicionesItem = new()
    {
        ["Propuesta"] = new[] { "En curso", "Cancelado" },
        ["Pendiente"] = new[] { "En curso", "Cancelado" },
        ["En curso"] = new[] { "Bloqueado", "Terminado", "Cancelado" },
        ["Bloqueado"] = new[] { "En curso", "Cancelado" },
        ["Terminado"] = new[] { "Cerrado", "En curso" },
        ["Cerrado"] = Array.Empty<string>(),
        ["Cancelado"] = Array.Empty<string>()
    };

    public static readonly string[] EstadosAcuerdo = { "Pendiente", "En curso", "Cumplido", "Dejado sin efecto" };

    public static readonly Dictionary<string, string[]> TransicionesAcuerdo = new()
    {
        ["Pendiente"] = new[] { "En curso", "Cumplido", "Dejado sin efecto" },
        ["En curso"] = new[] { "Cumplido", "Dejado sin efecto" },
        ["Cumplido"] = Array.Empty<string>(),
        ["Dejado sin efecto"] = Array.Empty<string>()
    };

    /// <summary>Prefijo del ID de acuerdo por comité (ACU-CAL-001, ACU-INF-001, ACU-PRY-001, ACU-MYS-001).</summary>
    public static readonly Dictionary<string, string> PrefijoComite = new()
    {
        ["Infraestructura"] = "INF",
        ["Mantenimiento y Soporte"] = "MYS",
        ["Proyectos Estratégicos"] = "PRY",
        ["Calidad y Mejora Continua"] = "CAL"
    };

    public static bool ItemCerrado(string estado) => estado is "Terminado" or "Cerrado" or "Cancelado";
    public static bool AcuerdoCerrado(string estado) => estado is "Cumplido" or "Dejado sin efecto";
    public static bool EsAccion(string tipo) => tipo is "Acción correctiva" or "Acción preventiva" or "Acción de mejora";
    public static bool ExigeCausaRaiz(string tipo) => tipo is "Acción correctiva" or "Hallazgo";
    public static bool ExigeEficacia(string tipo) => EsAccion(tipo) || tipo == "Hallazgo";

    /// <summary>Situación con fecha comprometida original y vigente (columna AI de MAT_Items y O de ACU_Acuerdos).</summary>
    public static string Situacion(bool cerrado, string estado, DateOnly? fin, DateOnly? original, DateOnly? vigente, DateOnly hoy)
    {
        if (cerrado)
            return fin is null || original is null ? estado
                : fin <= original ? "Cumplido en fecha original"
                : vigente is not null && fin <= vigente ? "Cumplido en fecha reprogramada"
                : "Cumplido con atraso";
        if (vigente is null) return "Sin fecha";
        if (hoy > vigente) return "Vencido";
        if (original is not null && vigente > original) return "Reprogramado";
        return "En plazo";
    }

    /// <summary>Días de desvío frente a la fecha original (columna AH de MAT_Items).</summary>
    public static int? Desvio(bool cerrado, DateOnly? fin, DateOnly? original, DateOnly? vigente, DateOnly hoy)
    {
        if (original is null) return null;
        if (fin is { } f) return f.DayNumber - original.Value.DayNumber;
        if (cerrado) return null;
        var referencia = vigente is { } v && v > hoy ? v : hoy;
        return referencia.DayNumber - original.Value.DayNumber;
    }
}

public class ServicioCalidad
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    public ServicioCalidad(AppDbContext db) => _db = db;

    public sealed class Datos
    {
        public required DateOnly Hoy { get; init; }
        public required Config Cfg { get; init; }
        public required List<Item> Items { get; init; }
        public required List<Acuerdo> Acuerdos { get; init; }
        public required Dictionary<string, int> Plazos { get; init; }
        public required Dictionary<string, decimal> Horas { get; init; }
        public required Dictionary<string, string> Lideres { get; init; }
        public required HashSet<string> Tickets { get; init; }
        public required List<TicketSeguridad> TicketsSeguridad { get; init; }
    }

    public async Task<Datos> CargarAsync(DateOnly? hoy = null, CancellationToken ct = default)
    {
        var horas = (await _db.HojaTareas.AsNoTracking().Where(r => !r.Anulado && r.CodigoTrabajo.StartsWith("ITM-"))
                .GroupBy(r => r.CodigoTrabajo).Select(g => new { g.Key, H = g.Sum(r => r.Horas) }).ToListAsync(ct))
            .GroupBy(x => x.Key.Trim().ToUpperInvariant()).ToDictionary(g => g.Key, g => g.Sum(x => x.H));
        var lideres = await _db.Parametros.AsNoTracking().Where(p => p.Clave.StartsWith("responsable_")).ToListAsync(ct);
        return new Datos
        {
            Hoy = hoy ?? Reloj.Hoy(),
            Cfg = await Config.CargarAsync(_db, ct),
            Items = await _db.Items.AsNoTracking().OrderBy(i => i.IdItem).ToListAsync(ct),
            Acuerdos = await _db.Acuerdos.AsNoTracking().OrderBy(a => a.IdAcuerdo).ToListAsync(ct),
            Plazos = await _db.PlazosRemediacion.AsNoTracking().ToDictionaryAsync(p => p.Severidad, p => p.Dias, ct),
            Horas = horas,
            Lideres = lideres.ToDictionary(p => p.Nombre.Replace("Responsable del frente ", ""), p => p.Valor),
            Tickets = (await _db.Tickets.AsNoTracking().Select(t => t.IdTicket).ToListAsync(ct)).ToHashSet(),
            TicketsSeguridad = (await _db.Tickets.AsNoTracking().Where(t => t.PosibleIncidenteSeguridad).ToListAsync(ct))
                .Select(t => new TicketSeguridad(t.IdTicket, t.IdCliente, t.Descripcion, t.Estado, t.IdHallazgo, Reloj.ALima(t.FechaRecepcionUtc)))
                .ToList()
        };
    }

    // ------------------------------------------------------------------ ítem (columnas AF a AK de MAT_Items)

    public static FilaItem Fila(Item i, Datos d)
    {
        var hoy = d.Hoy;
        var cerrado = ReglasCalidad.ItemCerrado(i.Estado);
        DateOnly? limite = i.TipoItem == "Vulnerabilidad" && i.Severidad is { } sev && d.Plazos.TryGetValue(sev, out var dias)
            ? i.FechaRegistro.AddDays(dias) : null;
        var situacion = ReglasCalidad.Situacion(cerrado, i.Estado, i.FechaFinReal, i.FechaComprometidaOriginal, i.FechaComprometidaVigente, hoy);
        var desvio = ReglasCalidad.Desvio(cerrado, i.FechaFinReal, i.FechaComprometidaOriginal, i.FechaComprometidaVigente, hoy);

        var alertas = new List<string>();
        if (!cerrado)
        {
            if (situacion == "Vencido") alertas.Add("Vencido.");
            if (limite is { } l && hoy > l) alertas.Add("Fuera del plazo de remediación.");
            if (i.FechaUltimaActualizacion is null || hoy.DayNumber - i.FechaUltimaActualizacion.Value.DayNumber > d.Cfg.DiasSinActualizar)
                alertas.Add("Sin actualizar.");
            if (i.Bloqueo is { Length: > 0 } b && b != "Ninguno") alertas.Add($"Bloqueado ({b}).");
            if (i.RequiereDecision) alertas.Add("Requiere decisión del comité.");
            if (ReglasCalidad.ExigeCausaRaiz(i.TipoItem) && string.IsNullOrWhiteSpace(i.CausaRaiz)) alertas.Add("Sin causa raíz.");
            if (i.IdOrigen is { } o && d.Tickets.Contains(o) && string.IsNullOrWhiteSpace(i.ControlIso)) alertas.Add("Sin control ISO vinculado.");
            if (i.Estado == "Propuesta" && i.IdAcuerdo is null) alertas.Add("Propuesta sin acuerdo de comité.");
        }
        string? eficacia = null;
        if (ReglasCalidad.ExigeEficacia(i.TipoItem))
        {
            if (cerrado && i.Estado != "Cancelado" && (i.ResultadoVerificacion is null or "Pendiente")) eficacia = "Pendiente de verificación de eficacia";
            // RF-ITM-04: la alerta se apaga cuando ya existe una acción nueva vinculada
            else if (i.ResultadoVerificacion == "No eficaz" && !d.Items.Any(x => x.IdOrigen == i.IdItem)) eficacia = "No eficaz: abrir nueva acción";
        }

        // Calidad del dato (RN-19): campos obligatorios según el tipo y el estado
        int ev = 0, ok = 0;
        void C(bool v) { ev++; if (v) ok++; }
        C(!string.IsNullOrWhiteSpace(i.DuenoSeguimiento));
        C(i.FechaComprometidaVigente is not null);
        C(i.Prioridad is not null);
        if (!cerrado) C(i.FechaUltimaActualizacion is { } fu && hoy.DayNumber - fu.DayNumber <= d.Cfg.DiasSinActualizar);
        if (ReglasCalidad.ExigeCausaRaiz(i.TipoItem)) C(!string.IsNullOrWhiteSpace(i.CausaRaiz));
        if (i.TipoItem is "Vulnerabilidad" or "Hallazgo") C(i.Severidad is not null);
        if (i.Estado is "Terminado" or "Cerrado") C(i.FechaFinReal is not null);
        if (i.Reprogramaciones > 0) C(!string.IsNullOrWhiteSpace(i.MotivoUltimaReprogramacion));

        return new FilaItem(i.IdItem, i.Frente, i.TipoItem, i.Origen, i.IdOrigen, i.Titulo, i.IdCliente, i.Prioridad, i.Severidad,
            i.ControlIso, d.Lideres.GetValueOrDefault(i.Frente), i.DuenoSeguimiento, i.Ejecutor, i.FechaRegistro,
            i.FechaComprometidaOriginal, i.FechaComprometidaVigente, i.Reprogramaciones, i.MotivoUltimaReprogramacion,
            i.FechaInicioReal, i.FechaFinReal, i.Estado, i.PctAvance, i.Bloqueo, i.RequiereDecision, i.DecisionSolicitada,
            i.ProximoPaso, i.FechaUltimaActualizacion, i.CausaRaiz, i.FechaVerificacion, i.ResultadoVerificacion,
            i.EvidenciaVerificacion, i.IdAcuerdo, d.Horas.GetValueOrDefault(i.IdItem), limite, desvio, situacion,
            string.Join(" ", alertas), eficacia, !cerrado, ReglasCalidad.EsAccion(i.TipoItem), ev, ok, i.Fuente);
    }

    // ------------------------------------------------------------------ acuerdo (columnas O y P de ACU_Acuerdos)

    public static FilaAcuerdo Fila(Acuerdo a, Datos d)
    {
        var hoy = d.Hoy;
        var cerrado = ReglasCalidad.AcuerdoCerrado(a.Estado);
        var situacion = ReglasCalidad.Situacion(cerrado, a.Estado, a.FechaCumplimiento, a.FechaComprometidaOriginal, a.FechaComprometidaVigente, hoy);
        var desvio = ReglasCalidad.Desvio(cerrado, a.FechaCumplimiento, a.FechaComprometidaOriginal, a.FechaComprometidaVigente, hoy);
        var alertas = new List<string>();
        if (!cerrado)
        {
            if (situacion == "Vencido") alertas.Add("Acuerdo vencido.");
            if (a.FechaUltimaActualizacion is { } fu && hoy.DayNumber - fu.DayNumber > d.Cfg.DiasSinActualizar) alertas.Add("Sin actualizar.");
        }
        if (a.Estado == "Cumplido" && string.IsNullOrWhiteSpace(a.Evidencia)) alertas.Add("Cumplido sin evidencia.");

        int ev = 0, ok = 0;
        void C(bool v) { ev++; if (v) ok++; }
        C(!string.IsNullOrWhiteSpace(a.Responsable));
        C(a.FechaComprometidaVigente is not null);
        C(!string.IsNullOrWhiteSpace(a.NumeroActa));
        if (a.Estado == "Cumplido") { C(a.FechaCumplimiento is not null); C(!string.IsNullOrWhiteSpace(a.Evidencia)); }

        return new FilaAcuerdo(a.IdAcuerdo, a.Comite, a.FechaSesion, a.NumeroActa, a.EnlaceActa, a.Texto, a.Responsable,
            a.FechaComprometidaOriginal, a.FechaComprometidaVigente, a.Reprogramaciones, a.Estado, a.FechaCumplimiento, a.Evidencia,
            a.ItemRelacionado, a.Migrado, a.FechaUltimaActualizacion, situacion, desvio, string.Join(" ", alertas), !cerrado, ev, ok, a.Fuente);
    }

    // ------------------------------------------------------------------ tablero de Calidad y Mejora Continua

    /// <summary>Calidad del dato de los tickets por responsable del seguimiento (RN-19), para el índice de toda la plataforma.</summary>
    public static List<FilaCumplimiento> CalidadTickets(IEnumerable<FilaTicket> tickets) =>
        tickets.GroupBy(t => t.DuenoSeguimiento ?? t.RegistradoPor)
            .Select(g => new FilaCumplimiento(g.Key, g.Key, g.Sum(t => t.CamposEvaluados), g.Sum(t => t.CamposCompletos),
                g.Sum(t => t.CamposEvaluados) == 0 ? null : (decimal)g.Sum(t => t.CamposCompletos) / g.Sum(t => t.CamposEvaluados), null))
            .ToList();

    public static BaseCalidad ArmarBase(Datos d, List<FilaCumplimiento> calidadTickets) =>
        new(d.Hoy, d.Cfg.DiasSinActualizar, d.Cfg.Num("umbral_calidad_dato", 0.9m),
            d.Items.Select(i => Fila(i, d)).ToList(), d.Acuerdos.Select(a => Fila(a, d)).ToList(), d.TicketsSeguridad, calidadTickets);

    public static TableroCalidad Armar(BaseCalidad b, string fuente, long? idCorte, DateTime? fechaCorte, string? tipoCorte, string? frente)
    {
        var items = b.Items.Where(i => frente is null || i.Frente == frente).ToList();
        var acuerdos = b.Acuerdos.Where(a => frente is null || a.Comite == frente).ToList();
        var fb = b with { Items = items, Acuerdos = acuerdos };
        string P(decimal? x) => x is null ? "—" : (x.Value * 100).ToString("0", Es) + " %";
        static decimal? Div(int a, int t) => t == 0 ? null : (decimal)a / t;
        static bool Cumplido(string s) => s.StartsWith("Cumplido");

        var acciones = items.Where(i => i.EsAccion).ToList();
        var accionesCerradas = acciones.Where(i => !i.Abierto && i.Estado != "Cancelado").ToList();
        var enPlazo = accionesCerradas.Count(i => i.Situacion is "Cumplido en fecha original" or "Cumplido en fecha reprogramada");
        var verificadas = items.Where(i => i.ResultadoVerificacion is "Eficaz" or "No eficaz").ToList();
        var eficaces = verificadas.Count(i => i.ResultadoVerificacion == "Eficaz");
        var hallazgosVencidosAltos = items.Count(i => i.TipoItem == "Hallazgo" && i.Abierto && i.Situacion == "Vencido" && i.Severidad is "Alta" or "Crítica");
        var cumplidos = acuerdos.Where(a => a.Estado == "Cumplido").ToList();
        var cumplidosEnPlazo = cumplidos.Count(a => a.Situacion is "Cumplido en fecha original" or "Cumplido en fecha reprogramada");
        var seguridadAbiertos = b.TicketsSeguridad.Where(t => ReglasTicket.Abierto(t.Estado)).ToList();
        var sinHallazgo = seguridadAbiertos.Count(t => t.IdHallazgo is null);
        var pendientesEficacia = items.Count(i => i.AlertaEficacia == "Pendiente de verificación de eficacia");
        var isoAbiertos = items.Count(i => i.Abierto && i.TipoItem == "Hallazgo" && !string.IsNullOrWhiteSpace(i.ControlIso));

        // Calidad del dato: ítems y acuerdos del frente más los tickets (como en la plantilla, sobre todos los módulos)
        var evaluados = items.Sum(i => i.CamposEvaluados) + acuerdos.Sum(a => a.CamposEvaluados) + (frente is null ? b.CalidadTickets.Sum(c => c.Evaluados) : 0);
        var completos = items.Sum(i => i.CamposCompletos) + acuerdos.Sum(a => a.CamposCompletos) + (frente is null ? b.CalidadTickets.Sum(c => c.Cumplidos) : 0);
        decimal? calidad = Div(completos, evaluados);
        var sinDefectos = items.Count(i => i.CamposEvaluados == i.CamposCompletos);

        var ind = new List<Indicador>
        {
            new("accionesEnPlazo", "Acciones cerradas en plazo (fecha vigente)", P(Div(enPlazo, accionesCerradas.Count)),
                accionesCerradas.Count == 0 ? "n" : Div(enPlazo, accionesCerradas.Count) >= 0.9m ? "g" : Div(enPlazo, accionesCerradas.Count) >= 0.75m ? "a" : "r",
                $"{enPlazo} de {accionesCerradas.Count} acciones cerradas", "items?tipo=accion"),
            new("eficacia", "Eficacia comprobada en la verificación", P(Div(eficaces, verificadas.Count)),
                verificadas.Count == 0 ? "n" : eficaces == verificadas.Count ? "g" : "a", $"{eficaces} eficaces de {verificadas.Count} verificadas", "items?eficacia=1"),
            new("hallazgosAltos", "Hallazgos vencidos de severidad alta (KRI)", hallazgosVencidosAltos.ToString(Es), hallazgosVencidosAltos == 0 ? "g" : "r",
                "Severidad Alta o Crítica, fecha vigente superada", "items?situacion=Vencido&tipo=Hallazgo"),
            new("acuerdos", "Acuerdos de comité cumplidos en plazo", P(Div(cumplidosEnPlazo, cumplidos.Count)),
                cumplidos.Count == 0 ? "n" : Div(cumplidosEnPlazo, cumplidos.Count) >= 0.9m ? "g" : "a",
                $"{cumplidosEnPlazo} de {cumplidos.Count} cumplidos · {acuerdos.Count(a => a.Situacion == "Vencido")} vencidos", "acuerdos"),
            new("seguridad", "Tickets marcados como posible incidente de seguridad", seguridadAbiertos.Count.ToString(Es), sinHallazgo > 0 ? "r" : "n",
                $"{sinHallazgo} sin hallazgo vinculado", "#seguridad"),
            new("eficaciaPendiente", "Acciones pendientes de verificación de eficacia", pendientesEficacia.ToString(Es), pendientesEficacia > 0 ? "a" : "g",
                "Terminadas sin resultado de la verificación", "items?eficacia=pendiente"),
            new("iso", "Hallazgos ISO/IEC 27001 abiertos", isoAbiertos.ToString(Es), "n", "Hallazgos abiertos con control del Anexo A vinculado", "items?tipo=Hallazgo"),
            new("calidad", "Índice de calidad del dato", P(calidad), calidad is null ? "n" : calidad >= b.UmbralCalidad ? "g" : "r",
                $"{completos} de {evaluados} campos obligatorios completos · umbral {P(b.UmbralCalidad)}", "#calidad")
        };

        // Excepciones: ítems y acuerdos con alertas, tickets de seguridad sin hallazgo
        var alertas = new List<AlertaCalidad>();
        foreach (var i in items.Where(x => x.Alertas.Length > 0 || x.AlertaEficacia is not null))
            alertas.Add(new AlertaCalidad(i.IdItem, i.Situacion == "Vencido" ? "Vencido" : i.Alertas.Contains("remediación") ? "Fuera de plazo" : i.AlertaEficacia is not null && i.Alertas.Length == 0 ? "Eficacia" : "Seguimiento",
                i.Situacion == "Vencido" || i.Alertas.Contains("remediación") || i.AlertaEficacia?.StartsWith("No eficaz") == true ? "r" : "a",
                $"{i.IdItem} · {i.Titulo}: {string.Join(" ", new[] { i.Alertas, i.AlertaEficacia }.Where(x => !string.IsNullOrEmpty(x)))}",
                i.DuenoSeguimiento, i.Frente, $"/items/{i.IdItem}"));
        foreach (var a in acuerdos.Where(x => x.Alertas.Length > 0))
            alertas.Add(new AlertaCalidad(a.IdAcuerdo, a.Situacion == "Vencido" ? "Acuerdo vencido" : "Acuerdo", a.Situacion == "Vencido" ? "r" : "a",
                $"{a.IdAcuerdo} · {a.Texto}: {a.Alertas}", a.Responsable, a.Comite, $"/acuerdos/{a.IdAcuerdo}"));
        if (frente is null or "Calidad y Mejora Continua")
            foreach (var t in seguridadAbiertos.Where(x => x.IdHallazgo is null))
                alertas.Add(new AlertaCalidad(t.IdTicket, "Seguridad", "r", $"{t.IdTicket} · {t.Descripcion}: posible incidente sin hallazgo vinculado",
                    "Juan Ramirez", "Calidad y Mejora Continua", $"/tickets/{t.IdTicket}"));

        // Paneles del prototipo
        string EstadoHallazgo(FilaItem i) => !i.Abierto ? "Cerrada" : i.Situacion == "Vencido" ? "Vencida"
            : i.Estado is "En curso" or "Bloqueado" ? "En implementación o verificación" : "Abierta";
        var hallazgos = items.Where(i => i.TipoItem == "Hallazgo" || i.EsAccion).ToList();
        var porOrigen = hallazgos.GroupBy(i => i.Origen ?? "(sin origen)")
            .Select(g => new FilaCumplimiento(g.Key, g.Key, g.Count(), g.Count(i => EstadoHallazgo(i) == "Cerrada"), null,
                string.Join(";", new[] { "Cerrada", "Abierta", "En implementación o verificación", "Vencida" }.Select(s => g.Count(i => EstadoHallazgo(i) == s)))))
            .OrderByDescending(x => x.Evaluados).ToList();
        string EstadoAcuerdo(FilaAcuerdo a) => Cumplido(a.Situacion) || a.Estado == "Cumplido" ? "Cumplido" : a.Situacion == "Vencido" ? "Vencido"
            : a.Estado == "En curso" ? "En curso" : a.Estado == "Dejado sin efecto" ? "Dejado sin efecto" : "Pendiente";
        var porFrente = acuerdos.GroupBy(a => a.Comite)
            .Select(g => new FilaCumplimiento(g.Key, g.Key, g.Count(), g.Count(a => EstadoAcuerdo(a) == "Cumplido"), null,
                string.Join(";", new[] { "Cumplido", "Pendiente", "En curso", "Vencido" }.Select(s => g.Count(a => EstadoAcuerdo(a) == s)))))
            .OrderBy(x => x.Nombre).ToList();
        var vencidos = items.Where(i => i.Abierto && (i.Situacion == "Vencido" || i.Alertas.Contains("remediación"))).ToList();
        var porSeveridad = new[] { "Crítica", "Alta", "Media", "Baja" }
            .Select(s => new FilaCumplimiento(s, s, vencidos.Count(i => i.Severidad == s), 0, null, null))
            .Append(new FilaCumplimiento("", "Sin severidad", vencidos.Count(i => i.Severidad is null), 0, null, null))
            .Where(x => x.Evaluados > 0).ToList();
        var origenTemas = items.GroupBy(i => i.Origen ?? "(sin origen)")
            .Select(g => new FilaCumplimiento(g.Key, g.Key, g.Count(), g.Count(i => i.Abierto), null, null))
            .OrderByDescending(x => x.Evaluados).ToList();
        var porResponsable = items.Select(i => (r: i.DuenoSeguimiento ?? "(sin dueño)", e: i.CamposEvaluados, c: i.CamposCompletos))
            .Concat(acuerdos.Select(a => (r: a.Responsable, e: a.CamposEvaluados, c: a.CamposCompletos)))
            .Concat(frente is null ? b.CalidadTickets.Select(t => (r: t.Nombre, e: t.Evaluados, c: t.Cumplidos)) : Enumerable.Empty<(string r, int e, int c)>())
            .GroupBy(x => x.r)
            .Select(g => new FilaCumplimiento(g.Key, g.Key, g.Sum(x => x.e), g.Sum(x => x.c), Div(g.Sum(x => x.c), g.Sum(x => x.e)), null))
            .OrderBy(x => x.Pct).ToList();
        var porModulo = new List<FilaCumplimiento>
        {
            new("items", "Ítems (MOD-08)", items.Sum(i => i.CamposEvaluados), items.Sum(i => i.CamposCompletos), Div(items.Sum(i => i.CamposCompletos), items.Sum(i => i.CamposEvaluados)), null),
            new("acuerdos", "Acuerdos (MOD-09)", acuerdos.Sum(a => a.CamposEvaluados), acuerdos.Sum(a => a.CamposCompletos), Div(acuerdos.Sum(a => a.CamposCompletos), acuerdos.Sum(a => a.CamposEvaluados)), null)
        };
        if (frente is null)
            porModulo.Add(new("tickets", "Tickets (MOD-05)", b.CalidadTickets.Sum(c => c.Evaluados), b.CalidadTickets.Sum(c => c.Cumplidos),
                Div(b.CalidadTickets.Sum(c => c.Cumplidos), b.CalidadTickets.Sum(c => c.Evaluados)), null));
        var defectos = new List<FilaCumplimiento>
        {
            new("sinDefectos", "Ítems sin defectos", items.Count, sinDefectos, Div(sinDefectos, items.Count), null)
        };

        var vencidosTotal = items.Count(i => i.Abierto && i.Situacion == "Vencido") + acuerdos.Count(a => a.Situacion == "Vencido");
        var titular = items.Count == 0 && acuerdos.Count == 0 ? "Aún no hay ítems ni acuerdos registrados."
            : $"{vencidosTotal} {(vencidosTotal == 1 ? "tema vencido" : "temas vencidos")} entre ítems y acuerdos" +
              (pendientesEficacia > 0 ? $"; {pendientesEficacia} {(pendientesEficacia == 1 ? "acción espera" : "acciones esperan")} su verificación de eficacia." : ".");

        return new TableroCalidad(fuente, idCorte, fechaCorte, tipoCorte, fb, ind, calidad, titular,
            alertas.OrderBy(x => x.Nivel == "r" ? 0 : 1).ThenBy(x => x.Id).ToList(),
            porOrigen, porFrente, porSeveridad, origenTemas, porResponsable, porModulo, defectos);
    }

    // ------------------------------------------------------------------ alertas por usuario (RF-ALE-03, parte de ítems y acuerdos)

    public static IEnumerable<Alerta> Alertas(Datos d, Func<string, bool> veFrente, string? nombre)
    {
        foreach (var i in d.Items)
        {
            var f = Fila(i, d);
            var propio = nombre is not null && (i.DuenoSeguimiento == nombre || i.Ejecutor == nombre);
            if (!(veFrente(i.Frente) || propio)) continue;
            if (f.Abierto && f.Alertas.Length > 0)
            {
                var tipo = f.Situacion == "Vencido" ? "Ítem vencido" : f.Alertas.Contains("remediación") ? "Vulnerabilidad fuera de plazo"
                    : f.Alertas.Contains("decisión") ? "Ítem por decidir" : "Ítem";
                yield return new Alerta(tipo, tipo is "Ítem vencido" or "Vulnerabilidad fuera de plazo" ? "r" : "a",
                    $"{i.IdItem} · {i.Titulo}: {f.Alertas}", null, i.DuenoSeguimiento, i.Frente, i.IdItem, $"/items/{i.IdItem}",
                    f.FechaComprometidaVigente ?? d.Hoy);
            }
            if (f.AlertaEficacia is not null)
                yield return new Alerta("Verificación de eficacia", f.AlertaEficacia.StartsWith("No eficaz") ? "r" : "a",
                    $"{i.IdItem} · {i.Titulo}: {f.AlertaEficacia}", null, i.DuenoSeguimiento, i.Frente, i.IdItem, $"/items/{i.IdItem}", d.Hoy);
        }
        foreach (var a in d.Acuerdos)
        {
            var f = Fila(a, d);
            if (!(veFrente(a.Comite) || (nombre is not null && a.Responsable == nombre)) || f.Alertas.Length == 0) continue;
            yield return new Alerta(f.Situacion == "Vencido" ? "Acuerdo vencido" : "Acuerdo", f.Situacion == "Vencido" ? "r" : "a",
                $"{a.IdAcuerdo} · {a.Texto}: {f.Alertas}", null, a.Responsable, a.Comite, a.IdAcuerdo, $"/acuerdos/{a.IdAcuerdo}",
                a.FechaComprometidaVigente ?? d.Hoy);
        }
    }
}
