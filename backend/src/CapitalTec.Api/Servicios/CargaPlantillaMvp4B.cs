using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>MVP 4B · Migración de REG_Disponibilidad (eventos de indisponibilidad, MOD-10). Las horas de la plantilla son de Lima.</summary>
public partial class CargaPlantilla
{
    private async Task<ResultadoHoja> Disponibilidad(XLWorkbook wb, CancellationToken ct)
    {
        var servidores = await _db.Servidores.AsNoTracking().ToDictionaryAsync(s => s.IdServidor, ct);
        var tickets = (await _db.Tickets.Select(t => t.IdTicket).ToListAsync(ct)).ToHashSet();
        var restos = new List<(string Id, EventoDisponibilidad Base, DateTime Inicio, DateTime Fin)>();

        var r = await Maestro<EventoDisponibilidad>(wb, "REG_Disponibilidad", "ID_Evento", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^EVD-\d+$")) return (null, "ID con formato distinto de EVD-0000.");
            var idSrv = h.T(f, "ID_Servidor");
            if (!servidores.ContainsKey(idSrv)) return (null, $"Servidor \"{idSrv}\" no existe en MAE_Servidores.");
            var ini = h.FH(f, "Inicio");
            var fin = h.FH(f, "Fin");
            if (ini is null || fin is null) return (null, "Sin inicio o sin fin.");
            if (fin <= ini) return (null, "El fin es anterior o igual al inicio (RF-UPT-01).");
            var tipo = h.T(f, "Tipo de evento");
            if (!ReglasOperacion.TiposEvento.Contains(tipo)) return (null, $"Tipo \"{tipo}\" no válido.");
            var causa = h.T(f, "Causa");
            if (causa.Length == 0) return (null, "Sin causa.");
            var tck = h.T(f, "ID_Ticket relacionado");

            var existente = await _db.EventosDisponibilidad.FindAsync(new object[] { id }, ct);
            if (existente is not null && existente.Origen != "Plantilla v3.1") return (null, "Ya existe en la plataforma: no se sobrescribe.");
            var e = existente ?? new EventoDisponibilidad { IdEvento = id };
            // RF-UPT-04: si cruza de un mes a otro, este ID queda con el primer tramo y el resto se agrega al final
            var tramos = ReglasOperacion.Tramos(ini.Value, fin.Value);
            e.IdServidor = idSrv;
            e.InicioUtc = Reloj.AUtc(tramos[0].Inicio);
            e.FinUtc = Reloj.AUtc(tramos[0].Fin);
            e.Tipo = tipo;
            e.Causa = Cortar(causa, 500);
            e.IdTicket = tck.Length > 0 && tickets.Contains(tck) ? tck : null;
            e.RegistradoPor = Nulo(h.T(f, "Registrado por"), 150);
            e.Origen = "Plantilla v3.1";
            if (existente is null)
                foreach (var (a, b) in tramos.Skip(1)) restos.Add((id, e, a, b));
            return (e, null);
        });
        r.Hoja = "REG_Disponibilidad · eventos de indisponibilidad (MOD-10)";

        await Correlativos.AjustarEventosAsync(_db);
        foreach (var (idOriginal, b, a, fin) in restos)
            _db.EventosDisponibilidad.Add(new EventoDisponibilidad
            {
                IdEvento = await Correlativos.SiguienteEventoAsync(_db, ct), IdServidor = b.IdServidor, InicioUtc = Reloj.AUtc(a),
                FinUtc = Reloj.AUtc(fin), Tipo = b.Tipo, Causa = b.Causa, IdTicket = b.IdTicket, RegistradoPor = b.RegistradoPor,
                Origen = "Plantilla v3.1", IdEventoOriginal = idOriginal
            });
        if (restos.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
            r.Nuevos += restos.Count;
        }
        return r;
    }
}
