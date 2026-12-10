using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>
/// MVP 3 · Migración de PRY_Proyectos y PRY_Actividades (FSD, sección 11): proyectos con su línea base,
/// backlog BKL- por cliente, operación recurrente OPS-, actividades ACT- y requerimientos RQ-.
/// </summary>
public partial class CargaPlantilla
{
    private async Task<List<ResultadoHoja>> Proyectos(XLWorkbook wb, CancellationToken ct)
    {
        var personas = await _db.Personas.AsNoTracking().ToListAsync(ct);
        var clientes = (await _db.Clientes.Select(c => c.IdCliente).ToListAsync(ct)).ToHashSet();
        var estadosPry = ReglasProyecto.EstadosProyecto.ToHashSet();
        var estadosAct = ReglasProyecto.EstadosActividad.ToHashSet();
        var bloqueos = await Valores("Tipo de bloqueo", ct);
        var motivos = await Valores("Motivo de reprogramación", ct);
        var hoy = Reloj.Hoy();

        // El frente del backlog y de la operación es el del responsable; el de un proyecto PRY-, Proyectos Estratégicos
        string FrenteDe(string id, string responsable) =>
            id.StartsWith("PRY-") ? "Proyectos Estratégicos"
            : personas.FirstOrDefault(p => p.Nombre == responsable)?.Frente ?? "Mantenimiento y Soporte";

        var rp = await Maestro<Proyecto>(wb, "PRY_Proyectos", "ID_Proyecto", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^(PRY-\d+|BKL-.+|OPS-.+)$")) return (null, "ID con formato distinto de PRY-000, BKL-<cliente> u OPS-<frente>.");
            var nombre = h.T(f, "Proyecto");
            if (nombre.Length == 0) return (null, "Sin nombre del proyecto.");
            var estado = h.T(f, "Estado");
            if (!estadosPry.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var idCliente = h.T(f, "ID_Cliente");
            if (idCliente.Length > 0 && !clientes.Contains(idCliente)) return (null, $"Cliente \"{idCliente}\" no existe en MAE_Clientes.");
            var tipo = ReglasProyecto.TipoDe(id);
            if (tipo == ReglasProyecto.TipoBacklog && id != "BKL-" + idCliente) return (null, $"El backlog de {idCliente} debe llamarse BKL-{idCliente}.");
            var ini = h.F(f, "Inicio planificado (línea base)");
            var fin = h.F(f, "Fin planificado (línea base)");
            if (ini is not null && fin is not null && fin < ini) return (null, "El fin planificado es anterior al inicio.");

            var existente = await _db.Proyectos.FindAsync(new object[] { id }, ct);
            if (existente is { Fuente: "Plataforma" }) return (null, "Ya existe en la plataforma: no se sobrescribe.");
            var p = existente ?? new Proyecto { IdProyecto = id };
            var responsable = h.T(f, "Responsable del proyecto");
            p.Nombre = Cortar(nombre, 300);
            p.Tipo = tipo;
            p.IdCliente = Nulo(idCliente, 30);
            p.Sponsor = Nulo(h.T(f, "Sponsor"), 150);
            p.Responsable = Nulo(responsable, 150);
            p.Frente = FrenteDe(id, responsable);
            p.Estado = estado;
            p.InicioPlan = ini;
            p.FinPlan = fin;
            var acuerdo = h.T(f, "Línea base aprobada en");
            p.LineaBaseAprobada = tipo == ReglasProyecto.TipoProyecto && acuerdo.StartsWith("ACU-", StringComparison.OrdinalIgnoreCase);
            p.AcuerdoLineaBase = p.LineaBaseAprobada ? Cortar(acuerdo, 40) : null;
            if (p.LineaBaseAprobada && p.VersionLineaBase == 0) p.VersionLineaBase = 1;
            p.Okr = Nulo(h.T(f, "OKR vinculado"), 150);
            p.FechaUltimaActualizacion = hoy;
            p.Fuente = "Plantilla v3.1";
            return (p, null);
        });
        rp.Hoja = "PRY_Proyectos · proyectos, backlog y operación (MOD-07)";

        var idsProyecto = (await _db.Proyectos.Select(p => p.IdProyecto).ToListAsync(ct)).ToHashSet();
        var ra = await Maestro<Actividad>(wb, "PRY_Actividades", "ID_Actividad", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^(ACT|RQ)-\d+$")) return (null, "ID con formato distinto de ACT-000 o RQ-000.");
            var idProyecto = h.T(f, "ID_Proyecto");
            if (!idsProyecto.Contains(idProyecto)) return (null, $"El proyecto \"{idProyecto}\" no existe en PRY_Proyectos.");
            var nombre = h.T(f, "Actividad");
            if (nombre.Length == 0) return (null, "Sin nombre de actividad.");
            var estado = h.T(f, "Estado");
            if (!estadosAct.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var bloqueo = h.T(f, "Bloqueo");
            if (bloqueo.Length > 0 && bloqueos.Count > 0 && !bloqueos.Contains(bloqueo)) return (null, $"Bloqueo \"{bloqueo}\" fuera del catálogo.");
            var motivo = h.T(f, "Motivo del cambio de fin estimado");
            if (motivo.Length > 0 && motivos.Count > 0 && !motivos.Contains(motivo)) return (null, $"Motivo \"{motivo}\" fuera del catálogo.");
            var pct = h.N(f, "% de avance");
            if (pct is < 0m or > 1m) return (null, "El % de avance debe estar entre 0 y 100 %.");

            var existente = await _db.Actividades.FindAsync(new object[] { id }, ct);
            if (existente is { Fuente: "Plataforma" }) return (null, "Ya existe en la plataforma: no se sobrescribe.");
            var a = existente ?? new Actividad { IdActividad = id };
            a.IdProyecto = idProyecto;
            a.Grupo = Nulo(h.T(f, "Grupo de actividades"), 100);
            a.Nombre = Cortar(nombre, 300);
            a.Dueno = Nulo(h.T(f, "Dueño del seguimiento"), 150);
            a.InicioPlan = h.F(f, "Inicio planificado (línea base)");
            a.FinPlan = h.F(f, "Fin planificado (línea base)");
            a.InicioReal = h.F(f, "Inicio real");
            a.FinEstimado = h.F(f, "Fin estimado (actual)");
            a.FinReal = h.F(f, "Fin real");
            a.HorasPorCompletar = h.N(f, "Horas por completar");
            a.PctAvance = pct;
            a.Estado = estado;
            a.Bloqueo = bloqueo.Length > 0 ? bloqueo : "Ninguno";
            a.MotivoCambioFin = Nulo(motivo, 60);
            a.FechaUltimaActualizacion = h.F(f, "Fecha de última actualización");
            if (id.StartsWith("RQ-")) a.EstadoRequerimiento ??= ReglasProyecto.EstadoRequerimientoDe(estado);
            a.Fuente = "Plantilla v3.1";

            // La actividad es también un código del registro de trabajos
            var proyecto = await _db.Proyectos.FindAsync(new object[] { idProyecto }, ct);
            var tr = await _db.Trabajos.FindAsync(new object[] { id }, ct);
            if (tr is null) { tr = new Trabajo { Codigo = id }; _db.Trabajos.Add(tr); }
            tr.Tipo = id.StartsWith("RQ-") ? "Requerimiento" : "Actividad de proyecto";
            tr.Titulo = a.Nombre;
            tr.IdAgrupador = idProyecto;
            tr.Frente = proyecto?.Frente;
            tr.IdCliente = proyecto?.IdCliente is { } c && clientes.Contains(c) ? c : null;
            tr.Estado = a.EstadoRequerimiento ?? estado;
            tr.Abierto = !ReglasProyecto.Cerrada(estado);
            tr.Fuente = "Proyectos (MOD-07)";
            return (a, null);
        });
        ra.Hoja = "PRY_Actividades · actividades y requerimientos (MOD-07)";

        // Línea base versión 1 de los proyectos aprobados en comité en la plantilla (RF-PRY-05)
        var aprobados = await _db.Proyectos.Where(p => p.LineaBaseAprobada).ToListAsync(ct);
        var conHistorial = (await _db.LineasBase.Select(l => l.IdProyecto).Distinct().ToListAsync(ct)).ToHashSet();
        foreach (var p in aprobados.Where(x => !conHistorial.Contains(x.IdProyecto)))
        {
            _db.LineasBase.Add(new LineaBase
            {
                IdProyecto = p.IdProyecto, IdElemento = p.IdProyecto, Version = 1, Inicio = p.InicioPlan, Fin = p.FinPlan,
                Acuerdo = p.AcuerdoLineaBase, Motivo = "Línea base migrada de la plantilla v3.1", Usuario = "Plantilla v3.1"
            });
            foreach (var a in await _db.Actividades.Where(x => x.IdProyecto == p.IdProyecto).ToListAsync(ct))
                _db.LineasBase.Add(new LineaBase
                {
                    IdProyecto = p.IdProyecto, IdElemento = a.IdActividad, Version = 1, Inicio = a.InicioPlan, Fin = a.FinPlan,
                    Acuerdo = p.AcuerdoLineaBase, Motivo = "Línea base migrada de la plantilla v3.1", Usuario = "Plantilla v3.1"
                });
        }
        await _db.SaveChangesAsync(ct);
        await Correlativos.AjustarProyectosAsync(_db);
        return new List<ResultadoHoja> { rp, ra };
    }
}
