import { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato, useCatalogos } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'
import { BotonesExportar, Etiqueta, semaforoSituacion } from '../components/Graficos.jsx'

const SITUACIONES = ['Vencida', 'En riesgo', 'Inicio atrasado', 'En plazo', 'Terminada a tiempo', 'Terminada con desvío', 'Cancelado']
const ESTADOS = ['Pendiente', 'En proceso', 'Terminado', 'Suspendido', 'Cancelado']

const COLS = [
  { t: 'ID', v: (a) => a.idAsignacion },
  { t: 'ID_Persona', v: (a) => a.idPersona },
  { t: 'Especialista', v: (a) => a.especialista },
  { t: 'Proyecto (Producto – Cliente)', v: (a) => a.proyecto },
  { t: 'Tipo de trabajo', v: (a) => a.tipoTrabajo },
  { t: 'Actividad / Tarea', v: (a) => a.codigoTrabajo },
  { t: 'Detalle', v: (a) => a.detalle },
  { t: 'ID de origen', v: (a) => a.idOrigen },
  { t: 'Líder responsable', v: (a) => a.liderResponsable },
  { t: 'Rol', v: (a) => a.rol },
  { t: 'H/H estimada', v: (a) => a.hhEstimada },
  { t: 'F. Inicio planificado', v: (a) => a.fInicioPlan },
  { t: 'F. Cierre planificado', v: (a) => a.fCierrePlan },
  { t: 'F. Inicio real', v: (a) => a.fInicioReal },
  { t: 'F. Cierre estimada', v: (a) => a.fCierreEstimada },
  { t: 'F. Cierre real', v: (a) => a.fCierreReal },
  { t: 'Estado', v: (a) => a.estado },
  { t: 'Motivo de reprogramación', v: (a) => a.motivoReprogramacion },
  { t: 'Fecha de última actualización', v: (a) => a.fechaUltimaActualizacion },
  { t: 'H/H consumidas', v: (a) => a.hhConsumidas },
  { t: 'Saldo de H/H', v: (a) => a.saldo },
  { t: '% de H/H consumido', v: (a) => a.pctConsumido },
  { t: 'Días de desvío del cierre', v: (a) => a.diasDesvio },
  { t: 'Situación', v: (a) => a.situacion },
  { t: 'Alertas', v: (a) => a.alertas },
  { t: 'Línea base aprobada', v: (a) => (a.aprobada ? 'Sí' : 'No') },
]

/** P-07 · Cuadro de asignación: por especialista o por trabajo; reprogramación con motivo (MOD-03). */
export default function Asignaciones() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const [filas, setFilas] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  // Desde la ficha de una actividad o requerimiento: ?codigo=ACT-001 abre la nueva asignación con ese código
  const [nueva, setNueva] = useState(() => !!params.get('codigo'))
  const catalogos = useCatalogos()

  const persona = params.get('persona') ?? ''
  const frente = params.get('frente') ?? ''
  const estado = params.get('estado') ?? ''
  const situacion = params.get('situacion') ?? ''
  const vista = params.get('vista') ?? 'especialista'
  const soloAbiertas = params.get('abiertas') === '1'

  const cargar = useCallback(() => {
    const q = new URLSearchParams()
    if (persona) q.set('persona', persona)
    if (frente) q.set('frente', frente)
    if (estado) q.set('estado', estado)
    if (situacion) q.set('situacion', situacion)
    if (soloAbiertas) q.set('soloAbiertas', 'true')
    setError(null)
    api.get(`/api/asignaciones?${q}`).then(setFilas).catch((e) => {
      setFilas([])
      setError(e)
    })
  }, [persona, frente, estado, situacion, soloAbiertas])

  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/asignaciones/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  const grupos = useMemo(() => {
    if (!filas) return []
    const clave = vista === 'trabajo' ? (a) => a.codigoTrabajo : (a) => a.especialista
    const m = new Map()
    for (const a of filas) {
      const k = clave(a)
      if (!m.has(k)) m.set(k, [])
      m.get(k).push(a)
    }
    return [...m.entries()].sort((x, y) => x[0].localeCompare(y[0]))
  }, [filas, vista])

  const enAlerta = (filas ?? []).filter((a) => a.abierta && ['Vencida', 'En riesgo', 'Inicio atrasado'].includes(a.situacion)).length

  return (
    <>
      <h1 className="titulo">Cuadro de asignación</h1>
      <p className="q">
        Una fila por especialista y trabajo (RF-ASG-01). Las fechas planificadas y las H/H estimadas se bloquean al aprobar; cada cambio del cierre
        estimado guarda su motivo. H/H consumidas, saldo, desvío y situación se calculan desde la Hoja de Tareas.
      </p>

      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div>
          <label className="form-label small mb-0">Especialista</label>
          <select className="form-select form-select-sm" value={persona} onChange={(e) => cambiar('persona', e.target.value)}>
            <option value="">Todos</option>
            {(op?.especialistas ?? []).map((p) => (
              <option key={p.idPersona} value={p.idPersona}>{p.nombre}</option>
            ))}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Frente</label>
          <select className="form-select form-select-sm" value={frente} onChange={(e) => cambiar('frente', e.target.value)}>
            <option value="">Todos</option>
            {(catalogos.Frente ?? []).map((f) => <option key={f.valor}>{f.valor}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Estado</label>
          <select className="form-select form-select-sm" value={estado} onChange={(e) => cambiar('estado', e.target.value)}>
            <option value="">Todos</option>
            {ESTADOS.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Situación</label>
          <select className="form-select form-select-sm" value={situacion} onChange={(e) => cambiar('situacion', e.target.value)}>
            <option value="">Todas</option>
            <option value="riesgo">Vencidas, en riesgo o con inicio atrasado</option>
            {SITUACIONES.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div className="form-check mb-1 ms-1">
          <input id="abiertas" type="checkbox" className="form-check-input" checked={soloAbiertas} onChange={(e) => cambiar('abiertas', e.target.checked ? '1' : '')} />
          <label htmlFor="abiertas" className="form-check-label small">Solo abiertas</label>
        </div>
        <div className="btn-group btn-group-sm mb-1" role="group" aria-label="Vista">
          <button className={`btn ${vista === 'especialista' ? 'btn-dark' : 'btn-outline-dark'}`} onClick={() => cambiar('vista', '')}>Por especialista</button>
          <button className={`btn ${vista === 'trabajo' ? 'btn-dark' : 'btn-outline-dark'}`} onClick={() => cambiar('vista', 'trabajo')}>Por trabajo</button>
        </div>
        <div className="ms-auto d-flex gap-2 mb-1">
          <BotonesExportar onExportar={(fmt) => exportar('cuadro-de-asignacion', COLS, filas ?? [], fmt).catch(setError)} />
          {op?.puedeCrear && (
            <button className="btn btn-sm btn-primary" onClick={() => setNueva(true)}>+ Nueva asignación</button>
          )}
        </div>
      </div>

      <Aviso error={error} onCerrar={() => setError(null)} />
      {filas && (
        <p className="small text-muted">
          {filas.length} asignaciones · {filas.filter((a) => a.abierta).length} abiertas · <b className={enAlerta ? 'text-danger' : ''}>{enAlerta} vencidas, en riesgo o con inicio atrasado</b>
        </p>
      )}
      {!filas && <p className="text-muted">Cargando…</p>}

      {grupos.map(([g, lista]) => (
        <div key={g} className="mb-3">
          <h2 className="h6 mb-1">
            {g}{' '}
            <span className="small text-muted fw-normal">
              · {lista.length} {lista.length === 1 ? 'asignación' : 'asignaciones'}
              {vista === 'trabajo' && lista[0].tituloTrabajo ? ` · ${lista[0].tituloTrabajo}` : ''}
            </span>
          </h2>
          <div className="tabla-scroll">
            <table className="table table-sm table-hover tabla mb-0">
              <thead>
                <tr>
                  <th>ID</th>
                  <th>{vista === 'trabajo' ? 'Especialista' : 'Actividad / Tarea'}</th>
                  <th>Proyecto</th>
                  <th>Detalle</th>
                  <th className="text-end">H/H estimada</th>
                  <th>F. Inicio plan.</th>
                  <th>F. Cierre plan.</th>
                  <th>F. Inicio real</th>
                  <th>F. Cierre estimada</th>
                  <th>F. Cierre real</th>
                  <th>Estado</th>
                  <th className="text-end">H/H consumidas</th>
                  <th className="text-end">Saldo</th>
                  <th className="text-end">Desvío</th>
                  <th>Situación</th>
                  <th>Alertas</th>
                </tr>
              </thead>
              <tbody>
                {lista.map((a) => (
                  <tr key={a.idAsignacion} className="fila-click" onClick={() => navigate(`/asignaciones/${a.idAsignacion}`)}>
                    <td className="id">{a.idAsignacion}{!a.aprobada && <div className="small text-muted fw-normal">sin aprobar</div>}</td>
                    <td className="text-nowrap">{vista === 'trabajo' ? a.especialista : <span className="id">{a.codigoTrabajo}</span>}</td>
                    <td className="text-nowrap">{a.proyecto}</td>
                    <td>{a.detalle}</td>
                    <td className="text-end">{formato.horas(a.hhEstimada)}</td>
                    <td>{formato.fecha(a.fInicioPlan)}</td>
                    <td>{formato.fecha(a.fCierrePlan)}</td>
                    <td>{formato.fecha(a.fInicioReal)}</td>
                    <td>{formato.fecha(a.fCierreEstimada)}</td>
                    <td>{formato.fecha(a.fCierreReal)}</td>
                    <td>{a.estado}</td>
                    <td className="text-end">{formato.horas(a.hhConsumidas)}</td>
                    <td className={`text-end ${a.saldo < 0 ? 'text-danger' : ''}`}>{formato.horas(a.saldo)}</td>
                    <td className="text-end">{a.diasDesvio == null ? '' : `${a.diasDesvio > 0 ? '+' : ''}${a.diasDesvio} d`}</td>
                    <td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                    <td className="small text-danger">{a.alertas}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      ))}
      {filas && filas.length === 0 && <p className="text-muted">Sin asignaciones con estos filtros.</p>}

      {nueva && op && (
        <FormularioAsignacion
          op={op}
          catalogos={catalogos}
          codigo={params.get('codigo') ?? undefined}
          onCerrar={() => setNueva(false)}
          onGuardado={(id) => {
            setNueva(false)
            navigate(`/asignaciones/${id}`)
          }}
        />
      )}
    </>
  )
}

/** Alta o edición de la planificación (antes de aprobar). */
export function FormularioAsignacion({ op, catalogos, inicial, codigo, onCerrar, onGuardado }) {
  const editar = !!inicial
  const [v, setV] = useState(
    inicial ?? {
      idPersona: '', proyecto: '', codigoTrabajo: codigo ?? '', detalle: op.trabajos.find((t) => t.codigo === codigo)?.titulo ?? '', idOrigen: op.trabajos.find((t) => t.codigo === codigo)?.idAgrupador ?? '', frente: op.frentes.length === 1 ? op.frentes[0] : '',
      rol: '', hhEstimada: '', fInicioPlan: '', fCierrePlan: '',
    },
  )
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const trabajo = op.trabajos.find((t) => t.codigo === v.codigoTrabajo)

  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    setError(null)
    const cuerpo = { ...v, hhEstimada: Number(v.hhEstimada), idOrigen: v.idOrigen || null, rol: v.rol || null, frente: v.frente || null }
    try {
      if (editar) {
        await api.put(`/api/asignaciones/${inicial.idAsignacion}/plan`, cuerpo)
        onGuardado(inicial.idAsignacion)
      } else {
        const r = await api.post('/api/asignaciones', cuerpo)
        onGuardado(r.idAsignacion)
      }
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }

  return (
    <Modal
      titulo={editar ? `Editar planificación · ${inicial.idAsignacion}` : 'Nueva asignación'}
      onCerrar={onCerrar}
      pie={
        <>
          <button type="button" className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button>
          <button type="submit" form="form-asg" className="btn btn-primary" disabled={guardando}>{guardando ? 'Guardando…' : 'Guardar'}</button>
        </>
      }
    >
      <Aviso error={error} />
      <form id="form-asg" onSubmit={guardar}>
        <div className="row g-3">
          <div className="col-md-6">
            <label className="form-label small fw-semibold">Especialista *</label>
            <select className="form-select" required disabled={editar} value={v.idPersona} onChange={set('idPersona')}>
              <option value="" />
              {op.especialistas.map((p) => <option key={p.idPersona} value={p.idPersona}>{p.nombre} · {p.frente}</option>)}
            </select>
          </div>
          <div className="col-md-6">
            <label className="form-label small fw-semibold">Frente (del líder) *</label>
            <select className="form-select" required disabled={editar} value={v.frente ?? ''} onChange={set('frente')}>
              <option value="" />
              {op.frentes.map((f) => <option key={f}>{f}</option>)}
            </select>
          </div>
          <div className="col-md-6">
            <label className="form-label small fw-semibold">Actividad / Tarea (código) *</label>
            <select className="form-select" required disabled={editar} value={v.codigoTrabajo} onChange={(e) => {
              const t = op.trabajos.find((x) => x.codigo === e.target.value)
              setV({ ...v, codigoTrabajo: e.target.value, idOrigen: v.idOrigen || t?.idAgrupador || '', detalle: v.detalle || t?.titulo || '' })
            }}>
              <option value="" />
              {['Requerimiento', 'Actividad de proyecto', 'Ticket', 'Ítem'].map((tipo) => (
                <optgroup key={tipo} label={tipo}>
                  {op.trabajos.filter((t) => t.tipo === tipo).map((t) => <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.titulo}</option>)}
                </optgroup>
              ))}
            </select>
            <div className="form-text">Solo trabajos existentes y abiertos (RF-ASG-02). {trabajo?.idAgrupador ? `Agrupador: ${trabajo.idAgrupador}.` : ''}</div>
          </div>
          <div className="col-md-6">
            <label className="form-label small fw-semibold">Proyecto (producto – cliente) *</label>
            <select className="form-select" required value={v.proyecto} onChange={set('proyecto')}>
              <option value="" />
              {op.servicios.map((s) => <option key={s.nombre}>{s.nombre}</option>)}
            </select>
          </div>
          <div className="col-12">
            <label className="form-label small fw-semibold">Detalle *</label>
            <textarea className="form-control" rows={2} required value={v.detalle} onChange={set('detalle')} />
          </div>
          <div className="col-md-4">
            <label className="form-label small fw-semibold">ID de origen</label>
            <input className="form-control" value={v.idOrigen ?? ''} onChange={set('idOrigen')} placeholder="PRY-001, BKL-CLI-…" />
          </div>
          <div className="col-md-4">
            <label className="form-label small fw-semibold">Rol</label>
            <select className="form-select" value={v.rol ?? ''} onChange={set('rol')}>
              <option value="" />
              {(catalogos['Rol del especialista'] ?? []).map((r) => <option key={r.valor}>{r.valor}</option>)}
            </select>
          </div>
          <div className="col-md-4">
            <label className="form-label small fw-semibold">H/H estimada *</label>
            <input type="number" min="0.25" step="0.25" className="form-control" required value={v.hhEstimada} onChange={set('hhEstimada')} />
          </div>
          <div className="col-md-6">
            <label className="form-label small fw-semibold">F. Inicio planificado *</label>
            <input type="date" className="form-control" required value={v.fInicioPlan ?? ''} onChange={set('fInicioPlan')} />
          </div>
          <div className="col-md-6">
            <label className="form-label small fw-semibold">F. Cierre planificado *</label>
            <input type="date" className="form-control" required value={v.fCierrePlan ?? ''} onChange={set('fCierrePlan')} />
          </div>
        </div>
        <p className="small text-muted mt-3 mb-0">
          Queda como <b>sin aprobar</b>: mientras tanto puede corregir la planificación. Al aprobarla, las fechas planificadas y las H/H estimadas
          quedan bloqueadas (RF-ASG-03).
        </p>
      </form>
    </Modal>
  )
}
