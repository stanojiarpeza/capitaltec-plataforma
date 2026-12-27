using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Controladores;

/// <summary>
/// Servidor MCP (Model Context Protocol, transporte HTTP «streamable», respuestas JSON) para asistentes de IA
/// como Claude Desktop. Se autentica con un token personal (Authorization: Bearer ctk_...) generado en Mi cuenta
/// y actúa con los permisos de su dueño: cada especialista consulta y registra solo sus horas; líderes,
/// coordinación, gerencia y administración consultan además al equipo (los líderes, solo sus frentes).
/// </summary>
[ApiController]
[Route("api/mcp")]
[AllowAnonymous]
public class McpController : ControllerBase
{
    private const string Fuente = "Claude (MCP)";
    private static readonly string[] Versiones = ["2025-06-18", "2025-03-26", "2024-11-05"];
    private static readonly CultureInfo Pe = CultureInfo.GetCultureInfo("es-PE");

    private readonly AppDbContext _db;
    private readonly UserManager<Usuario> _usuarios;
    private readonly ServicioRegistroHoras _registro;
    private readonly ServicioRecordatorios _recordatorios;
    private readonly ILogger<McpController> _log;

    public McpController(AppDbContext db, UserManager<Usuario> usuarios, ServicioRegistroHoras registro,
        ServicioRecordatorios recordatorios, ILogger<McpController> log)
    {
        _db = db;
        _usuarios = usuarios;
        _registro = registro;
        _recordatorios = recordatorios;
        _log = log;
    }

    private sealed record Sesion(Usuario Usuario, IList<string> Roles)
    {
        public bool VeEquipo => Roles.Any(r => r is Seguridad.Roles.Administrador or Seguridad.Roles.Gerencia
            or Seguridad.Roles.Coordinador or Seguridad.Roles.LiderFrente);
        public bool VeTodo => Roles.Any(r => r is Seguridad.Roles.Administrador or Seguridad.Roles.Gerencia or Seguridad.Roles.Coordinador);
        public bool Registra => Roles.Contains(Seguridad.Roles.Especialista);
    }

    /// <summary>El transporte permite abrir un canal de eventos por GET; este servidor no lo usa.</summary>
    [HttpGet]
    public IActionResult Get() => StatusCode(StatusCodes.Status405MethodNotAllowed);

    [HttpPost]
    public async Task<IActionResult> Post(CancellationToken ct)
    {
        var sesion = await AutenticarAsync(ct);
        if (sesion is null)
            return StatusCode(StatusCodes.Status401Unauthorized,
                new { error = "Token inválido, vencido o revocado. Genera uno nuevo en Mi cuenta de la plataforma." });

        JsonNode? pedido;
        try { pedido = await JsonNode.ParseAsync(Request.Body, cancellationToken: ct); }
        catch (JsonException) { return Ok(Error(null, -32700, "JSON inválido.")); }
        if (pedido is not JsonObject msg) return Ok(Error(null, -32600, "Se esperaba un único mensaje JSON-RPC."));

        var id = msg["id"]?.DeepClone();
        var metodo = msg["method"]?.GetValue<string>();
        if (id is null) return Accepted(); // notificación (p. ej. notifications/initialized): no lleva respuesta

        try
        {
            return metodo switch
            {
                "initialize" => Ok(Resultado(id, Inicializar(msg["params"]))),
                "ping" => Ok(Resultado(id, new JsonObject())),
                "tools/list" => Ok(Resultado(id, new JsonObject { ["tools"] = Herramientas(sesion) })),
                "tools/call" => Ok(Resultado(id, await LlamarAsync(sesion, msg["params"], ct))),
                _ => Ok(Error(id, -32601, $"Método no soportado: {metodo}")),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Error en MCP ({Metodo}) para {Usuario}", metodo, sesion.Usuario.UserName);
            return Ok(Error(id, -32603, "Error interno de la plataforma."));
        }
    }

    // ── Autenticación por token personal ──────────────────────────────────────────

    public static string HashDe(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private async Task<Sesion?> AutenticarAsync(CancellationToken ct)
    {
        var h = Request.Headers.Authorization.ToString();
        if (!h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
        var token = h[7..].Trim();
        if (!token.StartsWith("ctk_") || token.Length > 100) return null;

        var hash = HashDe(token);
        var t = await _db.TokensMcp.FirstOrDefaultAsync(x => x.Hash == hash, ct);
        if (t is null || t.Revocado || t.ExpiraEnUtc < DateTime.UtcNow) return null;
        var u = await _usuarios.FindByNameAsync(t.Usuario);
        if (u is null || !u.Activo) return null;

        // Último uso: se actualiza como máximo una vez por hora para no llenar la auditoría
        if (t.UltimoUsoUtc is null || DateTime.UtcNow - t.UltimoUsoUtc > TimeSpan.FromHours(1))
        {
            t.UltimoUsoUtc = DateTime.UtcNow;
            _db.UsuarioExterno = u.UserName;
            _db.OrigenExterno = Fuente;
            await _db.SaveChangesAsync(ct);
        }
        return new Sesion(u, await _usuarios.GetRolesAsync(u));
    }

    // ── Protocolo ──────────────────────────────────────────────────────────────────

    private static JsonObject Inicializar(JsonNode? p)
    {
        var pedida = p?["protocolVersion"]?.GetValue<string>();
        return new JsonObject
        {
            ["protocolVersion"] = Versiones.Contains(pedida) ? pedida : Versiones[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = "capitaltec-plataforma", ["version"] = "1.0.0" },
            ["instructions"] =
                "Plataforma de gestión de CapitalTec (Lima, Perú; responde en español). Hoja de Tareas: registro diario de horas " +
                "por código de trabajo (ACT-, RQ-, TCK-, ITM- o ADM-) y proyecto (producto – cliente). Mínimo 0,5 h en tramos de 0,25 h. " +
                "Antes de registrar, si no conoces el código usa mis_asignaciones o buscar_codigo. Confirma con el usuario fecha, horas, " +
                "código y detalle antes de llamar a registrar_horas. Las fechas son en hora de Lima.",
        };
    }

    private static JsonObject Resultado(JsonNode id, JsonNode resultado) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = resultado };

    private static JsonObject Error(JsonNode? id, int codigo, string mensaje) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = codigo, ["message"] = mensaje } };

    private static JsonObject Texto(string texto, bool error = false) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = texto }),
        ["isError"] = error,
    };

    private static JsonArray Herramientas(Sesion s)
    {
        var lista = new JsonArray();
        void Agregar(string nombre, string descripcion, JsonObject propiedades, params string[] requeridos) =>
            lista.Add(new JsonObject
            {
                ["name"] = nombre,
                ["description"] = descripcion,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = propiedades,
                    ["required"] = new JsonArray(requeridos.Select(r => (JsonNode)JsonValue.Create(r)!).ToArray()),
                },
            });
        JsonObject Fecha(string d) => new() { ["type"] = "string", ["description"] = d + " Formato AAAA-MM-DD, o «hoy» / «ayer»." };

        if (s.Registra)
        {
            Agregar("mis_horas", "Mis horas registradas en la Hoja de Tareas entre dos fechas (por defecto, la semana actual), por día, y los días hábiles sin registro.",
                new JsonObject { ["desde"] = Fecha("Fecha inicial."), ["hasta"] = Fecha("Fecha final.") });
            Agregar("mis_asignaciones", "Mis asignaciones abiertas: códigos de trabajo, detalle y proyecto. Úsala para saber en qué código registrar.",
                new JsonObject());
            Agregar("registrar_horas",
                "Registra horas en mi Hoja de Tareas. Confirma antes con el usuario. Si el código tiene varios proyectos posibles y no se indica, devuelve la lista para elegir.",
                new JsonObject
                {
                    ["fecha"] = Fecha("Día trabajado."),
                    ["horas"] = new JsonObject { ["type"] = "number", ["description"] = "Horas, mínimo 0,5 y en tramos de 0,25." },
                    ["codigo"] = new JsonObject { ["type"] = "string", ["description"] = "Código de trabajo: ACT-, RQ-, TCK-, ITM- o ADM-." },
                    ["detalle"] = new JsonObject { ["type"] = "string", ["description"] = "Qué se hizo (máximo 400 caracteres)." },
                    ["proyecto"] = new JsonObject { ["type"] = "string", ["description"] = "Proyecto (producto – cliente), solo si hay varias opciones." },
                }, "fecha", "horas", "codigo", "detalle");
        }
        Agregar("buscar_codigo", "Busca códigos de trabajo (actividades, requerimientos, tickets, ítems) y actividades administrativas ADM- por código o texto.",
            new JsonObject { ["texto"] = new JsonObject { ["type"] = "string", ["description"] = "Parte del código o del título." } }, "texto");
        if (s.VeEquipo)
        {
            Agregar("equipo_sin_registro", "Especialistas que no registraron horas en un día hábil (por defecto, el día hábil anterior)." +
                (s.VeTodo ? "" : " Solo de mis frentes."),
                new JsonObject { ["fecha"] = Fecha("Día a revisar.") });
            Agregar("horas_equipo", "Total de horas registradas por persona entre dos fechas (por defecto, el mes actual)." +
                (s.VeTodo ? " Se puede filtrar por frente." : " Solo de mis frentes."),
                new JsonObject
                {
                    ["desde"] = Fecha("Fecha inicial."),
                    ["hasta"] = Fecha("Fecha final."),
                    ["frente"] = new JsonObject { ["type"] = "string", ["description"] = "Frente (opcional)." },
                });
        }
        return lista;
    }

    private async Task<JsonObject> LlamarAsync(Sesion s, JsonNode? p, CancellationToken ct)
    {
        var nombre = p?["name"]?.GetValue<string>() ?? "";
        var a = p?["arguments"] as JsonObject ?? new JsonObject();
        var disponibles = Herramientas(s).Select(x => x!["name"]!.GetValue<string>()).ToHashSet();
        if (!disponibles.Contains(nombre)) return Texto($"La herramienta «{nombre}» no existe o tu rol no la tiene.", true);

        return nombre switch
        {
            "mis_horas" => await MisHorasAsync(s, a, ct),
            "mis_asignaciones" => await MisAsignacionesAsync(s, ct),
            "registrar_horas" => await RegistrarAsync(s, a, ct),
            "buscar_codigo" => await BuscarAsync(a, ct),
            "equipo_sin_registro" => await SinRegistroAsync(s, a, ct),
            "horas_equipo" => await HorasEquipoAsync(s, a, ct),
            _ => Texto("Herramienta no disponible.", true),
        };
    }

    // ── Herramientas ───────────────────────────────────────────────────────────────

    private async Task<JsonObject> MisHorasAsync(Sesion s, JsonObject a, CancellationToken ct)
    {
        var (persona, problema) = await _registro.PersonaQueRegistraAsync(s.Usuario, ct);
        if (persona is null) return Texto(problema!, true);
        var hoy = Reloj.Hoy();
        if (!LeerFecha(a, "desde", Calendario.Lunes(hoy), out var desde, out var e1)) return Texto(e1!, true);
        if (!LeerFecha(a, "hasta", hoy, out var hasta, out var e2)) return Texto(e2!, true);
        if (hasta < desde || hasta.DayNumber - desde.DayNumber > 62) return Texto("El rango debe ser válido y de máximo 62 días.", true);

        var regs = await _db.HojaTareas.AsNoTracking()
            .Where(r => r.IdPersona == persona.IdPersona && r.Fecha >= desde && r.Fecha <= hasta && !r.Anulado)
            .OrderBy(r => r.Fecha).ThenBy(r => r.Id).ToListAsync(ct);
        var cal = await _recordatorios.CalendarioAsync(ct);

        var sb = new StringBuilder($"{persona.Nombre} ({persona.IdPersona}) · del {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}\n");
        foreach (var dia in regs.GroupBy(r => r.Fecha))
        {
            sb.Append($"\n{dia.Key.ToString("dddd dd/MM", Pe)} · {N(dia.Sum(r => r.Horas))} h\n");
            foreach (var r in dia) sb.Append($"  - HT-{r.Id:000000} · {N(r.Horas)} h · {r.CodigoTrabajo} · {r.Proyecto} · {r.Detalle}\n");
        }
        if (regs.Count == 0) sb.Append("\nSin registros en el rango.\n");
        var tope = hasta < hoy ? hasta : hoy.AddDays(-1);
        var faltan = cal.Habiles(desde, tope).Where(d => regs.All(r => r.Fecha != d)).ToList();
        sb.Append($"\nTotal: {N(regs.Sum(r => r.Horas))} h.");
        sb.Append(faltan.Count == 0 ? " Sin días hábiles pendientes." : $" Días hábiles sin registro: {string.Join(", ", faltan.Select(d => d.ToString("ddd dd/MM", Pe)))}.");
        return Texto(sb.ToString());
    }

    private async Task<JsonObject> MisAsignacionesAsync(Sesion s, CancellationToken ct)
    {
        var (persona, problema) = await _registro.PersonaQueRegistraAsync(s.Usuario, ct);
        if (persona is null) return Texto(problema!, true);
        var asg = await _db.Asignaciones.AsNoTracking()
            .Where(x => x.IdPersona == persona.IdPersona && x.Estado != "Terminado" && x.Estado != "Cancelado")
            .OrderBy(x => x.CodigoTrabajo).ToListAsync(ct);
        if (asg.Count == 0) return Texto("No tienes asignaciones abiertas. Usa buscar_codigo para encontrar el código.");
        var sb = new StringBuilder($"Asignaciones abiertas de {persona.Nombre}:\n");
        foreach (var x in asg) sb.Append($"- {x.CodigoTrabajo} · {x.Detalle} · proyecto {x.Proyecto} · {x.Estado}\n");
        return Texto(sb.ToString());
    }

    private async Task<JsonObject> RegistrarAsync(Sesion s, JsonObject a, CancellationToken ct)
    {
        var (persona, problema) = await _registro.PersonaQueRegistraAsync(s.Usuario, ct);
        if (persona is null) return Texto(problema!, true);
        if (!LeerFecha(a, "fecha", null, out var fecha, out var e)) return Texto(e!, true);
        if (!LeerDecimal(a["horas"], out var horas)) return Texto("Indica las horas como número, por ejemplo 2 o 1.5.", true);
        var codigo = Cadena(a["codigo"]);
        var detalle = Cadena(a["detalle"]);
        var proyecto = Cadena(a["proyecto"]);
        if (codigo.Length == 0 || detalle.Length == 0) return Texto("Faltan el código o el detalle.", true);

        var v = await _registro.ValidarAsync(persona, fecha, horas, codigo, ct);
        if (v.Error is not null) return Texto(v.Error, true);
        string elegido;
        if (proyecto.Length > 0)
        {
            var match = v.Proyectos.FirstOrDefault(x => x.Equals(proyecto, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                return Texto($"El proyecto «{proyecto}» no corresponde a {codigo.ToUpperInvariant()}. Opciones: {string.Join("; ", v.Proyectos)}.", true);
            elegido = match;
        }
        else if (v.Proyectos.Count == 1) elegido = v.Proyectos[0];
        else
            return Texto($"{codigo.ToUpperInvariant()} ({v.Titulo}) puede ser de varios proyectos. Pregunta al usuario cuál y vuelve a llamar con «proyecto»: {string.Join("; ", v.Proyectos)}.", true);

        var (r, total, jornada) = await _registro.GuardarAsync(s.Usuario.UserName!, persona, fecha, horas, codigo, elegido, detalle, Fuente, ct);
        var texto = $"Registrado HT-{r.Id:000000}: {N(horas)} h el {fecha.ToString("dddd dd/MM/yyyy", Pe)} en {r.CodigoTrabajo} ({v.Titulo}), proyecto {elegido}. " +
                    $"Total del día: {N(total)} h.";
        if (total > jornada) texto += $" Atención: supera la jornada de referencia de {N(jornada)} h.";
        return Texto(texto);
    }

    private async Task<JsonObject> BuscarAsync(JsonObject a, CancellationToken ct)
    {
        var texto = Cadena(a["texto"]);
        if (texto.Length < 2) return Texto("Escribe al menos 2 caracteres para buscar.", true);
        var patron = "%" + texto.Replace("\\", "").Replace("%", "").Replace("_", "") + "%";
        var trabajos = await _db.Trabajos.AsNoTracking()
            .Where(t => t.Abierto && (EF.Functions.ILike(t.Codigo, patron) || EF.Functions.ILike(t.Titulo, patron)))
            .OrderBy(t => t.Codigo).Take(15).ToListAsync(ct);
        var adm = await _db.Catalogos.AsNoTracking()
            .Where(c => c.Catalogo == "Actividad administrativa (ADM-)" && c.Activo &&
                        (EF.Functions.ILike(c.Valor, patron) || (c.Descripcion != null && EF.Functions.ILike(c.Descripcion, patron))))
            .OrderBy(c => c.Valor).Take(10).ToListAsync(ct);
        if (trabajos.Count == 0 && adm.Count == 0) return Texto($"No encontré códigos abiertos con «{texto}».");
        var sb = new StringBuilder();
        foreach (var t in trabajos) sb.Append($"- {t.Codigo} · {t.Titulo}{(t.IdCliente is null ? "" : $" · cliente {t.IdCliente}")}\n");
        foreach (var c in adm) sb.Append($"- {c.Valor} · {c.Descripcion ?? "actividad administrativa"} (administrativa)\n");
        return Texto(sb.ToString());
    }

    private async Task<JsonObject> SinRegistroAsync(Sesion s, JsonObject a, CancellationToken ct)
    {
        var cal = await _recordatorios.CalendarioAsync(ct);
        if (!LeerFecha(a, "fecha", ServicioRecordatorios.DiaHabilAnterior(cal, Reloj.Hoy()), out var dia, out var e)) return Texto(e!, true);
        if (!cal.EsHabil(dia)) return Texto($"El {dia:dd/MM/yyyy} no es día hábil.");
        var lista = await _recordatorios.PendientesAsync(dia, ct);
        if (!s.VeTodo) lista = lista.Where(x => s.Usuario.Frentes.Contains(x.Frente)).ToList();
        if (lista.Count == 0) return Texto($"Todos registraron horas el {dia.ToString("dddd dd/MM", Pe)}.");
        var sb = new StringBuilder($"Sin registro el {dia.ToString("dddd dd/MM/yyyy", Pe)}: {lista.Count}\n");
        foreach (var x in lista) sb.Append($"- {x.Nombre} ({x.IdPersona}) · {x.Frente}\n");
        return Texto(sb.ToString());
    }

    private async Task<JsonObject> HorasEquipoAsync(Sesion s, JsonObject a, CancellationToken ct)
    {
        var hoy = Reloj.Hoy();
        if (!LeerFecha(a, "desde", Calendario.PrimerDia(hoy), out var desde, out var e1)) return Texto(e1!, true);
        if (!LeerFecha(a, "hasta", hoy, out var hasta, out var e2)) return Texto(e2!, true);
        if (hasta < desde || hasta.DayNumber - desde.DayNumber > 186) return Texto("El rango debe ser válido y de máximo 6 meses.", true);
        var frente = Cadena(a["frente"]);

        var personas = await _db.Personas.AsNoTracking().Where(x => x.Activo && x.RegistraHojaTareas).ToListAsync(ct);
        if (!s.VeTodo) personas = personas.Where(x => s.Usuario.Frentes.Contains(x.Frente)).ToList();
        if (frente.Length > 0) personas = personas.Where(x => x.Frente.Equals(frente, StringComparison.OrdinalIgnoreCase)).ToList();
        var ids = personas.Select(x => x.IdPersona).ToList();
        var sumas = await _db.HojaTareas.AsNoTracking()
            .Where(r => ids.Contains(r.IdPersona) && r.Fecha >= desde && r.Fecha <= hasta && !r.Anulado)
            .GroupBy(r => r.IdPersona).Select(g => new { g.Key, Horas = g.Sum(r => r.Horas), Dias = g.Select(r => r.Fecha).Distinct().Count() })
            .ToDictionaryAsync(x => x.Key, ct);
        var cal = await _recordatorios.CalendarioAsync(ct);
        var habiles = Math.Max(0, cal.DiasHabiles(desde, hasta < hoy ? hasta : hoy));

        var sb = new StringBuilder($"Horas del {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · {habiles} días hábiles\n");
        foreach (var x in personas.OrderBy(x => x.Frente).ThenBy(x => x.Nombre))
        {
            var h = sumas.GetValueOrDefault(x.IdPersona);
            sb.Append($"- {x.Nombre} ({x.Frente}): {N(h?.Horas ?? 0)} h en {h?.Dias ?? 0} días con registro\n");
        }
        if (personas.Count == 0) sb.Append("No hay personas en ese alcance.\n");
        return Texto(sb.ToString());
    }

    // ── Utilidades ─────────────────────────────────────────────────────────────────

    private static bool LeerFecha(JsonObject a, string campo, DateOnly? porDefecto, out DateOnly fecha, out string? error)
    {
        error = null;
        var t = Cadena(a[campo]).ToLowerInvariant();
        var hoy = Reloj.Hoy();
        if (t.Length == 0)
        {
            fecha = porDefecto ?? default;
            if (porDefecto is null) error = $"Falta «{campo}».";
            return porDefecto is not null;
        }
        if (t == "hoy") { fecha = hoy; return true; }
        if (t == "ayer") { fecha = hoy.AddDays(-1); return true; }
        if (DateOnly.TryParseExact(t, new[] { "yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha)) return true;
        error = $"No entendí la fecha «{t}». Usa AAAA-MM-DD.";
        return false;
    }

    private static bool LeerDecimal(JsonNode? n, out decimal valor)
    {
        valor = 0;
        if (n is JsonValue v)
        {
            if (v.TryGetValue(out decimal d)) { valor = d; return true; }
            if (v.TryGetValue(out double x)) { valor = (decimal)x; return true; }
            if (v.TryGetValue(out string? s))
                return decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out valor);
        }
        return false;
    }

    private static string Cadena(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue(out string? s) ? s.Trim() : n?.ToString().Trim() ?? "";

    private static string N(decimal d) => d.ToString("0.##", Pe);
}
