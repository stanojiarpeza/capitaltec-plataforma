using System.Text.Json;
using CapitalTec.Api.Dominio;

namespace CapitalTec.Api.Datos;

/// <summary>Registra eventos de auditoría que no son cambios de maestros: sesiones, roles, cargas, exportaciones.</summary>
public class Auditor
{
    private readonly AppDbContext _db;

    public Auditor(AppDbContext db) => _db = db;

    public async Task RegistrarAsync(string accion, string? entidad = null, string? entidadId = null,
        string? detalle = null, object? anteriores = null, object? nuevos = null, string? usuario = null)
    {
        var (u, roles, origen) = _db.QuienYDesdeDonde();
        _db.Auditoria.Add(new EventoAuditoria
        {
            Usuario = usuario ?? u,
            Roles = roles,
            Origen = origen,
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId,
            Detalle = detalle?.Length > 500 ? detalle[..500] : detalle,
            ValoresAnteriores = anteriores is null ? null : JsonSerializer.Serialize(anteriores),
            ValoresNuevos = nuevos is null ? null : JsonSerializer.Serialize(nuevos)
        });
        await _db.SaveChangesAsync();
    }
}
