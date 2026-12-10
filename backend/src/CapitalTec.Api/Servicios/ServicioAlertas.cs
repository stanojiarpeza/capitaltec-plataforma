using System.Globalization;
using CapitalTec.Api.Dominio;
using CapitalTec.Api.Seguridad;

namespace CapitalTec.Api.Servicios;

/// <summary>Alerta de la bandeja (RF-ALE-04): aparece al cumplirse su regla y desaparece al corregirse.</summary>
public record Alerta(string Tipo, string Nivel, string Texto, string? IdPersona, string? Persona, string? Frente,
    string? Referencia, string Enlace, DateOnly Fecha);

/// <summary>
/// RF-ALE-02 · Alertas de especialistas: día hábil sin registro, horas no válidas, día con más de 8 h,
/// proyección del mes sobre 160 h, asignación vencida, en riesgo o con inicio atrasado, y sobreasignación.
/// Se calculan al consultar, con los umbrales de los parámetros (RF-ALE-06).
/// </summary>
public static class ServicioAlertas
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-PE");

    public static List<Alerta> De(ServicioEspecialistas.Datos d, Alcance quien)
    {
        var lista = new List<Alerta>();
        var hoy = d.Hoy;
        var mes = Calendario.PrimerDia(hoy);
        var ayer = hoy.AddDays(-1);
        var cfg = d.Cfg;
        string F(DateOnly x) => x.ToString("dd/MM", Es);
        string H(decimal x) => x.ToString("0.##", Es);

        var personas = d.Personas.Values.Where(p => p.Activo && p.RegistraHojaTareas && quien.VePersona(p)).ToList();
        var semanas = ServicioEspecialistas.SemanasDesde(hoy, 1);
        var calc = d.Asignaciones.Select(a => (a, c: Reglas.Calcular(a, d.Consumidas(a.IdPersona, a.CodigoTrabajo), hoy, d.Cal, cfg))).ToList();
        var abiertas = calc.Where(x => x.c.Abierta).ToList();

        foreach (var p in personas)
        {
            var ht = $"/hoja-tareas?persona={p.IdPersona}";
            var regsMes = d.Registros.Where(r => !r.Anulado && r.IdPersona == p.IdPersona && r.Fecha >= mes && r.Fecha <= hoy).ToList();
            var conRegistro = regsMes.Select(r => r.Fecha).ToHashSet();

            // Días hábiles del mes, hasta ayer, sin ningún registro
            var sinRegistro = mes <= ayer ? d.Cal.Habiles(mes, ayer).Where(x => !conRegistro.Contains(x)).ToList() : new List<DateOnly>();
            if (sinRegistro.Count > 0)
                lista.Add(new("Día hábil sin registro", sinRegistro.Count >= 3 ? "r" : "a",
                    $"{sinRegistro.Count} {(sinRegistro.Count == 1 ? "día hábil" : "días hábiles")} sin registro: " +
                    string.Join(", ", sinRegistro.Take(8).Select(F)) + (sinRegistro.Count > 8 ? "…" : ""),
                    p.IdPersona, p.Nombre, p.Frente, null, ht, sinRegistro.Last()));

            var invalidas = regsMes.Where(r => !cfg.HorasValidas(r.Horas)).ToList();
            if (invalidas.Count > 0)
                lista.Add(new("Horas no válidas", "a",
                    $"{invalidas.Count} {(invalidas.Count == 1 ? "registro" : "registros")} con horas que no cumplen el mínimo de {H(cfg.MinimoRegistro)} h y tramos de {H(cfg.Incremento)} h",
                    p.IdPersona, p.Nombre, p.Frente, Reglas.IdHt(invalidas[0].Id), ht, invalidas[0].Fecha));

            foreach (var g in regsMes.GroupBy(r => r.Fecha).Where(x => x.Sum(r => r.Horas) > cfg.Jornada))
                lista.Add(new("Día con más de la jornada", "a",
                    $"{F(g.Key)}: {H(g.Sum(r => r.Horas))} h registradas (jornada de referencia {H(cfg.Jornada)} h)",
                    p.IdPersona, p.Nombre, p.Frente, null, ht, g.Key));

            // Proyección del mes frente a la referencia (RN-11)
            var transcurridos = d.Cal.DiasHabiles(mes, hoy);
            var diasMes = d.Cal.DiasHabiles(mes, Calendario.UltimoDia(hoy));
            if (transcurridos > 0)
            {
                var proy = regsMes.Sum(r => r.Horas) / transcurridos * diasMes;
                if (proy > cfg.HorasMes)
                    lista.Add(new("Proyección del mes", "a",
                        $"Proyección del mes: {H(Math.Round(proy, 1))} h, sobre la referencia de {H(cfg.HorasMes)} h",
                        p.IdPersona, p.Nombre, p.Frente, null, ht, hoy));
            }

            // Sobreasignación esta semana (RN-13)
            var carga = ServicioEspecialistas.Carga(p, d, semanas, abiertas).First();
            if (carga.PctCarga > 1)
                lista.Add(new("Sobreasignación", "r",
                    $"Carga de esta semana: {(carga.PctCarga.Value * 100).ToString("0", Es)} % de su capacidad asignable ({H(carga.HhPendientes)} h de {H(carga.HorasAsignables)} h)",
                    p.IdPersona, p.Nombre, p.Frente, null, $"/tableros/especialistas/persona/{p.IdPersona}", hoy));
        }

        // Asignaciones: vencida, en riesgo, inicio atrasado, H/H superadas, reprogramada sin motivo, sin actualizar
        foreach (var (a, c) in abiertas)
        {
            d.Personas.TryGetValue(a.IdPersona, out var p);
            if (!quien.VeAsignacion(a, p) || c.Alertas.Length == 0) continue;
            var nivel = c.Situacion == "Vencida" ? "r" : "a";
            var tipo = Reglas.EnAlerta(c.Situacion) ? "Asignación " + c.Situacion.ToLowerInvariant() : "Asignación";
            lista.Add(new(tipo, nivel, $"{a.CodigoTrabajo} · {a.Detalle}: {c.Alertas}", a.IdPersona, p?.Nombre, a.Frente,
                a.IdAsignacion, $"/asignaciones/{a.IdAsignacion}", a.FCierreEstimada ?? a.FCierrePlan));
        }

        return lista.OrderBy(x => x.Nivel == "r" ? 0 : 1).ThenBy(x => x.Persona).ThenBy(x => x.Tipo).ToList();
    }
}
