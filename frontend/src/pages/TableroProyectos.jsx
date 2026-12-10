import { useEffect, useMemo, useState } from 'react'
import { Link, Route, Routes, useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Barras, BotonesExportar, Calor, Cronograma, Etiqueta, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { Avance, COLS_ACTIVIDAD, TablaActividades, desvio, semDesvio } from './Proyectos.jsx'

// RF-TAB-06 · ficha técnica de los indicadores del frente (sección 6.9 del documento v3.1)
const FICHAS = [
  { n: 'Actividades vencidas frente a la línea base', t: 'KPI', f: 'Actividades abiertas con hoy > fin planificado ÷ actividades abiertas con línea base, en proyectos PRY-', fu: 'PRY_Actividades: fechas planificadas y estado', fr: 'Semanal', m: '0 %', u: 'Verde 0; ámbar ≤ 10 %; rojo > 10 % (ejemplo)', r: 'Carlos Gonzales' },
  { n: 'Días promedio de desvío', t: 'KPI', f: 'Promedio de los días de desvío de las actividades con línea base (fin real, o el mayor entre fin estimado y hoy, − fin planificado); las adelantadas cuentan 0', fu: 'Fechas planificadas, estimadas y reales', fr: 'Semanal', m: '0 d', u: 'Verde 0; ámbar ≤ 3 d; rojo > 3 d (ejemplo)', r: 'Carlos Gonzales' },
  { n: 'Horas de exceso sobre lo planificado', t: 'KPI', f: 'Por proyecto: horas reales (Hoja de Tareas) + horas por completar − horas planificadas (Cuadro de asignación); se suman los excesos positivos de los proyectos abiertos', fu: 'Cuadro de asignación, Hoja de Tareas, PRY_Actividades', fr: 'Semanal', m: '0 h', u: 'Informativo', r: 'Carlos Gonzales' },
  { n: 'Especialistas sobreasignados', t: 'KRI', f: 'Especialistas con asignaciones abiertas en proyectos cuya carga supera el 100 % de su capacidad asignable en alguna de las próximas semanas (RN-13)', fu: 'Cuadro de asignación, capacidad', fr: 'Semanal', m: '0', u: 'Rojo desde 1', r: 'Carlos Gonzales' },
  { n: 'Avance ponderado por horas', t: 'KPI', f: 'Σ (% de avance × horas planificadas de cada actividad) ÷ Σ horas planificadas; el esperado usa la fracción transcurrida de la línea base de cada actividad', fu: 'PRY_Actividades', fr: 'Semanal', m: 'Avance ≥ esperado', u: 'Verde ≥ esperado; ámbar hasta 10 puntos debajo; rojo más', r: 'Responsable del proyecto' },
  { n: 'Avance de OKR', t: 'OKR', f: 'Avance ponderado por horas de los proyectos vinculados a cada resultado clave', fu: 'OKR vinculado del proyecto', fr: 'Mensual', m: 'Según el OKR', u: 'Informativo', r: 'Gerencia' },
]

/** P-19 · Tablero de Proyectos Estratégicos (RF-TAB-01 a 04): ¿los proyectos avanzan según la línea base y con qué recursos? */
export default function TableroProyectos() {
  const { usuario } = useAuth()
  const [params, setParams] = useSearchParams()
  const [t, setT] = useState(null)
  const [error, setError] = useState(null)
  const [cortes, setCortes] = useState([])
  const [clientes, setClientes] = useState([])

  const corte = params.get('corte') ?? ''
  const cliente = params.get('cliente') ?? ''
  const tipo = params.get('tipo') ?? ''
  const consulta = useMemo(() => {
    const q = new URLSearchParams()
    if (corte) q.set('corte', corte)
    if (cliente) q.set('cliente', cliente)
    if (tipo) q.set('tipo', tipo)
    return q.toString()
  }, [corte, cliente, tipo])

  useEffect(() => {
    setError(null)
    api.get(`/api/tableros/proyectos?${consulta}`).then(setT).catch((e) => { setT(null); setError(e) })
  }, [consulta])
  useEffect(() => {
    if (puede.leerCortes(usuario)) api.get('/api/cortes').then(setCortes).catch(() => setCortes([]))
    api.get('/api/proyectos/opciones').then((o) => setClientes(o.clientes)).catch(() => setClientes([]))
  }, [usuario])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        {puede.leerCortes(usuario) && (
          <div>
            <label className="form-label small mb-0">Datos</label>
            <select className="form-select form-select-sm" value={corte} onChange={(e) => cambiar('corte', e.target.value)}>
              <option value="">En línea</option>
              {cortes.map((c) => <option key={c.id} value={c.id}>Corte {c.tipo.toLowerCase()} v{c.version} · {formato.fecha(c.fechaDatos)}{c.comite ? ` · ${c.comite}` : ''}</option>)}
            </select>
          </div>
        )}
        <div>
          <label className="form-label small mb-0">Cliente</label>
          <select className="form-select form-select-sm" value={cliente} onChange={(e) => cambiar('cliente', e.target.value)}>
            <option value="">Todos</option>
            {clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Tipo</label>
          <select className="form-select form-select-sm" value={tipo} onChange={(e) => cambiar('tipo', e.target.value)}>
            <option value="">Proyectos, backlog y operación</option>
            {['Proyecto', 'Backlog', 'Operación recurrente'].map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        {t && (
          <div className="ms-auto d-flex flex-wrap gap-2">
            <span className="pill">{t.fuente === 'Corte' ? `Corte ${t.tipoCorte} · ${formato.fechaHora(t.fechaCorteUtc)}` : `En línea · ${formato.fechaHora(t.fechaCorteUtc)}`}</span>
            <span className="pill" title="Índice de calidad del dato (RN-19)">Calidad del dato: <b>{formato.pct0(t.indiceCalidad)}</b></span>
          </div>
        )}
      </div>
      <Aviso error={error} />
      {!t && !error && <p className="text-muted">Cargando…</p>}
      {t && (
        <Routes>
          <Route index element={<Nivel1 t={t} />} />
          <Route path="actividades" element={<ListaActividades t={t} />} />
        </Routes>
      )}
    </>
  )
}

function Nivel1({ t }) {
  const navigate = useNavigate()
  const b = t.base
  const proyectos = b.proyectos.filter((p) => p.tipo === 'Proyecto')
  const abiertos = proyectos.filter((p) => p.estado !== 'Cerrado')
  const ir = (enlace) => {
    if (!enlace) return
    if (enlace.startsWith('#')) document.getElementById(enlace.slice(1))?.scrollIntoView({ behavior: 'smooth' })
    else if (enlace.startsWith('/')) navigate(enlace)
    else navigate(enlace + (window.location.search ? (enlace.includes('?') ? '&' : '?') + window.location.search.slice(1) : ''))
  }
  const bloqueadas = b.actividades.filter((a) => a.abierta && (a.estado === 'Bloqueada' || (a.bloqueo && a.bloqueo !== 'Ninguno')))
  const decisiones = [
    ...b.proyectos.filter((p) => p.estado === 'Propuesto').map((p) => ({ id: p.idProyecto, texto: `${p.idProyecto} · ${p.nombre}: propuesto, por aprobar en comité`, enlace: `/proyectos/${p.idProyecto}` })),
    ...b.proyectos.filter((p) => p.tipo === 'Proyecto' && !p.lineaBaseAprobada && ['Aprobado', 'En planificación'].includes(p.estado)).map((p) => ({ id: p.idProyecto + 'lb', texto: `${p.idProyecto} · ${p.nombre}: línea base por aprobar`, enlace: `/proyectos/${p.idProyecto}` })),
    ...b.actividades.filter((a) => a.estadoRequerimiento === 'Estimado').map((a) => ({ id: a.idActividad, texto: `${a.idActividad} · ${a.nombre}: estimado (${formato.horas(a.horasPorCompletar)} h), por aprobar o rechazar`, enlace: `/proyectos/actividades/${a.idActividad}` })),
  ]
  const conDesvio = abiertos.filter((p) => p.diasDesvio != null).sort((x, y) => (y.diasDesvio ?? 0) - (x.diasDesvio ?? 0))

  return (
    <>
      <h1 className="titulo">Proyectos Estratégicos</h1>
      <p className="q">¿Los proyectos avanzan según la línea base y con qué recursos? · {t.titular}</p>

      <Seccion titulo="Excepciones" sub="Agenda por excepción (RF-ALE-03): actividades vencidas, en riesgo, sin actualizar o bloqueadas, y proyectos sin línea base">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th /><th>Ítem</th><th>Detalle</th><th>Responsable</th></tr></thead>
            <tbody>
              {t.alertas.slice(0, 15).map((a) => (
                <tr key={a.id + a.tipo} className="fila-click" onClick={() => navigate(a.enlace)}>
                  <td><Etiqueta s={a.nivel}>{a.tipo}</Etiqueta></td><td className="id">{a.id}</td><td>{a.texto}</td><td className="small">{a.responsable}</td>
                </tr>
              ))}
              {t.alertas.length === 0 && <tr><td colSpan={4} className="text-muted">Sin excepciones.</td></tr>}
            </tbody>
          </table>
          {t.alertas.length > 15 && <p className="small text-muted mt-1 mb-0">Y {t.alertas.length - 15} más en la <Link to="actividades">lista de actividades</Link>.</p>}
        </div>
      </Seccion>

      <Seccion titulo="Indicadores del frente" sub="Clic en un indicador para ver el detalle (nivel 2)">
        <Tiles>
          {t.indicadores.map((i) => (
            <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle} onClick={i.enlace ? () => ir(i.enlace) : undefined} />
          ))}
        </Tiles>
      </Seccion>

      <Seccion titulo="Portafolio de proyectos" sub="Avance real (barra) frente al esperado según la línea base (marca) · clic para la ficha">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Proyecto</th><th>Cliente</th><th>Estado</th><th>Línea base</th><th>Fin plan</th><th>Fin proyectado</th><th className="text-end">Desvío</th><th>Avance</th><th className="text-end">H plan</th><th className="text-end">H reales</th><th className="text-end">Exceso</th><th className="text-end">Vencidas</th><th>Situación</th></tr></thead>
            <tbody>
              {proyectos.map((p) => (
                <tr key={p.idProyecto} className={`fila-click ${p.estado === 'Cerrado' ? 'inactivo' : ''}`} onClick={() => navigate(`/proyectos/${p.idProyecto}`)}>
                  <td className="id">{p.idProyecto}</td><td>{p.nombre}</td><td>{p.idCliente}</td><td>{p.estado}</td>
                  <td className="small">{p.lineaBaseAprobada ? `v${p.versionLineaBase} · ${p.acuerdoLineaBase}` : <span className="text-danger">Sin aprobar</span>}</td>
                  <td>{formato.fecha(p.finPlan)}</td><td>{formato.fecha(p.finProyectado)}</td>
                  <td className="text-end"><Etiqueta s={semDesvio(p.diasDesvio)}>{desvio(p.diasDesvio)}</Etiqueta></td>
                  <td><Avance real={p.pctAvance} esperado={p.pctEsperado} /></td>
                  <td className="text-end">{formato.horas(p.horasPlanificadas)}</td><td className="text-end">{formato.horas(p.horasReales)}</td>
                  <td className={`text-end ${p.horasExceso > 0 ? 'text-danger fw-semibold' : ''}`}>{formato.horas(p.horasExceso)}</td>
                  <td className="text-end">{p.actividadesVencidas || ''}</td>
                  <td><Etiqueta s={semaforoSituacion(p.situacion)}>{p.situacion}</Etiqueta></td>
                </tr>
              ))}
              {proyectos.length === 0 && <tr><td colSpan={14} className="text-muted">Sin proyectos con estos filtros.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Desvío de fecha de fin por proyecto" sub="Días entre el fin proyectado (máximo de sus actividades) y el fin de la línea base">
            <Barras max={Math.max(5, ...conDesvio.map((p) => Math.abs(p.diasDesvio)))}
              items={conDesvio.map((p) => ({ l: `${p.idProyecto} · ${p.nombre}`, v: Math.max(0, p.diasDesvio), s: semDesvio(p.diasDesvio), txt: desvio(p.diasDesvio), onClick: () => navigate(`/proyectos/${p.idProyecto}`) }))} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Actividades bloqueadas y decisiones" sub="Lo que el comité debe destrabar o decidir">
            <ul className="list-unstyled small mb-0">
              {bloqueadas.map((a) => (
                <li key={a.idActividad} className="mb-1">
                  <Etiqueta s="r">Bloqueada · {a.bloqueo}</Etiqueta>{' '}
                  <Link to={`/proyectos/actividades/${a.idActividad}`}>{a.idActividad}</Link> {a.nombre} <span className="text-muted">({a.dueno})</span>
                </li>
              ))}
              {decisiones.map((d) => (
                <li key={d.id} className="mb-1"><Etiqueta s="a">Decisión</Etiqueta> <Link to={d.enlace}>{d.texto}</Link></li>
              ))}
              {bloqueadas.length === 0 && decisiones.length === 0 && <li className="text-muted">Nada bloqueado ni por decidir.</li>}
            </ul>
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Cronograma del portafolio" sub="Línea base de cada proyecto frente a su fin proyectado">
        <Cronograma hoy={b.hoy} filas={abiertos.filter((p) => p.inicioPlan).map((p) => ({
          id: p.idProyecto, l: `${p.idProyecto} · ${p.nombre}`, ini: p.inicioPlan, fin: p.finPlan, iniEst: p.inicioPlan, finEst: p.finProyectado ?? p.finPlan,
          s: semaforoSituacion(p.situacion), onClick: () => navigate(`/proyectos/${p.idProyecto}`),
        }))} />
      </Seccion>

      <Seccion titulo={`Carga de especialistas · próximas ${b.semanas.length} semanas`} sub="Especialistas con asignaciones abiertas en actividades de proyectos · % de su capacidad asignable (todas sus asignaciones)">
        <div id="carga" />
        <Calor semanas={b.semanas} filas={b.carga.map((c) => ({ id: c.idPersona, l: `${c.nombre} (${c.codigos.join(', ')})`, carga: c.carga }))}
          onClick={(id) => navigate(`/tableros/especialistas/persona/${id}`)} />
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <div id="okr" />
          <Tarjeta titulo="Avance de OKR" sub="Proyectos vinculados a cada resultado clave · avance ponderado por horas">
            {t.okrs.length === 0 ? <p className="small text-muted mb-0">Ningún proyecto tiene un OKR vinculado. Se indica en la ficha del proyecto.</p> : (
              <Barras max={100} items={t.okrs.map((o) => ({
                l: o.okr, v: Math.round((o.avance ?? 0) * 100), meta: o.esperado == null ? null : Math.round(o.esperado * 100),
                s: o.esperado == null || o.avance >= o.esperado ? 'g' : 'a', txt: `${formato.pct0(o.avance)} · ${o.detalle}`,
              }))} />
            )}
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Origen y calidad del dato" sub={`${t.camposCompletos} de ${t.camposEvaluados} campos obligatorios completos en proyectos y actividades abiertos`}>
            <table className="table table-sm tabla mb-2">
              <thead><tr><th>Campo con defectos</th><th className="text-end">Ítems</th></tr></thead>
              <tbody>
                {t.defectosCalidad.map((d) => <tr key={d.clave}><td>{d.nombre}</td><td className="text-end">{d.evaluados}</td></tr>)}
                {t.defectosCalidad.length === 0 && <tr><td colSpan={2} className="text-muted">Sin defectos.</td></tr>}
              </tbody>
            </table>
            <p className="small text-muted mb-0">
              Origen: proyectos y actividades de la plataforma (MOD-07) o migrados de PRY_Proyectos y PRY_Actividades; horas planificadas del Cuadro de asignación y reales de la Hoja de Tareas.
              {' '}{b.proyectos.filter((p) => p.fuente === 'Plantilla v3.1').length} de {b.proyectos.length} proyectos vienen de la plantilla.
            </p>
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Ficha técnica de los indicadores" sub="RF-TAB-06 · sección 6.9 del documento v3.1">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Indicador</th><th>Tipo</th><th>Fórmula</th><th>Fuente</th><th>Frecuencia</th><th>Meta</th><th>Umbrales</th><th>Responsable</th></tr></thead>
            <tbody>
              {FICHAS.map((x) => <tr key={x.n}><td>{x.n}</td><td>{x.t}</td><td className="small">{x.f}</td><td className="small">{x.fu}</td><td>{x.fr}</td><td>{x.m}</td><td className="small">{x.u}</td><td>{x.r}</td></tr>)}
            </tbody>
          </table>
        </div>
      </Seccion>
    </>
  )
}

/** Nivel 2: actividades del tablero con el filtro del indicador elegido. */
function ListaActividades({ t }) {
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [error, setError] = useState(null)
  const situacion = params.get('situacion')
  const orden = params.get('orden')
  let lista = t.base.actividades.filter((a) => a.abierta || situacion)
  if (situacion) lista = lista.filter((a) => a.situacion === situacion)
  if (orden === 'desvio') lista = [...lista].filter((a) => a.diasDesvio > 0).sort((x, y) => y.diasDesvio - x.diasDesvio)
  if (orden === 'exceso') lista = [...lista].filter((a) => a.horasExceso > 0).sort((x, y) => y.horasExceso - x.horasExceso)
  const titulo = situacion ? `Actividades: ${situacion}` : orden === 'desvio' ? 'Actividades con desvío' : orden === 'exceso' ? 'Actividades con horas de exceso' : 'Actividades abiertas'
  const volver = new URLSearchParams(params)
  volver.delete('situacion')
  volver.delete('orden')
  return (
    <>
      <div className="migas"><Link to={`/tableros/proyectos${volver.toString() ? '?' + volver : ''}`}>← Tablero de Proyectos Estratégicos</Link></div>
      <h1 className="titulo">{titulo}</h1>
      <Aviso error={error} />
      <div className="d-flex justify-content-end gap-2 mb-2">
        <BotonesExportar onExportar={(fmt) => exportar('actividades-proyectos', COLS_ACTIVIDAD, lista, fmt).catch(setError)} />
      </div>
      <TablaActividades filas={lista} conProyecto onClick={(a) => navigate(`/proyectos/actividades/${a.idActividad}`)} />
    </>
  )
}
