using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>Fecha y hora de Lima (RNF-15): "hoy" para todos los cálculos.</summary>
public static class Reloj
{
    private static readonly TimeZoneInfo Lima = Buscar();

    private static TimeZoneInfo Buscar()
    {
        foreach (var id in new[] { "America/Lima", "SA Pacific Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.CreateCustomTimeZone("Lima", TimeSpan.FromHours(-5), "Lima", "Lima");
    }

    public static DateTime AhoraLima() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Lima);
    public static DateOnly Hoy() => DateOnly.FromDateTime(AhoraLima());

    /// <summary>UTC → hora de Lima (sin zona, para mostrar y calcular calendarios).</summary>
    public static DateTime ALima(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Lima);

    /// <summary>Hora de Lima → UTC (para guardar).</summary>
    public static DateTime AUtc(DateTime lima) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(lima, DateTimeKind.Unspecified), Lima);
}

/// <summary>Días hábiles (lunes a viernes, sin feriados), igual que DIAS.LAB / NETWORKDAYS de la plantilla.</summary>
public sealed class Calendario
{
    private readonly HashSet<DateOnly> _feriados;
    public Calendario(IEnumerable<DateOnly> feriados) => _feriados = feriados.ToHashSet();

    public bool EsHabil(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_feriados.Contains(d);
    public bool EsFeriado(DateOnly d) => _feriados.Contains(d);

    /// <summary>Días hábiles entre dos fechas, ambas incluidas. Si desde &gt; hasta, se cuentan en negativo como en Excel.</summary>
    public int DiasHabiles(DateOnly desde, DateOnly hasta)
    {
        if (desde > hasta) return -DiasHabiles(hasta, desde);
        var n = 0;
        for (var d = desde; d <= hasta; d = d.AddDays(1)) if (EsHabil(d)) n++;
        return n;
    }

    public IEnumerable<DateOnly> Habiles(DateOnly desde, DateOnly hasta)
    {
        for (var d = desde; d <= hasta; d = d.AddDays(1)) if (EsHabil(d)) yield return d;
    }

    public static DateOnly Lunes(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    public static DateOnly PrimerDia(DateOnly d) => new(d.Year, d.Month, 1);
    public static DateOnly UltimoDia(DateOnly d) => PrimerDia(d).AddMonths(1).AddDays(-1);
}

/// <summary>Parámetros que usan los cálculos (RF-ALE-06: los umbrales son parámetros, no constantes).</summary>
public sealed class Config
{
    private readonly Dictionary<string, string> _v;
    private Config(Dictionary<string, string> v) => _v = v;

    public static async Task<Config> CargarAsync(AppDbContext db, CancellationToken ct = default) =>
        new(await db.Parametros.AsNoTracking().ToDictionaryAsync(p => p.Clave, p => p.Valor, ct));

    public decimal Num(string clave, decimal porDefecto) =>
        _v.TryGetValue(clave, out var s) && decimal.TryParse(s.Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : porDefecto;

    public string Texto(string clave, string porDefecto) => _v.TryGetValue(clave, out var s) && s.Length > 0 ? s : porDefecto;

    public decimal HorasMes => Num("horas_referencia_mes", 160);
    public decimal Jornada => Num("jornada_referencia_horas", 8);
    public decimal MinimoRegistro => Num("horas_minimo_registro", 0.5m);
    public decimal Incremento => Num("horas_incremento_registro", 0.25m);
    public decimal MetaRegistro => Num("cumplimiento_registro_diario", 0.95m);
    public decimal UmbralOmisiones => Num("umbral_registro_omisiones", 0.8m);
    public decimal UmbralCargaAlta => Num("umbral_carga_alta", 0.85m);
    public int DiasSinActualizar => (int)Num("dias_sin_actualizacion", 7);
    public int SemanasCarga => Math.Clamp((int)Num("semanas_carga", 6), 1, 12);
    public decimal HorasSemanaEstandar => Num("horas_semanales_estandar", HorasMes / 4);

    /// <summary>RF-HT-03 / RN-08: mínimo 0,50 h y tramos de 0,25 h.</summary>
    public bool HorasValidas(decimal h) =>
        h >= MinimoRegistro && Incremento > 0 && Math.Round(h * 100) % Math.Round(Incremento * 100) == 0;
}

/// <summary>Valores calculados de una asignación (columnas V a AD de ASG_Asignaciones).</summary>
public record AsignacionCalc(
    decimal HhConsumidas, decimal Saldo, decimal? PctConsumido, int? DiasDesvio, string Situacion, string Alertas,
    bool Abierta, DateOnly? InicioCarga, DateOnly? FinCarga, decimal HhPorDiaHabil);

public static class Reglas
{
    public static readonly string[] EstadosAsignacion = { "Pendiente", "En proceso", "Terminado", "Suspendido", "Cancelado" };
    public static bool Cerrada(string estado) => estado is "Terminado" or "Cancelado";
    public static bool EnAlerta(string situacion) => situacion is "Vencida" or "En riesgo" or "Inicio atrasado";

    /// <summary>RF-ASG-05: mismas fórmulas que la plantilla v3.1 (columnas V a AD).</summary>
    public static AsignacionCalc Calcular(Asignacion a, decimal hhConsumidas, DateOnly hoy, Calendario cal, Config cfg)
    {
        var saldo = a.HhEstimada - hhConsumidas;
        decimal? pct = a.HhEstimada == 0 ? null : hhConsumidas / a.HhEstimada;

        // Días de desvío = cierre real (o estimado, o el mayor entre hoy y el plan) − cierre planificado (RN-14)
        var referencia = a.FCierreReal ?? a.FCierreEstimada ?? (hoy > a.FCierrePlan ? hoy : a.FCierrePlan);
        int? desvio = referencia.DayNumber - a.FCierrePlan.DayNumber;

        string situacion;
        if (Cerrada(a.Estado))
            situacion = a.FCierreReal is null ? a.Estado : a.FCierreReal <= a.FCierrePlan ? "Terminada a tiempo" : "Terminada con desvío";
        else
        {
            var limite = a.FCierreEstimada is { } e && e > a.FCierrePlan ? e : a.FCierrePlan;
            if (hoy > limite) situacion = "Vencida";
            else if (a.FCierreEstimada is { } est && est > a.FCierrePlan) situacion = "En riesgo";
            else if (a.FInicioReal is null && hoy > a.FInicioPlan) situacion = "Inicio atrasado";
            else situacion = "En plazo";
        }

        var alertas = new List<string>();
        var abierta = !Cerrada(a.Estado);
        if (abierta)
        {
            if (EnAlerta(situacion)) alertas.Add(situacion + ".");
            if (a.HhEstimada > 0 && hhConsumidas > a.HhEstimada) alertas.Add("H/H consumidas superan la estimada.");
            if (a.FCierreEstimada is { } fe && fe > a.FCierrePlan && string.IsNullOrWhiteSpace(a.MotivoReprogramacion)) alertas.Add("Reprogramada sin motivo.");
            if (hoy.DayNumber - a.FechaUltimaActualizacion.DayNumber > cfg.DiasSinActualizar) alertas.Add("Sin actualizar.");
        }

        // Carga (RN-13): saldo repartido en días hábiles entre el inicio para la carga y el cierre estimado
        DateOnly? ini = null, fin = null;
        decimal porDia = 0;
        if (abierta)
        {
            var inicioBase = a.FInicioReal ?? a.FInicioPlan;
            ini = hoy > inicioBase ? hoy : inicioBase;
            var cierre = a.FCierreEstimada ?? a.FCierrePlan;
            fin = cierre > ini.Value ? cierre : ini.Value;
            porDia = Math.Max(0, saldo) / Math.Max(1, cal.DiasHabiles(ini.Value, fin.Value));
        }

        return new AsignacionCalc(hhConsumidas, saldo, pct, desvio, situacion, string.Join(" ", alertas), abierta, ini, fin, porDia);
    }

    /// <summary>H/H pendientes de una asignación que caen en la semana que empieza el lunes indicado (fórmula de CAR_Carga).</summary>
    public static decimal HorasEnSemana(AsignacionCalc c, DateOnly lunes)
    {
        if (c.InicioCarga is not { } ini || c.FinCarga is not { } fin || c.HhPorDiaHabil == 0) return 0;
        var viernes = lunes.AddDays(4);
        var desde = ini > lunes ? ini : lunes;
        var hasta = fin < viernes ? fin : viernes;
        var dias = hasta.DayNumber - desde.DayNumber + 1;
        return dias > 0 ? dias * c.HhPorDiaHabil : 0;
    }

    public static string SituacionCarga(decimal? pct, Config cfg) =>
        pct is null ? "" : pct > 1 ? "Sobreasignado" : pct >= cfg.UmbralCargaAlta ? "Carga alta" : "Disponible";

    public static string SituacionRegistro(decimal? pct, Config cfg) =>
        pct is null ? "" : pct >= cfg.MetaRegistro ? "Al día" : pct >= cfg.UmbralOmisiones ? "Con omisiones" : "Crítico";

    // ---------------- Hoja de Tareas: columnas derivadas (RF-HT-05, RN-09, RN-10) ----------------

    public static string TipoRegistro(string codigo)
    {
        var c = codigo.Trim().ToUpperInvariant();
        if (c.Length == 0 || c == "N/A") return "Sin código (usar ADM-)";
        if (c.StartsWith("ADM-")) return "Actividad administrativa";
        if (c.StartsWith("TCK-")) return "Ticket";
        if (c.StartsWith("RQ-")) return "Requerimiento";
        if (c.StartsWith("ACT-")) return "Actividad de proyecto";
        if (c.StartsWith("ITM-")) return "Ítem";
        return "Otro código";
    }

    public static string TipoTrabajo(string codigo) => TipoRegistro(codigo) switch
    {
        "Ticket" => "Ticket",
        "Requerimiento" => "Requerimiento",
        "Actividad de proyecto" => "Actividad de proyecto",
        "Ítem" => "Ítem",
        _ => ""
    };

    public static string Naturaleza(string codigo) => TipoRegistro(codigo) is "Actividad administrativa" or "Sin código (usar ADM-)" ? "Administrativa" : "Operativa";

    public static string Categoria(string codigo, Trabajo? t) => TipoRegistro(codigo) switch
    {
        "Actividad administrativa" or "Sin código (usar ADM-)" => "Administrativa",
        "Ticket" => "Ticket – " + (t?.Frente ?? "sin frente"),
        "Ítem" => "Ítem – " + (t?.Frente ?? "sin frente"),
        "Actividad de proyecto" => (t?.IdAgrupador ?? "").StartsWith("OPS-") ? "Operación recurrente" : "Proyecto",
        "Requerimiento" => "Requerimiento (backlog del cliente)",
        _ => "Otro"
    };

    /// <summary>Grupo del gráfico "En qué se fueron las horas del mes" del prototipo v3.1.</summary>
    public static string GrupoHoras(string codigo, bool planificada) =>
        planificada ? "Planificadas"
        : TipoRegistro(codigo) == "Ticket" ? "Tickets no planificados"
        : Naturaleza(codigo) == "Administrativa" ? "Administrativas (ADM-)"
        : "Otras no planificadas";

    public static string IdHt(long id) => "HT-" + id.ToString("000000", CultureInfo.InvariantCulture);
}
