using System.Globalization;

namespace CapitalTec.Api.Servicios;

// =====================================================================================
// MOD-13 · Tablero Consolidado (P-16, RF-TAB-05). No tiene datos propios: cada cifra se calcula
// con los mismos tableros de frente (y sus bases) y enlaza al detalle y a la ficha del ítem.
// =====================================================================================

public record FrenteConsolidado(string Id, string Frente, string Titular, string Semaforo, List<Indicador> Indicadores, int Alertas, string Enlace);

public record ExcepcionFrente(string Id, string Frente, int PlazoVencidoORiesgo, int AlertasBloqueos, int AcuerdosVencidos,
    string DetallePlazo, string DetalleBloqueos, string Enlace);

public record Kri(string Id, string Nombre, string Valor, string Semaforo, string Frente, string? Detalle, string Enlace);

public record CargaEntreFrentes(string IdPersona, string Especialista, string FrentePropio, decimal? PctCargaSemana, string Situacion,
    Dictionary<string, decimal> HhAbiertasPorFrente, int AsignacionesAbiertas);

public record DecisionPendiente(string Tipo, string Codigo, string Texto, string Frente, string? Responsable, DateOnly? Fecha, string Enlace);

public record ItemExcepcion(string Tipo, string Codigo, string Texto, string Frente, string Nivel, string Enlace);

public record TableroConsolidado(
    string Fuente, long? IdCorte, DateTime? FechaCorteUtc, string? TipoCorte, DateOnly Mes, List<Indicador> Indicadores, string Titular,
    List<FrenteConsolidado> Frentes, List<Kri> Kris, List<ExcepcionFrente> Excepciones, List<CargaEntreFrentes> Carga,
    List<DecisionPendiente> Decisiones, List<ItemExcepcion> Bloqueados, List<ItemExcepcion> Incumplidos, List<FilaCumplimiento> CalidadPorModulo);

public static class ServicioConsolidado
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");
    private static string P(decimal? v) => v is null ? "—" : (v.Value * 100).ToString("0", Es) + " %";
    /// <summary>"1 acuerdo" / "3 acuerdos".</summary>
    private static string N(int n, string uno, string varios) => $"{n} {(n == 1 ? uno : varios)}";
    private static decimal? Div(int a, int b) => b == 0 ? null : (decimal)a / b;
    private static string Peor(IEnumerable<string> s)
    {
        var l = s.ToList();
        return l.Contains("r") ? "r" : l.Contains("a") ? "a" : l.Contains("g") ? "g" : "n";
    }

    public static TableroConsolidado Armar(string fuente, long? idCorte, DateTime? fechaCorte, string? tipoCorte,
        TableroFrente infra, TableroFrente soporte, TableroProyectos pry, TableroCalidad cal, TableroEspecialistas esp, BaseOperacion op)
    {
        var hoy = DateOnly.FromDateTime(infra.Base.Hoy);
        var desde = hoy.AddDays(-28);
        var tickets = infra.Base.Tickets.Concat(soporte.Base.Tickets).GroupBy(t => t.IdTicket).Select(g => g.First()).ToList();
        var items = cal.Base.Items;
        var acuerdos = cal.Base.Acuerdos;
        var acts = pry.Base.Actividades;

        // 1) Compromisos contractuales incumplidos en las últimas 4 semanas (atención o cierre en el periodo)
        var incumplidos = tickets.Where(t => t.SlaContractual is { Resultado: "Incumplido" or "Vencido" } &&
                (t.FechaAtencion is null ? DateOnly.FromDateTime(t.FechaRecepcion) : DateOnly.FromDateTime(t.FechaAtencion.Value)) >= desde)
            .ToList();
        var listaIncumplidos = incumplidos.Select(t => new ItemExcepcion("SLA contractual " + t.SlaContractual!.Resultado.ToLowerInvariant(),
            t.IdTicket, $"{t.Cliente} · {t.Descripcion} ({t.SlaContractual.IdSla})", t.Frente ?? "Sin frente", "r", $"/tickets/{t.IdTicket}")).ToList();
        var clientesAfectados = incumplidos.Select(t => t.IdCliente).Distinct().Count();

        // 2) Ítems bloqueados en todos los módulos
        var bloqueados = new List<ItemExcepcion>();
        bloqueados.AddRange(tickets.Where(t => t.Abierto && t.Bloqueo is { Length: > 0 } b && b != "Ninguno")
            .Select(t => new ItemExcepcion("Ticket", t.IdTicket, $"{t.Descripcion} · {t.Bloqueo}", t.Frente ?? "Sin frente", "a", $"/tickets/{t.IdTicket}")));
        bloqueados.AddRange(acts.Where(a => a.Abierta && (a.Estado == "Bloqueada" || (a.Bloqueo is { Length: > 0 } b && b != "Ninguno")))
            .Select(a => new ItemExcepcion("Actividad", a.IdActividad, $"{a.Proyecto} · {a.Nombre}{(a.Bloqueo is null ? "" : " · " + a.Bloqueo)}",
                a.Frente ?? "Proyectos Estratégicos", "a", $"/proyectos/actividades/{a.IdActividad}")));
        bloqueados.AddRange(items.Where(i => i.Abierto && (i.Estado == "Bloqueado" || (i.Bloqueo is { Length: > 0 } b && b != "Ninguno")))
            .Select(i => new ItemExcepcion("Ítem", i.IdItem, $"{i.Titulo}{(i.Bloqueo is null ? "" : " · " + i.Bloqueo)}", i.Frente, "a", $"/items/{i.IdItem}")));

        // 3) y 5) Especialistas: mismos indicadores del tablero de Especialistas
        string Valor(List<Indicador> l, string id) => l.FirstOrDefault(i => i.Id == id)?.Valor ?? "—";
        string Sem(List<Indicador> l, string id) => l.FirstOrDefault(i => i.Id == id)?.Semaforo ?? "n";
        var acuerdosVencidos = acuerdos.Where(a => a.Abierto && a.Situacion == "Vencido").ToList();

        // 6) Índice de calidad del dato: campos completos ÷ evaluados de todos los módulos
        var porModulo = new List<FilaCumplimiento>
        {
            new("especialistas", "Asignaciones y Hoja de Tareas (MVP 1)", esp.Base.CamposEvaluados, esp.Base.CamposCompletos,
                Div(esp.Base.CamposCompletos, esp.Base.CamposEvaluados), null),
            new("tickets", "Tickets (MVP 2)", tickets.Sum(t => t.CamposEvaluados), tickets.Sum(t => t.CamposCompletos),
                Div(tickets.Sum(t => t.CamposCompletos), tickets.Sum(t => t.CamposEvaluados)), null),
            new("proyectos", "Proyectos y actividades (MVP 3)", pry.CamposEvaluados, pry.CamposCompletos, Div(pry.CamposCompletos, pry.CamposEvaluados), null),
            new("calidad", "Ítems y acuerdos (MVP 4)", items.Sum(i => i.CamposEvaluados) + acuerdos.Sum(a => a.CamposEvaluados),
                items.Sum(i => i.CamposCompletos) + acuerdos.Sum(a => a.CamposCompletos),
                Div(items.Sum(i => i.CamposCompletos) + acuerdos.Sum(a => a.CamposCompletos), items.Sum(i => i.CamposEvaluados) + acuerdos.Sum(a => a.CamposEvaluados)), null)
        };
        var ev = porModulo.Sum(m => m.Evaluados);
        var ok = porModulo.Sum(m => m.Cumplidos);
        var calidad = Div(ok, ev);
        var umbral = cal.Base.UmbralCalidad;

        var indicadores = new List<Indicador>
        {
            new("incumplidos", "Compromisos contractuales incumplidos (4 semanas)", incumplidos.Count.ToString(Es), incumplidos.Count > 0 ? "r" : "g",
                $"{N(clientesAfectados, "cliente afectado", "clientes afectados")} · desde el {desde:dd/MM/yyyy}", "incumplidos"),
            new("bloqueados", "Ítems bloqueados", bloqueados.Count.ToString(Es), bloqueados.Count > 0 ? "a" : "g",
                $"{bloqueados.Count(x => x.Tipo == "Ticket")} tickets · {bloqueados.Count(x => x.Tipo == "Actividad")} actividades · {bloqueados.Count(x => x.Tipo == "Ítem")} ítems", "bloqueados"),
            new("sobreasignados", "Especialistas sobreasignados", Valor(esp.Indicadores, "sobreasignados"), Sem(esp.Indicadores, "sobreasignados"),
                "Carga de la semana en curso mayor al 100 % (tablero de Especialistas)", "carga"),
            new("acuerdos", "Acuerdos de comité vencidos", acuerdosVencidos.Count.ToString(Es), acuerdosVencidos.Count > 0 ? "r" : "g",
                N(acuerdos.Count(a => a.Abierto), "acuerdo abierto", "acuerdos abiertos"), "/acuerdos"),
            new("registro", "Registro diario de la Hoja de Tareas", Valor(esp.Indicadores, "registro"), Sem(esp.Indicadores, "registro"),
                esp.Indicadores.FirstOrDefault(i => i.Id == "registro")?.Detalle, "/tableros/especialistas"),
            new("calidad", "Índice de calidad del dato", P(calidad), calidad is null ? "n" : calidad >= umbral ? "g" : "r",
                $"{ok} de {ev} campos completos · umbral {P(umbral)}", "calidadDato")
        };

        // Semáforo por frente: el peor semáforo de los indicadores de cada tablero
        var indInfra = infra.Indicadores.Concat(ServicioOperacion.IndicadoresInfra(op)).ToList();
        var indSop = soporte.Indicadores.Concat(ServicioOperacion.IndicadoresBolsa(op)).ToList();
        var frentes = new List<FrenteConsolidado>
        {
            new("infraestructura", "Infraestructura", infra.Titular, Peor(indInfra.Select(i => i.Semaforo)), indInfra, infra.Alertas.Count, "/tableros/infraestructura"),
            new("soporte", "Mantenimiento y Soporte", soporte.Titular, Peor(indSop.Select(i => i.Semaforo)), indSop, soporte.Alertas.Count, "/tableros/soporte"),
            new("proyectos", "Proyectos Estratégicos", pry.Titular, Peor(pry.Indicadores.Select(i => i.Semaforo)), pry.Indicadores, pry.Alertas.Count, "/tableros/proyectos"),
            new("calidad", "Calidad y Mejora Continua", cal.Titular, Peor(cal.Indicadores.Select(i => i.Semaforo)), cal.Indicadores, cal.Alertas.Count, "/tableros/calidad"),
            new("especialistas", "Especialistas", esp.Titular, Peor(esp.Indicadores.Select(i => i.Semaforo)), esp.Indicadores, 0, "/tableros/especialistas")
        };

        // Riesgos transversales (KRI): los KRI de cada tablero, con su mismo valor
        var vulnFuera = items.Where(i => i.Abierto && i.TipoItem == "Vulnerabilidad" && i.Severidad is "Crítica" or "Alta"
            && i.Alertas.Contains("remediación")).ToList();
        var uptimeMes = op.Uptime.Where(u => u.Mes == op.Mes && u.Uptime is not null).ToList();
        var uptimeMal = uptimeMes.Count(u => u.Situacion is "Incumple" or "En riesgo");
        var bolsaMes = op.Bolsa.Where(x => x.Mes == op.Mes).ToList();
        Indicador? Ind(List<Indicador> l, string id) => l.FirstOrDefault(i => i.Id == id);
        var kris = new List<Kri>();
        void K(string id, string frente, Indicador? i, string enlace) { if (i is not null) kris.Add(new Kri(id, i.Nombre, i.Valor, i.Semaforo, frente, i.Detalle, enlace)); }
        K("kri75Infra", "Infraestructura", Ind(infra.Indicadores, "kri75"), "/tableros/infraestructura");
        K("kri75Soporte", "Mantenimiento y Soporte", Ind(soporte.Indicadores, "kri75"), "/tableros/soporte");
        kris.Add(new Kri("vulnerabilidades", "Vulnerabilidades críticas y altas fuera de plazo", vulnFuera.Count.ToString(Es), vulnFuera.Count > 0 ? "r" : "g",
            "Infraestructura", $"{items.Count(i => i.Abierto && i.TipoItem == "Vulnerabilidad")} vulnerabilidades abiertas", "/items?frente=Infraestructura&tipo=Vulnerabilidad"));
        kris.Add(new Kri("uptime", "Servidores con uptime en riesgo o incumplido", uptimeMal.ToString(Es),
            uptimeMes.Any(u => u.Situacion == "Incumple") ? "r" : uptimeMal > 0 ? "a" : "g", "Infraestructura",
            $"{uptimeMes.Count} servidores con datos en {op.Mes:MM/yyyy}", "/disponibilidad"));
        kris.Add(new Kri("bolsa", "Clientes con horas adicionales en la bolsa", bolsaMes.Count(x => x.Adicionales > 0).ToString(Es),
            bolsaMes.Any(x => x.Adicionales > 0) ? "r" : bolsaMes.Any(x => x.Situacion == "Bolsa casi agotada") ? "a" : "g", "Mantenimiento y Soporte",
            $"{bolsaMes.Sum(x => x.Adicionales).ToString("0.##", Es)} h adicionales · {bolsaMes.Count(x => x.Situacion == "Bolsa casi agotada")} casi agotadas", "/bolsa"));
        K("sobreasignadosPry", "Proyectos Estratégicos", Ind(pry.Indicadores, "sobreasignados"), "/tableros/proyectos");
        K("sobreasignados", "Especialistas", Ind(esp.Indicadores, "sobreasignados"), "/tableros/especialistas");
        K("hallazgosAltos", "Calidad y Mejora Continua", Ind(cal.Indicadores, "hallazgosAltos"), "/tableros/calidad");

        // Excepciones por frente: plazo o SLA vencido o en riesgo · alertas de estado y bloqueos · acuerdos vencidos
        int Vencidos(string comite) => acuerdosVencidos.Count(a => a.Comite == comite);
        ExcepcionFrente Operacion(string id, string frente, TableroFrente t, string enlace)
        {
            var sla = t.Base.Tickets.Count(x => x.Abierto && x.FechaAtencion is null && x.SlaAtencion?.Semaforo is "a" or "r");
            var itv = items.Count(i => i.Abierto && i.Frente == frente && (i.Situacion == "Vencido" || i.Alertas.Contains("remediación")));
            var blq = t.Base.Tickets.Count(x => x.Abierto && x.Bloqueo is { Length: > 0 } b && b != "Ninguno")
                      + items.Count(i => i.Abierto && i.Frente == frente && (i.Estado == "Bloqueado" || i.Alertas.Contains("Bloqueado")));
            var otras = t.Alertas.Count(a => !a.Texto.Contains("SLA"));
            return new ExcepcionFrente(id, "Operación " + frente, sla + itv, blq + otras, Vencidos(frente),
                $"{sla} tickets con SLA en riesgo o vencido · {itv} ítems vencidos", $"{blq} bloqueos · {otras} otras alertas de estado", enlace);
        }
        var actsVencidas = acts.Count(a => a.Abierta && a.Situacion is "Vencida" or "En riesgo");
        var actsBloq = acts.Count(a => a.Abierta && (a.Estado == "Bloqueada" || (a.Bloqueo is { Length: > 0 } b && b != "Ninguno")));
        var itemsCal = items.Where(i => i.Abierto && i.Frente == "Calidad y Mejora Continua").ToList();
        var excepciones = new List<ExcepcionFrente>
        {
            Operacion("infraestructura", "Infraestructura", infra, "/tableros/infraestructura"),
            Operacion("soporte", "Mantenimiento y Soporte", soporte, "/tableros/soporte"),
            new("proyectos", "Proyectos", actsVencidas, actsBloq + pry.Alertas.Count(a => a.Tipo.Contains("línea base") || a.Tipo.Contains("Sin actualizar")),
                Vencidos("Proyectos Estratégicos"), $"{actsVencidas} actividades vencidas o en riesgo",
                $"{actsBloq} bloqueadas · {pry.Alertas.Count} alertas de proyectos", "/tableros/proyectos"),
            new("calidad", "Calidad y Mejora Continua", itemsCal.Count(i => i.Situacion == "Vencido"),
                itemsCal.Count(i => i.Estado == "Bloqueado" || (i.Alertas.Length > 0 && i.Situacion != "Vencido")),
                Vencidos("Calidad y Mejora Continua"), $"{itemsCal.Count(i => i.Situacion == "Vencido")} ítems vencidos",
                $"{itemsCal.Count(i => i.Alertas.Length > 0)} ítems con alertas", "/tableros/calidad")
        };

        // Carga de especialistas entre frentes: HH estimadas de sus asignaciones abiertas, por frente del trabajo
        var carga = esp.Base.Filas.Select(f =>
        {
            var abiertas = esp.Base.Asignaciones.Where(a => a.IdPersona == f.IdPersona && a.Estado is "Pendiente" or "En proceso").ToList();
            var c = f.Carga.FirstOrDefault();
            return new CargaEntreFrentes(f.IdPersona, f.Especialista, f.Frente, c?.PctCarga, c?.Situacion ?? "—",
                abiertas.GroupBy(a => a.Frente).ToDictionary(g => g.Key, g => g.Sum(a => a.HhEstimada)), abiertas.Count);
        }).OrderByDescending(x => x.PctCargaSemana ?? 0).ToList();

        // Decisiones pendientes del Comité: ítems que requieren decisión, proyectos sin línea base y acuerdos vencidos
        var decisiones = new List<DecisionPendiente>();
        decisiones.AddRange(items.Where(i => i.Abierto && i.RequiereDecision).Select(i => new DecisionPendiente("Ítem requiere decisión", i.IdItem,
            $"{i.Titulo}{(i.DecisionSolicitada is null ? "" : " · " + i.DecisionSolicitada)}", i.Frente, i.DuenoSeguimiento ?? i.Lider, i.FechaUltimaActualizacion, $"/items/{i.IdItem}")));
        decisiones.AddRange(pry.Base.Proyectos.Where(p => !p.LineaBaseAprobada && p.Estado is not ("Cerrado" or "Suspendido"))
            .Select(p => new DecisionPendiente("Proyecto sin línea base aprobada", p.IdProyecto, p.Nombre, p.Frente, p.Responsable, p.InicioPlan, $"/proyectos/{p.IdProyecto}")));
        decisiones.AddRange(acuerdosVencidos.Select(a => new DecisionPendiente("Acuerdo vencido", a.IdAcuerdo, a.Texto, a.Comite, a.Responsable,
            a.FechaComprometidaVigente, $"/acuerdos/{a.IdAcuerdo}")));

        var rojos = frentes.Count(f => f.Semaforo == "r");
        var titular = rojos == 0
            ? $"Sin frentes en rojo · {N(bloqueados.Count, "ítem bloqueado", "ítems bloqueados")} · {N(decisiones.Count, "decisión pendiente", "decisiones pendientes")} del comité"
            : $"{N(rojos, "frente en rojo", "frentes en rojo")} · {N(incumplidos.Count, "compromiso contractual incumplido", "compromisos contractuales incumplidos")} en 4 semanas · {N(decisiones.Count, "decisión pendiente", "decisiones pendientes")} del comité";

        return new TableroConsolidado(fuente, idCorte, fechaCorte, tipoCorte, op.Mes, indicadores, titular, frentes, kris, excepciones, carga,
            decisiones, bloqueados, listaIncumplidos, porModulo);
    }
}
