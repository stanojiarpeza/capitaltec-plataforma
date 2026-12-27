using System.Security.Cryptography;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>Tokens personales para conectar Claude Desktop (MCP). Cada usuario gestiona solo los suyos.</summary>
[ApiController]
[Route("api/mcp-tokens")]
[Authorize]
public class TokensMcpController : ControllerBase
{
    private const int MaximoActivos = 3;
    private const int DiasVigencia = 90;
    private readonly AppDbContext _db;

    public TokensMcpController(AppDbContext db) => _db = db;

    private string Yo => User.Identity!.Name!;

    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        var ahora = DateTime.UtcNow;
        var lista = await _db.TokensMcp.AsNoTracking()
            .Where(t => t.Usuario == Yo && !t.Revocado && t.ExpiraEnUtc > ahora)
            .OrderByDescending(t => t.CreadoEnUtc)
            .Select(t => new { t.Id, t.Prefijo, t.CreadoEnUtc, t.ExpiraEnUtc, t.UltimoUsoUtc })
            .ToListAsync(ct);
        return Ok(lista);
    }

    /// <summary>Genera un token nuevo. Se devuelve una sola vez: solo se guarda su hash.</summary>
    [HttpPost]
    public async Task<IActionResult> Crear(CancellationToken ct)
    {
        var ahora = DateTime.UtcNow;
        var activos = await _db.TokensMcp.CountAsync(t => t.Usuario == Yo && !t.Revocado && t.ExpiraEnUtc > ahora, ct);
        if (activos >= MaximoActivos)
            return BadRequest(new ErrorDto($"Ya tienes {MaximoActivos} tokens activos. Revoca uno antes de generar otro."));

        var token = "ctk_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var t = new TokenMcp
        {
            Usuario = Yo,
            Hash = McpController.HashDe(token),
            Prefijo = token[..12],
            ExpiraEnUtc = ahora.AddDays(DiasVigencia),
        };
        _db.TokensMcp.Add(t);
        await _db.SaveChangesAsync(ct);
        return Ok(new { token, t.Id, t.Prefijo, t.ExpiraEnUtc });
    }

    [HttpPost("{id:long}/revocar")]
    public async Task<IActionResult> Revocar(long id, CancellationToken ct)
    {
        var t = await _db.TokensMcp.FirstOrDefaultAsync(x => x.Id == id && x.Usuario == Yo, ct);
        if (t is null) return NotFound(new ErrorDto("Token no encontrado."));
        t.Revocado = true;
        await _db.SaveChangesAsync(ct);
        return Ok(new { mensaje = "Token revocado: Claude ya no podrá usarlo." });
    }
}
