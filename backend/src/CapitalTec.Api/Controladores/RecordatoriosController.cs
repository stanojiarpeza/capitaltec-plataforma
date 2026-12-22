using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CapitalTec.Api.Controladores;

/// <summary>Recordatorio diario por correo a quien no registró horas (vista previa y pruebas, solo administrador).</summary>
[ApiController]
[Route("api/recordatorios")]
[Authorize(Roles = Roles.Administrador)]
public class RecordatoriosController : ControllerBase
{
    private readonly ServicioRecordatorios _srv;
    private readonly ServicioCorreo _correo;
    private readonly ILogger<RecordatoriosController> _log;

    public RecordatoriosController(ServicioRecordatorios srv, ServicioCorreo correo, ILogger<RecordatoriosController> log)
    {
        _srv = srv;
        _correo = correo;
        _log = log;
    }

    public record PruebaDto(string Para);

    /// <summary>Quiénes recibirían el recordatorio por el día indicado (por defecto, el día hábil anterior a hoy).</summary>
    [HttpGet("vista")]
    public async Task<IActionResult> Vista(DateOnly? fecha, CancellationToken ct)
    {
        var dia = fecha ?? ServicioRecordatorios.DiaHabilAnterior(await _srv.CalendarioAsync(ct), Reloj.Hoy());
        var lista = await _srv.PendientesAsync(dia, ct);
        return Ok(new { activo = _correo.Activo, modoPrueba = _correo.SoloA is not null, fecha = dia, lista });
    }

    /// <summary>Envía un correo de prueba para comprobar el SMTP.</summary>
    [HttpPost("prueba")]
    public async Task<IActionResult> Prueba(PruebaDto dto, CancellationToken ct)
    {
        if (!_correo.Activo) return BadRequest(new ErrorDto("El correo no está configurado en el servidor."));
        if (string.IsNullOrWhiteSpace(dto.Para) || !dto.Para.Contains('@')) return BadRequest(new ErrorDto("Indique un correo válido."));
        try
        {
            await _correo.EnviarAsync(dto.Para.Trim(), [], "Prueba de correo · Plataforma CapitalTec",
                "<p>Si recibes este mensaje, el envío de correos de la plataforma funciona.</p>", ct);
            return Ok(new { mensaje = $"Correo de prueba enviado{(_correo.SoloA is null ? $" a {dto.Para.Trim()}" : $" a {_correo.SoloA} (modo prueba)")}." });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning("Falló el correo de prueba: {Error}", ex.Message);
            return BadRequest(new ErrorDto("No se pudo enviar: " + (ex.InnerException?.Message ?? ex.Message)));
        }
    }

    /// <summary>Solo en modo prueba: envía ahora los recordatorios del día a la dirección de prueba, sin registrarlos.</summary>
    [HttpPost("enviar-prueba")]
    public async Task<IActionResult> EnviarPrueba(DateOnly? fecha, CancellationToken ct)
    {
        if (_correo.SoloA is null) return BadRequest(new ErrorDto("Solo se puede en modo prueba (Correo__SoloA)."));
        var dia = fecha ?? ServicioRecordatorios.DiaHabilAnterior(await _srv.CalendarioAsync(ct), Reloj.Hoy());
        var (ok, mal) = await _srv.EnviarPruebaAsync(dia, _log, ct);
        return Ok(new { mensaje = $"{ok} recordatorios enviados a {_correo.SoloA}{(mal > 0 ? $", {mal} con error" : "")}." });
    }
}
