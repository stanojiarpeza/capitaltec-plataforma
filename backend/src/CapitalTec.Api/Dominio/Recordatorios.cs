using System.ComponentModel.DataAnnotations;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// Correo de recordatorio enviado a un especialista que no registró horas en un día hábil.
/// Uno por persona y día: evita enviar dos veces si el servicio se reinicia.
/// </summary>
public class RecordatorioHoras
{
    [Key] public long Id { get; set; }
    /// <summary>Día hábil sin registro al que se refiere el correo.</summary>
    public DateOnly Fecha { get; set; }
    [Required, MaxLength(20)] public string IdPersona { get; set; } = "";
    [MaxLength(200)] public string? Para { get; set; }
    [MaxLength(1000)] public string? Copia { get; set; }
    public bool Enviado { get; set; }
    public int Intentos { get; set; }
    [MaxLength(500)] public string? Error { get; set; }
    public DateTime UltimoIntentoUtc { get; set; } = DateTime.UtcNow;
}
