using System.Text.Json;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>
/// MOD-12 · Cortes (RF-COR-01 a 05): guarda una fotografía inalterable de los datos en el esquema histórico.
/// El tablero de un corte se arma desde esa fotografía, así que la cifra es la misma cada vez que se consulta.
/// </summary>
public class ServicioCortes
{
    public const string ClaveEspecialistas = "tablero_especialistas";
    public const string ClaveProyectos = "tablero_proyectos";
    public const string ClaveCalidad = "tablero_calidad";
    public const string ClaveOperacion = "tablero_operacion";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static readonly Dictionary<string, string> ClavesFrente = new()
    {
        ["Infraestructura"] = "tablero_infraestructura",
        ["Mantenimiento y Soporte"] = "tablero_soporte"
    };

    private readonly AppDbContext _db;
    private readonly ServicioEspecialistas _esp;
    private readonly ServicioTickets _tck;
    private readonly ServicioProyectos _pry;
    private readonly ServicioCalidad _cal;
    private readonly ServicioOperacion _op;

    public ServicioCortes(AppDbContext db, ServicioEspecialistas esp, ServicioTickets tck, ServicioProyectos pry, ServicioCalidad cal,
        ServicioOperacion op)
    {
        _op = op;
        _cal = cal;
        _db = db;
        _esp = esp;
        _tck = tck;
        _pry = pry;
    }

    /// <summary>
    /// Crea un corte. Para el mensual, los datos son los del último día del mes cerrado y el mes queda cerrado
    /// para la Hoja de Tareas (RF-HT-08).
    /// </summary>
    public async Task<Corte> CrearAsync(string tipo, DateOnly fechaDatos, string? usuario, string? motivo, string? comite, CancellationToken ct)
    {
        var version = await _db.Cortes.CountAsync(c => c.Tipo == tipo && c.FechaDatos == fechaDatos, ct) + 1;
        var corte = new Corte { Tipo = tipo, FechaDatos = fechaDatos, Version = version, Usuario = usuario, Motivo = motivo, Comite = comite };

        var datos = await _esp.CargarAsync(fechaDatos, ct);
        var baseEsp = _esp.ArmarBase(datos, Calendario.PrimerDia(fechaDatos));
        // MVP 2: tableros de Infraestructura y de Mantenimiento y Soporte, con la hora de Lima del corte
        var ahoraCorte = fechaDatos == Reloj.Hoy() ? Reloj.AhoraLima() : fechaDatos.ToDateTime(new TimeOnly(23, 59, 59));
        var datosTck = await _tck.CargarAsync(ahoraCorte, ct);
        var basesFrente = ClavesFrente.ToDictionary(k => k.Value, k => _tck.ArmarBase(datosTck, k.Key, Calendario.PrimerDia(fechaDatos)));
        // MVP 3: tablero de Proyectos Estratégicos
        var basePry = await _pry.ArmarBaseAsync(await _pry.CargarAsync(fechaDatos, ct), ct);
        // MVP 4: tablero de Calidad y Mejora Continua (ítems, acuerdos y calidad del dato de los tickets)
        var baseCal = ServicioCalidad.ArmarBase(await _cal.CargarAsync(fechaDatos, ct),
            ServicioCalidad.CalidadTickets(datosTck.Tickets.Select(t => ServicioTickets.Fila(t, datosTck))));
        // MVP 4B: disponibilidad (uptime de seis meses) y bolsa mensual de horas
        var baseOp = ServicioOperacion.ArmarBase(await _op.CargarAsync(ahoraCorte, ct), datosTck, fechaDatos);
        corte.Detalle = $"Tablero de Especialistas de {fechaDatos:yyyy-MM}: {baseEsp.Filas.Count} especialistas, " +
                        $"{baseEsp.Asignaciones.Count} asignaciones y {baseEsp.Registros.Count} registros de la Hoja de Tareas. " +
                        $"Tableros de frente: {datosTck.Tickets.Count} tickets. " +
                        $"Proyectos: {basePry.Proyectos.Count} proyectos, backlogs y operaciones con {basePry.Actividades.Count} actividades. " +
                        $"Calidad: {baseCal.Items.Count} ítems y {baseCal.Acuerdos.Count} acuerdos. " +
                        $"Disponibilidad: {baseOp.Eventos.Count} eventos y {baseOp.Uptime.Count} cálculos de uptime; bolsa: {baseOp.Bolsa.Count} filas cliente-mes.";

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        _db.Cortes.Add(corte);
        await _db.SaveChangesAsync(ct);
        _db.CortesDatos.Add(new CorteDato { IdCorte = corte.Id, Clave = ClaveEspecialistas, Datos = JsonSerializer.Serialize(baseEsp, Json) });
        foreach (var (clave, b) in basesFrente)
            _db.CortesDatos.Add(new CorteDato { IdCorte = corte.Id, Clave = clave, Datos = JsonSerializer.Serialize(b, Json) });
        _db.CortesDatos.Add(new CorteDato { IdCorte = corte.Id, Clave = ClaveProyectos, Datos = JsonSerializer.Serialize(basePry, Json) });
        _db.CortesDatos.Add(new CorteDato { IdCorte = corte.Id, Clave = ClaveCalidad, Datos = JsonSerializer.Serialize(baseCal, Json) });
        _db.CortesDatos.Add(new CorteDato { IdCorte = corte.Id, Clave = ClaveOperacion, Datos = JsonSerializer.Serialize(baseOp, Json) });
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return corte;
    }

    public async Task<BaseEspecialistas?> LeerEspecialistasAsync(long idCorte, CancellationToken ct)
    {
        var dato = await _db.CortesDatos.AsNoTracking().FirstOrDefaultAsync(x => x.IdCorte == idCorte && x.Clave == ClaveEspecialistas, ct);
        return dato is null ? null : JsonSerializer.Deserialize<BaseEspecialistas>(dato.Datos, Json);
    }

    public async Task<BaseFrente?> LeerFrenteAsync(long idCorte, string frente, CancellationToken ct)
    {
        var clave = ClavesFrente[frente];
        var dato = await _db.CortesDatos.AsNoTracking().FirstOrDefaultAsync(x => x.IdCorte == idCorte && x.Clave == clave, ct);
        return dato is null ? null : JsonSerializer.Deserialize<BaseFrente>(dato.Datos, Json);
    }

    public async Task<BaseProyectos?> LeerProyectosAsync(long idCorte, CancellationToken ct)
    {
        var dato = await _db.CortesDatos.AsNoTracking().FirstOrDefaultAsync(x => x.IdCorte == idCorte && x.Clave == ClaveProyectos, ct);
        return dato is null ? null : JsonSerializer.Deserialize<BaseProyectos>(dato.Datos, Json);
    }

    public async Task<BaseCalidad?> LeerCalidadAsync(long idCorte, CancellationToken ct)
    {
        var dato = await _db.CortesDatos.AsNoTracking().FirstOrDefaultAsync(x => x.IdCorte == idCorte && x.Clave == ClaveCalidad, ct);
        return dato is null ? null : JsonSerializer.Deserialize<BaseCalidad>(dato.Datos, Json);
    }

    public async Task<BaseOperacion?> LeerOperacionAsync(long idCorte, CancellationToken ct)
    {
        var dato = await _db.CortesDatos.AsNoTracking().FirstOrDefaultAsync(x => x.IdCorte == idCorte && x.Clave == ClaveOperacion, ct);
        return dato is null ? null : JsonSerializer.Deserialize<BaseOperacion>(dato.Datos, Json);
    }

    /// <summary>Un mes está cerrado si ya tiene su corte mensual.</summary>
    public async Task<bool> MesCerradoAsync(DateOnly fecha, CancellationToken ct)
    {
        var fin = Calendario.UltimoDia(fecha);
        return await _db.Cortes.AnyAsync(c => c.Tipo == "Mensual" && c.FechaDatos == fin, ct);
    }
}

/// <summary>
/// RF-COR-01 y RF-COR-02 · Corte diario automático a la hora del parámetro y corte mensual al cierre de cada mes.
/// En AWS lo dispara Amazon EventBridge Scheduler; aquí corre dentro de la API y revisa cada minuto.
/// </summary>
public class ProgramadorCortes : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<ProgramadorCortes> _log;

    public ProgramadorCortes(IServiceProvider sp, ILogger<ProgramadorCortes> log)
    {
        _sp = sp;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        while (!ct.IsCancellationRequested)
        {
            try { await RevisarAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Error al generar un corte programado."); }
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }

    private async Task RevisarAsync(CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cortes = scope.ServiceProvider.GetRequiredService<ServicioCortes>();
        var cfg = await Config.CargarAsync(db, ct);
        var ahora = Reloj.AhoraLima();
        var hoy = DateOnly.FromDateTime(ahora);

        // Corte mensual del mes anterior, si aún no existe y el mes tiene datos
        var finAnterior = Calendario.PrimerDia(hoy).AddDays(-1);
        var inicioAnterior = Calendario.PrimerDia(finAnterior);
        if (!await db.Cortes.AnyAsync(c => c.Tipo == "Mensual" && c.FechaDatos == finAnterior, ct) &&
            await db.HojaTareas.AnyAsync(r => r.Fecha >= inicioAnterior && r.Fecha <= finAnterior, ct))
        {
            var c = await cortes.CrearAsync("Mensual", finAnterior, "sistema", "Cierre del mes", null, ct);
            _log.LogInformation("Corte mensual {Id} de {Mes:yyyy-MM} creado.", c.Id, finAnterior);
        }

        // Corte diario a la hora configurada (hora de Lima)
        var hora = TimeOnly.TryParse(cfg.Texto("hora_corte_diario", "23:50"), out var h) ? h : new TimeOnly(23, 50);
        if (TimeOnly.FromDateTime(ahora) >= hora && !await db.Cortes.AnyAsync(c => c.Tipo == "Diario" && c.FechaDatos == hoy, ct))
        {
            var c = await cortes.CrearAsync("Diario", hoy, "sistema", "Corte diario automático", null, ct);
            _log.LogInformation("Corte diario {Id} del {Dia:yyyy-MM-dd} creado.", c.Id, hoy);
        }
    }
}
