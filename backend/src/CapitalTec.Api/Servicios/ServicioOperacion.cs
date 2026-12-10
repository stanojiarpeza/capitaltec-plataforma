using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// MOD-10 · Disponibilidad y uptime (RF-UPT-01 a 05, RN-15, RN-16) y MOD-11 · Bolsa mensual de horas
// (RF-BOL-01 a 03, RN-12). Mismas fórmulas que REG_Disponibilidad, UPT_Uptime, BOL_Bolsa y
// REP_Bolsa_Cliente de la plantilla v3.1.
// =====================================================================================

/// <summary>Evento (tramo) de indisponibilidad, con horas de Lima.</summary>
public record FilaEvento(
    string IdEvento, string IdServidor, string IdCliente, string? Cliente, DateTime Inicio, DateTime Fin, string Tipo, string Causa,
    string? IdTicket, string? RegistradoPor, string Origen, string? IdEventoOriginal, int DuracionMin, DateOnly Mes, bool Anulado,
    string? MotivoAnulacion);

/// <summary>Uptime de un servidor en un mes (una fila de UPT_Uptime).</summary>
public record FilaUptime(
    DateOnly Mes, string IdServidor, string IdCliente, string? Cliente, string? Funcion, decimal Sla, bool ExcluyeMantenimiento,
    int? MinutosPeriodo, int MinutosPlanificadosExcluidos, int MinutosIndisponibilidad, decimal? Uptime, bool? Cumple,
    int MinutosPermitidos, int? Margen, string Situacion, int Eventos, bool MesEnCurso);

/// <summary>Ticket de Mantenimiento y Soporte frente a la bolsa de su cliente (columnas BN a BR de MAT_Tickets).</summary>
public record FilaBolsaTicket(
    string IdCliente, DateOnly MesReporte, string IdTicket, string? Tipo, string? Prioridad, string Descripcion, DateTime? FechaAtencion,
    DateTime? FechaCierre, string Estado, decimal Horas, decimal? Acumulado, decimal? Dentro, decimal? Adicional, string Calificacion);

/// <summary>Bolsa de un cliente en un mes (una fila de BOL_Bolsa).</summary>
public record FilaBolsa(
    DateOnly Mes, string IdCliente, string Cliente, decimal Bolsa, decimal HorasComputadas, decimal Dentro, decimal Adicionales,
    decimal Saldo, decimal? PctConsumo, int TicketsCerrados, int PendientesCierre, string Situacion, string? Regla);

/// <summary>Base de disponibilidad y bolsa: es lo que guarda un corte (seis meses hasta el mes consultado).</summary>
public record BaseOperacion(DateOnly Mes, DateTime AhoraLima, decimal UmbralRiesgo, decimal UmbralBolsa,
    List<FilaUptime> Uptime, List<FilaEvento> Eventos, List<FilaBolsa> Bolsa, List<FilaBolsaTicket> BolsaTickets);

public static class ReglasOperacion
{
    public const string NoPlanificada = "No planificada";
    public const string Mantenimiento = "Mantenimiento planificado notificado";
    public static readonly string[] TiposEvento = { NoPlanificada, Mantenimiento };
    public const string FrenteBolsa = "Mantenimiento y Soporte";

    public static int Minutos(DateTime inicio, DateTime fin) =>
        (int)Math.Round((fin - inicio).TotalMinutes, MidpointRounding.AwayFromZero);

    /// <summary>RF-UPT-04 · Divide [inicio, fin) (hora de Lima) en tramos que no cruzan de un mes a otro.</summary>
    public static List<(DateTime Inicio, DateTime Fin)> Tramos(DateTime inicio, DateTime fin)
    {
        var lista = new List<(DateTime, DateTime)>();
        var a = inicio;
        while (a < fin)
        {
            var corte = new DateTime(a.Year, a.Month, 1).AddMonths(1);
            var b = fin < corte ? fin : corte;
            lista.Add((a, b));
            a = b;
        }
        return lista;
    }

    /// <summary>RN-16 · Situación según el margen restante.</summary>
    public static string Situacion(int? margen, int permitidos, decimal umbralRiesgo) =>
        margen is null ? "Sin datos" : margen < 0 ? "Incumple" : margen < permitidos * umbralRiesgo ? "En riesgo" : "Cumple";

    /// <summary>Situación de la bolsa (BOL_Bolsa).</summary>
    public static string SituacionBolsa(decimal bolsa, decimal horas, decimal umbral) =>
        horas > bolsa ? "Con horas adicionales" : horas >= umbral * bolsa ? "Bolsa casi agotada" : "Dentro de la bolsa";
}

public class ServicioOperacion
{
    private readonly AppDbContext _db;
    public ServicioOperacion(AppDbContext db) => _db = db;

    public sealed class Datos
    {
        public required DateTime AhoraLima { get; init; }
        public required Config Cfg { get; init; }
        public required List<Servidor> Servidores { get; init; }
        public required List<EventoDisponibilidad> Eventos { get; init; }
        public required Dictionary<string, Cliente> Clientes { get; init; }
    }

    public async Task<Datos> CargarAsync(DateTime? ahoraLima = null, CancellationToken ct = default) => new()
    {
        AhoraLima = ahoraLima ?? Reloj.AhoraLima(),
        Cfg = await Config.CargarAsync(_db, ct),
        Servidores = await _db.Servidores.AsNoTracking().OrderBy(s => s.IdCliente).ThenBy(s => s.IdServidor).ToListAsync(ct),
        Eventos = await _db.EventosDisponibilidad.AsNoTracking().OrderBy(e => e.InicioUtc).ToListAsync(ct),
        Clientes = await _db.Clientes.AsNoTracking().ToDictionaryAsync(c => c.IdCliente, ct)
    };

    public static FilaEvento Fila(EventoDisponibilidad e, Datos d)
    {
        var srv = d.Servidores.FirstOrDefault(s => s.IdServidor == e.IdServidor);
        var idCli = srv?.IdCliente ?? "";
        var ini = Reloj.ALima(e.InicioUtc);
        var fin = Reloj.ALima(e.FinUtc);
        return new FilaEvento(e.IdEvento, e.IdServidor, idCli, d.Clientes.TryGetValue(idCli, out var c) ? c.Nombre : null, ini, fin, e.Tipo,
            e.Causa, e.IdTicket, e.RegistradoPor, e.Origen, e.IdEventoOriginal, ReglasOperacion.Minutos(ini, fin),
            new DateOnly(ini.Year, ini.Month, 1), e.Anulado, e.MotivoAnulacion);
    }

    /// <summary>RN-15 y RN-16 · Uptime de un servidor en un mes (UPT_Uptime).</summary>
    public static FilaUptime Uptime(Servidor s, DateOnly mes, List<FilaEvento> eventos, Datos d)
    {
        var umbral = d.Cfg.Num("uptime_umbral_riesgo", 0.25m);
        var inicio = mes.ToDateTime(TimeOnly.MinValue);
        var finMes = inicio.AddMonths(1);
        var sla = s.SlaUptimePct / 100m;
        var delMes = eventos.Where(e => !e.Anulado && e.IdServidor == s.IdServidor && e.Mes == mes).ToList();
        int? periodo = inicio > d.AhoraLima ? null : ReglasOperacion.Minutos(inicio, finMes < d.AhoraLima ? finMes : d.AhoraLima);
        var planificados = delMes.Where(e => e.Tipo == ReglasOperacion.Mantenimiento).Sum(e => e.DuracionMin);
        var noPlanificados = delMes.Where(e => e.Tipo == ReglasOperacion.NoPlanificada).Sum(e => e.DuracionMin);
        var excluidos = s.ExcluyeMantenimientoPlanificado ? planificados : 0;
        // Si el contrato no permite excluir el mantenimiento, cuenta como indisponibilidad
        var indisponible = noPlanificados + (s.ExcluyeMantenimientoPlanificado ? 0 : planificados);
        decimal? uptime = periodo is null || periodo - excluidos <= 0 ? null
            : (decimal)(periodo.Value - excluidos - indisponible) / (periodo.Value - excluidos);
        var permitidos = (int)Math.Round((decimal)(finMes - inicio).TotalMinutes * (1 - sla), MidpointRounding.AwayFromZero);
        int? margen = periodo is null ? null : permitidos - indisponible;
        var enCurso = d.AhoraLima >= inicio && d.AhoraLima < finMes;
        return new FilaUptime(mes, s.IdServidor, s.IdCliente, d.Clientes.TryGetValue(s.IdCliente, out var c) ? c.Nombre : null, s.Funcion,
            sla, s.ExcluyeMantenimientoPlanificado, periodo, excluidos, indisponible, uptime is null ? null : Math.Round(uptime.Value, 6),
            uptime is null ? null : uptime >= sla, permitidos, margen, ReglasOperacion.Situacion(margen, permitidos, umbral), delMes.Count, enCurso);
    }

    /// <summary>
    /// RN-12 · Calificación de los tickets de Mantenimiento y Soporte frente a la bolsa de su cliente: en el mes de su cierre
    /// y en orden cronológico de cierre; agotado el saldo, el resto son horas adicionales; atendidos sin cierre, pendientes.
    /// </summary>
    public static List<FilaBolsaTicket> TicketsBolsa(ServicioTickets.Datos dt)
    {
        var lista = new List<FilaBolsaTicket>();
        var tickets = dt.Tickets.Where(t => t.Frente == ReglasOperacion.FrenteBolsa).ToList();
        foreach (var g in tickets.GroupBy(t => t.IdCliente))
        {
            var bolsa = dt.Clientes.TryGetValue(g.Key, out var cli) ? cli.BolsaMensualHoras ?? 0 : 0;
            decimal Hh(Ticket t) => dt.HhPorCodigo.TryGetValue(t.IdTicket.ToUpperInvariant(), out var h) ? h : 0;
            DateOnly Mes(DateTime utc) { var l = Reloj.ALima(utc); return new DateOnly(l.Year, l.Month, 1); }

            // Cerrados: acumulado por mes de cierre en orden cronológico de cierre
            foreach (var mes in g.Where(x => x.FechaCierreUtc is not null).GroupBy(x => Mes(x.FechaCierreUtc!.Value)))
            {
                decimal acumulado = 0;
                foreach (var t in mes.OrderBy(x => x.FechaCierreUtc).ThenBy(x => x.IdTicket))
                {
                    var h = Hh(t);
                    if (bolsa <= 0)
                    {
                        lista.Add(FilaT(t, mes.Key, h, null, null, null, "Sin bolsa contratada"));
                        continue;
                    }
                    acumulado += h;
                    var dentro = Math.Max(0, Math.Min(h, bolsa - (acumulado - h)));
                    var adicional = h - dentro;
                    var calif = adicional == 0 ? "Dentro de la bolsa" : dentro > 0 ? "Parcial: bolsa y adicional" : "Horas adicionales";
                    lista.Add(FilaT(t, mes.Key, h, acumulado, dentro, adicional, calif));
                }
            }
            // Atendidos sin cierre: aún no computan; se reportan en el mes de su atención
            foreach (var t in g.Where(x => x.FechaCierreUtc is null && x.FechaAtencionUtc is not null))
                lista.Add(FilaT(t, Mes(t.FechaAtencionUtc!.Value), Hh(t), null, null, null,
                    bolsa <= 0 ? "Sin bolsa contratada" : "Pendiente de cierre (aún no computa)"));
        }
        return lista.OrderBy(x => x.IdCliente).ThenBy(x => x.MesReporte).ThenBy(x => x.FechaCierre is null).ThenBy(x => x.FechaCierre)
            .ThenBy(x => x.IdTicket).ToList();

        FilaBolsaTicket FilaT(Ticket t, DateOnly mes, decimal h, decimal? acum, decimal? dentro, decimal? adicional, string calif) =>
            new(t.IdCliente, mes, t.IdTicket, t.TipoTicket, t.Prioridad, t.Descripcion,
                t.FechaAtencionUtc is null ? null : Reloj.ALima(t.FechaAtencionUtc.Value),
                t.FechaCierreUtc is null ? null : Reloj.ALima(t.FechaCierreUtc.Value), t.Estado, h, acum, dentro, adicional, calif);
    }

    /// <summary>Bolsa de un cliente en un mes (BOL_Bolsa).</summary>
    public static FilaBolsa Bolsa(Cliente c, DateOnly mes, List<FilaBolsaTicket> tickets, decimal umbral)
    {
        var bolsa = c.BolsaMensualHoras ?? 0;
        var del = tickets.Where(t => t.IdCliente == c.IdCliente && t.MesReporte == mes).ToList();
        var cerrados = del.Where(t => t.FechaCierre is not null).ToList();
        var horas = cerrados.Sum(t => t.Horas);
        return new FilaBolsa(mes, c.IdCliente, c.Nombre, bolsa, horas, Math.Min(bolsa, horas), Math.Max(0, horas - bolsa),
            Math.Max(0, bolsa - horas), bolsa == 0 ? null : Math.Round(horas / bolsa, 4), cerrados.Count, del.Count(t => t.FechaCierre is null),
            ReglasOperacion.SituacionBolsa(bolsa, horas, umbral), c.ReglaBolsa);
    }

    /// <summary>Base de los seis meses que terminan en <paramref name="mes"/> (RF-UPT-05).</summary>
    public static BaseOperacion ArmarBase(Datos d, ServicioTickets.Datos? dt, DateOnly mes)
    {
        mes = Calendario.PrimerDia(mes);
        var meses = Enumerable.Range(0, 6).Select(i => mes.AddMonths(i - 5)).ToList();
        var eventos = d.Eventos.Select(e => Fila(e, d)).Where(e => meses.Contains(e.Mes)).ToList();
        var uptime = d.Servidores.Where(s => s.Activo)
            .SelectMany(s => meses.Select(m => Uptime(s, m, eventos, d))).ToList();
        var umbralBolsa = d.Cfg.Num("bolsa_umbral_casi_agotada", 0.85m);
        var tb = (dt is null ? new List<FilaBolsaTicket>() : TicketsBolsa(dt)).Where(t => meses.Contains(t.MesReporte)).ToList();
        var bolsas = d.Clientes.Values.Where(c => (c.BolsaMensualHoras ?? 0) > 0).OrderBy(c => c.IdCliente)
            .SelectMany(c => meses.Select(m => Bolsa(c, m, tb, umbralBolsa))).ToList();
        return new BaseOperacion(mes, d.AhoraLima, d.Cfg.Num("uptime_umbral_riesgo", 0.25m), umbralBolsa, uptime, eventos, bolsas, tb);
    }

    // ------------------------------------------------------------------ indicadores para los tableros

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    public static string Pct(decimal? v, string formato = "0.00") => v is null ? "—" : (v.Value * 100).ToString(formato, Es) + " %";

    /// <summary>Indicadores de disponibilidad del tablero de Infraestructura (mes de la base).</summary>
    public static List<Indicador> IndicadoresInfra(BaseOperacion b)
    {
        var mes = b.Uptime.Where(u => u.Mes == b.Mes && u.Uptime is not null).ToList();
        decimal? prom = mes.Count == 0 ? null : mes.Average(u => u.Uptime!.Value);
        var cumplen = mes.Count(u => u.Cumple == true);
        var incumplen = mes.Count(u => u.Situacion == "Incumple");
        var riesgo = mes.Count(u => u.Situacion == "En riesgo");
        return new List<Indicador>
        {
            new("disponibilidad", "Disponibilidad promedio del mes", Pct(prom), prom is null ? "n" : incumplen > 0 ? "r" : riesgo > 0 ? "a" : "g",
                $"Promedio del uptime de {mes.Count} servidores (RN-15)", "disponibilidad"),
            new("uptimeSla", "Servidores que cumplen el SLA de uptime", mes.Count == 0 ? "—" : $"{cumplen} de {mes.Count}",
                incumplen > 0 ? "r" : riesgo > 0 ? "a" : mes.Count == 0 ? "n" : "g",
                $"{incumplen} incumplen · {riesgo} en riesgo (margen menor al {Pct(b.UmbralRiesgo, "0")})", "disponibilidad"),
            new("respaldos", "Respaldos exitosos", "Sin fuente", "n",
                "La herramienta de respaldos aún no está definida (actividad A48); se mostrará al integrarla", null)
        };
    }

    /// <summary>Indicador de bolsa del tablero de Mantenimiento y Soporte (mes de la base).</summary>
    public static List<Indicador> IndicadoresBolsa(BaseOperacion b)
    {
        var mes = b.Bolsa.Where(x => x.Mes == b.Mes).ToList();
        var adicionales = mes.Sum(x => x.Adicionales);
        var con = mes.Count(x => x.Adicionales > 0);
        var casi = mes.Count(x => x.Situacion == "Bolsa casi agotada");
        return new List<Indicador>
        {
            new("bolsa", "Horas consumidas de la bolsa mensual", $"{mes.Sum(x => x.Dentro).ToString("0.##", Es)} de {mes.Sum(x => x.Bolsa).ToString("0.##", Es)} h",
                con > 0 ? "r" : casi > 0 ? "a" : "g", $"{mes.Count} clientes con bolsa · {casi} casi agotada", "bolsa"),
            new("adicionales", "Horas adicionales del mes", adicionales.ToString("0.##", Es) + " h", adicionales > 0 ? "r" : "g",
                $"{con} {(con == 1 ? "cliente" : "clientes")} con horas adicionales (se reportan; la facturación está fuera del alcance)", "bolsa")
        };
    }

    /// <summary>RF-ALE-03 · Alertas de uptime (en riesgo o incumple) y de bolsa (casi agotada o con horas adicionales) del mes en curso.</summary>
    public static IEnumerable<Alerta> Alertas(BaseOperacion b, bool veInfra, bool veSoporte)
    {
        var hoy = DateOnly.FromDateTime(b.AhoraLima);
        if (veInfra)
            foreach (var u in b.Uptime.Where(u => u.Mes == b.Mes && u.Situacion is "Incumple" or "En riesgo"))
                yield return new Alerta(u.Situacion == "Incumple" ? "Uptime incumple el SLA" : "Uptime en riesgo", u.Situacion == "Incumple" ? "r" : "a",
                    $"{u.IdServidor} · {u.Cliente}: uptime {Pct(u.Uptime, "0.000")} frente a {Pct(u.Sla, "0.0##")}; margen {u.Margen} min de {u.MinutosPermitidos}",
                    null, null, "Infraestructura", u.IdServidor, $"/disponibilidad?servidor={u.IdServidor}", hoy);
        if (veSoporte)
            foreach (var x in b.Bolsa.Where(x => x.Mes == b.Mes && x.Situacion != "Dentro de la bolsa"))
                yield return new Alerta(x.Situacion == "Con horas adicionales" ? "Bolsa con horas adicionales" : "Bolsa casi agotada",
                    x.Situacion == "Con horas adicionales" ? "r" : "a",
                    $"{x.IdCliente} · {x.Cliente}: {x.HorasComputadas.ToString("0.##", Es)} h de {x.Bolsa.ToString("0.##", Es)} h ({Pct(x.PctConsumo, "0")})",
                    null, null, ReglasOperacion.FrenteBolsa, x.IdCliente, $"/bolsa?cliente={x.IdCliente}&mes={x.Mes:yyyy-MM}", hoy);
    }
}
