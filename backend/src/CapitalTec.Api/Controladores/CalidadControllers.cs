using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record NuevoItemDto(string Frente, string TipoItem, string? Origen, string? IdOrigen, string Titulo, string? IdCliente,
    string? Prioridad, string? Severidad, string? ControlIso, string? DuenoSeguimiento, string? Ejecutor, DateOnly? FechaComprometida,
    string? CausaRaiz, bool RequiereDecision, string? DecisionSolicitada, string? ProximoPaso);
public record SeguimientoItemDto(string Titulo, string? IdCliente, string? Prioridad, string? Severidad, string? ControlIso,
    string? DuenoSeguimiento, string? Ejecutor, DateOnly? FechaInicioReal, decimal? PctAvance, string? Bloqueo, bool RequiereDecision,
    string? DecisionSolicitada, string? ProximoPaso, string? CausaRaiz);
public record ReprogramarDto(DateOnly Fecha, string Motivo, string? Comentario);
public record EstadoItemDto(string Estado, DateOnly? Fecha, string? Comentario, string? IdAcuerdo, string? Bloqueo);
public record VerificacionDto(DateOnly Fecha, string Resultado, string Evidencia, string? Accion);
public record NuevoAcuerdoDto(string Comite, DateOnly FechaSesion, string? NumeroActa, string? EnlaceActa, string Texto, string Responsable,
    DateOnly? FechaComprometida, string? ItemRelacionado);
public record EditarAcuerdoDto(string Texto, string Responsable, string? NumeroActa, string? EnlaceActa, string? ItemRelacionado);
public record EstadoAcuerdoDto(string Estado, DateOnly? Fecha, string? Evidencia, string? Comentario);

public record FilaAgenda(string Id, string Texto, string? Responsable, string? Detalle, string Enlace);
public record SeccionAgenda(string Clave, string Titulo, List<FilaAgenda> Filas);
public record AgendaComite(string Comite, DateTime Generada, string? Lider, List<SeccionAgenda> Secciones);

/// <summary>
/// MOD-08 · Ítems de Infraestructura y de Calidad (P-11): vulnerabilidades con plazo de remediación, hallazgos y acciones
/// con causa raíz, control ISO y verificación de eficacia, e iniciativas internas que avanzan solo con acuerdo (RF-ITM, RF-TCK-15).
/// </summary>
[ApiController]
[Route("api/items")]
[Authorize(Policy = Politicas.LeerItems)]
public class ItemsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioCalidad _svc;
    private readonly ServicioEspecialistas _esp;

    public ItemsController(AppDbContext db, ServicioCalidad svc, ServicioEspecialistas esp)
    {
        _db = db;
        _svc = svc;
        _esp = esp;
    }

    /// <summary>Admin, Gerencia, Coord y Mesa L · Líder su frente · Especialista los ítems asignados, de los que es dueño o ejecutor.</summary>
    private static bool Ve(Alcance q, Item i, HashSet<string> asignados) =>
        q.VeTodo || q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Contains(i.Frente)) || asignados.Contains(i.IdItem) ||
        i.DuenoSeguimiento == q.NombreCompleto || i.Ejecutor == q.NombreCompleto;

    private static bool Gestiona(Alcance q, Item i) => q.EsLider && q.Frentes.Contains(i.Frente);

    private async Task<HashSet<string>> AsignadosAsync(Alcance q, CancellationToken ct) =>
        q.IdPersona is null ? new HashSet<string>()
        : (await _db.Asignaciones.Where(a => a.IdPersona == q.IdPersona && a.CodigoTrabajo.StartsWith("ITM-")).Select(a => a.CodigoTrabajo).ToListAsync(ct)).ToHashSet();

    [HttpGet]
    public async Task<IActionResult> Listar(string? frente, string? tipo, string? situacion, bool soloAbiertos = false, CancellationToken ct = default)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var asignados = await AsignadosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        return Ok(d.Items.Where(i => Ve(q, i, asignados))
            .Where(i => frente is null || i.Frente == frente)
            .Where(i => tipo is null || i.TipoItem == tipo || (tipo == "accion" && ReglasCalidad.EsAccion(i.TipoItem)))
            .Select(i => ServicioCalidad.Fila(i, d))
            .Where(f => situacion is null || f.Situacion == situacion)
            .Where(f => !soloAbiertos || f.Abierto)
            .OrderByDescending(f => f.Abierto).ThenBy(f => f.IdItem)
            .ToList());
    }

    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones(CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        return Ok(new
        {
            clientes = await _db.Clientes.AsNoTracking().Where(c => c.Activo).OrderBy(c => c.IdCliente).Select(c => new { c.IdCliente, c.Nombre }).ToListAsync(ct),
            personas = await _db.Personas.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.Nombre).Select(p => new { p.IdPersona, p.Nombre, p.Frente }).ToListAsync(ct),
            plazos = await _db.PlazosRemediacion.AsNoTracking().ToListAsync(ct),
            frentesGestiona = q.EsLider ? q.Frentes.ToList() : new List<string>(),
            estados = ReglasCalidad.EstadosItem,
            usuario = q.NombreCompleto
        });
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Ficha(string id, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var asignados = await AsignadosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var i = d.Items.FirstOrDefault(x => x.IdItem == id);
        if (i is null) return NotFound(new ErrorDto("El ítem no existe."));
        if (!Ve(q, i, asignados)) return Forbid();
        var de = await _esp.CargarAsync(ct: ct);
        var gestiona = Gestiona(q, i);
        return Ok(new
        {
            fila = ServicioCalidad.Fila(i, d),
            eventos = (await _db.EventosSeguimiento.AsNoTracking().Where(e => e.Entidad == "Ítem" && e.IdRef == id).OrderByDescending(e => e.FechaUtc).ToListAsync(ct))
                .Select(e => new { e.Id, fecha = Reloj.ALima(e.FechaUtc), e.Tipo, e.Antes, e.Despues, e.Detalle, e.Usuario }),
            asignaciones = de.Asignaciones.Where(a => a.CodigoTrabajo == id).Select(a => ServicioEspecialistas.Fila(a, de)).ToList(),
            registros = de.Registros.Where(r => string.Equals(r.CodigoTrabajo.Trim(), id, StringComparison.OrdinalIgnoreCase)).Select(r => ServicioEspecialistas.Fila(r, de)).ToList(),
            ticketsSeguridad = d.TicketsSeguridad.Where(t => t.IdHallazgo == id).ToList(),
            acuerdos = d.Acuerdos.Where(a => a.ItemRelacionado == id || a.IdAcuerdo == i.IdAcuerdo || a.IdAcuerdo == i.IdOrigen).Select(a => ServicioCalidad.Fila(a, d)).ToList(),
            derivados = d.Items.Where(x => x.IdOrigen == id).Select(x => ServicioCalidad.Fila(x, d)).ToList(),
            auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Item) && e.EntidadId == id).OrderBy(e => e.FechaUtc).ToListAsync(ct),
            siguientes = gestiona ? ReglasCalidad.TransicionesItem.GetValueOrDefault(i.Estado) ?? Array.Empty<string>() : Array.Empty<string>(),
            puedeGestionar = gestiona,
            exigeEficacia = ReglasCalidad.ExigeEficacia(i.TipoItem)
        });
    }

    /// <summary>RF-ITM-01 a 03 y RF-TCK-15: el ID ITM- lo genera el sistema; una iniciativa interna nace como Propuesta.</summary>
    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] NuevoItemDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.EsLider && q.Frentes.Contains(dto.Frente))) return BadRequest(new ErrorDto("Registra ítems el líder del frente (FSD, sección 7)."));
        if (string.IsNullOrWhiteSpace(dto.Titulo)) return BadRequest(new ErrorDto("El título es obligatorio."));
        foreach (var (cat, val) in new[] { ("Tipo de ítem", dto.TipoItem), ("Origen", dto.Origen), ("Prioridad", dto.Prioridad), ("Severidad", dto.Severidad) })
            if (!string.IsNullOrWhiteSpace(val) && !await EnCatalogo(cat, val)) return BadRequest(new ErrorDto($"\"{val}\" no está en el catálogo {cat}."));
        if (string.IsNullOrWhiteSpace(dto.TipoItem)) return BadRequest(new ErrorDto("Elija el tipo de ítem."));
        if (dto.TipoItem is "Vulnerabilidad" or "Hallazgo" && string.IsNullOrWhiteSpace(dto.Severidad))
            return BadRequest(new ErrorDto("Una vulnerabilidad o un hallazgo exige severidad: de ella sale el plazo de remediación."));
        if (dto.FechaComprometida is null) return BadRequest(new ErrorDto("Indique la fecha comprometida."));
        if (dto.RequiereDecision && string.IsNullOrWhiteSpace(dto.DecisionSolicitada))
            return BadRequest(new ErrorDto("Escriba en una frase la decisión que se pide al comité (RF-ACU-04)."));
        if (dto.IdCliente is { Length: > 0 } c && !await _db.Clientes.AnyAsync(x => x.IdCliente == c, ct)) return BadRequest(new ErrorDto("El cliente no existe."));

        var hoy = Reloj.Hoy();
        // RF-TCK-15: la iniciativa interna nace como Propuesta
        var iniciativa = dto.TipoItem == "Iniciativa";
        var i = new Item
        {
            IdItem = await Correlativos.SiguienteItemAsync(_db, ct),
            Frente = dto.Frente,
            TipoItem = dto.TipoItem,
            Origen = Nulo(dto.Origen),
            IdOrigen = Nulo(dto.IdOrigen)?.ToUpperInvariant(),
            Titulo = dto.Titulo.Trim(),
            IdCliente = Nulo(dto.IdCliente),
            Prioridad = Nulo(dto.Prioridad),
            Severidad = Nulo(dto.Severidad),
            ControlIso = Nulo(dto.ControlIso),
            DuenoSeguimiento = Nulo(dto.DuenoSeguimiento) ?? q.NombreCompleto,
            Ejecutor = Nulo(dto.Ejecutor),
            FechaRegistro = hoy,
            FechaComprometidaOriginal = dto.FechaComprometida,
            FechaComprometidaVigente = dto.FechaComprometida,
            Estado = iniciativa ? "Propuesta" : "Pendiente",
            PctAvance = 0,
            Bloqueo = "Ninguno",
            RequiereDecision = dto.RequiereDecision,
            DecisionSolicitada = Nulo(dto.DecisionSolicitada),
            ProximoPaso = Nulo(dto.ProximoPaso),
            CausaRaiz = Nulo(dto.CausaRaiz),
            ResultadoVerificacion = ReglasCalidad.ExigeEficacia(dto.TipoItem) ? "Pendiente" : null,
            FechaUltimaActualizacion = hoy
        };
        _db.Items.Add(i);
        Sincronizar(i, null);
        Ev(i.IdItem, "Creación", null, i.Estado, i.Titulo, q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { i.IdItem, i.Estado });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Seguimiento(string id, [FromBody] SeguimientoItemDto dto, CancellationToken ct)
    {
        var (i, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (string.IsNullOrWhiteSpace(dto.Titulo)) return BadRequest(new ErrorDto("El título es obligatorio."));
        if (dto.PctAvance < 0m || dto.PctAvance > 1m) return BadRequest(new ErrorDto("El % de avance va de 0 a 100 %."));
        if (dto.Bloqueo is { Length: > 0 } b && !await EnCatalogo("Tipo de bloqueo", b)) return BadRequest(new ErrorDto("Bloqueo fuera del catálogo."));
        if (dto.Severidad is { Length: > 0 } s && !await EnCatalogo("Severidad", s)) return BadRequest(new ErrorDto("Severidad fuera del catálogo."));
        if (dto.RequiereDecision && string.IsNullOrWhiteSpace(dto.DecisionSolicitada))
            return BadRequest(new ErrorDto("Escriba en una frase la decisión que se pide al comité (RF-ACU-04)."));
        if (dto.FechaInicioReal is { } fi && fi > Reloj.Hoy()) return BadRequest(new ErrorDto("La fecha de inicio real no puede ser futura."));
        if (dto.PctAvance != i!.PctAvance) Ev(id, "Avance", $"{i.PctAvance:P0}", $"{dto.PctAvance:P0}", null, q!);
        if (dto.RequiereDecision && !i.RequiereDecision) Ev(id, "Decisión", null, "Requiere decisión del comité", dto.DecisionSolicitada, q!);
        i.Titulo = dto.Titulo.Trim();
        i.IdCliente = Nulo(dto.IdCliente);
        i.Prioridad = Nulo(dto.Prioridad);
        i.Severidad = Nulo(dto.Severidad);
        i.ControlIso = Nulo(dto.ControlIso);
        i.DuenoSeguimiento = Nulo(dto.DuenoSeguimiento);
        i.Ejecutor = Nulo(dto.Ejecutor);
        i.FechaInicioReal = dto.FechaInicioReal;
        i.PctAvance = dto.PctAvance;
        if (dto.Bloqueo is { Length: > 0 }) i.Bloqueo = dto.Bloqueo;
        i.RequiereDecision = dto.RequiereDecision;
        i.DecisionSolicitada = dto.RequiereDecision ? Nulo(dto.DecisionSolicitada) : null;
        i.ProximoPaso = Nulo(dto.ProximoPaso);
        i.CausaRaiz = Nulo(dto.CausaRaiz);
        i.FechaUltimaActualizacion = Reloj.Hoy();
        Sincronizar(i, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>La fecha comprometida original nunca cambia; la vigente cambia con motivo y cuenta la reprogramación.</summary>
    [HttpPost("{id}/reprogramar")]
    public async Task<IActionResult> Reprogramar(string id, [FromBody] ReprogramarDto dto, CancellationToken ct)
    {
        var (i, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (ReglasCalidad.ItemCerrado(i!.Estado)) return BadRequest(new ErrorDto("El ítem está cerrado."));
        if (!await EnCatalogo("Motivo de reprogramación", dto.Motivo)) return BadRequest(new ErrorDto("Elija un motivo del catálogo."));
        if (dto.Fecha == i.FechaComprometidaVigente) return BadRequest(new ErrorDto("Es la misma fecha vigente."));
        Ev(id, "Reprogramación", i.FechaComprometidaVigente?.ToString("dd/MM/yyyy"), dto.Fecha.ToString("dd/MM/yyyy"), Unir(dto.Motivo, dto.Comentario), q!);
        i.FechaComprometidaOriginal ??= dto.Fecha;
        i.FechaComprometidaVigente = dto.Fecha;
        i.Reprogramaciones++;
        i.MotivoUltimaReprogramacion = dto.Motivo;
        i.FechaUltimaActualizacion = Reloj.Hoy();
        _db.AccionAuditoria = "Reprogramar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    [HttpPost("{id}/estado")]
    public async Task<IActionResult> Estado(string id, [FromBody] EstadoItemDto dto, CancellationToken ct)
    {
        var (i, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (!ReglasCalidad.TransicionesItem.TryGetValue(i!.Estado, out var perm) || !perm.Contains(dto.Estado))
            return BadRequest(new ErrorDto($"No se puede pasar de {i.Estado} a {dto.Estado}."));
        var hoy = Reloj.Hoy();
        var fecha = dto.Fecha ?? hoy;
        if (fecha > hoy) return BadRequest(new ErrorDto("La fecha no puede ser futura."));
        switch (dto.Estado)
        {
            case "En curso":
                if (i.Estado == "Propuesta")
                {
                    // RN-22: una iniciativa interna avanza de Propuesta solo con un acuerdo de comité vinculado
                    var acu = Nulo(dto.IdAcuerdo)?.ToUpperInvariant() ?? i.IdAcuerdo;
                    if (acu is null || !await _db.Acuerdos.AnyAsync(a => a.IdAcuerdo == acu, ct))
                        return BadRequest(new ErrorDto("Una iniciativa interna avanza de Propuesta solo con un acuerdo de comité registrado (RF-TCK-15). Regístrelo en Comités y acuerdos e indique su ID."));
                    i.IdAcuerdo = acu;
                }
                i.FechaInicioReal ??= fecha;
                i.Bloqueo = "Ninguno";
                if (i.Estado == "Terminado") i.FechaFinReal = null;
                break;
            case "Bloqueado":
                if (dto.Bloqueo is not { Length: > 0 } bl || bl == "Ninguno") return BadRequest(new ErrorDto("Indique el tipo de bloqueo."));
                if (!await EnCatalogo("Tipo de bloqueo", bl)) return BadRequest(new ErrorDto("Bloqueo fuera del catálogo."));
                i.Bloqueo = bl;
                break;
            case "Terminado":
                // RF-ITM-03: no se cierra una acción correctiva ni un hallazgo sin causa raíz
                if (ReglasCalidad.ExigeCausaRaiz(i.TipoItem) && string.IsNullOrWhiteSpace(i.CausaRaiz))
                    return BadRequest(new ErrorDto("Registre la causa raíz antes de terminar (RF-ITM-03)."));
                i.FechaFinReal = fecha;
                i.FechaInicioReal ??= fecha;
                i.PctAvance = 1;
                i.Bloqueo = "Ninguno";
                break;
            case "Cerrado":
                if (ReglasCalidad.ExigeEficacia(i.TipoItem) && i.ResultadoVerificacion is not ("Eficaz" or "No eficaz"))
                    return BadRequest(new ErrorDto("Registre primero la verificación de eficacia (RF-ITM-04)."));
                break;
            case "Cancelado":
                if (string.IsNullOrWhiteSpace(dto.Comentario)) return BadRequest(new ErrorDto("Indique el motivo de la cancelación."));
                break;
        }
        Ev(id, "Estado", i.Estado, dto.Estado, Unir(dto.IdAcuerdo, dto.Bloqueo is "Ninguno" ? null : dto.Bloqueo, dto.Comentario), q!);
        i.Estado = dto.Estado;
        i.FechaUltimaActualizacion = hoy;
        Sincronizar(i, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        await SincronizarAsignacionesAsync(i, ct);
        _db.AccionAuditoria = "CambioEstado";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-ITM-04: verificación de eficacia con evidencia; si no fue eficaz, se reabre o se crea una acción nueva vinculada.</summary>
    [HttpPost("{id}/verificacion")]
    public async Task<IActionResult> Verificacion(string id, [FromBody] VerificacionDto dto, CancellationToken ct)
    {
        var (i, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (!ReglasCalidad.ExigeEficacia(i!.TipoItem)) return BadRequest(new ErrorDto("La verificación de eficacia es para hallazgos y acciones."));
        if (i.Estado is not ("Terminado" or "Cerrado")) return BadRequest(new ErrorDto("La eficacia se verifica cuando la acción está terminada."));
        if (dto.Resultado is not ("Eficaz" or "No eficaz")) return BadRequest(new ErrorDto("El resultado es Eficaz o No eficaz."));
        if (string.IsNullOrWhiteSpace(dto.Evidencia)) return BadRequest(new ErrorDto("La verificación exige evidencia."));
        if (dto.Fecha > Reloj.Hoy()) return BadRequest(new ErrorDto("La fecha no puede ser futura."));
        Ev(id, "Verificación", i.ResultadoVerificacion, dto.Resultado, dto.Evidencia, q!);
        i.FechaVerificacion = dto.Fecha;
        i.ResultadoVerificacion = dto.Resultado;
        i.EvidenciaVerificacion = dto.Evidencia.Trim();
        i.FechaUltimaActualizacion = Reloj.Hoy();
        string? nueva = null;
        if (dto.Resultado == "No eficaz")
        {
            if (dto.Accion == "Reabrir")
            {
                Ev(id, "Estado", i.Estado, "En curso", "Reabierto por verificación no eficaz", q!);
                i.Estado = "En curso";
                i.FechaFinReal = null;
                i.PctAvance = 0.5m;
                i.ResultadoVerificacion = "Pendiente";
            }
            else if (dto.Accion == "Nueva")
            {
                var hoy = Reloj.Hoy();
                var titulo = "Nueva acción tras verificación no eficaz de " + i.IdItem + ": " + i.Titulo;
                var n = new Item
                {
                    IdItem = await Correlativos.SiguienteItemAsync(_db, ct),
                    Frente = i.Frente, TipoItem = "Acción correctiva", Origen = "Verificación de eficacia", IdOrigen = i.IdItem,
                    Titulo = titulo.Length > 300 ? titulo[..300] : titulo,
                    IdCliente = i.IdCliente, Prioridad = i.Prioridad, Severidad = i.Severidad, ControlIso = i.ControlIso,
                    DuenoSeguimiento = i.DuenoSeguimiento, Ejecutor = i.Ejecutor, FechaRegistro = hoy,
                    FechaComprometidaOriginal = hoy.AddDays(30), FechaComprometidaVigente = hoy.AddDays(30),
                    Estado = "Pendiente", PctAvance = 0, Bloqueo = "Ninguno", ResultadoVerificacion = "Pendiente", FechaUltimaActualizacion = hoy
                };
                _db.Items.Add(n);
                Sincronizar(n, null);
                Ev(n.IdItem, "Creación", null, "Pendiente", $"Generada por la verificación no eficaz de {i.IdItem}", q!);
                Ev(id, "Acción derivada", null, n.IdItem, "Nueva acción vinculada (RF-ITM-04)", q!);
                nueva = n.IdItem;
            }
        }
        Sincronizar(i, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        _db.AccionAuditoria = "VerificarEficacia";
        await _db.SaveChangesAsync(ct);
        return Ok(new { nueva });
    }

    // ------------------------------------------------------------------ apoyo

    private async Task<(Item?, Alcance?, IActionResult?)> ParaGestionar(string id, CancellationToken ct)
    {
        var i = await _db.Items.FindAsync(new object[] { id }, ct);
        if (i is null) return (null, null, NotFound(new ErrorDto("El ítem no existe.")));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Gestiona(q, i)) return (null, null, BadRequest(new ErrorDto($"Lo actualiza el líder del frente {i.Frente}.")));
        return (i, q, null);
    }

    /// <summary>El ítem es también un código del registro de trabajos (Cuadro de asignación y Hoja de Tareas).</summary>
    private void Sincronizar(Item i, Trabajo? tr)
    {
        if (tr is null)
        {
            tr = new Trabajo { Codigo = i.IdItem };
            _db.Trabajos.Add(tr);
        }
        tr.Tipo = "Ítem";
        tr.Titulo = i.Titulo;
        tr.Frente = i.Frente;
        tr.IdCliente = i.IdCliente;
        tr.IdAgrupador = i.IdOrigen;
        tr.Estado = i.Estado;
        tr.Abierto = !ReglasCalidad.ItemCerrado(i.Estado);
        tr.Fuente = "Ítems (MOD-08)";
    }

    /// <summary>Como en tickets y requerimientos: En curso pone las asignaciones En proceso; Terminado o Cerrado, Terminado; Cancelado, Cancelado.</summary>
    private async Task SincronizarAsignacionesAsync(Item i, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        foreach (var a in await _db.Asignaciones.Where(x => x.CodigoTrabajo == i.IdItem).ToListAsync(ct))
        {
            if (i.Estado == "En curso" && a.Estado is "Pendiente" or "Terminado")
            {
                a.Estado = "En proceso";
                a.FInicioReal ??= i.FechaInicioReal ?? hoy;
                a.FCierreReal = null;
            }
            else if (i.Estado is "Terminado" or "Cerrado" && a.Estado is not ("Terminado" or "Cancelado"))
            {
                a.Estado = "Terminado";
                a.FInicioReal ??= i.FechaInicioReal ?? hoy;
                a.FCierreReal = i.FechaFinReal ?? hoy;
            }
            else if (i.Estado == "Cancelado" && a.Estado is not ("Terminado" or "Cancelado"))
                a.Estado = "Cancelado";
            else continue;
            a.FechaUltimaActualizacion = hoy;
        }
    }

    private void Ev(string id, string tipo, string? antes, string? despues, string? detalle, Alcance q) =>
        _db.EventosSeguimiento.Add(new EventoSeguimiento
        {
            Entidad = "Ítem", IdRef = id, Tipo = tipo, Antes = Cortar(antes, 200), Despues = Cortar(despues, 200), Detalle = Cortar(detalle, 500), Usuario = q.Usuario
        });

    private async Task<bool> EnCatalogo(string catalogo, string? valor)
    {
        var valores = await _db.Catalogos.Where(c => c.Catalogo == catalogo && c.Activo).Select(c => c.Valor).ToListAsync();
        return valores.Count == 0 || valores.Contains(valor ?? "");
    }

    internal static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    internal static string? Cortar(string? s, int n) => s is null ? null : s.Length > n ? s[..n] : s;
    internal static string? Unir(params string?[] partes) =>
        partes.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;
}

/// <summary>
/// MOD-09 · Acuerdos de comité (P-12): acuerdos con ID, acta, responsable, fecha comprometida original y vigente, estado y evidencia
/// (RF-ACU-01, 02), y la agenda por excepción de cada comité (RF-ACU-03, 04).
/// </summary>
[ApiController]
[Route("api")]
[Authorize(Policy = Politicas.LeerAcuerdos)]
public class AcuerdosController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioCalidad _svc;
    private readonly ServicioTickets _tck;
    private readonly ServicioProyectos _pry;
    private readonly ServicioEspecialistas _esp;

    public AcuerdosController(AppDbContext db, ServicioCalidad svc, ServicioTickets tck, ServicioProyectos pry, ServicioEspecialistas esp)
    {
        _db = db;
        _svc = svc;
        _tck = tck;
        _pry = pry;
        _esp = esp;
    }

    /// <summary>Admin, Gerencia, Coord y Secretaría L · Líder su comité.</summary>
    private static bool Ve(Alcance q, string comite) =>
        q.VeTodo || q.Es(Roles.SecretariaComite) || (q.EsLider && q.Frentes.Contains(comite));

    /// <summary>C, M: el coordinador, la secretaría de comité y el líder de ese comité.</summary>
    private static bool Gestiona(Alcance q, string comite) =>
        q.Es(Roles.Coordinador, Roles.SecretariaComite) || (q.EsLider && q.Frentes.Contains(comite));

    [HttpGet("acuerdos")]
    public async Task<IActionResult> Listar(string? comite, string? situacion, bool soloAbiertos = false, CancellationToken ct = default)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var d = await _svc.CargarAsync(ct: ct);
        return Ok(d.Acuerdos.Where(a => Ve(q, a.Comite))
            .Where(a => comite is null || a.Comite == comite)
            .Select(a => ServicioCalidad.Fila(a, d))
            .Where(f => situacion is null || f.Situacion == situacion)
            .Where(f => !soloAbiertos || f.Abierto)
            .OrderByDescending(f => f.Abierto).ThenByDescending(f => f.FechaSesion).ThenBy(f => f.IdAcuerdo)
            .ToList());
    }

    [HttpGet("acuerdos/opciones")]
    public async Task<IActionResult> Opciones(CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var comites = ReglasCalidad.PrefijoComite.Keys.ToList();
        return Ok(new
        {
            comites = comites.Where(c => Ve(q, c)).ToList(),
            comitesGestiona = comites.Where(c => Gestiona(q, c)).ToList(),
            personas = await _db.Personas.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.Nombre).Select(p => new { p.IdPersona, p.Nombre, p.Frente }).ToListAsync(ct),
            estados = ReglasCalidad.EstadosAcuerdo
        });
    }

    [HttpGet("acuerdos/{id}")]
    public async Task<IActionResult> Ficha(string id, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var a = d.Acuerdos.FirstOrDefault(x => x.IdAcuerdo == id);
        if (a is null) return NotFound(new ErrorDto("El acuerdo no existe."));
        if (!Ve(q, a.Comite)) return Forbid();
        var gestiona = Gestiona(q, a.Comite);
        return Ok(new
        {
            fila = ServicioCalidad.Fila(a, d),
            eventos = (await _db.EventosSeguimiento.AsNoTracking().Where(e => e.Entidad == "Acuerdo" && e.IdRef == id).OrderByDescending(e => e.FechaUtc).ToListAsync(ct))
                .Select(e => new { e.Id, fecha = Reloj.ALima(e.FechaUtc), e.Tipo, e.Antes, e.Despues, e.Detalle, e.Usuario }),
            items = d.Items.Where(i => i.IdAcuerdo == id || i.IdOrigen == id || i.IdItem == a.ItemRelacionado).Select(i => ServicioCalidad.Fila(i, d)).ToList(),
            // Líneas base de proyectos aprobadas o cambiadas con este acuerdo (RF-PRY-05)
            lineasBase = await _db.LineasBase.AsNoTracking().Where(l => l.Acuerdo == id && l.IdElemento == l.IdProyecto)
                .OrderBy(l => l.IdProyecto).ThenBy(l => l.Version).Select(l => new { l.IdProyecto, l.Version, l.Inicio, l.Fin, l.Motivo, l.FechaUtc }).ToListAsync(ct),
            auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Acuerdo) && e.EntidadId == id).OrderBy(e => e.FechaUtc).ToListAsync(ct),
            siguientes = gestiona ? ReglasCalidad.TransicionesAcuerdo.GetValueOrDefault(a.Estado) ?? Array.Empty<string>() : Array.Empty<string>(),
            puedeGestionar = gestiona
        });
    }

    /// <summary>RF-ACU-01: el ID ACU-&lt;comité&gt;-000 lo genera el sistema, correlativo por comité.</summary>
    [HttpPost("acuerdos")]
    public async Task<IActionResult> Crear([FromBody] NuevoAcuerdoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!ReglasCalidad.PrefijoComite.TryGetValue(dto.Comite, out var pref)) return BadRequest(new ErrorDto("Comité no válido."));
        if (!Gestiona(q, dto.Comite)) return BadRequest(new ErrorDto("Registran acuerdos el coordinador, la secretaría de comité y el líder de ese comité."));
        if (string.IsNullOrWhiteSpace(dto.Texto) || string.IsNullOrWhiteSpace(dto.Responsable)) return BadRequest(new ErrorDto("El texto del acuerdo y el responsable son obligatorios."));
        if (dto.FechaComprometida is null) return BadRequest(new ErrorDto("Indique la fecha comprometida."));
        if (dto.FechaSesion > Reloj.Hoy()) return BadRequest(new ErrorDto("La fecha de sesión no puede ser futura."));

        var prefijo = $"ACU-{pref}-";
        var existentes = await _db.Acuerdos.Where(x => x.IdAcuerdo.StartsWith(prefijo)).Select(x => x.IdAcuerdo).ToListAsync(ct);
        var n = existentes.Select(x => int.TryParse(x[prefijo.Length..], out var v) ? v : 0).DefaultIfEmpty(0).Max() + 1;
        var hoy = Reloj.Hoy();
        var a = new Acuerdo
        {
            IdAcuerdo = $"{prefijo}{n:000}",
            Comite = dto.Comite,
            FechaSesion = dto.FechaSesion,
            NumeroActa = ItemsController.Nulo(dto.NumeroActa),
            EnlaceActa = ItemsController.Nulo(dto.EnlaceActa),
            Texto = dto.Texto.Trim(),
            Responsable = dto.Responsable.Trim(),
            FechaComprometidaOriginal = dto.FechaComprometida,
            FechaComprometidaVigente = dto.FechaComprometida,
            Estado = "Pendiente",
            ItemRelacionado = ItemsController.Nulo(dto.ItemRelacionado)?.ToUpperInvariant(),
            FechaUltimaActualizacion = hoy
        };
        _db.Acuerdos.Add(a);
        Ev(a.IdAcuerdo, "Creación", null, "Pendiente", a.Texto, q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { a.IdAcuerdo });
    }

    [HttpPut("acuerdos/{id}")]
    public async Task<IActionResult> Editar(string id, [FromBody] EditarAcuerdoDto dto, CancellationToken ct)
    {
        var (a, _, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (string.IsNullOrWhiteSpace(dto.Texto) || string.IsNullOrWhiteSpace(dto.Responsable)) return BadRequest(new ErrorDto("El texto y el responsable son obligatorios."));
        a!.Texto = dto.Texto.Trim();
        a.Responsable = dto.Responsable.Trim();
        a.NumeroActa = ItemsController.Nulo(dto.NumeroActa);
        a.EnlaceActa = ItemsController.Nulo(dto.EnlaceActa);
        a.ItemRelacionado = ItemsController.Nulo(dto.ItemRelacionado)?.ToUpperInvariant();
        a.FechaUltimaActualizacion = Reloj.Hoy();
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    [HttpPost("acuerdos/{id}/reprogramar")]
    public async Task<IActionResult> Reprogramar(string id, [FromBody] ReprogramarDto dto, CancellationToken ct)
    {
        var (a, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (ReglasCalidad.AcuerdoCerrado(a!.Estado)) return BadRequest(new ErrorDto("El acuerdo está cerrado."));
        if (string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("Indique el motivo."));
        Ev(id, "Reprogramación", a.FechaComprometidaVigente?.ToString("dd/MM/yyyy"), dto.Fecha.ToString("dd/MM/yyyy"), ItemsController.Unir(dto.Motivo, dto.Comentario), q!);
        a.FechaComprometidaOriginal ??= dto.Fecha;
        a.FechaComprometidaVigente = dto.Fecha;
        a.Reprogramaciones++;
        a.FechaUltimaActualizacion = Reloj.Hoy();
        _db.AccionAuditoria = "Reprogramar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>Un acuerdo Cumplido exige fecha de cumplimiento y evidencia (RF-ACU-01).</summary>
    [HttpPost("acuerdos/{id}/estado")]
    public async Task<IActionResult> Estado(string id, [FromBody] EstadoAcuerdoDto dto, CancellationToken ct)
    {
        var (a, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (!ReglasCalidad.TransicionesAcuerdo.TryGetValue(a!.Estado, out var perm) || !perm.Contains(dto.Estado))
            return BadRequest(new ErrorDto($"No se puede pasar de {a.Estado} a {dto.Estado}."));
        if (dto.Estado == "Cumplido")
        {
            if (string.IsNullOrWhiteSpace(dto.Evidencia)) return BadRequest(new ErrorDto("Un acuerdo Cumplido exige evidencia (RF-ACU-01)."));
            var fecha = dto.Fecha ?? Reloj.Hoy();
            if (fecha > Reloj.Hoy()) return BadRequest(new ErrorDto("La fecha de cumplimiento no puede ser futura."));
            a.FechaCumplimiento = fecha;
            a.Evidencia = dto.Evidencia.Trim();
        }
        if (dto.Estado == "Dejado sin efecto" && string.IsNullOrWhiteSpace(dto.Comentario)) return BadRequest(new ErrorDto("Indique el motivo."));
        Ev(id, "Estado", a.Estado, dto.Estado, ItemsController.Unir(dto.Evidencia, dto.Comentario), q!);
        a.Estado = dto.Estado;
        a.FechaUltimaActualizacion = Reloj.Hoy();
        _db.AccionAuditoria = "CambioEstado";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------ agenda por excepción

    /// <summary>
    /// RF-ACU-03 y 04: agenda por excepción de un comité, generada de los datos: vencidos, en riesgo de SLA, bloqueados,
    /// sobreasignaciones y decisiones pendientes del frente.
    /// </summary>
    [HttpGet("comites/agenda")]
    public async Task<IActionResult> Agenda(string comite, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!ReglasCalidad.PrefijoComite.ContainsKey(comite)) return BadRequest(new ErrorDto("Comité no válido."));
        if (!Ve(q, comite)) return BadRequest(new ErrorDto("Su rol no ve la agenda de este comité."));

        var dc = await _svc.CargarAsync(ct: ct);
        var dt = await _tck.CargarAsync(ct: ct);
        var dp = await _pry.CargarAsync(ct: ct);
        var de = await _esp.CargarAsync(ct: ct);

        var items = dc.Items.Where(i => i.Frente == comite).Select(i => ServicioCalidad.Fila(i, dc)).Where(f => f.Abierto).ToList();
        var acuerdos = dc.Acuerdos.Where(a => a.Comite == comite).Select(a => ServicioCalidad.Fila(a, dc)).Where(f => f.Abierto).ToList();
        var tickets = dt.Tickets.Where(t => t.Frente == comite).Select(t => ServicioTickets.Fila(t, dt)).Where(f => f.Abierto).ToList();
        var proyectos = dp.Proyectos.Where(p => p.Frente == comite).ToList();
        var idsPry = proyectos.Select(p => p.IdProyecto).ToHashSet();
        var actividades = dp.Actividades.Where(a => idsPry.Contains(a.IdProyecto)).Select(a => ServicioProyectos.Fila(a, dp)).Where(f => f.Abierta).ToList();

        var vencidos = new List<FilaAgenda>();
        vencidos.AddRange(items.Where(i => i.Situacion == "Vencido" || i.Alertas.Contains("remediación"))
            .Select(i => new FilaAgenda(i.IdItem, $"{i.TipoItem}: {i.Titulo}", i.DuenoSeguimiento,
                i.Alertas.Contains("remediación") ? $"Fuera del plazo de remediación ({i.LimiteRemediacion:dd/MM/yyyy})" : $"Vencido el {i.FechaComprometidaVigente:dd/MM/yyyy} · {i.DiasDesvio} d de desvío", $"/items/{i.IdItem}")));
        vencidos.AddRange(acuerdos.Where(a => a.Situacion == "Vencido")
            .Select(a => new FilaAgenda(a.IdAcuerdo, a.Texto, a.Responsable, $"Vencido el {a.FechaComprometidaVigente:dd/MM/yyyy} · acta {a.NumeroActa}", $"/acuerdos/{a.IdAcuerdo}")));
        vencidos.AddRange(actividades.Where(a => a.Situacion == "Vencida")
            .Select(a => new FilaAgenda(a.IdActividad, $"{a.IdProyecto} · {a.Nombre}", a.Dueno, $"Línea base {a.FinPlan:dd/MM/yyyy} · {a.DiasDesvio} d de desvío", $"/proyectos/actividades/{a.IdActividad}")));
        vencidos.AddRange(tickets.Where(t => t.SlaAtencion?.Resultado == "Vencido" || t.Alertas.Any(x => x.StartsWith("SLA de atención vencido")))
            .Select(t => new FilaAgenda(t.IdTicket, $"{t.Cliente} · {t.Descripcion}", t.Ejecutor ?? t.DuenoSeguimiento, "SLA de atención vencido", $"/tickets/{t.IdTicket}")));

        var riesgo = tickets.Where(t => t.FechaAtencion is null && t.SlaAtencion is { Semaforo: "r" } m && m.Resultado != "Vencido")
            .Select(t => new FilaAgenda(t.IdTicket, $"{t.Cliente} · {t.Descripcion}", t.Ejecutor ?? t.DuenoSeguimiento,
                $"{Math.Round((t.SlaAtencion!.Pct ?? 0) * 100)} % del SLA consumido · vence {t.SlaAtencion.FechaObjetivo:dd/MM HH:mm}", $"/tickets/{t.IdTicket}"))
            .Concat(actividades.Where(a => a.Situacion == "En riesgo")
                .Select(a => new FilaAgenda(a.IdActividad, $"{a.IdProyecto} · {a.Nombre}", a.Dueno, $"Fin estimado {a.FinEstimado:dd/MM/yyyy} pasa la línea base", $"/proyectos/actividades/{a.IdActividad}")))
            .ToList();

        var bloqueados = items.Where(i => i.Bloqueo is { } b && b != "Ninguno")
            .Select(i => new FilaAgenda(i.IdItem, i.Titulo, i.DuenoSeguimiento, $"Bloqueo: {i.Bloqueo}", $"/items/{i.IdItem}"))
            .Concat(actividades.Where(a => a.Estado == "Bloqueada" || (a.Bloqueo is { } b2 && b2 != "Ninguno"))
                .Select(a => new FilaAgenda(a.IdActividad, $"{a.IdProyecto} · {a.Nombre}", a.Dueno, $"Bloqueo: {a.Bloqueo}", $"/proyectos/actividades/{a.IdActividad}")))
            .Concat(tickets.Where(t => t.Bloqueo is { } b3 && b3 != "Ninguno")
                .Select(t => new FilaAgenda(t.IdTicket, t.Descripcion, t.Ejecutor, $"Bloqueo: {t.Bloqueo}", $"/tickets/{t.IdTicket}")))
            .ToList();

        // Sobreasignación (RN-13) de los especialistas del frente en las próximas semanas
        var semanas = ServicioEspecialistas.SemanasDesde(de.Hoy, de.Cfg.SemanasCarga);
        var abiertas = de.Asignaciones.Select(a => (a, c: Reglas.Calcular(a, de.Consumidas(a.IdPersona, a.CodigoTrabajo), de.Hoy, de.Cal, de.Cfg)))
            .Where(x => x.c.Abierta).ToList();
        var sobre = new List<FilaAgenda>();
        foreach (var p in de.Personas.Values.Where(x => x.Activo && x.Frente == comite))
        {
            var exceso = ServicioEspecialistas.Carga(p, de, semanas, abiertas).Where(s => s.PctCarga > 1).ToList();
            if (exceso.Count > 0)
                sobre.Add(new FilaAgenda(p.IdPersona, p.Nombre, null,
                    string.Join(" · ", exceso.Select(s => $"sem. {s.Semana:dd/MM}: {Math.Round((s.PctCarga ?? 0) * 100)} %")),
                    $"/tableros/especialistas/persona/{p.IdPersona}"));
        }

        var decisiones = items.Where(i => i.RequiereDecision)
            .Select(i => new FilaAgenda(i.IdItem, i.DecisionSolicitada ?? i.Titulo, i.DuenoSeguimiento, i.Titulo, $"/items/{i.IdItem}"))
            .Concat(items.Where(i => i.Estado == "Propuesta")
                .Select(i => new FilaAgenda(i.IdItem, $"Aprobar la iniciativa: {i.Titulo}", i.DuenoSeguimiento, "Iniciativa interna en Propuesta: avanza solo con acuerdo", $"/items/{i.IdItem}")))
            .Concat(proyectos.Where(p => p.Estado == "Propuesto")
                .Select(p => new FilaAgenda(p.IdProyecto, $"Aprobar el proyecto: {p.Nombre}", p.Responsable, p.Justificacion, $"/proyectos/{p.IdProyecto}")))
            .Concat(proyectos.Where(p => p.Tipo == ReglasProyecto.TipoProyecto && !p.LineaBaseAprobada && p.Estado is "Aprobado" or "En planificación")
                .Select(p => new FilaAgenda(p.IdProyecto, $"Aprobar la línea base de {p.Nombre}", p.Responsable, null, $"/proyectos/{p.IdProyecto}")))
            .Concat(dp.Actividades.Where(a => idsPry.Contains(a.IdProyecto) && a.EstadoRequerimiento == "Estimado")
                .Select(a => new FilaAgenda(a.IdActividad, $"Aprobar o rechazar el requerimiento: {a.Nombre}", a.Dueno, $"Estimado en {a.HorasPorCompletar:0.##} h", $"/proyectos/actividades/{a.IdActividad}")))
            .ToList();

        var acuerdosAbiertos = acuerdos.Where(a => a.Situacion != "Vencido")
            .Select(a => new FilaAgenda(a.IdAcuerdo, a.Texto, a.Responsable, $"{a.Estado} · vence {a.FechaComprometidaVigente:dd/MM/yyyy}{(a.Reprogramaciones > 0 ? $" · {a.Reprogramaciones} reprogramaciones" : "")}", $"/acuerdos/{a.IdAcuerdo}"))
            .ToList();

        var lider = (await _db.Parametros.AsNoTracking().Where(x => x.Clave.StartsWith("responsable_") && x.Nombre.EndsWith(comite)).Select(x => x.Valor).FirstOrDefaultAsync(ct));
        return Ok(new AgendaComite(comite, Reloj.AhoraLima(), lider, new List<SeccionAgenda>
        {
            new("vencidos", "1. Vencidos", vencidos),
            new("riesgo", "2. En riesgo (SLA y línea base)", riesgo),
            new("bloqueados", "3. Bloqueados", bloqueados),
            new("sobreasignacion", "4. Sobreasignaciones", sobre),
            new("decisiones", "5. Decisiones pendientes del comité", decisiones),
            new("acuerdos", "6. Seguimiento de acuerdos abiertos", acuerdosAbiertos)
        }));
    }

    private async Task<(Acuerdo?, Alcance?, IActionResult?)> ParaGestionar(string id, CancellationToken ct)
    {
        var a = await _db.Acuerdos.FindAsync(new object[] { id }, ct);
        if (a is null) return (null, null, NotFound(new ErrorDto("El acuerdo no existe.")));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Gestiona(q, a.Comite)) return (null, null, BadRequest(new ErrorDto("Lo actualizan el coordinador, la secretaría de comité y el líder de ese comité.")));
        return (a, q, null);
    }

    private void Ev(string id, string tipo, string? antes, string? despues, string? detalle, Alcance q) =>
        _db.EventosSeguimiento.Add(new EventoSeguimiento
        {
            Entidad = "Acuerdo", IdRef = id, Tipo = tipo, Antes = ItemsController.Cortar(antes, 200), Despues = ItemsController.Cortar(despues, 200),
            Detalle = ItemsController.Cortar(detalle, 500), Usuario = q.Usuario
        });
}

/// <summary>MOD-13 · Tablero de Calidad y Mejora Continua (RF-TAB-01 a 04), en línea o desde un corte.</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TableroCalidad)]
public class TableroCalidadController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioCalidad _svc;
    private readonly ServicioTickets _tck;
    private readonly ServicioCortes _cortes;

    public TableroCalidadController(AppDbContext db, ServicioCalidad svc, ServicioTickets tck, ServicioCortes cortes)
    {
        _db = db;
        _svc = svc;
        _tck = tck;
        _cortes = cortes;
    }

    [HttpGet("calidad")]
    public async Task<IActionResult> Calidad(long? corte, string? frente, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.VeTodo || (q.EsLider && q.Frentes.Contains("Calidad y Mejora Continua"))))
            return BadRequest(new ErrorDto("Ve el tablero de Calidad y Mejora Continua el líder de ese frente, la Gerencia, el coordinador y el administrador."));
        if (corte is { } idCorte)
        {
            var c = await _db.Cortes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == idCorte, ct);
            var b = c is null ? null : await _cortes.LeerCalidadAsync(idCorte, ct);
            if (c is null || b is null) return NotFound(new ErrorDto("El corte no existe o no tiene el tablero de Calidad (los cortes anteriores al MVP 4 no lo incluyen)."));
            return Ok(ServicioCalidad.Armar(b, "Corte", c.Id, c.FechaHoraUtc, $"{c.Tipo} v{c.Version}", frente));
        }
        var d = await _svc.CargarAsync(ct: ct);
        var dt = await _tck.CargarAsync(ct: ct);
        var baseC = ServicioCalidad.ArmarBase(d, ServicioCalidad.CalidadTickets(dt.Tickets.Select(t => ServicioTickets.Fila(t, dt))));
        return Ok(ServicioCalidad.Armar(baseC, "En línea", null, DateTime.UtcNow, null, frente));
    }
}
