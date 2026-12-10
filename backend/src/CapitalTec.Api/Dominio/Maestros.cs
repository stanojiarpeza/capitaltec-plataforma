using System.ComponentModel.DataAnnotations;

namespace CapitalTec.Api.Dominio;

/// <summary>Entidades cuyos cambios se registran en la auditoría (RF-SEG-07).</summary>
public interface IAuditable { }

/// <summary>RF-MAE-01 · Maestro de personas (hoja MAE_Personas).</summary>
public class Persona : IAuditable
{
    [Key, MaxLength(20)] public string IdPersona { get; set; } = "";
    [Required, MaxLength(150)] public string Nombre { get; set; } = "";
    [MaxLength(150)] public string? Cargo { get; set; }
    [Required, MaxLength(60)] public string Frente { get; set; } = "";
    [MaxLength(20)] public string Tipo { get; set; } = "Interno";
    [MaxLength(60)] public string? Especialidad { get; set; }
    [MaxLength(200)] public string? Correo { get; set; }
    public decimal HorasSemanales { get; set; } = 40;
    /// <summary>Fracción de 0 a 1 (0,9 = 90 % de 160 h = 144 h al mes).</summary>
    public decimal CapacidadAsignable { get; set; } = 0.9m;
    public bool RegistraHojaTareas { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>RF-MAE-02 · Maestro de clientes y contratos (hoja MAE_Clientes).</summary>
public class Cliente : IAuditable
{
    [Key, MaxLength(30)] public string IdCliente { get; set; } = "";
    [Required, MaxLength(150)] public string Nombre { get; set; } = "";
    [MaxLength(40)] public string? IdContrato { get; set; }
    [MaxLength(60)] public string? VersionContrato { get; set; }
    [MaxLength(300)] public string? ServiciosContratados { get; set; }
    public DateOnly? VigenteDesde { get; set; }
    public DateOnly? VigenteHasta { get; set; }
    [MaxLength(150)] public string? ResponsableContractual { get; set; }
    [MaxLength(20)] public string? Criticidad { get; set; }
    [MaxLength(20)] public string? EntornoAws { get; set; }
    /// <summary>7×24 o 5×8 hábil. Sin ventana no se registran tickets con SLA contractual.</summary>
    [MaxLength(20)] public string? VentanaServicio { get; set; }
    public decimal? BolsaMensualHoras { get; set; }
    [MaxLength(400)] public string? ReglaBolsa { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>RF-MAE-03 · Servicio = proyecto (producto – cliente), por ejemplo "Spectrum - BBXY SAF".</summary>
public class Servicio : IAuditable
{
    [Key, MaxLength(150)] public string Nombre { get; set; } = "";
    [Required, MaxLength(100)] public string Producto { get; set; } = "";
    [Required, MaxLength(30)] public string IdCliente { get; set; } = "";
    /// <summary>Cliente o Interno.</summary>
    [Required, MaxLength(20)] public string Tipo { get; set; } = "Cliente";
    public bool Activo { get; set; } = true;
}

/// <summary>RF-MAE-04 · Matriz SLA: una fila por compromiso (hoja MAE_SLA).</summary>
public class CompromisoSla : IAuditable
{
    [Key, MaxLength(30)] public string IdSla { get; set; } = "";
    /// <summary>Interno o Contractual.</summary>
    [Required, MaxLength(20)] public string Tipo { get; set; } = "Interno";
    /// <summary>ID de cliente o TODOS.</summary>
    [Required, MaxLength(30)] public string IdCliente { get; set; } = "TODOS";
    [MaxLength(40)] public string? IdContrato { get; set; }
    [MaxLength(60)] public string? VersionContrato { get; set; }
    [MaxLength(150)] public string? Servicio { get; set; }
    [MaxLength(60)] public string? TipoItem { get; set; }
    [Required, MaxLength(20)] public string Prioridad { get; set; } = "";
    /// <summary>Asignación, Acuse o Atención.</summary>
    [Required, MaxLength(30)] public string Compromiso { get; set; } = "";
    public decimal ValorHoras { get; set; }
    /// <summary>Horas calendario (7×24) u Horas hábiles (5×8).</summary>
    [Required, MaxLength(30)] public string Unidad { get; set; } = "Horas calendario";
    public bool PausasPermitidas { get; set; }
    [MaxLength(300)] public string? ClausulaFuente { get; set; }
    [MaxLength(100)] public string? Meta { get; set; }
    [MaxLength(300)] public string? Consecuencia { get; set; }
    public DateOnly? VigenteDesde { get; set; }
    public DateOnly? VigenteHasta { get; set; }
    [MaxLength(150)] public string? ValidadoPor { get; set; }
    /// <summary>Ejemplo, Vigente o Inactiva. Solo la Gerencia aprueba (pasa a Vigente).</summary>
    [Required, MaxLength(20)] public string Estado { get; set; } = "Ejemplo";
}

/// <summary>RF-MAE-05 · Servidores por cliente con su SLA de uptime (hoja MAE_Servidores).</summary>
public class Servidor : IAuditable
{
    [Key, MaxLength(40)] public string IdServidor { get; set; } = "";
    [Required, MaxLength(30)] public string IdCliente { get; set; } = "";
    [MaxLength(60)] public string? Funcion { get; set; }
    [MaxLength(20)] public string? EntornoAws { get; set; }
    /// <summary>En porcentaje: 99,9 = 99,9 % mensual.</summary>
    public decimal SlaUptimePct { get; set; }
    [MaxLength(300)] public string? ClausulaFuente { get; set; }
    public bool ExcluyeMantenimientoPlanificado { get; set; } = true;
    [MaxLength(150)] public string? Responsable { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>RF-MAE-06 · Feriados: no cuentan como días hábiles.</summary>
public class Feriado : IAuditable
{
    [Key] public DateOnly Fecha { get; set; }
    [Required, MaxLength(150)] public string Descripcion { get; set; } = "";
}

/// <summary>RF-MAE-07 · Catálogos cerrados (hoja CAT_Catalogos), incluidos los códigos ADM-.</summary>
public class ValorCatalogo : IAuditable
{
    [Key] public int Id { get; set; }
    [Required, MaxLength(100)] public string Catalogo { get; set; } = "";
    [Required, MaxLength(200)] public string Valor { get; set; } = "";
    [MaxLength(300)] public string? Descripcion { get; set; }
    public int Orden { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>RF-MAE-08 · Parámetros con su estado (Ejemplo o Aprobado).</summary>
public class Parametro : IAuditable
{
    [Key, MaxLength(60)] public string Clave { get; set; } = "";
    [Required, MaxLength(200)] public string Nombre { get; set; } = "";
    [Required, MaxLength(100)] public string Valor { get; set; } = "";
    /// <summary>Número, Porcentaje, Hora, Fecha o Texto.</summary>
    [Required, MaxLength(20)] public string Tipo { get; set; } = "Número";
    [MaxLength(20)] public string? Unidad { get; set; }
    [MaxLength(500)] public string? Nota { get; set; }
    [Required, MaxLength(20)] public string Estado { get; set; } = "Ejemplo";
}

/// <summary>Matriz impacto × urgencia → prioridad (RN-03).</summary>
public class CeldaMatrizPrioridad : IAuditable
{
    [Key] public int Id { get; set; }
    [Required, MaxLength(20)] public string Impacto { get; set; } = "";
    [Required, MaxLength(20)] public string Urgencia { get; set; } = "";
    [Required, MaxLength(20)] public string Prioridad { get; set; } = "";
}

/// <summary>Horas máximas por estado del ticket y la alerta que generan.</summary>
public class HorasPorEstado : IAuditable
{
    [Key, MaxLength(40)] public string Estado { get; set; } = "";
    public decimal? HorasMaximas { get; set; }
    [MaxLength(200)] public string? Alerta { get; set; }
}

/// <summary>Plazo de remediación por severidad, en días.</summary>
public class PlazoRemediacion : IAuditable
{
    [Key, MaxLength(20)] public string Severidad { get; set; } = "";
    public int Dias { get; set; }
}
