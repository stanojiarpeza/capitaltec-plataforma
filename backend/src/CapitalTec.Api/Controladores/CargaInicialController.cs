using CapitalTec.Api.Datos;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CapitalTec.Api.Controladores;

/// <summary>RF-MAE-09 · Carga inicial de maestros, catálogos y parámetros desde la plantilla v3.1, con informe de rechazos.</summary>
[ApiController]
[Route("api/carga-inicial")]
[Authorize(Policy = Politicas.CargaInicial)]
public class CargaInicialController : ControllerBase
{
    private readonly CargaPlantilla _carga;
    private readonly Auditor _auditor;

    public CargaInicialController(CargaPlantilla carga, Auditor auditor)
    {
        _carga = carga;
        _auditor = auditor;
    }

    [HttpPost]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> Cargar(IFormFile archivo, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0) return BadRequest(new ErrorDto("Adjunte la plantilla en formato .xlsx."));
        if (!archivo.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ErrorDto("El archivo debe ser .xlsx (Plantilla Piloto de Matrices v3.1)."));

        await using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms, ct);
        ms.Position = 0;

        List<ResultadoHoja> resultado;
        try
        {
            resultado = await _carga.CargarAsync(ms, ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException)
        {
            return BadRequest(new ErrorDto("No se pudo leer el archivo.", ex.Message));
        }

        var resumen = string.Join("; ", resultado.Select(r => $"{r.Hoja}: {r.Nuevos} nuevos, {r.Actualizados} actualizados, {r.Rechazos.Count} rechazados"));
        await _auditor.RegistrarAsync("CargaInicial", "Plantilla", archivo.FileName, resumen);
        return Ok(resultado);
    }
}
