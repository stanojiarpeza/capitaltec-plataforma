import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { fechas, formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { BotonesExportar, Etiqueta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'

// Columnas de PRY_Proyectos y PRY_Actividades de la plantilla v3.1 (exportación RF-TAB-09)
export const COLS_PROYECTO = [
  { t: 'ID_Proyecto', v: (p) => p.idProyecto },
  { t: 'Proyecto', v: (p) => p.nombre },
  { t: 'Tipo', v: (p) => p.tipo },
  { t: 'ID_Cliente', v: (p) => p.idCliente },
  { t: 'Sponsor', v: (p) => p.sponsor },
  { t: 'Responsable del proyecto', v: (p) => p.responsable },
  { t: 'Frente', v: (p) => p.frente },
  { t: 'Estado', v: (p) => p.estado },
  { t: 'Inicio planificado (línea base)', v: (p) => p.inicioPlan },
  { t: 'Fin planificado (línea base)', v: (p) => p.finPlan },
  { t: 'Línea base aprobada en', v: (p) => (p.lineaBaseAprobada ? `${p.acuerdoLineaBase} (v${p.versionLineaBase})` : 'Sin aprobar') },
  { t: 'OKR vinculado', v: (p) => p.okr },
  { t: 'Fin proyectado', v: (p) => p.finProyectado },
  { t: 'Días de desvío', v: (p) => p.diasDesvio },
  { t: 'Horas planificadas', v: (p) => p.horasPlanificadas },
  { t: 'Horas reales', v: (p) => p.horasReales },
  { t: 'Horas por completar', v: (p) => p.horasPorCompletar },
  { t: 'Horas de exceso', v: (p) => p.horasExceso },
  { t: '% de avance (ponderado por horas)', v: (p) => p.pctAvance },
  { t: '% de avance esperado', v: (p) => p.pctEsperado },
  { t: 'Actividades vencidas', v: (p) => p.actividadesVencidas },
  { t: 'Situación', v: (p) => p.situacion },
  { t: 'Alertas', v: (p) => p.alertas },
]

export const COLS_ACTIVIDAD = [
  { t: 'ID_Actividad', v: (a) => a.idActividad },
  { t: 'ID_Proyecto', v: (a) => a.idProyecto },
  { t: 'Grupo de actividades', v: (a) => a.grupo },
  { t: 'Actividad', v: (a) => a.nombre },
  { t: 'Dueño del seguimiento', v: (a) => a.dueno },
  { t: 'Inicio planificado (línea base)', v: (a) => a.inicioPlan },
  { t: 'Fin planificado (línea base)', v: (a) => a.finPlan },
  { t: 'Inicio real', v: (a) => a.inicioReal },
  { t: 'Fin estimado (actual)', v: (a) => a.finEstimado },
  { t: 'Fin real', v: (a) => a.finReal },
  { t: 'Horas planificadas', v: (a) => a.horasPlanificadas },
  { t: 'Horas reales', v: (a) => a.horasReales },
  { t: 'Horas por completar', v: (a) => a.horasPorCompletar },
  { t: '% de avance', v: (a) => a.pctAvance },
  { t: 'Estado', v: (a) => a.estado },
  { t: 'Estado del requerimiento', v: (a) => a.estadoRequerimiento },
  { t: 'Bloqueo', v: (a) => a.bloqueo },
  { t: 'Motivo del cambio de fin estimado', v: (a) => a.motivoCambioFin },
  { t: 'Fecha de última actualización', v: (a) => a.fechaUltimaActualizacion },
  { t: 'N° de especialistas asignados', v: (a) => a.especialistas },
  { t: 'Días de desvío', v: (a) => a.diasDesvio },
  { t: 'Fin proyectado', v: (a) => a.finProyectado },
  { t: 'Horas ganadas', v: (a) => a.horasGanadas },
  { t: 'Situación', v: (a) => a.situacion },
  { t: 'Horas de exceso', v: (a) => a.horasExceso },
  { t: 'Alertas', v: (a) => a.alertas },
]

export const desvio = (d) => (d == null ? '—' : `${d > 0 ? '+' : ''}${d} d`)
export const semDesvio = (d) => (d == null ? 'n' : d > 3 ? 'r' : d > 0 ? 'a' : 'g')
export const semProyecto = (sit) => semaforoSituacion(sit)

/** Barra de avance real con marca del avance esperado. */
export function Avance({ real, esperado }) {
  const r = Math.round((real ?? 0) * 100)
  const e = esperado == null ? null : Math.round(esperado * 100)
  const s = e == null ? 'n' : r >= e ? 'g' : r >= e - 10 ? 'a' : 'r'
  return (
    <span className="d-inline-flex align-items-center gap-2" title={e == null ? '' : `Esperado según la línea base: ${e} %`}>
      <span className="barra-pista" style={{ width: 70 }}>
        <span className={`barra-v s-${s}`} style={{ width: `${Math.min(100, r)}%` }} />
        {e != null && <span className="barra-meta" style={{ left: `${Math.min(100, e)}%` }} />}
      </span>
      <span className="small">{real == null ? '—' : `${r} %`}</span>
    </span>
  )
}

const VISTAS = [
  { id: 'proyectos', t: 'Proyectos (PRY-)' },
  { id: 'backlog', t: 'Backlog por cliente (BKL-)' },
  { id: 'operacion', t: 'Operación recurrente (OPS-)' },
  { id: 'actividades', t: 'Todas las actividades' },
]

/** P-10 · Proyectos y backlog: lista de proyectos, backlog por cliente, operación recurrente y actividades (MOD-07). */
export default function Proyectos() {
  const [params, setParams] = useSearchParams()
  const vista = params.get('vista') ?? 'proyectos'
  const [proyectos, setProyectos] = useState(null)
  const [actividades, setActividades] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)
  const navigate = useNavigate()

  const cargar = useCallback(() => {
    api.get('/api/proyectos').then(setProyectos).catch((e) => { setProyectos([]); setError(e) })
    api.get('/api/proyectos/actividades').then(setActividades).catch(() => setActividades([]))
  }, [])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/proyectos/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  const crear = async (v) => {
    try {
      const r = await api.post('/api/proyectos', v)
      setModal(null)
      navigate(`/proyectos/${r.idProyecto}`)
    } catch (e) {
      setError(e)
    }
  }
  const crearRq = async (v) => {
    try {
      const r = await api.post('/api/proyectos/requerimientos', v)
      setModal(null)
      setExito(`Requerimiento ${r.idActividad} registrado en el backlog ${r.idProyecto}.`)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <>
      <h1 className="titulo">Proyectos y backlog</h1>
      <p className="q">
        Proyectos con línea base aprobada en comité, backlog de requerimientos por cliente y operación recurrente. Las horas planificadas salen del Cuadro de asignación y las reales de la Hoja de Tareas.
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="d-flex flex-wrap gap-2 align-items-center mb-3">
        <div className="btn-group btn-group-sm" role="group">
          {VISTAS.map((x) => (
            <button key={x.id} className={`btn ${vista === x.id ? 'btn-primary' : 'btn-outline-primary'}`} onClick={() => cambiar('vista', x.id === 'proyectos' ? '' : x.id)}>{x.t}</button>
          ))}
        </div>
        <div className="ms-auto d-flex gap-2">
          {op?.frentesGestiona?.length > 0 && <button className="btn btn-sm btn-primary" onClick={() => setModal('proyecto')}>Nuevo proyecto, backlog u operación</button>}
          {op?.puedeRegistrarRequerimiento && <button className="btn btn-sm btn-outline-success" onClick={() => setModal('rq')}>Nuevo requerimiento (RQ-)</button>}
        </div>
      </div>

      {!proyectos || !actividades ? <p className="text-muted">Cargando…</p> : (
        <>
          {vista === 'proyectos' && <ListaProyectos filas={proyectos.filter((p) => p.tipo === 'Proyecto')} />}
          {vista === 'backlog' && <Backlog proyectos={proyectos.filter((p) => p.tipo === 'Backlog')} actividades={actividades.filter((a) => a.tipoProyecto === 'Backlog')} params={params} cambiar={cambiar} />}
          {vista === 'operacion' && <Operacion proyectos={proyectos.filter((p) => p.tipo === 'Operación recurrente')} actividades={actividades.filter((a) => a.tipoProyecto === 'Operación recurrente')} />}
          {vista === 'actividades' && <ListaActividades filas={actividades} params={params} cambiar={cambiar} setError={setError} />}
        </>
      )}

      {modal === 'proyecto' && op && <NuevoProyecto op={op} onCerrar={() => setModal(null)} onGuardar={crear} />}
      {modal === 'rq' && op && <NuevoRequerimiento op={op} onCerrar={() => setModal(null)} onGuardar={crearRq} />}
    </>
  )
}

function ListaProyectos({ filas }) {
  const navigate = useNavigate()
  const [error, setError] = useState(null)
  const abiertos = filas.filter((p) => p.estado !== 'Cerrado')
  return (
    <>
      <Aviso error={error} />
      <Tiles>
        <Tile l="Proyectos abiertos" v={abiertos.length} sub={`${filas.filter((p) => p.estado === 'En ejecución').length} en ejecución`} />
        <Tile l="Sin línea base aprobada" v={abiertos.filter((p) => !p.lineaBaseAprobada).length} s={abiertos.some((p) => !p.lineaBaseAprobada && !['Propuesto', 'Aprobado'].includes(p.estado)) ? 'a' : 'g'} sub="Sin ella no admiten actividades en curso" />
        <Tile l="Con actividades vencidas" v={abiertos.filter((p) => p.actividadesVencidas > 0).length} s={abiertos.some((p) => p.actividadesVencidas > 0) ? 'r' : 'g'} />
        <Tile l="Horas de exceso" v={`${formato.horas(abiertos.reduce((s, p) => s + Math.max(0, p.horasExceso), 0))} h`} />
      </Tiles>
      <div className="d-flex justify-content-end gap-2 my-2">
        <BotonesExportar onExportar={(fmt) => exportar('proyectos', COLS_PROYECTO, filas, fmt).catch(setError)} />
      </div>
      <div className="tabla-scroll">
        <table className="table table-sm tabla">
          <thead>
            <tr>
              <th>ID</th><th>Proyecto</th><th>Cliente</th><th>Responsable</th><th>Estado</th><th>Línea base</th>
              <th>Plan</th><th>Fin proyectado</th><th className="text-end">Desvío</th><th>Avance</th>
              <th className="text-end">H plan</th><th className="text-end">H reales</th><th className="text-end">Exceso</th><th>Situación</th>
            </tr>
          </thead>
          <tbody>
            {filas.map((p) => (
              <tr key={p.idProyecto} className={`fila-click ${p.estado === 'Cerrado' ? 'inactivo' : ''}`} onClick={() => navigate(`/proyectos/${p.idProyecto}`)}>
                <td className="id">{p.idProyecto}</td>
                <td>{p.nombre}</td>
                <td>{p.idCliente}</td>
                <td>{p.responsable}</td>
                <td>{p.estado}</td>
                <td className="small">{p.lineaBaseAprobada ? `v${p.versionLineaBase} · ${p.acuerdoLineaBase}` : <span className="text-danger">Sin aprobar</span>}</td>
                <td className="small text-nowrap">{formato.fecha(p.inicioPlan)} – {formato.fecha(p.finPlan)}</td>
                <td>{formato.fecha(p.finProyectado)}</td>
                <td className="text-end"><Etiqueta s={semDesvio(p.diasDesvio)}>{desvio(p.diasDesvio)}</Etiqueta></td>
                <td><Avance real={p.pctAvance} esperado={p.pctEsperado} /></td>
                <td className="text-end">{formato.horas(p.horasPlanificadas)}</td>
                <td className="text-end">{formato.horas(p.horasReales)}</td>
                <td className={`text-end ${p.horasExceso > 0 ? 'text-danger fw-semibold' : ''}`}>{formato.horas(p.horasExceso)}</td>
                <td><Etiqueta s={semProyecto(p.situacion)}>{p.situacion}</Etiqueta></td>
              </tr>
            ))}
            {filas.length === 0 && <tr><td colSpan={14} className="text-muted">No hay proyectos que su rol pueda ver. Se cargan desde PRY_Proyectos o los crea el líder de Proyectos Estratégicos.</td></tr>}
          </tbody>
        </table>
      </div>
    </>
  )
}

const semRq = (e) => ({ Recibido: 'n', 'En análisis': 'n', Estimado: 'n', Aprobado: 'g', Planificado: 'g', 'En desarrollo': 'a', 'En pruebas': 'a', Entregado: 'g', Cerrado: 'g', Rechazado: 'r' })[e] ?? 'n'

function Backlog({ proyectos, actividades, params, cambiar }) {
  const navigate = useNavigate()
  const [error, setError] = useState(null)
  const cliente = params.get('cliente') ?? ''
  const abiertos = params.get('cerrados') !== '1'
  const filas = actividades.filter((a) => (!cliente || a.idCliente === cliente) && (!abiertos || a.abierta))
  const porCliente = useMemo(() => {
    const m = {}
    for (const a of actividades) {
      const k = a.idCliente ?? '(sin cliente)'
      m[k] ??= { abiertos: 0, horas: 0, vencidos: 0 }
      if (a.abierta) {
        m[k].abiertos++
        m[k].horas += a.horasPorCompletar ?? 0
        if (a.situacion === 'Vencida') m[k].vencidos++
      }
    }
    return m
  }, [actividades])
  return (
    <>
      <Aviso error={error} />
      <div className="row g-3 mb-2">
        {proyectos.map((p) => (
          <div className="col-md-6 col-xl-4" key={p.idProyecto}>
            <div role="button" tabIndex={0} className={`tarjeta h-100 ${cliente === p.idCliente ? 'border border-primary' : ''}`} onClick={() => cambiar('cliente', cliente === p.idCliente ? '' : p.idCliente)}>
              <div className="d-flex">
                <span className="fw-semibold me-auto">{p.idProyecto}</span>
                <Link className="small" to={`/proyectos/${p.idProyecto}`} onClick={(e) => e.stopPropagation()}>Ficha →</Link>
              </div>
              <div className="small text-muted">{p.cliente ?? p.idCliente} · responsable {p.responsable ?? '—'}</div>
              <div className="mt-1">
                <b>{porCliente[p.idCliente]?.abiertos ?? 0}</b> abiertos · {formato.horas(porCliente[p.idCliente]?.horas ?? 0)} h por completar
                {porCliente[p.idCliente]?.vencidos > 0 && <span className="text-danger"> · {porCliente[p.idCliente].vencidos} vencidos</span>}
              </div>
            </div>
          </div>
        ))}
        {proyectos.length === 0 && <p className="text-muted">Aún no hay backlogs: se crean con el primer requerimiento de cada cliente.</p>}
      </div>
      <div className="d-flex flex-wrap gap-2 align-items-center mb-2">
        <div className="form-check form-switch">
          <input className="form-check-input" type="checkbox" id="sw-cerr" checked={!abiertos} onChange={(e) => cambiar('cerrados', e.target.checked ? '1' : '')} />
          <label className="form-check-label small" htmlFor="sw-cerr">Incluir cerrados y rechazados</label>
        </div>
        {cliente && <button className="btn btn-sm btn-link" onClick={() => cambiar('cliente', '')}>Quitar filtro de cliente</button>}
        <div className="ms-auto d-flex gap-2"><BotonesExportar onExportar={(fmt) => exportar('backlog', COLS_ACTIVIDAD, filas, fmt).catch(setError)} /></div>
      </div>
      <div className="tabla-scroll">
        <table className="table table-sm tabla">
          <thead>
            <tr><th>ID</th><th>Cliente</th><th>Requerimiento</th><th>Solicitante</th><th>Solicitud</th><th>Esperada</th><th>Estado</th><th>Plan</th><th className="text-end">H por completar</th><th>Avance</th><th>Situación</th><th>Origen</th></tr>
          </thead>
          <tbody>
            {filas.map((a) => (
              <tr key={a.idActividad} className={`fila-click ${a.abierta ? '' : 'inactivo'}`} onClick={() => navigate(`/proyectos/actividades/${a.idActividad}`)}>
                <td className="id">{a.idActividad}</td>
                <td>{a.idCliente}</td>
                <td>{a.nombre}</td>
                <td>{a.solicitante}</td>
                <td>{formato.fecha(a.fechaSolicitud)}</td>
                <td>{formato.fecha(a.fechaEsperada)}</td>
                <td><Etiqueta s={semRq(a.estadoRequerimiento)}>{a.estadoRequerimiento ?? a.estado}</Etiqueta></td>
                <td className="small text-nowrap">{a.finPlan ? `${formato.fecha(a.inicioPlan)} – ${formato.fecha(a.finPlan)}` : '—'}</td>
                <td className="text-end">{formato.horas(a.horasPorCompletar)}</td>
                <td>{formato.pct0(a.pctAvance)}</td>
                <td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                <td className="small">{a.idProyectoEscalado ? `→ ${a.idProyectoEscalado}` : a.idTicketOrigen ?? ''}</td>
              </tr>
            ))}
            {filas.length === 0 && <tr><td colSpan={12} className="text-muted">Sin requerimientos.</td></tr>}
          </tbody>
        </table>
      </div>
    </>
  )
}

function Operacion({ proyectos, actividades }) {
  const navigate = useNavigate()
  return (
    <>
      <p className="small text-muted">RF-PRY-03 · La operación recurrente de cada frente es un proyecto interno, para que la carga refleje todo el trabajo.</p>
      {proyectos.map((p) => (
        <div key={p.idProyecto} className="sec">
          <div className="d-flex align-items-baseline gap-2 mb-1">
            <Link className="fw-semibold" to={`/proyectos/${p.idProyecto}`}>{p.idProyecto}</Link>
            <span>{p.nombre}</span>
            <span className="small text-muted">· {p.frente} · {p.responsable} · {formato.horas(p.horasReales)} h reales de {formato.horas(p.horasPlanificadas)} h planificadas</span>
          </div>
          <table className="table table-sm tabla">
            <thead><tr><th>ID</th><th>Actividad</th><th>Dueño</th><th>Plan</th><th className="text-end">Especialistas</th><th className="text-end">H plan</th><th className="text-end">H reales</th><th>Estado</th><th>Alertas</th></tr></thead>
            <tbody>
              {actividades.filter((a) => a.idProyecto === p.idProyecto).map((a) => (
                <tr key={a.idActividad} className="fila-click" onClick={() => navigate(`/proyectos/actividades/${a.idActividad}`)}>
                  <td className="id">{a.idActividad}</td><td>{a.nombre}</td><td>{a.dueno}</td>
                  <td className="small text-nowrap">{formato.fecha(a.inicioPlan)} – {formato.fecha(a.finPlan)}</td>
                  <td className="text-end">{a.especialistas}</td><td className="text-end">{formato.horas(a.horasPlanificadas)}</td>
                  <td className="text-end">{formato.horas(a.horasReales)}</td><td>{a.estado}</td><td className="small text-danger">{a.alertas}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ))}
      {proyectos.length === 0 && <p className="text-muted">Sin operaciones recurrentes registradas.</p>}
    </>
  )
}

function ListaActividades({ filas, params, cambiar, setError }) {
  const navigate = useNavigate()
  const situacion = params.get('situacion') ?? ''
  const tipo = params.get('tipo') ?? ''
  const soloAbiertas = params.get('todas') !== '1'
  const lista = filas.filter((a) => (!situacion || a.situacion === situacion) && (!tipo || a.tipoProyecto === tipo) && (!soloAbiertas || a.abierta))
  const situaciones = [...new Set(filas.map((a) => a.situacion))].sort()
  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div>
          <label className="form-label small mb-0">Tipo</label>
          <select className="form-select form-select-sm" value={tipo} onChange={(e) => cambiar('tipo', e.target.value)}>
            <option value="">Todos</option>
            {['Proyecto', 'Backlog', 'Operación recurrente'].map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Situación</label>
          <select className="form-select form-select-sm" value={situacion} onChange={(e) => cambiar('situacion', e.target.value)}>
            <option value="">Todas</option>
            {situaciones.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div className="form-check form-switch ms-2">
          <input className="form-check-input" type="checkbox" id="sw-todas" checked={!soloAbiertas} onChange={(e) => cambiar('todas', e.target.checked ? '1' : '')} />
          <label className="form-check-label small" htmlFor="sw-todas">Incluir terminadas y canceladas</label>
        </div>
        <div className="ms-auto d-flex gap-2"><BotonesExportar onExportar={(fmt) => exportar('actividades', COLS_ACTIVIDAD, lista, fmt).catch(setError)} /></div>
      </div>
      <TablaActividades filas={lista} onClick={(a) => navigate(`/proyectos/actividades/${a.idActividad}`)} conProyecto />
    </>
  )
}

/** Tabla de actividades (lista de nivel 2), compartida con la ficha del proyecto y el tablero. */
export function TablaActividades({ filas, onClick, conProyecto = false }) {
  return (
    <div className="tabla-scroll">
      <table className="table table-sm tabla">
        <thead>
          <tr>
            <th>ID</th>{conProyecto && <th>Proyecto</th>}<th>Grupo</th><th>Actividad</th><th>Dueño</th><th>Plan (línea base)</th><th>Inicio real</th><th>Fin estimado</th><th>Fin real</th>
            <th className="text-end">Desvío</th><th className="text-end">H plan</th><th className="text-end">H reales</th><th className="text-end">Por completar</th><th className="text-end">Exceso</th><th>Avance</th><th>Estado</th><th>Situación</th><th>Alertas</th>
          </tr>
        </thead>
        <tbody>
          {filas.map((a) => (
            <tr key={a.idActividad} className={`${onClick ? 'fila-click' : ''} ${a.abierta ? '' : 'inactivo'}`} onClick={onClick ? () => onClick(a) : undefined}>
              <td className="id">{a.idActividad}</td>
              {conProyecto && <td className="small">{a.idProyecto}</td>}
              <td className="small">{a.grupo}</td>
              <td>{a.nombre}</td>
              <td className="small">{a.dueno}</td>
              <td className="small text-nowrap">{a.finPlan ? `${formato.fecha(a.inicioPlan)} – ${formato.fecha(a.finPlan)}` : '—'}</td>
              <td className="small">{formato.fecha(a.inicioReal)}</td>
              <td className="small">{formato.fecha(a.finEstimado)}{a.motivoCambioFin ? <div className="text-muted">{a.motivoCambioFin}</div> : null}</td>
              <td className="small">{formato.fecha(a.finReal)}</td>
              <td className="text-end"><Etiqueta s={semDesvio(a.diasDesvio)}>{desvio(a.diasDesvio)}</Etiqueta></td>
              <td className="text-end">{formato.horas(a.horasPlanificadas)}</td>
              <td className="text-end">{formato.horas(a.horasReales)}</td>
              <td className="text-end">{formato.horas(a.horasPorCompletar)}</td>
              <td className={`text-end ${a.horasExceso > 0 ? 'text-danger fw-semibold' : ''}`}>{formato.horas(a.horasExceso)}</td>
              <td>{formato.pct0(a.pctAvance)}</td>
              <td className="small">{a.estadoRequerimiento ?? a.estado}{a.bloqueo && a.bloqueo !== 'Ninguno' ? ` (${a.bloqueo})` : ''}</td>
              <td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
              <td className="small text-danger">{a.alertas}</td>
            </tr>
          ))}
          {filas.length === 0 && <tr><td colSpan={conProyecto ? 18 : 17} className="text-muted">Sin actividades.</td></tr>}
        </tbody>
      </table>
    </div>
  )
}

function NuevoProyecto({ op, onCerrar, onGuardar }) {
  const [v, setV] = useState({
    tipo: 'Proyecto', nombre: '', frente: op.frentesGestiona.includes('Proyectos Estratégicos') ? 'Proyectos Estratégicos' : op.frentesGestiona[0],
    idCliente: '', sponsor: '', responsable: op.usuario ?? '', inicioPlan: '', finPlan: '', okr: '', descripcion: '', sufijo: '',
  })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo="Nuevo proyecto, backlog u operación" boton="Crear" ancho="modal-lg" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, idCliente: v.idCliente || null, inicioPlan: v.inicioPlan || null, finPlan: v.finPlan || null, sufijo: v.sufijo || null })}>
      <Campo l="Tipo *" col="col-md-4">
        <select className="form-select" value={v.tipo} onChange={set('tipo')}>
          <option>Proyecto</option><option>Backlog</option><option>Operación recurrente</option>
        </select>
      </Campo>
      <Campo l="Frente *" col="col-md-4" ayuda="Lo administra el líder de este frente">
        <select className="form-select" value={v.frente} onChange={set('frente')}>
          {op.frentesGestiona.map((x) => <option key={x}>{x}</option>)}
        </select>
      </Campo>
      <Campo l={v.tipo === 'Backlog' ? 'Cliente *' : 'Cliente'} col="col-md-4">
        <select className="form-select" value={v.idCliente} required={v.tipo === 'Backlog'} onChange={set('idCliente')}>
          <option value="">{v.tipo === 'Operación recurrente' ? 'INTERNO' : '—'}</option>
          {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
        </select>
      </Campo>
      <Campo l="Nombre *">
        <input className="form-control" required value={v.nombre} onChange={set('nombre')}
          placeholder={v.tipo === 'Backlog' ? 'Backlog de requerimientos – cliente' : v.tipo === 'Operación recurrente' ? 'Operación recurrente de …' : 'Proyecto X – implementación para …'} />
      </Campo>
      <Campo l="Sponsor" col="col-md-6"><input className="form-control" value={v.sponsor} onChange={set('sponsor')} /></Campo>
      <Campo l="Responsable" col="col-md-6">
        <input className="form-control" list="personas-pry" value={v.responsable} onChange={set('responsable')} />
        <datalist id="personas-pry">{op.personas.map((p) => <option key={p.idPersona} value={p.nombre} />)}</datalist>
      </Campo>
      <Campo l="Inicio planificado" col="col-md-4"><input type="date" className="form-control" value={v.inicioPlan} onChange={set('inicioPlan')} /></Campo>
      <Campo l="Fin planificado" col="col-md-4"><input type="date" className="form-control" value={v.finPlan} onChange={set('finPlan')} /></Campo>
      {v.tipo === 'Proyecto' && <Campo l="OKR vinculado" col="col-md-4"><input className="form-control" value={v.okr} onChange={set('okr')} /></Campo>}
      {v.tipo === 'Operación recurrente' && <Campo l="Sufijo del ID (OPS-…)" col="col-md-4" ayuda="Por defecto, las iniciales del frente (MYS)"><input className="form-control" value={v.sufijo} onChange={set('sufijo')} /></Campo>}
      <Campo l="Descripción"><textarea className="form-control" rows={2} value={v.descripcion} onChange={set('descripcion')} /></Campo>
      <p className="col-12 small text-muted mb-0">
        {v.tipo === 'Proyecto'
          ? 'El proyecto nace Propuesto con ID PRY- del sistema. Sus fechas planificadas quedan bloqueadas cuando se aprueba la línea base con un acuerdo de comité.'
          : v.tipo === 'Backlog'
            ? 'Un backlog por cliente: BKL-<ID_Cliente>. Nace en ejecución; sus requerimientos RQ- se registran aparte.'
            : 'La operación recurrente nace en ejecución con ID OPS-<frente>.'}
      </p>
    </Formulario>
  )
}

export function NuevoRequerimiento({ op, onCerrar, onGuardar, clienteFijo }) {
  const [v, setV] = useState({ idCliente: clienteFijo ?? '', nombre: '', solicitante: '', fechaSolicitud: fechas.hoyLima(), necesidad: '', fechaEsperada: '', idContrato: '', grupo: '', dueno: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const cliente = op.clientes.find((c) => c.idCliente === v.idCliente)
  return (
    <Formulario titulo="Nuevo requerimiento de cliente (RQ-)" boton="Registrar" ancho="modal-lg" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, fechaEsperada: v.fechaEsperada || null, idContrato: v.idContrato || null, grupo: v.grupo || null, dueno: v.dueno || null })}>
      <Campo l="Cliente *" col="col-md-6">
        <select className="form-select" required value={v.idCliente} disabled={!!clienteFijo} onChange={set('idCliente')}>
          <option value="">Elija…</option>
          {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
        </select>
      </Campo>
      <Campo l="Contrato" col="col-md-6"><input className="form-control" value={v.idContrato} onChange={set('idContrato')} placeholder={cliente?.idContrato ?? ''} /></Campo>
      <Campo l="Título del requerimiento *"><input className="form-control" required value={v.nombre} onChange={set('nombre')} /></Campo>
      <Campo l="Solicitante *" col="col-md-6"><input className="form-control" required value={v.solicitante} onChange={set('solicitante')} /></Campo>
      <Campo l="Fecha de solicitud *" col="col-md-3"><input type="date" className="form-control" required value={v.fechaSolicitud} onChange={set('fechaSolicitud')} /></Campo>
      <Campo l="Fecha esperada" col="col-md-3"><input type="date" className="form-control" value={v.fechaEsperada} onChange={set('fechaEsperada')} /></Campo>
      <Campo l="Necesidad del cliente *"><textarea className="form-control" rows={3} required value={v.necesidad} onChange={set('necesidad')} /></Campo>
      <Campo l="Grupo" col="col-md-6"><input className="form-control" value={v.grupo} onChange={set('grupo')} placeholder="Requerimientos" /></Campo>
      <Campo l="Dueño del seguimiento" col="col-md-6">
        <input className="form-control" list="personas-rq" value={v.dueno} onChange={set('dueno')} placeholder="Responsable del backlog" />
        <datalist id="personas-rq">{op.personas.map((p) => <option key={p.idPersona} value={p.nombre} />)}</datalist>
      </Campo>
      <p className="col-12 small text-muted mb-0">El requerimiento entra al backlog BKL- de su cliente en estado Recibido (si el backlog no existe, se crea). Sus horas se imputan al cliente.</p>
    </Formulario>
  )
}
