using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CapitalTec.Api.Datos;

/// <summary>
/// Agrega a una base existente las tablas e índices nuevos del modelo (por ejemplo, al pasar del MVP 0 al MVP 1),
/// sin tocar los datos. No cambia columnas de tablas existentes: para eso, antes de producción, se pasará a migraciones.
/// </summary>
public static class EsquemaIncremental
{
    // Errores "ya existe" de PostgreSQL: tabla, objeto, esquema, columna, índice
    private static readonly HashSet<string> YaExiste = new() { "42P07", "42710", "42P06", "42701", "42P16" };

    public static async Task AplicarAsync(AppDbContext db, ILogger log)
    {
        var script = db.Database.GenerateCreateScript();
        var sentencias = Regex.Split(script, @"\r?\n\s*\r?\n")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0);

        var nuevas = 0;
        foreach (var original in sentencias)
        {
            var sql = Regex.Replace(original, @"^CREATE TABLE (?!IF NOT EXISTS)", "CREATE TABLE IF NOT EXISTS ");
            sql = Regex.Replace(sql, @"^CREATE (UNIQUE )?INDEX (?!IF NOT EXISTS)", "CREATE $1INDEX IF NOT EXISTS ");
            try
            {
                // ExecuteSqlRaw interpreta las llaves como parámetros: se escapan
                await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}"));
                if (original.StartsWith("CREATE TABLE")) nuevas++;
            }
            catch (PostgresException ex) when (YaExiste.Contains(ex.SqlState))
            {
                // ya estaba creado
            }
        }
        log.LogInformation("Esquema revisado: se verificaron {N} tablas (las existentes no se modifican).", nuevas);
    }
}
