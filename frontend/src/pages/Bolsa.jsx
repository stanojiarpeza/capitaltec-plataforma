import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { fechas, formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Barras, BotonesExportar, Etiqueta, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'

export const semBolsa = (s) => ({ 'Dentro de la bolsa': 'g', 'Bolsa casi agotada': 'a', 'Con horas adicionales': 'r' })[s] ?? 'n'
export const semCalif = (c) => (c?.startsWith('Dentro') ? 'g' : c?.startsWith('Parcial') ? 'a' : c === 'Horas adicionales' ? 'r' : 'n')
const h = (v) => (v === null || v === undefined ? '' : formato.horas(v))

// RF-BOL-03 · columnas del reporte (prototipo: Cliente | Mes | Bolsa | ID ticket | Tipo | Prioridad | Título | ...)
const colsReporte = (cli, bolsa) => [
  { t: 'Cliente', v: () => `${cli?.idCliente ?? ''} · ${cli?.nombre ?? ''}` },
  { t: 'Mes', v: (x) => String(x.mesReporte).slice(0, 7) },
  { t: 'Bolsa contratada (h)', v: () => bolsa },
  { t: 'ID ticket', v: (x) => x.idTicket },
  { t: 'Tipo', v: (x) => x.tipo },
  { t: 'Prioridad', v: (x) => x.prioridad },
  { t: 'Título', v: (x) => x.descripcion },
  { t: 'Fecha de atención', v: (x) => formato.lima(x.fechaAtencion) },
  { t: 'Fecha de cierre', v: (x) => formato.lima(x.fechaCierre) },
  { t: 'Estado', v: (x) => x.estado },
  { t: 'Horas-hombre', v: (x) => x.horas },
  { t: 'Horas dentro de bolsa', v: (x) => x.dentro },
  { t: 'Horas adicionales', v: (x) => x.adicional },
  { t: 'Horas acumuladas', v: (x) => x.acumulado },
  { t: 'Calificación', v: (x) => x.calificacion },
]

/** P-14 · Bolsa del cliente (MOD-11): consumo por mes con la regla RN-12 y reporte exportable (RF-BOL-01 a 03). */
export default function Bolsa() {
  const [params, setParams] = useSearchParams()
  const [d, setD] = useState(null)
  const [error, setError] = useState(null)
  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const cliente = params.get('cliente') ?? ''

  useEffect(() => {
    api.get(`/api/bolsa?mes=${mes}${cliente ? `&cliente=${encodeURIComponent(cliente)}` : ''}`).then(setD).catch((e) => { setD(null); setError(e) })
  }, [mes, cliente])
  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  if (!d) return <><h1 className="titulo">Bolsa mensual de horas</h1><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>
  const cli = d.clientes.find((c) => c.idCliente === d.cliente)
  const b = d.bolsa

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div className="me-auto">
          <h1 className="titulo mb-0">Bolsa mensual de horas</h1>
          <p className="q mb-0">RN-12: consumen la bolsa las H/H de la Hoja de Tareas de los tickets de Mantenimiento y Soporte, en el mes de su cierre y en orden cronológico de cierre; agotado el saldo, son horas adicionales.</p>
        </div>
        <div>
          <label className="form-label small mb-0">Cliente</label>
          <select className="form-select form-select-sm" value={d.cliente ?? ''} onChange={(e) => cambiar('cliente', e.target.value)}>
            {d.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre} ({formato.horas(c.bolsaMensualHoras)} h)</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Mes</label>
          <input type="month" className="form-control form-control-sm" value={mes} onChange={(e) => cambiar('mes', e.target.value)} />
        </div>
      </div>
      <Aviso error={error} onCerrar={() => setError(null)} />

      {b && (
        <Seccion titulo={`${cli?.nombre ?? d.cliente} · ${formato.mes(d.mes)}`} sub={cli?.reglaBolsa}>
          <Tiles>
            <Tile l="Bolsa contratada" v={`${h(b.bolsa)} h`} s="n" />
            <Tile l="Horas consumidas dentro de la bolsa" v={`${h(b.dentro)} h`} s={semBolsa(b.situacion)} sub={`Consumo total ${h(b.horasComputadas)} h = ${formato.pct0(b.pctConsumo)} de la bolsa · saldo ${h(b.saldo)} h`} />
            <Tile l="Horas adicionales" v={`${h(b.adicionales)} h`} s={b.adicionales > 0 ? 'r' : 'g'} sub="Se reportan; la facturación está fuera del alcance" />
            <Tile l="Tickets cerrados en el mes" v={b.ticketsCerrados} s="n" sub={`${b.pendientesCierre} ${b.pendientesCierre === 1 ? 'atendido pendiente' : 'atendidos pendientes'} de cierre (aún no computan)`} />
            <Tile l="Situación" v={b.situacion} s={semBolsa(b.situacion)} sub={`Casi agotada desde el ${formato.pct0(d.umbral)}`} />
          </Tiles>
        </Seccion>
      )}

      <Seccion titulo="Tickets atendidos en el mes" sub="Orden cronológico de cierre · los pendientes de cierre se reportan en el mes de su atención · RF-BOL-02"
        acciones={<BotonesExportar onExportar={(f) => exportar(`bolsa-${d.cliente}-${mes}`, colsReporte(cli, b?.bolsa), d.tickets, f).catch(setError)} />}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Ticket</th><th>Tipo</th><th>Prioridad</th><th>Título</th><th>Atención</th><th>Cierre</th><th>Estado</th><th className="text-end">H/H</th><th className="text-end">Acumulado</th><th className="text-end">Dentro</th><th className="text-end">Adicional</th><th>Calificación</th></tr></thead>
            <tbody>
              {d.tickets.map((x) => (
                <tr key={x.idTicket}>
                  <td><Link className="id" to={`/tickets/${x.idTicket}`}>{x.idTicket}</Link></td>
                  <td className="small">{x.tipo}</td><td className="small">{x.prioridad}</td><td className="small">{x.descripcion}</td>
                  <td className="small">{formato.lima(x.fechaAtencion)}</td><td className="small">{formato.lima(x.fechaCierre)}</td>
                  <td className="small">{x.estado}</td>
                  <td className="text-end">{h(x.horas)}</td><td className="text-end">{h(x.acumulado)}</td>
                  <td className="text-end">{h(x.dentro)}</td><td className="text-end">{h(x.adicional)}</td>
                  <td><Etiqueta s={semCalif(x.calificacion)}>{x.calificacion}</Etiqueta></td>
                </tr>
              ))}
              {d.tickets.length === 0 && <tr><td colSpan={12} className="text-muted">Sin tickets de Mantenimiento y Soporte del cliente en el mes.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Consumo de la bolsa · últimos 6 meses" sub="Horas computadas frente a la bolsa contratada">
            <Barras items={d.serie.map((x) => ({ l: formato.mes(x.mes), v: x.horasComputadas, max: Math.max(x.bolsa, x.horasComputadas, 1), meta: x.bolsa, s: semBolsa(x.situacion), txt: `${h(x.horasComputadas)} de ${h(x.bolsa)} h`, onClick: () => cambiar('mes', x.mes.slice(0, 7)) }))} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo={`Consumo de la bolsa por cliente · ${formato.mes(d.mes)}`} sub="Clic para ver el cliente">
            <Barras items={d.resumen.map((x) => ({ l: `${x.idCliente} · ${x.cliente}`, v: x.horasComputadas, max: Math.max(x.bolsa, x.horasComputadas, 1), meta: x.bolsa, s: semBolsa(x.situacion), txt: `${h(x.horasComputadas)} de ${h(x.bolsa)} h${x.adicionales > 0 ? ` · +${h(x.adicionales)} h adicionales` : ''}`, onClick: () => cambiar('cliente', x.idCliente) }))} />
          </Tarjeta>
        </div>
      </div>
    </>
  )
}
