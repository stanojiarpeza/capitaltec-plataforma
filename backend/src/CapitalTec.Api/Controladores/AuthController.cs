using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CapitalTec.Api.Controladores;

public record ErrorDto(string Mensaje, string? Detalle = null);
public record LoginDto([Required] string Usuario, [Required] string Contrasena);
public record CodigoDto([Required] string Codigo);
public record CambiarContrasenaDto([Required] string Actual, [Required] string Nueva);

/// <summary>
/// Inicio de sesión en dos pasos (RF-SEG-02): contraseña y código de la aplicación autenticadora.
/// Sin segundo factor no se accede: quien no lo tiene configurado lo configura en su primer ingreso.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly UserManager<Usuario> _usuarios;
    private readonly SignInManager<Usuario> _sesion;
    private readonly Auditor _auditor;
    private readonly IConfiguration _config;

    public AuthController(UserManager<Usuario> usuarios, SignInManager<Usuario> sesion, Auditor auditor, IConfiguration config)
    {
        _usuarios = usuarios;
        _sesion = sesion;
        _auditor = auditor;
        _config = config;
    }

    /// <summary>Paso 1: usuario y contraseña.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        const string generico = "Usuario o contraseña incorrectos.";
        var u = await _usuarios.FindByNameAsync(dto.Usuario.Trim());
        if (u is null)
        {
            await _auditor.RegistrarAsync("InicioSesionFallido", "Usuario", dto.Usuario, "Usuario inexistente", usuario: dto.Usuario);
            return Unauthorized(new ErrorDto(generico));
        }
        if (!u.Activo)
        {
            await _auditor.RegistrarAsync("InicioSesionFallido", "Usuario", u.Id, "Usuario desactivado", usuario: u.UserName);
            return Unauthorized(new ErrorDto(generico));
        }
        if (await _usuarios.IsLockedOutAsync(u))
        {
            await _auditor.RegistrarAsync("InicioSesionFallido", "Usuario", u.Id, "Cuenta bloqueada", usuario: u.UserName);
            return StatusCode(423, new ErrorDto("La cuenta está bloqueada temporalmente por intentos fallidos. Intente más tarde."));
        }

        var r = await _sesion.CheckPasswordSignInAsync(u, dto.Contrasena, lockoutOnFailure: true);
        if (!r.Succeeded)
        {
            await _auditor.RegistrarAsync(r.IsLockedOut ? "Bloqueo" : "InicioSesionFallido", "Usuario", u.Id,
                r.IsLockedOut ? "Cuenta bloqueada por intentos fallidos" : "Contraseña incorrecta", usuario: u.UserName);
            return r.IsLockedOut
                ? StatusCode(423, new ErrorDto("La cuenta quedó bloqueada temporalmente por intentos fallidos."))
                : Unauthorized(new ErrorDto(generico));
        }

        // Contraseña correcta: se guarda una cookie temporal (5 min) que solo sirve para el segundo factor
        var temporal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Name, u.Id) }, IdentityConstants.TwoFactorUserIdScheme));
        await HttpContext.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, temporal);

        return Ok(new { mfaConfigurado = u.TwoFactorEnabled });
    }

    /// <summary>Primer ingreso: entrega la clave para registrar la cuenta en la aplicación autenticadora.</summary>
    [HttpPost("mfa/configurar")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfigurarMfa()
    {
        var u = await UsuarioEnSegundoPaso();
        if (u is null) return Unauthorized(new ErrorDto("La sesión de ingreso expiró. Vuelva a ingresar su contraseña."));
        if (u.TwoFactorEnabled) return BadRequest(new ErrorDto("El segundo factor ya está configurado."));

        var clave = await _usuarios.GetAuthenticatorKeyAsync(u);
        if (string.IsNullOrEmpty(clave))
        {
            await _usuarios.ResetAuthenticatorKeyAsync(u);
            clave = await _usuarios.GetAuthenticatorKeyAsync(u);
        }

        var emisor = _config["Seguridad:EmisorMfa"] ?? "CapitalTec";
        var uri = $"otpauth://totp/{Uri.EscapeDataString(emisor)}:{Uri.EscapeDataString(u.UserName!)}" +
                  $"?secret={clave}&issuer={Uri.EscapeDataString(emisor)}&digits=6";
        return Ok(new { clave = Agrupar(clave!), uri });
    }

    /// <summary>Paso 2: código de 6 dígitos. Si es correcto, se abre la sesión.</summary>
    [HttpPost("mfa/verificar")]
    [AllowAnonymous]
    public async Task<IActionResult> VerificarMfa(CodigoDto dto)
    {
        var u = await UsuarioEnSegundoPaso();
        if (u is null) return Unauthorized(new ErrorDto("La sesión de ingreso expiró. Vuelva a ingresar su contraseña."));
        if (await _usuarios.IsLockedOutAsync(u))
            return StatusCode(423, new ErrorDto("La cuenta está bloqueada temporalmente por intentos fallidos."));

        var codigo = dto.Codigo.Replace(" ", "").Replace("-", "");
        var ok = await _usuarios.VerifyTwoFactorTokenAsync(u, _usuarios.Options.Tokens.AuthenticatorTokenProvider, codigo);
        if (!ok)
        {
            await _usuarios.AccessFailedAsync(u);
            await _auditor.RegistrarAsync("InicioSesionFallido", "Usuario", u.Id, "Código del segundo factor incorrecto", usuario: u.UserName);
            return Unauthorized(new ErrorDto("El código no es válido. Revise la hora de su teléfono y vuelva a intentarlo."));
        }

        if (!u.TwoFactorEnabled)
        {
            await _usuarios.SetTwoFactorEnabledAsync(u, true);
            await _auditor.RegistrarAsync("ConfigurarMfa", "Usuario", u.Id, "Segundo factor configurado", usuario: u.UserName);
        }
        await _usuarios.ResetAccessFailedCountAsync(u);
        await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await _sesion.SignInAsync(u, isPersistent: false);
        await _auditor.RegistrarAsync("InicioSesion", "Usuario", u.Id, usuario: u.UserName);

        return Ok(await Perfil(u));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _auditor.RegistrarAsync("CierreSesion", "Usuario", User.Identity?.Name);
        await _sesion.SignOutAsync();
        return NoContent();
    }

    /// <summary>Datos del usuario con sesión abierta: nombre, roles y frentes.</summary>
    [HttpGet("yo")]
    [Authorize]
    public async Task<IActionResult> Yo()
    {
        var u = await _usuarios.GetUserAsync(User);
        if (u is null || !u.Activo) return Unauthorized();
        return Ok(await Perfil(u));
    }

    [HttpPost("cambiar-contrasena")]
    [Authorize]
    public async Task<IActionResult> CambiarContrasena(CambiarContrasenaDto dto)
    {
        var u = await _usuarios.GetUserAsync(User);
        if (u is null) return Unauthorized();
        var r = await _usuarios.ChangePasswordAsync(u, dto.Actual, dto.Nueva);
        if (!r.Succeeded)
            return BadRequest(new ErrorDto("No se pudo cambiar la contraseña.", Traducir(r)));
        await _auditor.RegistrarAsync("CambioContrasena", "Usuario", u.Id);
        await _sesion.RefreshSignInAsync(u);
        return NoContent();
    }

    // ------------------------------------------------------------------

    private async Task<Usuario?> UsuarioEnSegundoPaso()
    {
        var r = await HttpContext.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        var id = r.Principal?.FindFirstValue(ClaimTypes.Name);
        if (id is null) return null;
        var u = await _usuarios.FindByIdAsync(id);
        return u is { Activo: true } ? u : null;
    }

    private async Task<object> Perfil(Usuario u) => new
    {
        usuario = u.UserName,
        nombre = u.NombreCompleto,
        idPersona = u.IdPersona,
        roles = await _usuarios.GetRolesAsync(u),
        frentes = u.Frentes
    };

    private static string Agrupar(string clave)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < clave.Length; i++)
        {
            if (i > 0 && i % 4 == 0) sb.Append(' ');
            sb.Append(char.ToLowerInvariant(clave[i]));
        }
        return sb.ToString();
    }

    internal static string Traducir(IdentityResult r) => string.Join(" ", r.Errors.Select(e => e.Code switch
    {
        "PasswordTooShort" => "La contraseña debe tener al menos 10 caracteres.",
        "PasswordRequiresDigit" => "Debe incluir al menos un número.",
        "PasswordRequiresUpper" => "Debe incluir al menos una mayúscula.",
        "PasswordRequiresLower" => "Debe incluir al menos una minúscula.",
        "PasswordRequiresNonAlphanumeric" => "Debe incluir al menos un símbolo (por ejemplo # o !).",
        "PasswordMismatch" => "La contraseña actual no es correcta.",
        "DuplicateUserName" => "Ese nombre de usuario ya existe.",
        "InvalidUserName" => "El nombre de usuario solo admite letras, números y . _ - @",
        _ => e.Description
    }));
}
