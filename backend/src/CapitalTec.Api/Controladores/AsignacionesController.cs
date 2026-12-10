using System.Text.RegularExpressions;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>Registro de trabajos (códigos RQ-, ACT-, TCK-, ITM-) que se asignan y en los que se registran horas.</summary>
[Route("api/trabajos")]
public class TrabajosController : MaestroController<Trabajo>
{
    public TrabajosController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerTrabajos;
    protected override string PoliticaEscritura => Politicas.EditarTrabajos;
    protected override object Clave(Trabajo e) => e.Codigo;
    protected override IQueryable<Trabajo> Ordenar(IQueryable<Trabajo> q) => q.OrderBy(x => x.Codigo);

    protected override async Task<string?> ValidarAsync(Trabajo e, bool esNuevo)
    {
        e.Codigo = e.Codigo.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(e.Codigo, @"^(RQ-\d+|ACT-\d+|TCK-\d{5}|ITM-\d+)$"))
            return "El código empieza con RQ-, ACT-, TCK- (cinco dígitos) o ITM-, seguido de números. Los códigos ADM- están en el catálogo.";
        e.Tipo = Reglas.TipoTrabajo(e.Codigo);
        if (string.IsNullOrWhiteSpace(e.Titulo)) return "El título es obligatorio.";
        if (esNuevo || string.IsNullOrWhiteSpace(e.Fuente)) e.Fuente = esNuevo ? "Registro manual" : "Registro manual (editado)";
        if (e.IdCliente is { Length: > 0 } c && !await Db.Clientes.AnyAsync(x => x.IdCliente == c)) return "El cliente no existe.";
        if (e.IdAgrupador is { Length: > 0 } g && !Regex.IsMatch(g, @"^(PRY|BKL|OPS)-[A-Z0-9-]+$"))
            return "El proyecto, backlog u operación tiene el formato PRY-001, BKL-CLI-XXX u OPS-XXX.";
        return await EnCatalogo("Frente", e.Frente, "Frente", false);
    }
}

public record NuevaAsignacionDto(string IdPersona, string Proyecto, string CodigoTrabajo, string Detalle, string? IdOrigen,
    string? Frente, string? Rol, decimal HhEstimada, DateOnly FInicioPlan, DateOnly FCierrePlan);

public record SeguimientoDto(DateOnly? FInicioReal, DateOnly? FCierreEstimada, DateOnly? FCierreReal, string Estado,
    string? MotivoReprogramacion, string? Comentario);

public record LineaBaseDto(decimal HhEstimada, DateOnly FInicioPlan, DateOnly FCierrePlan, string AcuerdoComite, string Motivo);

/// <summary>MOD-03 · Cuadro de asignación (P-07): RF-ASG-01 a 07.</summary>
[ApiController]
[Route("api/asignaciones")]
[Authorize(Policy = Politicas.LeerAsignaciones)]
public class AsignacionesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;

    public AsignacionesController(AppDbContext db, ServicioEspecialistas esp)
    {
        _db = db;
        _esp = esp;
    }

    /// <summary>Cuadro de asignación con los valores calculados. El especialista ve solo lo suyo (RF-ASG-06).</summary>
    [HttpGet]
    public async Task<IActionResult> Listar(string? persona, string? frente, string? estado, string? situacion, string? codigo,
        bool soloAbiertas = false, CancellationToken ct = default)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var d = await _esp.CargarAsync(ct: ct);
        var filas = d.Asignaciones
            .Where(a => quien.VeAsignacion(a, d.Personas.GetValueOrDefault(a.IdPersona)))
            .Select(a => ServicioEspecialistas.Fila(a, d))
            .Where(f => persona is null || f.IdPersona == persona)
            .Where(f => frente is null || f.Frente == frente)
            .Where(f => estado is null || f.Estado == estado)
            .Where(f => codigo is null || f.CodigoTrabajo == codigo)
            .Where(f => !soloAbiertas || f.Abierta)
            .Where(f => situacion is null || (situacion == "riesgo" ? f.Abierta && Reglas.EnAlerta(f.Situacion) : f.Situacion == situacion))
            .OrderByDescending(f => f.Abierta).ThenByDescending(f => f.DiasDesvio).ThenBy(f => f.IdAsignacion)
            .ToList();
        return Ok(filas);
    }

    /// <summary>Ficha de la asignación (nivel 3): datos, historial de cambios de fecha y registros de la Hoja de Tareas.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Ficha(string id, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var d = await _esp.CargarAsync(ct: ct);
        var a = d.Asignaciones.FirstOrDefault(x => x.IdAsignacion == id);
        if (a is null) return NotFound(new ErrorDto("La asignación no existe."));
        var p = d.Personas.GetValueOrDefault(a.IdPersona);
        if (!quien.VeAsignacion(a, p)) return Forbid();

        var cambios = await _db.CambiosAsignacion.AsNoTracking().Where(c => c.IdAsignacion == id).OrderBy(c => c.FechaUtc).ToListAsync(ct);
        var registros = d.Registros.Where(r => r.IdPersona == a.IdPersona && string.Equals(r.CodigoTrabajo, a.CodigoTrabajo, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Fecha).Select(r => ServicioEspecialistas.Fila(r, d)).ToList();
        var auditoria = await _db.Auditoria.AsNoTracking().Where(e => e.Entidad == nameof(Asignacion) && e.EntidadId == id)
            .OrderBy(e => e.FechaUtc).ToListAsync(ct);
        return Ok(new
        {
            fila = ServicioEspecialistas.Fila(a, d),
            cambios,
            registros,
            auditoria,
            puedeAdministrar = quien.AdministraAsignacion(a.Frente),
            puedeCambiarLineaBase = quien.Es(Roles.Coordinador)
        });
    }

    /// <summary>Listas para el formulario: especialistas, proyectos, trabajos abiertos y frentes que administra el usuario.</summary>
    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones(CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        return Ok(new
        {
            especialistas = await _db.Personas.AsNoTracking().Where(p => p.Activo && p.RegistraHojaTareas)
                .OrderBy(p => p.Nombre).Select(p => new { p.IdPersona, p.Nombre, p.Frente, p.Especialidad }).ToListAsync(ct),
            servicios = await _db.Servicios.AsNoTracking().Where(s => s.Activo).OrderBy(s => s.Nombre).Select(s => new { s.Nombre, s.IdCliente }).ToListAsync(ct),
            trabajos = await _db.Trabajos.AsNoTracking().Where(t => t.Abierto)
                .OrderBy(t => t.Codigo).Select(t => new { t.Codigo, t.Titulo, t.Tipo, t.IdAgrupador, t.Frente, t.IdCliente }).ToListAsync(ct),
            frentes = quien.Frentes.OrderBy(f => f).ToList(),
            puedeCrear = quien.EsLider && quien.Frentes.Count > 0,
            puedeCambiarLineaBase = quien.Es(Roles.Coordinador)
        });
    }

    [HttpPost]
    [Authorize(Policy = Politicas.EditarAsignaciones)]
    public async Task<IActionResult> Crear([FromBody] NuevaAsignacionDto dto, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var frente = dto.Frente ?? (quien.Frentes.Count == 1 ? quien.Frentes.First() : null);
        if (frente is null || !quien.AdministraAsignacion(frente))
            return BadRequest(new ErrorDto("Indique uno de los frentes que usted lidera. Solo el líder de frente asigna en su frente."));

        var persona = await _db.Personas.FindAsync(new object[] { dto.IdPersona }, ct);
        if (persona is null) return BadRequest(new ErrorDto("El especialista no existe."));
        if (!persona.Activo) return BadRequest(new ErrorDto("No se puede asignar trabajo a una persona inactiva (RF-MAE-01)."));
        var servicio = await _db.Servicios.FindAsync(new object[] { dto.Proyecto }, ct);
        if (servicio is null || !servicio.Activo) return BadRequest(new ErrorDto("El proyecto (producto – cliente) no existe o está inactivo."));
        var codigo = (dto.CodigoTrabajo ?? "").Trim().ToUpperInvariant();
        var trabajo = await _db.Trabajos.FindAsync(new object[] { codigo }, ct);
        if (trabajo is null) return BadRequest(new ErrorDto($"El código {codigo} no existe en el registro de trabajos (RF-ASG-02)."));
        if (!trabajo.Abierto) return BadRequest(new ErrorDto($"El trabajo {codigo} está cerrado."));
        var error = ValidarPlan(dto.HhEstimada, dto.FInicioPlan, dto.FCierrePlan) ?? (string.IsNullOrWhiteSpace(dto.Detalle) ? "El detalle es obligatorio." : null);
        if (error is not null) return BadRequest(new ErrorDto(error));
        if (dto.Rol is { Length: > 0 } && !await EnCatalogo("Rol del especialista", dto.Rol)) return BadRequest(new ErrorDto($"El rol \"{dto.Rol}\" no está en el catálogo."));

        var a = new Asignacion
        {
            IdAsignacion = await SiguienteIdAsync(ct),
            IdPersona = persona.IdPersona,
            Proyecto = servicio.Nombre,
            TipoTrabajo = TipoAsignado(trabajo),
            CodigoTrabajo = codigo,
            Detalle = dto.Detalle.Trim(),
            IdOrigen = string.IsNullOrWhiteSpace(dto.IdOrigen) ? trabajo.IdAgrupador : dto.IdOrigen.Trim(),
            Frente = frente,
            LiderResponsable = quien.NombreCompleto,
            Rol = dto.Rol,
            HhEstimada = dto.HhEstimada,
            FInicioPlan = dto.FInicioPlan,
            FCierrePlan = dto.FCierrePlan,
            Estado = "Pendiente",
            FechaUltimaActualizacion = Reloj.Hoy()
        };
        _db.Asignaciones.Add(a);
        await _db.SaveChangesAsync(ct);
        return Ok(new { a.IdAsignacion });
    }

    /// <summary>Mientras no se aprueba, el líder puede corregir la planificación.</summary>
    [HttpPut("{id}/plan")]
    [Authorize(Policy = Politicas.EditarAsignaciones)]
    public async Task<IActionResult> EditarPlan(string id, [FromBody] NuevaAsignacionDto dto, CancellationToken ct)
    {
        var (a, quien, res) = await CargarParaAdministrar(id, ct);
        if (res is not null) return res;
        if (a!.Aprobada) return BadRequest(new ErrorDto("La asignación ya está aprobada: las fechas planificadas y las H/H estimadas no se modifican (RF-ASG-03). Un cambio exige acuerdo de comité."));
        var error = ValidarPlan(dto.HhEstimada, dto.FInicioPlan, dto.FCierrePlan) ?? (string.IsNullOrWhiteSpace(dto.Detalle) ? "El detalle es obligatorio." : null);
        if (error is not null) return BadRequest(new ErrorDto(error));
        if (!await _db.Servicios.AnyAsync(s => s.Nombre == dto.Proyecto && s.Activo, ct)) return BadRequest(new ErrorDto("El proyecto no existe o está inactivo."));
        if (dto.Rol is { Length: > 0 } && !await EnCatalogo("Rol del especialista", dto.Rol)) return BadRequest(new ErrorDto($"El rol \"{dto.Rol}\" no está en el catálogo."));

        a.Proyecto = dto.Proyecto;
        a.Detalle = dto.Detalle.Trim();
        a.IdOrigen = string.IsNullOrWhiteSpace(dto.IdOrigen) ? a.IdOrigen : dto.IdOrigen.Trim();
        a.Rol = dto.Rol;
        a.HhEstimada = dto.HhEstimada;
        a.FInicioPlan = dto.FInicioPlan;
        a.FCierrePlan = dto.FCierrePlan;
        a.FechaUltimaActualizacion = Reloj.Hoy();
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-ASG-03: al aprobar, las fechas planificadas y las H/H estimadas quedan bloqueadas.</summary>
    [HttpPost("{id}/aprobar")]
    [Authorize(Policy = Politicas.EditarAsignaciones)]
    public async Task<IActionResult> Aprobar(string id, CancellationToken ct)
    {
        var (a, quien, res) = await CargarParaAdministrar(id, ct);
        if (res is not null) return res;
        if (a!.Aprobada) return BadRequest(new ErrorDto("La asignación ya estaba aprobada."));
        a.Aprobada = true;
        a.AprobadaPor = quien!.Usuario;
        a.AprobadaEnUtc = DateTime.UtcNow;
        _db.AccionAuditoria = "Aprobar";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RF-ASG-04: el líder actualiza fechas reales, cierre estimado (con motivo en cada cambio) y estado.</summary>
    [HttpPost("{id}/seguimiento")]
    [Authorize(Policy = Politicas.EditarAsignaciones)]
    public async Task<IActionResult> Seguimiento(string id, [FromBody] SeguimientoDto dto, CancellationToken ct)
    {
        var (a, quien, res) = await CargarParaAdministrar(id, ct);
        if (res is not null) return res;
        if (!Reglas.EstadosAsignacion.Contains(dto.Estado)) return BadRequest(new ErrorDto("Estado no válido."));
        if (dto.Estado == "En proceso" && dto.FInicioReal is null) return BadRequest(new ErrorDto("Para pasar a En proceso, registre la fecha de inicio real."));
        if (dto.Estado == "Terminado" && dto.FCierreReal is null) return BadRequest(new ErrorDto("Para terminar, registre la fecha de cierre real."));
        if (dto.FCierreReal is not null && dto.Estado != "Terminado") return BadRequest(new ErrorDto("Con fecha de cierre real, el estado es Terminado."));
        if (dto.FInicioReal is { } ir && dto.FCierreReal is { } cr && cr < ir) return BadRequest(new ErrorDto("El cierre real es anterior al inicio real."));
        var hoy = Reloj.Hoy();
        if (dto.FCierreReal > hoy || (dto.FInicioReal > hoy && dto.Estado != "Pendiente"))
            return BadRequest(new ErrorDto("Las fechas reales no pueden ser futuras."));

        var cambiaEstimada = dto.FCierreEstimada != a!.FCierreEstimada;
        if (cambiaEstimada)
        {
            if (string.IsNullOrWhiteSpace(dto.MotivoReprogramacion))
                return BadRequest(new ErrorDto("Cada cambio de la fecha de cierre estimada requiere un motivo de reprogramación (RF-ASG-04)."));
            if (!await EnCatalogo("Motivo de reprogramación", dto.MotivoReprogramacion))
                return BadRequest(new ErrorDto($"El motivo \"{dto.MotivoReprogramacion}\" no está en el catálogo."));
            _db.CambiosAsignacion.Add(new CambioAsignacion
            {
                IdAsignacion = a.IdAsignacion,
                Tipo = "Reprogramación",
                ValorAnterior = a.FCierreEstimada?.ToString("yyyy-MM-dd") ?? "(sin fecha estimada)",
                ValorNuevo = dto.FCierreEstimada?.ToString("yyyy-MM-dd") ?? "(sin fecha estimada)",
                Motivo = dto.MotivoReprogramacion!,
                Comentario = dto.Comentario,
                Usuario = quien!.Usuario
            });
            a.MotivoReprogramacion = dto.MotivoReprogramacion;
        }

        a.FInicioReal = dto.FInicioReal;
        a.FCierreEstimada = dto.FCierreEstimada;
        a.FCierreReal = dto.FCierreReal;
        a.Estado = dto.Estado;
        a.FechaUltimaActualizacion = hoy;
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    /// <summary>RN-07: cambiar la línea base de una asignación aprobada exige acuerdo de comité y conserva la versión anterior.</summary>
    [HttpPost("{id}/linea-base")]
    [Authorize(Policy = Politicas.CambiarLineaBase)]
    public async Task<IActionResult> LineaBase(string id, [FromBody] LineaBaseDto dto, CancellationToken ct)
    {
        var a = await _db.Asignaciones.FindAsync(new object[] { id }, ct);
        if (a is null) return NotFound(new ErrorDto("La asignación no existe."));
        if (string.IsNullOrWhiteSpace(dto.AcuerdoComite)) return BadRequest(new ErrorDto("Indique el acuerdo de comité que aprueba el cambio."));
        if (string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("Indique el motivo."));
        var error = ValidarPlan(dto.HhEstimada, dto.FInicioPlan, dto.FCierrePlan);
        if (error is not null) return BadRequest(new ErrorDto(error));

        _db.CambiosAsignacion.Add(new CambioAsignacion
        {
            IdAsignacion = a.IdAsignacion,
            Tipo = "Línea base",
            ValorAnterior = $"H/H {a.HhEstimada:0.##} · {a.FInicioPlan:yyyy-MM-dd} a {a.FCierrePlan:yyyy-MM-dd}",
            ValorNuevo = $"H/H {dto.HhEstimada:0.##} · {dto.FInicioPlan:yyyy-MM-dd} a {dto.FCierrePlan:yyyy-MM-dd}",
            Motivo = dto.Motivo.Trim(),
            AcuerdoComite = dto.AcuerdoComite.Trim(),
            Usuario = User.Identity?.Name
        });
        a.HhEstimada = dto.HhEstimada;
        a.FInicioPlan = dto.FInicioPlan;
        a.FCierrePlan = dto.FCierrePlan;
        a.FechaUltimaActualizacion = Reloj.Hoy();
        _db.AccionAuditoria = "CambioLineaBase";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------

    private async Task<(Asignacion?, Alcance?, IActionResult?)> CargarParaAdministrar(string id, CancellationToken ct)
    {
        var a = await _db.Asignaciones.FindAsync(new object[] { id }, ct);
        if (a is null) return (null, null, NotFound(new ErrorDto("La asignación no existe.")));
        var quien = await Alcance.DeAsync(User, _db, ct);
        if (!quien.AdministraAsignacion(a.Frente))
            return (null, null, BadRequest(new ErrorDto($"Solo el líder del frente {a.Frente} administra esta asignación.")));
        return (a, quien, null);
    }

    private static string? ValidarPlan(decimal hh, DateOnly inicio, DateOnly cierre)
    {
        if (hh <= 0 || hh > 2000) return "Las H/H estimadas deben ser mayores que 0.";
        if (inicio == default || cierre == default) return "Las fechas planificadas son obligatorias.";
        if (cierre < inicio) return "El cierre planificado es anterior al inicio planificado.";
        return null;
    }

    private async Task<bool> EnCatalogo(string catalogo, string? valor)
    {
        var valores = await _db.Catalogos.Where(c => c.Catalogo == catalogo && c.Activo).Select(c => c.Valor).ToListAsync();
        return valores.Count == 0 || valores.Contains(valor ?? "");
    }

    /// <summary>Tipo de trabajo asignado según el catálogo de la plantilla.</summary>
    private static string TipoAsignado(Trabajo t) => t.Tipo switch
    {
        "Requerimiento" => "Requerimiento (RQ)",
        "Actividad de proyecto" when (t.IdAgrupador ?? "").StartsWith("OPS-") => "Operación recurrente",
        "Actividad de proyecto" => "Actividad de proyecto (ACT)",
        "Ticket" => "Ticket (TCK)",
        "Ítem" => "Ítem (ITM)",
        _ => t.Tipo
    };

    /// <summary>RN-01: correlativo ASG-0001 que no se reutiliza (las asignaciones no se borran).</summary>
    private async Task<string> SiguienteIdAsync(CancellationToken ct)
    {
        var ids = await _db.Asignaciones.Select(a => a.IdAsignacion).ToListAsync(ct);
        var max = ids.Select(i => int.TryParse(i.Replace("ASG-", ""), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"ASG-{max + 1:0000}";
    }
}
