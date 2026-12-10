using System.Text.RegularExpressions;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>
/// Base común de los maestros, catálogos y parámetros (P-04, P-05).
/// No hay borrado (RN-02): los registros se desactivan. Cada cambio queda en la auditoría.
/// </summary>
[ApiController]
[Authorize]
public abstract class MaestroController<T> : ControllerBase where T : class
{
    protected readonly AppDbContext Db;
    private readonly IAuthorizationService _auth;

    protected MaestroController(AppDbContext db, IAuthorizationService auth)
    {
        Db = db;
        _auth = auth;
    }

    protected virtual string PoliticaLectura => Politicas.LeerMaestros;
    protected virtual string PoliticaEscritura => Politicas.EditarMaestros;
    protected abstract object Clave(T e);
    protected virtual object ConvertirClave(string id) => id;
    protected virtual IQueryable<T> Ordenar(IQueryable<T> q) => q;
    protected virtual Task<string?> ValidarAsync(T e, bool esNuevo) => Task.FromResult<string?>(null);

    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        if (!await Puede(PoliticaLectura)) return Forbid();
        return Ok(await Ordenar(Db.Set<T>().AsNoTracking()).ToListAsync(ct));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Obtener(string id, CancellationToken ct)
    {
        if (!await Puede(PoliticaLectura)) return Forbid();
        var e = await Buscar(id, ct);
        return e is null ? NotFound(new ErrorDto("El registro no existe.")) : Ok(e);
    }

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] T e, CancellationToken ct)
    {
        if (!await Puede(PoliticaEscritura)) return Forbid();
        var clave = Clave(e);
        if (clave is string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return BadRequest(new ErrorDto("El código es obligatorio."));
            if (await Db.Set<T>().FindAsync(new[] { clave }, ct) is not null)
                return Conflict(new ErrorDto($"Ya existe un registro con el código {s}. Los códigos no se reutilizan."));
        }
        var error = await ValidarAsync(e, true);
        if (error is not null) return BadRequest(new ErrorDto(error));

        Db.Add(e);
        try { await Db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) { return BadRequest(new ErrorDto("No se pudo guardar.", ex.InnerException?.Message)); }
        return Ok(e);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Actualizar(string id, [FromBody] T e, CancellationToken ct)
    {
        if (!await Puede(PoliticaEscritura)) return Forbid();
        var existente = await Buscar(id, ct, seguir: true);
        if (existente is null) return NotFound(new ErrorDto("El registro no existe."));
        if (!Equals(Clave(e)?.ToString(), Clave(existente)?.ToString()))
            return BadRequest(new ErrorDto("El código no se puede cambiar."));

        var error = await ValidarAsync(e, false);
        if (error is not null) return BadRequest(new ErrorDto(error));

        Db.Entry(existente).CurrentValues.SetValues(e);
        try { await Db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) { return BadRequest(new ErrorDto("No se pudo guardar.", ex.InnerException?.Message)); }
        return Ok(existente);
    }

    // ------------------------------------------------------------------

    private async Task<T?> Buscar(string id, CancellationToken ct, bool seguir = false)
    {
        object clave;
        try { clave = ConvertirClave(id); }
        catch (FormatException) { return null; }
        var e = await Db.Set<T>().FindAsync(new[] { clave }, ct);
        if (e is not null && !seguir) Db.Entry(e).State = EntityState.Detached;
        return e;
    }

    private async Task<bool> Puede(string politica) => (await _auth.AuthorizeAsync(User, politica)).Succeeded;

    /// <summary>Un valor de un catálogo cerrado (RF-MAE-07). Si el catálogo aún no se cargó, no se valida.</summary>
    protected async Task<string?> EnCatalogo(string catalogo, string? valor, string campo, bool obligatorio = true)
    {
        if (string.IsNullOrWhiteSpace(valor)) return obligatorio ? $"{campo} es obligatorio." : null;
        var valores = await Db.Catalogos.Where(c => c.Catalogo == catalogo && c.Activo).Select(c => c.Valor).ToListAsync();
        return valores.Count == 0 || valores.Contains(valor) ? null : $"{campo}: \"{valor}\" no está en el catálogo {catalogo}.";
    }

    protected static string? Primero(params string?[] errores) => errores.FirstOrDefault(e => e is not null);
}

// ======================================================================
// Maestros (RF-MAE-01 a 06)
// ======================================================================

[Route("api/maestros/personas")]
public class PersonasController : MaestroController<Persona>
{
    public PersonasController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override object Clave(Persona e) => e.IdPersona;
    protected override IQueryable<Persona> Ordenar(IQueryable<Persona> q) => q.OrderBy(x => x.IdPersona);

    protected override async Task<string?> ValidarAsync(Persona e, bool esNuevo)
    {
        if (!Regex.IsMatch(e.IdPersona, @"^P\d{3,}$")) return "El ID de persona tiene el formato P001.";
        if (string.IsNullOrWhiteSpace(e.Nombre)) return "El nombre es obligatorio.";
        if (e.CapacidadAsignable is < 0 or > 1) return "El % de capacidad asignable va de 0 % a 100 %.";
        if (e.HorasSemanales is < 0 or > 80) return "Las horas semanales van de 0 a 80.";
        if (!string.IsNullOrWhiteSpace(e.Correo) && !Regex.IsMatch(e.Correo, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return "El correo no es válido.";
        return Primero(await EnCatalogo("Frente", e.Frente, "Frente"), await EnCatalogo("Tipo de persona", e.Tipo, "Tipo"));
    }
}

[Route("api/maestros/clientes")]
public class ClientesController : MaestroController<Cliente>
{
    public ClientesController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override object Clave(Cliente e) => e.IdCliente;
    protected override IQueryable<Cliente> Ordenar(IQueryable<Cliente> q) => q.OrderBy(x => x.IdCliente);

    protected override async Task<string?> ValidarAsync(Cliente e, bool esNuevo)
    {
        if (!Regex.IsMatch(e.IdCliente, @"^(CLI-[A-Z0-9]+|INTERNO)$")) return "El ID de cliente tiene el formato CLI-XXXX (o INTERNO).";
        if (string.IsNullOrWhiteSpace(e.Nombre)) return "La razón social es obligatoria.";
        if (e.VigenteDesde is not null && e.VigenteHasta is not null && e.VigenteHasta < e.VigenteDesde) return "La vigencia termina antes de empezar.";
        if (e.BolsaMensualHoras is < 0) return "La bolsa mensual no puede ser negativa.";
        return Primero(
            await EnCatalogo("Criticidad del cliente", e.Criticidad, "Criticidad", false),
            await EnCatalogo("Entorno AWS", e.EntornoAws, "Entorno AWS", false),
            await EnCatalogo("Ventana de servicio", e.VentanaServicio, "Ventana de servicio", false));
    }
}

[Route("api/maestros/servicios")]
public class ServiciosController : MaestroController<Servicio>
{
    public ServiciosController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerServicios; // el especialista los ve en su Hoja de Tareas
    protected override object Clave(Servicio e) => e.Nombre;
    protected override IQueryable<Servicio> Ordenar(IQueryable<Servicio> q) => q.OrderBy(x => x.Nombre);

    protected override async Task<string?> ValidarAsync(Servicio e, bool esNuevo)
    {
        if (string.IsNullOrWhiteSpace(e.Producto)) return "El producto es obligatorio.";
        if (!await Db.Clientes.AnyAsync(c => c.IdCliente == e.IdCliente)) return "El cliente no existe en el maestro de clientes.";
        return await EnCatalogo("Tipo de proyecto / servicio", e.Tipo, "Tipo");
    }
}

[Route("api/maestros/servidores")]
public class ServidoresController : MaestroController<Servidor>
{
    public ServidoresController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override object Clave(Servidor e) => e.IdServidor;
    protected override IQueryable<Servidor> Ordenar(IQueryable<Servidor> q) => q.OrderBy(x => x.IdServidor);

    protected override async Task<string?> ValidarAsync(Servidor e, bool esNuevo)
    {
        if (!await Db.Clientes.AnyAsync(c => c.IdCliente == e.IdCliente)) return "Cada servidor debe tener un cliente existente.";
        if (e.SlaUptimePct is <= 0 or > 100) return "El SLA de uptime va de 0 % a 100 % (por ejemplo 99,9).";
        return Primero(
            await EnCatalogo("Función del servidor", e.Funcion, "Función", false),
            await EnCatalogo("Entorno AWS", e.EntornoAws, "Entorno AWS", false));
    }
}

[Route("api/maestros/feriados")]
public class FeriadosController : MaestroController<Feriado>
{
    public FeriadosController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override object Clave(Feriado e) => e.Fecha;
    protected override object ConvertirClave(string id) => DateOnly.Parse(id, System.Globalization.CultureInfo.InvariantCulture);
    protected override IQueryable<Feriado> Ordenar(IQueryable<Feriado> q) => q.OrderBy(x => x.Fecha);

    protected override async Task<string?> ValidarAsync(Feriado e, bool esNuevo)
    {
        if (esNuevo && await Db.Feriados.AnyAsync(f => f.Fecha == e.Fecha)) return "Ese feriado ya está registrado.";
        return string.IsNullOrWhiteSpace(e.Descripcion) ? "La descripción es obligatoria." : null;
    }
}

// ======================================================================
// Matriz SLA (RF-MAE-04): edita el Coordinador, aprueba la Gerencia
// ======================================================================

[Route("api/maestros/sla")]
public class SlaController : MaestroController<CompromisoSla>
{
    private readonly Auditor _auditor;

    public SlaController(AppDbContext db, IAuthorizationService a, Auditor auditor) : base(db, a) => _auditor = auditor;
    protected override string PoliticaLectura => Politicas.LeerSla;
    protected override string PoliticaEscritura => Politicas.EditarSla;
    protected override object Clave(CompromisoSla e) => e.IdSla;
    protected override IQueryable<CompromisoSla> Ordenar(IQueryable<CompromisoSla> q) => q.OrderBy(x => x.IdSla);

    protected override async Task<string?> ValidarAsync(CompromisoSla e, bool esNuevo)
    {
        if (e.ValorHoras <= 0) return "El valor del compromiso debe ser mayor que cero.";
        if (e.IdCliente != "TODOS" && !await Db.Clientes.AnyAsync(c => c.IdCliente == e.IdCliente)) return "El cliente no existe (o use TODOS).";
        if (e.Estado == "Vigente" && e.Tipo == "Contractual" && SinClausula(e.ClausulaFuente))
            return "Un SLA contractual sin cláusula fuente no se puede activar.";
        if (e.Estado == "Vigente" && esNuevo) return "Un compromiso nuevo entra como Ejemplo; lo aprueba la Gerencia.";
        if (e.Estado is not ("Ejemplo" or "Vigente" or "Inactiva")) return "El estado es Ejemplo, Vigente o Inactiva.";
        return Primero(
            await EnCatalogo("Tipo de SLA", e.Tipo, "Tipo"),
            e.Prioridad == "Todas" ? null : await EnCatalogo("Prioridad", e.Prioridad, "Prioridad"), // "Todas": requerimientos
            await EnCatalogo("Compromiso SLA", e.Compromiso, "Compromiso"),
            e.TipoItem == "Todos" ? null : await EnCatalogo("Tipo de ticket", e.TipoItem, "Tipo de ítem", false));
    }

    /// <summary>La Gerencia aprueba el compromiso: pasa a Vigente y queda registrado quién lo validó.</summary>
    [HttpPost("{id}/aprobar")]
    [Authorize(Policy = Politicas.AprobarSla)]
    public async Task<IActionResult> Aprobar(string id)
    {
        var s = await Db.CompromisosSla.FindAsync(id);
        if (s is null) return NotFound(new ErrorDto("El compromiso no existe."));
        if (s.Tipo == "Contractual" && SinClausula(s.ClausulaFuente))
            return BadRequest(new ErrorDto("Un SLA contractual sin cláusula fuente no se puede activar."));
        s.Estado = "Vigente";
        s.ValidadoPor = User.Identity?.Name;
        Db.AccionAuditoria = "AprobarSla";
        await Db.SaveChangesAsync();
        return Ok(s);
    }

    private static bool SinClausula(string? c) =>
        string.IsNullOrWhiteSpace(c) || c.Contains("EJEMPLO", StringComparison.OrdinalIgnoreCase);
}

// ======================================================================
// Catálogos y parámetros (RF-MAE-07, RF-MAE-08)
// ======================================================================

[Route("api/catalogos")]
public class CatalogosController : MaestroController<ValorCatalogo>
{
    public CatalogosController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override string PoliticaEscritura => Politicas.EditarParametros;
    protected override object Clave(ValorCatalogo e) => e.Id;
    protected override object ConvertirClave(string id) => int.Parse(id);
    protected override IQueryable<ValorCatalogo> Ordenar(IQueryable<ValorCatalogo> q) => q.OrderBy(x => x.Catalogo).ThenBy(x => x.Orden);

    protected override async Task<string?> ValidarAsync(ValorCatalogo e, bool esNuevo)
    {
        if (string.IsNullOrWhiteSpace(e.Catalogo) || string.IsNullOrWhiteSpace(e.Valor)) return "Catálogo y valor son obligatorios.";
        if (await Db.Catalogos.AnyAsync(c => c.Catalogo == e.Catalogo && c.Valor == e.Valor && c.Id != e.Id))
            return "Ese valor ya existe en el catálogo.";
        if (e.Catalogo.StartsWith("Actividad administrativa") && !Regex.IsMatch(e.Valor, @"^ADM-\d{2,}$"))
            return "Los códigos administrativos tienen el formato ADM-01.";
        return null;
    }
}

[Route("api/parametros")]
public class ParametrosController : MaestroController<Parametro>
{
    public ParametrosController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override string PoliticaEscritura => Politicas.EditarParametros;
    protected override object Clave(Parametro e) => e.Clave;
    protected override IQueryable<Parametro> Ordenar(IQueryable<Parametro> q) => q.OrderBy(x => x.Nombre);

    protected override Task<string?> ValidarAsync(Parametro e, bool esNuevo)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string? error = e.Tipo switch
        {
            "Número" => decimal.TryParse(e.Valor, System.Globalization.NumberStyles.Number, inv, out _) ? null : "El valor debe ser un número (use punto decimal).",
            "Porcentaje" => decimal.TryParse(e.Valor, System.Globalization.NumberStyles.Number, inv, out var p) && p is >= 0 and <= 1 ? null : "El porcentaje va de 0 a 1 (0.9 = 90 %).",
            "Hora" => TimeOnly.TryParse(e.Valor, inv, out _) ? null : "La hora tiene el formato 09:00.",
            "Fecha" => DateOnly.TryParse(e.Valor, inv, out _) ? null : "La fecha tiene el formato 2026-11-16.",
            _ => null
        };
        if (e.Estado is not ("Ejemplo" or "Aprobado")) error ??= "El estado es Ejemplo o Aprobado.";
        return Task.FromResult(error);
    }
}

[Route("api/parametros/matriz-prioridad")]
public class MatrizPrioridadController : MaestroController<CeldaMatrizPrioridad>
{
    public MatrizPrioridadController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override string PoliticaEscritura => Politicas.EditarParametros;
    protected override object Clave(CeldaMatrizPrioridad e) => e.Id;
    protected override object ConvertirClave(string id) => int.Parse(id);

    protected override async Task<string?> ValidarAsync(CeldaMatrizPrioridad e, bool esNuevo) => Primero(
        await EnCatalogo("Impacto", e.Impacto, "Impacto"),
        await EnCatalogo("Urgencia", e.Urgencia, "Urgencia"),
        await EnCatalogo("Prioridad", e.Prioridad, "Prioridad"));
}

[Route("api/parametros/horas-por-estado")]
public class HorasPorEstadoController : MaestroController<HorasPorEstado>
{
    public HorasPorEstadoController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override string PoliticaEscritura => Politicas.EditarParametros;
    protected override object Clave(HorasPorEstado e) => e.Estado;
    protected override Task<string?> ValidarAsync(HorasPorEstado e, bool esNuevo) =>
        Task.FromResult(e.HorasMaximas is < 0 ? "Las horas no pueden ser negativas." : null);
}

[Route("api/parametros/plazos-remediacion")]
public class PlazosRemediacionController : MaestroController<PlazoRemediacion>
{
    public PlazosRemediacionController(AppDbContext db, IAuthorizationService a) : base(db, a) { }
    protected override string PoliticaLectura => Politicas.LeerParametros;
    protected override string PoliticaEscritura => Politicas.EditarParametros;
    protected override object Clave(PlazoRemediacion e) => e.Severidad;
    protected override Task<string?> ValidarAsync(PlazoRemediacion e, bool esNuevo) =>
        Task.FromResult(e.Dias <= 0 ? "El plazo debe ser mayor que cero días." : null);
}
