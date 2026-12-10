import { useCallback, useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { fechas, formato, ahoraLimaInput } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { BotonesExportar, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'

export const pctUp = (v, d = 3) => (v === null || v === undefined ? '—' : `${(v * 100).toLocaleString('es-PE', { minimumFractionDigits: d, maximumFractionDigits: d })} %`)
export const semUptime = (s) => ({ Cumple: 'g', 'En riesgo': 'a', Incumple: 'r' })[s] ?? 'n'

export const COLS_UPTIME = [
  { t: 'Mes', v: (u) => String(u.mes).slice(0, 7) },
  { t: 'ID_Servidor', v: (u) => u.idServidor },
  { t: 'Cliente', v: (u) => u.cliente },
  { t: 'SLA de uptime', v: (u) => u.sla },
  { t: 'Minutos del periodo', v: (u) => u.minutosPeriodo },
  { t: 'Minutos planificados excluidos', v: (u) => u.minutosPlanificadosExcluidos },
  { t: 'Minutos de indisponibilidad', v: (u) => u.minutosIndisponibilidad },
  { t: 'Uptime', v: (u) => u.uptime },
  { t: 'Cumple SLA', v: (u) => (u.cumple == null ? '' : u.cumple ? 'Sí' : 'No') },
  { t: 'Minutos permitidos en el mes', v: (u) => u.minutosPermitidos },
  { t: 'Margen restante (min)', v: (u) => u.margen },
  { t: 'Situación', v: (u) => u.situacion },
]

export const COLS_EVENTO = [
  { t: 'ID_Evento', v: (e) => e.idEvento },
  { t: 'ID_Servidor', v: (e) => e.idServidor },
  { t: 'ID_Cliente', v: (e) => e.idCliente },
  { t: 'Inicio', v: (e) => formato.lima(e.inicio) },
  { t: 'Fin', v: (e) => formato.lima(e.fin) },
  { t: 'Tipo de evento', v: (e) => e.tipo },
  { t: 'Causa', v: (e) => e.causa },
  { t: 'ID_Ticket relacionado', v: (e) => e.idTicket },
  { t: 'Registrado por', v: (e) => e.registradoPor },
  { t: 'Duración (min)', v: (e) => e.duracionMin },
  { t: 'Mes', v: (e) => String(e.mes).slice(0, 7) },
  { t: 'Origen', v: (e) => e.origen },
  { t: 'Tramo de', v: (e) => e.idEventoOriginal },
  { t: 'Anulado', v: (e) => (e.anulado ? `Sí · ${e.motivoAnulacion ?? ''}` : 'No') },
]

/** P-13 · Disponibilidad (MOD-10): eventos de indisponibilidad por servidor y uptime mensual (RF-UPT-01 a 05). */
export default function Disponibilidad() {
  const [params, setParams] = useSearchParams()
  const [d, setD] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [form, setForm] = useState(null)
  const [anular, setAnular] = useState(null)
  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const servidor = params.get('servidor') ?? ''

  const cargar = useCallback(() => {
    api.get(`/api/disponibilidad?mes=${mes}`).then(setD).catch((e) => { setD(null); setError(e) })
  }, [mes])
  useEffect(cargar, [cargar])
  useEffect(() => { api.get('/api/disponibilidad/opciones').then(setOp).catch(() => setOp(null)) }, [])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  const guardar = async () => {
    try {
      setError(null)
      if (form.idEvento) {
        await api.put(`/api/disponibilidad/eventos/${form.idEvento}`, { tipo: form.tipo, causa: form.causa, idTicket: form.idTicket })
        setExito(`Evento ${form.idEvento} corregido.`)
      } else {
        const r = await api.post('/api/disponibilidad/eventos', { ...form, inicio: form.inicio + ':00', fin: form.fin + ':00' })
        setExito(r.mensaje)
      }
      setForm(null)
      cargar()
    } catch (e) {
      setError(e)
    }
  }
  const confirmarAnular = async () => {
    try {
      await api.post(`/api/disponibilidad/eventos/${anular.idEvento}/anular`, { motivo: anular.motivo })
      setExito(`Evento ${anular.idEvento} anulado (y sus tramos, si los tiene).`)
      setAnular(null)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  if (!d) return <><h1 className="titulo">Disponibilidad</h1><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>

  const delMes = d.uptime.filter((u) => u.mes === d.mes && (!servidor || u.idServidor === servidor))
  const meses = [...new Set(d.uptime.map((u) => u.mes))].sort()
  const servidores = [...new Set(d.uptime.map((u) => u.idServidor))]
  const eventos = d.eventos.filter((e) => e.mes === d.mes && (!servidor || e.idServidor === servidor))
  const sel = servidor ? delMes[0] : null

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div className="me-auto">
          <h1 className="titulo mb-0">Disponibilidad y uptime</h1>
          <p className="q mb-0">Uptime = (minutos del periodo − mantenimiento excluido − indisponibilidad) ÷ (minutos del periodo − mantenimiento excluido) · RN-15 y RN-16 · hora de Lima</p>
        </div>
        <div>
          <label className="form-label small mb-0">Mes</label>
          <input type="month" className="form-control form-control-sm" value={mes} onChange={(e) => cambiar('mes', e.target.value)} />
        </div>
        <div>
          <label className="form-label small mb-0">Servidor</label>
          <select className="form-select form-select-sm" value={servidor} onChange={(e) => cambiar('servidor', e.target.value)}>
            <option value="">Todos</option>
            {servidores.map((s) => <option key={s}>{s}</option>)}
          </select>
        </div>
        {d.puedeRegistrar && (
          <button className="btn btn-sm btn-primary" onClick={() => setForm({ idServidor: servidor || op?.servidores[0]?.idServidor || '', inicio: '', fin: ahoraLimaInput(), tipo: 'No planificada', causa: '', idTicket: '' })}>
            + Registrar evento
          </button>
        )}
      </div>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <Seccion titulo={`Uptime de ${formato.mes(d.mes)}`} sub={delMes.some((u) => u.mesEnCurso) ? 'Mes en curso: los minutos del periodo llegan hasta ahora (al corte)' : 'Mes completo'}>
        <Tiles>
          {d.indicadores.map((i) => <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle} />)}
          {sel && <Tile l="Margen restante del mes" v={`${sel.margen ?? '—'} min`} s={semUptime(sel.situacion)} sub={`de ${sel.minutosPermitidos} min permitidos (${pctUp(sel.sla, 1)})`} />}
          {sel && <Tile l="Mantenimiento planificado excluido" v={`${sel.minutosPlanificadosExcluidos} min`} s="n" sub={sel.excluyeMantenimiento ? 'El contrato permite excluirlo' : 'El contrato no lo excluye: cuenta como indisponibilidad'} />}
        </Tiles>
      </Seccion>

      <Seccion titulo="Uptime del mes por servidor frente al SLA contratado" sub="Clic en un servidor para filtrar"
        acciones={<BotonesExportar onExportar={(f) => exportar('uptime', COLS_UPTIME, delMes, f).catch(setError)} />}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Servidor</th><th>Cliente</th><th className="text-end">SLA</th><th className="text-end">Min. periodo</th><th className="text-end">Mant. excluido</th><th className="text-end">Indisponibilidad</th><th className="text-end">Uptime</th><th>Cumple</th><th className="text-end">Permitidos</th><th className="text-end">Margen</th><th>Situación</th></tr></thead>
            <tbody>
              {delMes.map((u) => (
                <tr key={u.idServidor} role="button" onClick={() => cambiar('servidor', servidor === u.idServidor ? '' : u.idServidor)}>
                  <td className="id">{u.idServidor}<div className="small text-muted">{u.funcion}</div></td>
                  <td>{u.idCliente} · {u.cliente}</td>
                  <td className="text-end">{pctUp(u.sla, 1)}</td>
                  <td className="text-end">{u.minutosPeriodo ?? '—'}</td>
                  <td className="text-end">{u.minutosPlanificadosExcluidos}</td>
                  <td className="text-end">{u.minutosIndisponibilidad}</td>
                  <td className="text-end fw-semibold">{pctUp(u.uptime)}</td>
                  <td>{u.cumple == null ? '—' : u.cumple ? 'Sí' : 'No'}</td>
                  <td className="text-end">{u.minutosPermitidos}</td>
                  <td className="text-end">{u.margen ?? '—'}</td>
                  <td><Etiqueta s={semUptime(u.situacion)}>{u.situacion}</Etiqueta></td>
                </tr>
              ))}
              {delMes.length === 0 && <tr><td colSpan={11} className="text-muted">Sin servidores activos.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Uptime mensual · últimos 6 meses" sub="RF-UPT-05 · por servidor">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Servidor</th><th className="text-end">SLA</th>{meses.map((m) => <th key={m} className="text-end">{formato.mes(m)}</th>)}</tr></thead>
            <tbody>
              {servidores.filter((s) => !servidor || s === servidor).map((s) => {
                const fila = d.uptime.filter((u) => u.idServidor === s)
                return (
                  <tr key={s}>
                    <td className="id">{s}</td>
                    <td className="text-end">{pctUp(fila[0]?.sla, 1)}</td>
                    {meses.map((m) => {
                      const u = fila.find((x) => x.mes === m)
                      return <td key={m} className="text-end">{u?.uptime == null ? '—' : <Etiqueta s={semUptime(u.situacion)}>{pctUp(u.uptime, 2)}</Etiqueta>}</td>
                    })}
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo={`Eventos de indisponibilidad de ${formato.mes(d.mes)}`} sub="Un evento que cruza de mes se guarda en tramos (RF-UPT-04) · los anulados no cuentan"
        acciones={<BotonesExportar onExportar={(f) => exportar('eventos-disponibilidad', COLS_EVENTO, eventos, f).catch(setError)} />}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Servidor</th><th>Inicio</th><th>Fin</th><th className="text-end">Min</th><th>Tipo</th><th>Causa</th><th>Ticket</th><th>Registró</th><th>Origen</th>{d.puedeRegistrar && <th />}</tr></thead>
            <tbody>
              {eventos.map((e) => (
                <tr key={e.idEvento} className={e.anulado ? 'text-decoration-line-through text-muted' : ''}>
                  <td className="id">{e.idEvento}{e.idEventoOriginal && <div className="small text-muted">tramo de {e.idEventoOriginal}</div>}</td>
                  <td>{e.idServidor}</td>
                  <td className="small">{formato.lima(e.inicio)}</td>
                  <td className="small">{formato.lima(e.fin)}</td>
                  <td className="text-end">{e.duracionMin}</td>
                  <td><Etiqueta s={e.tipo === 'No planificada' ? 'r' : 'n'}>{e.tipo}</Etiqueta></td>
                  <td className="small">{e.causa}{e.anulado && <div>Anulado: {e.motivoAnulacion}</div>}</td>
                  <td>{e.idTicket ? <Link className="id" to={`/tickets/${e.idTicket}`}>{e.idTicket}</Link> : ''}</td>
                  <td className="small">{e.registradoPor}</td>
                  <td className="small">{e.origen}</td>
                  {d.puedeRegistrar && (
                    <td className="text-nowrap">
                      {!e.anulado && <>
                        <button className="btn btn-sm btn-link p-0 me-2" onClick={() => setForm({ ...e, idTicket: e.idTicket ?? '' })}>Corregir</button>
                        <button className="btn btn-sm btn-link p-0 text-danger" onClick={() => setAnular({ idEvento: e.idEvento, motivo: '' })}>Anular</button>
                      </>}
                    </td>
                  )}
                </tr>
              ))}
              {eventos.length === 0 && <tr><td colSpan={11} className="text-muted">Sin eventos en el mes.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {sel && (
        <Seccion titulo={`Datos del servidor ${sel.idServidor}`}>
          <Tarjeta titulo={sel.funcion ?? sel.idServidor} sub="Maestro de servidores (RF-MAE-05)">
            <Kv pares={[
              ['Cliente', `${sel.idCliente} · ${sel.cliente ?? ''}`],
              ['SLA de uptime contratado', pctUp(sel.sla, 1)],
              ['Excluye mantenimiento planificado notificado', sel.excluyeMantenimiento ? 'Sí' : 'No'],
              ['Minutos permitidos en el mes', sel.minutosPermitidos],
              ['Eventos del mes', sel.eventos],
            ]} />
          </Tarjeta>
        </Seccion>
      )}

      {form && (
        <Formulario titulo={form.idEvento ? `Corregir ${form.idEvento}` : 'Registrar evento de indisponibilidad'} onCerrar={() => setForm(null)} onGuardar={guardar}>
          <Campo l="Servidor" col="col-md-6">
            <select className="form-select" required disabled={!!form.idEvento} value={form.idServidor} onChange={(e) => setForm({ ...form, idServidor: e.target.value })}>
              {(op?.servidores ?? []).map((s) => <option key={s.idServidor} value={s.idServidor}>{s.idServidor} · {s.idCliente} · SLA {s.slaUptimePct} %</option>)}
            </select>
          </Campo>
          <Campo l="Tipo de evento" col="col-md-6">
            <select className="form-select" value={form.tipo} onChange={(e) => setForm({ ...form, tipo: e.target.value })}>
              {(op?.tipos ?? ['No planificada', 'Mantenimiento planificado notificado']).map((t) => <option key={t}>{t}</option>)}
            </select>
          </Campo>
          {!form.idEvento && <>
            <Campo l="Inicio (hora de Lima)" col="col-md-6"><input type="datetime-local" className="form-control" required value={form.inicio} onChange={(e) => setForm({ ...form, inicio: e.target.value })} /></Campo>
            <Campo l="Fin (hora de Lima)" col="col-md-6" ayuda="Si cruza de un mes a otro, se guarda en dos tramos."><input type="datetime-local" className="form-control" required value={form.fin} onChange={(e) => setForm({ ...form, fin: e.target.value })} /></Campo>
          </>}
          {form.idEvento && <div className="col-12 small text-muted">Inicio {formato.lima(form.inicio)} · fin {formato.lima(form.fin)}. Para cambiar las horas, anule el evento y regístrelo de nuevo.</div>}
          <Campo l="Causa"><textarea className="form-control" rows={2} required maxLength={500} value={form.causa} onChange={(e) => setForm({ ...form, causa: e.target.value })} /></Campo>
          <Campo l="ID_Ticket relacionado (opcional)" col="col-md-6"><input className="form-control" placeholder="TCK-00000" value={form.idTicket} onChange={(e) => setForm({ ...form, idTicket: e.target.value })} /></Campo>
        </Formulario>
      )}
      {anular && (
        <Formulario titulo={`Anular ${anular.idEvento}`} boton="Anular" onCerrar={() => setAnular(null)} onGuardar={confirmarAnular}>
          <p className="small mb-0">El evento deja de contar en el uptime, pero queda en la lista y en la auditoría.</p>
          <Campo l="Motivo"><input className="form-control" required value={anular.motivo} onChange={(e) => setAnular({ ...anular, motivo: e.target.value })} /></Campo>
        </Formulario>
      )}
    </>
  )
}
