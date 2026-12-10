using System.Security.Claims;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Seguridad;

/// <summary>
/// Qué datos ve y administra el usuario según la matriz de permisos (FSD, sección 7):
/// Administrador, Gerencia y Coordinador ven todo; el líder, su frente; el especialista, lo propio.
/// </summary>
public sealed class Alcance
{
    public string Usuario { get; private init; } = "";
    public string NombreCompleto { get; private init; } = "";
    public string? IdPersona { get; private init; }
    public HashSet<string> Frentes { get; private init; } = new();
    public HashSet<string> Roles { get; private init; } = new();

    public bool Es(params string[] roles) => roles.Any(Roles.Contains);
    public bool VeTodo => Es(Seguridad.Roles.Administrador, Seguridad.Roles.Gerencia, Seguridad.Roles.Coordinador);
    public bool EsLider => Es(Seguridad.Roles.LiderFrente);
    public bool EsEspecialista => Es(Seguridad.Roles.Especialista);

    public static async Task<Alcance> DeAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken ct = default)
    {
        var nombre = user.Identity?.Name ?? "";
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.UserName == nombre, ct);
        return new Alcance
        {
            Usuario = nombre,
            NombreCompleto = u?.NombreCompleto ?? nombre,
            IdPersona = u?.IdPersona,
            Frentes = (u?.Frentes ?? new List<string>()).ToHashSet(),
            Roles = user.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToHashSet()
        };
    }

    /// <summary>¿Puede ver los datos de esta persona? (Hoja de Tareas, tablero de Especialistas)</summary>
    public bool VePersona(Persona p) =>
        VeTodo || (EsLider && Frentes.Contains(p.Frente)) || (IdPersona is not null && p.IdPersona == IdPersona);

    /// <summary>¿Puede ver esta asignación? El líder ve las de su frente y las de los especialistas de su frente.</summary>
    public bool VeAsignacion(Asignacion a, Persona? p) =>
        VeTodo || (EsLider && (Frentes.Contains(a.Frente) || (p is not null && Frentes.Contains(p.Frente)))) ||
        (IdPersona is not null && a.IdPersona == IdPersona);

    /// <summary>Cuadro de asignación: C, M solo el líder de frente, sobre su frente (FSD, sección 7).</summary>
    public bool AdministraAsignacion(string frente) => EsLider && Frentes.Contains(frente);

    /// <summary>Hoja de Tareas: corrección autorizada (A) por el coordinador o por el líder del frente de la persona.</summary>
    public bool CorrigeHojaDe(Persona p) => Es(Seguridad.Roles.Coordinador) || (EsLider && Frentes.Contains(p.Frente));
}
