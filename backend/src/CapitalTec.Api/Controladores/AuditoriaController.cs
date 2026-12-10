using CapitalTec.Api.Datos;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>P-03 · Consulta de la auditoría con filtros (RF-SEG-08). Solo lectura: no hay operación de edición.</summary>
[ApiController]
[Route("api/auditoria")]
[Authorize(Policy = Politicas.VerAuditoria)]
public class AuditoriaController : ControllerBase
{
    private readonly AppDbContext _db;

    public AuditoriaController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Consultar(
        [FromQuery] DateTimeOffset? desde, [FromQuery] DateTimeOffset? hasta,
        [FromQuery] string? usuario, [FromQuery] string? accion, [FromQuery] string? entidad,
        [FromQuery] int pagina = 1, [FromQuery] int tamano = 50)
    {
        tamano = Math.Clamp(tamano, 10, 200);
        pagina = Math.Max(1, pagina);

        var q = _db.Auditoria.AsNoTracking();
        if (desde is not null) q = q.Where(e => e.FechaUtc >= desde.Value.UtcDateTime);
        if (hasta is not null) q = q.Where(e => e.FechaUtc < hasta.Value.UtcDateTime);
        if (!string.IsNullOrWhiteSpace(usuario)) q = q.Where(e => e.Usuario != null && EF.Functions.ILike(e.Usuario, $"%{usuario}%"));
        if (!string.IsNullOrWhiteSpace(accion)) q = q.Where(e => e.Accion == accion);
        if (!string.IsNullOrWhiteSpace(entidad)) q = q.Where(e => e.Entidad == entidad);

        var total = await q.CountAsync();
        var filas = await q.OrderByDescending(e => e.Id).Skip((pagina - 1) * tamano).Take(tamano).ToListAsync();
        return Ok(new { total, pagina, tamano, filas });
    }

    /// <summary>Valores para los filtros.</summary>
    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones() => Ok(new
    {
        acciones = await _db.Auditoria.Select(e => e.Accion).Distinct().OrderBy(a => a).ToListAsync(),
        entidades = await _db.Auditoria.Where(e => e.Entidad != null).Select(e => e.Entidad!).Distinct().OrderBy(a => a).ToListAsync()
    });
}
