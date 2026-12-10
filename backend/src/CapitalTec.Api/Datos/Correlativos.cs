using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Datos;

/// <summary>RF-TCK-01 / RN-01: correlativo TCK-00000 con una secuencia de PostgreSQL, a prueba de registros simultáneos.</summary>
public static class Correlativos
{
    /// <summary>Deja la secuencia en el mayor número existente; el siguiente nextval da uno nuevo.</summary>
    public static Task AjustarTicketsAsync(AppDbContext db) =>
        db.Database.ExecuteSqlRawAsync(@"
SELECT setval('core.seq_tickets',
    GREATEST(
        COALESCE((SELECT MAX(CAST(substring(id_ticket from 5) AS integer)) FROM core.tickets WHERE id_ticket ~ '^TCK-[0-9]+$'), 0),
        COALESCE((SELECT MAX(CAST(substring(codigo from 5) AS integer)) FROM core.trabajos WHERE codigo ~ '^TCK-[0-9]+$'), 0),
        1),
    (SELECT COUNT(*) > 0 FROM core.tickets) OR (SELECT COUNT(*) > 0 FROM core.trabajos WHERE codigo ~ '^TCK-[0-9]+$'));");

    public static async Task<string> SiguienteTicketAsync(AppDbContext db, CancellationToken ct)
    {
        var n = await db.Database.SqlQueryRaw<long>("SELECT nextval('core.seq_tickets') AS \"Value\"").SingleAsync(ct);
        return $"TCK-{n:00000}";
    }

    // ------------------------------------------------------------------ MVP 3: PRY-, ACT- y RQ- (RN-01)
    // EF1002: las consultas se arman con nombres fijos de tablas y secuencias escritos en el código, nunca con datos del usuario.
#pragma warning disable EF1002

    private static string Maximo(string tabla, string columna, string prefijo) =>
        $"COALESCE((SELECT MAX(CAST(substring({columna} from {prefijo.Length + 1}) AS bigint)) FROM core.{tabla} WHERE {columna} ~ '^{prefijo}[0-9]+$'), 0)";

    private static Task Ajustar(AppDbContext db, string secuencia, params string[] maximos) =>
        db.Database.ExecuteSqlRawAsync(
            $"SELECT setval('core.{secuencia}', GREATEST(m.v, 1), m.v > 0) FROM (SELECT GREATEST({string.Join(", ", maximos)}) AS v) m;");

    /// <summary>Deja las secuencias de proyectos, actividades y requerimientos en el mayor número existente.</summary>
    public static async Task AjustarProyectosAsync(AppDbContext db)
    {
        await Ajustar(db, "seq_proyectos", Maximo("proyectos", "id_proyecto", "PRY-"));
        await Ajustar(db, "seq_actividades", Maximo("actividades", "id_actividad", "ACT-"), Maximo("trabajos", "codigo", "ACT-"));
        await Ajustar(db, "seq_requerimientos", Maximo("actividades", "id_actividad", "RQ-"), Maximo("trabajos", "codigo", "RQ-"));
    }

    private static Task<long> Siguiente(AppDbContext db, string secuencia, CancellationToken ct) =>
        db.Database.SqlQueryRaw<long>($"SELECT nextval('core.{secuencia}') AS \"Value\"").SingleAsync(ct);

    public static async Task<string> SiguienteProyectoAsync(AppDbContext db, CancellationToken ct) =>
        $"PRY-{await Siguiente(db, "seq_proyectos", ct):000}";

    public static async Task<string> SiguienteActividadAsync(AppDbContext db, CancellationToken ct) =>
        $"ACT-{await Siguiente(db, "seq_actividades", ct):000}";

    public static async Task<string> SiguienteRequerimientoAsync(AppDbContext db, int digitos, CancellationToken ct) =>
        "RQ-" + (await Siguiente(db, "seq_requerimientos", ct)).ToString(new string('0', Math.Clamp(digitos, 3, 9)));

    // ------------------------------------------------------------------ MVP 4: ITM- (RN-01)

    public static Task AjustarItemsAsync(AppDbContext db) =>
        Ajustar(db, "seq_items", Maximo("items", "id_item", "ITM-"), Maximo("trabajos", "codigo", "ITM-"));

    public static async Task<string> SiguienteItemAsync(AppDbContext db, CancellationToken ct) =>
        $"ITM-{await Siguiente(db, "seq_items", ct):0000}";

    // ------------------------------------------------------------------ MVP 4B: EVD- (eventos de disponibilidad)

    public static Task AjustarEventosAsync(AppDbContext db) =>
        Ajustar(db, "seq_eventos_disponibilidad", Maximo("disponibilidad_eventos", "id_evento", "EVD-"));

    public static async Task<string> SiguienteEventoAsync(AppDbContext db, CancellationToken ct) =>
        $"EVD-{await Siguiente(db, "seq_eventos_disponibilidad", ct):0000}";
#pragma warning restore EF1002
}
