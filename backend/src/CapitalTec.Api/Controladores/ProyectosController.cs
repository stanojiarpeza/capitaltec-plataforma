using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record ProyectoDto(string? Tipo, string Nombre, string? IdCliente, string? Sponsor, string? Responsable, string? Frente,
    DateOnly? InicioPlan, DateOnly? FinPlan, string? Okr, string? Descripcion, string? Sufijo);
public record EstadoProyectoDto(string Estado, string? Comentario, string? Acuerdo);
public record FechasElementoDto(string IdActividad, DateOnly? InicioPlan, DateOnly? FinPlan);
public record LineaBaseProyectoDto(string Acuerdo, string? Motivo, DateOnly? InicioPlan, DateOnly? FinPlan, List<FechasElementoDto>? Actividades);
public record NuevaActividadDto(string Nombre, string? Grupo, string? Dueno, DateOnly? InicioPlan, DateOnly? FinPlan,
    decimal? HorasPorCompletar, string? Acuerdo);
public record SeguimientoActividadDto(string? Nombre, string? Grupo, string? Dueno, DateOnly? InicioPlan, DateOnly? FinPlan,
    DateOnly? InicioReal, DateOnly? FinEstimado, string? MotivoCambioFin, DateOnly? FinReal, decimal? HorasPorCompletar,
    decimal? PctAvance, string? Bloqueo, DateOnly? FechaEsperada, string? Necesidad);
public record EstadoActividadDto(string Estado, string? Comentario, string? Bloqueo, DateOnly? Fecha, DateOnly? InicioPlan,
    DateOnly? FinPlan, decimal? HorasPorCompletar);
public record NuevoRequerimientoDto(string IdCliente, string Nombre, string Solicitante, DateOnly FechaSolicitud, string Necesidad,
    DateOnly? FechaEsperada, string? IdContrato, string? Grupo, string? Dueno);
public record RequerimientoDesdeTicketDto(string? Nombre, string Necesidad, DateOnly? FechaEsperada);
public record EscalarDto(string Origen, string Nombre, string Justificacion, string? Sponsor);

/// <summary>
/// MOD-07 · Proyectos y backlog (P-10): proyectos PRY- con línea base, backlog BKL- por cliente, operación recurrente OPS-,
/// actividades ACT-, requerimientos RQ- y calificación como proyecto (RF-PRY-01 a 07, RF-TCK-13 y 14).
/// </summary>
[ApiController]
[Route("api/proyectos")]
[Authorize(Policy = Politicas.LeerProyectos)]
public class ProyectosController : ControllerBase
{
    private const string FrenteProyectos = "Proyectos Estratégicos";
    private readonly AppDbContext _db;
    private readonly ServicioProyectos _svc;
    private readonly ServicioEspecialistas _esp;

    public ProyectosController(AppDbContext db, ServicioProyectos svc, ServicioEspecialistas esp)
    {
        _db = db;
        _svc = svc;
        _esp = esp;
    }

    // ------------------------------------------------------------------ alcance (FSD, sección 7)

    /// <summary>Admin, Gerencia, Coord y Mesa L · Líder su frente · Especialista los proyectos donde tiene asignaciones.</summary>
    private static bool Ve(Alcance q, string frente, string idProyecto, HashSet<string> proyectosPropios) =>
        q.VeTodo || q.Es(Roles.MesaAyuda) || (q.EsLider && q.Frentes.Contains(frente)) || proyectosPropios.Contains(idProyecto);

    /// <summary>Crea y modifica el líder del frente del proyecto.</summary>
    private static bool Gestiona(Alcance q, Proyecto p) => q.EsLider && q.Frentes.Contains(p.Frente);

    /// <summary>Aprueba (A): la Gerencia, o el líder del frente en comité (con el acuerdo).</summary>
    private static bool Aprueba(Alcance q, Proyecto p) => q.Es(Roles.Gerencia) || Gestiona(q, p);

    private async Task<HashSet<string>> ProyectosPropiosAsync(Alcance q, CancellationToken ct)
    {
        if (q.IdPersona is null) return new HashSet<string>();
        var codigos = await _db.Asignaciones.Where(a => a.IdPersona == q.IdPersona).Select(a => a.CodigoTrabajo).ToListAsync(ct);
        return (await _db.Actividades.Where(a => codigos.Contains(a.IdActividad)).Select(a => a.IdProyecto).Distinct().ToListAsync(ct))
            .ToHashSet();
    }

    // ------------------------------------------------------------------ listas

    [HttpGet]
    public async Task<IActionResult> Listar(string? tipo, string? cliente, string? estado, string? frente, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var propios = await ProyectosPropiosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var filas = d.Proyectos.Where(p => Ve(q, p.Frente, p.IdProyecto, propios))
            .Where(p => tipo is null || p.Tipo == tipo)
            .Where(p => cliente is null || p.IdCliente == cliente)
            .Where(p => estado is null || p.Estado == estado)
            .Where(p => frente is null || p.Frente == frente)
            .Select(p => ServicioProyectos.Fila(p, d))
            .OrderBy(p => p.Estado == "Cerrado").ThenBy(p => p.IdProyecto)
            .ToList();
        return Ok(filas);
    }

    [HttpGet("actividades")]
    public async Task<IActionResult> Actividades(string? proyecto, string? tipo, string? situacion, string? cliente, bool soloAbiertas = false,
        CancellationToken ct = default)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var propios = await ProyectosPropiosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var visibles = d.Proyectos.Where(p => Ve(q, p.Frente, p.IdProyecto, propios)).Select(p => p.IdProyecto).ToHashSet();
        var filas = d.Actividades.Where(a => visibles.Contains(a.IdProyecto))
            .Where(a => proyecto is null || a.IdProyecto == proyecto)
            .Select(a => ServicioProyectos.Fila(a, d))
            .Where(f => tipo is null || f.TipoProyecto == tipo || f.Tipo == tipo)
            .Where(f => situacion is null || f.Situacion == situacion)
            .Where(f => cliente is null || f.IdCliente == cliente)
            .Where(f => !soloAbiertas || f.Abierta)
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
                .Select(c => new { c.IdCliente, c.Nombre, c.IdContrato }).ToListAsync(ct),
            personas = await _db.Personas.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.Nombre)
                .Select(p => new { p.IdPersona, p.Nombre, p.Frente }).ToListAsync(ct),
            responsables = responsables.Select(p => new { frente = p.Nombre.Replace("Responsable del frente ", ""), nombre = p.Valor }),
            frentesGestiona = q.EsLider ? q.Frentes.ToList() : new List<string>(),
            puedeRegistrarRequerimiento = q.Es(Roles.MesaAyuda) || q.EsLider,
            puedeEscalar = q.EsLider,
            estadosProyecto = ReglasProyecto.EstadosProyecto,
            estadosActividad = ReglasProyecto.EstadosActividad,
            estadosRequerimiento = ReglasProyecto.EstadosRequerimiento,
            usuario = q.NombreCompleto
        });
    }

    // ------------------------------------------------------------------ ficha del proyecto (nivel 3)

    [HttpGet("{id}")]
    public async Task<IActionResult> Ficha(string id, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var propios = await ProyectosPropiosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var p = d.Proyectos.FirstOrDefault(x => x.IdProyecto == id);
        if (p is null) return NotFound(new ErrorDto("El proyecto no existe."));
        if (!Ve(q, p.Frente, p.IdProyecto, propios)) return Forbid();

        var acts = d.Actividades.Where(a => a.IdProyecto == id).Select(a => ServicioProyectos.Fila(a, d)).ToList();
        var codigos = acts.Select(a => a.IdActividad).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var de = await _esp.CargarAsync(ct: ct);
        var gestiona = Gestiona(q, p);
        return Ok(new
        {
            fila = ServicioProyectos.Fila(p, acts, d.Hoy, p.IdCliente is { } c && d.Clientes.TryGetValue(c, out var n) ? n : null),
            actividades = acts,
            lineasBase = await _db.LineasBase.AsNoTracking().Where(l => l.IdProyecto == id).OrderBy(l => l.Version).ThenBy(l => l.IdElemento).ToListAsync(ct),
            eventos = (await _db.EventosProyecto.AsNoTracking().Where(e => e.IdProyecto == id).OrderByDescending(e => e.FechaUtc).Take(200).ToListAsync(ct))
                .Select(e => new { e.Id, fecha = Reloj.ALima(e.FechaUtc), e.IdActividad, e.Tipo, e.Antes, e.Despues, e.Detalle, e.Usuario }),
            asignaciones = de.Asignaciones.Where(a => codigos.Contains(a.CodigoTrabajo)).Select(a => ServicioEspecialistas.Fila(a, de)).ToList(),
            auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Proyecto) && e.EntidadId == id).OrderBy(e => e.FechaUtc).ToListAsync(ct),
            siguientes = gestiona || Aprueba(q, p) ? ReglasProyecto.TransicionesProyecto[p.Estado] : Array.Empty<string>(),
            puedeGestionar = gestiona,
            puedeAprobar = Aprueba(q, p),
            requiereLineaBase = p.Tipo == ReglasProyecto.TipoProyecto,
            hoy = d.Hoy
        });
    }

    // ------------------------------------------------------------------ crear y editar proyectos

    /// <summary>RF-PRY-01 a 03: proyecto PRY- (correlativo del sistema), backlog BKL-&lt;cliente&gt; u operación OPS-&lt;frente&gt;.</summary>
    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] ProyectoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var tipo = dto.Tipo is { Length: > 0 } t ? t : ReglasProyecto.TipoProyecto;
        var frente = dto.Frente is { Length: > 0 } fr ? fr : tipo == ReglasProyecto.TipoProyecto ? FrenteProyectos : q.Frentes.FirstOrDefault() ?? "";
        if (!(q.EsLider && q.Frentes.Contains(frente)))
            return BadRequest(new ErrorDto("Crea proyectos, backlogs y operaciones el líder del frente que los administra (FSD, sección 7)."));
        if (string.IsNullOrWhiteSpace(dto.Nombre)) return BadRequest(new ErrorDto("El nombre es obligatorio."));
        if (dto.InicioPlan is { } i && dto.FinPlan is { } f && f < i) return BadRequest(new ErrorDto("El fin planificado es anterior al inicio."));
        if (!await EnCatalogo("Frente", frente)) return BadRequest(new ErrorDto($"El frente \"{frente}\" no está en el catálogo."));

        string id;
        string? idCliente = string.IsNullOrWhiteSpace(dto.IdCliente) ? null : dto.IdCliente;
        if (idCliente is not null && !await _db.Clientes.AnyAsync(c => c.IdCliente == idCliente, ct))
            return BadRequest(new ErrorDto("El cliente no existe."));
        switch (tipo)
        {
            case ReglasProyecto.TipoProyecto:
                id = await Correlativos.SiguienteProyectoAsync(_db, ct);
                break;
            case ReglasProyecto.TipoBacklog:
                if (idCliente is null) return BadRequest(new ErrorDto("El backlog es de un cliente: elíjalo."));
                id = "BKL-" + idCliente;
                break;
            case ReglasProyecto.TipoOperacion:
                var sufijo = string.IsNullOrWhiteSpace(dto.Sufijo) ? Iniciales(frente) : dto.Sufijo.Trim().ToUpperInvariant();
                id = "OPS-" + sufijo;
                idCliente ??= await _db.Clientes.AnyAsync(c => c.IdCliente == "INTERNO", ct) ? "INTERNO" : null;
                break;
            default:
                return BadRequest(new ErrorDto("El tipo es Proyecto, Backlog u Operación recurrente."));
        }
        if (await _db.Proyectos.AnyAsync(x => x.IdProyecto == id, ct)) return BadRequest(new ErrorDto($"Ya existe {id}."));

        var hoy = Reloj.Hoy();
        var p = new Proyecto
        {
            IdProyecto = id,
            Nombre = dto.Nombre.Trim(),
            Tipo = tipo,
            IdCliente = idCliente,
            Sponsor = Nulo(dto.Sponsor),
            Responsable = Nulo(dto.Responsable) ?? q.NombreCompleto,
            Frente = frente,
            // El backlog y la operación no pasan por comité: nacen en ejecución
            Estado = tipo == ReglasProyecto.TipoProyecto ? "Propuesto" : "En ejecución",
            InicioPlan = dto.InicioPlan,
            FinPlan = dto.FinPlan,
            Okr = Nulo(dto.Okr),
            Descripcion = Nulo(dto.Descripcion),
            FechaUltimaActualizacion = hoy
        };
        _db.Proyectos.Add(p);
        Ev(p.IdProyecto, null, "Creación", null, p.Estado, $"{tipo} creado", q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { p.IdProyecto });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Editar(string id, [FromBody] ProyectoDto dto, CancellationToken ct)
    {
        var (p, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (string.IsNullOrWhiteSpace(dto.Nombre)) return BadRequest(new ErrorDto("El nombre es obligatorio."));
        if (p!.LineaBaseAprobada && (dto.InicioPlan != p.InicioPlan || dto.FinPlan != p.FinPlan))
            return BadRequest(new ErrorDto("La línea base está aprobada: las fechas planificadas solo cambian con un acuerdo de comité (RF-PRY-05)."));
        if (dto.InicioPlan is { } i && dto.FinPlan is { } f && f < i) return BadRequest(new ErrorDto("El fin planificado es anterior al inicio."));
        p.Nombre = dto.Nombre.Trim();
        p.Sponsor = Nulo(dto.Sponsor);
        p.Responsable = Nulo(dto.Responsable);
        p.Okr = Nulo(dto.Okr);
        p.Descripcion = Nulo(dto.Descripcion);
        if (p.Tipo == ReglasProyecto.TipoProyecto && dto.IdCliente != p.IdCliente)
        {
            if (dto.IdCliente is { Length: > 0 } c && !await _db.Clientes.AnyAsync(x => x.IdCliente == c, ct)) return BadRequest(new ErrorDto("El cliente no existe."));
            p.IdCliente = Nulo(dto.IdCliente);
        }
        p.InicioPlan = dto.InicioPlan;
        p.FinPlan = dto.FinPlan;
        p.FechaUltimaActualizacion = Reloj.Hoy();
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>Ciclo de vida del proyecto. Sin línea base aprobada no pasa a En ejecución (RF-PRY-01).</summary>
    [HttpPost("{id}/estado")]
    public async Task<IActionResult> Estado(string id, [FromBody] EstadoProyectoDto dto, CancellationToken ct)
    {
        var p = await _db.Proyectos.FindAsync(new object[] { id }, ct);
        if (p is null) return NotFound(new ErrorDto("El proyecto no existe."));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Gestiona(q, p) && !Aprueba(q, p)) return BadRequest(new ErrorDto("Cambia el estado el líder del frente del proyecto o la Gerencia."));
        if (!ReglasProyecto.TransicionesProyecto.TryGetValue(p.Estado, out var permitidas) || !permitidas.Contains(dto.Estado))
            return BadRequest(new ErrorDto($"No se puede pasar de {p.Estado} a {dto.Estado}. Siguientes permitidos: {string.Join(", ", ReglasProyecto.TransicionesProyecto[p.Estado])}."));
        if (dto.Estado == "Aprobado" && !Aprueba(q, p)) return BadRequest(new ErrorDto("Aprueba la Gerencia o el líder del frente en comité."));
        if (dto.Estado == "Aprobado" && string.IsNullOrWhiteSpace(dto.Acuerdo) && string.IsNullOrWhiteSpace(dto.Comentario))
            return BadRequest(new ErrorDto("Indique el acuerdo de comité o la decisión que aprueba el proyecto."));
        if (dto.Estado == "En ejecución" && p.Tipo == ReglasProyecto.TipoProyecto && !p.LineaBaseAprobada)
            return BadRequest(new ErrorDto("Un proyecto sin línea base aprobada no pasa a En ejecución (RF-PRY-01). Apruebe la línea base con su acuerdo de comité."));
        if (dto.Estado is "Suspendido" or "Cerrado" && string.IsNullOrWhiteSpace(dto.Comentario))
            return BadRequest(new ErrorDto("Indique el motivo."));
        if (dto.Estado == "Cerrado")
        {
            var abiertas = await _db.Actividades.Where(a => a.IdProyecto == id).ToListAsync(ct);
            if (abiertas.Any(a => !ReglasProyecto.Cerrada(a.Estado)))
                return BadRequest(new ErrorDto("Hay actividades abiertas: termínelas o cancélelas antes de cerrar el proyecto."));
        }
        Ev(id, null, "Estado", p.Estado, dto.Estado, Unir(dto.Acuerdo, dto.Comentario), q);
        p.Estado = dto.Estado;
        p.FechaUltimaActualizacion = Reloj.Hoy();
        _db.AccionAuditoria = "CambioEstado";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>
    /// RF-PRY-01 y 05: aprobación de la línea base (versión 1) o cambio de línea base, siempre con un acuerdo de comité.
    /// Se guarda una versión completa: proyecto y todas sus actividades. Las versiones anteriores no se borran.
    /// </summary>
    [HttpPost("{id}/linea-base")]
    public async Task<IActionResult> LineaBaseProyecto(string id, [FromBody] LineaBaseProyectoDto dto, CancellationToken ct)
    {
        var p = await _db.Proyectos.FindAsync(new object[] { id }, ct);
        if (p is null) return NotFound(new ErrorDto("El proyecto no existe."));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Aprueba(q, p)) return BadRequest(new ErrorDto("Aprueba o cambia la línea base la Gerencia o el líder del frente en comité."));
        if (p.Tipo != ReglasProyecto.TipoProyecto) return BadRequest(new ErrorDto("El backlog y la operación recurrente no tienen línea base de comité."));
        if (string.IsNullOrWhiteSpace(dto.Acuerdo) || !dto.Acuerdo.Trim().StartsWith("ACU-", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ErrorDto("Indique el ID del acuerdo de comité (ACU-…)."));
        // MVP 4: el acuerdo debe estar registrado en Comités y acuerdos (MOD-09)
        var idAcu = dto.Acuerdo.Trim().ToUpperInvariant();
        if (!await _db.Acuerdos.AnyAsync(x => x.IdAcuerdo == idAcu, ct))
            return BadRequest(new ErrorDto($"El acuerdo {idAcu} no está registrado. Regístrelo primero en Comités y acuerdos."));
        var cambio = p.LineaBaseAprobada;
        if (cambio && string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("El cambio de línea base exige motivo (RF-PRY-05)."));
        if (p.Estado is "Propuesto" or "Cerrado") return BadRequest(new ErrorDto($"Un proyecto {p.Estado.ToLowerInvariant()} no admite línea base."));

        var acts = await _db.Actividades.Where(a => a.IdProyecto == id).ToListAsync(ct);
        var inicio = dto.InicioPlan ?? p.InicioPlan;
        var fin = dto.FinPlan ?? p.FinPlan;
        if (inicio is null || fin is null || fin < inicio) return BadRequest(new ErrorDto("Indique el inicio y el fin planificados del proyecto."));
        foreach (var x in dto.Actividades ?? new List<FechasElementoDto>())
        {
            var a = acts.FirstOrDefault(y => y.IdActividad == x.IdActividad);
            if (a is null) return BadRequest(new ErrorDto($"La actividad {x.IdActividad} no es de este proyecto."));
            if (x.InicioPlan is { } ai && x.FinPlan is { } af && af < ai) return BadRequest(new ErrorDto($"{a.IdActividad}: el fin es anterior al inicio."));
            if (x.InicioPlan is not null) a.InicioPlan = x.InicioPlan;
            if (x.FinPlan is not null) a.FinPlan = x.FinPlan;
        }
        var sinFechas = acts.Where(a => !ReglasProyecto.Cerrada(a.Estado) && (a.InicioPlan is null || a.FinPlan is null)).Select(a => a.IdActividad).ToList();
        if (sinFechas.Count > 0) return BadRequest(new ErrorDto("Estas actividades no tienen fechas planificadas: " + string.Join(", ", sinFechas) + "."));

        var antes = cambio ? $"v{p.VersionLineaBase}: {p.InicioPlan:dd/MM/yyyy} – {p.FinPlan:dd/MM/yyyy}" : null;
        p.InicioPlan = inicio;
        p.FinPlan = fin;
        p.LineaBaseAprobada = true;
        p.AcuerdoLineaBase = dto.Acuerdo.Trim().ToUpperInvariant();
        p.VersionLineaBase += 1;
        p.FechaUltimaActualizacion = Reloj.Hoy();
        var motivo = cambio ? dto.Motivo!.Trim() : (Nulo(dto.Motivo) ?? "Aprobación de la línea base");
        _db.LineasBase.Add(new LineaBase { IdProyecto = id, IdElemento = id, Version = p.VersionLineaBase, Inicio = inicio, Fin = fin, Acuerdo = p.AcuerdoLineaBase, Motivo = motivo, Usuario = q.Usuario });
        foreach (var a in acts)
            _db.LineasBase.Add(new LineaBase { IdProyecto = id, IdElemento = a.IdActividad, Version = p.VersionLineaBase, Inicio = a.InicioPlan, Fin = a.FinPlan, Acuerdo = p.AcuerdoLineaBase, Motivo = motivo, Usuario = q.Usuario });
        Ev(id, null, "Línea base", antes, $"v{p.VersionLineaBase}: {inicio:dd/MM/yyyy} – {fin:dd/MM/yyyy}", $"{p.AcuerdoLineaBase} · {motivo}", q);
        if (p.Estado == "Aprobado")
        {
            Ev(id, null, "Estado", p.Estado, "En planificación", "Al aprobar la línea base", q);
            p.Estado = "En planificación";
        }
        _db.AccionAuditoria = cambio ? "CambioLineaBase" : "AprobarLineaBase";
        await _db.SaveChangesAsync(ct);
        return Ok(new { version = p.VersionLineaBase });
    }

    // ------------------------------------------------------------------ actividades

    /// <summary>RF-PRY-04: nueva actividad ACT-. Si la línea base ya está aprobada, entra con un acuerdo de comité (RF-PRY-05).</summary>
    [HttpPost("{id}/actividades")]
    public async Task<IActionResult> NuevaActividad(string id, [FromBody] NuevaActividadDto dto, CancellationToken ct)
    {
        var (p, q, error) = await ParaGestionar(id, ct);
        if (error is not null) return error;
        if (p!.Tipo == ReglasProyecto.TipoBacklog) return BadRequest(new ErrorDto("En el backlog se registran requerimientos RQ- (botón Nuevo requerimiento)."));
        if (p.Estado == "Cerrado") return BadRequest(new ErrorDto("El proyecto está cerrado."));
        if (string.IsNullOrWhiteSpace(dto.Nombre)) return BadRequest(new ErrorDto("El nombre de la actividad es obligatorio."));
        if (dto.InicioPlan is null || dto.FinPlan is null) return BadRequest(new ErrorDto("Indique las fechas planificadas (inicio y fin)."));
        if (dto.FinPlan < dto.InicioPlan) return BadRequest(new ErrorDto("El fin planificado es anterior al inicio."));
        if (dto.HorasPorCompletar < 0m) return BadRequest(new ErrorDto("Las horas por completar no pueden ser negativas."));
        var conAcuerdo = p.Tipo == ReglasProyecto.TipoProyecto && p.LineaBaseAprobada;
        if (conAcuerdo && (string.IsNullOrWhiteSpace(dto.Acuerdo) || !dto.Acuerdo.Trim().StartsWith("ACU-", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new ErrorDto("La línea base del proyecto está aprobada: una actividad nueva entra con el acuerdo de comité (ACU-…)."));
        if (conAcuerdo && !await _db.Acuerdos.AnyAsync(x => x.IdAcuerdo == dto.Acuerdo!.Trim().ToUpperInvariant(), ct))
            return BadRequest(new ErrorDto($"El acuerdo {dto.Acuerdo} no está registrado. Regístrelo primero en Comités y acuerdos."));

        var hoy = Reloj.Hoy();
        var a = new Actividad
        {
            IdActividad = await Correlativos.SiguienteActividadAsync(_db, ct),
            IdProyecto = id,
            Grupo = Nulo(dto.Grupo),
            Nombre = dto.Nombre.Trim(),
            Dueno = Nulo(dto.Dueno) ?? p.Responsable,
            InicioPlan = dto.InicioPlan,
            FinPlan = dto.FinPlan,
            HorasPorCompletar = dto.HorasPorCompletar,
            PctAvance = 0,
            Estado = "No iniciada",
            FechaUltimaActualizacion = hoy
        };
        _db.Actividades.Add(a);
        if (conAcuerdo)
            _db.LineasBase.Add(new LineaBase { IdProyecto = id, IdElemento = a.IdActividad, Version = p.VersionLineaBase, Inicio = a.InicioPlan, Fin = a.FinPlan, Acuerdo = dto.Acuerdo!.Trim().ToUpperInvariant(), Motivo = "Actividad agregada a la línea base", Usuario = q!.Usuario });
        SincronizarTrabajo(a, p, await _db.Trabajos.FindAsync(new object[] { a.IdActividad }, ct));
        Ev(id, a.IdActividad, "Creación", null, a.Estado, a.Nombre, q!);
        p.FechaUltimaActualizacion = hoy;
        await _db.SaveChangesAsync(ct);
        return Ok(new { a.IdActividad });
    }

    /// <summary>Ficha de la actividad o del requerimiento (nivel 3): asignaciones, Hoja de Tareas, historial del fin y líneas base.</summary>
    [HttpGet("actividades/{id}")]
    public async Task<IActionResult> FichaActividad(string id, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var propios = await ProyectosPropiosAsync(q, ct);
        var d = await _svc.CargarAsync(ct: ct);
        var a = d.Actividades.FirstOrDefault(x => x.IdActividad == id);
        if (a is null) return NotFound(new ErrorDto("La actividad no existe."));
        var p = d.Proyectos.First(x => x.IdProyecto == a.IdProyecto);
        if (!Ve(q, p.Frente, p.IdProyecto, propios)) return Forbid();
        var de = await _esp.CargarAsync(ct: ct);
        var esRq = id.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase);
        var gestiona = Gestiona(q, p);
        string[] siguientes = !gestiona ? Array.Empty<string>()
            : esRq ? ReglasProyecto.TransicionesRequerimiento.GetValueOrDefault(a.EstadoRequerimiento ?? "Recibido") ?? Array.Empty<string>()
            : ReglasProyecto.TransicionesActividad.GetValueOrDefault(a.Estado) ?? Array.Empty<string>();
        return Ok(new
        {
            fila = ServicioProyectos.Fila(a, d),
            proyecto = ServicioProyectos.Fila(p, d),
            asignaciones = de.Asignaciones.Where(x => string.Equals(x.CodigoTrabajo, id, StringComparison.OrdinalIgnoreCase)).Select(x => ServicioEspecialistas.Fila(x, de)).ToList(),
            registros = de.Registros.Where(r => string.Equals(r.CodigoTrabajo.Trim(), id, StringComparison.OrdinalIgnoreCase)).Select(r => ServicioEspecialistas.Fila(r, de)).ToList(),
            eventos = (await _db.EventosProyecto.AsNoTracking().Where(e => e.IdActividad == id).OrderByDescending(e => e.FechaUtc).ToListAsync(ct))
                .Select(e => new { e.Id, fecha = Reloj.ALima(e.FechaUtc), e.Tipo, e.Antes, e.Despues, e.Detalle, e.Usuario }),
            lineasBase = await _db.LineasBase.AsNoTracking().Where(l => l.IdElemento == id).OrderBy(l => l.Version).ToListAsync(ct),
            auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Actividad) && e.EntidadId == id).OrderBy(e => e.FechaUtc).ToListAsync(ct),
            siguientes,
            esRequerimiento = esRq,
            puedeGestionar = gestiona,
            fechasBloqueadas = FechasBloqueadas(a, p),
            puedeEscalar = esRq && q.EsLider && a.IdProyectoEscalado is null && a.EstadoRequerimiento is not ("Cerrado" or "Rechazado")
        });
    }

    /// <summary>RF-PRY-04: seguimiento de la actividad. El fin estimado que pasa la línea base exige motivo.</summary>
    [HttpPut("actividades/{id}")]
    public async Task<IActionResult> Seguimiento(string id, [FromBody] SeguimientoActividadDto dto, CancellationToken ct)
    {
        var (a, p, q, error) = await ActividadParaGestionar(id, ct);
        if (error is not null) return error;
        if (ReglasProyecto.Cerrada(a!.Estado) && a.Estado != "Terminada") return BadRequest(new ErrorDto($"La actividad está {a.Estado.ToLowerInvariant()}."));
        var bloqueadas = FechasBloqueadas(a, p!);
        if (bloqueadas && (dto.InicioPlan != a.InicioPlan || dto.FinPlan != a.FinPlan))
            return BadRequest(new ErrorDto("Las fechas planificadas no se editan tras aprobar la línea base (RF-PRY-04). Use el cambio de línea base con acuerdo de comité, o el fin estimado con motivo."));
        if (dto.InicioPlan is { } ip && dto.FinPlan is { } fp && fp < ip) return BadRequest(new ErrorDto("El fin planificado es anterior al inicio."));
        if (dto.PctAvance < 0m || dto.PctAvance > 1m) return BadRequest(new ErrorDto("El % de avance va de 0 a 100 %."));
        if (dto.HorasPorCompletar < 0m) return BadRequest(new ErrorDto("Las horas por completar no pueden ser negativas."));
        var finPlan = dto.FinPlan ?? a.FinPlan;
        var motivo = Nulo(dto.MotivoCambioFin);
        if (dto.FinEstimado is { } fe && finPlan is { } fpl && fe > fpl)
        {
            if (motivo is null) return BadRequest(new ErrorDto("El fin estimado pasa la línea base: indique el motivo del cambio."));
            if (!await EnCatalogo("Motivo de reprogramación", motivo)) return BadRequest(new ErrorDto($"El motivo \"{motivo}\" no está en el catálogo."));
        }
        if (dto.Bloqueo is { Length: > 0 } bl && !await EnCatalogo("Tipo de bloqueo", bl)) return BadRequest(new ErrorDto("Bloqueo fuera del catálogo."));
        if (dto.FinReal is { } fr && dto.InicioReal is { } ir && fr < ir) return BadRequest(new ErrorDto("El fin real es anterior al inicio real."));
        if (dto.InicioReal is { } ini && ini > Reloj.Hoy()) return BadRequest(new ErrorDto("El inicio real no puede ser futuro."));

        if (dto.FinEstimado != a.FinEstimado)
            Ev(a.IdProyecto, id, "Fin estimado", a.FinEstimado?.ToString("dd/MM/yyyy") ?? "(sin fecha)", dto.FinEstimado?.ToString("dd/MM/yyyy") ?? "(sin fecha)", motivo, q!);
        if (dto.PctAvance != a.PctAvance || dto.HorasPorCompletar != a.HorasPorCompletar)
            Ev(a.IdProyecto, id, "Avance", $"{a.PctAvance:P0} · {a.HorasPorCompletar:0.##} h por completar", $"{dto.PctAvance:P0} · {dto.HorasPorCompletar:0.##} h por completar", null, q!);
        if (!string.IsNullOrWhiteSpace(dto.Nombre)) a.Nombre = dto.Nombre.Trim();
        a.Grupo = Nulo(dto.Grupo) ?? a.Grupo;
        a.Dueno = Nulo(dto.Dueno) ?? a.Dueno;
        if (!bloqueadas)
        {
            a.InicioPlan = dto.InicioPlan;
            a.FinPlan = dto.FinPlan;
        }
        a.InicioReal = dto.InicioReal;
        a.FinEstimado = dto.FinEstimado;
        a.MotivoCambioFin = motivo ?? (dto.FinEstimado is null ? null : a.MotivoCambioFin);
        a.FinReal = dto.FinReal;
        a.HorasPorCompletar = dto.HorasPorCompletar;
        a.PctAvance = dto.PctAvance;
        if (dto.Bloqueo is { Length: > 0 }) a.Bloqueo = dto.Bloqueo;
        if (dto.FechaEsperada is not null) a.FechaEsperada = dto.FechaEsperada;
        if (!string.IsNullOrWhiteSpace(dto.Necesidad)) a.Necesidad = dto.Necesidad.Trim();
        a.FechaUltimaActualizacion = Reloj.Hoy();
        p!.FechaUltimaActualizacion = Reloj.Hoy();
        SincronizarTrabajo(a, p, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>Estado de la actividad (No iniciada → En curso → Bloqueada → Terminada → Aceptada) o del requerimiento (RF-TCK-13).</summary>
    [HttpPost("actividades/{id}/estado")]
    public async Task<IActionResult> EstadoActividad(string id, [FromBody] EstadoActividadDto dto, CancellationToken ct)
    {
        var (a, p, q, error) = await ActividadParaGestionar(id, ct);
        if (error is not null) return error;
        var hoy = Reloj.Hoy();
        var fecha = dto.Fecha ?? hoy;
        if (fecha > hoy) return BadRequest(new ErrorDto("La fecha no puede ser futura."));

        if (id.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase))
        {
            var actual = a!.EstadoRequerimiento ?? "Recibido";
            if (!ReglasProyecto.TransicionesRequerimiento.TryGetValue(actual, out var perm) || !perm.Contains(dto.Estado))
                return BadRequest(new ErrorDto($"No se puede pasar de {actual} a {dto.Estado}. Siguientes permitidos: {string.Join(", ", ReglasProyecto.TransicionesRequerimiento.GetValueOrDefault(actual) ?? Array.Empty<string>())}."));
            switch (dto.Estado)
            {
                case "Estimado":
                    var horas = dto.HorasPorCompletar ?? a.HorasPorCompletar;
                    if (horas is null || horas <= 0m) return BadRequest(new ErrorDto("Para pasar a Estimado indique las horas estimadas."));
                    a.HorasPorCompletar = horas;
                    break;
                case "Rechazado":
                    if (string.IsNullOrWhiteSpace(dto.Comentario)) return BadRequest(new ErrorDto("Indique el motivo del rechazo."));
                    break;
                case "Planificado":
                    var ini = dto.InicioPlan ?? a.InicioPlan;
                    var fin = dto.FinPlan ?? a.FinPlan;
                    if (ini is null || fin is null || fin < ini) return BadRequest(new ErrorDto("Para planificar indique el inicio y el fin planificados."));
                    a.InicioPlan = ini;
                    a.FinPlan = fin;
                    _db.LineasBase.Add(new LineaBase { IdProyecto = a.IdProyecto, IdElemento = id, Version = 1, Inicio = ini, Fin = fin, Motivo = "Planificación del requerimiento", Usuario = q!.Usuario });
                    break;
                case "En desarrollo":
                    a.InicioReal ??= fecha;
                    if (actual is "En pruebas" or "Entregado") a.FinReal = null;
                    break;
                case "Entregado":
                    a.FinReal = fecha;
                    a.PctAvance = 1;
                    a.HorasPorCompletar = 0;
                    break;
            }
            Ev(a.IdProyecto, id, "Estado", actual, dto.Estado, dto.Comentario, q!);
            a.EstadoRequerimiento = dto.Estado;
            a.Estado = ReglasProyecto.EstadoActividadDe(dto.Estado);
        }
        else
        {
            if (!ReglasProyecto.TransicionesActividad.TryGetValue(a!.Estado, out var perm) || !perm.Contains(dto.Estado))
                return BadRequest(new ErrorDto($"No se puede pasar de {a.Estado} a {dto.Estado}. Siguientes permitidos: {string.Join(", ", ReglasProyecto.TransicionesActividad.GetValueOrDefault(a.Estado) ?? Array.Empty<string>())}."));
            switch (dto.Estado)
            {
                case "En curso":
                    if (p!.Tipo == ReglasProyecto.TipoProyecto && !p.LineaBaseAprobada)
                        return BadRequest(new ErrorDto("Un proyecto sin línea base aprobada no admite actividades en curso (RF-PRY-01)."));
                    a.InicioReal ??= fecha;
                    a.Bloqueo = "Ninguno";
                    if (a.Estado == "Terminada") a.FinReal = null;
                    break;
                case "Bloqueada":
                    if (dto.Bloqueo is not { Length: > 0 } b || b == "Ninguno") return BadRequest(new ErrorDto("Indique el tipo de bloqueo."));
                    if (!await EnCatalogo("Tipo de bloqueo", b)) return BadRequest(new ErrorDto("Bloqueo fuera del catálogo."));
                    a.Bloqueo = b;
                    break;
                case "Terminada":
                    a.FinReal = fecha;
                    a.InicioReal ??= fecha;
                    a.PctAvance = 1;
                    a.HorasPorCompletar = 0;
                    a.Bloqueo = "Ninguno";
                    break;
                case "Cancelada":
                    if (string.IsNullOrWhiteSpace(dto.Comentario)) return BadRequest(new ErrorDto("Indique el motivo de la cancelación."));
                    break;
            }
            Ev(a.IdProyecto, id, "Estado", a.Estado, dto.Estado, Unir(dto.Bloqueo is "Ninguno" ? null : dto.Bloqueo, dto.Comentario), q!);
            a.Estado = dto.Estado;
        }
        a.FechaUltimaActualizacion = hoy;
        p!.FechaUltimaActualizacion = hoy;
        SincronizarTrabajo(a, p, await _db.Trabajos.FindAsync(new object[] { id }, ct));
        await SincronizarAsignacionesAsync(a, ct);
        _db.AccionAuditoria = "CambioEstado";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------ requerimientos y backlog por cliente

    /// <summary>RF-TCK-13 y RF-PRY-02: el requerimiento RQ- entra al backlog BKL- de su cliente (se crea si no existe).</summary>
    [HttpPost("requerimientos")]
    public async Task<IActionResult> NuevoRequerimiento([FromBody] NuevoRequerimientoDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.Es(Roles.MesaAyuda) || q.EsLider)) return BadRequest(new ErrorDto("Registran requerimientos la mesa de ayuda y los líderes de frente."));
        var faltan = new List<string>();
        if (string.IsNullOrWhiteSpace(dto.IdCliente)) faltan.Add("cliente");
        if (string.IsNullOrWhiteSpace(dto.Nombre)) faltan.Add("título");
        if (string.IsNullOrWhiteSpace(dto.Solicitante)) faltan.Add("solicitante");
        if (string.IsNullOrWhiteSpace(dto.Necesidad)) faltan.Add("necesidad");
        if (dto.FechaSolicitud == default) faltan.Add("fecha de solicitud");
        if (faltan.Count > 0) return BadRequest(new ErrorDto("Faltan datos del requerimiento (RF-TCK-13): " + string.Join(", ", faltan) + "."));
        if (dto.FechaSolicitud > Reloj.Hoy()) return BadRequest(new ErrorDto("La fecha de solicitud no puede ser futura."));
        var (a, error) = await CrearRequerimientoAsync(dto.IdCliente, dto.Nombre, dto.Solicitante, dto.FechaSolicitud, dto.Necesidad,
            dto.FechaEsperada, dto.IdContrato, dto.Grupo, dto.Dueno, null, null, q, ct);
        if (error is not null) return error;
        await _db.SaveChangesAsync(ct);
        return Ok(new { a!.IdActividad, a.IdProyecto });
    }

    /// <summary>RF-TCK-13: un ticket de tipo Requerimiento pasa al backlog del cliente; ticket y RQ quedan vinculados.</summary>
    [HttpPost("desde-ticket/{idTicket}/requerimiento")]
    public async Task<IActionResult> RequerimientoDesdeTicket(string idTicket, [FromBody] RequerimientoDesdeTicketDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        var t = await _db.Tickets.FindAsync(new object[] { idTicket }, ct);
        if (t is null) return NotFound(new ErrorDto("El ticket no existe."));
        if (!TicketsController.Gestiona(q, t)) return BadRequest(new ErrorDto("Lo pasa al backlog la mesa de ayuda o el responsable del frente del ticket."));
        if (t.TipoTicket != "Requerimiento") return BadRequest(new ErrorDto("Clasifique primero el ticket como Requerimiento."));
        if (await _db.VinculosTicket.AnyAsync(v => v.IdTicket == idTicket && v.TipoItem == "Requerimiento", ct))
            return BadRequest(new ErrorDto("El ticket ya tiene un requerimiento en el backlog."));
        if (string.IsNullOrWhiteSpace(dto.Necesidad)) return BadRequest(new ErrorDto("Describa la necesidad del cliente."));
        var recepcion = DateOnly.FromDateTime(Reloj.ALima(t.FechaRecepcionUtc));
        var nombre = string.IsNullOrWhiteSpace(dto.Nombre) ? (t.Descripcion.Length > 300 ? t.Descripcion[..300] : t.Descripcion) : dto.Nombre;
        var (a, error) = await CrearRequerimientoAsync(t.IdCliente, nombre, t.Solicitante, recepcion, dto.Necesidad, dto.FechaEsperada,
            null, null, null, idTicket, t.Frente, q, ct);
        if (error is not null) return error;
        _db.VinculosTicket.Add(new VinculoTicket { IdTicket = idTicket, TipoItem = "Requerimiento", IdItem = a!.IdActividad, Nota = $"Backlog {a.IdProyecto}", Usuario = q.Usuario });
        _db.EventosTicket.Add(new EventoTicket { IdTicket = idTicket, Tipo = "Vínculo", Despues = a.IdActividad, Detalle = $"Pasa al backlog {a.IdProyecto} (RF-TCK-13)", Usuario = q.Usuario });
        await _db.SaveChangesAsync(ct);
        return Ok(new { a.IdActividad, a.IdProyecto });
    }

    /// <summary>
    /// RF-TCK-14 y RN-21: cualquiera de los cuatro responsables de frente califica un ticket o requerimiento como proyecto,
    /// con quién decidió, fecha y justificación. Se crea el PRY- en estado Propuesto y queda vinculado al origen.
    /// </summary>
    [HttpPost("escalar")]
    public async Task<IActionResult> Escalar([FromBody] EscalarDto dto, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!q.EsLider) return BadRequest(new ErrorDto("Califica como proyecto cualquiera de los cuatro responsables de frente (RN-21)."));
        if (string.IsNullOrWhiteSpace(dto.Nombre) || string.IsNullOrWhiteSpace(dto.Justificacion))
            return BadRequest(new ErrorDto("Indique el nombre del proyecto y la justificación de la decisión."));
        var origen = dto.Origen.Trim().ToUpperInvariant();
        Ticket? t = null;
        Actividad? rq = null;
        string? idCliente;
        if (origen.StartsWith("TCK-"))
        {
            t = await _db.Tickets.FindAsync(new object[] { origen }, ct);
            if (t is null) return NotFound(new ErrorDto("El ticket no existe."));
            if (await _db.Proyectos.AnyAsync(x => x.IdTicketOrigen == origen, ct)) return BadRequest(new ErrorDto("El ticket ya se calificó como proyecto."));
            idCliente = t.IdCliente;
        }
        else if (origen.StartsWith("RQ-"))
        {
            rq = await _db.Actividades.FindAsync(new object[] { origen }, ct);
            if (rq is null) return NotFound(new ErrorDto("El requerimiento no existe."));
            if (rq.IdProyectoEscalado is not null) return BadRequest(new ErrorDto($"El requerimiento ya se calificó como {rq.IdProyectoEscalado}."));
            idCliente = (await _db.Proyectos.FindAsync(new object[] { rq.IdProyecto }, ct))?.IdCliente;
        }
        else return BadRequest(new ErrorDto("El origen es un ticket (TCK-) o un requerimiento (RQ-)."));

        var responsable = await _db.Parametros.AsNoTracking().Where(x => x.Clave.StartsWith("responsable_") && x.Nombre.EndsWith(FrenteProyectos))
            .Select(x => x.Valor).FirstOrDefaultAsync(ct);
        var p = new Proyecto
        {
            IdProyecto = await Correlativos.SiguienteProyectoAsync(_db, ct),
            Nombre = dto.Nombre.Trim(),
            Tipo = ReglasProyecto.TipoProyecto,
            IdCliente = idCliente,
            Sponsor = Nulo(dto.Sponsor),
            Responsable = responsable,
            Frente = FrenteProyectos,
            Estado = "Propuesto",
            IdTicketOrigen = t?.IdTicket ?? rq?.IdTicketOrigen,
            IdRequerimientoOrigen = rq?.IdActividad,
            DecididoPor = q.NombreCompleto,
            FechaDecisionUtc = DateTime.UtcNow,
            Justificacion = dto.Justificacion.Trim(),
            Descripcion = rq?.Necesidad ?? t?.Descripcion,
            FechaUltimaActualizacion = Reloj.Hoy()
        };
        _db.Proyectos.Add(p);
        Ev(p.IdProyecto, null, "Calificación", origen, p.IdProyecto, $"Calificado como proyecto por {q.NombreCompleto}: {p.Justificacion}", q);
        if (t is not null)
        {
            _db.VinculosTicket.Add(new VinculoTicket { IdTicket = t.IdTicket, TipoItem = "Proyecto", IdItem = p.IdProyecto, Nota = "Calificado como proyecto (RF-TCK-14)", Usuario = q.Usuario });
            _db.EventosTicket.Add(new EventoTicket { IdTicket = t.IdTicket, Tipo = "Vínculo", Despues = p.IdProyecto, Detalle = $"Calificado como proyecto: {p.Justificacion}", Usuario = q.Usuario });
        }
        if (rq is not null)
        {
            rq.IdProyectoEscalado = p.IdProyecto;
            Ev(rq.IdProyecto, rq.IdActividad, "Calificación", rq.EstadoRequerimiento, "Cerrado", $"Calificado como proyecto {p.IdProyecto}", q);
            rq.EstadoRequerimiento = "Cerrado";
            rq.Estado = ReglasProyecto.EstadoActividadDe("Cerrado");
            rq.FechaUltimaActualizacion = Reloj.Hoy();
            var bkl = await _db.Proyectos.FindAsync(new object[] { rq.IdProyecto }, ct);
            if (bkl is not null) SincronizarTrabajo(rq, bkl, await _db.Trabajos.FindAsync(new object[] { rq.IdActividad }, ct));
            await SincronizarAsignacionesAsync(rq, ct);
            if (rq.IdTicketOrigen is { } tck && await _db.Tickets.AnyAsync(x => x.IdTicket == tck, ct))
                _db.VinculosTicket.Add(new VinculoTicket { IdTicket = tck, TipoItem = "Proyecto", IdItem = p.IdProyecto, Nota = $"Su requerimiento {rq.IdActividad} se calificó como proyecto", Usuario = q.Usuario });
        }
        await _db.SaveChangesAsync(ct);
        return Ok(new { p.IdProyecto });
    }

    // ------------------------------------------------------------------ apoyo

    private async Task<(Actividad?, IActionResult?)> CrearRequerimientoAsync(string idCliente, string nombre, string solicitante,
        DateOnly fechaSolicitud, string necesidad, DateOnly? fechaEsperada, string? idContrato, string? grupo, string? dueno,
        string? idTicket, string? frenteTicket, Alcance q, CancellationToken ct)
    {
        var cliente = await _db.Clientes.FindAsync(new object[] { idCliente }, ct);
        if (cliente is null || !cliente.Activo) return (null, BadRequest(new ErrorDto("El cliente no existe o está inactivo.")));
        if (fechaEsperada is { } fe && fe < fechaSolicitud) return (null, BadRequest(new ErrorDto("La fecha esperada es anterior a la solicitud.")));

        // Backlog del cliente: un proyecto general por cliente; responsable = líder del frente que lo atiende (RF-PRY-02)
        var idBkl = "BKL-" + cliente.IdCliente;
        var bkl = await _db.Proyectos.FindAsync(new object[] { idBkl }, ct);
        var hoy = Reloj.Hoy();
        if (bkl is null)
        {
            var frente = frenteTicket ?? "Mantenimiento y Soporte";
            var responsable = await _db.Parametros.AsNoTracking().Where(x => x.Clave.StartsWith("responsable_") && x.Nombre.EndsWith(frente))
                .Select(x => x.Valor).FirstOrDefaultAsync(ct);
            bkl = new Proyecto
            {
                IdProyecto = idBkl,
                Nombre = $"Backlog de requerimientos – {cliente.Nombre}",
                Tipo = ReglasProyecto.TipoBacklog,
                IdCliente = cliente.IdCliente,
                Sponsor = cliente.ResponsableContractual,
                Responsable = responsable,
                Frente = frente,
                Estado = "En ejecución",
                InicioPlan = hoy,
                FechaUltimaActualizacion = hoy
            };
            _db.Proyectos.Add(bkl);
            Ev(idBkl, null, "Creación", null, bkl.Estado, "Backlog creado con su primer requerimiento", q);
        }
        if (bkl.Estado == "Cerrado") return (null, BadRequest(new ErrorDto($"El backlog {idBkl} está cerrado.")));

        var digitos = (int)(await Config.CargarAsync(_db, ct)).Num("formato_id_requerimiento", 6);
        var a = new Actividad
        {
            IdActividad = await Correlativos.SiguienteRequerimientoAsync(_db, digitos, ct),
            IdProyecto = idBkl,
            Grupo = Nulo(grupo) ?? "Requerimientos",
            Nombre = nombre.Trim().Length > 300 ? nombre.Trim()[..300] : nombre.Trim(),
            Dueno = Nulo(dueno) ?? bkl.Responsable,
            Estado = "No iniciada",
            EstadoRequerimiento = "Recibido",
            Solicitante = solicitante.Trim(),
            IdContrato = Nulo(idContrato) ?? cliente.IdContrato,
            FechaSolicitud = fechaSolicitud,
            FechaEsperada = fechaEsperada,
            Necesidad = necesidad.Trim(),
            IdTicketOrigen = idTicket,
            PctAvance = 0,
            FechaUltimaActualizacion = hoy
        };
        _db.Actividades.Add(a);
        SincronizarTrabajo(a, bkl, await _db.Trabajos.FindAsync(new object[] { a.IdActividad }, ct));
        Ev(idBkl, a.IdActividad, "Estado", null, "Recibido", idTicket is null ? "Requerimiento registrado" : $"Desde el ticket {idTicket}", q);
        bkl.FechaUltimaActualizacion = hoy;
        return (a, null);
    }

    /// <summary>
    /// Las asignaciones del Cuadro siguen a su actividad o requerimiento, como en los tickets:
    /// el requerimiento en desarrollo o en pruebas pone sus asignaciones En proceso; entregado o cerrado, Terminado; rechazado, Cancelado.
    /// En una actividad de proyecto solo se automatiza el cierre (Terminada o Aceptada → Terminado; Cancelada → Cancelado),
    /// porque los especialistas de un proyecto entran en momentos distintos: su inicio lo marca el líder.
    /// El líder puede seguir corrigiendo cada asignación en el Cuadro.
    /// </summary>
    private async Task SincronizarAsignacionesAsync(Actividad a, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        var esRq = a.IdActividad.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase);
        var asignaciones = await _db.Asignaciones.Where(x => x.CodigoTrabajo == a.IdActividad).ToListAsync(ct);
        foreach (var x in asignaciones)
        {
            if (esRq && a.EstadoRequerimiento is "En desarrollo" or "En pruebas" && x.Estado is "Pendiente" or "Terminado")
            {
                x.Estado = "En proceso";
                x.FInicioReal ??= a.InicioReal ?? hoy;
                x.FCierreReal = null;
            }
            else if (a.Estado is "Terminada" or "Aceptada" && x.Estado is not ("Terminado" or "Cancelado"))
            {
                x.Estado = "Terminado";
                x.FInicioReal ??= a.InicioReal ?? hoy;
                x.FCierreReal = a.FinReal ?? hoy;
            }
            else if (a.Estado == "Cancelada" && x.Estado is not ("Terminado" or "Cancelado"))
                x.Estado = "Cancelado";
            else continue;
            x.FechaUltimaActualizacion = hoy;
        }
    }

    /// <summary>Las fechas planificadas se bloquean con la línea base del proyecto, o al planificar un requerimiento.</summary>
    private static bool FechasBloqueadas(Actividad a, Proyecto p) =>
        a.IdActividad.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase)
            ? a.EstadoRequerimiento is not (null or "Recibido" or "En análisis" or "Estimado" or "Aprobado")
            : p.Tipo == ReglasProyecto.TipoProyecto && p.LineaBaseAprobada;

    private async Task<(Proyecto?, Alcance?, IActionResult?)> ParaGestionar(string id, CancellationToken ct)
    {
        var p = await _db.Proyectos.FindAsync(new object[] { id }, ct);
        if (p is null) return (null, null, NotFound(new ErrorDto("El proyecto no existe.")));
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!Gestiona(q, p)) return (null, null, BadRequest(new ErrorDto($"Lo administra el líder del frente {p.Frente}.")));
        return (p, q, null);
    }

    private async Task<(Actividad?, Proyecto?, Alcance?, IActionResult?)> ActividadParaGestionar(string id, CancellationToken ct)
    {
        var a = await _db.Actividades.FindAsync(new object[] { id }, ct);
        if (a is null) return (null, null, null, NotFound(new ErrorDto("La actividad no existe.")));
        var p = await _db.Proyectos.FindAsync(new object[] { a.IdProyecto }, ct);
        var q = await Alcance.DeAsync(User, _db, ct);
        if (p is null || !Gestiona(q, p)) return (null, null, null, BadRequest(new ErrorDto($"La actualiza el líder del frente {p?.Frente}.")));
        return (a, p, q, null);
    }

    /// <summary>La actividad o el requerimiento es también un código del registro de trabajos (Cuadro de asignación y Hoja de Tareas).</summary>
    private void SincronizarTrabajo(Actividad a, Proyecto p, Trabajo? tr)
    {
        if (tr is null)
        {
            tr = new Trabajo { Codigo = a.IdActividad };
            _db.Trabajos.Add(tr);
        }
        tr.Tipo = a.IdActividad.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase) ? "Requerimiento" : "Actividad de proyecto";
        tr.Titulo = a.Nombre;
        tr.IdAgrupador = p.IdProyecto;
        tr.Frente = p.Frente;
        tr.IdCliente = p.IdCliente;
        tr.Estado = a.EstadoRequerimiento ?? a.Estado;
        tr.Abierto = !ReglasProyecto.Cerrada(a.Estado);
        tr.Fuente = "Proyectos (MOD-07)";
    }

    private void Ev(string idProyecto, string? idActividad, string tipo, string? antes, string? despues, string? detalle, Alcance q) =>
        _db.EventosProyecto.Add(new EventoProyecto
        {
            IdProyecto = idProyecto, IdActividad = idActividad, Tipo = tipo, Antes = Cortar(antes, 200), Despues = Cortar(despues, 200),
            Detalle = Cortar(detalle, 500), Usuario = q.Usuario
        });

    private async Task<bool> EnCatalogo(string catalogo, string? valor)
    {
        var valores = await _db.Catalogos.Where(c => c.Catalogo == catalogo && c.Activo).Select(c => c.Valor).ToListAsync();
        return valores.Count == 0 || valores.Contains(valor ?? "");
    }

    private static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Cortar(string? s, int n) => s is null ? null : s.Length > n ? s[..n] : s;
    private static string? Unir(params string?[] partes) =>
        partes.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;

    private static string Iniciales(string frente)
    {
        var palabras = frente.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return palabras.Length == 1
            ? palabras[0][..Math.Min(3, palabras[0].Length)].ToUpperInvariant()
            : string.Concat(palabras.Select(w => char.ToUpperInvariant(w[0])));
    }
}

/// <summary>MOD-13 · Tablero de Proyectos Estratégicos (RF-TAB-01 a 04, 08 a 10), en línea o desde un corte.</summary>
[ApiController]
[Route("api/tableros")]
[Authorize(Policy = Politicas.TableroProyectos)]
public class TableroProyectosController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioProyectos _svc;
    private readonly ServicioCortes _cortes;

    public TableroProyectosController(AppDbContext db, ServicioProyectos svc, ServicioCortes cortes)
    {
        _db = db;
        _svc = svc;
        _cortes = cortes;
    }

    [HttpGet("proyectos")]
    public async Task<IActionResult> Proyectos(long? corte, string? cliente, string? tipo, CancellationToken ct)
    {
        var q = await Alcance.DeAsync(User, _db, ct);
        if (!(q.VeTodo || (q.EsLider && q.Frentes.Contains("Proyectos Estratégicos"))))
            return BadRequest(new ErrorDto("Ve el tablero de Proyectos Estratégicos el líder de ese frente, la Gerencia, el coordinador y el administrador."));

        if (corte is { } idCorte)
        {
            var c = await _db.Cortes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == idCorte, ct);
            var b = c is null ? null : await _cortes.LeerProyectosAsync(idCorte, ct);
            if (c is null || b is null) return NotFound(new ErrorDto("El corte no existe o no tiene el tablero de Proyectos (los cortes anteriores al MVP 3 no lo incluyen)."));
            return Ok(ServicioProyectos.Armar(b, "Corte", c.Id, c.FechaHoraUtc, $"{c.Tipo} v{c.Version}", cliente, tipo));
        }
        var d = await _svc.CargarAsync(ct: ct);
        var baseP = await _svc.ArmarBaseAsync(d, ct);
        return Ok(ServicioProyectos.Armar(baseP, "En línea", null, DateTime.UtcNow, null, cliente, tipo));
    }
}
