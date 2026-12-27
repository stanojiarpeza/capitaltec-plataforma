using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>Resultado de validar un registro de horas antes de guardarlo.</summary>
public sealed record ValidacionHoras(string? Error, string? Titulo, List<string> Proyectos);

/// <summary>
/// Registro de horas fuera de la pantalla de Hoja de Tareas (asistente de IA por MCP).
/// Aplica las mismas reglas: horas válidas, mes no cerrado, sin días futuros, código existente
/// y proyecto (producto – cliente) de la asignación o de los servicios activos del cliente.
/// </summary>
public class ServicioRegistroHoras
{
    private static readonly CultureInfo Pe = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    private readonly ServicioCortes _cortes;
    private readonly UserManager<Usuario> _usuarios;

    public ServicioRegistroHoras(AppDbContext db, ServicioCortes cortes, UserManager<Usuario> usuarios)
    {
        _db = db;
        _cortes = cortes;
        _usuarios = usuarios;
    }

    /// <summary>La persona del maestro con la que registra este usuario, o el motivo por el que no puede.</summary>
    public async Task<(Persona? persona, string? problema)> PersonaQueRegistraAsync(Usuario u, CancellationToken ct)
    {
        if (!await _usuarios.IsInRoleAsync(u, Roles.Especialista))
            return (null, "Tu usuario no tiene el rol Especialista: solo los especialistas registran Hoja de Tareas.");
        var persona = u.IdPersona is null ? null : await _db.Personas.AsNoTracking().FirstOrDefaultAsync(x => x.IdPersona == u.IdPersona, ct);
        if (persona is null || !persona.Activo) return (null, "Tu usuario no está vinculado a una persona activa del maestro.");
        if (!persona.RegistraHojaTareas) return (null, $"{persona.Nombre} no registra Hoja de Tareas según el maestro de personas.");
        return (persona, null);
    }

    public async Task<ValidacionHoras> ValidarAsync(Persona persona, DateOnly fecha, decimal horas, string codigo, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        var cfg = await Config.CargarAsync(_db, ct);
        string? error = null;
        if (fecha > hoy) error = "No se registran horas de días futuros.";
        else if (fecha < hoy.AddYears(-1)) error = "La fecha es de hace más de un año.";
        else if (await _cortes.MesCerradoAsync(fecha, ct))
            error = $"El mes de {fecha.ToString("MMMM yyyy", Pe)} está cerrado por el corte mensual. Una corrección la autoriza el líder en la plataforma.";
        else if (!cfg.HorasValidas(horas))
            error = $"Las horas deben ser de {cfg.MinimoRegistro.ToString("0.00", Pe)} como mínimo y en tramos de {cfg.Incremento.ToString("0.00", Pe)}.";
        else if (horas > 24) error = "Un registro no puede superar 24 horas.";
        if (error is not null) return new(error, null, []);

        codigo = codigo.Trim().ToUpperInvariant();
        string? titulo = null, idCliente = null;
        var tipo = Reglas.TipoRegistro(codigo);
        if (tipo == "Actividad administrativa")
        {
            titulo = await _db.Catalogos.AsNoTracking()
                .Where(c => c.Catalogo == "Actividad administrativa (ADM-)" && c.Valor == codigo && c.Activo)
                .Select(c => c.Descripcion ?? c.Valor).FirstOrDefaultAsync(ct);
            if (titulo is null) return new($"El código {codigo} no existe en el catálogo de actividades administrativas.", null, []);
            idCliente = "INTERNO";
        }
        else if (tipo is "Sin código (usar ADM-)" or "Otro código")
            return new("El código debe empezar con ACT-, RQ-, TCK-, ITM- o ADM-. Usa la herramienta buscar_codigo para encontrarlo.", null, []);
        else
        {
            var trabajo = await _db.Trabajos.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
            if (trabajo is null) return new($"El código {codigo} no existe en el registro de trabajos. Usa buscar_codigo.", null, []);
            titulo = trabajo.Titulo;
            idCliente = trabajo.IdCliente;
        }

        var activos = await _db.Servicios.AsNoTracking().Where(s => s.Activo).ToListAsync(ct);
        var asignado = await _db.Asignaciones.AsNoTracking()
            .Where(a => a.IdPersona == persona.IdPersona && a.CodigoTrabajo.ToUpper() == codigo &&
                        a.Estado != "Terminado" && a.Estado != "Cancelado")
            .Select(a => a.Proyecto).FirstOrDefaultAsync(ct);
        var proyectos = asignado is not null && activos.Any(s => s.Nombre == asignado)
            ? new List<string> { asignado }
            : activos.Where(s => idCliente is not null && s.IdCliente == idCliente).Select(s => s.Nombre).OrderBy(x => x).ToList();
        if (proyectos.Count == 0)
            return new($"No hay un proyecto (producto – cliente) activo para {codigo}. Regístralo desde la plataforma.", titulo, []);
        return new(null, titulo, proyectos);
    }

    public async Task<(RegistroTarea registro, decimal totalDia, decimal jornada)> GuardarAsync(
        string usuario, Persona persona, DateOnly fecha, decimal horas, string codigo, string proyecto, string detalle,
        string fuente, CancellationToken ct)
    {
        _db.UsuarioExterno = usuario;
        _db.OrigenExterno = fuente;
        var r = new RegistroTarea
        {
            Fecha = fecha,
            IdPersona = persona.IdPersona,
            Proyecto = proyecto,
            CodigoTrabajo = codigo.Trim().ToUpperInvariant(),
            Detalle = detalle.Length > 400 ? detalle[..400] : detalle,
            Horas = horas,
            Fuente = fuente,
            CreadoPor = usuario
        };
        _db.HojaTareas.Add(r);
        await _db.SaveChangesAsync(ct);
        var total = await _db.HojaTareas.Where(x => x.IdPersona == persona.IdPersona && x.Fecha == fecha && !x.Anulado).SumAsync(x => x.Horas, ct);
        return (r, total, (await Config.CargarAsync(_db, ct)).Jornada);
    }
}
