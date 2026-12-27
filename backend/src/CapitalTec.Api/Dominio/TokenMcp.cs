using System.ComponentModel.DataAnnotations;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// Token personal para conectar un asistente de IA (Claude Desktop, por MCP) con la plataforma.
/// Solo se guarda el hash SHA-256: el token se muestra una única vez al generarlo.
/// Actúa con los permisos del usuario dueño y se puede revocar desde Mi cuenta.
/// </summary>
public class TokenMcp : IAuditable
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(256)] public string Usuario { get; set; } = "";
    [Required, MaxLength(64)] public string Hash { get; set; } = "";
    /// <summary>Primeros caracteres, para reconocerlo en la lista sin mostrar el token.</summary>
    [Required, MaxLength(16)] public string Prefijo { get; set; } = "";
    public DateTime CreadoEnUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiraEnUtc { get; set; }
    public DateTime? UltimoUsoUtc { get; set; }
    public bool Revocado { get; set; }
}
