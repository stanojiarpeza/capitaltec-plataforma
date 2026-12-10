import { useCallback, useEffect, useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { formato, useLista } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'

/** Capacidad (hoja CAP_Capacidad): horas de ausencia por persona y semana; descuentan las horas asignables de la carga. */
export default function Capacidad() {
  const { usuario } = useAuth()
  const [lista, setLista] = useState(null)
  const [error, setError] = useState(null)
  const [editando, setEditando] = useState(null)
  const personas = useLista('/api/maestros/personas')

  const cargar = useCallback(() => {
    api.get('/api/capacidad').then(setLista).catch((e) => {
      setLista([])
      setError(e)
    })
  }, [])
  useEffect(cargar, [cargar])

  return (
    <div>
      <h2 className="h5 mb-1">Capacidad (ausencias por semana)</h2>
      <p className="q">
        Vacaciones, licencias o capacitaciones de una semana. Las horas netas disponibles = horas semanales − ausencia; las asignables = netas × %
        de capacidad asignable. Para dejar sin efecto una ausencia, póngala en 0 h.
      </p>
      <div className="d-flex mb-2">
        {puede.editarCapacidad(usuario) && (
          <button className="btn btn-primary ms-auto" onClick={() => setEditando({ semana: '', idPersona: '', horasAusencia: '', motivo: '' })}>
            + Registrar ausencia
          </button>
        )}
      </div>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <div className="tabla-scroll">
        <table className="table table-sm table-hover tabla mb-0">
          <thead><tr><th>Semana (lunes)</th><th>ID</th><th>Persona</th><th className="text-end">Horas de ausencia</th><th>Motivo</th></tr></thead>
          <tbody>
            {lista?.map((a) => (
              <tr key={`${a.semana}-${a.idPersona}`} className={puede.editarCapacidad(usuario) ? 'fila-click' : ''}
                onClick={() => puede.editarCapacidad(usuario) && setEditando({ ...a, motivo: a.motivo ?? '' })}>
                <td>{formato.fecha(a.semana)}</td><td className="id">{a.idPersona}</td><td>{a.persona}</td>
                <td className="text-end">{formato.horas(a.horasAusencia)}</td><td>{a.motivo}</td>
              </tr>
            ))}
            {lista?.length === 0 && <tr><td colSpan={5} className="text-muted">Sin ausencias registradas.</td></tr>}
          </tbody>
        </table>
      </div>
      {editando && (
        <Formulario inicial={editando} personas={personas} onCerrar={() => setEditando(null)} onGuardado={() => { setEditando(null); cargar() }} />
      )}
    </div>
  )
}

function Formulario({ inicial, personas, onCerrar, onGuardado }) {
  const [v, setV] = useState(inicial)
  const [error, setError] = useState(null)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const guardar = async (ev) => {
    ev.preventDefault()
    try {
      await api.post('/api/capacidad', { semana: v.semana, idPersona: v.idPersona, horasAusencia: Number(v.horasAusencia), motivo: v.motivo || null })
      onGuardado()
    } catch (e) {
      setError(e)
    }
  }
  return (
    <Modal titulo="Ausencia semanal" ancho="" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-cap" className="btn btn-primary">Guardar</button></>}>
      <Aviso error={error} />
      <form id="form-cap" onSubmit={guardar} className="row g-3">
        <div className="col-6">
          <label className="form-label small fw-semibold">Semana (lunes) *</label>
          <input type="date" className="form-control" required value={v.semana} onChange={set('semana')} />
        </div>
        <div className="col-6">
          <label className="form-label small fw-semibold">Horas de ausencia *</label>
          <input type="number" min="0" max="80" step="0.5" className="form-control" required value={v.horasAusencia} onChange={set('horasAusencia')} />
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Persona *</label>
          <select className="form-select" required value={v.idPersona} onChange={set('idPersona')}>
            <option value="" />
            {personas.filter((p) => p.activo && p.registraHojaTareas).map((p) => <option key={p.idPersona} value={p.idPersona}>{p.nombre}</option>)}
          </select>
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Motivo</label>
          <input className="form-control" value={v.motivo} onChange={set('motivo')} placeholder="Vacaciones, licencia, capacitación…" />
        </div>
      </form>
    </Modal>
  )
}
