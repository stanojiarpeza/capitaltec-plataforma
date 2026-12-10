using System.Globalization;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

public record RegistroDto(string? IdPersona, DateOnly Fecha, string Proyecto, string CodigoTrabajo, string Detalle,
    decimal Horas, string? Comentarios, string? MotivoCorreccion);

public record AnularDto(string Motivo);

/// <summary>MOD-04 · Hoja de Tareas (P-06): RF-HT-01 a 10.</summary>
[ApiController]
[Route("api/hoja-tareas")]
[Authorize(Policy = Politicas.HojaTareas)]
public class HojaTareasController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;
    private readonly ServicioCortes _cortes;

    public HojaTareasController(AppDbContext db, ServicioEspecialistas esp, ServicioCortes cortes)
    {
        _db = db;
        _esp = esp;
        _cortes = cortes;
    }

    /// <summary>Mes de un especialista como calendario, con sus registros y columnas derivadas (RF-HT-07).</summary>
    [HttpGet]
    public async Task<IActionResult> Mes(string? persona, string? mes, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var d = await _esp.CargarAsync(ct: ct);
        var visibles = d.Personas.Values.Where(x => x.RegistraHojaTareas && quien.VePersona(x)).OrderBy(x => x.Nombre).ToList();
        var id = persona ?? quien.IdPersona ?? visibles.FirstOrDefault()?.IdPersona;
        var p = id is null ? null : d.Personas.GetValueOrDefault(id);
        if (p is not null && !quien.VePersona(p)) return Forbid();

        var inicio = Calendario.PrimerDia(ParseMes(mes) ?? d.Hoy);
        var fin = Calendario.UltimoDia(inicio);
        var registros = p is null ? new List<FilaRegistro>() : d.Registros
            .Where(r => r.IdPersona == p.IdPersona && r.Fecha >= inicio && r.Fecha <= fin)
            .Select(r => ServicioEspecialistas.Fila(r, d)).ToList();

        var dias = new List<object>();
        for (var x = inicio; x <= fin; x = x.AddDays(1))
        {
            var delDia = registros.Where(r => r.Fecha == x && !r.Anulado).ToList();
            dias.Add(new
            {
                fecha = x,
                habil = d.Cal.EsHabil(x),
                feriado = d.Cal.EsFeriado(x),
                futuro = x > d.Hoy,
                horas = delDia.Sum(r => r.Horas),
                registros = delDia.Count
            });
        }

        var vigentes = registros.Where(r => !r.Anulado).ToList();
        var hasta = d.Hoy < fin ? d.Hoy : fin;
        var transcurridos = inicio > d.Hoy ? 0 : d.Cal.DiasHabiles(inicio, hasta);
        var conRegistro = vigentes.Select(r => r.Fecha).Distinct().Count();
        var cerrado = await _cortes.MesCerradoAsync(inicio, ct);

        return Ok(new
        {
            persona = p is null ? null : new { p.IdPersona, p.Nombre, p.Frente, p.Especialidad },
            personas = visibles.Select(x => new { x.IdPersona, x.Nombre, x.Frente }),
            mes = inicio,
            hoy = d.Hoy,
            cerrado,
            puedeRegistrar = p is not null && quien.IdPersona == p.IdPersona && quien.EsEspecialista && !cerrado,
            puedeCorregir = p is not null && quien.CorrigeHojaDe(p),
            jornada = d.Cfg.Jornada,
            minimo = d.Cfg.MinimoRegistro,
            incremento = d.Cfg.Incremento,
            dias,
            registros,
            resumen = new
            {
                horas = vigentes.Sum(r => r.Horas),
                planificadas = vigentes.Where(r => r.Planificada).Sum(r => r.Horas),
                administrativas = vigentes.Where(r => r.Naturaleza == "Administrativa").Sum(r => r.Horas),
                diasHabilesTranscurridos = transcurridos,
                diasConRegistro = conRegistro,
                pctRegistro = transcurridos == 0 ? (decimal?)null : Math.Min(1, (decimal)conRegistro / transcurridos),
                diasSinRegistro = transcurridos == 0 ? 0 : d.Cal.Habiles(inicio, hasta).Count(x => x < d.Hoy && vigentes.All(r => r.Fecha != x)),
                noValidos = vigentes.Count(r => !r.HorasValidas)
            }
        });
    }

    /// <summary>RF-HT-02: primero los trabajos asignados al especialista; luego otros abiertos (no planificados) y los ADM-.</summary>
    [HttpGet("opciones")]
    public async Task<IActionResult> Opciones(string? persona, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var id = persona ?? quien.IdPersona;
        var asignadas = id is null ? new List<Asignacion>() : await _db.Asignaciones.AsNoTracking()
            .Where(a => a.IdPersona == id && a.Estado != "Terminado" && a.Estado != "Cancelado").ToListAsync(ct);
        var codigosAsignados = asignadas.Select(a => a.CodigoTrabajo.ToUpperInvariant()).ToHashSet();
        var trabajos = await _db.Trabajos.AsNoTracking().Where(t => t.Abierto).OrderBy(t => t.Codigo).ToListAsync(ct);
        var titulos = await _db.Trabajos.AsNoTracking().Where(t => codigosAsignados.Contains(t.Codigo)).ToDictionaryAsync(t => t.Codigo, t => t.Titulo, ct);

        return Ok(new
        {
            servicios = await _db.Servicios.AsNoTracking().Where(s => s.Activo).OrderBy(s => s.Nombre).Select(s => s.Nombre).ToListAsync(ct),
            asignados = asignadas.OrderBy(a => a.CodigoTrabajo).Select(a => new
            {
                codigo = a.CodigoTrabajo,
                titulo = titulos.GetValueOrDefault(a.CodigoTrabajo.ToUpperInvariant()) ?? a.Detalle,
                detalle = a.Detalle,
                proyecto = a.Proyecto,
                a.IdAsignacion
            }),
            otros = trabajos.Where(t => !codigosAsignados.Contains(t.Codigo)).Select(t => new { codigo = t.Codigo, titulo = t.Titulo, tipo = t.Tipo }),
            adm = await _db.Catalogos.AsNoTracking().Where(c => c.Catalogo == "Actividad administrativa (ADM-)" && c.Activo)
                .OrderBy(c => c.Orden).Select(c => new { codigo = c.Valor, titulo = c.Descripcion }).ToListAsync(ct)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] RegistroDto dto, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var idPersona = dto.IdPersona ?? quien.IdPersona;
        if (idPersona is null) return BadRequest(new ErrorDto("Su usuario no está vinculado a una persona del maestro. Pida al administrador que lo vincule."));
        var p = await _db.Personas.FindAsync(new object[] { idPersona }, ct);
        if (p is null) return BadRequest(new ErrorDto("La persona no existe."));

        var (permitido, correccion, error) = await Permiso(quien, p, dto.Fecha, dto.MotivoCorreccion, ct);
        if (!permitido) return BadRequest(new ErrorDto(error!));
        var validacion = await ValidarAsync(dto, p, ct);
        if (validacion is not null) return BadRequest(new ErrorDto(validacion));

        var r = new RegistroTarea
        {
            Fecha = dto.Fecha,
            IdPersona = p.IdPersona,
            Proyecto = dto.Proyecto,
            CodigoTrabajo = dto.CodigoTrabajo.Trim().ToUpperInvariant(),
            Detalle = dto.Detalle.Trim(),
            Horas = dto.Horas,
            Comentarios = string.IsNullOrWhiteSpace(dto.Comentarios) ? null : dto.Comentarios.Trim(),
            CreadoPor = quien.Usuario,
            MotivoCorreccion = correccion
        };
        if (correccion is not null) _db.AccionAuditoria = "CorreccionHojaTareas";
        _db.HojaTareas.Add(r);
        await _db.SaveChangesAsync(ct);
        return Ok(await Respuesta(r, ct));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Editar(long id, [FromBody] RegistroDto dto, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var r = await _db.HojaTareas.FindAsync(new object[] { id }, ct);
        if (r is null) return NotFound(new ErrorDto("El registro no existe."));
        if (r.Anulado) return BadRequest(new ErrorDto("El registro está anulado."));
        var p = await _db.Personas.FindAsync(new object[] { r.IdPersona }, ct);
        // Si cambia la fecha, se validan el mes de origen y el de destino
        var (ok1, corr1, err1) = await Permiso(quien, p!, r.Fecha, dto.MotivoCorreccion, ct);
        if (!ok1) return BadRequest(new ErrorDto(err1!));
        var (ok2, corr2, err2) = await Permiso(quien, p!, dto.Fecha, dto.MotivoCorreccion, ct);
        if (!ok2) return BadRequest(new ErrorDto(err2!));
        var validacion = await ValidarAsync(dto, p!, ct);
        if (validacion is not null) return BadRequest(new ErrorDto(validacion));

        r.Fecha = dto.Fecha;
        r.Proyecto = dto.Proyecto;
        r.CodigoTrabajo = dto.CodigoTrabajo.Trim().ToUpperInvariant();
        r.Detalle = dto.Detalle.Trim();
        r.Horas = dto.Horas;
        r.Comentarios = string.IsNullOrWhiteSpace(dto.Comentarios) ? null : dto.Comentarios.Trim();
        var correccion = corr1 ?? corr2;
        if (correccion is not null)
        {
            r.MotivoCorreccion = correccion;
            _db.AccionAuditoria = "CorreccionHojaTareas";
        }
        await _db.SaveChangesAsync(ct);
        return Ok(await Respuesta(r, ct));
    }

    /// <summary>RN-02: no se borra; se anula con motivo.</summary>
    [HttpPost("{id:long}/anular")]
    public async Task<IActionResult> Anular(long id, [FromBody] AnularDto dto, CancellationToken ct)
    {
        var quien = await Alcance.DeAsync(User, _db, ct);
        var r = await _db.HojaTareas.FindAsync(new object[] { id }, ct);
        if (r is null) return NotFound(new ErrorDto("El registro no existe."));
        if (r.Anulado) return BadRequest(new ErrorDto("El registro ya estaba anulado."));
        if (string.IsNullOrWhiteSpace(dto.Motivo)) return BadRequest(new ErrorDto("Indique el motivo de la anulación."));
        var p = await _db.Personas.FindAsync(new object[] { r.IdPersona }, ct);
        var (ok, correccion, error) = await Permiso(quien, p!, r.Fecha, dto.Motivo, ct);
        if (!ok) return BadRequest(new ErrorDto(error!));
        r.Anulado = true;
        r.MotivoAnulacion = dto.Motivo.Trim();
        if (correccion is not null) r.MotivoCorreccion = correccion;
        _db.AccionAuditoria = "Anular";
        await _db.SaveChangesAsync(ct);
        return Ok();
    }

    // ------------------------------------------------------------------

    /// <summary>
    /// El especialista registra y corrige lo propio en meses abiertos, sin fechas futuras.
    /// El líder de su frente o el coordinador corrigen con motivo, también en meses cerrados (RF-HT-08); queda en la auditoría.
    /// </summary>
    private async Task<(bool ok, string? correccion, string? error)> Permiso(Alcance quien, Persona p, DateOnly fecha, string? motivo, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        if (fecha > hoy) return (false, null, "No se registran horas de días futuros.");
        if (fecha < hoy.AddYears(-1)) return (false, null, "La fecha es de hace más de un año.");
        var propio = quien.IdPersona == p.IdPersona && quien.EsEspecialista;
        var cerrado = await _cortes.MesCerradoAsync(fecha, ct);

        if (propio && !cerrado) return (true, null, null);
        if (quien.CorrigeHojaDe(p))
        {
            if (string.IsNullOrWhiteSpace(motivo))
                return (false, null, cerrado
                    ? "El mes está cerrado por el corte mensual. Para corregirlo, indique el motivo de la corrección (queda en la auditoría)."
                    : "Usted corrige la Hoja de Tareas de otra persona: indique el motivo de la corrección.");
            return (true, motivo.Trim(), null);
        }
        if (propio && cerrado)
            return (false, null, $"El mes de {fecha.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("es-PE"))} está cerrado por el corte mensual. Una corrección la autoriza su líder (RF-HT-08).");
        return (false, null, "Solo el especialista registra su propia Hoja de Tareas.");
    }

    private async Task<string?> ValidarAsync(RegistroDto dto, Persona p, CancellationToken ct)
    {
        var cfg = await Config.CargarAsync(_db, ct);
        if (!p.RegistraHojaTareas) return $"{p.Nombre} no registra Hoja de Tareas según el maestro de personas.";
        if (string.IsNullOrWhiteSpace(dto.Detalle)) return "El detalle del trabajo es obligatorio.";
        if (!cfg.HorasValidas(dto.Horas))
            return $"Las horas deben ser de {cfg.MinimoRegistro.ToString("0.00", CultureInfo.GetCultureInfo("es-PE"))} como mínimo y en tramos de " +
                   $"{cfg.Incremento.ToString("0.00", CultureInfo.GetCultureInfo("es-PE"))} (por ejemplo 0,50; 0,75; 1,00). Valor ingresado: {dto.Horas.ToString("0.##", CultureInfo.GetCultureInfo("es-PE"))}.";
        if (dto.Horas > 24) return "Un registro no puede superar 24 horas.";
        if (!await _db.Servicios.AnyAsync(s => s.Nombre == dto.Proyecto && s.Activo, ct)) return "El proyecto (producto – cliente) no existe o está inactivo.";

        var codigo = (dto.CodigoTrabajo ?? "").Trim().ToUpperInvariant();
        var tipo = Reglas.TipoRegistro(codigo);
        if (tipo == "Sin código (usar ADM-)") return "Toda hora lleva un código de trabajo; para el trabajo administrativo use un código ADM- (RN-08).";
        if (tipo == "Otro código") return "El código debe empezar con RQ-, ACT-, TCK-, ITM- o ADM-.";
        if (tipo == "Actividad administrativa")
        {
            var adm = await _db.Catalogos.AnyAsync(c => c.Catalogo == "Actividad administrativa (ADM-)" && c.Valor == codigo && c.Activo, ct);
            if (!adm) return $"El código {codigo} no existe en el catálogo de actividades administrativas.";
        }
        else if (!await _db.Trabajos.AnyAsync(t => t.Codigo == codigo, ct))
            return $"El código {codigo} no existe en el registro de trabajos (RF-HT-02).";
        return null;
    }

    private async Task<object> Respuesta(RegistroTarea r, CancellationToken ct)
    {
        var d = await _esp.CargarAsync(ct: ct);
        var fila = ServicioEspecialistas.Fila(r, d);
        return new
        {
            fila,
            // RF-HT-06: alerta cuando el día supera la jornada de referencia
            aviso = fila.HorasDelDia > d.Cfg.Jornada
                ? $"Con este registro el día suma {fila.HorasDelDia.ToString("0.##", CultureInfo.GetCultureInfo("es-PE"))} h, más que la jornada de referencia de {d.Cfg.Jornada.ToString("0.##", CultureInfo.GetCultureInfo("es-PE"))} h."
                : null
        };
    }

    private static DateOnly? ParseMes(string? mes) =>
        DateOnly.TryParseExact((mes ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
