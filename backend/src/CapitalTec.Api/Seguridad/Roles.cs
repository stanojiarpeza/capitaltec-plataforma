using Microsoft.AspNetCore.Authorization;

namespace CapitalTec.Api.Seguridad;

/// <summary>Roles de la sección 7 del FSD.</summary>
public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Gerencia = "Gerencia";
    public const string Coordinador = "Coordinador";
    public const string LiderFrente = "LiderFrente";
    public const string MesaAyuda = "MesaAyuda";
    public const string Especialista = "Especialista";
    public const string SecretariaComite = "SecretariaComite";

    public static readonly string[] Todos =
        { Administrador, Gerencia, Coordinador, LiderFrente, MesaAyuda, Especialista, SecretariaComite };
}

/// <summary>
/// Políticas de autorización según la matriz de permisos del FSD (sección 7).
/// Se aplican en la API, no solo en la pantalla (RF-SEG-04).
/// </summary>
public static class Politicas
{
    public const string AdministrarUsuarios = nameof(AdministrarUsuarios);
    public const string VerUsuarios = nameof(VerUsuarios);
    public const string VerAuditoria = nameof(VerAuditoria);
    public const string LeerMaestros = nameof(LeerMaestros);
    public const string LeerServicios = nameof(LeerServicios);
    public const string EditarMaestros = nameof(EditarMaestros);
    public const string LeerSla = nameof(LeerSla);
    public const string EditarSla = nameof(EditarSla);
    public const string AprobarSla = nameof(AprobarSla);
    public const string LeerParametros = nameof(LeerParametros);
    public const string EditarParametros = nameof(EditarParametros);
    public const string CargaInicial = nameof(CargaInicial);
    // MVP 1
    public const string LeerTrabajos = nameof(LeerTrabajos);
    public const string EditarTrabajos = nameof(EditarTrabajos);
    public const string LeerAsignaciones = nameof(LeerAsignaciones);
    public const string EditarAsignaciones = nameof(EditarAsignaciones);
    public const string CambiarLineaBase = nameof(CambiarLineaBase);
    public const string HojaTareas = nameof(HojaTareas);
    public const string LeerCapacidad = nameof(LeerCapacidad);
    public const string EditarCapacidad = nameof(EditarCapacidad);
    public const string LeerCortes = nameof(LeerCortes);
    public const string CorteManual = nameof(CorteManual);
    public const string TableroEspecialistas = nameof(TableroEspecialistas);
    public const string Exportar = nameof(Exportar);
    // MVP 2
    public const string LeerTickets = nameof(LeerTickets);
    public const string RegistrarTickets = nameof(RegistrarTickets);
    public const string TablerosFrente = nameof(TablerosFrente);
    // MVP 3
    public const string LeerProyectos = nameof(LeerProyectos);
    public const string TableroProyectos = nameof(TableroProyectos);
    // MVP 4
    public const string LeerItems = nameof(LeerItems);
    public const string LeerAcuerdos = nameof(LeerAcuerdos);
    public const string TableroCalidad = nameof(TableroCalidad);
    // MVP 4B
    public const string LeerDisponibilidad = nameof(LeerDisponibilidad);
    public const string LeerBolsa = nameof(LeerBolsa);
    public const string TableroConsolidado = nameof(TableroConsolidado);

    public static void Registrar(AuthorizationOptions o)
    {
        void Rol(string politica, params string[] roles) => o.AddPolicy(politica, p => p.RequireRole(roles));

        // Usuarios y roles: Admin C, M, L · Gerencia L · Coordinador L
        Rol(AdministrarUsuarios, Roles.Administrador);
        Rol(VerUsuarios, Roles.Administrador, Roles.Gerencia, Roles.Coordinador);
        // Auditoría: Admin L · Gerencia L
        Rol(VerAuditoria, Roles.Administrador, Roles.Gerencia);
        // Maestros: Admin y Coordinador C, M, L · Gerencia, Líder y Mesa L · Especialista solo servicios
        Rol(LeerMaestros, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda);
        Rol(LeerServicios, Roles.Todos);
        Rol(EditarMaestros, Roles.Administrador, Roles.Coordinador);
        // Matriz SLA: Coordinador C, M, L · Gerencia A, L · Admin, Líder y Mesa L · Especialista sin acceso
        Rol(LeerSla, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda);
        Rol(EditarSla, Roles.Coordinador);
        Rol(AprobarSla, Roles.Gerencia);
        // Parámetros y catálogos: Admin y Coordinador C, M, L · el resto L
        Rol(LeerParametros, Roles.Todos);
        Rol(EditarParametros, Roles.Administrador, Roles.Coordinador);
        // Carga inicial desde la plantilla (RF-MAE-09)
        Rol(CargaInicial, Roles.Administrador, Roles.Coordinador);

        // ---------------- MVP 1 ----------------
        // Registro de trabajos (códigos RQ-, ACT-, TCK-, ITM-): lo leen todos; lo mantienen el coordinador y los líderes
        Rol(LeerTrabajos, Roles.Todos);
        Rol(EditarTrabajos, Roles.Administrador, Roles.Coordinador, Roles.LiderFrente);
        // Cuadro de asignación: Admin, Gerencia y Coord L · Líder C, M, L (su frente) · Especialista L (propio)
        Rol(LeerAsignaciones, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.Especialista);
        Rol(EditarAsignaciones, Roles.LiderFrente);
        // RN-07: un cambio de línea base exige acuerdo de comité; lo registra el coordinador
        Rol(CambiarLineaBase, Roles.Coordinador);
        // Hoja de Tareas: Especialista C, M, L (propia) · Líder L, A (su frente) · Coord L, A · Admin y Gerencia L
        Rol(HojaTareas, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.Especialista);
        // Capacidad (ausencias por semana)
        Rol(LeerCapacidad, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente);
        Rol(EditarCapacidad, Roles.Coordinador, Roles.LiderFrente);
        // Cortes: Coord C (manual), L · Admin, Gerencia, Líder y Mesa L
        Rol(LeerCortes, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda);
        Rol(CorteManual, Roles.Coordinador);
        // Tablero de Especialistas: todos menos Mesa de ayuda y Secretaría; el especialista ve lo propio
        Rol(TableroEspecialistas, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.Especialista);
        // Exportaciones: según lo que cada rol puede leer; quedan en la auditoría (RF-TAB-09)
        Rol(Exportar, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda, Roles.Especialista);

        // ---------------- MVP 2 ----------------
        // Tickets: Admin, Gerencia y Coord L · Líder C, M, L (su frente) · Mesa C, M, L · Especialista L (asignados)
        Rol(LeerTickets, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda, Roles.Especialista);
        Rol(RegistrarTickets, Roles.LiderFrente, Roles.MesaAyuda);
        // Tableros de Infraestructura y Soporte: Admin, Gerencia y Coord · Líder (su frente) · Mesa de ayuda
        Rol(TablerosFrente, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda);

        // ---------------- MVP 3 ----------------
        // Proyectos, backlog y línea base: Admin, Coord y Mesa L · Gerencia L, A · Líder C, M, L (su frente) y A en comité ·
        // Especialista L (asignados). Las acciones se validan en el controlador según el frente del proyecto.
        Rol(LeerProyectos, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda, Roles.Especialista);
        // Tablero de Proyectos Estratégicos: Admin, Gerencia y Coord · Líder del frente
        Rol(TableroProyectos, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente);

        // ---------------- MVP 4 ----------------
        // Ítems de Infraestructura y de Calidad: Admin, Gerencia, Coord y Mesa L · Líder C, M, L (su frente) · Especialista L (asignados)
        Rol(LeerItems, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda, Roles.Especialista);
        // Acuerdos de comité: Admin y Gerencia L · Coord C, M, L · Líder C, M, L (su comité) · Secretaría de comité registra acuerdos
        Rol(LeerAcuerdos, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.SecretariaComite);
        // Tablero de Calidad y Mejora Continua: Admin, Gerencia y Coord · Líder del frente
        Rol(TableroCalidad, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente);

        // ---------------- MVP 4B ----------------
        // Eventos de disponibilidad: Admin, Gerencia y Coord L · Líder C, M, L (Infraestructura; se valida en el controlador)
        Rol(LeerDisponibilidad, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente);
        // Bolsa mensual (P-14): quienes ven el tablero de Mantenimiento y Soporte (líder del frente y mesa de ayuda)
        Rol(LeerBolsa, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente, Roles.MesaAyuda);
        // Consolidado: Admin, Gerencia y Coord · Líder de frente (FSD sección 7); el especialista no lo ve (RF-TAB-10)
        Rol(TableroConsolidado, Roles.Administrador, Roles.Gerencia, Roles.Coordinador, Roles.LiderFrente);
    }
}
