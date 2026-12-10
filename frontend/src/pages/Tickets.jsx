import { useCallback, useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { ahoraLimaInput, formato, useCatalogos } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'
import { BotonesExportar, Etiqueta, Tile, Tiles } from '../components/Graficos.jsx'

const ESTADOS = ['Registrado', 'Clasificado', 'Asignado', 'En atención', 'Escalado', 'Pendiente del cliente', 'Pendiente de tercero', 'En espera de despliegue', 'Resuelto', 'Cerrado', 'Reabierto', 'Cancelado']
const PRIORIDADES = ['P1 Crítica', 'P2 Alta', 'P3 Media', 'P4 Baja']
const ALERTAS = ['Sin calificar', 'Sin asignar', 'Asignado sin iniciar', 'Escalado sin respuesta', 'Espera prolongada', 'Corrección sin desplegar', 'Resuelto sin cerrar', 'Reabierto sin atención', 'SLA de atención', 'Posible incidente', 'Pausa sin motivo']

export const semSla = (m) => (m ? { g: 'g', a: 'a', r: 'r' }[m.semaforo] ?? 'n' : 'n')
export const textoSla = (m) => {
  if (!m) return '—'
  if (m.resultado === 'Cumplido' || m.resultado === 'Incumplido') return m.resultado
  if (m.pct == null) return m.resultado
  return `${Math.round(m.pct * 100)} % · ${m.resultado}`
}

export const COLS_TICKET = [
  { t: 'ID_Ticket', v: (f) => f.idTicket },
  { t: 'Fecha/hora de recepción', v: (f) => f.fechaRecepcion?.slice(0, 16).replace('T', ' ') },
  { t: 'Canal', v: (f) => f.canal },
  { t: 'ID_Cliente', v: (f) => f.idCliente },
  { t: 'Cliente', v: (f) => f.cliente },
  { t: 'Solicitante', v: (f) => f.solicitante },
  { t: 'Descripción breve', v: (f) => f.descripcion },
  { t: 'Tipo de ticket', v: (f) => f.tipoTicket },
  { t: 'Categoría', v: (f) => f.categoria },
  { t: 'Impacto', v: (f) => f.impacto },
  { t: 'Urgencia', v: (f) => f.urgencia },
  { t: 'Prioridad', v: (f) => f.prioridad },
  { t: 'Frente asignado', v: (f) => f.frente },
  { t: 'Asignado a', v: (f) => f.ejecutor },
  { t: 'Dueño del seguimiento', v: (f) => f.duenoSeguimiento },
  { t: 'Estado', v: (f) => f.estado },
  { t: 'ID SLA de atención', v: (f) => f.slaAtencion?.idSla },
  { t: 'Fecha objetivo SLA', v: (f) => f.slaAtencion?.fechaObjetivo?.slice(0, 16).replace('T', ' ') },
  { t: '% del SLA de atención consumido', v: (f) => f.slaAtencion?.pct },
  { t: 'Semáforo SLA de atención', v: (f) => f.slaAtencion?.resultado },
  { t: 'Cumple SLA contractual', v: (f) => f.slaContractual?.resultado ?? 'Sin SLA contractual' },
  { t: 'Cumple SLA interno de atención', v: (f) => f.slaInternoAtencion?.resultado },
  { t: 'Cumple SLA de acuse', v: (f) => f.slaAcuse?.resultado },
  { t: 'Cumple SLA de asignación', v: (f) => f.slaAsignacion?.resultado },
  { t: 'Horas hasta acuse', v: (f) => f.horasHastaAcuse },
  { t: 'Horas hasta atención (pausas descontadas)', v: (f) => f.horasHastaAtencion },
  { t: 'Horas hasta cierre', v: (f) => f.horasHastaCierre },
  { t: 'Horas de pausa descontadas', v: (f) => f.horasPausaDescontadas },
  { t: 'Reaperturas', v: (f) => f.reaperturas },
  { t: 'Horas-hombre registradas', v: (f) => f.hhRegistradas },
  { t: 'Alertas', v: (f) => f.alertas.join(' ') },
]

/** P-08 · Bandeja de mesa de ayuda: tickets por estado, alerta y responsable; registro y calificación (MOD-05). */
export default function Tickets() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const [filas, setFilas] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [nuevo, setNuevo] = useState(false)

  const f = (k) => params.get(k) ?? ''
  const cargar = useCallback(() => {
    const q = new URLSearchParams()
    for (const k of ['estado', 'frente', 'prioridad', 'cliente', 'alerta']) if (params.get(k)) q.set(k, params.get(k))
    if (params.get('abiertos') !== '0') q.set('soloAbiertos', 'true')
    if (params.get('mios') === '1') q.set('mios', 'true')
    api.get(`/api/tickets?${q}`).then(setFilas).catch((e) => {
      setFilas([])
      setError(e)
    })
  }, [params])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/tickets/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  const lista = filas ?? []
  const rojo = lista.filter((t) => t.abierto && !t.fechaAtencion && t.slaAtencion?.semaforo === 'r').length
  const conAlerta = lista.filter((t) => t.alertas.length > 0).length

  return (
    <>
      <h1 className="titulo">Mesa de ayuda</h1>
      <p className="q">
        Registro único de tickets y requerimientos (RF-TCK-01): el ID TCK- lo genera el sistema. La prioridad sale de la matriz impacto × urgencia y la
        fecha objetivo del SLA aplicable; ninguna se digita. Las fechas se muestran en hora de Lima.
      </p>

      <Tiles>
        <Tile l="Tickets en la lista" v={lista.length} sub={params.get('abiertos') === '0' ? 'Abiertos y cerrados' : 'Solo abiertos'} />
        <Tile l="SLA de atención en rojo o vencido" v={rojo} s={rojo ? 'r' : 'g'} sub="Sin atender y sobre el 90 % del SLA" onClick={() => cambiar('alerta', 'SLA de atención')} />
        <Tile l="Con alertas" v={conAlerta} s={conAlerta ? 'a' : 'g'} sub="RF-ALE-01" onClick={() => cambiar('alerta', 'cualquiera')} />
        <Tile l="Sin calificar" v={lista.filter((t) => t.estado === 'Registrado').length} s="n" onClick={() => cambiar('estado', 'Registrado')} />
      </Tiles>

      <div className="d-flex flex-wrap gap-2 align-items-end my-3">
        <Filtro l="Estado" v={f('estado')} on={(v) => cambiar('estado', v)} opciones={ESTADOS} />
        <Filtro l="Frente" v={f('frente')} on={(v) => cambiar('frente', v)} opciones={['Infraestructura', 'Mantenimiento y Soporte', 'Sin frente']} />
        <Filtro l="Prioridad" v={f('prioridad')} on={(v) => cambiar('prioridad', v)} opciones={PRIORIDADES} />
        <Filtro l="Cliente" v={f('cliente')} on={(v) => cambiar('cliente', v)} opciones={(op?.clientes ?? []).map((c) => [c.idCliente, c.nombre])} />
        <Filtro l="Alerta" v={f('alerta')} on={(v) => cambiar('alerta', v)} opciones={[['cualquiera', 'Cualquier alerta'], ...ALERTAS.map((a) => [a, a])]} />
        <div className="form-check mb-1">
          <input id="cerr" type="checkbox" className="form-check-input" checked={params.get('abiertos') === '0'} onChange={(e) => cambiar('abiertos', e.target.checked ? '0' : '')} />
          <label htmlFor="cerr" className="form-check-label small">Incluir cerrados</label>
        </div>
        <div className="form-check mb-1">
          <input id="mios" type="checkbox" className="form-check-input" checked={params.get('mios') === '1'} onChange={(e) => cambiar('mios', e.target.checked ? '1' : '')} />
          <label htmlFor="mios" className="form-check-label small">Solo los asignados a mí</label>
        </div>
        <div className="ms-auto d-flex gap-2 mb-1">
          <BotonesExportar onExportar={(fmt) => exportar('tickets', COLS_TICKET, lista, fmt).catch(setError)} />
          {op?.puedeRegistrar && <button className="btn btn-sm btn-primary" onClick={() => setNuevo(true)}>+ Registrar ticket</button>}
        </div>
      </div>

      <Aviso error={error} onCerrar={() => setError(null)} />
      <div className="tabla-scroll">
        <table className="table table-sm table-hover tabla mb-0">
          <thead>
            <tr>
              <th>ID</th><th>Recepción</th><th>Cliente</th><th>Descripción</th><th>Tipo</th><th>Prioridad</th><th>Frente</th>
              <th>Asignado a</th><th>Estado</th><th>SLA de atención</th><th>Objetivo</th><th>Alertas</th>
            </tr>
          </thead>
          <tbody>
            {filas === null && <tr><td colSpan={12} className="text-muted">Cargando…</td></tr>}
            {lista.map((t) => (
              <tr key={t.idTicket} className="fila-click" onClick={() => navigate(`/tickets/${t.idTicket}`)}>
                <td className="id">{t.idTicket}</td>
                <td className="text-nowrap">{formato.lima(t.fechaRecepcion)}</td>
                <td className="text-nowrap">{t.idCliente}</td>
                <td>{t.descripcion}</td>
                <td>{t.tipoTicket}</td>
                <td className="text-nowrap">{t.prioridad}</td>
                <td>{t.frente ?? <span className="text-muted">Sin frente</span>}</td>
                <td>{t.ejecutor}</td>
                <td className="text-nowrap">{t.estado}</td>
                <td className="text-nowrap"><Etiqueta s={semSla(t.slaAtencion)}>{textoSla(t.slaAtencion)}</Etiqueta></td>
                <td className="text-nowrap small">{formato.lima(t.slaAtencion?.fechaObjetivo)}</td>
                <td className="small text-danger">{t.alertas.join(' ')}</td>
              </tr>
            ))}
            {filas && lista.length === 0 && <tr><td colSpan={12} className="text-muted">Sin tickets con estos filtros.</td></tr>}
          </tbody>
        </table>
      </div>

      {nuevo && op && <NuevoTicket op={op} onCerrar={() => setNuevo(false)} onGuardado={(id) => navigate(`/tickets/${id}`)} />}
    </>
  )
}

function Filtro({ l, v, on, opciones }) {
  return (
    <div>
      <label className="form-label small mb-0">{l}</label>
      <select className="form-select form-select-sm" value={v} onChange={(e) => on(e.target.value)}>
        <option value="">Todos</option>
        {opciones.map((o) => (Array.isArray(o) ? <option key={o[0]} value={o[0]}>{o[1]}</option> : <option key={o}>{o}</option>))}
      </select>
    </div>
  )
}

function NuevoTicket({ op, onCerrar, onGuardado }) {
  const catalogos = useCatalogos()
  const [v, setV] = useState({ idCliente: '', canal: '', fechaRecepcion: ahoraLimaInput(), solicitante: '', descripcion: '', evidenciaInicial: '', servicio: '', frente: '' })
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    try {
      const r = await api.post('/api/tickets', { ...v, servicio: v.servicio || null, frente: v.frente || null })
      onGuardado(r.idTicket)
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }
  return (
    <Modal titulo="Registrar ticket" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-tck" className="btn btn-primary" disabled={guardando}>{guardando ? 'Guardando…' : 'Registrar'}</button></>}>
      <Aviso error={error} />
      <form id="form-tck" onSubmit={guardar} className="row g-3">
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Cliente *</label>
          <select className="form-select" required value={v.idCliente} onChange={set('idCliente')}>
            <option value="" />
            {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre} ({c.ventanaServicio})</option>)}
          </select>
        </div>
        <div className="col-md-3">
          <label className="form-label small fw-semibold">Canal *</label>
          <select className="form-select" required value={v.canal} onChange={set('canal')}>
            <option value="" />
            {(catalogos.Canal ?? []).map((c) => <option key={c.valor}>{c.valor}</option>)}
          </select>
        </div>
        <div className="col-md-3">
          <label className="form-label small fw-semibold">Recepción (hora de Lima) *</label>
          <input type="datetime-local" className="form-control" required value={v.fechaRecepcion} onChange={set('fechaRecepcion')} />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Solicitante *</label>
          <input className="form-control" required value={v.solicitante} onChange={set('solicitante')} />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Producto – cliente</label>
          <select className="form-select" value={v.servicio} onChange={set('servicio')}>
            <option value="" />
            {op.servicios.filter((s) => !v.idCliente || s.idCliente === v.idCliente).map((s) => <option key={s.nombre}>{s.nombre}</option>)}
          </select>
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Descripción *</label>
          <textarea className="form-control" rows={2} required value={v.descripcion} onChange={set('descripcion')} />
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Evidencia inicial *</label>
          <input className="form-control" required value={v.evidenciaInicial} onChange={set('evidenciaInicial')} placeholder="Asunto del correo, captura o enlace" />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Frente (si ya se sabe)</label>
          <select className="form-select" value={v.frente} onChange={set('frente')}>
            <option value="">Por definir al clasificar</option>
            <option>Infraestructura</option>
            <option>Mantenimiento y Soporte</option>
          </select>
        </div>
        <p className="small text-muted mb-0">Registrado por: {op.usuario}. La fecha de registro la pone el sistema y no se puede cambiar.</p>
      </form>
    </Modal>
  )
}
