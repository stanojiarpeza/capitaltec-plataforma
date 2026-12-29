using System.Globalization;
using System.Net;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>Un especialista sin horas registradas en un día hábil, con los destinatarios del recordatorio.</summary>
public sealed record PendienteHoras(string IdPersona, string Nombre, string Frente, string? Para, List<string> Copia, bool YaEnviado);

/// <summary>
/// Calcula a quién recordar que registre horas y envía los correos.
/// Para: el especialista (correo del maestro de personas o, si falta, el de su usuario).
/// Copia: los líderes de su frente (jefe inmediato) y la lista fija Correo:CopiaFija (separada por comas);
/// a todos los usuarios con rol Gerencia solo si Correo:CopiarGerencia=true.
/// No se recuerda a quien tiene la semana completa de ausencia en Capacidad.
/// </summary>
public class ServicioRecordatorios
{
    private static readonly CultureInfo Pe = CultureInfo.GetCultureInfo("es-PE");
    private readonly AppDbContext _db;
    private readonly ServicioCorreo _correo;
    private readonly IConfiguration _cfg;

    public ServicioRecordatorios(AppDbContext db, ServicioCorreo correo, IConfiguration cfg)
    {
        _db = db;
        _correo = correo;
        _cfg = cfg;
    }

    public async Task<Calendario> CalendarioAsync(CancellationToken ct) =>
        new(await _db.Feriados.AsNoTracking().Select(f => f.Fecha).ToListAsync(ct));

    /// <summary>Día hábil anterior a <paramref name="hoy"/> (el viernes, si hoy es lunes).</summary>
    public static DateOnly DiaHabilAnterior(Calendario cal, DateOnly hoy)
    {
        var d = hoy.AddDays(-1);
        for (var i = 0; i < 20 && !cal.EsHabil(d); i++) d = d.AddDays(-1);
        return d;
    }

    public async Task<List<PendienteHoras>> PendientesAsync(DateOnly dia, CancellationToken ct)
    {
        var personas = await _db.Personas.AsNoTracking().Where(p => p.Activo && p.RegistraHojaTareas).ToListAsync(ct);
        var conRegistro = (await _db.HojaTareas.AsNoTracking().Where(r => r.Fecha == dia && !r.Anulado)
            .Select(r => r.IdPersona).Distinct().ToListAsync(ct)).ToHashSet();
        var lunes = Calendario.Lunes(dia);
        var ausencias = await _db.Ausencias.AsNoTracking().Where(a => a.Semana == lunes)
            .ToDictionaryAsync(a => a.IdPersona, a => a.HorasAusencia, ct);
        var enviados = (await _db.RecordatoriosHoras.AsNoTracking().Where(r => r.Fecha == dia && r.Enviado)
            .Select(r => r.IdPersona).ToListAsync(ct)).ToHashSet();

        // Usuarios activos con sus roles (pocos: se resuelve en memoria)
        var usuarios = await _db.Users.AsNoTracking().Where(u => u.Activo).ToListAsync(ct);
        var roles = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        bool Tiene(Usuario u, string rol) => roles.Any(x => x.UserId == u.Id && x.Name == rol);
        var correoPersona = (await _db.Personas.AsNoTracking().Where(p => p.Correo != null).ToListAsync(ct))
            .ToDictionary(p => p.IdPersona, p => p.Correo!);
        string? CorreoDe(Usuario u) => Valido(u.Email) ?? (u.IdPersona is not null ? Valido(correoPersona.GetValueOrDefault(u.IdPersona)) : null);

        // Por defecto la copia va al jefe inmediato (líder del frente) y a Correo:CopiaFija.
        // Copiar a todos los usuarios con rol Gerencia solo si Correo:CopiarGerencia=true.
        var gerencia = _cfg.GetValue("Correo:CopiarGerencia", false)
            ? usuarios.Where(u => Tiene(u, Roles.Gerencia)).Select(CorreoDe).OfType<string>().ToList()
            : new List<string>();
        var fija = (_cfg["Correo:CopiaFija"] ?? "").Split(',', ';').Select(Valido).OfType<string>().ToList();

        var lista = new List<PendienteHoras>();
        foreach (var p in personas.OrderBy(p => p.Frente).ThenBy(p => p.Nombre))
        {
            if (conRegistro.Contains(p.IdPersona)) continue;
            if (ausencias.TryGetValue(p.IdPersona, out var h) && p.HorasSemanales > 0 && h >= p.HorasSemanales) continue;

            var para = Valido(p.Correo) ?? usuarios.Where(u => u.IdPersona == p.IdPersona).Select(CorreoDe).OfType<string>().FirstOrDefault();
            var lideres = usuarios.Where(u => Tiene(u, Roles.LiderFrente) && u.Frentes.Contains(p.Frente)).Select(CorreoDe).OfType<string>();
            var copia = lideres.Concat(gerencia).Concat(fija)
                .Where(c => !string.Equals(c, para, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            lista.Add(new PendienteHoras(p.IdPersona, p.Nombre, p.Frente, para, copia, enviados.Contains(p.IdPersona)));
        }
        return lista;
    }

    /// <summary>
    /// Modo prueba (Correo:SoloA): envía ahora todos los recordatorios del día a la dirección de prueba,
    /// sin registrarlos, para que el envío real del día siguiente no se salte a nadie.
    /// </summary>
    public async Task<(int enviados, int fallidos)> EnviarPruebaAsync(DateOnly dia, ILogger log, CancellationToken ct)
    {
        if (_correo.SoloA is null) throw new InvalidOperationException("Solo disponible en modo prueba (Correo:SoloA).");
        int ok = 0, mal = 0;
        foreach (var p in (await PendientesAsync(dia, ct)).Where(x => x.Para is not null).Take(20))
        {
            try { await _correo.EnviarAsync(p.Para!, p.Copia, Asunto(dia), Cuerpo(p, dia), ct); ok++; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                mal++;
                log.LogWarning("Prueba de recordatorio para {Persona}: {Error}", p.IdPersona, ex.Message);
            }
        }
        return (ok, mal);
    }

    /// <summary>Envía los recordatorios del día que falten. Devuelve (enviados, fallidos).</summary>
    public async Task<(int enviados, int fallidos)> EnviarAsync(DateOnly dia, ILogger log, CancellationToken ct)
    {
        int ok = 0, mal = 0;
        foreach (var p in await PendientesAsync(dia, ct))
        {
            if (p.YaEnviado || p.Para is null) continue;
            var fila = await _db.RecordatoriosHoras.FirstOrDefaultAsync(r => r.Fecha == dia && r.IdPersona == p.IdPersona, ct);
            // Hasta 3 intentos, separados por 15 minutos, para no insistir si el SMTP está caído
            if (fila is not null && (fila.Intentos >= 3 || DateTime.UtcNow - fila.UltimoIntentoUtc < TimeSpan.FromMinutes(15))) continue;
            if (fila is null)
            {
                fila = new RecordatorioHoras { Fecha = dia, IdPersona = p.IdPersona };
                _db.RecordatoriosHoras.Add(fila);
            }
            fila.Para = p.Para;
            fila.Copia = Cortar(string.Join(", ", p.Copia), 1000);
            fila.Intentos++;
            fila.UltimoIntentoUtc = DateTime.UtcNow;
            try
            {
                await _correo.EnviarAsync(p.Para, p.Copia, Asunto(dia), Cuerpo(p, dia), ct);
                fila.Enviado = true;
                fila.Error = null;
                ok++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fila.Error = Cortar(ex.Message, 500);
                mal++;
                log.LogWarning("No se pudo enviar el recordatorio de horas a {Persona}: {Error}", p.IdPersona, ex.Message);
            }
            await _db.SaveChangesAsync(ct);
        }
        return (ok, mal);
    }

    public static string Asunto(DateOnly dia) =>
        $"Hoja de Tareas: falta tu registro del {dia.ToString("dddd d'/'MM", Pe)}";

    public string Cuerpo(PendienteHoras p, DateOnly dia)
    {
        var url = _cfg["Correo:UrlPlataforma"];
        var enlace = string.IsNullOrWhiteSpace(url) ? "la plataforma"
            : $"<a href=\"{WebUtility.HtmlEncode(url)}\">la plataforma</a>";
        var bot = _cfg["Telegram:Usuario"];
        var telegram = string.IsNullOrWhiteSpace(bot) ? ""
            : $"<p>También puedes hacerlo por Telegram escribiendo a @{WebUtility.HtmlEncode(bot)}, por ejemplo: " +
              $"<code>/horas {dia.ToString("d'/'M", CultureInfo.InvariantCulture)} 8 ACT-001 detalle</code></p>";
        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222">
            <p>Hola {WebUtility.HtmlEncode(p.Nombre)}:</p>
            <p>No encontramos horas registradas en tu Hoja de Tareas del <b>{dia.ToString("dddd d 'de' MMMM", Pe)}</b>.
            Por favor regístralas hoy en {enlace}.</p>
            {telegram}
            <p style="color:#666;font-size:12px">Mensaje automático de la Plataforma CapitalTec. Con copia a tu jefe inmediato y a gerencia.
            Si ese día estuviste de vacaciones o con licencia, pide a tu líder que lo registre en Capacidad.</p>
            </div>
            """;
    }

    private static string? Valido(string? c) =>
        string.IsNullOrWhiteSpace(c) || !c.Contains('@') ? null : c.Trim();

    private static string Cortar(string s, int n) => s.Length <= n ? s : s[..n];
}

/// <summary>
/// Envía cada día hábil, desde la hora del parámetro hora_recordatorio_horas (por defecto 06:00, hora de Lima)
/// y hasta el mediodía, el recordatorio por el día hábil anterior.
/// </summary>
public class ProgramadorRecordatorios : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ServicioCorreo _correo;
    private readonly ILogger<ProgramadorRecordatorios> _log;

    public ProgramadorRecordatorios(IServiceProvider sp, ServicioCorreo correo, ILogger<ProgramadorRecordatorios> log)
    {
        _sp = sp;
        _correo = correo;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_correo.Activo)
        {
            _log.LogInformation("Recordatorio de horas desactivado: no hay Correo__Servidor.");
            return;
        }
        _log.LogInformation("Recordatorio de horas activo{Prueba}.", _correo.SoloA is null ? "" : " en modo prueba (solo a Correo__SoloA)");

        await Task.Delay(TimeSpan.FromSeconds(30), ct);
        while (!ct.IsCancellationRequested)
        {
            try { await RevisarAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Error en el recordatorio de horas."); }
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }

    private async Task RevisarAsync(CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var srv = scope.ServiceProvider.GetRequiredService<ServicioRecordatorios>();
        var cfg = await Config.CargarAsync(db, ct);
        var ahora = Reloj.AhoraLima();
        var hoy = DateOnly.FromDateTime(ahora);
        var cal = await srv.CalendarioAsync(ct);
        if (!cal.EsHabil(hoy)) return;

        var desde = TimeOnly.TryParse(cfg.Texto("hora_recordatorio_horas", "06:00"), out var h) ? h : new TimeOnly(6, 0);
        var hora = TimeOnly.FromDateTime(ahora);
        if (hora < desde || hora >= new TimeOnly(12, 0)) return;

        var dia = ServicioRecordatorios.DiaHabilAnterior(cal, hoy);
        var (ok, mal) = await srv.EnviarAsync(dia, _log, ct);
        if (ok + mal > 0)
            _log.LogInformation("Recordatorios de horas del {Dia:yyyy-MM-dd}: {Ok} enviados, {Mal} con error.", dia, ok, mal);
    }
}
