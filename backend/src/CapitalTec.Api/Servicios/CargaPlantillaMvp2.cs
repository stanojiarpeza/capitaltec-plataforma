using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CapitalTec.Api.Datos;
using CapitalTec.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace CapitalTec.Api.Servicios;

/// <summary>MVP 2 · Migración de MAT_Tickets (FSD, sección 11). Las fechas de la plantilla están en hora de Lima.</summary>
public partial class CargaPlantilla
{
    private async Task<ResultadoHoja> Tickets(XLWorkbook wb, CancellationToken ct)
    {
        var personas = await _db.Personas.AsNoTracking().ToListAsync(ct);
        var clientes = (await _db.Clientes.Select(c => c.IdCliente).ToListAsync(ct)).ToHashSet();
        var estados = ReglasTicket.Estados.ToHashSet();
        var tickets = new ServicioTickets(_db);
        var d = await tickets.CargarAsync(ct: ct);
        var responsables = await _db.Parametros.AsNoTracking().Where(p => p.Clave.StartsWith("responsable_"))
            .ToDictionaryAsync(p => p.Nombre.Replace("Responsable del frente ", ""), p => p.Valor, ct);
        DateTime? U(DateTime? lima) => lima is { } v ? Reloj.AUtc(v) : null;

        var r = await Maestro<Ticket>(wb, "MAT_Tickets", "ID_Ticket", ct, async (h, f, id) =>
        {
            if (!Regex.IsMatch(id, @"^TCK-\d{5}$")) return (null, "ID con formato distinto de TCK-00000.");
            var recepcion = h.FH(f, "Fecha/hora de recepción");
            if (recepcion is null) return (null, "Sin fecha y hora de recepción.");
            var idCliente = h.T(f, "ID_Cliente");
            if (!clientes.Contains(idCliente)) return (null, $"Cliente \"{idCliente}\" no existe en MAE_Clientes.");
            var estado = h.T(f, "Estado");
            if (!estados.Contains(estado)) return (null, $"Estado \"{estado}\" no válido.");
            var descripcion = h.T(f, "Descripción breve");
            if (descripcion.Length == 0) return (null, "Sin descripción breve.");

            var existente = await _db.Tickets.FindAsync(new object[] { id }, ct);
            if (existente is { Fuente: "Plataforma" }) return (null, "Ya existe un ticket con ese ID registrado en la plataforma: no se sobrescribe.");
            var t = existente ?? new Ticket { IdTicket = id };
            t.FechaRecepcionUtc = Reloj.AUtc(recepcion.Value);
            // En la plantilla no hay fecha de registro: se toma la de recepción (demora de registro 0)
            t.FechaRegistroUtc = t.FechaRecepcionUtc;
            t.Canal = h.T(f, "Canal") is { Length: > 0 } canal ? canal : "Otro";
            t.RegistradoPor = h.T(f, "Registrado por") is { Length: > 0 } reg ? reg : "Plantilla v3.1";
            t.IdCliente = idCliente;
            t.Solicitante = h.T(f, "Solicitante") is { Length: > 0 } sol ? sol : "(sin dato en la plantilla)";
            t.Descripcion = Cortar(descripcion, 1000);
            t.Origen = Nulo(h.T(f, "Origen"), 60);
            t.TipoTicket = Nulo(h.T(f, "Tipo de ticket"), 40);
            t.Impacto = Nulo(h.T(f, "Impacto"), 20);
            t.Urgencia = Nulo(h.T(f, "Urgencia"), 20);
            t.Prioridad = ServicioTickets.Prioridad(d.Matriz, t.Impacto, t.Urgencia) ?? Nulo(h.T(f, "Prioridad"), 20);
            t.Categoria ??= t.TipoTicket;
            t.CalificadoPor = Nulo(h.T(f, "Calificado por"), 150);
            t.FechaCalificacionUtc = U(h.FH(f, "Fecha/hora de calificación"));
            t.Frente = Nulo(h.T(f, "Frente asignado"), 60);
            t.FechaDerivacionUtc = U(h.FH(f, "Fecha/hora de derivación"));
            t.FechaAsignacionUtc = U(h.FH(f, "Fecha/hora de asignación"));
            var asignado = h.T(f, "Asignado a");
            t.IdEjecutor = personas.FirstOrDefault(p => p.Nombre == asignado)?.IdPersona;
            t.DuenoSeguimiento = t.Frente is not null && responsables.TryGetValue(t.Frente, out var resp) ? resp : t.CalificadoPor;
            t.FechaAcuseUtc = U(h.FH(f, "Fecha/hora de acuse de recibo"));
            t.FechaInicioAtencionUtc = U(h.FH(f, "Fecha/hora de inicio de atención"));
            t.FechaAtencionUtc = U(h.FH(f, "Fecha/hora de atención"));
            t.FechaCierreUtc = U(h.FH(f, "Fecha/hora de cierre"));
            t.Estado = estado;
            t.FechaUltimoCambioEstadoUtc = U(h.FH(f, "Fecha/hora del último cambio de estado")) ?? t.FechaRecepcionUtc;
            t.Bloqueo = Nulo(h.T(f, "Bloqueo"), 40) ?? "Ninguno";
            t.PosibleIncidenteSeguridad = h.SiNo(f, "¿Posible incidente de seguridad") == true;
            t.IdHallazgo = Nulo(h.T(f, "ID del hallazgo de seguridad"), 30);
            t.FechaComprometidaOriginalUtc = U(h.FH(f, "Fecha comprometida original"));
            t.FechaComprometidaVigenteUtc = U(h.FH(f, "Fecha comprometida vigente"));
            t.Reprogramaciones = (int)(h.N(f, "N° de reprogramaciones") ?? 0);
            t.MotivoUltimaReprogramacion = Nulo(h.T(f, "Motivo de la última reprogramación"), 60);
            t.ProximoPaso = Nulo(h.T(f, "Próximo paso"), 500);
            if (estado is "Resuelto" or "Cerrado") t.CodigoResolucion ??= "Migrado de la plantilla";
            if (estado == "Cerrado") t.ValidadoPor ??= t.DuenoSeguimiento;
            t.Fuente = "Plantilla v3.1";
            var (contr, interno, objetivo) = ServicioTickets.ObjetivoAtencion(t, d);
            t.IdSla = (contr ?? interno)?.IdSla;
            t.IdSlaInterno = interno?.IdSla;
            t.FechaObjetivoSlaUtc = objetivo is { } o ? Reloj.AUtc(o) : null;

            // Pausa de la plantilla: solo horas, motivo y si está permitida
            var horasPausa = h.N(f, "Horas de pausa");
            if (horasPausa is > 0 && !await _db.PausasTicket.AnyAsync(p => p.IdTicket == id, ct))
                _db.PausasTicket.Add(new PausaTicket
                {
                    IdTicket = id, InicioUtc = t.FechaInicioAtencionUtc ?? t.FechaRecepcionUtc, HorasRegistradas = horasPausa,
                    Motivo = Nulo(h.T(f, "Motivo de la pausa"), 80), Permitida = h.SiNo(f, "¿Pausa permitida") == true,
                    Usuario = "Plantilla v3.1"
                });

            // El ticket también es un código del registro de trabajos
            var tr = await _db.Trabajos.FindAsync(new object[] { id }, ct);
            if (tr is null) { tr = new Trabajo { Codigo = id, Tipo = "Ticket" }; _db.Trabajos.Add(tr); }
            tr.Titulo = Cortar(descripcion, 300);
            tr.Frente = t.Frente;
            tr.IdCliente = idCliente;
            tr.Estado = estado;
            tr.Abierto = ReglasTicket.Abierto(estado);
            tr.Fuente = "Tickets (MOD-05)";
            return (t, null);
        });
        r.Hoja = "MAT_Tickets · tickets (MOD-05)";
        await Correlativos.AjustarTicketsAsync(_db);
        return r;
    }
}
