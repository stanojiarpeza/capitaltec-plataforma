using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using CapitalTec.Api.Servicios;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var seg = builder.Configuration.GetSection("Seguridad");

// RF-SEG-01: fuera de desarrollo solo HTTPS. Un ambiente de QA interno sin certificado puede desactivarlo
// con Seguridad__ExigirHttps=false (nunca en producción).
var exigirHttps = !builder.Environment.IsDevelopment() && seg.GetValue("ExigirHttps", true);
var politicaCookie = exigirHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

// RF-SEG-09: la cadena de conexión NO está en appsettings. En desarrollo va en user-secrets;
// en AWS la inyecta el servicio desde AWS Secrets Manager como variable de entorno.
var cadena = builder.Configuration.GetConnectionString("Plataforma");
if (string.IsNullOrWhiteSpace(cadena))
    throw new InvalidOperationException(
        "Falta la cadena de conexión 'Plataforma'. En desarrollo ejecute: " +
        "dotnet user-secrets set \"ConnectionStrings:Plataforma\" \"Host=localhost;Port=5432;Database=capitaltec;Username=postgres;Password=SU_CLAVE\"");

builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(cadena));
builder.Services.AddScoped<Auditor>();
builder.Services.AddScoped<CargaPlantilla>();
// MVP 1: Cuadro de asignación, Hoja de Tareas, tablero de Especialistas, alertas y cortes
builder.Services.AddScoped<ServicioEspecialistas>();
builder.Services.AddScoped<ServicioCortes>();
// MVP 2: tickets, SLA y tableros de Infraestructura y Soporte
builder.Services.AddScoped<ServicioTickets>();
// MVP 3: proyectos, backlog por cliente, operación recurrente y tablero de Proyectos Estratégicos
builder.Services.AddScoped<ServicioProyectos>();
// MVP 4: ítems de Infraestructura y Calidad, acuerdos de comité, agenda y tablero de Calidad
builder.Services.AddScoped<ServicioCalidad>();
builder.Services.AddScoped<ServicioOperacion>();
builder.Services.AddHostedService<ProgramadorCortes>();
// Bot de Telegram para registrar horas (se activa solo si existe Telegram__Token)
builder.Services.AddHttpClient();
builder.Services.AddHostedService<BotTelegram>();
builder.Services.AddSingleton<ServicioCorreo>();
builder.Services.AddScoped<ServicioRecordatorios>();
builder.Services.AddHostedService<ProgramadorRecordatorios>();
builder.Services.AddScoped<ServicioRegistroHoras>();
// No registrar las URL de HttpClient: la de Telegram lleva el token del bot
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

// Identidad: usuarios, roles, bloqueo por intentos fallidos (RF-SEG-06) y MFA por aplicación autenticadora (RF-SEG-02)
builder.Services.AddIdentity<Usuario, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 10;
        o.Password.RequireDigit = true;
        o.Password.RequireUppercase = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireNonAlphanumeric = true;
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = seg.GetValue("IntentosFallidosMaximos", 5);
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(seg.GetValue("MinutosBloqueo", 15));
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddErrorDescriber<MensajesIdentidad>()
    .AddDefaultTokenProviders();

// Si un usuario se desactiva o cambia de rol, su sesión se invalida en menos de 1 minuto
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// Sesión: cookie HttpOnly, SameSite=Strict, expira por inactividad (RF-SEG-05). La API responde 401/403, no redirige.
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "capitaltec.sesion";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = politicaCookie;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(seg.GetValue("MinutosInactividad", 30));
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

// Cookie intermedia entre la contraseña y el segundo factor: dura 5 minutos
builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o =>
{
    o.Cookie.Name = "capitaltec.mfa";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = politicaCookie;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(5);
});

builder.Services.AddAuthorization(Politicas.Registrar);
builder.Services.AddControllers();

// Detrás de CloudFront / balanceador: respetar la IP y el esquema originales para la auditoría
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // En contenedores el proxy (nginx o el balanceador) no es localhost: se confía en la red interna
    if (builder.Configuration.GetValue("Proxy:ConfiarEnRedInterna", false))
    {
#pragma warning disable ASPDEPR005
        o.KnownNetworks.Clear();
#pragma warning restore ASPDEPR005
        o.KnownProxies.Clear();
    }
    // Cantidad de proxies delante de la API (Proxy:Saltos). En QA: nginx del servidor (HTTPS) + nginx del contenedor = 2.
    // Solo debe ser mayor que 1 si el puerto web no es accesible directamente desde internet.
    o.ForwardLimit = builder.Configuration.GetValue("Proxy:Saltos", 1);
});

// Llaves de las cookies de sesión: en contenedores se guardan en un volumen para que un reinicio
// no cierre todas las sesiones (DataProtection__Ruta=/app/llaves)
if (builder.Configuration["DataProtection:Ruta"] is { Length: > 0 } rutaLlaves)
    builder.Services.AddDataProtection().SetApplicationName("CapitalTec.Plataforma")
        .PersistKeysToFileSystem(new DirectoryInfo(rutaLlaves));

var app = builder.Build();

await Inicializador.EjecutarAsync(app.Services, app.Logger);

app.UseForwardedHeaders();
if (exigirHttps)
{
    // RF-SEG-01: solo HTTPS
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
