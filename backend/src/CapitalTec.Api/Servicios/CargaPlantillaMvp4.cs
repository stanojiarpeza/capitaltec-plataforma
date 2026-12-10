using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>MVP 4 · Migración de MAT_Items (ítems de Infraestructura y Calidad) y ACU_Acuerdos (pendientes de las actas, RF-ACU-02).</summary>
public partial class CargaPlantilla
{
    private async Task<List<ResultadoHoja>> ItemsYAcuerdos(XLWorkbook wb, CancellationToken ct)
    {
        var clientes = (await _db.Clientes.Select(c => c.IdCliente).ToListAsync(ct)).ToHashSet();
        var frentes = await Valores("Frente", ct);
        var tipos = await Valores("Tipo de ítem", ct);
        var estadosItem = ReglasCalidad.EstadosItem.ToHashSet();
        var estadosAcu = ReglasCalidad.EstadosAcuerdo.ToHashSet();
        var hoy = Reloj.Hoy();

        var ri = await Maestro<Item>(wb, "MAT_Items", "ID_Item", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^ITM-\d+$")) return (null, "ID con formato distinto de ITM-0000.");
            var frente = h.T(f, "Frente");
            if (frente.Length == 0 || (frentes.Count > 0 && !frentes.Contains(frente))) return (null, $"Frente \"{frente}\" no válido.");
            var tipo = h.T(f, "Tipo de ítem");
            if (tipo.Length == 0 || (tipos.Count > 0 && !tipos.Contains(tipo))) return (null, $"Tipo de ítem \"{tipo}\" no válido.");
            var titulo = h.T(f, "Título");
            if (titulo.Length == 0) return (null, "Sin título.");
            var estado = h.T(f, "Estado");
            if (!estadosItem.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var pct = h.N(f, "% de avance");
            if (pct is < 0m or > 1m) return (null, "El % de avance debe estar entre 0 y 100 %.");
            var idCliente = h.T(f, "ID_Cliente");

            var existente = await _db.Items.FindAsync(new object[] { id }, ct);
            if (existente is { Fuente: "Plataforma" }) return (null, "Ya existe en la plataforma: no se sobrescribe.");
            var i = existente ?? new Item { IdItem = id };
            i.Frente = frente;
            i.TipoItem = tipo;
            i.Origen = Nulo(h.T(f, "Origen"), 60);
            i.IdOrigen = Nulo(h.T(f, "ID de origen"), 30);
            i.Titulo = Cortar(titulo, 300);
            i.IdCliente = clientes.Contains(idCliente) ? idCliente : null;
            i.Prioridad = Nulo(h.T(f, "Prioridad"), 20);
            i.Severidad = Nulo(h.T(f, "Severidad"), 20);
            i.ControlIso = Nulo(h.T(f, "Control ISO/IEC 27001:2022 vinculado"), 150);
            i.DuenoSeguimiento = Nulo(h.T(f, "Dueño del seguimiento"), 150);
            i.Ejecutor = Nulo(h.T(f, "Ejecutor"), 150);
            i.FechaRegistro = h.F(f, "Fecha de registro") ?? hoy;
            i.FechaComprometidaOriginal = h.F(f, "Fecha comprometida original");
            i.FechaComprometidaVigente = h.F(f, "Fecha comprometida vigente") ?? i.FechaComprometidaOriginal;
            i.Reprogramaciones = (int)(h.N(f, "N° de reprogramaciones") ?? 0);
            i.MotivoUltimaReprogramacion = Nulo(h.T(f, "Motivo de la última reprogramación"), 60);
            i.FechaInicioReal = h.F(f, "Fecha de inicio real");
            i.FechaFinReal = h.F(f, "Fecha de fin real");
            i.Estado = estado;
            i.PctAvance = pct;
            i.Bloqueo = Nulo(h.T(f, "Bloqueo"), 40) ?? "Ninguno";
            i.RequiereDecision = h.SiNo(f, "Requiere decisión del comité") == true;
            i.DecisionSolicitada = Nulo(h.T(f, "Decisión solicitada"), 300);
            i.ProximoPaso = Nulo(h.T(f, "Próximo paso"), 500);
            i.FechaUltimaActualizacion = h.F(f, "Fecha de última actualización");
            i.CausaRaiz = Nulo(h.T(f, "Causa raíz"), 1000);
            i.FechaVerificacion = h.F(f, "Fecha de verificación de eficacia");
            i.ResultadoVerificacion = Nulo(h.T(f, "Resultado de la verificación"), 20)
                                      ?? (ReglasCalidad.ExigeEficacia(tipo) ? "Pendiente" : null);
            i.EvidenciaVerificacion = Nulo(h.T(f, "Evidencia de la verificación"), 1000);
            if (i.Origen == "Acuerdo de comité" && i.IdOrigen?.StartsWith("ACU-") == true) i.IdAcuerdo = i.IdOrigen;
            i.Fuente = "Plantilla v3.1";

            var tr = await _db.Trabajos.FindAsync(new object[] { id }, ct);
            if (tr is null) { tr = new Trabajo { Codigo = id }; _db.Trabajos.Add(tr); }
            tr.Tipo = "Ítem";
            tr.Titulo = i.Titulo;
            tr.Frente = frente;
            tr.IdCliente = i.IdCliente;
            tr.IdAgrupador = i.IdOrigen;
            tr.Estado = estado;
            tr.Abierto = !ReglasCalidad.ItemCerrado(estado);
            tr.Fuente = "Ítems (MOD-08)";
            return (i, null);
        });
        ri.Hoja = "MAT_Items · ítems de Infraestructura y Calidad (MOD-08)";

        var ra = await Maestro<Acuerdo>(wb, "ACU_Acuerdos", "ID_Acuerdo", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^ACU-[A-Z]+-\d+$")) return (null, "ID con formato distinto de ACU-XXX-000.");
            var comite = h.T(f, "Comité");
            if (!ReglasCalidad.PrefijoComite.ContainsKey(comite)) return (null, $"Comité \"{comite}\" no válido.");
            var texto = h.T(f, "Acuerdo");
            if (texto.Length == 0) return (null, "Sin texto del acuerdo.");
            var responsable = h.T(f, "Responsable");
            if (responsable.Length == 0) return (null, "Sin responsable.");
            var estado = h.T(f, "Estado");
            if (!estadosAcu.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var sesion = h.F(f, "Fecha de sesión");
            if (sesion is null) return (null, "Sin fecha de sesión.");

            var existente = await _db.Acuerdos.FindAsync(new object[] { id }, ct);
            if (existente is { Fuente: "Plataforma" }) return (null, "Ya existe en la plataforma: no se sobrescribe.");
            var a = existente ?? new Acuerdo { IdAcuerdo = id };
            a.Comite = comite;
            a.FechaSesion = sesion.Value;
            a.NumeroActa = Nulo(h.T(f, "N° de acta"), 40);
            a.EnlaceActa = Nulo(h.T(f, "Enlace al acta (Drive)"), 500);
            a.Texto = Cortar(texto, 1000);
            a.Responsable = Cortar(responsable, 150);
            a.FechaComprometidaOriginal = h.F(f, "Fecha comprometida original");
            a.FechaComprometidaVigente = h.F(f, "Fecha comprometida vigente") ?? a.FechaComprometidaOriginal;
            a.Reprogramaciones = (int)(h.N(f, "N° de reprogramaciones") ?? 0);
            a.Estado = estado;
            a.FechaCumplimiento = h.F(f, "Fecha de cumplimiento");
            a.Evidencia = Nulo(h.T(f, "Evidencia"), 1000);
            a.ItemRelacionado = Nulo(h.T(f, "Ítem relacionado"), 30);
            a.Migrado = true;
            a.FechaUltimaActualizacion = hoy;
            a.Fuente = "Plantilla v3.1";
            return (a, null);
        });
        ra.Hoja = "ACU_Acuerdos · acuerdos de comité migrados (MOD-09)";

        await Correlativos.AjustarItemsAsync(_db);
        return new List<ResultadoHoja> { ri, ra };
    }
}
