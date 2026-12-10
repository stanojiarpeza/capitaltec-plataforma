using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// Registro de trabajos: los códigos RQ-, ACT-, TCK- e ITM- a los que se asignan especialistas y se cargan horas
/// (RF-ASG-02, RF-HT-02). En el MVP 1 se cargan desde la plantilla (MAT_Tickets, MAT_Items, PRY_Actividades)
/// o los registra un líder; desde el MVP 2 y 3 los alimentan los módulos de tickets, ítems y proyectos.
/// </summary>
public class Trabajo : IAuditable
{
    [Key, MaxLength(30)] public string Codigo { get; set; } = "";
    /// <summary>Ticket, Requerimiento, Actividad de proyecto o Ítem (se deriva del prefijo; no lo envía la pantalla).</summary>
    [ValidateNever, MaxLength(40)] public string Tipo { get; set; } = "";
    [Required, MaxLength(300)] public string Titulo { get; set; } = "";
    /// <summary>Proyecto, backlog u operación que lo agrupa: PRY-, BKL-, OPS-.</summary>
    [MaxLength(30)] public string? IdAgrupador { get; set; }
    [MaxLength(60)] public string? Frente { get; set; }
    [MaxLength(30)] public string? IdCliente { get; set; }
    [MaxLength(40)] public string? Estado { get; set; }
    public bool Abierto { get; set; } = true;
    /// <summary>Plantilla v3.1, Registro manual o el módulo que lo administra.</summary>
    [ValidateNever, MaxLength(40)] public string Fuente { get; set; } = "Registro manual";
}

/// <summary>MOD-03 · Fila del Cuadro de asignación: un especialista en un trabajo (RF-ASG-01).</summary>
public class Asignacion : IAuditable
{
    /// <summary>ASG-0001. Lo asigna el sistema y no se reutiliza (RN-01).</summary>
    [Key, MaxLength(20)] public string IdAsignacion { get; set; } = "";
    [Required, MaxLength(20)] public string IdPersona { get; set; } = "";
    /// <summary>Proyecto (producto – cliente) del maestro de servicios.</summary>
    [Required, MaxLength(150)] public string Proyecto { get; set; } = "";
    [Required, MaxLength(40)] public string TipoTrabajo { get; set; } = "";
    [Required, MaxLength(30)] public string CodigoTrabajo { get; set; } = "";
    [Required, MaxLength(400)] public string Detalle { get; set; } = "";
    [MaxLength(30)] public string? IdOrigen { get; set; }
    /// <summary>Frente del líder responsable: define quién la administra.</summary>
    [Required, MaxLength(60)] public string Frente { get; set; } = "";
    [Required, MaxLength(150)] public string LiderResponsable { get; set; } = "";
    [MaxLength(60)] public string? Rol { get; set; }

    // Línea base: se bloquea al aprobar (RF-ASG-03, RN-07)
    public decimal HhEstimada { get; set; }
    public DateOnly FInicioPlan { get; set; }
    public DateOnly FCierrePlan { get; set; }
    public bool Aprobada { get; set; }
    [MaxLength(256)] public string? AprobadaPor { get; set; }
    public DateTime? AprobadaEnUtc { get; set; }

    // Seguimiento (RF-ASG-04)
    public DateOnly? FInicioReal { get; set; }
    public DateOnly? FCierreEstimada { get; set; }
    public DateOnly? FCierreReal { get; set; }
    /// <summary>Pendiente, En proceso, Terminado, Suspendido o Cancelado.</summary>
    [Required, MaxLength(20)] public string Estado { get; set; } = "Pendiente";
    [MaxLength(60)] public string? MotivoReprogramacion { get; set; }
    public DateOnly FechaUltimaActualizacion { get; set; }
}

/// <summary>Historial de cambios de fecha de una asignación: reprogramaciones y cambios de línea base. Solo inserción.</summary>
public class CambioAsignacion
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(20)] public string IdAsignacion { get; set; } = "";
    /// <summary>Reprogramación (fecha de cierre estimada) o Línea base (con acuerdo de comité).</summary>
    [Required, MaxLength(20)] public string Tipo { get; set; } = "Reprogramación";
    [MaxLength(400)] public string? ValorAnterior { get; set; }
    [MaxLength(400)] public string? ValorNuevo { get; set; }
    [Required, MaxLength(60)] public string Motivo { get; set; } = "";
    [MaxLength(60)] public string? AcuerdoComite { get; set; }
    [MaxLength(400)] public string? Comentario { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>MOD-04 · Registro de la Hoja de Tareas (RF-HT-01). Nunca se borra: se anula con motivo (RN-02).</summary>
public class RegistroTarea : IAuditable
{
    /// <summary>Lo asigna el sistema y no se reutiliza (RF-HT-04). En pantalla: HT-000001.</summary>
    [Key] public long Id { get; set; }
    public DateOnly Fecha { get; set; }
    [Required, MaxLength(20)] public string IdPersona { get; set; } = "";
    [Required, MaxLength(150)] public string Proyecto { get; set; } = "";
    [Required, MaxLength(30)] public string CodigoTrabajo { get; set; } = "";
    [Required, MaxLength(400)] public string Detalle { get; set; } = "";
    public decimal Horas { get; set; }
    [MaxLength(400)] public string? Comentarios { get; set; }
    public bool Anulado { get; set; }
    [MaxLength(300)] public string? MotivoAnulacion { get; set; }
    /// <summary>Plataforma o Plantilla v3.1.</summary>
    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
    [MaxLength(256)] public string? CreadoPor { get; set; }
    public DateTime CreadoEnUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Corrección autorizada por el líder sobre un mes cerrado (RF-HT-08).</summary>
    [MaxLength(300)] public string? MotivoCorreccion { get; set; }
}

/// <summary>Capacidad: horas de ausencia de una persona en una semana (hoja CAP_Capacidad).</summary>
public class AusenciaSemanal : IAuditable
{
    /// <summary>Lunes de la semana.</summary>
    public DateOnly Semana { get; set; }
    [MaxLength(20)] public string IdPersona { get; set; } = "";
    public decimal HorasAusencia { get; set; }
    [MaxLength(200)] public string? Motivo { get; set; }
}

/// <summary>MOD-12 · Corte: fotografía inalterable de los datos en una fecha (RF-COR-01 a 05). Esquema histórico.</summary>
public class Corte
{
    [Key] public long Id { get; set; }
    /// <summary>Diario, Comité, Mensual o Manual.</summary>
    [Required, MaxLength(20)] public string Tipo { get; set; } = "Diario";
    public DateTime FechaHoraUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Día al que corresponden los datos (para el mensual, el último día del mes).</summary>
    public DateOnly FechaDatos { get; set; }
    public int Version { get; set; } = 1;
    [MaxLength(60)] public string? Comite { get; set; }
    [MaxLength(300)] public string? Motivo { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
    [MaxLength(20)] public string Estado { get; set; } = "Completado";
    [MaxLength(500)] public string? Detalle { get; set; }
}

/// <summary>Contenido de un corte: una instantánea por conjunto de datos (tablero, cuadro, hoja de tareas).</summary>
public class CorteDato
{
    [Key] public long Id { get; set; }
    public long IdCorte { get; set; }
    [Required, MaxLength(60)] public string Clave { get; set; } = "";
    public string Datos { get; set; } = "{}";
}
