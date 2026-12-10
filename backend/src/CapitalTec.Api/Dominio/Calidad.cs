using System.ComponentModel.DataAnnotations;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// MOD-08 · Ítem de Infraestructura o de Calidad (ITM-0000): vulnerabilidades, cambios, mantenimientos, iniciativas,
/// hallazgos y acciones correctivas, preventivas o de mejora (RF-ITM-01 a 05, RF-TCK-15). Mismos campos que MAT_Items.
/// </summary>
public class Item : IAuditable
{
    [Key, MaxLength(20)] public string IdItem { get; set; } = "";
    [Required, MaxLength(60)] public string Frente { get; set; } = "";
    /// <summary>Catálogo "Tipo de ítem": Tarea, Iniciativa, Cambio, Mantenimiento planificado, Vulnerabilidad, Hallazgo, Acción correctiva…</summary>
    [Required, MaxLength(40)] public string TipoItem { get; set; } = "";
    [MaxLength(60)] public string? Origen { get; set; }
    /// <summary>ID del ticket, acuerdo o ítem que lo originó.</summary>
    [MaxLength(30)] public string? IdOrigen { get; set; }
    [Required, MaxLength(300)] public string Titulo { get; set; } = "";
    [MaxLength(30)] public string? IdCliente { get; set; }
    [MaxLength(20)] public string? Prioridad { get; set; }
    [MaxLength(20)] public string? Severidad { get; set; }
    [MaxLength(150)] public string? ControlIso { get; set; }
    [MaxLength(150)] public string? DuenoSeguimiento { get; set; }
    [MaxLength(150)] public string? Ejecutor { get; set; }

    public DateOnly FechaRegistro { get; set; }
    /// <summary>Nunca cambia (RF-SLA-06).</summary>
    public DateOnly? FechaComprometidaOriginal { get; set; }
    public DateOnly? FechaComprometidaVigente { get; set; }
    public int Reprogramaciones { get; set; }
    [MaxLength(60)] public string? MotivoUltimaReprogramacion { get; set; }
    public DateOnly? FechaInicioReal { get; set; }
    public DateOnly? FechaFinReal { get; set; }

    /// <summary>Propuesta (iniciativas), Pendiente, En curso, Bloqueado, Terminado, Cerrado o Cancelado.</summary>
    [Required, MaxLength(30)] public string Estado { get; set; } = "Pendiente";
    public decimal? PctAvance { get; set; }
    [MaxLength(40)] public string? Bloqueo { get; set; } = "Ninguno";
    public bool RequiereDecision { get; set; }
    [MaxLength(300)] public string? DecisionSolicitada { get; set; }
    [MaxLength(500)] public string? ProximoPaso { get; set; }
    public DateOnly? FechaUltimaActualizacion { get; set; }

    // Calidad (RF-ITM-03, 04)
    [MaxLength(1000)] public string? CausaRaiz { get; set; }
    public DateOnly? FechaVerificacion { get; set; }
    /// <summary>Pendiente, Eficaz o No eficaz.</summary>
    [MaxLength(20)] public string? ResultadoVerificacion { get; set; }
    [MaxLength(1000)] public string? EvidenciaVerificacion { get; set; }
    /// <summary>Acuerdo de comité que autoriza una iniciativa interna (RN-22).</summary>
    [MaxLength(30)] public string? IdAcuerdo { get; set; }

    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
}

/// <summary>MOD-09 · Acuerdo de comité (RF-ACU-01, 02): ACU-&lt;comité&gt;-000, con responsable, fechas y evidencia.</summary>
public class Acuerdo : IAuditable
{
    [Key, MaxLength(30)] public string IdAcuerdo { get; set; } = "";
    /// <summary>Comité = frente: Infraestructura, Mantenimiento y Soporte, Proyectos Estratégicos, Calidad y Mejora Continua.</summary>
    [Required, MaxLength(60)] public string Comite { get; set; } = "";
    public DateOnly FechaSesion { get; set; }
    [MaxLength(40)] public string? NumeroActa { get; set; }
    [MaxLength(500)] public string? EnlaceActa { get; set; }
    [Required, MaxLength(1000)] public string Texto { get; set; } = "";
    [Required, MaxLength(150)] public string Responsable { get; set; } = "";
    public DateOnly? FechaComprometidaOriginal { get; set; }
    public DateOnly? FechaComprometidaVigente { get; set; }
    public int Reprogramaciones { get; set; }
    /// <summary>Pendiente, En curso, Cumplido o Dejado sin efecto ("Vencido" es una situación calculada).</summary>
    [Required, MaxLength(30)] public string Estado { get; set; } = "Pendiente";
    public DateOnly? FechaCumplimiento { get; set; }
    [MaxLength(1000)] public string? Evidencia { get; set; }
    /// <summary>Ítem, proyecto o ticket relacionado.</summary>
    [MaxLength(30)] public string? ItemRelacionado { get; set; }
    /// <summary>Pendiente migrado de un acta anterior (RF-ACU-02).</summary>
    public bool Migrado { get; set; }
    public DateOnly? FechaUltimaActualizacion { get; set; }
    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
}

/// <summary>Historial de ítems y acuerdos: estados, reprogramaciones, verificaciones. Solo inserción.</summary>
public class EventoSeguimiento
{
    [Key] public long Id { get; set; }
    /// <summary>Ítem o Acuerdo.</summary>
    [Required, MaxLength(20)] public string Entidad { get; set; } = "";
    [Required, MaxLength(30)] public string IdRef { get; set; } = "";
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    [Required, MaxLength(30)] public string Tipo { get; set; } = "Estado";
    [MaxLength(200)] public string? Antes { get; set; }
    [MaxLength(200)] public string? Despues { get; set; }
    [MaxLength(500)] public string? Detalle { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
}

/// <summary>
/// MOD-10 · Evento de indisponibilidad de un servidor (RF-UPT-01 a 04). Un evento no cruza de un mes a otro:
/// al registrarlo se divide en tramos por mes. Las horas se guardan en UTC.
/// </summary>
public class EventoDisponibilidad : IAuditable
{
    [Key, MaxLength(20)] public string IdEvento { get; set; } = "";
    [Required, MaxLength(40)] public string IdServidor { get; set; } = "";
    public DateTime InicioUtc { get; set; }
    public DateTime FinUtc { get; set; }
    /// <summary>No planificada o Mantenimiento planificado notificado.</summary>
    [Required, MaxLength(60)] public string Tipo { get; set; } = "No planificada";
    [Required, MaxLength(500)] public string Causa { get; set; } = "";
    [MaxLength(20)] public string? IdTicket { get; set; }
    [MaxLength(150)] public string? RegistradoPor { get; set; }
    /// <summary>Manual, Importado (RF-UPT-02) o Plantilla v3.1.</summary>
    [MaxLength(30)] public string Origen { get; set; } = "Manual";
    /// <summary>Si el evento se dividió por cambio de mes, el ID del primer tramo.</summary>
    [MaxLength(20)] public string? IdEventoOriginal { get; set; }
    public bool Anulado { get; set; }
    [MaxLength(300)] public string? MotivoAnulacion { get; set; }
}
