-- Limpieza de datos antes de cargar la plantilla final.
-- BORRA: maestros (personas, clientes, servicios, SLA, servidores, catálogos), trabajos,
--        proyectos, actividades, asignaciones, Hoja de Tareas, capacidad, tickets, ítems,
--        acuerdos, disponibilidad, cortes mensuales y vínculos de Telegram.
-- CONSERVA: usuarios, roles, MFA, auditoría, parámetros, feriados, matriz de prioridad,
--           horas por estado y plazos de remediación.
-- Hacer SIEMPRE un respaldo antes. Si algo falla, no se borra nada (todo va en una transacción).
\set ON_ERROR_STOP on
BEGIN;

-- Los cortes mensuales están protegidos contra TRUNCATE; se desactiva la protección solo dentro de esta transacción.
ALTER TABLE historico.cortes      DISABLE TRIGGER tr_cortes_sin_truncate;
ALTER TABLE historico.cortes_datos DISABLE TRIGGER tr_cortes_datos_sin_truncate;

TRUNCATE TABLE
    historico.cortes_datos, historico.cortes,
    core.hoja_tareas, core.capacidad_ausencias,
    core.asignaciones_cambios, core.asignaciones,
    core.tickets_eventos, core.tickets_pausas, core.tickets_vinculos, core.tickets,
    core.proyectos_eventos, core.proyectos_lineas_base, core.actividades, core.proyectos,
    core.seguimiento_eventos, core.acuerdos, core.items,
    core.disponibilidad_eventos,
    core.trabajos,
    core.telegram_codigos, core.telegram_vinculos,
    core.compromisos_sla, core.servidores, core.servicios, core.clientes,
    core.personas, core.catalogos
RESTART IDENTITY;

ALTER TABLE historico.cortes      ENABLE TRIGGER tr_cortes_sin_truncate;
ALTER TABLE historico.cortes_datos ENABLE TRIGGER tr_cortes_datos_sin_truncate;

COMMIT;

-- Comprobación: todo debe salir en 0, salvo usuarios.
SELECT 'personas' AS tabla, count(*) FROM core.personas
UNION ALL SELECT 'clientes', count(*) FROM core.clientes
UNION ALL SELECT 'trabajos', count(*) FROM core.trabajos
UNION ALL SELECT 'hoja_tareas', count(*) FROM core.hoja_tareas
UNION ALL SELECT 'tickets', count(*) FROM core.tickets
UNION ALL SELECT 'cortes', count(*) FROM historico.cortes
UNION ALL SELECT 'usuarios (se conservan)', count(*) FROM core.usuarios;
