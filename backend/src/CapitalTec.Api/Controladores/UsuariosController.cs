using System.ComponentModel.DataAnnotations;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record UsuarioDto(string Id, string Usuario, string NombreCompleto, string? Correo, string? IdPersona,
    IList<string> Roles, List<string> Frentes, bool Activo, bool MfaConfigurado, bool Bloqueado);

public class CrearUsuarioDto
{
    [Required, MaxLength(60)] public string Usuario { get; set; } = "";
    [Required, MaxLength(150)] public string NombreCompleto { get; set; } = "";
    [EmailAddress, MaxLength(200)] public string? Correo { get; set; }
    [MaxLength(20)] public string? IdPersona { get; set; }
    [Required] public string ContrasenaTemporal { get; set; } = "";
    public List<string> Roles { get; set; } = new();
    public List<string> Frentes { get; set; } = new();
}

public class ActualizarUsuarioDto
{
    [Required, MaxLength(150)] public string NombreCompleto { get; set; } = "";
    [EmailAddress, MaxLength(200)] public string? Correo { get; set; }
    [MaxLength(20)] public string? IdPersona { get; set; }
    public List<string> Roles { get; set; } = new();
    public List<string> Frentes { get; set; } = new();
}

public record ContrasenaDto([Required] string ContrasenaTemporal);

/// <summary>P-03 · Usuarios y roles (RF-SEG-03, RF-SEG-04). Los usuarios no se borran: se desactivan.</summary>
[ApiController]
[Route("api/usuarios")]
[Authorize]
public class UsuariosController : ControllerBase
{
    private readonly UserManager<Usuario> _usuarios;
    private readonly AppDbContext _db;
    private readonly Auditor _auditor;

    public UsuariosController(UserManager<Usuario> usuarios, AppDbContext db, Auditor auditor)
    {
        _usuarios = usuarios;
        _db = db;
        _auditor = auditor;
    }

    [HttpGet]
    [Authorize(Policy = Politicas.VerUsuarios)]
    public async Task<List<UsuarioDto>> Listar()
    {
        var lista = await _usuarios.Users.OrderBy(u => u.UserName).ToListAsync();
        var res = new List<UsuarioDto>();
        foreach (var u in lista) res.Add(await ADto(u));
        return res;
    }

    [HttpPost]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public async Task<IActionResult> Crear(CrearUsuarioDto dto)
    {
        var error = await Validar(dto.Roles, dto.Frentes, dto.IdPersona);
        if (error is not null) return BadRequest(new ErrorDto(error));

        var u = new Usuario
        {
            UserName = dto.Usuario.Trim(),
            NombreCompleto = dto.NombreCompleto.Trim(),
            Email = dto.Correo,
            IdPersona = string.IsNullOrWhiteSpace(dto.IdPersona) ? null : dto.IdPersona,
            Frentes = dto.Roles.Contains(Roles.LiderFrente) ? dto.Frentes : new()
        };
        var r = await _usuarios.CreateAsync(u, dto.ContrasenaTemporal);
        if (!r.Succeeded) return BadRequest(new ErrorDto("No se pudo crear el usuario.", AuthController.Traducir(r)));
        await _usuarios.AddToRolesAsync(u, dto.Roles);

        await _auditor.RegistrarAsync("Crear", "Usuario", u.Id, nuevos: new { u.UserName, u.NombreCompleto, dto.Roles, u.Frentes, u.IdPersona });
        return Ok(await ADto(u));
    }

    [HttpPut("{id}")]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public async Task<IActionResult> Actualizar(string id, ActualizarUsuarioDto dto)
    {
        var u = await _usuarios.FindByIdAsync(id);
        if (u is null) return NotFound(new ErrorDto("El usuario no existe."));
        var error = await Validar(dto.Roles, dto.Frentes, dto.IdPersona);
        if (error is not null) return BadRequest(new ErrorDto(error));

        var rolesAntes = await _usuarios.GetRolesAsync(u);
        var antes = new { u.NombreCompleto, u.Email, u.IdPersona, Roles = rolesAntes, Frentes = u.Frentes.ToList() };

        if (u.UserName == User.Identity?.Name && rolesAntes.Contains(Roles.Administrador) && !dto.Roles.Contains(Roles.Administrador))
            return BadRequest(new ErrorDto("No puede quitarse a sí mismo el rol de Administrador."));

        u.NombreCompleto = dto.NombreCompleto.Trim();
        u.Email = dto.Correo;
        u.IdPersona = string.IsNullOrWhiteSpace(dto.IdPersona) ? null : dto.IdPersona;
        u.Frentes = dto.Roles.Contains(Roles.LiderFrente) ? dto.Frentes : new();
        await _usuarios.UpdateAsync(u);

        var quitar = rolesAntes.Except(dto.Roles).ToList();
        var agregar = dto.Roles.Except(rolesAntes).ToList();
        if (quitar.Count > 0) await _usuarios.RemoveFromRolesAsync(u, quitar);
        if (agregar.Count > 0) await _usuarios.AddToRolesAsync(u, agregar);
        if (quitar.Count > 0 || agregar.Count > 0) await _usuarios.UpdateSecurityStampAsync(u);

        var despues = new { u.NombreCompleto, u.Email, u.IdPersona, dto.Roles, u.Frentes };
        await _auditor.RegistrarAsync(quitar.Count > 0 || agregar.Count > 0 ? "CambioRoles" : "Modificar", "Usuario", u.Id, anteriores: antes, nuevos: despues);
        return Ok(await ADto(u));
    }

    [HttpPost("{id}/desactivar")]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public Task<IActionResult> Desactivar(string id) => CambiarActivo(id, false);

    [HttpPost("{id}/reactivar")]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public Task<IActionResult> Reactivar(string id) => CambiarActivo(id, true);

    /// <summary>Si el usuario perdió su teléfono: deberá configurar el segundo factor en su próximo ingreso.</summary>
    [HttpPost("{id}/restablecer-mfa")]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public async Task<IActionResult> RestablecerMfa(string id)
    {
        var u = await _usuarios.FindByIdAsync(id);
        if (u is null) return NotFound(new ErrorDto("El usuario no existe."));
        await _usuarios.SetTwoFactorEnabledAsync(u, false);
        await _usuarios.ResetAuthenticatorKeyAsync(u);
        await _usuarios.UpdateSecurityStampAsync(u);
        await _auditor.RegistrarAsync("RestablecerMfa", "Usuario", u.Id);
        return Ok(await ADto(u));
    }

    [HttpPost("{id}/restablecer-contrasena")]
    [Authorize(Policy = Politicas.AdministrarUsuarios)]
    public async Task<IActionResult> RestablecerContrasena(string id, ContrasenaDto dto)
    {
        var u = await _usuarios.FindByIdAsync(id);
        if (u is null) return NotFound(new ErrorDto("El usuario no existe."));
        var token = await _usuarios.GeneratePasswordResetTokenAsync(u);
        var r = await _usuarios.ResetPasswordAsync(u, token, dto.ContrasenaTemporal);
        if (!r.Succeeded) return BadRequest(new ErrorDto("No se pudo restablecer la contraseña.", AuthController.Traducir(r)));
        await _usuarios.SetLockoutEndDateAsync(u, null);
        await _usuarios.ResetAccessFailedCountAsync(u);
        await _auditor.RegistrarAsync("RestablecerContrasena", "Usuario", u.Id);
        return Ok(await ADto(u));
    }

    // ------------------------------------------------------------------

    private async Task<IActionResult> CambiarActivo(string id, bool activo)
    {
        var u = await _usuarios.FindByIdAsync(id);
        if (u is null) return NotFound(new ErrorDto("El usuario no existe."));
        if (!activo && u.UserName == User.Identity?.Name)
            return BadRequest(new ErrorDto("No puede desactivar su propio usuario."));
        u.Activo = activo;
        await _usuarios.UpdateAsync(u);
        await _usuarios.UpdateSecurityStampAsync(u); // cierra sus sesiones abiertas
        await _auditor.RegistrarAsync(activo ? "Reactivar" : "Desactivar", "Usuario", u.Id);
        return Ok(await ADto(u));
    }

    private async Task<string?> Validar(List<string> roles, List<string> frentes, string? idPersona)
    {
        if (roles.Count == 0) return "Asigne al menos un rol.";
        var invalidos = roles.Except(Roles.Todos).ToList();
        if (invalidos.Count > 0) return "Rol desconocido: " + string.Join(", ", invalidos);
        if (roles.Contains(Roles.LiderFrente) && frentes.Count == 0) return "Un líder de frente debe tener al menos un frente.";
        var frentesValidos = await _db.Catalogos.Where(c => c.Catalogo == "Frente").Select(c => c.Valor).ToListAsync();
        if (frentesValidos.Count > 0 && frentes.Except(frentesValidos).Any()) return "Hay un frente que no está en el catálogo.";
        if (!string.IsNullOrWhiteSpace(idPersona) && !await _db.Personas.AnyAsync(p => p.IdPersona == idPersona))
            return "La persona vinculada no existe en el maestro de personas.";
        return null;
    }

    private async Task<UsuarioDto> ADto(Usuario u) => new(
        u.Id, u.UserName!, u.NombreCompleto, u.Email, u.IdPersona, await _usuarios.GetRolesAsync(u), u.Frentes, u.Activo,
        u.TwoFactorEnabled, u.LockoutEnd.HasValue && u.LockoutEnd > DateTimeOffset.UtcNow);
}
