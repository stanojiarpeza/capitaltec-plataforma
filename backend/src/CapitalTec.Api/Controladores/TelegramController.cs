using System.Security.Cryptography;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>Vinculación de la cuenta de Telegram del usuario con el bot de registro de horas (Mi cuenta).</summary>
[ApiController]
[Route("api/telegram")]
[Authorize]
public class TelegramController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _cfg;

    public TelegramController(AppDbContext db, IConfiguration cfg)
    {
        _db = db;
        _cfg = cfg;
    }

    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        var u = await BuscarUsuario(ct);
        if (u is null) return Unauthorized();
        var v = await _db.VinculosTelegram.AsNoTracking().FirstOrDefaultAsync(x => x.Usuario == u.UserName, ct);
        return Ok(new
        {
            activo = !string.IsNullOrWhiteSpace(_cfg["Telegram:Token"]),
            bot = _cfg["Telegram:Usuario"],
            puedeVincular = u.IdPersona is not null,
            vinculado = v is not null,
            nombreTelegram = v?.NombreTelegram,
            vinculadoEnUtc = v?.VinculadoEnUtc
        });
    }

    /// <summary>Genera un código de 6 dígitos, de un solo uso y válido 10 minutos.</summary>
    [HttpPost("codigo")]
    public async Task<IActionResult> Codigo(CancellationToken ct)
    {
        var u = await BuscarUsuario(ct);
        if (u is null) return Unauthorized();
        if (u.IdPersona is null)
            return BadRequest(new ErrorDto("Su usuario no está vinculado a una persona del maestro. Pida al administrador que lo vincule."));

        var ahora = DateTime.UtcNow;
        var viejos = await _db.CodigosTelegram.Where(c => c.Usuario == u.UserName || c.ExpiraEnUtc < ahora).ToListAsync(ct);
        _db.CodigosTelegram.RemoveRange(viejos);
        await _db.SaveChangesAsync(ct);

        string codigo;
        do codigo = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        while (await _db.CodigosTelegram.AnyAsync(c => c.Codigo == codigo, ct));

        var expira = ahora.AddMinutes(10);
        _db.CodigosTelegram.Add(new CodigoTelegram { Codigo = codigo, Usuario = u.UserName!, ExpiraEnUtc = expira });
        await _db.SaveChangesAsync(ct);
        return Ok(new { codigo, expiraEnUtc = expira });
    }

    [HttpPost("desvincular")]
    public async Task<IActionResult> Desvincular(CancellationToken ct)
    {
        var u = await BuscarUsuario(ct);
        if (u is null) return Unauthorized();
        var v = await _db.VinculosTelegram.Where(x => x.Usuario == u.UserName).ToListAsync(ct);
        _db.VinculosTelegram.RemoveRange(v);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<Usuario?> BuscarUsuario(CancellationToken ct)
    {
        var nombre = User.Identity?.Name ?? "";
        return _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.UserName == nombre && x.Activo, ct);
    }
}
