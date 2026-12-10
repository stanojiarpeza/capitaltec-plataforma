using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

public record Rechazo(int Fila, string Motivo);

public class ResultadoHoja
{
    public string Hoja { get; set; } = "";
    public int Nuevos { get; set; }
    public int Actualizados { get; set; }
    public List<Rechazo> Rechazos { get; } = new();
}

/// <summary>
/// RF-MAE-09 · Carga inicial de catálogos, parámetros, maestros y (MVP 1) asignaciones y Hoja de Tareas desde la Plantilla Piloto de Matrices v3.1.
/// Es repetible: si un código ya existe, se actualiza. Cada fila rechazada se informa con su motivo.
/// </summary>
public partial class CargaPlantilla
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly AppDbContext _db;

    public CargaPlantilla(AppDbContext db) => _db = db;

    public async Task<List<ResultadoHoja>> CargarAsync(Stream archivo, CancellationToken ct)
    {
        using var wb = new XLWorkbook(archivo);
        var res = new List<ResultadoHoja>();
        _db.AccionAuditoria = "CargaInicial";
        try
        {
            res.Add(await Catalogos(wb, ct));
            res.AddRange(await Parametros(wb, ct));
            res.Add(await Personas(wb, ct));
            res.Add(await Clientes(wb, ct));
            res.Add(await Servicios(wb, ct));
            res.Add(await Sla(wb, ct));
            res.Add(await Servidores(wb, ct));
            // MVP 1: registro de trabajos, Cuadro de asignación, Hoja de Tareas y capacidad
            res.AddRange(await Trabajos(wb, ct));
            // MVP 2: tickets abiertos y cerrados del piloto (criterio de salida: tickets abiertos migrados)
            res.Add(await Tickets(wb, ct));
            // MVP 3: proyectos con línea base, backlog BKL- por cliente, operación OPS-, actividades y requerimientos
            res.AddRange(await Proyectos(wb, ct));
            // MVP 4: ítems de Infraestructura y Calidad y acuerdos de comité (pendientes de las actas)
            res.AddRange(await ItemsYAcuerdos(wb, ct));
            // MVP 4B: eventos de disponibilidad (el uptime y la bolsa se calculan, no se migran)
            res.Add(await Disponibilidad(wb, ct));
            res.Add(await Asignaciones(wb, ct));
            res.Add(await HojaTareas(wb, ct));
            res.Add(await Capacidad(wb, ct));
        }
        finally
        {
            _db.AccionAuditoria = null;
        }
        return res;
    }

    // ==================================================================
    // CAT_Catalogos: una columna por catálogo
    // ==================================================================
    private async Task<ResultadoHoja> Catalogos(XLWorkbook wb, CancellationToken ct)
    {
        var r = new ResultadoHoja { Hoja = "CAT_Catalogos" };
        if (!wb.TryGetWorksheet("CAT_Catalogos", out var ws)) { r.Rechazos.Add(new(0, "La hoja no existe en el archivo.")); return r; }

        var existentes = await _db.Catalogos.ToListAsync(ct);
        var ultimaFila = ws.LastRowUsed()?.RowNumber() ?? 1;
        foreach (var cab in ws.Row(1).CellsUsed())
        {
            var catalogo = Texto(cab);
            var col = cab.Address.ColumnNumber;
            // Se omiten la lista auxiliar Sí / No y la columna de descripciones ADM- (se une al código)
            if (catalogo is "Sí / No" || catalogo.StartsWith("Actividad administrativa (descripción)")) continue;
            var esAdm = catalogo.StartsWith("Código de actividad administrativa");
            if (esAdm) catalogo = "Actividad administrativa (ADM-)";

            for (var fila = 2; fila <= ultimaFila; fila++)
            {
                var valor = Texto(ws.Cell(fila, col));
                if (valor.Length == 0) continue;
                if (valor.Length > 200) { r.Rechazos.Add(new(fila, $"{catalogo}: valor de más de 200 caracteres.")); continue; }
                var desc = esAdm ? Texto(ws.Cell(fila, col + 1)) : null;
                var e = existentes.FirstOrDefault(x => x.Catalogo == catalogo && x.Valor == valor);
                if (e is null)
                {
                    e = new ValorCatalogo { Catalogo = catalogo, Valor = valor, Descripcion = desc, Orden = fila - 1 };
                    _db.Catalogos.Add(e);
                    existentes.Add(e);
                    r.Nuevos++;
                }
                else if (e.Orden != fila - 1 || (esAdm && e.Descripcion != desc))
                {
                    e.Orden = fila - 1;
                    if (esAdm) e.Descripcion = desc;
                    r.Actualizados++;
                }
            }
        }
        await _db.SaveChangesAsync(ct);
        return r;
    }

    // ==================================================================
    // PAR_Parametros: parámetros (A:C), horas por estado (E:G), matriz (I:L), feriados (N), plazos (P:Q)
    // ==================================================================
    private static readonly (string Prefijo, string Clave, string Tipo, string? Unidad)[] MapaParametros =
    {
        ("Semana de inicio del piloto", "semana_inicio_piloto", "Fecha", null),
        ("Horas máximas sin calificar", "horas_sin_calificar", "Número", "h"),
        ("Horas máximas sin asignar", "horas_sin_asignar", "Número", "h"),
        ("% de SLA consumido para semáforo amarillo", "sla_umbral_amarillo", "Porcentaje", null),
        ("% de SLA consumido para semáforo rojo", "sla_umbral_rojo", "Porcentaje", null),
        ("Días máximos sin actualización", "dias_sin_actualizacion", "Número", "días"),
        ("Umbral de calidad del dato", "umbral_calidad_dato", "Porcentaje", null),
        ("Horas semanales estándar", "horas_semanales_estandar", "Número", "h"),
        ("Coordinador del proyecto", "coordinador_proyecto", "Texto", null),
        ("Mínimo de horas por registro", "horas_minimo_registro", "Número", "h"),
        ("Inicio de la jornada hábil", "jornada_inicio", "Hora", null),
        ("Fin de la jornada hábil", "jornada_fin", "Hora", null),
        ("Incremento de horas por registro", "horas_incremento_registro", "Número", "h"),
        ("Cumplimiento mínimo del registro diario", "cumplimiento_registro_diario", "Porcentaje", null),
        ("Primer mes de los reportes", "primer_mes_reportes", "Fecha", null),
        ("Horas máximas por especialista en el mes", "horas_referencia_mes", "Número", "h"),
        ("Jornada diaria de referencia", "jornada_referencia_horas", "Número", "h"),
    };

    private async Task<List<ResultadoHoja>> Parametros(XLWorkbook wb, CancellationToken ct)
    {
        var rp = new ResultadoHoja { Hoja = "PAR_Parametros · parámetros" };
        var rh = new ResultadoHoja { Hoja = "PAR_Parametros · horas por estado" };
        var rm = new ResultadoHoja { Hoja = "PAR_Parametros · matriz impacto × urgencia" };
        var rf = new ResultadoHoja { Hoja = "PAR_Parametros · feriados" };
        var rr = new ResultadoHoja { Hoja = "PAR_Parametros · plazos de remediación" };
        var todos = new List<ResultadoHoja> { rp, rh, rm, rf, rr };
        if (!wb.TryGetWorksheet("PAR_Parametros", out var ws)) { rp.Rechazos.Add(new(0, "La hoja no existe en el archivo.")); return todos; }
        var ultima = ws.LastRowUsed()?.RowNumber() ?? 1;

        // Parámetros generales
        var pars = await _db.Parametros.ToListAsync(ct);
        for (var f = 2; f <= ultima; f++)
        {
            var nombre = Texto(ws.Cell(f, 1));
            if (nombre.Length == 0) continue;
            var nota = Texto(ws.Cell(f, 3));
            if (nombre.StartsWith("Siguiente ID de ticket")) { rp.Rechazos.Add(new(f, "No se carga: la plataforma genera el correlativo de tickets.")); continue; }
            var m = MapaParametros.FirstOrDefault(x => nombre.StartsWith(x.Prefijo, StringComparison.OrdinalIgnoreCase));
            var clave = m.Clave ?? Slug(nombre);
            var tipo = m.Tipo ?? "Texto";
            var valor = tipo switch
            {
                "Hora" => Hora(ws.Cell(f, 2)),
                "Fecha" => Fecha(ws.Cell(f, 2))?.ToString("yyyy-MM-dd"),
                _ => Texto(ws.Cell(f, 2))
            };
            if (string.IsNullOrEmpty(valor)) { rp.Rechazos.Add(new(f, $"\"{nombre}\": sin valor.")); continue; }
            var estado = nota.Contains("EJEMPLO", StringComparison.OrdinalIgnoreCase) ? "Ejemplo" : "Aprobado";

            var p = pars.FirstOrDefault(x => x.Clave == clave);
            if (p is null)
            {
                p = new Parametro { Clave = clave };
                _db.Parametros.Add(p);
                pars.Add(p);
                rp.Nuevos++;
            }
            else rp.Actualizados++;
            p.Nombre = Cortar(nombre, 200);
            p.Valor = Cortar(valor, 100);
            p.Tipo = tipo;
            p.Unidad = m.Unidad;
            p.Nota = Cortar(nota, 500);
            p.Estado = estado;
        }

        // Responsables de frente (I8:J12)
        for (var f = 9; f <= Math.Min(ultima, 20); f++)
        {
            var frente = Texto(ws.Cell(f, 9));
            var resp = Texto(ws.Cell(f, 10));
            if (frente.Length == 0 || resp.Length == 0 || Texto(ws.Cell(8, 9)) != "Frente") continue;
            var clave = "responsable_" + Slug(frente);
            var p = pars.FirstOrDefault(x => x.Clave == clave);
            if (p is null) { p = new Parametro { Clave = clave }; _db.Parametros.Add(p); pars.Add(p); rp.Nuevos++; } else rp.Actualizados++;
            p.Nombre = "Responsable del frente " + frente;
            p.Valor = resp;
            p.Tipo = "Texto";
            p.Estado = "Aprobado";
        }

        // Horas máximas por estado del ticket (E:G)
        var horas = await _db.HorasPorEstado.ToListAsync(ct);
        for (var f = 2; f <= ultima; f++)
        {
            var estado = Texto(ws.Cell(f, 5));
            if (estado.Length == 0) continue;
            var h = Numero(ws.Cell(f, 6));
            var e = horas.FirstOrDefault(x => x.Estado == estado);
            if (e is null) { e = new HorasPorEstado { Estado = estado }; _db.HorasPorEstado.Add(e); horas.Add(e); rh.Nuevos++; } else rh.Actualizados++;
            e.HorasMaximas = h;
            var alerta = Texto(ws.Cell(f, 7));
            e.Alerta = alerta.Length == 0 ? null : Cortar(alerta, 200);
        }

        // Matriz impacto × urgencia (I1:L4)
        var matriz = await _db.MatrizPrioridad.ToListAsync(ct);
        for (var f = 2; f <= 4; f++)
        {
            var impacto = Texto(ws.Cell(f, 9));
            if (impacto.Length == 0) continue;
            for (var c = 10; c <= 12; c++)
            {
                var urgencia = Texto(ws.Cell(1, c));
                var prioridad = Texto(ws.Cell(f, c));
                if (urgencia.Length == 0 || prioridad.Length == 0) { rm.Rechazos.Add(new(f, $"Celda vacía en la matriz ({impacto})."));  continue; }
                var e = matriz.FirstOrDefault(x => x.Impacto == impacto && x.Urgencia == urgencia);
                if (e is null) { e = new CeldaMatrizPrioridad { Impacto = impacto, Urgencia = urgencia }; _db.MatrizPrioridad.Add(e); matriz.Add(e); rm.Nuevos++; } else rm.Actualizados++;
                e.Prioridad = prioridad;
            }
        }

        // Feriados (columna N, desde la fila 2)
        var feriados = await _db.Feriados.ToListAsync(ct);
        for (var f = 2; f <= ultima; f++)
        {
            var celda = ws.Cell(f, 14);
            if (Texto(celda).Length == 0) continue;
            var fecha = Fecha(celda);
            if (fecha is null) { if (!Texto(celda).StartsWith("Registrar")) rf.Rechazos.Add(new(f, $"\"{Texto(celda)}\" no es una fecha.")); continue; }
            var desc = Texto(ws.Cell(f, 15));
            var e = feriados.FirstOrDefault(x => x.Fecha == fecha);
            if (e is null) { e = new Feriado { Fecha = fecha.Value }; _db.Feriados.Add(e); feriados.Add(e); rf.Nuevos++; } else rf.Actualizados++;
            e.Descripcion = desc.Length == 0 ? "Feriado" : Cortar(desc, 150);
        }

        // Plazos de remediación por severidad (P:Q)
        var plazos = await _db.PlazosRemediacion.ToListAsync(ct);
        for (var f = 2; f <= ultima; f++)
        {
            var sev = Texto(ws.Cell(f, 16));
            var dias = Numero(ws.Cell(f, 17));
            if (sev.Length == 0 || dias is null) continue;
            var e = plazos.FirstOrDefault(x => x.Severidad == sev);
            if (e is null) { e = new PlazoRemediacion { Severidad = sev }; _db.PlazosRemediacion.Add(e); plazos.Add(e); rr.Nuevos++; } else rr.Actualizados++;
            e.Dias = (int)dias.Value;
        }

        await _db.SaveChangesAsync(ct);
        return todos;
    }

    // ==================================================================
    // Maestros
    // ==================================================================
    private async Task<ResultadoHoja> Personas(XLWorkbook wb, CancellationToken ct)
    {
        var frentes = await Valores("Frente", ct);
        return await Maestro<Persona>(wb, "MAE_Personas", "ID_Persona", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^P\d{3,}$")) return (null, "ID con formato distinto de P001.");
            var nombre = h.T(f, "Nombre");
            if (nombre.Length == 0) return (null, "Sin nombre.");
            var frente = h.T(f, "Frente principal");
            if (frentes.Count > 0 && !frentes.Contains(frente)) return (null, $"Frente \"{frente}\" no está en el catálogo.");
            var cap = h.N(f, "% de capacidad asignable");
            if (cap is < 0 or > 1) return (null, "% de capacidad asignable fuera de 0 % a 100 %.");
            var p = await _db.Personas.FindAsync(new object[] { id }, ct) ?? new Persona { IdPersona = id };
            p.Nombre = Cortar(nombre, 150);
            p.Cargo = Nulo(h.T(f, "Cargo / rol"), 150);
            p.Frente = frente;
            p.Tipo = h.T(f, "Tipo") is { Length: > 0 } t ? t : "Interno";
            p.Especialidad = Nulo(h.T(f, "Especialidad principal"), 60);
            p.HorasSemanales = h.N(f, "Horas semanales estándar") ?? 40;
            p.CapacidadAsignable = cap ?? 0.9m;
            p.Activo = h.SiNo(f, "Activo") ?? true;
            p.RegistraHojaTareas = h.SiNo(f, "¿Registra Hoja de Tareas?") ?? false;
            return (p, null);
        });
    }

    private async Task<ResultadoHoja> Clientes(XLWorkbook wb, CancellationToken ct)
    {
        var ventanas = await Valores("Ventana de servicio", ct);
        return await Maestro<Cliente>(wb, "MAE_Clientes", "ID_Cliente", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^(CLI-[A-Z0-9]+|INTERNO)$")) return (null, "ID con formato distinto de CLI-XXXX.");
            var nombre = h.T(f, "Cliente");
            if (nombre.Length == 0) return (null, "Sin razón social.");
            var ventana = h.T(f, "Ventana de servicio del contrato");
            if (ventana.Length > 0 && ventanas.Count > 0 && !ventanas.Contains(ventana)) return (null, $"Ventana de servicio \"{ventana}\" no está en el catálogo.");
            var c = await _db.Clientes.FindAsync(new object[] { id }, ct) ?? new Cliente { IdCliente = id };
            c.Nombre = Cortar(nombre, 150);
            c.IdContrato = Nulo(h.T(f, "ID_Contrato"), 40);
            c.VersionContrato = Nulo(h.T(f, "Versión / adenda vigente"), 60);
            c.ServiciosContratados = Nulo(h.T(f, "Servicios contratados"), 300);
            c.VigenteDesde = h.F(f, "Vigente desde");
            c.VigenteHasta = h.F(f, "Vigente hasta");
            c.ResponsableContractual = Nulo(h.T(f, "Responsable contractual"), 150);
            c.Criticidad = Nulo(h.T(f, "Criticidad del cliente"), 20);
            c.EntornoAws = Nulo(h.T(f, "Entorno AWS"), 20);
            c.VentanaServicio = Nulo(ventana, 20);
            c.BolsaMensualHoras = h.N(f, "Bolsa mensual de horas");
            c.ReglaBolsa = Nulo(h.T(f, "Regla de cómputo de la bolsa"), 400);
            return (c, null);
        });
    }

    private async Task<ResultadoHoja> Servicios(XLWorkbook wb, CancellationToken ct)
    {
        return await Maestro<Servicio>(wb, "MAE_Servicios", "Proyecto (Producto – Cliente)", ct, async (h, f, id) =>
        {
            var idCliente = h.T(f, "ID_Cliente");
            if (!await _db.Clientes.AnyAsync(c => c.IdCliente == idCliente, ct)) return (null, $"Cliente \"{idCliente}\" no existe en MAE_Clientes.");
            var producto = h.T(f, "Producto");
            if (producto.Length == 0) return (null, "Sin producto.");
            var s = await _db.Servicios.FindAsync(new object[] { id }, ct) ?? new Servicio { Nombre = Cortar(id, 150) };
            s.Producto = Cortar(producto, 100);
            s.IdCliente = idCliente;
            s.Tipo = h.T(f, "Tipo") is { Length: > 0 } t ? t : "Cliente";
            s.Activo = h.SiNo(f, "Activo") ?? true;
            return (s, null);
        });
    }

    private async Task<ResultadoHoja> Sla(XLWorkbook wb, CancellationToken ct)
    {
        var prioridades = await Valores("Prioridad", ct);
        return await Maestro<CompromisoSla>(wb, "MAE_SLA", "ID_SLA", ct, async (h, f, id) =>
        {
            var tipo = h.T(f, "Tipo de SLA");
            if (tipo is not ("Interno" or "Contractual")) return (null, "Tipo de SLA distinto de Interno o Contractual.");
            var prioridad = h.T(f, "Prioridad");
            if (prioridad != "Todas" && prioridades.Count > 0 && !prioridades.Contains(prioridad)) return (null, $"Prioridad \"{prioridad}\" no está en el catálogo.");
            var valor = h.N(f, "Valor objetivo");
            if (valor is null or <= 0) return (null, "Sin valor objetivo en horas.");
            var idCliente = h.T(f, "ID_Cliente") is { Length: > 0 } ic ? ic : "TODOS";
            if (idCliente != "TODOS" && !await _db.Clientes.AnyAsync(c => c.IdCliente == idCliente, ct)) return (null, $"Cliente \"{idCliente}\" no existe.");
            var clausula = h.T(f, "Cláusula fuente");
            var estadoPlantilla = h.T(f, "Estado de la regla");
            var vigente = estadoPlantilla.StartsWith("Vigente", StringComparison.OrdinalIgnoreCase) || estadoPlantilla.StartsWith("Aprobad", StringComparison.OrdinalIgnoreCase);
            if (vigente && tipo == "Contractual" && (clausula.Length == 0 || clausula.Contains("EJEMPLO", StringComparison.OrdinalIgnoreCase)))
                vigente = false; // RF-MAE-04: sin cláusula fuente no se activa

            var s = await _db.CompromisosSla.FindAsync(new object[] { id }, ct) ?? new CompromisoSla { IdSla = id };
            s.Tipo = tipo;
            s.IdCliente = idCliente;
            s.IdContrato = Nulo(h.T(f, "ID_Contrato"), 40);
            s.TipoItem = Nulo(h.T(f, "Tipo de ticket"), 60);
            s.Prioridad = prioridad;
            s.Compromiso = h.T(f, "Compromiso");
            s.ValorHoras = valor.Value;
            s.Unidad = h.T(f, "Unidad") is { Length: > 0 } u ? Cortar(u, 30) : "Horas calendario";
            s.ClausulaFuente = Nulo(clausula, 300);
            s.VigenteDesde = h.F(f, "Vigente desde");
            s.VigenteHasta = h.F(f, "Vigente hasta");
            s.ValidadoPor = Nulo(h.T(f, "Validado por"), 150);
            s.Estado = vigente ? "Vigente" : "Ejemplo";
            return (s, null);
        });
    }

    private async Task<ResultadoHoja> Servidores(XLWorkbook wb, CancellationToken ct)
    {
        return await Maestro<Servidor>(wb, "MAE_Servidores", "ID_Servidor", ct, async (h, f, id) =>
        {
            var idCliente = h.T(f, "ID_Cliente");
            if (!await _db.Clientes.AnyAsync(c => c.IdCliente == idCliente, ct)) return (null, $"Cliente \"{idCliente}\" no existe.");
            var sla = h.N(f, "SLA de uptime contratado");
            if (sla is null or <= 0) return (null, "Sin SLA de uptime.");
            if (sla <= 1) sla *= 100; // la plantilla lo guarda como fracción (0,999)
            var s = await _db.Servidores.FindAsync(new object[] { id }, ct) ?? new Servidor { IdServidor = id };
            s.IdCliente = idCliente;
            s.Funcion = Nulo(h.T(f, "Función"), 60);
            s.EntornoAws = Nulo(h.T(f, "Entorno AWS"), 20);
            s.SlaUptimePct = Math.Round(sla.Value, 3);
            s.ClausulaFuente = Nulo(h.T(f, "Cláusula fuente"), 300);
            s.ExcluyeMantenimientoPlanificado = h.SiNo(f, "¿Excluye mantenimiento planificado notificado?") ?? true;
            s.Responsable = Nulo(h.T(f, "Responsable"), 150);
            s.Activo = h.SiNo(f, "Activo") ?? true;
            return (s, null);
        });
    }

    /// <summary>Recorre una hoja con encabezados en la fila 1 y hace alta o actualización por ID.</summary>
    private async Task<ResultadoHoja> Maestro<T>(XLWorkbook wb, string hoja, string columnaId, CancellationToken ct,
        Func<Encabezados, int, string, Task<(T? entidad, string? error)>> convertir) where T : class
    {
        var r = new ResultadoHoja { Hoja = hoja };
        if (!wb.TryGetWorksheet(hoja, out var ws)) { r.Rechazos.Add(new(0, "La hoja no existe en el archivo.")); return r; }
        var h = new Encabezados(ws);
        if (!h.Tiene(columnaId)) { r.Rechazos.Add(new(1, $"Falta la columna {columnaId}.")); return r; }

        var vistos = new HashSet<string>();
        var ultima = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (var f = 2; f <= ultima; f++)
        {
            var id = h.T(f, columnaId);
            if (id.Length == 0) continue; // fila vacía
            if (!vistos.Add(id)) { r.Rechazos.Add(new(f, $"ID {id} repetido en la hoja.")); continue; }
            var (e, error) = await convertir(h, f, id);
            if (e is null) { r.Rechazos.Add(new(f, $"{id}: {error}")); continue; }
            var nuevo = _db.Entry(e).State == EntityState.Detached;
            if (nuevo) _db.Add(e);
            try
            {
                await _db.SaveChangesAsync(ct); // por fila, para que una fila mala no impida las demás
                if (nuevo) r.Nuevos++; else r.Actualizados++;
            }
            catch (DbUpdateException ex)
            {
                _db.Entry(e).State = EntityState.Detached;
                r.Rechazos.Add(new(f, $"{id}: no se pudo guardar ({ex.InnerException?.Message ?? ex.Message})."));
            }
        }
        return r;
    }

    // ==================================================================
    // Lectura de celdas
    // ==================================================================
    private sealed class Encabezados
    {
        private readonly IXLWorksheet _ws;
        private readonly Dictionary<string, int> _col = new(StringComparer.OrdinalIgnoreCase);

        public Encabezados(IXLWorksheet ws)
        {
            _ws = ws;
            foreach (var c in ws.Row(1).CellsUsed()) _col.TryAdd(Texto(c), c.Address.ColumnNumber);
        }

        /// <summary>Busca la columna por nombre exacto o, si no, por inicio del nombre (los encabezados traen unidades entre paréntesis).</summary>
        private int? Col(string nombre)
        {
            if (_col.TryGetValue(nombre, out var exacta)) return exacta;
            foreach (var par in _col)
                if (par.Key.StartsWith(nombre, StringComparison.OrdinalIgnoreCase)) return par.Value;
            return null;
        }

        public bool Tiene(string nombre) => Col(nombre) is not null;
        public string T(int fila, string nombre) => Col(nombre) is int c ? Texto(_ws.Cell(fila, c)) : "";
        public decimal? N(int fila, string nombre) => Col(nombre) is int c ? Numero(_ws.Cell(fila, c)) : null;
        public DateOnly? F(int fila, string nombre) => Col(nombre) is int c ? Fecha(_ws.Cell(fila, c)) : null;
        public DateTime? FH(int fila, string nombre) => Col(nombre) is int c ? FechaHora(_ws.Cell(fila, c)) : null;
        public bool? SiNo(int fila, string nombre) => T(fila, nombre) switch { "Sí" or "Si" or "SI" or "SÍ" => true, "No" or "NO" => false, _ => null };
    }

    private static XLCellValue Valor(IXLCell c)
    {
        try { return c.Value; }
        catch { return c.CachedValue; } // fórmula que ClosedXML no sabe calcular: se usa el último valor guardado
    }

    private static string Texto(IXLCell c)
    {
        var v = Valor(c);
        if (v.IsBlank) return "";
        if (v.IsNumber) return v.GetNumber().ToString(Inv);
        if (v.IsBoolean) return v.GetBoolean() ? "Sí" : "No";
        if (v.IsDateTime) return v.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", Inv);
        if (v.IsTimeSpan) return v.GetTimeSpan().ToString(@"hh\:mm", Inv);
        if (v.IsError) return "";
        return v.GetText().Trim();
    }

    private static decimal? Numero(IXLCell c)
    {
        var v = Valor(c);
        if (v.IsNumber) return (decimal)v.GetNumber();
        if (v.IsText && decimal.TryParse(v.GetText().Replace(",", "."), NumberStyles.Number, Inv, out var d)) return d;
        return null;
    }

    private static DateOnly? Fecha(IXLCell c)
    {
        var v = Valor(c);
        if (v.IsDateTime) return DateOnly.FromDateTime(v.GetDateTime());
        if (v.IsNumber && v.GetNumber() > 20000) return DateOnly.FromDateTime(DateTime.FromOADate(v.GetNumber()));
        if (v.IsText && DateOnly.TryParse(v.GetText(), Inv, out var d)) return d;
        return null;
    }

    private static DateTime? FechaHora(IXLCell c)
    {
        var v = Valor(c);
        if (v.IsDateTime) return v.GetDateTime();
        if (v.IsNumber && v.GetNumber() > 20000) return DateTime.FromOADate(v.GetNumber());
        if (v.IsText && DateTime.TryParse(v.GetText(), Inv, DateTimeStyles.None, out var d)) return d;
        return null;
    }

    private static string Hora(IXLCell c)
    {
        var v = Valor(c);
        if (v.IsTimeSpan) return v.GetTimeSpan().ToString(@"hh\:mm", Inv);
        if (v.IsDateTime) return v.GetDateTime().ToString("HH:mm", Inv);
        if (v.IsNumber && v.GetNumber() < 1) return TimeSpan.FromDays(v.GetNumber()).ToString(@"hh\:mm", Inv);
        return Texto(c);
    }

    private async Task<HashSet<string>> Valores(string catalogo, CancellationToken ct) =>
        (await _db.Catalogos.Where(x => x.Catalogo == catalogo).Select(x => x.Valor).ToListAsync(ct)).ToHashSet();

    private static string Cortar(string s, int max) => s.Length > max ? s[..max] : s;
    private static string? Nulo(string s, int max) => s.Length == 0 || s is "N/A" ? null : Cortar(s, max);

    private static string Slug(string s)
    {
        var n = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        n = new string(n.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
        n = Regex.Replace(n, "[^a-z0-9]+", "_").Trim('_');
        return n.Length > 60 ? n[..60] : n;
    }
}
