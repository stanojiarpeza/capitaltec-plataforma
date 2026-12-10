import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { formato, useCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'

/** P-15 · Cortes: lista, corte manual y estado de ejecución (MOD-12). */
export default function Cortes() {
  const { usuario } = useAuth()
  const [lista, setLista] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [nuevo, setNuevo] = useState(false)
  const [tipo, setTipo] = useState('')

  const cargar = useCallback(() => {
    api.get(`/api/cortes${tipo ? `?tipo=${encodeURIComponent(tipo)}` : ''}`).then(setLista).catch((e) => {
      setLista([])
      setError(e)
    })
  }, [tipo])
  useEffect(cargar, [cargar])

  return (
    <>
      <h1 className="titulo">Cortes</h1>
      <p className="q">
        Un corte es una fotografía inalterable de los datos: el tablero de ese corte muestra siempre las mismas cifras (RF-COR-05). Hay un corte
        diario automático (a la hora del parámetro "Hora del corte diario"), uno mensual al cierre de cada mes, que además cierra ese mes en la Hoja
        de Tareas, y cortes de comité o manuales del coordinador con su motivo. Nadie puede modificar ni borrar un corte (RF-COR-04).
      </p>
      <div className="d-flex gap-2 align-items-end mb-2">
        <div>
          <label className="form-label small mb-0">Tipo</label>
          <select className="form-select form-select-sm" value={tipo} onChange={(e) => setTipo(e.target.value)}>
            <option value="">Todos</option>
            {['Diario', 'Comité', 'Mensual', 'Manual'].map((t) => <option key={t}>{t}</option>)}
          </select>
        </div>
        {puede.corteManual(usuario) && (
          <button className="btn btn-sm btn-primary ms-auto" onClick={() => setNuevo(true)}>+ Corte manual o de comité</button>
        )}
      </div>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />
      <div className="tabla-scroll">
        <table className="table table-sm tabla mb-0">
          <thead>
            <tr><th>N°</th><th>Tipo</th><th>Versión</th><th>Datos al</th><th>Fecha y hora del corte</th><th>Comité</th><th>Motivo</th><th>Responsable</th><th>Estado</th><th>Contenido</th><th /></tr>
          </thead>
          <tbody>
            {lista === null && <tr><td colSpan={11} className="text-muted">Cargando…</td></tr>}
            {lista?.map((c) => (
              <tr key={c.id}>
                <td className="id">{c.id}</td>
                <td>{c.tipo}</td>
                <td>v{c.version}</td>
                <td>{formato.fecha(c.fechaDatos)}</td>
                <td className="text-nowrap">{formato.fechaHora(c.fechaHoraUtc)}</td>
                <td>{c.comite}</td>
                <td>{c.motivo}</td>
                <td>{c.usuario}</td>
                <td>{c.estado}</td>
                <td className="small">{c.detalle}</td>
                <td className="text-nowrap">
                  <Link to={`/tableros/especialistas?corte=${c.id}`}>Ver tablero →</Link>
                </td>
              </tr>
            ))}
            {lista?.length === 0 && <tr><td colSpan={11} className="text-muted">Aún no hay cortes. El primero se genera hoy a la hora del corte diario.</td></tr>}
          </tbody>
        </table>
      </div>
      {nuevo && (
        <NuevoCorte
          onCerrar={() => setNuevo(false)}
          onGuardado={(c) => {
            setNuevo(false)
            setExito(`Corte ${c.tipo.toLowerCase()} N° ${c.id} creado.`)
            cargar()
          }}
        />
      )}
    </>
  )
}

function NuevoCorte({ onCerrar, onGuardado }) {
  const catalogos = useCatalogos()
  const [v, setV] = useState({ tipo: 'Comité', comite: '', motivo: '' })
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)
  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    try {
      onGuardado(await api.post('/api/cortes', { ...v, comite: v.tipo === 'Comité' ? v.comite : null }))
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }
  return (
    <Modal titulo="Nuevo corte" ancho="" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-corte" className="btn btn-primary" disabled={guardando}>{guardando ? 'Generando…' : 'Generar corte'}</button></>}>
      <Aviso error={error} />
      <form id="form-corte" onSubmit={guardar} className="row g-3">
        <div className="col-6">
          <label className="form-label small fw-semibold">Tipo</label>
          <select className="form-select" value={v.tipo} onChange={(e) => setV({ ...v, tipo: e.target.value })}>
            <option>Comité</option>
            <option>Manual</option>
          </select>
        </div>
        {v.tipo === 'Comité' && (
          <div className="col-6">
            <label className="form-label small fw-semibold">Comité *</label>
            <select className="form-select" required value={v.comite} onChange={(e) => setV({ ...v, comite: e.target.value })}>
              <option value="" />
              {(catalogos.Frente ?? []).map((f) => <option key={f.valor}>{f.valor}</option>)}
              <option>Comité de Coordinación</option>
            </select>
          </div>
        )}
        <div className="col-12">
          <label className="form-label small fw-semibold">Motivo *</label>
          <input className="form-control" required value={v.motivo} onChange={(e) => setV({ ...v, motivo: e.target.value })} placeholder="Comité semanal del jueves" />
          <div className="form-text">El corte manual queda en la auditoría (RF-COR-03).</div>
        </div>
      </form>
    </Modal>
  )
}
