using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record EventoDto(string IdServidor, DateTime Inicio, DateTime Fin, string Tipo, string Causa, string? IdTicket);
public record EditarEventoDto(string Tipo, string Causa, string? IdTicket);
public record AnularEventoDto(string Motivo);

internal static class MesConsulta
{
    public static DateOnly De(string? mes, DateOnly porDefecto) =>
        DateOnly.TryParseExact((mes ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : Calendario.PrimerDia(porDefecto);
}

/// <summary>MOD-10 · Disponibilidad y uptime (P-13): eventos de indisponibilidad y uptime mensual por servidor.</summary>
[ApiController]
[Route("api/disponibilidad")]
[Authorize(Policy = Politicas.LeerDisponibilidad)]
public class DisponibilidadController : ControllerBase
{
    private const string Infra = "Infraestructura";
    private readonly AppDbContext _db;
    private readonly ServicioOperacion _svc;
    private readonly Auditor _auditor;

    public DisponibilidadController(AppDbContext db, ServicioOperacion svc, Auditor auditor)
    {
        _db = db;
        _svc = svc;
        _auditor = auditor;
    }

    /// <summary>Uptime de los seis meses que terminan en el mes pedido y eventos de esos meses (RF-UPT-03, RF-UPT-05).</summary>
    [HttpGet]
    public async Task<IActionResult> Consultar(string? mes, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var b = ServicioOperacion.ArmarBase(d, null, MesConsulta.De(mes, DateOnly.FromDateTime(d.AhoraLima)));
        return Ok(new
        {
            b.Mes, b.UmbralRiesgo, b.Uptime, b.Eventos,
            indicadores = ServicioOperacion.IndicadoresInfra(b),
            puedeRegistrar = q.EsLider && q.Frentes.Contains(Infra)
        });
    }

    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones(CancellationToken ct) => Ok(new
    {
        servidores = await _db.Servidores.AsNoTracking().Where(s => s.Activo).OrderBy(s => s.IdServidor)
            .Select(s => new { s.IdServidor, s.IdCliente, s.Funcion, s.SlaUptimePct, s.ExcluyeMantenimientoPlanificado }).ToListAsync(ct),
        tipos = ReglasOperacion.TiposEvento
    });

    /// <summary>RF-UPT-01 y RF-UPT-04 · Registra un evento; si cruza de un mes a otro se guarda en tramos.</summary>
    [HttpPost("eventos")]
    public async Task<IActionResult> Crear([FromBody] EventoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.EsLider && q.Frentes.Contains(Infra)))
            return BadRequest(new ErrorDto("Registra eventos de disponibilidad el líder de Infraestructura (FSD, sección 7)."));
        var error = await ValidarAsync(dto.Tipo, dto.Causa, dto.IdTicket, ct);
        if (error is not null) return BadRequest(new ErrorDto(error));
        var srv = await _db.Servidores.AsNoTracking().FirstOrDefaultAsync(s => s.IdServidor == dto.IdServidor, ct);
        if (srv is null || !srv.Activo) return BadRequest(new ErrorDto("El servidor no existe o está inactivo."));
        var ini = new DateTime(dto.Inicio.Year, dto.Inicio.Month, dto.Inicio.Day, dto.Inicio.Hour, dto.Inicio.Minute, 0);
        var fin = new DateTime(dto.Fin.Year, dto.Fin.Month, dto.Fin.Day, dto.Fin.Hour, dto.Fin.Minute, 0);
        if (fin <= ini) return BadRequest(new ErrorDto("El fin debe ser posterior al inicio (RF-UPT-01)."));
        if (fin > Reloj.AhoraLima().AddMinutes(1)) return BadRequest(new ErrorDto("El evento no puede terminar en el futuro: regístrelo cuando termine."));
        var iniUtc = Reloj.AUtc(ini);
        var finUtc = Reloj.AUtc(fin);
        var cruce = await _db.EventosDisponibilidad.AsNoTracking()
            .FirstOrDefaultAsync(e => !e.Anulado && e.IdServidor == dto.IdServidor && e.InicioUtc < finUtc && e.FinUtc > iniUtc, ct);
        if (cruce is not null)
            return BadRequest(new ErrorDto($"Se cruza con el evento {cruce.IdEvento} del mismo servidor; corrija o anule ese evento para no contar dos veces."));

        var tramos = ReglasOperacion.Tramos(ini, fin);
        string? primero = null;
        var ids = new List<string>();
        foreach (var (a, b) in tramos)
        {
            var id = await Correlativos.SiguienteEventoAsync(_db, ct);
            primero ??= id;
            ids.Add(id);
            _db.EventosDisponibilidad.Add(new EventoDisponibilidad
            {
                IdEvento = id, IdServidor = dto.IdServidor, InicioUtc = Reloj.AUtc(a), FinUtc = Reloj.AUtc(b), Tipo = dto.Tipo,
                Causa = dto.Causa.Trim(), IdTicket = Nulo(dto.IdTicket), RegistradoPor = q.NombreCompleto, Origen = "Manual",
                IdEventoOriginal = id == primero ? null : primero
            });
        }
        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            ids,
            mensaje = ids.Count == 1 ? $"Evento {ids[0]} registrado ({ReglasOperacion.Minutos(ini, fin)} min)."
                : $"El evento cruza de un mes a otro: se registró en {ids.Count} tramos ({string.Join(", ", ids)}) (RF-UPT-04)."
        });
    }

    /// <summary>Corrige tipo, causa o ticket. Para cambiar las horas, se anula y se registra de nuevo (queda el historial).</summary>
    [HttpPut("eventos/{id}")]
    public async Task<IActionResult> Editar(string id, [FromBody] EditarEventoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.EsLider && q.Frentes.Contains(Infra))) return BadRequest(new ErrorDto("Corrige eventos el líder de Infraestructura."));
        var e = await _db.EventosDisponibilidad.FindAsync(new object[] { id }, ct);
        if (e is null) return NotFound(new ErrorDto("El evento no existe."));
        if (e.Anulado) return BadRequest(new ErrorDto("El evento está anulado."));
        var error = await ValidarAsync(dto.Tipo, dto.Causa, dto.IdTicket, ct);
        if (error is not null) return BadRequest(new ErrorDto(error));
        // Los tramos de un mismo evento se corrigen juntos
        var raiz = e.IdEventoOriginal ?? e.IdEvento;
        var tramos = await _db.EventosDisponibilidad.Where(x => x.IdEvento == raiz || x.IdEventoOriginal == raiz).ToListAsync(ct);
        foreach (var t in tramos)
        {
            t.Tipo = dto.Tipo;
            t.Causa = dto.Causa.Trim();
            t.IdTicket = Nulo(dto.IdTicket);
        }
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    [HttpPost("eventos/{id}/anular")]
    public async Task<IActionResult> Anular(string id, [FromBody] AnularEventoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.EsLider && q.Frentes.Contains(Infra))) return BadRequest(new ErrorDto("Anula eventos el líder de Infraestructura."));
        if (string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("Indique el motivo de la anulación."));
        var e = await _db.EventosDisponibilidad.FindAsync(new object[] { id }, ct);
        if (e is null) return NotFound(new ErrorDto("El evento no existe."));
        var raiz = e.IdEventoOriginal ?? e.IdEvento;
        var tramos = await _db.EventosDisponibilidad.Where(x => x.IdEvento == raiz || x.IdEventoOriginal == raiz).ToListAsync(ct);
        foreach (var t in tramos)
        {
            t.Anulado = true;
            t.MotivoAnulacion = dto.Motivo.Trim();
        }
        await _db.SaveChangesAsync(ct);
        await _auditor.RegistrarAsync("Anular", nameof(EventoDisponibilidad), raiz, $"{tramos.Count} tramo(s) · {dto.Motivo.Trim()}");
        return Ok();
    }

    private async Task<string?> ValidarAsync(string tipo, string causa, string? idTicket, CancellationToken ct)
    {
        if (!ReglasOperacion.TiposEvento.Contains(tipo)) return "El tipo es \"No planificada\" o \"Mantenimiento planificado notificado\".";
        if (string.IsNullOrWhiteSpace(causa)) return "Indique la causa del evento.";
        if (causa.Trim().Length > 500) return "La causa admite hasta 500 caracteres.";
        if (Nulo(idTicket) is { } t && !await _db.Tickets.AnyAsync(x => x.IdTicket == t, ct)) return $"El ticket {t} no existe.";
        return null;
    }

    private static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToUpperInvariant();
}

/// <summary>MOD-11 · Bolsa mensual de horas (P-14): cómputo por cliente y mes (RN-12) y reporte exportable (RF-BOL-03).</summary>
[ApiController]
[Route("api/bolsa")]
[Authorize(Policy = Politicas.LeerBolsa)]
public class BolsaController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioOperacion _svc;
    private readonly ServicioTickets _tck;

    public BolsaController(AppDbContext db, ServicioOperacion svc, ServicioTickets tck)
    {
        _db = db;
        _svc = svc;
        _tck = tck;
    }

    [HttpGet]
    public async Task<IActionResult> Consultar(string? cliente, string? mes, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.VeTodo || q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Contains(ReglasOperacion.FrenteBolsa))))
            return BadRequest(new ErrorDto("Ve la bolsa de horas el líder de Mantenimiento y Soporte, la mesa de ayuda, la Gerencia, el coordinador y el administrador."));
        var d = await _svc.CargarAsync(ct: ct);
        var dt = await _tck.CargarAsync(ct: ct);
        var m = MesConsulta.De(mes, DateOnly.FromDateTime(d.AhoraLima));
        var b = ServicioOperacion.ArmarBase(d, dt, m);
        var clientes = d.Clientes.Values.Where(c => (c.BolsaMensualHoras ?? 0) > 0).OrderBy(c => c.IdCliente)
            .Select(c => new { c.IdCliente, c.Nombre, c.BolsaMensualHoras, c.ReglaBolsa }).ToList();
        var sel = cliente ?? clientes.FirstOrDefault()?.IdCliente;
        return Ok(new
        {
            mes = m,
            clientes,
            cliente = sel,
            resumen = b.Bolsa.Where(x => x.Mes == m).ToList(),
            bolsa = b.Bolsa.FirstOrDefault(x => x.Mes == m && x.IdCliente == sel),
            serie = b.Bolsa.Where(x => x.IdCliente == sel).OrderBy(x => x.Mes).ToList(),
            tickets = b.BolsaTickets.Where(x => x.IdCliente == sel && x.MesReporte == m).ToList(),
            umbral = b.UmbralBolsa
        });
    }
}

/// <summary>Disponibilidad y bolsa para los tableros de Infraestructura y de Mantenimiento y Soporte, en línea o desde un corte.</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TablerosFrente)]
public class TableroOperacionController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioOperacion _svc;
    private readonly ServicioTickets _tck;
    private readonly ServicioCortes _cortes;

    public TableroOperacionController(AppDbContext db, ServicioOperacion svc, ServicioTickets tck, ServicioCortes cortes)
    {
        _db = db;
        _svc = svc;
        _tck = tck;
        _cortes = cortes;
    }

    [HttpGet("operacion")]
    public async Task<IActionResult> Operacion(string? mes, long? corte, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.VeTodo || q.Es(Roles.MesaAyuda) || (q.EsLider && (q.Frentes.Contains("Infraestructura") || q.Frentes.Contains(ReglasOperacion.FrenteBolsa)))))
            return BadRequest(new ErrorDto("Su rol no ve los tableros de Infraestructura ni de Mantenimiento y Soporte."));
        BaseOperacion? b;
        if (corte is { } idCorte)
        {
            b = await _cortes.LeerOperacionAsync(idCorte, ct);
            if (b is null) return NotFound(new ErrorDto("El corte no tiene disponibilidad ni bolsa (los cortes anteriores al MVP 4B no los incluyen)."));
        }
        else
        {
            var d = await _svc.CargarAsync(ct: ct);
            b = ServicioOperacion.ArmarBase(d, await _tck.CargarAsync(ct: ct), MesConsulta.De(mes, DateOnly.FromDateTime(d.AhoraLima)));
        }
        return Ok(new { b, infra = ServicioOperacion.IndicadoresInfra(b), bolsa = ServicioOperacion.IndicadoresBolsa(b) });
    }
}

/// <summary>MOD-13 · Tablero Consolidado (P-16, RF-TAB-05): se calcula con los tableros de frente, en línea o desde un corte.</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TableroConsolidado)]
public class TableroConsolidadoController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;
    private readonly ServicioTickets _tck;
    private readonly ServicioProyectos _pry;
    private readonly ServicioCalidad _cal;
    private readonly ServicioOperacion _op;
    private readonly ServicioCortes _cortes;

    public TableroConsolidadoController(AppDbContext db, ServicioEspecialistas esp, ServicioTickets tck, ServicioProyectos pry,
        ServicioCalidad cal, ServicioOperacion op, ServicioCortes cortes)
    {
        _db = db;
        _esp = esp;
        _tck = tck;
        _pry = pry;
        _cal = cal;
        _op = op;
        _cortes = cortes;
    }

    [HttpGet("consolidado")]
    public async Task<IActionResult> Consolidado(string? mes, long? corte, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.VeTodo || q.EsLider))
            return BadRequest(new ErrorDto("Ve el Consolidado la Gerencia, el coordinador, el administrador y los líderes de frente (RF-TAB-10)."));
        static bool Todos(string id, string? fr) => true;

        if (corte is { } idCorte)
        {
            var c = await _db.Cortes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == idCorte, ct);
            if (c is null) return NotFound(new ErrorDto("El corte no existe."));
            var bi = await _cortes.LeerFrenteAsync(idCorte, "Infraestructura", ct);
            var bs = await _cortes.LeerFrenteAsync(idCorte, "Mantenimiento y Soporte", ct);
            var bp = await _cortes.LeerProyectosAsync(idCorte, ct);
            var bc = await _cortes.LeerCalidadAsync(idCorte, ct);
            var be = await _cortes.LeerEspecialistasAsync(idCorte, ct);
            var bo = await _cortes.LeerOperacionAsync(idCorte, ct);
            if (bi is null || bs is null || bp is null || bc is null || be is null || bo is null)
                return NotFound(new ErrorDto("El corte no tiene todos los tableros (los cortes anteriores al MVP 4B no incluyen disponibilidad ni bolsa)."));
            var tc = $"{c.Tipo} v{c.Version}";
            return Ok(ServicioConsolidado.Armar("Corte", c.Id, c.FechaHoraUtc, tc,
                ServicioTickets.Armar(bi, "Corte", c.Id, c.FechaHoraUtc, tc, null, null),
                ServicioTickets.Armar(bs, "Corte", c.Id, c.FechaHoraUtc, tc, null, null),
                ServicioProyectos.Armar(bp, "Corte", c.Id, c.FechaHoraUtc, tc, null, null),
                ServicioCalidad.Armar(bc, "Corte", c.Id, c.FechaHoraUtc, tc, null),
                ServicioEspecialistas.Armar(be, Todos, "Corte", c.Id, c.FechaHoraUtc, tc), bo));
        }

        var dt = await _tck.CargarAsync(ct: ct);
        var m = MesConsulta.De(mes, DateOnly.FromDateTime(dt.AhoraLima));
        var infra = ServicioTickets.Armar(_tck.ArmarBase(dt, "Infraestructura", m), "En línea", null, DateTime.UtcNow, null, null, null);
        var soporte = ServicioTickets.Armar(_tck.ArmarBase(dt, "Mantenimiento y Soporte", m), "En línea", null, DateTime.UtcNow, null, null, null);
        var pry = ServicioProyectos.Armar(await _pry.ArmarBaseAsync(await _pry.CargarAsync(ct: ct), ct), "En línea", null, DateTime.UtcNow, null, null, null);
        var cal = ServicioCalidad.Armar(ServicioCalidad.ArmarBase(await _cal.CargarAsync(ct: ct),
            ServicioCalidad.CalidadTickets(dt.Tickets.Select(t => ServicioTickets.Fila(t, dt)))), "En línea", null, DateTime.UtcNow, null, null);
        var de = await _esp.CargarAsync(ct: ct);
        var esp = ServicioEspecialistas.Armar(_esp.ArmarBase(de, m), Todos, "En línea", null, DateTime.UtcNow);
        var op = ServicioOperacion.ArmarBase(await _op.CargarAsync(ct: ct), dt, m);
        return Ok(ServicioConsolidado.Armar("En línea", null, DateTime.UtcNow, null, infra, soporte, pry, cal, esp, op));
    }
}
