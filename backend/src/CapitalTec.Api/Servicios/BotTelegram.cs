using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>
/// Bot de Telegram para registrar horas en la Hoja de Tareas.
/// Consulta a Telegram cada pocos segundos (long polling), así que no necesita HTTPS ni dominio.
/// Aplica las mismas reglas que la pantalla: persona que registra Hoja de Tareas, rol Especialista,
/// mes abierto, sin fechas futuras, mínimo y tramos de horas, código de trabajo existente.
/// Se activa solo si la configuración tiene Telegram:Token (variable de entorno Telegram__Token).
/// </summary>
public class BotTelegram : BackgroundService
{
    private static readonly CultureInfo Pe = CultureInfo.GetCultureInfo("es-PE");
    private static readonly TimeSpan VidaPendiente = TimeSpan.FromMinutes(10);

    private readonly IServiceProvider _sp;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<BotTelegram> _log;
    private readonly string? _token;
    private readonly ConcurrentDictionary<string, Pendiente> _pendientes = new();
    private readonly ConcurrentDictionary<long, (int intentos, DateTime desde)> _intentosVincular = new();
    private string _usuarioBot = "";
    private long _offset;

    /// <summary>Registro esperando confirmación con los botones.</summary>
    private sealed record Pendiente(long TelegramId, string Usuario, string IdPersona, string Nombre, DateOnly Fecha,
        string Codigo, string Titulo, decimal Horas, string Detalle, string? Proyecto, List<string> Opciones, DateTime ExpiraUtc);

    private sealed record Quien(string Usuario, Persona Persona);

    public BotTelegram(IServiceProvider sp, IHttpClientFactory http, IConfiguration cfg, ILogger<BotTelegram> log)
    {
        _sp = sp;
        _http = http;
        _log = log;
        _token = cfg["Telegram:Token"];
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_token))
        {
            _log.LogInformation("Bot de Telegram desactivado: no hay Telegram__Token.");
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(10), ct);
        while (!ct.IsCancellationRequested && _usuarioBot.Length == 0)
        {
            try
            {
                var yo = await LlamarAsync("getMe", new JsonObject(), ct);
                _usuarioBot = yo?["result"]?["username"]?.GetValue<string>() ?? "";
                await LlamarAsync("deleteWebhook", new JsonObject { ["drop_pending_updates"] = false }, ct);
                await LlamarAsync("setMyCommands", new JsonObject
                {
                    ["commands"] = new JsonArray(
                        Comando("horas", "Registrar horas: /horas 3 ACT-039 detalle"),
                        Comando("hoy", "Ver lo que registraste hoy"),
                        Comando("vincular", "Vincular tu cuenta (en privado)"),
                        Comando("ayuda", "Cómo usar el bot"))
                }, ct);
                _log.LogInformation("Bot de Telegram iniciado como @{Bot}.", _usuarioBot);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                _log.LogWarning("No se pudo iniciar el bot de Telegram: {Error}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var r = await LlamarAsync("getUpdates", new JsonObject
                {
                    ["offset"] = _offset,
                    ["timeout"] = 25,
                    ["allowed_updates"] = new JsonArray("message", "callback_query")
                }, ct, TimeSpan.FromSeconds(40));

                if (r?["result"] is JsonArray novedades)
                    foreach (var u in novedades)
                    {
                        if (u is null) continue;
                        _offset = u["update_id"]!.GetValue<long>() + 1;
                        try { await ProcesarAsync(u, ct); }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            _log.LogError(ex, "Error al procesar un mensaje de Telegram.");
                        }
                    }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _log.LogWarning("No se pudo consultar Telegram: {Error}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    // ------------------------------------------------------------------
    // Mensajes y botones
    // ------------------------------------------------------------------

    private async Task ProcesarAsync(JsonNode u, CancellationToken ct)
    {
        if (u["callback_query"] is JsonNode boton)
        {
            await BotonAsync(boton, ct);
            return;
        }

        var m = u["message"];
        var texto = m?["text"]?.GetValue<string>()?.Trim();
        var de = m?["from"];
        if (m is null || de is null || string.IsNullOrEmpty(texto) || !texto.StartsWith('/')) return;

        var chat = m["chat"]!["id"]!.GetValue<long>();
        var privado = m["chat"]!["type"]?.GetValue<string>() == "private";
        var mensaje = m["message_id"]!.GetValue<long>();
        var tg = de["id"]!.GetValue<long>();
        var nombreTg = de["first_name"]?.GetValue<string>();

        var partes = texto.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var comando = partes[0];
        var arroba = comando.IndexOf('@');
        if (arroba >= 0)
        {
            // En un grupo con varios bots, solo atiende los comandos dirigidos a este
            if (!comando[(arroba + 1)..].Equals(_usuarioBot, StringComparison.OrdinalIgnoreCase)) return;
            comando = comando[..arroba];
        }
        var resto = partes.Length > 1 ? partes[1] : "";

        switch (comando.ToLowerInvariant())
        {
            case "/start":
            case "/ayuda":
            case "/help":
                await EnviarAsync(chat, Ayuda(), ct, responderA: privado ? null : mensaje);
                break;
            case "/vincular":
                await VincularAsync(chat, privado, tg, nombreTg, resto, mensaje, ct);
                break;
            case "/horas":
                await HorasAsync(chat, tg, resto, mensaje, ct);
                break;
            case "/hoy":
                await HoyAsync(chat, tg, mensaje, ct);
                break;
            case "/desvincular":
                await DesvincularAsync(chat, privado, tg, mensaje, ct);
                break;
        }
    }

    private string Ayuda() =>
        "<b>Bot de horas · CapitalTec</b>\n\n" +
        "<b>1. Vincula tu cuenta (una sola vez)</b>\n" +
        "En la plataforma, entra a <i>Mi cuenta</i> y genera tu código. Luego escríbeme en privado:\n" +
        "<code>/vincular 123456</code>\n\n" +
        "<b>2. Registra tus horas</b>\n" +
        "<code>/horas 3 ACT-039 importación de suscripciones</code>\n" +
        "<code>/horas ayer 2 TCK-00055 revisión de logs</code>\n" +
        "<code>/horas 18/12 1,5 ADM-01 comité de coordinación</code>\n" +
        "Formato: [ayer o día/mes] horas código detalle. Mínimo 0,5 h, en tramos de 0,25 h.\n\n" +
        "<b>3. Consulta</b>\n" +
        "<code>/hoy</code>: lo que registraste hoy.\n" +
        "<code>/desvincular</code>: quitar la vinculación (en privado).";

    private async Task VincularAsync(long chat, bool privado, long tg, string? nombreTg, string resto, long mensaje, CancellationToken ct)
    {
        if (!privado)
        {
            await EnviarAsync(chat, $"Por seguridad, vincula tu cuenta en un chat privado conmigo: abre @{_usuarioBot} y escribe /vincular con tu código.", ct, responderA: mensaje);
            return;
        }

        if (string.IsNullOrWhiteSpace(resto))
        {
            await EnviarAsync(chat, "Falta el código. Genéralo en <i>Mi cuenta</i> de la plataforma y escribe, por ejemplo: <code>/vincular 123456</code>", ct);
            return;
        }

        // Límite de intentos: 5 cada 10 minutos por cuenta de Telegram
        var ahora = DateTime.UtcNow;
        var (intentos, desde) = _intentosVincular.GetValueOrDefault(tg, (0, ahora));
        if (ahora - desde > TimeSpan.FromMinutes(10)) (intentos, desde) = (0, ahora);
        if (intentos >= 5)
        {
            await EnviarAsync(chat, "Demasiados intentos. Espera 10 minutos y genera un código nuevo en Mi cuenta.", ct);
            return;
        }
        _intentosVincular[tg] = (intentos + 1, desde);

        var codigo = resto.Trim();
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var c = await db.CodigosTelegram.FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
        if (c is null || c.ExpiraEnUtc < ahora)
        {
            await EnviarAsync(chat, "El código no es válido o ya venció. Genera uno nuevo en <i>Mi cuenta</i> de la plataforma; dura 10 minutos.", ct);
            return;
        }

        var usuario = await db.Users.FirstOrDefaultAsync(x => x.UserName == c.Usuario && x.Activo, ct);
        var persona = usuario?.IdPersona is null ? null : await db.Personas.FindAsync(new object[] { usuario.IdPersona }, ct);
        db.CodigosTelegram.Remove(c);
        if (usuario is null || persona is null)
        {
            await db.SaveChangesAsync(ct);
            await EnviarAsync(chat, "Tu usuario no está activo o no está vinculado a una persona del maestro. Consulta con el administrador.", ct);
            return;
        }

        // Un usuario tiene un solo Telegram, y un Telegram un solo usuario
        var previos = await db.VinculosTelegram.Where(v => v.Usuario == usuario.UserName || v.TelegramUserId == tg).ToListAsync(ct);
        db.VinculosTelegram.RemoveRange(previos);
        await db.SaveChangesAsync(ct);

        db.UsuarioExterno = usuario.UserName;
        db.OrigenExterno = "Telegram";
        db.VinculosTelegram.Add(new VinculoTelegram
        {
            TelegramUserId = tg,
            Usuario = usuario.UserName!,
            IdPersona = persona.IdPersona,
            NombreTelegram = nombreTg?.Length > 150 ? nombreTg[..150] : nombreTg
        });
        await db.SaveChangesAsync(ct);
        _intentosVincular.TryRemove(tg, out _);

        await EnviarAsync(chat, $"✅ Listo, <b>{H(persona.Nombre)}</b>. Tu Telegram quedó vinculado.\nYa puedes registrar horas con /horas aquí o en el grupo del equipo.", ct);
    }

    private async Task DesvincularAsync(long chat, bool privado, long tg, long mensaje, CancellationToken ct)
    {
        if (!privado)
        {
            await EnviarAsync(chat, $"Para desvincular tu cuenta, escríbeme en privado: @{_usuarioBot}", ct, responderA: mensaje);
            return;
        }
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var v = await db.VinculosTelegram.Where(x => x.TelegramUserId == tg).ToListAsync(ct);
        db.VinculosTelegram.RemoveRange(v);
        await db.SaveChangesAsync(ct);
        await EnviarAsync(chat, v.Count > 0 ? "Tu Telegram quedó desvinculado." : "Tu Telegram no estaba vinculado.", ct);
    }

    private async Task HorasAsync(long chat, long tg, string resto, long mensaje, CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (quien, problema) = await IdentificarAsync(scope, db, tg, ct);
        if (quien is null)
        {
            await EnviarAsync(chat, problema!, ct, responderA: mensaje);
            return;
        }

        // Formato: [ayer | d/m] horas código detalle
        var t = resto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hoy = Reloj.Hoy();
        var fecha = hoy;
        var i = 0;
        if (t.Length > 0 && t[0].Equals("ayer", StringComparison.OrdinalIgnoreCase))
        {
            fecha = hoy.AddDays(-1);
            i = 1;
        }
        else if (t.Length > 0 && t[0].Contains('/') &&
                 DateOnly.TryParseExact($"{t[0]}/{hoy.Year}", "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
        {
            fecha = f > hoy ? f.AddYears(-1) : f;
            i = 1;
        }

        if (t.Length < i + 3)
        {
            await EnviarAsync(chat, "Formato: <code>/horas 3 ACT-039 detalle del trabajo</code>\nPara otro día: <code>/horas ayer 2 TCK-00055 detalle</code> o <code>/horas 18/12 2 ...</code>", ct, responderA: mensaje);
            return;
        }

        var textoHoras = t[i].TrimEnd('h', 'H').Replace(',', '.');
        if (!decimal.TryParse(textoHoras, NumberStyles.Number, CultureInfo.InvariantCulture, out var horas))
        {
            await EnviarAsync(chat, $"No entendí las horas «{H(t[i])}». Escribe un número, por ejemplo 2 o 1,5.", ct, responderA: mensaje);
            return;
        }
        var codigo = t[i + 1].Trim().ToUpperInvariant();
        var detalle = string.Join(' ', t.Skip(i + 2)).Trim();
        if (detalle.Length > 400) detalle = detalle[..400];

        // Las mismas reglas de la Hoja de Tareas
        var cfg = await Config.CargarAsync(db, ct);
        var cortes = scope.ServiceProvider.GetRequiredService<ServicioCortes>();
        string? error = null;
        if (fecha > hoy) error = "No se registran horas de días futuros.";
        else if (fecha < hoy.AddYears(-1)) error = "La fecha es de hace más de un año.";
        else if (await cortes.MesCerradoAsync(fecha, ct))
            error = $"El mes de {fecha.ToString("MMMM yyyy", Pe)} está cerrado por el corte mensual. Una corrección la autoriza tu líder en la plataforma.";
        else if (!cfg.HorasValidas(horas))
            error = $"Las horas deben ser de {cfg.MinimoRegistro.ToString("0.00", Pe)} como mínimo y en tramos de {cfg.Incremento.ToString("0.00", Pe)} (por ejemplo 0,50; 0,75; 1,00).";
        else if (horas > 24) error = "Un registro no puede superar 24 horas.";
        if (error is not null)
        {
            await EnviarAsync(chat, "⚠️ " + error, ct, responderA: mensaje);
            return;
        }

        var tipo = Reglas.TipoRegistro(codigo);
        string? titulo = null;
        string? idCliente = null;
        if (tipo == "Actividad administrativa")
        {
            titulo = await db.Catalogos.AsNoTracking()
                .Where(c => c.Catalogo == "Actividad administrativa (ADM-)" && c.Valor == codigo && c.Activo)
                .Select(c => c.Descripcion ?? c.Valor).FirstOrDefaultAsync(ct);
            if (titulo is null) error = $"El código {codigo} no existe en el catálogo de actividades administrativas.";
            idCliente = "INTERNO";
        }
        else if (tipo is "Sin código (usar ADM-)" or "Otro código")
            error = "El código debe empezar con ACT-, RQ-, TCK-, ITM- o ADM-. Ejemplo: /horas 3 ACT-039 detalle.";
        else
        {
            var trabajo = await db.Trabajos.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == codigo, ct);
            if (trabajo is null) error = $"El código {codigo} no existe en el registro de trabajos.";
            else
            {
                titulo = trabajo.Titulo;
                idCliente = trabajo.IdCliente;
            }
        }
        if (error is not null || titulo is null)
        {
            await EnviarAsync(chat, "⚠️ " + (error ?? "No encontré ese código."), ct, responderA: mensaje);
            return;
        }

        // Proyecto (producto – cliente): primero el de su asignación; si no, los servicios del cliente del trabajo
        var activos = await db.Servicios.AsNoTracking().Where(s => s.Activo).ToListAsync(ct);
        var asignado = await db.Asignaciones.AsNoTracking()
            .Where(a => a.IdPersona == quien.Persona.IdPersona && a.CodigoTrabajo.ToUpper() == codigo &&
                        a.Estado != "Terminado" && a.Estado != "Cancelado")
            .Select(a => a.Proyecto).FirstOrDefaultAsync(ct);
        var opciones = asignado is not null && activos.Any(s => s.Nombre == asignado)
            ? new List<string> { asignado }
            : activos.Where(s => idCliente is not null && s.IdCliente == idCliente).Select(s => s.Nombre).OrderBy(x => x).ToList();

        if (opciones.Count == 0)
        {
            await EnviarAsync(chat, $"⚠️ No encontré un proyecto (producto – cliente) activo para {codigo}. Regístralo desde la plataforma o pide que agreguen el servicio del cliente.", ct, responderA: mensaje);
            return;
        }
        if (opciones.Count > 8) opciones = opciones.Take(8).ToList();

        Limpiar();
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
        var p = new Pendiente(tg, quien.Usuario, quien.Persona.IdPersona, quien.Persona.Nombre, fecha, codigo, titulo, horas, detalle,
            opciones.Count == 1 ? opciones[0] : null, opciones, DateTime.UtcNow + VidaPendiente);
        _pendientes[id] = p;

        if (p.Proyecto is not null)
            await EnviarAsync(chat, Resumen(p), ct, BotonesConfirmar(id), mensaje);
        else
        {
            var filas = opciones.Select((o, k) => new[] { (o, $"p:{id}:{k}") }).ToList();
            filas.Add(new[] { ("❌ Cancelar", $"no:{id}") });
            await EnviarAsync(chat, Resumen(p) + "\n\n¿A qué proyecto corresponde?", ct, Teclado(filas), mensaje);
        }
    }

    private async Task BotonAsync(JsonNode b, CancellationToken ct)
    {
        var idBoton = b["id"]!.GetValue<string>();
        var dato = b["data"]?.GetValue<string>() ?? "";
        var tg = b["from"]!["id"]!.GetValue<long>();
        var chat = b["message"]?["chat"]?["id"]?.GetValue<long>() ?? 0;
        var mensaje = b["message"]?["message_id"]?.GetValue<long>() ?? 0;

        var partes = dato.Split(':');
        var id = partes.Length > 1 ? partes[1] : "";
        if (!_pendientes.TryGetValue(id, out var p) || p.ExpiraUtc < DateTime.UtcNow)
        {
            _pendientes.TryRemove(id, out _);
            await ResponderBotonAsync(idBoton, "Este registro venció. Envíalo de nuevo.", ct);
            if (chat != 0) await EditarAsync(chat, mensaje, "⌛ Registro vencido. Envíalo de nuevo con /horas.", ct);
            return;
        }
        if (p.TelegramId != tg)
        {
            await ResponderBotonAsync(idBoton, "Solo quien envió el registro puede confirmarlo.", ct);
            return;
        }

        switch (partes[0])
        {
            case "p" when partes.Length > 2 && int.TryParse(partes[2], out var k) && k >= 0 && k < p.Opciones.Count:
                var elegido = p with { Proyecto = p.Opciones[k] };
                _pendientes[id] = elegido;
                await ResponderBotonAsync(idBoton, null, ct);
                await EditarAsync(chat, mensaje, Resumen(elegido), ct, BotonesConfirmar(id));
                break;

            case "no":
                _pendientes.TryRemove(id, out _);
                await ResponderBotonAsync(idBoton, "Cancelado", ct);
                await EditarAsync(chat, mensaje, Resumen(p) + "\n\n❌ <b>Cancelado</b>", ct);
                break;

            case "ok" when p.Proyecto is not null:
                if (!_pendientes.TryRemove(id, out _))
                {
                    await ResponderBotonAsync(idBoton, null, ct);
                    return;
                }
                var resultado = await GuardarAsync(p, ct);
                await ResponderBotonAsync(idBoton, null, ct);
                await EditarAsync(chat, mensaje, Resumen(p) + "\n\n" + resultado, ct);
                break;

            default:
                await ResponderBotonAsync(idBoton, null, ct);
                break;
        }
    }

    private async Task<string> GuardarAsync(Pendiente p, CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (quien, problema) = await IdentificarAsync(scope, db, p.TelegramId, ct);
        if (quien is null || quien.Persona.IdPersona != p.IdPersona) return "⚠️ " + (problema ?? "Tu vinculación cambió. Envía el registro de nuevo.");

        var cortes = scope.ServiceProvider.GetRequiredService<ServicioCortes>();
        if (await cortes.MesCerradoAsync(p.Fecha, ct)) return "⚠️ El mes se cerró mientras confirmabas. Pide la corrección a tu líder.";
        if (!await db.Servicios.AnyAsync(s => s.Nombre == p.Proyecto && s.Activo, ct)) return "⚠️ El proyecto ya no está activo.";

        db.UsuarioExterno = p.Usuario;
        db.OrigenExterno = "Telegram";
        var r = new RegistroTarea
        {
            Fecha = p.Fecha,
            IdPersona = p.IdPersona,
            Proyecto = p.Proyecto!,
            CodigoTrabajo = p.Codigo,
            Detalle = p.Detalle,
            Horas = p.Horas,
            Fuente = "Telegram",
            CreadoPor = p.Usuario
        };
        db.HojaTareas.Add(r);
        await db.SaveChangesAsync(ct);

        var cfg = await Config.CargarAsync(db, ct);
        var total = await db.HojaTareas.Where(x => x.IdPersona == p.IdPersona && x.Fecha == p.Fecha && !x.Anulado).SumAsync(x => x.Horas, ct);
        var dia = p.Fecha == Reloj.Hoy() ? "Hoy" : $"El {p.Fecha.ToString("dd/MM", Pe)}";
        var texto = $"✅ <b>Registrado</b> (HT-{r.Id:000000}). {dia} llevas {N(total)} h.";
        if (total > cfg.Jornada) texto += $"\n⚠️ El día supera la jornada de referencia de {N(cfg.Jornada)} h.";
        return texto;
    }

    private async Task HoyAsync(long chat, long tg, long mensaje, CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (quien, problema) = await IdentificarAsync(scope, db, tg, ct);
        if (quien is null)
        {
            await EnviarAsync(chat, problema!, ct, responderA: mensaje);
            return;
        }
        var hoy = Reloj.Hoy();
        var registros = await db.HojaTareas.AsNoTracking()
            .Where(x => x.IdPersona == quien.Persona.IdPersona && x.Fecha == hoy && !x.Anulado)
            .OrderBy(x => x.Id).ToListAsync(ct);
        if (registros.Count == 0)
        {
            await EnviarAsync(chat, $"<b>{H(quien.Persona.Nombre)}</b>, hoy todavía no registras horas.", ct, responderA: mensaje);
            return;
        }
        var sb = new StringBuilder($"<b>{H(quien.Persona.Nombre)}</b> · hoy {hoy.ToString("dd/MM", Pe)}\n");
        foreach (var r in registros)
            sb.Append($"• {N(r.Horas)} h · {H(r.CodigoTrabajo)} · {H(r.Detalle)}\n");
        sb.Append($"<b>Total: {N(registros.Sum(x => x.Horas))} h</b>");
        await EnviarAsync(chat, sb.ToString(), ct, responderA: mensaje);
    }

    /// <summary>Quién escribe: cuenta vinculada, usuario activo con rol Especialista y persona que registra Hoja de Tareas.</summary>
    private async Task<(Quien? quien, string? problema)> IdentificarAsync(IServiceScope scope, AppDbContext db, long tg, CancellationToken ct)
    {
        var v = await db.VinculosTelegram.AsNoTracking().FirstOrDefaultAsync(x => x.TelegramUserId == tg, ct);
        if (v is null)
            return (null, $"Primero vincula tu cuenta: genera tu código en <i>Mi cuenta</i> de la plataforma y escríbeme en privado /vincular con ese código (@{_usuarioBot}).");
        var usuarios = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var u = await usuarios.FindByNameAsync(v.Usuario);
        if (u is null || !u.Activo) return (null, "Tu usuario de la plataforma no está activo.");
        if (!await usuarios.IsInRoleAsync(u, Roles.Especialista))
            return (null, "Tu usuario no tiene el rol Especialista: solo los especialistas registran Hoja de Tareas.");
        var persona = u.IdPersona is null ? null : await db.Personas.AsNoTracking().FirstOrDefaultAsync(x => x.IdPersona == u.IdPersona, ct);
        if (persona is null || !persona.Activo) return (null, "Tu usuario no está vinculado a una persona activa del maestro.");
        if (!persona.RegistraHojaTareas) return (null, $"{H(persona.Nombre)} no registra Hoja de Tareas según el maestro de personas.");
        return (new Quien(u.UserName!, persona), null);
    }

    private static string Resumen(Pendiente p) =>
        $"📝 <b>{H(p.Nombre)}</b> · {p.Fecha.ToString("dd/MM/yyyy", Pe)}\n" +
        $"{H(p.Codigo)} · {H(p.Titulo)}\n" +
        $"<b>{N(p.Horas)} h</b> · {H(p.Detalle)}" +
        (p.Proyecto is null ? "" : $"\nProyecto: {H(p.Proyecto)}");

    private void Limpiar()
    {
        var ahora = DateTime.UtcNow;
        foreach (var (k, v) in _pendientes)
            if (v.ExpiraUtc < ahora) _pendientes.TryRemove(k, out _);
    }

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
    private static string N(decimal d) => d.ToString("0.##", Pe);

    // ------------------------------------------------------------------
    // API de Telegram
    // ------------------------------------------------------------------

    private static JsonObject Comando(string comando, string descripcion) =>
        new() { ["command"] = comando, ["description"] = descripcion };

    private static JsonObject BotonesConfirmar(string id) =>
        Teclado(new List<(string, string)[]> { new[] { ("✅ Confirmar", $"ok:{id}"), ("❌ Cancelar", $"no:{id}") } });

    private static JsonObject Teclado(List<(string texto, string dato)[]> filas)
    {
        var arreglo = new JsonArray();
        foreach (var f in filas)
        {
            var fila = new JsonArray();
            foreach (var (texto, dato) in f) fila.Add(new JsonObject { ["text"] = texto, ["callback_data"] = dato });
            arreglo.Add(fila);
        }
        return new JsonObject { ["inline_keyboard"] = arreglo };
    }

    private Task EnviarAsync(long chat, string texto, CancellationToken ct, JsonObject? teclado = null, long? responderA = null)
    {
        var b = new JsonObject { ["chat_id"] = chat, ["text"] = texto, ["parse_mode"] = "HTML" };
        if (teclado is not null) b["reply_markup"] = teclado;
        if (responderA is not null) b["reply_parameters"] = new JsonObject { ["message_id"] = responderA.Value, ["allow_sending_without_reply"] = true };
        return LlamarAsync("sendMessage", b, ct);
    }

    private Task EditarAsync(long chat, long mensaje, string texto, CancellationToken ct, JsonObject? teclado = null)
    {
        var b = new JsonObject { ["chat_id"] = chat, ["message_id"] = mensaje, ["text"] = texto, ["parse_mode"] = "HTML" };
        if (teclado is not null) b["reply_markup"] = teclado;
        return LlamarAsync("editMessageText", b, ct);
    }

    private Task ResponderBotonAsync(string id, string? texto, CancellationToken ct)
    {
        var b = new JsonObject { ["callback_query_id"] = id };
        if (texto is not null) b["text"] = texto;
        return LlamarAsync("answerCallbackQuery", b, ct);
    }

    private async Task<JsonNode?> LlamarAsync(string metodo, JsonObject cuerpo, CancellationToken ct, TimeSpan? espera = null)
    {
        var cliente = _http.CreateClient();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(espera ?? TimeSpan.FromSeconds(15));
        using var contenido = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");
        using var resp = await cliente.PostAsync($"https://api.telegram.org/bot{_token}/{metodo}", contenido, limite.Token);
        var texto = await resp.Content.ReadAsStringAsync(limite.Token);
        var nodo = JsonNode.Parse(texto);
        if (!resp.IsSuccessStatusCode || nodo?["ok"]?.GetValue<bool>() != true)
            // Nunca se registra la URL: lleva el token
            throw new InvalidOperationException($"Telegram respondió {(int)resp.StatusCode} en {metodo}: {nodo?["description"]}");
        return nodo;
    }
}
