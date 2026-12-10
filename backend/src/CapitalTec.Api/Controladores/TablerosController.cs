using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>MOD-13 · Tablero de Especialistas (RF-TAB-07) en línea o desde un corte (RF-TAB-04, RF-COR-05).</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TableroEspecialistas)]
public class TablerosController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;
    private readonly ServicioCortes _cortes;

    public TablerosController(AppDbContext db, ServicioEspecialistas esp, ServicioCortes cortes)
    {
        _db = db;
        _esp = esp;
        _cortes = cortes;
    }

    [HttpGet("especialistas")]
    public async Task<IActionResult> Especialistas(string? mes, long? corte, string? frente, string? persona, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        bool Ve(string id, string? fr) => quien.VeTodo || (quien.EsLider && fr is not null && quien.Frentes.Contains(fr)) || id == quien.IdPersona;

        if (corte is { } idCorte)
        {
            if (!quien.Es(Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente))
                return BadRequest(new ErrorDto("Su rol consulta el tablero en línea."));
            var c = await _db.Cortes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == idCorte, ct);
            var b = c is null ? null : await _cortes.LeerEspecialistasAsync(idCorte, ct);
            if (c is null || b is null) return NotFound(new ErrorDto("El corte no existe o no tiene el tablero de Especialistas."));
            return Ok(ServicioEspecialistas.Armar(b, Ve, "Corte", c.Id, c.FechaHoraUtc, $"{c.Tipo} v{c.Version}", frente, persona));
        }

        var d = await _esp.CargarAsync(ct: ct);
        var m = DateOnly.TryParseExact((mes ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaMes) ? fechaMes : d.Hoy;
        var baseEsp = _esp.ArmarBase(d, m);
        return Ok(ServicioEspecialistas.Armar(baseEsp, Ve, "En línea", null, DateTime.UtcNow, null, frente, persona));
    }
}

/// <summary>MOD-14 · Bandeja de alertas por usuario (RF-ALE-04), con las alertas de especialistas del MVP 1 (RF-ALE-02).</summary>
[ApiController]
[Route("api/alertas")]
[Authorize]
public class AlertasController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;
    private readonly ServicioTickets _tck;
    private readonly ServicioProyectos _pry;
    private readonly ServicioCalidad _cal;
    private readonly ServicioOperacion _op;

    public AlertasController(AppDbContext db, ServicioEspecialistas esp, ServicioTickets tck, ServicioProyectos pry, ServicioCalidad cal,
        ServicioOperacion op)
    {
        _op = op;
        _cal = cal;
        _db = db;
        _esp = esp;
        _pry = pry;
        _tck = tck;
    }

    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var lista = new List<Alerta>();
        if (quien.VeTodo || quien.EsLider || quien.EsEspecialista)
            lista.AddRange(ServicioAlertas.De(await _esp.CargarAsync(ct: ct), quien));

        // RF-ALE-01 · alertas de tickets: para quien gestiona el ticket (mesa y responsable del frente), su ejecutor y quienes ven todo
        var dt = await _tck.CargarAsync(ct: ct);
        var asignados = quien.IdPersona is null ? new HashSet<string>()
            : (await _db.Asignaciones.Where(a => a.IdPersona == quien.IdPersona && a.CodigoTrabajo.StartsWith("TCK-")).Select(a => a.CodigoTrabajo).ToListAsync(ct)).ToHashSet();
        foreach (var t in dt.Tickets.Where(x => TicketsController.Ve(quien, x, asignados)))
        {
            var f = ServicioTickets.Fila(t, dt);
            foreach (var a in f.Alertas)
                lista.Add(new Alerta("Ticket · " + a.TrimEnd('.'),
                    a.StartsWith("SLA de atención vencido") || a.StartsWith("Posible incidente") ? "r" : "a",
                    $"{f.IdTicket} · {f.Cliente} · {f.Descripcion}", f.IdEjecutor, f.Ejecutor, f.Frente, f.IdTicket,
                    $"/tickets/{f.IdTicket}", DateOnly.FromDateTime(f.FechaRecepcion)));
        }

        // RF-ALE-03 · alertas de proyectos: actividad vencida o sin actualizar, proyecto sin línea base.
        // Las ve quien ve todo, el líder del frente del proyecto y el especialista asignado a la actividad.
        if (quien.VeTodo || quien.EsLider || quien.EsEspecialista)
        {
            var dp = await _pry.CargarAsync(ct: ct);
            var propias = quien.IdPersona is null ? new HashSet<string>()
                : (await _db.Asignaciones.Where(a => a.IdPersona == quien.IdPersona).Select(a => a.CodigoTrabajo).ToListAsync(ct))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var a in ServicioProyectos.Alertas(dp, p => quien.VeTodo || (quien.EsLider && quien.Frentes.Contains(p.Frente))))
                lista.Add(a);
            if (!quien.VeTodo && quien.EsEspecialista && propias.Count > 0)
                foreach (var a in ServicioProyectos.Alertas(dp, _ => true).Where(x => x.Referencia is not null && propias.Contains(x.Referencia)))
                    if (!lista.Any(y => y.Referencia == a.Referencia && y.Tipo == a.Tipo)) lista.Add(a);
        }

        // RF-ALE-03 · ítems (vencido, vulnerabilidad fuera de plazo, sin actualizar, eficacia) y acuerdos vencidos:
        // los ve quien ve todo, el líder del frente o comité, y el dueño, ejecutor o responsable con su nombre
        var dc = await _cal.CargarAsync(ct: ct);
        lista.AddRange(ServicioCalidad.Alertas(dc, f => quien.VeTodo || (quien.EsLider && quien.Frentes.Contains(f)), quien.NombreCompleto));

        // MVP 4B · uptime en riesgo o incumplido (Infraestructura) y bolsa casi agotada o con horas adicionales (Soporte)
        var veInfra = quien.VeTodo || (quien.EsLider && quien.Frentes.Contains("Infraestructura"));
        var veSoporte = quien.VeTodo || (quien.EsLider && quien.Frentes.Contains(ReglasOperacion.FrenteBolsa));
        if (veInfra || veSoporte)
        {
            var dop = await _op.CargarAsync(ct: ct);
            var bop = ServicioOperacion.ArmarBase(dop, veSoporte ? dt : null, DateOnly.FromDateTime(dop.AhoraLima));
            lista.AddRange(ServicioOperacion.Alertas(bop, veInfra, veSoporte));
        }
        return Ok(lista.OrderBy(x => x.Nivel == "r" ? 0 : 1).ThenBy(x => x.Tipo).ToList());
    }
}

public record CorteManualDto(string Tipo, string? Comite, string Motivo);

/// <summary>MOD-12 · Cortes (P-15): lista, corte manual del coordinador (RF-COR-03) y estado de ejecución.</summary>
[ApiController]
[Route("api/cortes")]
[Authorize(Policy = Politicas.LeerCortes)]
public class CortesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioCortes _cortes;
    private readonly Auditor _auditor;

    public CortesController(AppDbContext db, ServicioCortes cortes, Auditor auditor)
    {
        _db = db;
        _cortes = cortes;
        _auditor = auditor;
    }

    [HttpGet]
    public async Task<IActionResult> Listar(string? tipo, CancellationToken ct) =>
        Ok(await _db.Cortes.AsNoTracking().Where(c => tipo == null || c.Tipo == tipo)
            .OrderByDescending(c => c.FechaHoraUtc).Take(500).ToListAsync(ct));

    [HttpPost]
    [Authorize(Policy = Politicas.CorteManual)]
    public async Task<IActionResult> Manual([FromBody] CorteManualDto dto, CancellationToken ct)
    {
        if (dto.Tipo is not ("Manual" or "Comité")) return BadRequest(new ErrorDto("El tipo es Manual o Comité."));
        if (string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("El corte manual requiere un motivo (RF-COR-03)."));
        if (dto.Tipo == "Comité" && string.IsNullOrWhiteSpace(dto.Comite)) return BadRequest(new ErrorDto("Indique el comité."));
        var c = await _cortes.CrearAsync(dto.Tipo, Reloj.Hoy(), User.Identity?.Name, dto.Motivo.Trim(), dto.Comite, ct);
        await _auditor.RegistrarAsync("Corte", nameof(Corte), c.Id.ToString(CultureInfo.InvariantCulture),
            $"{c.Tipo} v{c.Version} del {c.FechaDatos:dd/MM/yyyy}{(c.Comite is null ? "" : " · comité " + c.Comite)} · {c.Motivo}");
        return Ok(c);
    }
}

/// <summary>Capacidad: horas de ausencia por persona y semana (CAP_Capacidad), que descuentan las horas asignables.</summary>
[ApiController]
[Route("api/capacidad")]
[Authorize(Policy = Politicas.LeerCapacidad)]
public class CapacidadController : ControllerBase
{
    private readonly AppDbContext _db;
    public CapacidadController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var personas = await _db.Personas.AsNoTracking().ToDictionaryAsync(p => p.IdPersona, ct);
        var lista = await _db.Ausencias.AsNoTracking().OrderByDescending(a => a.Semana).ThenBy(a => a.IdPersona).ToListAsync(ct);
        return Ok(lista.Where(a => personas.TryGetValue(a.IdPersona, out var p) && quien.VePersona(p))
            .Select(a => new { a.Semana, a.IdPersona, persona = personas[a.IdPersona].Nombre, a.HorasAusencia, a.Motivo }));
    }

    /// <summary>Alta o modificación de la ausencia de una semana (0 h la deja sin efecto; no se borra).</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.EditarCapacidad)]
    public async Task<IActionResult> Guardar([FromBody] AusenciaSemanal dto, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var p = await _db.Personas.FindAsync(new object[] { dto.IdPersona }, ct);
        if (p is null) return BadRequest(new ErrorDto("La persona no existe."));
        if (!quien.Es(Roles.Coordinador) && !(quien.EsLider && quien.Frentes.Contains(p.Frente)))
            return BadRequest(new ErrorDto("Solo el coordinador o el líder del frente de la persona registran sus ausencias."));
        if (dto.Semana.DayOfWeek != DayOfWeek.Monday) return BadRequest(new ErrorDto("La semana se identifica por su lunes."));
        if (dto.HorasAusencia is < 0 or > 80) return BadRequest(new ErrorDto("Las horas de ausencia van de 0 a 80."));

        var e = await _db.Ausencias.FindAsync(new object[] { dto.Semana, dto.IdPersona }, ct);
        if (e is null) _db.Ausencias.Add(new AusenciaSemanal { Semana = dto.Semana, IdPersona = dto.IdPersona, HorasAusencia = dto.HorasAusencia, Motivo = dto.Motivo });
        else
        {
            e.HorasAusencia = dto.HorasAusencia;
            e.Motivo = dto.Motivo;
        }
        await _db.SaveChangesAsync(ct);
        return Ok();
    }
}

public record ExportacionDto(string Nombre, string Formato, List<string> Columnas, List<List<object?>> Filas);

/// <summary>RF-TAB-09, RF-ASG-08, RF-HT-09 · Exportación a Excel o CSV de las listas en pantalla; queda en la auditoría.</summary>
[ApiController]
[Route("api/exportar")]
[Authorize(Policy = Politicas.Exportar)]
public class ExportarController : ControllerBase
{
    private readonly Auditor _auditor;
    public ExportarController(Auditor auditor) => _auditor = auditor;

    [HttpPost]
    public async Task<IActionResult> Exportar([FromBody] ExportacionDto dto)
    {
        if (dto.Columnas.Count == 0) return BadRequest(new ErrorDto("No hay columnas para exportar."));
        if (dto.Filas.Count > 50_000) return BadRequest(new ErrorDto("La exportación supera 50 000 filas."));
        var nombre = new string((dto.Nombre ?? "exportacion").Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        if (nombre.Length > 80) nombre = nombre[..80];
        var sello = Reloj.AhoraLima().ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        await _auditor.RegistrarAsync("Exportar", "Lista", dto.Nombre, $"{dto.Formato.ToUpperInvariant()} · {dto.Filas.Count} filas · {dto.Columnas.Count} columnas");

        if (dto.Formato.Equals("csv", StringComparison.OrdinalIgnoreCase))
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", dto.Columnas.Select(Csv)));
            foreach (var f in dto.Filas) sb.AppendLine(string.Join(";", f.Select(v => Csv(Texto(v)))));
            // BOM para que Excel abra bien las tildes
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", $"{nombre}-{sello}.csv");
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Datos");
        for (var c = 0; c < dto.Columnas.Count; c++)
        {
            var cel = ws.Cell(1, c + 1);
            cel.Value = dto.Columnas[c];
            cel.Style.Font.Bold = true;
            cel.Style.Font.FontColor = XLColor.White;
            cel.Style.Fill.BackgroundColor = XLColor.FromHtml("#2B3240");
        }
        for (var r = 0; r < dto.Filas.Count; r++)
            for (var c = 0; c < dto.Filas[r].Count && c < dto.Columnas.Count; c++)
                ws.Cell(r + 2, c + 1).Value = Valor(dto.Filas[r][c]);
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(dto.Filas.Count + 1, 300));
        foreach (var col in ws.ColumnsUsed()) if (col.Width > 60) col.Width = 60;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{nombre}-{sello}.xlsx");
    }

    private static string Texto(object? v) => v switch
    {
        null => "",
        System.Text.Json.JsonElement j => j.ValueKind switch
        {
            System.Text.Json.JsonValueKind.Number => j.GetDecimal().ToString(CultureInfo.GetCultureInfo("es-PE")),
            System.Text.Json.JsonValueKind.True => "Sí",
            System.Text.Json.JsonValueKind.False => "No",
            System.Text.Json.JsonValueKind.Null => "",
            _ => j.ToString()
        },
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""
    };

    private static XLCellValue Valor(object? v)
    {
        if (v is System.Text.Json.JsonElement j)
        {
            if (j.ValueKind == System.Text.Json.JsonValueKind.Number) return j.GetDouble();
            if (j.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False) return j.GetBoolean() ? "Sí" : "No";
            if (j.ValueKind == System.Text.Json.JsonValueKind.Null) return Blank.Value;
            var s = j.ToString();
            if (s.Length == 10 && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)) return f;
            return s;
        }
        return Texto(v);
    }

    private static string Csv(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
