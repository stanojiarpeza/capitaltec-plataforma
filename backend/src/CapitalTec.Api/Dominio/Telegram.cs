using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapitalTec.Api.Dominio;

/// <summary>Cuenta de Telegram vinculada a un usuario de la plataforma (bot de registro de horas).</summary>
public class VinculoTelegram : IAuditable
{
    /// <summary>Id numérico del usuario de Telegram (no cambia aunque cambie su nombre o @usuario).</summary>
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)] public long TelegramUserId { get; set; }
    [Required, MaxLength(256)] public string Usuario { get; set; } = "";
    [Required, MaxLength(20)] public string IdPersona { get; set; } = "";
    [MaxLength(150)] public string? NombreTelegram { get; set; }
    public DateTime VinculadoEnUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Código de un solo uso, válido 10 minutos, que se genera en Mi cuenta para vincular Telegram.</summary>
public class CodigoTelegram
{
    [Key, MaxLength(10)] public string Codigo { get; set; } = "";
    [Required, MaxLength(256)] public string Usuario { get; set; } = "";
    public DateTime ExpiraEnUtc { get; set; }
}
