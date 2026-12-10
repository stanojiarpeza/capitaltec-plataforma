using System.ComponentModel.DataAnnotations;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// MOD-05 · Ticket o requerimiento de mesa de ayuda (RF-TCK-01 a 12). El ID TCK-00000 lo genera el sistema y no se reutiliza (RN-01).
/// Las fechas y horas se guardan en UTC y se muestran en hora de Lima.
/// </summary>
public class Ticket : IAuditable
{
    [Key, MaxLength(20)] public string IdTicket { get; set; } = "";

    // Registro (RF-TCK-02)
    public DateTime FechaRecepcionUtc { get; set; }
    /// <summary>Fecha de registro: automática, no editable (RF-TCK-07).</summary>
    public DateTime FechaRegistroUtc { get; set; } = DateTime.UtcNow;
    [Required, MaxLength(30)] public string Canal { get; set; } = "";
    [Required, MaxLength(150)] public string RegistradoPor { get; set; } = "";
    [Required, MaxLength(30)] public string IdCliente { get; set; } = "";
    [Required, MaxLength(150)] public string Solicitante { get; set; } = "";
    [Required, MaxLength(1000)] public string Descripcion { get; set; } = "";
    [MaxLength(1000)] public string? EvidenciaInicial { get; set; }
    [MaxLength(150)] public string? Servicio { get; set; }
    [MaxLength(60)] public string? Origen { get; set; }

    // Calificación (RF-TCK-03, RF-SLA-01)
    [MaxLength(40)] public string? TipoTicket { get; set; }
    [MaxLength(100)] public string? Categoria { get; set; }
    [MaxLength(20)] public string? Impacto { get; set; }
    [MaxLength(20)] public string? Urgencia { get; set; }
    /// <summary>Calculada con la matriz impacto × urgencia; no se digita (RN-03).</summary>
    [MaxLength(20)] public string? Prioridad { get; set; }
    [MaxLength(150)] public string? CalificadoPor { get; set; }
    public DateTime? FechaCalificacionUtc { get; set; }
    /// <summary>Compromiso SLA de atención aplicado (contractual si existe; si no, interno).</summary>
    [MaxLength(30)] public string? IdSla { get; set; }
    [MaxLength(30)] public string? IdSlaInterno { get; set; }
    /// <summary>Fecha objetivo del SLA de atención: calculada, no editable (RN-04).</summary>
    public DateTime? FechaObjetivoSlaUtc { get; set; }

    // Derivación y asignación (RF-TCK-04, 05)
    [MaxLength(60)] public string? Frente { get; set; }
    public DateTime? FechaDerivacionUtc { get; set; }
    [MaxLength(150)] public string? DerivadoPor { get; set; }
    /// <summary>Ejecutor principal (persona del maestro).</summary>
    [MaxLength(20)] public string? IdEjecutor { get; set; }
    [MaxLength(150)] public string? DuenoSeguimiento { get; set; }
    public DateTime? FechaAsignacionUtc { get; set; }

    // Fechas canónicas (RF-TCK-07)
    public DateTime? FechaAcuseUtc { get; set; }
    public DateTime? FechaInicioAtencionUtc { get; set; }
    public DateTime? FechaAtencionUtc { get; set; }
    public DateTime? FechaCierreUtc { get; set; }

    // Ciclo de vida (RF-TCK-06)
    [Required, MaxLength(40)] public string Estado { get; set; } = "Registrado";
    public DateTime FechaUltimoCambioEstadoUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(40)] public string? Bloqueo { get; set; } = "Ninguno";
    [MaxLength(100)] public string? CodigoResolucion { get; set; }
    [MaxLength(1000)] public string? EvidenciaResolucion { get; set; }
    [MaxLength(150)] public string? ValidadoPor { get; set; }
    [MaxLength(300)] public string? MotivoCancelacion { get; set; }
    [MaxLength(150)] public string? AutorizadoCancelacionPor { get; set; }
    public int Reaperturas { get; set; }

    // Seguridad (RF-TCK-11)
    public bool PosibleIncidenteSeguridad { get; set; }
    [MaxLength(30)] public string? IdHallazgo { get; set; }

    // Compromiso no contractual (RF-SLA-06)
    public DateTime? FechaComprometidaOriginalUtc { get; set; }
    public DateTime? FechaComprometidaVigenteUtc { get; set; }
    public int Reprogramaciones { get; set; }
    [MaxLength(60)] public string? MotivoUltimaReprogramacion { get; set; }
    public bool? ComunicadoAlCliente { get; set; }

    [MaxLength(500)] public string? ProximoPaso { get; set; }
    /// <summary>Plataforma o Plantilla v3.1.</summary>
    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
}

/// <summary>Pausa del reloj SLA (RF-TCK-08, RN-05). Solo se descuentan las permitidas y con motivo.</summary>
public class PausaTicket : IAuditable
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(20)] public string IdTicket { get; set; } = "";
    public DateTime InicioUtc { get; set; }
    public DateTime? FinUtc { get; set; }
    /// <summary>Horas registradas directamente (migración de la plantilla, que guarda solo horas).</summary>
    public decimal? HorasRegistradas { get; set; }
    [MaxLength(80)] public string? Motivo { get; set; }
    [MaxLength(300)] public string? Comentario { get; set; }
    public bool Permitida { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
}

/// <summary>Historial del ticket: cambios de estado, derivaciones y compromisos. Solo inserción.</summary>
public class EventoTicket
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(20)] public string IdTicket { get; set; } = "";
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Estado, Derivación, Asignación, Compromiso, Reapertura, Pausa, Seguridad, Vínculo.</summary>
    [Required, MaxLength(30)] public string Tipo { get; set; } = "Estado";
    [MaxLength(200)] public string? Antes { get; set; }
    [MaxLength(200)] public string? Despues { get; set; }
    [MaxLength(500)] public string? Detalle { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
}

/// <summary>Vínculo entre ítems (RF-TCK-12): ticket ↔ problema, cambio, requerimiento, proyecto, actividad, acuerdo.</summary>
public class VinculoTicket
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(20)] public string IdTicket { get; set; } = "";
    [Required, MaxLength(40)] public string TipoItem { get; set; } = "";
    [Required, MaxLength(40)] public string IdItem { get; set; } = "";
    [MaxLength(300)] public string? Nota { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}
