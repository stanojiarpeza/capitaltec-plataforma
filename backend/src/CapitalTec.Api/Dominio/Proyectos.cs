using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace CapitalTec.Api.Dominio;

/// <summary>
/// MOD-07 · Proyecto (RF-PRY-01), backlog de requerimientos de un cliente (BKL-, RF-PRY-02)
/// u operación recurrente de un frente (OPS-, RF-PRY-03). Los tres agrupan actividades y requerimientos.
/// </summary>
public class Proyecto : IAuditable
{
    /// <summary>PRY-001 (lo asigna el sistema), BKL-&lt;ID_Cliente&gt; u OPS-&lt;frente&gt;.</summary>
    [Key, MaxLength(30)] public string IdProyecto { get; set; } = "";
    [Required, MaxLength(300)] public string Nombre { get; set; } = "";
    /// <summary>Proyecto, Backlog u Operación recurrente (se deriva del prefijo).</summary>
    [ValidateNever, MaxLength(30)] public string Tipo { get; set; } = "Proyecto";
    [MaxLength(30)] public string? IdCliente { get; set; }
    [MaxLength(150)] public string? Sponsor { get; set; }
    [MaxLength(150)] public string? Responsable { get; set; }
    /// <summary>Frente que lo administra: define qué líder lo crea y modifica (FSD, sección 7).</summary>
    [Required, MaxLength(60)] public string Frente { get; set; } = "Proyectos Estratégicos";
    /// <summary>Propuesto → Aprobado → En planificación → En ejecución → Suspendido → En cierre → Cerrado.</summary>
    [Required, MaxLength(30)] public string Estado { get; set; } = "Propuesto";
    [MaxLength(1000)] public string? Descripcion { get; set; }

    // Línea base (RF-PRY-01, RF-PRY-05): fechas planificadas bloqueadas al aprobarse en comité
    public DateOnly? InicioPlan { get; set; }
    public DateOnly? FinPlan { get; set; }
    public bool LineaBaseAprobada { get; set; }
    /// <summary>Acuerdo de comité de la línea base vigente (ACU-…).</summary>
    [MaxLength(40)] public string? AcuerdoLineaBase { get; set; }
    public int VersionLineaBase { get; set; }
    [MaxLength(150)] public string? Okr { get; set; }

    // Calificación como proyecto (RF-TCK-14, RN-21)
    [MaxLength(20)] public string? IdTicketOrigen { get; set; }
    [MaxLength(30)] public string? IdRequerimientoOrigen { get; set; }
    [MaxLength(150)] public string? DecididoPor { get; set; }
    public DateTime? FechaDecisionUtc { get; set; }
    [MaxLength(1000)] public string? Justificacion { get; set; }

    public DateOnly FechaUltimaActualizacion { get; set; }
    /// <summary>Plataforma o Plantilla v3.1.</summary>
    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
}

/// <summary>
/// MOD-07 · Actividad de proyecto (ACT-, RF-PRY-04) o requerimiento de cliente (RQ-, RF-TCK-13), que es una actividad
/// del backlog BKL- de su cliente. Las horas planificadas salen del Cuadro de asignación y las reales de la Hoja de Tareas.
/// </summary>
public class Actividad : IAuditable
{
    [Key, MaxLength(30)] public string IdActividad { get; set; } = "";
    [Required, MaxLength(30)] public string IdProyecto { get; set; } = "";
    [MaxLength(100)] public string? Grupo { get; set; }
    [Required, MaxLength(300)] public string Nombre { get; set; } = "";
    /// <summary>Dueño del seguimiento.</summary>
    [MaxLength(150)] public string? Dueno { get; set; }

    // Línea base y seguimiento
    public DateOnly? InicioPlan { get; set; }
    public DateOnly? FinPlan { get; set; }
    public DateOnly? InicioReal { get; set; }
    /// <summary>Fin estimado (actual): si pasa la línea base exige motivo.</summary>
    public DateOnly? FinEstimado { get; set; }
    public DateOnly? FinReal { get; set; }
    public decimal? HorasPorCompletar { get; set; }
    /// <summary>Fracción de 0 a 1.</summary>
    public decimal? PctAvance { get; set; }
    /// <summary>No iniciada → En curso → Bloqueada → Terminada → Aceptada (y Cancelada).</summary>
    [Required, MaxLength(30)] public string Estado { get; set; } = "No iniciada";
    [MaxLength(40)] public string? Bloqueo { get; set; } = "Ninguno";
    [MaxLength(60)] public string? MotivoCambioFin { get; set; }
    public DateOnly? FechaUltimaActualizacion { get; set; }

    // Requerimiento de cliente (RF-TCK-13): mismo flujo que el ticket, con contrato, solicitud, necesidad y fecha esperada
    /// <summary>Recibido → En análisis → Estimado → Aprobado / Rechazado → Planificado → En desarrollo → En pruebas → Entregado → Cerrado.</summary>
    [MaxLength(30)] public string? EstadoRequerimiento { get; set; }
    [MaxLength(150)] public string? Solicitante { get; set; }
    [MaxLength(40)] public string? IdContrato { get; set; }
    public DateOnly? FechaSolicitud { get; set; }
    public DateOnly? FechaEsperada { get; set; }
    [MaxLength(1000)] public string? Necesidad { get; set; }
    [MaxLength(20)] public string? IdTicketOrigen { get; set; }
    /// <summary>Proyecto creado al calificar el requerimiento como proyecto (RF-TCK-14).</summary>
    [MaxLength(30)] public string? IdProyectoEscalado { get; set; }

    [MaxLength(30)] public string Fuente { get; set; } = "Plataforma";
}

/// <summary>RF-PRY-05 · Historial de líneas base: una fila por proyecto o actividad y versión. Solo inserción.</summary>
public class LineaBase
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(30)] public string IdProyecto { get; set; } = "";
    /// <summary>El propio proyecto (PRY-) o una de sus actividades (ACT-, RQ-).</summary>
    [Required, MaxLength(30)] public string IdElemento { get; set; } = "";
    public int Version { get; set; }
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fin { get; set; }
    [MaxLength(40)] public string? Acuerdo { get; set; }
    [MaxLength(300)] public string? Motivo { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Historial de proyectos y actividades: estados, fin estimado, avance, escalamientos. Solo inserción.</summary>
public class EventoProyecto
{
    [Key] public long Id { get; set; }
    [Required, MaxLength(30)] public string IdProyecto { get; set; } = "";
    [MaxLength(30)] public string? IdActividad { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    [Required, MaxLength(30)] public string Tipo { get; set; } = "Estado";
    [MaxLength(200)] public string? Antes { get; set; }
    [MaxLength(200)] public string? Despues { get; set; }
    [MaxLength(500)] public string? Detalle { get; set; }
    [MaxLength(256)] public string? Usuario { get; set; }
}
