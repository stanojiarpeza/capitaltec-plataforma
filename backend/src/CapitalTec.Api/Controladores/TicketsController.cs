using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record NuevoTicketDto(string IdCliente, string Canal, DateTime FechaRecepcion, string Solicitante, string Descripcion,
    string? EvidenciaInicial, string? Servicio, string? Origen, string? Frente);
public record ClasificarDto(string TipoTicket, string Categoria, string Impacto, string Urgencia, string? Frente, string? Origen, string? Servicio);
public record DerivarDto(string Frente, string? Comentario);
public record AsignarTicketDto(List<string> Especialistas, string IdEjecutor, string DuenoSeguimiento, decimal HhEstimada, string? Servicio, string? Comentario);
public record EstadoDto(string Estado, DateTime? Fecha, string? Comentario, string? CodigoResolucion, string? EvidenciaResolucion,
    string? ValidadoPor, string? MotivoCancelacion, string? AutorizadoPor);
public record FechaDto(DateTime? Fecha);
public record PausaDto(DateTime Inicio, DateTime? Fin, string? Motivo, bool Permitida, string? Comentario);
public record CompromisoDto(DateTime Fecha, string? Motivo, string? Aprobador, bool? Comunicado);
public record SeguridadDto(bool Posible, string? IdHallazgo);
public record VinculoDto(string TipoItem, string IdItem, string? Nota);
public record SeguimientoTicketDto(string? ProximoPaso, string? Bloqueo);

/// <summary>MOD-05 y MOD-06 · Bandeja de mesa de ayuda (P-08) y ficha del ticket (P-09). Las fechas llegan y salen en hora de Lima.</summary>
[ApiController]
[Route("api/tickets")]
[Authorize(Policy = Politicas.LeerTickets)]
public class TicketsController : ControllerBase
{
    private static readonly string[] FrentesMesa = { "Infraestructura", "Mantenimiento y Soporte" };
    private readonly AppDbContext _db;
    private readonly ServicioTickets _svc;
    private readonly ServicioEspecialistas _esp;

    public TicketsController(AppDbContext db, ServicioTickets svc, ServicioEspecialistas esp)
    {
        _db = db;
        _svc = svc;
        _esp = esp;
    }

    // ------------------------------------------------------------------ alcance

    /// <summary>Tickets: Admin, Gerencia y Coord L · Líder C, M, L (su frente) · Mesa C, M, L · Especialista L (asignados).</summary>
    internal static bool Ve(Alcance q, Ticket t, HashSet<string> asignados) =>
        q.VeTodo || q.Es(Roles.MesaAyuda) || Gestiona(q, t) || (q.IdPersona is not null && (t.IdEjecutor == q.IdPersona || asignados.Contains(t.IdTicket)));

    internal static bool Gestiona(Alcance q, Ticket t) =>
        q.Es(Roles.MesaAyuda) ||
        (q.EsLider && (t.Frente is null ? q.Frentes.Overlaps(FrentesMesa) : q.Frentes.Contains(t.Frente)));

    private async Task<HashSet<string>> AsignadosAsync(Alcance q, CancellationToken ct) =>
        q.IdPersona is null ? new HashSet<string>()
        : (await _db.Asignaciones.Where(a => a.IdPersona == q.IdPersona && a.CodigoTrabajo.StartsWith("TCK-"))
            .Select(a => a.CodigoTrabajo).ToListAsync(ct)).ToHashSet();

    [HttpGet]
    public async Task<IActionResult> Listar(string? estado, string? frente, string? prioridad, string? cliente, string? alerta,
        bool soloAbiertos = false, bool mios = false, CancellationToken ct = default)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var asignados = await AsignadosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var filas = d.Tickets.Where(t => Ve(q, t, asignados))
            .Where(t => !mios || t.IdEjecutor == q.IdPersona || asignados.Contains(t.IdTicket))
            .Select(t => ServicioTickets.Fila(t, d))
            .Where(f => estado is null || f.Estado == estado)
            .Where(f => frente is null || (frente == "Sin frente" ? f.Frente is null : f.Frente == frente))
            .Where(f => prioridad is null || f.Prioridad == prioridad)
            .Where(f => cliente is null || f.IdCliente == cliente)
            .Where(f => !soloAbiertos || f.Abierto)
            .Where(f => alerta is null || (alerta == "cualquiera" ? f.Alertas.Count > 0 : f.Alertas.Any(a => a.StartsWith(alerta, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(f => f.Abierto).ThenByDescending(f => f.SlaAtencion?.Pct ?? -1).ThenByDescending(f => f.FechaRecepcion)
            .ToList();
        return Ok(filas);
    }

    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones(CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var responsables = await _db.Parametros.AsNoTracking().Where(p => p.Clave.StartsWith("responsable_")).ToListAsync(ct);
        return Ok(new
        {
            clientes = await _db.Clientes.AsNoTracking().Where(c => c.Activo).OrderBy(c => c.IdCliente)
                .Select(c => new { c.IdCliente, c.Nombre, c.VentanaServicio }).ToListAsync(ct),
            servicios = await _db.Servicios.AsNoTracking().Where(s => s.Activo).OrderBy(s => s.Nombre).Select(s => new { s.Nombre, s.IdCliente }).ToListAsync(ct),
            especialistas = await _db.Personas.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.Nombre)
                .Select(p => new { p.IdPersona, p.Nombre, p.Frente, p.Especialidad }).ToListAsync(ct),
            responsables = responsables.Select(p => new { frente = p.Nombre.Replace("Responsable del frente ", ""), nombre = p.Valor }),
            puedeRegistrar = q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Overlaps(FrentesMesa)),
            usuario = q.NombreCompleto
        });
    }

    /// <summary>Ficha del ticket (P-09, nivel 3): fechas canónicas, SLA, pausas, Hoja de Tareas, asignaciones, vínculos e historial.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Ficha(string id, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var asignados = await AsignadosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var t = d.Tickets.FirstOrDefault(x => x.IdTicket == id);
        if (t is null) return NotFound(new ErrorDto("El ticket no existe."));
        if (!Ve(q, t, asignados)) return Forbid();

        var de = await _esp.CargarAsync(ct: ct);
        var gestiona = Gestiona(q, t);
        var ejecutor = q.IdPersona is not null && (t.IdEjecutor == q.IdPersona || asignados.Contains(t.IdTicket));
        var siguientes = ReglasTicket.Transiciones[t.Estado]
            .Where(e => gestiona || (ejecutor && ReglasTicket.EstadosDelEjecutor.Contains(e)))
            .Where(e => e != "Cancelado" || t.FechaInicioAtencionUtc is null)
            .ToList();

        return Ok(new
        {
            fila = ServicioTickets.Fila(t, d),
            pausas = d.Pausas[id].OrderBy(p => p.InicioUtc).Select(p => new
            {
                p.Id, inicio = Reloj.ALima(p.InicioUtc), fin = p.FinUtc is { } f ? Reloj.ALima(f) : (DateTime?)null,
                p.HorasRegistradas, p.Motivo, p.Permitida, p.Comentario, p.Usuario
            }),
            eventos = (await _db.EventosTicket.AsNoTracking().Where(e => e.IdTicket == id).OrderBy(e => e.FechaUtc).ToListAsync(ct))
                .Select(e => new { e.Id, fecha = Reloj.ALima(e.FechaUtc), e.Tipo, e.Antes, e.Despues, e.Detalle, e.Usuario }),
            vinculos = await _db.VinculosTicket.AsNoTracking().Where(v => v.IdTicket == id).OrderBy(v => v.FechaUtc).ToListAsync(ct),
            registros = de.Registros.Where(r => string.Equals(r.CodigoTrabajo, id, StringComparison.OrdinalIgnoreCase))
                .Select(r => ServicioEspecialistas.Fila(r, de)).ToList(),
            asignaciones = de.Asignaciones.Where(a => a.CodigoTrabajo == id).Select(a => ServicioEspecialistas.Fila(a, de)).ToList(),
            auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Ticket) && e.EntidadId == id).OrderBy(e => e.FechaUtc).ToListAsync(ct),
            siguientes,
            puedeGestionar = gestiona,
            esEjecutor = ejecutor,
            plazoReapertura = d.Cfg.Num("dias_plazo_reapertura", 15)
        });
    }

    // ------------------------------------------------------------------ registro y calificación

    /// <summary>RF-TCK-01 y 02: correlativo único del sistema y datos obligatorios; el ticket entra al registro de trabajos.</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.RegistrarTickets)]
    public async Task<IActionResult> Registrar([FromBody] NuevoTicketDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Overlaps(FrentesMesa))))
            return BadRequest(new ErrorDto("Registran tickets la mesa de ayuda y los responsables de Infraestructura y de Mantenimiento y Soporte."));
        var faltan = new List<string>();
        if (string.IsNullOrWhiteSpace(dto.IdCliente)) faltan.Add("cliente");
        if (string.IsNullOrWhiteSpace(dto.Canal)) faltan.Add("canal");
        if (dto.FechaRecepcion == default) faltan.Add("fecha y hora de recepción");
        if (string.IsNullOrWhiteSpace(dto.Solicitante)) faltan.Add("solicitante");
        if (string.IsNullOrWhiteSpace(dto.Descripcion)) faltan.Add("descripción");
        if (string.IsNullOrWhiteSpace(dto.EvidenciaInicial)) faltan.Add("evidencia inicial");
        if (faltan.Count > 0) return BadRequest(new ErrorDto("Sin estos datos el ticket no se guarda (RF-TCK-02): " + string.Join(", ", faltan) + "."));
        var cliente = await _db.Clientes.FindAsync(new object[] { dto.IdCliente }, ct);
        if (cliente is null || !cliente.Activo) return BadRequest(new ErrorDto("El cliente no existe o está inactivo."));
        if (!await EnCatalogo("Canal", dto.Canal)) return BadRequest(new ErrorDto($"El canal \"{dto.Canal}\" no está en el catálogo."));
        var recepcionUtc = Reloj.AUtc(dto.FechaRecepcion);
        if (recepcionUtc > DateTime.UtcNow.AddMinutes(5)) return BadRequest(new ErrorDto("La fecha de recepción no puede ser futura."));
        if (dto.Frente is { Length: > 0 } fr && !FrentesMesa.Contains(fr)) return BadRequest(new ErrorDto("El frente es Infraestructura o Mantenimiento y Soporte."));

        var id = await Correlativos.SiguienteTicketAsync(_db, ct);
        var t = new Ticket
        {
            IdTicket = id,
            FechaRecepcionUtc = recepcionUtc,
            FechaRegistroUtc = DateTime.UtcNow,
            Canal = dto.Canal,
            RegistradoPor = q.NombreCompleto,
            IdCliente = cliente.IdCliente,
            Solicitante = dto.Solicitante.Trim(),
            Descripcion = dto.Descripcion.Trim(),
            EvidenciaInicial = dto.EvidenciaInicial!.Trim(),
            Servicio = string.IsNullOrWhiteSpace(dto.Servicio) ? null : dto.Servicio,
            Origen = dto.Origen ?? "Ticket de mesa de ayuda",
            Frente = string.IsNullOrWhiteSpace(dto.Frente) ? null : dto.Frente,
            Estado = "Registrado"
        };
        _db.Tickets.Add(t);
        SincronizarTrabajo(t, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        Evento(t, "Estado", null, "Registrado", "Ticket registrado", q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { t.IdTicket });
    }

    /// <summary>RF-TCK-03 y RF-SLA-01: la prioridad sale de la matriz y la fecha objetivo del SLA aplicable; ninguna se digita.</summary>
    [HttpPost("{id}/clasificar")]
    public async Task<IActionResult> Clasificar(string id, [FromBody] ClasificarDto dto, CancellationToken ct)
    {
        var (t, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (t!.Estado is "Cerrado" or "Cancelado") return BadRequest(new ErrorDto("El ticket está cerrado o cancelado."));
        if (string.IsNullOrWhiteSpace(dto.Categoria)) return BadRequest(new ErrorDto("La categoría es obligatoria."));
        foreach (var (cat, val) in new[] { ("Tipo de ticket", dto.TipoTicket), ("Impacto", dto.Impacto), ("Urgencia", dto.Urgencia) })
            if (!await EnCatalogo(cat, val)) return BadRequest(new ErrorDto($"\"{val}\" no está en el catálogo {cat}."));
        var d = await _svc.CargarAsync(ct: ct);
        var prioridad = ServicioTickets.Prioridad(d.Matriz, dto.Impacto, dto.Urgencia);
        if (prioridad is null) return BadRequest(new ErrorDto("La matriz impacto × urgencia no tiene esa combinación. Revísela en Parámetros."));

        var antes = $"{t.TipoTicket} · {t.Prioridad}";
        var cambiaPrioridad = t.Prioridad is not null && t.Prioridad != prioridad;
        t.TipoTicket = dto.TipoTicket;
        t.Categoria = dto.Categoria.Trim();
        t.Impacto = dto.Impacto;
        t.Urgencia = dto.Urgencia;
        t.Prioridad = prioridad;
        if (dto.Origen is { Length: > 0 }) t.Origen = dto.Origen;
        if (dto.Servicio is { Length: > 0 }) t.Servicio = dto.Servicio;
        var (contr, interno, objetivo) = ServicioTickets.ObjetivoAtencion(t, d);
        if (contr is null && interno is null)
            return BadRequest(new ErrorDto("No hay un compromiso SLA de atención aplicable (cliente, tipo y prioridad). Regístrelo en la Matriz SLA: sin ID SLA no se puede clasificar."));
        t.IdSla = (contr ?? interno)!.IdSla;
        t.IdSlaInterno = interno?.IdSla;
        t.FechaObjetivoSlaUtc = objetivo is { } o ? Reloj.AUtc(o) : null;
        if (t.FechaCalificacionUtc is null)
        {
            t.FechaCalificacionUtc = DateTime.UtcNow;
            t.CalificadoPor = q!.NombreCompleto;
        }
        if (dto.Frente is { Length: > 0 } fr && fr != t.Frente)
        {
            if (!FrentesMesa.Contains(fr)) return BadRequest(new ErrorDto("El frente es Infraestructura o Mantenimiento y Soporte."));
            Evento(t, "Derivación", t.Frente ?? "(sin frente)", fr, "Derivación al clasificar", q!);
            t.Frente = fr;
            t.FechaDerivacionUtc = DateTime.UtcNow;
            t.DerivadoPor = q!.NombreCompleto;
        }
        if (t.Estado == "Registrado") CambiarEstado(t, "Clasificado", "Clasificación", q!);
        else Evento(t, "Clasificación", antes, $"{t.TipoTicket} · {t.Prioridad}",
            cambiaPrioridad ? "Cambio de prioridad: se recalculó la fecha objetivo del SLA" : "Reclasificación", q!);
        SincronizarTrabajo(t, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        _db.AccionAuditoria = cambiaPrioridad ? "CambioPrioridad" : "Clasificar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-TCK-04: Infraestructura la asigna Luis Moreno; el resto, Luigi Limaylla. La derivación registra quién y cuándo.</summary>
    [HttpPost("{id}/derivar")]
    public async Task<IActionResult> Derivar(string id, [FromBody] DerivarDto dto, CancellationToken ct)
    {
        var (t, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (!FrentesMesa.Contains(dto.Frente)) return BadRequest(new ErrorDto("El frente es Infraestructura o Mantenimiento y Soporte."));
        if (t!.Frente == dto.Frente) return BadRequest(new ErrorDto("El ticket ya está en ese frente."));
        Evento(t, "Derivación", t.Frente ?? "(sin frente)", dto.Frente, dto.Comentario, q!);
        t.Frente = dto.Frente;
        t.FechaDerivacionUtc = DateTime.UtcNow;
        t.DerivadoPor = q!.NombreCompleto;
        SincronizarTrabajo(t, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        _db.AccionAuditoria = "Derivar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-TCK-05: asigna a uno o más especialistas y crea su fila en el Cuadro de asignación.</summary>
    [HttpPost("{id}/asignar")]
    public async Task<IActionResult> Asignar(string id, [FromBody] AsignarTicketDto dto, CancellationToken ct)
    {
        var (t, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (t!.Estado is not ("Clasificado" or "Asignado" or "En atención" or "Reabierto"))
            return BadRequest(new ErrorDto("Para asignar, el ticket debe estar clasificado (con tipo, prioridad e ID SLA)."));
        if (t.Frente is null) return BadRequest(new ErrorDto("Derive el ticket a un frente antes de asignarlo."));
        if (dto.Especialistas.Count == 0 || !dto.Especialistas.Contains(dto.IdEjecutor))
            return BadRequest(new ErrorDto("Elija uno o más especialistas e indique cuál es el ejecutor principal."));
        if (string.IsNullOrWhiteSpace(dto.DuenoSeguimiento)) return BadRequest(new ErrorDto("Indique el dueño del seguimiento."));
        if (dto.HhEstimada <= 0) return BadRequest(new ErrorDto("Indique las H/H estimadas para el Cuadro de asignación."));
        var servicio = dto.Servicio ?? t.Servicio ?? await _db.Servicios.Where(s => s.IdCliente == t.IdCliente && s.Activo).Select(s => s.Nombre).FirstOrDefaultAsync(ct);
        if (servicio is null || !await _db.Servicios.AnyAsync(s => s.Nombre == servicio && s.Activo, ct))
            return BadRequest(new ErrorDto("Elija el proyecto (producto – cliente) del ticket para el Cuadro de asignación."));

        var personas = await _db.Personas.Where(p => dto.Especialistas.Contains(p.IdPersona)).ToListAsync(ct);
        if (personas.Count != dto.Especialistas.Distinct().Count()) return BadRequest(new ErrorDto("Un especialista no existe."));
        if (personas.Any(p => !p.Activo)) return BadRequest(new ErrorDto("No se puede asignar trabajo a una persona inactiva (RF-MAE-01)."));

        var hoy = Reloj.Hoy();
        var objetivo = t.FechaObjetivoSlaUtc is { } o ? DateOnly.FromDateTime(Reloj.ALima(o)) : hoy;
        var existentes = (await _db.Asignaciones.Where(a => a.CodigoTrabajo == id).Select(a => a.IdPersona).ToListAsync(ct)).ToHashSet();
        var ids = await _db.Asignaciones.Select(a => a.IdAsignacion).ToListAsync(ct);
        var siguiente = ids.Select(i => int.TryParse(i.Replace("ASG-", ""), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        foreach (var p in personas.Where(x => !existentes.Contains(x.IdPersona)))
        {
            siguiente++;
            _db.Asignaciones.Add(new Asignacion
            {
                IdAsignacion = $"ASG-{siguiente:0000}",
                IdPersona = p.IdPersona,
                Proyecto = servicio,
                TipoTrabajo = "Ticket (TCK)",
                CodigoTrabajo = id,
                Detalle = t.Descripcion.Length > 400 ? t.Descripcion[..400] : t.Descripcion,
                Frente = t.Frente,
                LiderResponsable = q!.NombreCompleto,
                HhEstimada = dto.HhEstimada,
                FInicioPlan = hoy,
                FCierrePlan = objetivo < hoy ? hoy : objetivo,
                Aprobada = true,
                AprobadaPor = q.Usuario,
                AprobadaEnUtc = DateTime.UtcNow,
                Estado = "Pendiente",
                FechaUltimaActualizacion = hoy
            });
        }
        Evento(t, "Asignación", t.IdEjecutor, dto.IdEjecutor,
            $"Especialistas: {string.Join(", ", personas.Select(p => p.Nombre))} · dueño del seguimiento: {dto.DuenoSeguimiento}" +
            (string.IsNullOrWhiteSpace(dto.Comentario) ? "" : " · " + dto.Comentario), q!);
        t.IdEjecutor = dto.IdEjecutor;
        t.DuenoSeguimiento = dto.DuenoSeguimiento.Trim();
        t.Servicio = servicio;
        t.FechaAsignacionUtc ??= DateTime.UtcNow;
        if (t.Estado == "Clasificado") CambiarEstado(t, "Asignado", null, q!);
        _db.AccionAuditoria = "Asignar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------ ciclo de vida

    /// <summary>RF-TCK-06 a 10: transiciones cerradas y campos obligatorios por estado.</summary>
    [HttpPost("{id}/estado")]
    public async Task<IActionResult> Estado(string id, [FromBody] EstadoDto dto, CancellationToken ct)
    {
        var (t, q, ejecutor, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        var gestiona = Gestiona(q!, t!);
        if (!ReglasTicket.Transiciones.TryGetValue(t!.Estado, out var permitidas) || !permitidas.Contains(dto.Estado))
            return BadRequest(new ErrorDto($"No se puede pasar de {t.Estado} a {dto.Estado}. Siguientes permitidos: {string.Join(", ", ReglasTicket.Transiciones[t.Estado])}."));
        if (!gestiona && !(ejecutor && ReglasTicket.EstadosDelEjecutor.Contains(dto.Estado)))
            return BadRequest(new ErrorDto("Este cambio lo hace el responsable del frente o la mesa de ayuda."));

        var ahora = DateTime.UtcNow;
        var fecha = dto.Fecha is { } f ? Reloj.AUtc(f) : ahora;
        if (fecha > ahora.AddMinutes(5)) return BadRequest(new ErrorDto("La fecha no puede ser futura."));
        if (fecha < t.FechaRecepcionUtc) return BadRequest(new ErrorDto("La fecha es anterior a la recepción."));

        switch (dto.Estado)
        {
            case "Clasificado":
                return BadRequest(new ErrorDto("Use Clasificar: tipo, categoría, impacto, urgencia e ID SLA son obligatorios."));
            case "Asignado":
                return BadRequest(new ErrorDto("Use Asignar: el ejecutor y el dueño del seguimiento son obligatorios."));
            case "En atención":
                t.FechaInicioAtencionUtc ??= fecha;
                break;
            case "Resuelto":
                if (string.IsNullOrWhiteSpace(dto.CodigoResolucion) || string.IsNullOrWhiteSpace(dto.EvidenciaResolucion))
                    return BadRequest(new ErrorDto("Para resolver: código de resolución y evidencia (FSD 5.2)."));
                t.CodigoResolucion = dto.CodigoResolucion.Trim();
                t.EvidenciaResolucion = dto.EvidenciaResolucion.Trim();
                t.FechaAtencionUtc ??= fecha;
                t.FechaInicioAtencionUtc ??= t.FechaAtencionUtc;
                break;
            case "Cerrado":
                var validado = string.IsNullOrWhiteSpace(dto.ValidadoPor) ? q!.NombreCompleto : dto.ValidadoPor.Trim();
                t.ValidadoPor = validado;
                t.FechaCierreUtc = fecha;
                break;
            case "Cancelado":
                if (t.FechaInicioAtencionUtc is not null) return BadRequest(new ErrorDto("Un ticket atendido no se puede cancelar (RF-TCK-10)."));
                if (string.IsNullOrWhiteSpace(dto.MotivoCancelacion) || string.IsNullOrWhiteSpace(dto.AutorizadoPor))
                    return BadRequest(new ErrorDto("La cancelación requiere motivo y quién la autoriza."));
                t.MotivoCancelacion = dto.MotivoCancelacion.Trim();
                t.AutorizadoCancelacionPor = dto.AutorizadoPor.Trim();
                break;
            case "Reabierto":
                var d = await _svc.CargarAsync(ct: ct);
                var plazo = (double)d.Cfg.Num("dias_plazo_reapertura", 15);
                var desde = t.FechaCierreUtc ?? t.FechaAtencionUtc ?? t.FechaUltimoCambioEstadoUtc;
                if ((ahora - desde).TotalDays > plazo)
                    return BadRequest(new ErrorDto($"Pasó el plazo de reapertura ({plazo:0} días). Registre un ticket nuevo vinculado a este."));
                t.Reaperturas++;
                t.FechaCierreUtc = null;
                t.ValidadoPor = null;
                break;
        }
        CambiarEstado(t, dto.Estado, dto.Comentario, q!);
        await SincronizarAsignacionesAsync(t, ct);
        SincronizarTrabajo(t, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        _db.AccionAuditoria = "CambioEstado";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>Fecha de acuse de recibo: primera respuesta válida al cliente (la registra el ejecutor).</summary>
    [HttpPost("{id}/acuse")]
    public async Task<IActionResult> Acuse(string id, [FromBody] FechaDto dto, CancellationToken ct)
    {
        var (t, q, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        if (t!.FechaAcuseUtc is not null) return BadRequest(new ErrorDto("El acuse ya está registrado."));
        var fecha = dto.Fecha is { } f ? Reloj.AUtc(f) : DateTime.UtcNow;
        if (fecha > DateTime.UtcNow.AddMinutes(5) || fecha < t.FechaRecepcionUtc) return BadRequest(new ErrorDto("La fecha debe estar entre la recepción y ahora."));
        t.FechaAcuseUtc = fecha;
        Evento(t, "Acuse", null, Reloj.ALima(fecha).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), null, q!);
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-TCK-08: pausa con motivo y si el contrato o la regla interna la permite; solo esas se descuentan.</summary>
    [HttpPost("{id}/pausas")]
    public async Task<IActionResult> Pausa(string id, [FromBody] PausaDto dto, CancellationToken ct)
    {
        var (t, q, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        var ini = Reloj.AUtc(dto.Inicio);
        var fin = dto.Fin is { } f ? Reloj.AUtc(f) : (DateTime?)null;
        if (ini < t!.FechaRecepcionUtc) return BadRequest(new ErrorDto("La pausa empieza antes de la recepción."));
        if (fin is not null && fin < ini) return BadRequest(new ErrorDto("La pausa termina antes de empezar."));
        if (dto.Motivo is { Length: > 0 } && !await EnCatalogo("Motivo de pausa", dto.Motivo)) return BadRequest(new ErrorDto("Motivo fuera del catálogo."));
        _db.PausasTicket.Add(new PausaTicket
        {
            IdTicket = id, InicioUtc = ini, FinUtc = fin, Motivo = string.IsNullOrWhiteSpace(dto.Motivo) ? null : dto.Motivo,
            Permitida = dto.Permitida, Comentario = dto.Comentario, Usuario = q!.Usuario
        });
        Evento(t, "Pausa", null, dto.Motivo ?? "(sin motivo)", (dto.Permitida ? "Permitida" : "No permitida") + (string.IsNullOrWhiteSpace(dto.Comentario) ? "" : " · " + dto.Comentario), q);
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    [HttpPost("{id}/pausas/{pid:long}/finalizar")]
    public async Task<IActionResult> FinPausa(string id, long pid, [FromBody] FechaDto dto, CancellationToken ct)
    {
        var (t, _, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        var p = await _db.PausasTicket.FirstOrDefaultAsync(x => x.Id == pid && x.IdTicket == id, ct);
        if (p is null) return NotFound(new ErrorDto("La pausa no existe."));
        if (p.FinUtc is not null) return BadRequest(new ErrorDto("La pausa ya terminó."));
        var fin = dto.Fecha is { } f ? Reloj.AUtc(f) : DateTime.UtcNow;
        if (fin < p.InicioUtc) return BadRequest(new ErrorDto("El fin es anterior al inicio."));
        p.FinUtc = fin;
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-SLA-06: fecha comprometida original (nunca cambia) y vigente (con motivo y aprobador en cada cambio).</summary>
    [HttpPost("{id}/compromiso")]
    public async Task<IActionResult> Compromiso(string id, [FromBody] CompromisoDto dto, CancellationToken ct)
    {
        var (t, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        var fecha = Reloj.AUtc(dto.Fecha);
        if (t!.FechaComprometidaOriginalUtc is null)
        {
            t.FechaComprometidaOriginalUtc = fecha;
            t.FechaComprometidaVigenteUtc = fecha;
            Evento(t, "Compromiso", null, dto.Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), "Fecha comprometida original", q!);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(dto.Motivo) || string.IsNullOrWhiteSpace(dto.Aprobador))
                return BadRequest(new ErrorDto("Cada cambio de la fecha comprometida vigente requiere motivo y aprobador (RF-SLA-06)."));
            if (!await EnCatalogo("Motivo de reprogramación", dto.Motivo)) return BadRequest(new ErrorDto("Motivo fuera del catálogo."));
            Evento(t, "Compromiso", t.FechaComprometidaVigenteUtc is { } v ? Reloj.ALima(v).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : null,
                dto.Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), $"{dto.Motivo} · aprobó {dto.Aprobador}", q!);
            t.FechaComprometidaVigenteUtc = fecha;
            t.Reprogramaciones++;
            t.MotivoUltimaReprogramacion = dto.Motivo;
        }
        if (dto.Comunicado is not null) t.ComunicadoAlCliente = dto.Comunicado;
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-TCK-11: posible incidente de seguridad, con vínculo obligatorio a un hallazgo (sin él, alerta a Calidad).</summary>
    [HttpPost("{id}/seguridad")]
    public async Task<IActionResult> Seguridad(string id, [FromBody] SeguridadDto dto, CancellationToken ct)
    {
        var (t, q, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        // RF-ITM-05: el hallazgo vinculado debe existir en los ítems de Calidad (MOD-08)
        if (dto.IdHallazgo is { Length: > 0 } idH && !await _db.Items.AnyAsync(x => x.IdItem == idH.Trim().ToUpperInvariant(), ct))
            return BadRequest(new ErrorDto($"El hallazgo {idH} no existe. Regístrelo primero en Ítems (tipo Hallazgo)."));
        Evento(t!, "Seguridad", t!.PosibleIncidenteSeguridad ? "Posible incidente" : "No", dto.Posible ? "Posible incidente" : "No",
            dto.IdHallazgo is { Length: > 0 } h ? "Hallazgo " + h : null, q!);
        t.PosibleIncidenteSeguridad = dto.Posible;
        t.IdHallazgo = string.IsNullOrWhiteSpace(dto.IdHallazgo) ? null : dto.IdHallazgo.Trim().ToUpperInvariant();
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-TCK-12: vínculos con problemas, cambios, requerimientos, proyectos, actividades y acuerdos.</summary>
    [HttpPost("{id}/vinculos")]
    public async Task<IActionResult> Vincular(string id, [FromBody] VinculoDto dto, CancellationToken ct)
    {
        var (t, q, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        var tipos = new[] { "Ticket", "Problema", "Cambio", "Requerimiento", "Proyecto", "Actividad", "Acuerdo", "Hallazgo" };
        if (!tipos.Contains(dto.TipoItem)) return BadRequest(new ErrorDto("Tipo de ítem no válido."));
        if (string.IsNullOrWhiteSpace(dto.IdItem)) return BadRequest(new ErrorDto("Indique el ID del ítem."));
        var item = dto.IdItem.Trim().ToUpperInvariant();
        if (await _db.VinculosTicket.AnyAsync(v => v.IdTicket == id && v.TipoItem == dto.TipoItem && v.IdItem == item, ct))
            return BadRequest(new ErrorDto("El vínculo ya existe."));
        _db.VinculosTicket.Add(new VinculoTicket { IdTicket = id, TipoItem = dto.TipoItem, IdItem = item, Nota = dto.Nota, Usuario = q!.Usuario });
        Evento(t!, "Vínculo", null, $"{dto.TipoItem} {item}", dto.Nota, q);
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    [HttpPost("{id}/seguimiento")]
    public async Task<IActionResult> Seguimiento(string id, [FromBody] SeguimientoTicketDto dto, CancellationToken ct)
    {
        var (t, _, _, error) = await ParaOperar(id, ct);
        if (error is not null) return error;
        if (dto.Bloqueo is { Length: > 0 } && !await EnCatalogo("Tipo de bloqueo", dto.Bloqueo)) return BadRequest(new ErrorDto("Bloqueo fuera del catálogo."));
        t!.ProximoPaso = string.IsNullOrWhiteSpace(dto.ProximoPaso) ? null : dto.ProximoPaso.Trim();
        if (dto.Bloqueo is { Length: > 0 }) t.Bloqueo = dto.Bloqueo;
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------ apoyo

    private async Task<(Ticket?, Alcance?, IActionResult?)> ParaGestionar(string id, CancellationToken ct)
    {
        var t = await _db.Tickets.FindAsync(new object[] { id }, ct);
        if (t is null) return (null, null, NotFound(new ErrorDto("El ticket no existe.")));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Gestiona(q, t)) return (null, null, BadRequest(new ErrorDto("Lo gestionan la mesa de ayuda y el responsable del frente del ticket.")));
        return (t, q, null);
    }

    private async Task<(Ticket?, Alcance?, bool, IActionResult?)> ParaOperar(string id, CancellationToken ct)
    {
        var t = await _db.Tickets.FindAsync(new object[] { id }, ct);
        if (t is null) return (null, null, false, NotFound(new ErrorDto("El ticket no existe.")));
        var q = await Alcance.DeAsync(User, _db, ct);
        var ejecutor = q.IdPersona is not null &&
                       (t.IdEjecutor == q.IdPersona || await _db.Asignaciones.AnyAsync(a => a.CodigoTrabajo == id && a.IdPersona == q.IdPersona, ct));
        if (!Gestiona(q, t) && !ejecutor) return (null, null, false, BadRequest(new ErrorDto("Solo el ejecutor, el responsable del frente o la mesa de ayuda operan este ticket.")));
        return (t, q, ejecutor, null);
    }

    private void CambiarEstado(Ticket t, string nuevo, string? comentario, Alcance q)
    {
        Evento(t, "Estado", t.Estado, nuevo, comentario, q);
        t.Estado = nuevo;
        t.FechaUltimoCambioEstadoUtc = DateTime.UtcNow;
    }

    private void Evento(Ticket t, string tipo, string? antes, string? despues, string? detalle, Alcance q) =>
        _db.EventosTicket.Add(new EventoTicket { IdTicket = t.IdTicket, Tipo = tipo, Antes = antes, Despues = despues, Detalle = detalle, Usuario = q.Usuario });

    /// <summary>El ticket es también un código del registro de trabajos (Cuadro de asignación y Hoja de Tareas).</summary>
    internal void SincronizarTrabajo(Ticket t, Trabajo? tr)
    {
        if (tr is null)
        {
            tr = new Trabajo { Codigo = t.IdTicket, Tipo = "Ticket" };
            _db.Trabajos.Add(tr);
        }
        tr.Titulo = t.Descripcion.Length > 300 ? t.Descripcion[..300] : t.Descripcion;
        tr.Frente = t.Frente;
        tr.IdCliente = t.IdCliente;
        tr.Estado = t.Estado;
        tr.Abierto = ReglasTicket.Abierto(t.Estado);
        tr.Fuente = "Tickets (MOD-05)";
    }

    /// <summary>Las asignaciones del ticket siguen su ciclo: En atención → En proceso; Resuelto o Cerrado → Terminado.</summary>
    private async Task SincronizarAsignacionesAsync(Ticket t, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        var asignaciones = await _db.Asignaciones.Where(a => a.CodigoTrabajo == t.IdTicket).ToListAsync(ct);
        foreach (var a in asignaciones)
        {
            if (t.Estado is "En atención" or "Reabierto" && a.Estado is "Pendiente" or "Terminado")
            {
                a.Estado = "En proceso";
                a.FInicioReal ??= hoy;
                a.FCierreReal = null;
            }
            else if (t.Estado is "Resuelto" or "Cerrado" && a.Estado is not ("Terminado" or "Cancelado"))
            {
                a.Estado = "Terminado";
                a.FInicioReal ??= hoy;
                a.FCierreReal = hoy;
            }
            else if (t.Estado == "Cancelado" && a.Estado is not ("Terminado" or "Cancelado"))
                a.Estado = "Cancelado";
            else continue;
            a.FechaUltimaActualizacion = hoy;
        }
    }

    private async Task<bool> EnCatalogo(string catalogo, string? valor)
    {
        var valores = await _db.Catalogos.Where(c => c.Catalogo == catalogo && c.Activo).Select(c => c.Valor).ToListAsync();
        return valores.Count == 0 || valores.Contains(valor ?? "");
    }
}

/// <summary>MOD-13 · Tableros de Infraestructura y de Mantenimiento y Soporte (RF-TAB-01 a 04, 08 a 10).</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TablerosFrente)]
public class TablerosFrenteController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioTickets _svc;
    private readonly ServicioCortes _cortes;

    public TablerosFrenteController(AppDbContext db, ServicioTickets svc, ServicioCortes cortes)
    {
        _db = db;
        _svc = svc;
        _cortes = cortes;
    }

    [HttpGet("infraestructura")]
    public Task<IActionResult> Infraestructura(string? mes, long? corte, string? cliente, string? prioridad, CancellationToken ct) =>
        Tablero("Infraestructura", mes, corte, cliente, prioridad, ct);

    [HttpGet("soporte")]
    public Task<IActionResult> Soporte(string? mes, long? corte, string? cliente, string? prioridad, CancellationToken ct) =>
        Tablero("Mantenimiento y Soporte", mes, corte, cliente, prioridad, ct);

    private async Task<IActionResult> Tablero(string frente, string? mes, long? corte, string? cliente, string? prioridad, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        // Tableros: Admin, Gerencia y Coord todos · Líder su frente · Mesa de ayuda Infraestructura y Soporte (FSD, sección 7)
        if (!(q.VeTodo || q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Contains(frente))))
            return BadRequest(new ErrorDto($"Su rol no ve el tablero de {frente}."));

        if (corte is { } idCorte)
        {
            var c = await _db.Cortes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == idCorte, ct);
            var b = c is null ? null : await _cortes.LeerFrenteAsync(idCorte, frente, ct);
            if (c is null || b is null) return NotFound(new ErrorDto($"El corte no existe o no tiene el tablero de {frente} (los cortes anteriores al MVP 2 no lo incluyen)."));
            return Ok(ServicioTickets.Armar(b, "Corte", c.Id, c.FechaHoraUtc, $"{c.Tipo} v{c.Version}", cliente, prioridad));
        }

        var d = await _svc.CargarAsync(ct: ct);
        var m = DateOnly.TryParseExact((mes ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaMes)
            ? fechaMes : DateOnly.FromDateTime(d.AhoraLima);
        return Ok(ServicioTickets.Armar(_svc.ArmarBase(d, frente, m), "En línea", null, DateTime.UtcNow, null, cliente, prioridad));
    }
}
