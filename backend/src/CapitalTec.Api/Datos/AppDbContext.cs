using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CapitalTec.Api.Dominio;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CapitalTec.Api.Datos;

public class AppDbContext : IdentityDbContext<Usuario>
{
    private readonly IHttpContextAccessor _http;

    public AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor http) : base(options)
    {
        _http = http;
    }

    public DbSet<Persona> Personas => Set<Persona>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Servicio> Servicios => Set<Servicio>();
    public DbSet<CompromisoSla> CompromisosSla => Set<CompromisoSla>();
    public DbSet<Servidor> Servidores => Set<Servidor>();
    public DbSet<Feriado> Feriados => Set<Feriado>();
    public DbSet<ValorCatalogo> Catalogos => Set<ValorCatalogo>();
    public DbSet<Parametro> Parametros => Set<Parametro>();
    public DbSet<CeldaMatrizPrioridad> MatrizPrioridad => Set<CeldaMatrizPrioridad>();
    public DbSet<HorasPorEstado> HorasPorEstado => Set<HorasPorEstado>();
    public DbSet<PlazoRemediacion> PlazosRemediacion => Set<PlazoRemediacion>();
    public DbSet<EventoAuditoria> Auditoria => Set<EventoAuditoria>();

    // MVP 1
    public DbSet<Trabajo> Trabajos => Set<Trabajo>();
    public DbSet<Asignacion> Asignaciones => Set<Asignacion>();
    public DbSet<CambioAsignacion> CambiosAsignacion => Set<CambioAsignacion>();
    public DbSet<RegistroTarea> HojaTareas => Set<RegistroTarea>();
    public DbSet<AusenciaSemanal> Ausencias => Set<AusenciaSemanal>();
    public DbSet<Corte> Cortes => Set<Corte>();
    public DbSet<CorteDato> CortesDatos => Set<CorteDato>();

    // MVP 2
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<PausaTicket> PausasTicket => Set<PausaTicket>();
    public DbSet<EventoTicket> EventosTicket => Set<EventoTicket>();
    public DbSet<VinculoTicket> VinculosTicket => Set<VinculoTicket>();

    // MVP 3
    public DbSet<Proyecto> Proyectos => Set<Proyecto>();
    public DbSet<Actividad> Actividades => Set<Actividad>();
    public DbSet<LineaBase> LineasBase => Set<LineaBase>();
    public DbSet<EventoProyecto> EventosProyecto => Set<EventoProyecto>();

    // MVP 4
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Acuerdo> Acuerdos => Set<Acuerdo>();
    public DbSet<EventoSeguimiento> EventosSeguimiento => Set<EventoSeguimiento>();
    public DbSet<EventoDisponibilidad> EventosDisponibilidad => Set<EventoDisponibilidad>();

    // Bot de Telegram: registro de horas
    public DbSet<VinculoTelegram> VinculosTelegram => Set<VinculoTelegram>();
    public DbSet<CodigoTelegram> CodigosTelegram => Set<CodigoTelegram>();
    public DbSet<RecordatorioHoras> RecordatoriosHoras => Set<RecordatorioHoras>();
    public DbSet<TokenMcp> TokensMcp => Set<TokenMcp>();

    /// <summary>Acción con la que se registran los cambios del próximo SaveChanges (por defecto Crear o Modificar).</summary>
    public string? AccionAuditoria { get; set; }

    /// <summary>Usuario y origen de los cambios hechos fuera de una petición web (bot de Telegram), para la auditoría.</summary>
    public string? UsuarioExterno { get; set; }
    public string? OrigenExterno { get; set; }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.HasDefaultSchema("core");

        // Identity con nombres en español
        b.Entity<Usuario>().ToTable("usuarios");
        b.Entity<IdentityRole>().ToTable("roles");
        b.Entity<IdentityUserRole<string>>().ToTable("usuarios_roles");
        b.Entity<IdentityUserClaim<string>>().ToTable("usuarios_claims");
        b.Entity<IdentityUserLogin<string>>().ToTable("usuarios_logins");
        b.Entity<IdentityUserToken<string>>().ToTable("usuarios_tokens");
        b.Entity<IdentityRoleClaim<string>>().ToTable("roles_claims");

        b.Entity<Persona>().ToTable("personas");
        b.Entity<Cliente>().ToTable("clientes");
        b.Entity<Servicio>(e =>
        {
            e.ToTable("servicios");
            e.HasOne<Cliente>().WithMany().HasForeignKey(x => x.IdCliente).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CompromisoSla>().ToTable("compromisos_sla");
        b.Entity<Servidor>(e =>
        {
            e.ToTable("servidores");
            e.HasOne<Cliente>().WithMany().HasForeignKey(x => x.IdCliente).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Feriado>().ToTable("feriados");
        b.Entity<ValorCatalogo>(e =>
        {
            e.ToTable("catalogos");
            e.HasIndex(x => new { x.Catalogo, x.Valor }).IsUnique();
        });
        b.Entity<Parametro>().ToTable("parametros");
        b.Entity<CeldaMatrizPrioridad>(e =>
        {
            e.ToTable("matriz_prioridad");
            e.HasIndex(x => new { x.Impacto, x.Urgencia }).IsUnique();
        });
        b.Entity<HorasPorEstado>().ToTable("horas_por_estado");
        b.Entity<PlazoRemediacion>().ToTable("plazos_remediacion");
        b.Entity<EventoAuditoria>(e =>
        {
            e.ToTable("auditoria");
            e.Property(x => x.ValoresAnteriores).HasColumnType("jsonb");
            e.Property(x => x.ValoresNuevos).HasColumnType("jsonb");
            e.HasIndex(x => x.FechaUtc);
        });

        b.Entity<VinculoTelegram>(e =>
        {
            e.ToTable("telegram_vinculos");
            e.HasIndex(x => x.Usuario).IsUnique();
        });
        b.Entity<CodigoTelegram>().ToTable("telegram_codigos");
        b.Entity<RecordatorioHoras>(e =>
        {
            e.ToTable("recordatorios_horas");
            e.HasIndex(x => new { x.Fecha, x.IdPersona }).IsUnique();
        });
        b.Entity<TokenMcp>(e =>
        {
            e.ToTable("tokens_mcp");
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasIndex(x => x.Usuario);
        });

        // MVP 1 · Cuadro de asignación, Hoja de Tareas, capacidad y cortes
        b.Entity<Trabajo>(e =>
        {
            e.ToTable("trabajos");
            e.HasIndex(x => x.Abierto);
        });
        b.Entity<Asignacion>(e =>
        {
            e.ToTable("asignaciones");
            e.HasOne<Persona>().WithMany().HasForeignKey(x => x.IdPersona).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Servicio>().WithMany().HasForeignKey(x => x.Proyecto).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Trabajo>().WithMany().HasForeignKey(x => x.CodigoTrabajo).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdPersona, x.CodigoTrabajo });
        });
        b.Entity<CambioAsignacion>(e =>
        {
            e.ToTable("asignaciones_cambios");
            e.HasIndex(x => x.IdAsignacion);
        });
        b.Entity<RegistroTarea>(e =>
        {
            e.ToTable("hoja_tareas");
            e.HasOne<Persona>().WithMany().HasForeignKey(x => x.IdPersona).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Servicio>().WithMany().HasForeignKey(x => x.Proyecto).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdPersona, x.Fecha });
            e.HasIndex(x => x.CodigoTrabajo);
        });
        b.Entity<AusenciaSemanal>(e =>
        {
            e.ToTable("capacidad_ausencias");
            e.HasKey(x => new { x.Semana, x.IdPersona });
            e.HasOne<Persona>().WithMany().HasForeignKey(x => x.IdPersona).OnDelete(DeleteBehavior.Restrict);
        });
        // RF-COR-04: los cortes viven en el esquema histórico, de solo inserción
        b.Entity<Corte>(e =>
        {
            e.ToTable("cortes", "historico");
            e.HasIndex(x => new { x.Tipo, x.FechaDatos });
        });
        b.Entity<CorteDato>(e =>
        {
            e.ToTable("cortes_datos", "historico");
            e.Property(x => x.Datos).HasColumnType("jsonb");
            e.HasOne<Corte>().WithMany().HasForeignKey(x => x.IdCorte).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdCorte, x.Clave }).IsUnique();
        });

        // MVP 2 · Tickets y SLA
        b.Entity<Ticket>(e =>
        {
            e.ToTable("tickets");
            e.HasOne<Cliente>().WithMany().HasForeignKey(x => x.IdCliente).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Estado);
            e.HasIndex(x => x.Frente);
            e.HasIndex(x => x.FechaRecepcionUtc);
        });
        b.Entity<PausaTicket>(e =>
        {
            e.ToTable("tickets_pausas");
            e.HasOne<Ticket>().WithMany().HasForeignKey(x => x.IdTicket).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<EventoTicket>(e =>
        {
            e.ToTable("tickets_eventos");
            e.HasOne<Ticket>().WithMany().HasForeignKey(x => x.IdTicket).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.IdTicket);
        });
        b.Entity<VinculoTicket>(e =>
        {
            e.ToTable("tickets_vinculos");
            e.HasOne<Ticket>().WithMany().HasForeignKey(x => x.IdTicket).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdTicket, x.TipoItem, x.IdItem }).IsUnique();
        });

        // MVP 3 · Proyectos, backlog por cliente y operación recurrente
        b.Entity<Proyecto>(e =>
        {
            e.ToTable("proyectos");
            e.HasIndex(x => x.Estado);
            e.HasIndex(x => x.IdCliente);
        });
        b.Entity<Actividad>(e =>
        {
            e.ToTable("actividades");
            e.HasOne<Proyecto>().WithMany().HasForeignKey(x => x.IdProyecto).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.IdProyecto);
        });
        b.Entity<LineaBase>(e =>
        {
            e.ToTable("proyectos_lineas_base");
            e.HasOne<Proyecto>().WithMany().HasForeignKey(x => x.IdProyecto).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdProyecto, x.Version });
        });
        b.Entity<EventoProyecto>(e =>
        {
            e.ToTable("proyectos_eventos");
            e.HasOne<Proyecto>().WithMany().HasForeignKey(x => x.IdProyecto).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.IdProyecto);
            e.HasIndex(x => x.IdActividad);
        });

        // MVP 4 · Ítems de Infraestructura y Calidad, acuerdos de comité
        b.Entity<Item>(e =>
        {
            e.ToTable("items");
            e.HasIndex(x => x.Frente);
            e.HasIndex(x => x.Estado);
        });
        b.Entity<Acuerdo>(e =>
        {
            e.ToTable("acuerdos");
            e.HasIndex(x => x.Comite);
        });
        b.Entity<EventoSeguimiento>(e =>
        {
            e.ToTable("seguimiento_eventos");
            e.HasIndex(x => new { x.Entidad, x.IdRef });
        });

        b.Entity<EventoDisponibilidad>(e =>
        {
            e.ToTable("disponibilidad_eventos");
            e.HasOne<Servidor>().WithMany().HasForeignKey(x => x.IdServidor).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.IdServidor, x.InicioUtc });
        });

        // Montos y horas con 2 decimales; porcentajes de uptime con 3
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
            p.SetColumnType(p.Name == nameof(Servidor.SlaUptimePct) ? "numeric(6,3)"
                : p.Name is nameof(Actividad.PctAvance) ? "numeric(7,4)" : "numeric(10,2)");

        // Columnas, claves e índices en snake_case (convención de PostgreSQL)
        foreach (var t in b.Model.GetEntityTypes())
        {
            foreach (var p in t.GetProperties()) p.SetColumnName(Snake(p.GetColumnName()));
            foreach (var k in t.GetKeys()) k.SetName(Snake(k.GetName() ?? "pk_" + t.GetTableName()));
            foreach (var fk in t.GetForeignKeys()) fk.SetConstraintName(Snake(fk.GetConstraintName() ?? "fk_" + t.GetTableName()));
            foreach (var ix in t.GetIndexes()) ix.SetDatabaseName(Snake(ix.GetDatabaseName() ?? "ix_" + t.GetTableName()));
        }
    }

    private static string Snake(string nombre)
    {
        var sb = new StringBuilder(nombre.Length + 8);
        for (var i = 0; i < nombre.Length; i++)
        {
            var c = nombre[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && nombre[i - 1] != '_' && (char.IsLower(nombre[i - 1]) || (i + 1 < nombre.Length && char.IsLower(nombre[i + 1]))))
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Auditoría automática de los maestros (RF-SEG-07): valor anterior y nuevo
    // ------------------------------------------------------------------
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var cambios = ChangeTracker.Entries()
            .Where(e => e.Entity is IAuditable && (e.State == EntityState.Added || e.State == EntityState.Modified))
            .Select(e => new
            {
                Entrada = e,
                Accion = AccionAuditoria ?? (e.State == EntityState.Added ? "Crear" : "Modificar"),
                Anteriores = e.State == EntityState.Modified ? Valores(e, original: true, soloCambiados: true) : null,
                Nuevos = Valores(e, original: false, soloCambiados: e.State == EntityState.Modified)
            })
            .Where(c => c.Nuevos != null)
            .ToList();

        var filas = await base.SaveChangesAsync(ct);
        if (cambios.Count == 0) return filas;

        var (usuario, roles, origen) = QuienYDesdeDonde();
        foreach (var c in cambios)
        {
            var clave = c.Entrada.Metadata.FindPrimaryKey()!.Properties
                .Select(p => Convert.ToString(c.Entrada.Property(p.Name).CurrentValue, System.Globalization.CultureInfo.InvariantCulture));
            Auditoria.Add(new EventoAuditoria
            {
                Usuario = usuario,
                Roles = roles,
                Origen = origen,
                Accion = c.Accion,
                Entidad = c.Entrada.Metadata.ClrType.Name,
                EntidadId = string.Join("|", clave),
                ValoresAnteriores = c.Anteriores,
                ValoresNuevos = c.Nuevos
            });
        }
        await base.SaveChangesAsync(ct);
        return filas;
    }

    private static string? Valores(EntityEntry e, bool original, bool soloCambiados)
    {
        var d = new Dictionary<string, object?>();
        foreach (var p in e.Properties)
        {
            if (soloCambiados && !p.IsModified) continue;
            if (soloCambiados && Equals(p.OriginalValue, p.CurrentValue)) continue;
            d[p.Metadata.Name] = original ? p.OriginalValue : p.CurrentValue;
        }
        return d.Count == 0 ? null : JsonSerializer.Serialize(d);
    }

    public (string? usuario, string? roles, string? origen) QuienYDesdeDonde()
    {
        var ctx = _http.HttpContext;
        // Bot (sin petición HTTP) o MCP (petición con token, sin sesión de cookie): se audita a nombre del usuario dueño
        if (UsuarioExterno is not null && ctx?.User?.Identity?.IsAuthenticated != true)
            return (UsuarioExterno, null, ctx is null ? OrigenExterno : $"{OrigenExterno} {ctx.Connection.RemoteIpAddress}");
        var u = ctx?.User;
        var nombre = u?.Identity?.IsAuthenticated == true ? u.Identity!.Name : null;
        var roles = u?.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToList();
        return (nombre, roles is { Count: > 0 } ? string.Join(",", roles) : null, ctx?.Connection.RemoteIpAddress?.ToString());
    }
}
