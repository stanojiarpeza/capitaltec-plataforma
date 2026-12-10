using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>
/// MVP 1 · Migración desde la plantilla v3.1 (FSD, sección 11): registro de trabajos (MAT_Tickets, MAT_Items,
/// PRY_Actividades), Cuadro de asignación (ASG_Asignaciones), Hoja de Tareas (HT_Tareas) y capacidad (CAP_Capacidad).
/// </summary>
public partial class CargaPlantilla
{
    private const string FuentePlantilla = "Plantilla v3.1";

    private async Task<List<ResultadoHoja>> Trabajos(XLWorkbook wb, CancellationToken ct)
    {
        var clientes = (await _db.Clientes.Select(c => c.IdCliente).ToListAsync(ct)).ToHashSet();
        var frentes = await Valores("Frente", ct);
        string? Cliente(string id) => clientes.Contains(id) ? id : null;
        string? Frente(string f) => f.Length > 0 && (frentes.Count == 0 || frentes.Contains(f)) ? f : null;

        // Cliente de cada proyecto, backlog u operación (PRY_Proyectos)
        var clienteDe = new Dictionary<string, string>();
        if (wb.TryGetWorksheet("PRY_Proyectos", out var wp))
        {
            var hp = new Encabezados(wp);
            for (var f = 2; f <= (wp.LastRowUsed()?.RowNumber() ?? 1); f++)
                if (hp.T(f, "ID_Proyecto") is { Length: > 0 } id) clienteDe[id] = hp.T(f, "ID_Cliente");
        }

        var tickets = await Maestro<Trabajo>(wb, "MAT_Tickets", "ID_Ticket", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^TCK-\d{5}$")) return (null, "ID con formato distinto de TCK-00000.");
            var titulo = h.T(f, "Descripción breve");
            if (titulo.Length == 0) return (null, "Sin descripción breve.");
            var estado = h.T(f, "Estado");
            var t = await _db.Trabajos.FindAsync(new object[] { id }, ct) ?? new Trabajo { Codigo = id };
            t.Tipo = "Ticket";
            t.Titulo = Cortar(titulo, 300);
            t.IdCliente = Cliente(h.T(f, "ID_Cliente"));
            t.Frente = Frente(h.T(f, "Frente asignado"));
            t.Estado = Nulo(estado, 40);
            t.Abierto = estado is not ("Cerrado" or "Cancelado");
            t.Fuente = FuentePlantilla;
            return (t, null);
        });

        var items = await Maestro<Trabajo>(wb, "MAT_Items", "ID_Item", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^ITM-\d+$")) return (null, "ID con formato distinto de ITM-0000.");
            var titulo = h.T(f, "Título");
            if (titulo.Length == 0) return (null, "Sin título.");
            var estado = h.T(f, "Estado");
            var t = await _db.Trabajos.FindAsync(new object[] { id }, ct) ?? new Trabajo { Codigo = id };
            t.Tipo = "Ítem";
            t.Titulo = Cortar(titulo, 300);
            t.IdCliente = Cliente(h.T(f, "ID_Cliente"));
            t.Frente = Frente(h.T(f, "Frente"));
            t.IdAgrupador = Nulo(h.T(f, "ID de origen"), 30);
            t.Estado = Nulo(estado, 40);
            t.Abierto = estado is not ("Terminado" or "Cancelado" or "Cerrado");
            t.Fuente = FuentePlantilla;
            return (t, null);
        });

        var actividades = await Maestro<Trabajo>(wb, "PRY_Actividades", "ID_Actividad", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^(ACT|RQ)-\d+$")) return (null, "ID con formato distinto de ACT-000 o RQ-000.");
            var titulo = h.T(f, "Actividad");
            if (titulo.Length == 0) return (null, "Sin nombre de actividad.");
            var agrupador = h.T(f, "ID_Proyecto");
            var estado = h.T(f, "Estado");
            var t = await _db.Trabajos.FindAsync(new object[] { id }, ct) ?? new Trabajo { Codigo = id };
            t.Tipo = id.StartsWith("RQ-") ? "Requerimiento" : "Actividad de proyecto";
            t.Titulo = Cortar(titulo, 300);
            t.IdAgrupador = Nulo(agrupador, 30);
            t.IdCliente = clienteDe.TryGetValue(agrupador, out var c) ? Cliente(c) : null;
            t.Estado = Nulo(estado, 40);
            t.Abierto = estado is not ("Terminada" or "Cancelada");
            t.Fuente = FuentePlantilla;
            return (t, null);
        });

        foreach (var r in new[] { tickets, items, actividades }) r.Hoja = r.Hoja + " · registro de trabajos";
        return new List<ResultadoHoja> { tickets, items, actividades };
    }

    private async Task<ResultadoHoja> Asignaciones(XLWorkbook wb, CancellationToken ct)
    {
        var personas = await _db.Personas.AsNoTracking().ToListAsync(ct);
        var estados = Reglas.EstadosAsignacion.ToHashSet();
        var motivos = await Valores("Motivo de reprogramación", ct);
        var hoy = Reloj.Hoy();

        return await Maestro<Asignacion>(wb, "ASG_Asignaciones", "ID_Asignación", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^ASG-\d{4,}$")) return (null, "ID con formato distinto de ASG-0001.");
            var idPersona = h.T(f, "ID_Persona");
            var persona = personas.FirstOrDefault(p => p.IdPersona == idPersona);
            if (persona is null) return (null, $"Persona \"{idPersona}\" no existe en MAE_Personas.");
            var proyecto = h.T(f, "Proyecto (Producto – Cliente)");
            if (!await _db.Servicios.AnyAsync(s => s.Nombre == proyecto, ct)) return (null, $"Proyecto \"{proyecto}\" no existe en MAE_Servicios.");
            var codigo = h.T(f, "Actividad / Tarea").ToUpperInvariant();
            if (!await _db.Trabajos.AnyAsync(t => t.Codigo == codigo, ct)) return (null, $"Código \"{codigo}\" no existe en el registro de trabajos.");
            var hh = h.N(f, "H/H estimada");
            if (hh is null or <= 0) return (null, "Sin H/H estimada.");
            var ip = h.F(f, "F. Inicio planificado");
            var cp = h.F(f, "F. Cierre planificado");
            if (ip is null || cp is null) return (null, "Sin fechas planificadas.");
            if (cp < ip) return (null, "El cierre planificado es anterior al inicio.");
            var estado = h.T(f, "Estado");
            if (!estados.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var lider = h.T(f, "Líder responsable");
            var motivo = h.T(f, "Motivo de reprogramación");

            var a = await _db.Asignaciones.FindAsync(new object[] { id }, ct) ?? new Asignacion { IdAsignacion = id };
            a.IdPersona = idPersona;
            a.Proyecto = proyecto;
            a.CodigoTrabajo = codigo;
            a.TipoTrabajo = h.T(f, "Tipo de trabajo") is { Length: > 0 } tt ? Cortar(tt, 40) : Reglas.TipoTrabajo(codigo);
            a.Detalle = Cortar(h.T(f, "Detalle") is { Length: > 0 } det ? det : codigo, 400);
            a.IdOrigen = Nulo(h.T(f, "ID de origen"), 30);
            a.LiderResponsable = lider.Length > 0 ? Cortar(lider, 150) : "(sin líder)";
            // El frente de la asignación es el del líder responsable (por su nombre en MAE_Personas) o, si no, el del especialista
            a.Frente = personas.FirstOrDefault(p => p.Nombre == lider)?.Frente ?? persona.Frente;
            a.Rol = Nulo(h.T(f, "Rol"), 60);
            a.HhEstimada = hh.Value;
            a.FInicioPlan = ip.Value;
            a.FCierrePlan = cp.Value;
            a.FInicioReal = h.F(f, "F. Inicio real");
            a.FCierreEstimada = h.F(f, "F. Cierre estimada");
            a.FCierreReal = h.F(f, "F. Cierre real");
            a.Estado = estado;
            a.MotivoReprogramacion = motivo.Length > 0 && (motivos.Count == 0 || motivos.Contains(motivo)) ? motivo : null;
            a.FechaUltimaActualizacion = h.F(f, "Fecha de última actualización") ?? hoy;
            // La plantilla ya es la línea base del piloto
            a.Aprobada = true;
            a.AprobadaPor ??= FuentePlantilla;
            return (a, null);
        });
    }

    private async Task<ResultadoHoja> HojaTareas(XLWorkbook wb, CancellationToken ct)
    {
        var r = new ResultadoHoja { Hoja = "HT_Tareas" };
        if (!wb.TryGetWorksheet("HT_Tareas", out var ws)) { r.Rechazos.Add(new(0, "La hoja no existe en el archivo.")); return r; }
        var h = new Encabezados(ws);
        var personas = (await _db.Personas.Select(p => p.IdPersona).ToListAsync(ct)).ToHashSet();
        var servicios = (await _db.Servicios.Select(s => s.Nombre).ToListAsync(ct)).ToHashSet();
        // La carga es repetible: un registro ya migrado (misma fecha, persona, código, detalle y horas) no se duplica
        var ya = (await _db.HojaTareas.Where(x => x.Fuente == FuentePlantilla)
                .Select(x => new { x.Fecha, x.IdPersona, x.CodigoTrabajo, x.Detalle, x.Horas }).ToListAsync(ct))
            .Select(x => (x.Fecha, x.IdPersona, x.CodigoTrabajo, x.Detalle, x.Horas)).ToHashSet();

        var ultima = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (var f = 2; f <= ultima; f++)
        {
            var fecha = h.F(f, "Fecha");
            var persona = h.T(f, "ID_Persona");
            if (fecha is null && persona.Length == 0) continue;
            if (fecha is null) { r.Rechazos.Add(new(f, "Sin fecha.")); continue; }
            if (!personas.Contains(persona)) { r.Rechazos.Add(new(f, $"Persona \"{persona}\" no existe en MAE_Personas.")); continue; }
            var proyecto = h.T(f, "Proyecto");
            if (!servicios.Contains(proyecto)) { r.Rechazos.Add(new(f, $"Proyecto \"{proyecto}\" no existe en MAE_Servicios.")); continue; }
            var codigo = h.T(f, "Actividad / Tarea").ToUpperInvariant();
            if (codigo.Length == 0 || codigo == "N/A") { r.Rechazos.Add(new(f, "Sin código de trabajo: corrija en origen con un código ADM- (RN-08).")); continue; }
            var horas = h.N(f, "H/H consumidas");
            if (horas is null or <= 0) { r.Rechazos.Add(new(f, "Sin H/H consumidas.")); continue; }
            var detalle = Cortar(h.T(f, "Detalle del trabajo") is { Length: > 0 } det ? det : codigo, 400);

            var clave = (fecha.Value, persona, codigo, detalle, horas.Value);
            if (ya.Contains(clave)) { r.Actualizados++; continue; } // ya migrado: no se duplica
            var reg = new RegistroTarea
            {
                Fecha = fecha.Value,
                IdPersona = persona,
                Proyecto = proyecto,
                CodigoTrabajo = codigo,
                Detalle = detalle,
                Horas = horas.Value, // se migra tal cual; si no cumple 0,50 / 0,25 queda con alerta de "horas no válidas"
                Comentarios = Nulo(h.T(f, "Comentarios / Observaciones"), 400),
                Fuente = FuentePlantilla,
                CreadoPor = FuentePlantilla
            };
            _db.HojaTareas.Add(reg);
            try
            {
                await _db.SaveChangesAsync(ct);
                ya.Add(clave);
                r.Nuevos++;
            }
            catch (DbUpdateException ex)
            {
                _db.Entry(reg).State = EntityState.Detached;
                r.Rechazos.Add(new(f, $"No se pudo guardar ({ex.InnerException?.Message ?? ex.Message})."));
            }
        }
        return r;
    }

    private async Task<ResultadoHoja> Capacidad(XLWorkbook wb, CancellationToken ct)
    {
        var r = new ResultadoHoja { Hoja = "CAP_Capacidad" };
        if (!wb.TryGetWorksheet("CAP_Capacidad", out var ws)) { r.Rechazos.Add(new(0, "La hoja no existe en el archivo.")); return r; }
        var h = new Encabezados(ws);
        var personas = (await _db.Personas.Select(p => p.IdPersona).ToListAsync(ct)).ToHashSet();
        var ultima = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (var f = 2; f <= ultima; f++)
        {
            var semana = h.F(f, "Semana");
            var persona = h.T(f, "ID_Persona");
            if (semana is null && persona.Length == 0) continue;
            if (semana is null) { r.Rechazos.Add(new(f, "Sin semana.")); continue; }
            if (semana.Value.DayOfWeek != DayOfWeek.Monday) { r.Rechazos.Add(new(f, "La semana debe ser un lunes.")); continue; }
            if (!personas.Contains(persona)) { r.Rechazos.Add(new(f, $"Persona \"{persona}\" no existe.")); continue; }
            var horas = h.N(f, "Horas de ausencia") ?? 0;
            var e = await _db.Ausencias.FindAsync(new object[] { semana.Value, persona }, ct);
            if (e is null) { _db.Ausencias.Add(new AusenciaSemanal { Semana = semana.Value, IdPersona = persona, HorasAusencia = horas }); r.Nuevos++; }
            else { e.HorasAusencia = horas; r.Actualizados++; }
        }
        await _db.SaveChangesAsync(ct);
        return r;
    }
}
