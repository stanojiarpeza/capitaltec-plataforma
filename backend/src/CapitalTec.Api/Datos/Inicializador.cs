using System.Security.Cryptography;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Datos;

/// <summary>
/// Prepara la base al arrancar: crea las tablas si no existen, protege la auditoría,
/// crea los roles, el primer administrador y los parámetros base del FSD (RF-MAE-08).
/// </summary>
public static class Inicializador
{
    public static async Task EjecutarAsync(IServiceProvider sp, ILogger log)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // Se crea el esquema desde el modelo. Si la base ya existía (por ejemplo, del MVP anterior),
        // se agregan solo las tablas e índices nuevos. Antes de producción se reemplaza por migraciones.
        if (!await db.Database.EnsureCreatedAsync())
            await EsquemaIncremental.AplicarAsync(db, log);

        // RF-SEG-08 y RF-COR-04: la auditoría es de solo inserción, también a nivel de base de datos
        await db.Database.ExecuteSqlRawAsync(@"
CREATE OR REPLACE FUNCTION core.impedir_cambios_auditoria() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'La auditoría es inalterable: no se puede modificar ni borrar';
END $$;
DROP TRIGGER IF EXISTS tr_auditoria_inalterable ON core.auditoria;
CREATE TRIGGER tr_auditoria_inalterable BEFORE UPDATE OR DELETE ON core.auditoria
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
DROP TRIGGER IF EXISTS tr_auditoria_sin_truncate ON core.auditoria;
CREATE TRIGGER tr_auditoria_sin_truncate BEFORE TRUNCATE ON core.auditoria
    FOR EACH STATEMENT EXECUTE FUNCTION core.impedir_cambios_auditoria();");

        // RF-COR-04: los cortes y el historial de cambios de asignaciones son de solo inserción
        await db.Database.ExecuteSqlRawAsync(@"
CREATE OR REPLACE FUNCTION historico.impedir_cambios() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Los cortes son inalterables: no se pueden modificar ni borrar';
END $$;
DROP TRIGGER IF EXISTS tr_cortes_inalterables ON historico.cortes;
CREATE TRIGGER tr_cortes_inalterables BEFORE UPDATE OR DELETE ON historico.cortes
    FOR EACH ROW EXECUTE FUNCTION historico.impedir_cambios();
DROP TRIGGER IF EXISTS tr_cortes_sin_truncate ON historico.cortes;
CREATE TRIGGER tr_cortes_sin_truncate BEFORE TRUNCATE ON historico.cortes
    FOR EACH STATEMENT EXECUTE FUNCTION historico.impedir_cambios();
DROP TRIGGER IF EXISTS tr_cortes_datos_inalterables ON historico.cortes_datos;
CREATE TRIGGER tr_cortes_datos_inalterables BEFORE UPDATE OR DELETE ON historico.cortes_datos
    FOR EACH ROW EXECUTE FUNCTION historico.impedir_cambios();
DROP TRIGGER IF EXISTS tr_cortes_datos_sin_truncate ON historico.cortes_datos;
CREATE TRIGGER tr_cortes_datos_sin_truncate BEFORE TRUNCATE ON historico.cortes_datos
    FOR EACH STATEMENT EXECUTE FUNCTION historico.impedir_cambios();
DROP TRIGGER IF EXISTS tr_asignaciones_cambios_inalterables ON core.asignaciones_cambios;
CREATE TRIGGER tr_asignaciones_cambios_inalterables BEFORE UPDATE OR DELETE ON core.asignaciones_cambios
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
DROP TRIGGER IF EXISTS tr_tickets_eventos_inalterables ON core.tickets_eventos;
CREATE TRIGGER tr_tickets_eventos_inalterables BEFORE UPDATE OR DELETE ON core.tickets_eventos
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
CREATE SEQUENCE IF NOT EXISTS core.seq_tickets;
DROP TRIGGER IF EXISTS tr_proyectos_lineas_base_inalterables ON core.proyectos_lineas_base;
CREATE TRIGGER tr_proyectos_lineas_base_inalterables BEFORE UPDATE OR DELETE ON core.proyectos_lineas_base
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
DROP TRIGGER IF EXISTS tr_proyectos_eventos_inalterables ON core.proyectos_eventos;
CREATE TRIGGER tr_proyectos_eventos_inalterables BEFORE UPDATE OR DELETE ON core.proyectos_eventos
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
CREATE SEQUENCE IF NOT EXISTS core.seq_proyectos;
CREATE SEQUENCE IF NOT EXISTS core.seq_actividades;
CREATE SEQUENCE IF NOT EXISTS core.seq_requerimientos;
DROP TRIGGER IF EXISTS tr_seguimiento_eventos_inalterables ON core.seguimiento_eventos;
CREATE TRIGGER tr_seguimiento_eventos_inalterables BEFORE UPDATE OR DELETE ON core.seguimiento_eventos
    FOR EACH ROW EXECUTE FUNCTION core.impedir_cambios_auditoria();
CREATE SEQUENCE IF NOT EXISTS core.seq_items;
CREATE SEQUENCE IF NOT EXISTS core.seq_eventos_disponibilidad;");
        // RF-TCK-01: el correlativo continúa después del mayor ID existente (por ejemplo, tras migrar la plantilla)
        await Correlativos.AjustarTicketsAsync(db);
        await Correlativos.AjustarProyectosAsync(db);
        await Correlativos.AjustarItemsAsync(db);
        await Correlativos.AjustarEventosAsync(db);

        // Roles de la sección 7 del FSD
        var rolesMgr = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var r in Roles.Todos)
            if (!await rolesMgr.RoleExistsAsync(r))
                await rolesMgr.CreateAsync(new IdentityRole(r));

        // Primer administrador: la contraseña viene de la configuración (user-secrets o variable de entorno).
        // Si no se define, se genera una al azar y se muestra una sola vez en la consola.
        var usuarios = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        if (!await usuarios.Users.AnyAsync())
        {
            var contrasena = config["Inicial:ContrasenaAdministrador"];
            var generada = string.IsNullOrWhiteSpace(contrasena);
            if (generada) contrasena = GenerarContrasena();

            var admin = new Usuario { UserName = "admin", NombreCompleto = "Administrador de la plataforma", Email = "admin@capitaltec.pe" };
            var res = await usuarios.CreateAsync(admin, contrasena!);
            if (!res.Succeeded)
                throw new InvalidOperationException("No se pudo crear el administrador: " + string.Join(" ", res.Errors.Select(e => e.Description)));
            await usuarios.AddToRoleAsync(admin, Roles.Administrador);

            log.LogWarning("Se creó el usuario 'admin'.{Nota}", generada
                ? $" Contraseña temporal: {contrasena}  (anótela; no se volverá a mostrar)"
                : " Contraseña tomada de la configuración.");
        }

        // Parámetros base de RF-MAE-08 (valores de ejemplo hasta su aprobación). Solo se agregan los que faltan:
        // así, al pasar a un MVP nuevo aparecen sus parámetros sin tocar los que ya se aprobaron.
        var existentes = (await db.Parametros.Select(p => p.Clave).ToListAsync()).ToHashSet();
        var faltantes = ParametrosBase().Where(p => !existentes.Contains(p.Clave)).ToList();
        if (faltantes.Count > 0)
        {
            db.AccionAuditoria = "Inicializar";
            db.Parametros.AddRange(faltantes);
            await db.SaveChangesAsync();
            db.AccionAuditoria = null;
        }
    }

    private static string GenerarContrasena()
    {
        const string letras = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var chars = Enumerable.Range(0, 14).Select(_ => letras[RandomNumberGenerator.GetInt32(letras.Length)]).ToArray();
        return "Ct" + new string(chars) + "#7"; // garantiza mayúscula, minúscula, dígito y símbolo
    }

    public static IEnumerable<Parametro> ParametrosBase() => new[]
    {
        P("horas_sin_calificar", "Horas máximas sin calificar (desde la recepción)", "2", "Número", "h", "Alerta \"Sin calificar\"."),
        P("horas_sin_asignar", "Horas máximas sin asignar (desde la calificación)", "4", "Número", "h", "Alerta \"Sin asignar\"."),
        P("sla_umbral_amarillo", "% de SLA consumido para semáforo amarillo", "0.75", "Porcentaje", null, null),
        P("sla_umbral_rojo", "% de SLA consumido para semáforo rojo", "0.9", "Porcentaje", null, null),
        P("dias_sin_actualizacion", "Días máximos sin actualización", "7", "Número", "días", null),
        P("umbral_calidad_dato", "Umbral de calidad del dato", "0.9", "Porcentaje", null, null),
        P("jornada_inicio", "Inicio de la jornada hábil", "09:00", "Hora", null, "Para el SLA contractual 5×8 hábil."),
        P("jornada_fin", "Fin de la jornada hábil", "17:00", "Hora", null, null),
        P("horas_minimo_registro", "Mínimo de horas por registro (Hoja de Tareas)", "0.5", "Número", "h", null),
        P("horas_incremento_registro", "Incremento de horas por registro (Hoja de Tareas)", "0.25", "Número", "h", null),
        P("cumplimiento_registro_diario", "Cumplimiento mínimo del registro diario", "0.95", "Porcentaje", null, null),
        P("jornada_referencia_horas", "Jornada diaria de referencia", "8", "Número", "h", "Acordado el 30/11/2026.", "Aprobado"),
        P("horas_referencia_mes", "Horas de referencia por especialista en el mes", "160", "Número", "h", "Confirmado por la Gerencia el 02/12/2026.", "Aprobado"),
        P("horas_semanales_estandar", "Horas semanales estándar por persona", "40", "Número", "h", "160 h al mes ÷ 4.", "Aprobado"),
        // MVP 1 · cortes y alertas de especialistas
        P("hora_corte_diario", "Hora del corte diario automático", "23:50", "Hora", null, "RF-COR-01. Hora de Lima."),
        P("umbral_carga_alta", "% de carga desde el que se marca \"Carga alta\"", "0.85", "Porcentaje", null, "Sobre 100 % es sobreasignación (RN-13)."),
        P("umbral_registro_omisiones", "% de registro diario desde el que la situación es \"Con omisiones\" (debajo, \"Crítico\")", "0.8", "Porcentaje", null, "Tablero de Especialistas."),
        P("semanas_carga", "Semanas de la proyección de carga", "6", "Número", "semanas", "RF-ASG-07."),
        // MVP 2 · tickets y SLA
        P("dias_plazo_reapertura", "Días para reabrir un ticket resuelto o cerrado", "15", "Número", "días", "RF-TCK-09. Política por definir."),
        // MVP 3 · proyectos y backlog
        P("formato_id_requerimiento", "Dígitos mínimos del correlativo RQ-", "6", "Número", null, "RN-01. La plantilla usa RQ-102030; el sistema continúa desde el mayor."),
        // MVP 4B · bolsa de horas
        P("bolsa_umbral_casi_agotada", "% de la bolsa desde el que se marca \"Bolsa casi agotada\"", "0.85", "Porcentaje", null, "BOL_Bolsa de la plantilla."),
        P("uptime_umbral_riesgo", "Margen de uptime bajo el cual el servidor está \"En riesgo\"", "0.25", "Porcentaje", null, "RN-16: menor al 25 % del margen permitido."),
        P("retencion_cortes", "Retención de cortes", "Sin límite", "Texto", null, "RF-COR-07: política por definir. Mientras tanto no se elimina ningún corte."),
    };

    private static Parametro P(string clave, string nombre, string valor, string tipo, string? unidad, string? nota, string estado = "Ejemplo") =>
        new() { Clave = clave, Nombre = nombre, Valor = valor, Tipo = tipo, Unidad = unidad, Nota = nota, Estado = estado };
}
