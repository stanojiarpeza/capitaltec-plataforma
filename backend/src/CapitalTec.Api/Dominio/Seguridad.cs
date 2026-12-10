using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace CapitalTec.Api.Dominio;

/// <summary>Usuario de la plataforma (RF-SEG-03, RF-SEG-04). Nunca se borra: se desactiva.</summary>
public class Usuario : IdentityUser
{
    [MaxLength(150)] public string NombreCompleto { get; set; } = "";
    [MaxLength(20)] public string? IdPersona { get; set; }
    /// <summary>Frentes que lidera (solo para el rol Líder de frente).</summary>
    public List<string> Frentes { get; set; } = new();
    public bool Activo { get; set; } = true;
    public DateTime CreadoEnUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Evento de auditoría (RF-SEG-07). La tabla tiene un trigger que impide modificarla o borrarla (RF-SEG-08).</summary>
public class EventoAuditoria
{
    [Key] public long Id { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(256)] public string? Usuario { get; set; }
    [MaxLength(300)] public string? Roles { get; set; }
    /// <summary>InicioSesion, InicioSesionFallido, Bloqueo, CierreSesion, Crear, Modificar, CambioRoles, Desactivar, Reactivar, RestablecerMfa, CargaInicial, Exportar…</summary>
    [Required, MaxLength(40)] public string Accion { get; set; } = "";
    [MaxLength(60)] public string? Entidad { get; set; }
    [MaxLength(200)] public string? EntidadId { get; set; }
    public string? ValoresAnteriores { get; set; }
    public string? ValoresNuevos { get; set; }
    [MaxLength(100)] public string? Origen { get; set; }
    [MaxLength(500)] public string? Detalle { get; set; }
}
