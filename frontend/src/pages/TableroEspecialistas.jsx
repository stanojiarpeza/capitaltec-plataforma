import { useEffect, useMemo, useState } from 'react'
import { Link, Route, Routes, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { fechas, formato, useCatalogos } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import {
  Apiladas, Barras, BotonesExportar, Calor, CalendarioRegistro, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles,
  semaforoRegistro, semaforoSituacion,
} from '../components/Graficos.jsx'

const GRUPOS = ['Planificadas', 'Tickets no planificados', 'Administrativas (ADM-)', 'Otras no planificadas']
const COLORES = ['#2384c2', '#d99a06', '#bde1f7', '#9aa5b4']

// RF-TAB-06 · Ficha técnica de los indicadores del tablero (sección 6.9 del documento v3.1)
const FICHAS = [
  { n: 'Cumplimiento del registro diario', t: 'KPI', f: 'Días hábiles con registro ÷ días hábiles transcurridos del mes (sin feriados) (RN-17)', p: 'Especialistas que registran Hoja de Tareas', fu: 'Hoja de Tareas, feriados', fr: 'Diaria', m: 'Parámetro "Cumplimiento mínimo del registro diario" (95 % de ejemplo)', u: 'Al día ≥ meta; con omisiones ≥ 80 %; crítico < 80 %', r: 'Líder de cada frente' },
  { n: 'Horas planificadas frente a no planificadas', t: 'KPI', f: 'Horas con código en el Cuadro de asignación del especialista ÷ horas registradas (RN-09)', p: 'Registros del mes', fu: 'Hoja de Tareas, Cuadro de asignación', fr: 'Semanal', m: 'Por definir en comité', u: 'Informativo', r: 'Coordinador' },
  { n: 'H/H consumidas frente a H/H estimadas', t: 'KPI', f: 'Suma de la Hoja de Tareas con el código de la asignación ÷ H/H estimadas', p: 'Asignaciones abiertas', fu: 'Cuadro de asignación, Hoja de Tareas', fr: 'Semanal', m: '≤ 100 %', u: 'Alerta si las consumidas superan la estimada', r: 'Líder responsable' },
  { n: 'Asignaciones vencidas, en riesgo o con inicio atrasado', t: 'KRI', f: 'Cantidad de asignaciones abiertas con situación Vencida, En riesgo o Inicio atrasado (RF-ASG-05)', p: 'Asignaciones abiertas', fu: 'Cuadro de asignación', fr: 'Diaria', m: '0', u: 'Verde 0; ámbar 1 a 4; rojo 5 o más', r: 'Líder responsable' },
  { n: 'Utilización por especialista', t: 'KPI', f: 'Horas registradas ÷ horas de referencia del periodo (160 h prorrateadas por días hábiles transcurridos) (RN-18)', p: 'Especialistas', fu: 'Hoja de Tareas, capacidad', fr: 'Mensual', m: 'Por definir', u: 'Informativo', r: 'Coordinador' },
  { n: 'Especialistas sobreasignados', t: 'KRI', f: 'Especialistas con H/H pendientes de la semana mayores que sus horas asignables (RN-13)', p: 'Especialistas, semana en curso', fu: 'Cuadro de asignación, capacidad', fr: 'Semanal', m: '0', u: 'Sobre 100 % sobreasignado; desde 85 % carga alta', r: 'Coordinador' },
]

/** Tablero de Especialistas (P-21) con sus niveles 2 y 3 (RF-TAB-03). Los filtros viajan en la URL (RF-TAB-08). */
export default function TableroEspecialistas() {
  const { usuario } = useAuth()
  const [params, setParams] = useSearchParams()
  const [t, setT] = useState(null)
  const [error, setError] = useState(null)
  const [cortes, setCortes] = useState([])
  const catalogos = useCatalogos()

  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const corte = params.get('corte') ?? ''
  const frente = params.get('frente') ?? ''
  const consulta = useMemo(() => {
    const q = new URLSearchParams()
    if (corte) q.set('corte', corte)
    else q.set('mes', mes)
    if (frente) q.set('frente', frente)
    return q.toString()
  }, [mes, corte, frente])

  useEffect(() => {
    setError(null)
    api.get(`/api/tableros/especialistas?${consulta}`).then(setT).catch((e) => {
      setT(null)
      setError(e)
    })
  }, [consulta])

  useEffect(() => {
    if (puede.leerCortes(usuario)) api.get('/api/cortes').then(setCortes).catch(() => setCortes([]))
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
        <div>
          <label className="form-label small mb-0">Mes</label>
          <input type="month" className="form-control form-control-sm" value={mes} disabled={!!corte} onChange={(e) => cambiar('mes', e.target.value)} />
        </div>
        {puede.leerCortes(usuario) && (
          <div>
            <label className="form-label small mb-0">Datos</label>
            <select className="form-select form-select-sm" value={corte} onChange={(e) => cambiar('corte', e.target.value)}>
              <option value="">En línea</option>
              {cortes.map((c) => (
                <option key={c.id} value={c.id}>
                  Corte {c.tipo.toLowerCase()} v{c.version} · {formato.fecha(c.fechaDatos)}
                  {c.comite ? ` · ${c.comite}` : ''}
                </option>
              ))}
            </select>
          </div>
        )}
        {puede.verTodo(usuario) && (
          <div>
            <label className="form-label small mb-0">Frente</label>
            <select className="form-select form-select-sm" value={frente} onChange={(e) => cambiar('frente', e.target.value)}>
              <option value="">Todos</option>
              {(catalogos.Frente ?? []).map((f) => (
                <option key={f.valor}>{f.valor}</option>
              ))}
            </select>
          </div>
        )}
        {t && (
          <div className="ms-auto d-flex flex-wrap gap-2">
            <span className="pill">{t.fuente === 'Corte' ? `Corte ${t.tipoCorte} · ${formato.fechaHora(t.fechaCorteUtc)}` : `En línea · ${formato.fechaHora(t.fechaCorteUtc)}`}</span>
            <span className="pill" title="Índice de calidad del dato (RN-19)">
              Calidad del dato: <b>{formato.pct0(t.indiceCalidad)}</b>
            </span>
          </div>
        )}
      </div>

      <Aviso error={error} />
      {!t && !error && <p className="text-muted">Cargando…</p>}
      {t && (
        <Routes>
          <Route index element={<Nivel1 t={t} />} />
          <Route path="registro" element={<Registro t={t} />} />
          <Route path="carga" element={<Carga t={t} />} />
          <Route path="persona/:id" element={<Persona t={t} />} />
        </Routes>
      )}
    </>
  )
}

// ---------------------------------------------------------------- utilidades

function useIr() {
  const navigate = useNavigate()
  const { search } = useLocation()
  // Conserva los filtros al bajar de nivel (RF-TAB-08)
  return (ruta) => navigate(ruta.startsWith('/') ? ruta + (ruta.includes('?') ? '' : search) : ruta + search)
}

function Migas({ actual }) {
  const { search } = useLocation()
  return (
    <div className="migas">
      <Link to={`/tableros/especialistas${search}`}>← Tablero de Especialistas</Link>
      {actual && <span className="text-muted"> / {actual}</span>}
    </div>
  )
}

const corto = (n) => n.replace('Especialista', 'Esp.')

function colsAsignacion() {
  return [
    { t: 'ID', v: (a) => a.idAsignacion },
    { t: 'Especialista', v: (a) => a.especialista },
    { t: 'Proyecto', v: (a) => a.proyecto },
    { t: 'Actividad / Tarea', v: (a) => a.codigoTrabajo },
    { t: 'Detalle', v: (a) => a.detalle },
    { t: 'H/H estimada', v: (a) => a.hhEstimada },
    { t: 'F. Inicio planificado', v: (a) => a.fInicioPlan },
    { t: 'F. Cierre planificado', v: (a) => a.fCierrePlan },
    { t: 'F. Inicio real', v: (a) => a.fInicioReal },
    { t: 'F. Cierre estimada', v: (a) => a.fCierreEstimada },
    { t: 'F. Cierre real', v: (a) => a.fCierreReal },
    { t: 'Estado', v: (a) => a.estado },
    { t: 'H/H consumidas', v: (a) => a.hhConsumidas },
    { t: 'Saldo de H/H', v: (a) => a.saldo },
    { t: 'Días de desvío', v: (a) => a.diasDesvio },
    { t: 'Situación', v: (a) => a.situacion },
    { t: 'Alertas', v: (a) => a.alertas },
  ]
}

export const colsRegistro = [
  { t: 'ID', v: (r) => r.idHt },
  { t: 'Especialista', v: (r) => r.especialista },
  { t: 'Fecha', v: (r) => r.fecha },
  { t: 'Proyecto', v: (r) => r.proyecto },
  { t: 'Actividad / Tarea', v: (r) => r.codigoTrabajo },
  { t: 'Detalle del trabajo', v: (r) => r.detalle },
  { t: 'H/H consumidas', v: (r) => r.horas },
  { t: 'Comentarios / Observaciones', v: (r) => r.comentarios },
  { t: 'Tipo de registro', v: (r) => r.tipoRegistro },
  { t: 'Naturaleza', v: (r) => r.naturaleza },
  { t: 'Categoría', v: (r) => r.categoria },
  { t: '¿Planificada?', v: (r) => (r.planificada ? 'Sí' : 'No') },
  { t: 'Horas del día', v: (r) => r.horasDelDia },
  { t: 'Alertas', v: (r) => r.alertas },
  { t: 'Anulado', v: (r) => (r.anulado ? 'Sí' : 'No') },
]

function TablaAsignaciones({ filas, conEspecialista = true }) {
  const ir = useIr()
  return (
    <div className="tabla-scroll">
      <table className="table table-sm table-hover tabla mb-0">
        <thead>
          <tr>
            {conEspecialista && <th>Especialista</th>}
            <th>Actividad / Tarea</th>
            <th>Detalle</th>
            <th className="text-end">H/H estimada</th>
            <th>F. Cierre planificado</th>
            <th>F. Cierre estimada</th>
            <th className="text-end">H/H consumidas</th>
            <th className="text-end">Desvío</th>
            <th>Estado</th>
            <th>Situación</th>
          </tr>
        </thead>
        <tbody>
          {filas.map((a) => (
            <tr key={a.idAsignacion} className="fila-click" onClick={() => ir(`/asignaciones/${a.idAsignacion}`)}>
              {conEspecialista && <td className="text-nowrap">{corto(a.especialista)}</td>}
              <td><span className="id">{a.codigoTrabajo}</span></td>
              <td>{a.detalle}</td>
              <td className="text-end">{formato.horas(a.hhEstimada)}</td>
              <td>{formato.fecha(a.fCierrePlan)}</td>
              <td>{formato.fecha(a.fCierreEstimada)}</td>
              <td className="text-end">{formato.horas(a.hhConsumidas)}</td>
              <td className="text-end">{a.diasDesvio == null ? '' : `${a.diasDesvio > 0 ? '+' : ''}${a.diasDesvio} d`}</td>
              <td>{a.estado}</td>
              <td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
            </tr>
          ))}
          {filas.length === 0 && (
            <tr><td colSpan={10} className="text-muted">Sin asignaciones.</td></tr>
          )}
        </tbody>
      </table>
    </div>
  )
}

function filasCalendario(t, ir) {
  return t.base.filas.map((f) => ({
    id: f.idPersona,
    l: `${corto(f.especialista)}${f.rol ? ' · ' + f.rol : ''}`,
    horasPorDia: f.horasPorDia,
    resumen: `${f.diasConRegistro}/${f.diasHabilesTranscurridos}`,
    onClick: ir,
  }))
}

// ---------------------------------------------------------------- Nivel 1

function Nivel1({ t }) {
  const ir = useIr()
  const b = t.base
  const destino = { registro: 'registro', carga: 'carga', asignaciones: '/asignaciones?situacion=riesgo' }
  const desvio = b.asignaciones
    .filter((a) => a.abierta && ['Vencida', 'En riesgo', 'Inicio atrasado'].includes(a.situacion) && (a.estado !== 'Pendiente' || a.situacion === 'Vencida'))
    .sort((x, y) => (y.diasDesvio ?? 0) - (x.diasDesvio ?? 0))
    .slice(0, 12)

  return (
    <>
      <h1 className="titulo">{t.titular}</h1>
      <p className="q">
        ¿Los especialistas registran a diario y en qué se va su tiempo? · Fuentes: Hoja de Tareas (unidad mínima de información) y Cuadro de
        asignación · {formato.mes(b.mes)} al {formato.fecha(b.hoy)} · {b.diasHabilesTranscurridos} de {b.diasHabilesMes} días hábiles
      </p>

      <Seccion titulo="Indicadores" sub={`${formato.mes(b.mes)} al corte`}>
        <Tiles>
          {t.indicadores.map((i) => (
            <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle} onClick={i.enlace ? () => ir(destino[i.enlace]) : undefined} />
          ))}
        </Tiles>
      </Seccion>

      <Seccion titulo="Registro diario de la Hoja de Tareas" sub="Horas registradas por día hábil; en rojo, días sin registro · clic en un especialista para ver su cuadro y su hoja">
        <CalendarioRegistro filas={filasCalendario(t)} dias={b.diasHabiles} hoy={b.hoy} jornada={b.jornada} onClick={(id) => ir(`persona/${id}`)} />
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="En qué se fueron las horas del mes" sub="Planificadas (Cuadro de asignación) frente a no planificadas · clic para el detalle">
            <Apiladas
              colores={COLORES}
              leyenda={GRUPOS}
              items={b.filas.map((f) => ({
                l: `${corto(f.especialista)}${f.rol ? ' · ' + f.rol : ''}`,
                v: GRUPOS.map((g) => f.horasPorGrupo[g] ?? 0),
                onClick: () => ir(`persona/${f.idPersona}`),
              }))}
            />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Cumplimiento del registro diario" sub={`% de días hábiles con registro · la línea negra es la meta de ${formato.pct0(b.metaRegistro)}`}>
            <Barras
              items={[...b.filas]
                .sort((x, y) => (x.pctRegistro ?? 0) - (y.pctRegistro ?? 0))
                .map((f) => ({
                  l: `${corto(f.especialista)}${f.rol ? ' · ' + f.rol : ''}`,
                  v: (f.pctRegistro ?? 0) * 100,
                  meta: b.metaRegistro * 100,
                  s: semaforoRegistro(f.situacionRegistro),
                  txt: `${f.diasConRegistro}/${f.diasHabilesTranscurridos}`,
                  onClick: () => ir(`persona/${f.idPersona}`),
                }))}
            />
          </Tarjeta>
        </div>
      </div>

      <Seccion
        titulo="Cuadro de asignación: trabajos vencidos o en curso con desvío"
        sub="Los 12 con mayor desvío; lo actualizan los líderes con cada especialista · clic para la ficha (nivel 3)"
        acciones={<button className="btn btn-sm btn-outline-primary" onClick={() => ir('/asignaciones?situacion=riesgo')}>Ver todas las asignaciones en riesgo →</button>}
      >
        <TablaAsignaciones filas={desvio} />
      </Seccion>

      <Seccion
        titulo={`Carga de especialistas · próximas ${b.semanas.length} semanas`}
        sub={`% de la capacidad asignable (${formato.horas(b.horasMes)} h al mes × % asignable de cada persona, menos ausencias) · clic para el detalle`}
      >
        <Calor semanas={b.semanas} filas={b.filas.map((f) => ({ id: f.idPersona, l: corto(f.especialista), carga: f.carga }))} onClick={(id) => ir(`persona/${id}`)} />
      </Seccion>

      <Seccion titulo="Origen y calidad del dato" sub="RF-TAB-02 · RN-19">
        <div className="row g-3">
          <div className="col-lg-5">
            <Tarjeta titulo={`Índice de calidad del dato: ${formato.pct0(t.indiceCalidad)}`} sub={`Umbral: ${formato.pct0(b.umbralCalidad)}`}>
              <Kv
                pares={[
                  ['Registros de la Hoja de Tareas del mes', b.registros.length],
                  ['Asignaciones en el Cuadro', b.asignaciones.length],
                  ['Campos obligatorios evaluados', b.camposEvaluados],
                  ['Campos completos', b.camposCompletos],
                  ['Datos', t.fuente === 'Corte' ? `Corte ${t.tipoCorte} (inalterable)` : 'En línea'],
                ]}
              />
            </Tarjeta>
          </div>
          <div className="col-lg-7">
            <Tarjeta titulo="Ficha técnica de los indicadores" sub="RF-TAB-06 · sección 6.9 del documento v3.1">
              <div className="tabla-scroll" style={{ maxHeight: 260 }}>
                <table className="table table-sm tabla mb-0">
                  <thead>
                    <tr><th>Indicador</th><th>Tipo</th><th>Fórmula</th><th>Población</th><th>Fuente</th><th>Frecuencia</th><th>Meta</th><th>Umbrales</th><th>Responsable</th></tr>
                  </thead>
                  <tbody>
                    {FICHAS.map((f) => (
                      <tr key={f.n}><td>{f.n}</td><td>{f.t}</td><td>{f.f}</td><td>{f.p}</td><td>{f.fu}</td><td>{f.fr}</td><td>{f.m}</td><td>{f.u}</td><td>{f.r}</td></tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Tarjeta>
          </div>
        </div>
      </Seccion>
    </>
  )
}

// ---------------------------------------------------------------- Nivel 2: registro diario

function Registro({ t }) {
  const ir = useIr()
  const [error, setError] = useState(null)
  const b = t.base
  const filas = [...b.filas].sort((x, y) => (x.pctRegistro ?? 0) - (y.pctRegistro ?? 0))
  const cols = [
    { t: 'ID', v: (f) => f.idPersona },
    { t: 'Especialista', v: (f) => f.especialista },
    { t: 'Frente', v: (f) => f.frente },
    { t: 'Días hábiles transcurridos', v: (f) => f.diasHabilesTranscurridos },
    { t: 'Días con registro', v: (f) => f.diasConRegistro },
    { t: '% de registro diario', v: (f) => f.pctRegistro },
    { t: 'Horas registradas', v: (f) => f.horasRegistradas },
    { t: 'Horas planificadas', v: (f) => f.horasPlanificadas },
    { t: 'Horas no planificadas', v: (f) => f.horasNoPlanificadas },
    { t: '…en tickets', v: (f) => f.horasTickets },
    { t: '…administrativas (ADM-)', v: (f) => f.horasAdministrativas },
    { t: 'Horas disponibles transcurridas', v: (f) => f.horasDisponiblesTranscurridas },
    { t: 'Utilización', v: (f) => f.utilizacion },
    { t: 'Asignaciones abiertas', v: (f) => f.asignacionesAbiertas },
    { t: 'Asignaciones vencidas, en riesgo o con inicio atrasado', v: (f) => f.asignacionesEnAlerta },
    { t: 'H/H estimadas (abiertas)', v: (f) => f.hhEstimadasAbiertas },
    { t: 'H/H consumidas (abiertas)', v: (f) => f.hhConsumidasAbiertas },
    { t: 'Registros con horas no válidas', v: (f) => f.registrosNoValidos },
    { t: 'Situación del registro', v: (f) => f.situacionRegistro },
    { t: 'Exceso sobre el máximo mensual (h)', v: (f) => f.excesoMensual },
    { t: 'Días con más de la jornada', v: (f) => f.diasSobreJornada },
    { t: 'Horas asignables del mes', v: (f) => f.horasAsignablesMes },
    { t: 'Proyección del mes (h)', v: (f) => f.proyeccionMes },
  ]
  const exp = (fmt) => exportar(`registro-diario-${b.mes.slice(0, 7)}`, cols, filas, fmt).catch(setError)

  return (
    <>
      <Migas actual="Registro diario" />
      <h1 className="titulo">Registro diario de la Hoja de Tareas: {t.indicadores.find((i) => i.id === 'registro')?.valor} de los días hábiles</h1>
      <p className="q">{formato.mes(b.mes)} al {formato.fecha(b.hoy)} · {b.diasHabilesTranscurridos} días hábiles · el registro diario es el factor crítico de éxito del modelo</p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Seccion titulo="Por especialista" sub="Igual que la hoja TAB_Especialistas de la plantilla · clic para la Hoja de Tareas del especialista" acciones={<BotonesExportar onExportar={exp} />}>
        <div className="tabla-scroll">
          <table className="table table-sm table-hover tabla mb-0">
            <thead>
              <tr>
                <th>Especialista</th><th>Frente</th><th className="text-end">Días con registro</th><th className="text-end">% de registro</th>
                <th className="text-end">Horas registradas</th><th className="text-end">Planificadas</th><th className="text-end">No válidas</th>
                <th className="text-end">Días &gt; {formato.horas(b.jornada)} h</th><th className="text-end">Utilización</th><th className="text-end">Proyección del mes</th><th>Situación</th>
              </tr>
            </thead>
            <tbody>
              {filas.map((f) => (
                <tr key={f.idPersona} className="fila-click" onClick={() => ir(`../persona/${f.idPersona}`)}>
                  <td>{f.especialista}{f.rol ? ` · ${f.rol}` : ''}</td>
                  <td>{f.frente}</td>
                  <td className="text-end">{f.diasConRegistro} / {f.diasHabilesTranscurridos}</td>
                  <td className="text-end">{formato.pct0(f.pctRegistro)}</td>
                  <td className="text-end">{formato.horas(f.horasRegistradas)} h</td>
                  <td className="text-end">{formato.horas(f.horasPlanificadas)} h</td>
                  <td className="text-end">{f.registrosNoValidos}</td>
                  <td className="text-end">{f.diasSobreJornada}</td>
                  <td className="text-end">{formato.pct0(f.utilizacion)}</td>
                  <td className={`text-end ${f.proyeccionMes > b.horasMes ? 'text-danger fw-semibold' : ''}`}>
                    {f.proyeccionMes == null ? '—' : `${formato.horas(f.proyeccionMes)} h / ${formato.horas(b.horasMes)}`}
                  </td>
                  <td><Etiqueta s={semaforoRegistro(f.situacionRegistro)}>{f.situacionRegistro || '—'}</Etiqueta></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Seccion>
      <Seccion titulo="Calendario de registro">
        <CalendarioRegistro filas={filasCalendario(t)} dias={b.diasHabiles} hoy={b.hoy} jornada={b.jornada} onClick={(id) => ir(`../persona/${id}`)} />
      </Seccion>
    </>
  )
}

// ---------------------------------------------------------------- Nivel 2: carga

function Carga({ t }) {
  const ir = useIr()
  const [error, setError] = useState(null)
  const b = t.base
  const filas = [...b.filas].sort((x, y) => (y.carga[0]?.pctCarga ?? 0) - (x.carga[0]?.pctCarga ?? 0))
  const sobre = filas.filter((f) => (f.carga[0]?.pctCarga ?? 0) > 1).length
  const plano = filas.flatMap((f) => f.carga.map((c) => ({ ...c, idPersona: f.idPersona, especialista: f.especialista })))
  const cols = [
    { t: 'Semana (lunes)', v: (c) => c.semana },
    { t: 'ID_Persona', v: (c) => c.idPersona },
    { t: 'Especialista', v: (c) => c.especialista },
    { t: 'Horas netas disponibles', v: (c) => c.horasNetas },
    { t: 'Horas asignables', v: (c) => c.horasAsignables },
    { t: 'H/H asignadas pendientes', v: (c) => c.hhPendientes },
    { t: '% de carga', v: (c) => c.pctCarga },
    { t: 'Horas registradas', v: (c) => c.horasRegistradas },
    { t: 'Utilización', v: (c) => c.utilizacion },
    { t: 'Situación', v: (c) => c.situacion },
  ]
  return (
    <>
      <Migas actual="Carga de especialistas" />
      <h1 className="titulo">{sobre} {sobre === 1 ? 'especialista sobreasignado' : 'especialistas sobreasignados'} esta semana</h1>
      <p className="q">Carga = H/H pendientes de las asignaciones abiertas, repartidas en días hábiles hasta el cierre estimado, ÷ horas asignables de la semana (RN-13). Sobre 100 % es sobreasignación.</p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Seccion titulo={`Próximas ${b.semanas.length} semanas`} sub="Clic en un especialista para ver sus asignaciones" acciones={<BotonesExportar onExportar={(fmt) => exportar('carga-especialistas', cols, plano, fmt).catch(setError)} />}>
        <Calor semanas={b.semanas} filas={filas.map((f) => ({ id: f.idPersona, l: corto(f.especialista), carga: f.carga }))} onClick={(id) => ir(`../persona/${id}`)} />
      </Seccion>
    </>
  )
}

// ---------------------------------------------------------------- Nivel 2: especialista

function Persona({ t }) {
  const { id } = useParams()
  const [error, setError] = useState(null)
  const b = t.base
  const f = b.filas.find((x) => x.idPersona === id)
  if (!f) return (<><Migas /><p className="text-muted">El especialista no está en este tablero o su rol no permite verlo.</p></>)
  const asig = b.asignaciones.filter((a) => a.idPersona === id)
  const abiertas = asig.filter((a) => a.abierta)
  const regs = b.registros.filter((r) => r.idPersona === id)
  const c0 = f.carga[0]?.pctCarga
  const expHt = (fmt) => exportar(`hoja-tareas-${id}-${b.mes.slice(0, 7)}`, colsRegistro, regs, fmt).catch(setError)
  const expAsg = (fmt) => exportar(`cuadro-asignacion-${id}`, colsAsignacion(), asig, fmt).catch(setError)

  return (
    <>
      <Migas actual={f.especialista} />
      <h1 className="titulo">{f.especialista}{f.rol ? ` · ${f.rol}` : ''}</h1>
      <p className="q">
        Frente base: {f.frente} · referencia mensual {formato.horas(b.horasMes)} h · capacidad asignable {formato.pct0(f.capacidadAsignable)} ={' '}
        {formato.horas(f.horasAsignablesMes)} h al mes · Hoja de Tareas de {formato.mes(b.mes)} al {formato.fecha(b.hoy)}
      </p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Seccion titulo="Indicadores del especialista">
        <Tiles>
          <Tile l="Registro diario" v={formato.pct0(f.pctRegistro)} s={semaforoRegistro(f.situacionRegistro)} sub={`${f.diasConRegistro} de ${f.diasHabilesTranscurridos} días hábiles con registro`} />
          <Tile l="Horas registradas" v={`${formato.horas(f.horasRegistradas)} h`} sub={`Planificadas: ${formato.horas(f.horasPlanificadas)} h · tickets: ${formato.horas(f.horasTickets)} h`} />
          <Tile l="Asignaciones abiertas" v={abiertas.length} sub={`${f.asignacionesEnAlerta} vencidas, en riesgo o con inicio atrasado`} s={f.asignacionesEnAlerta ? 'a' : 'n'} />
          <Tile l="Registros con horas no válidas" v={f.registrosNoValidos} s={f.registrosNoValidos ? 'a' : 'g'} />
          <Tile l={`Proyección del mes frente a ${formato.horas(b.horasMes)} h`} v={f.proyeccionMes == null ? '—' : `${formato.horas(f.proyeccionMes)} h`} s={f.proyeccionMes > b.horasMes ? 'r' : f.proyeccionMes != null && f.proyeccionMes < b.horasMes * 0.8 ? 'a' : 'g'} sub={`Registradas al corte: ${formato.horas(f.horasRegistradas)} h de ${formato.horas(f.horasDisponiblesTranscurridas)} h de referencia`} />
          <Tile l={`Días con más de ${formato.horas(b.jornada)} h`} v={f.diasSobreJornada} s={f.diasSobreJornada ? 'a' : 'g'} sub={`Jornada de referencia: ${formato.horas(b.jornada)} h`} />
          <Tile l="Horas administrativas (ADM-)" v={`${formato.horas(f.horasAdministrativas)} h`} sub={f.horasRegistradas ? `${formato.pct0(f.horasAdministrativas / f.horasRegistradas)} del total` : ''} />
          <Tile l="Carga esta semana" v={c0 == null ? '—' : `${Math.round(c0 * 100)} %`} s={c0 > 1 ? 'r' : c0 >= 0.85 ? 'a' : 'g'} sub="Sobre la capacidad asignable" />
        </Tiles>
      </Seccion>

      <Seccion titulo="Cuadro de asignación" sub="Formato del documento Control de Especialistas; lo actualizan los líderes · clic para la ficha (nivel 3)" acciones={<BotonesExportar onExportar={expAsg} />}>
        <TablaAsignaciones filas={asig} conEspecialista={false} />
      </Seccion>

      <Seccion titulo={`Hoja de Tareas · ${formato.mes(b.mes)}`} sub={`${regs.length} registros · días en rojo sin registro`} acciones={<BotonesExportar onExportar={expHt} />}>
        <CalendarioRegistro filas={[{ id: f.idPersona, l: corto(f.especialista), horasPorDia: f.horasPorDia, resumen: `${f.diasConRegistro}/${f.diasHabilesTranscurridos}` }]} dias={b.diasHabiles} hoy={b.hoy} jornada={b.jornada} />
        <div className="tabla-scroll mt-2">
          <table className="table table-sm tabla mb-0">
            <thead>
              <tr><th>ID</th><th>Fecha</th><th>Proyecto</th><th>Actividad / Tarea</th><th>Detalle del trabajo</th><th className="text-end">H/H</th><th>Comentarios</th><th>Tipo</th><th>Naturaleza</th><th>Categoría</th><th>¿Planificada?</th><th className="text-end">Horas del día</th><th>Alertas</th></tr>
            </thead>
            <tbody>
              {regs.map((r) => (
                <tr key={r.id} className={r.anulado ? 'inactivo' : ''}>
                  <td className="id">{r.idHt}</td><td>{formato.fecha(r.fecha)}</td><td>{r.proyecto}</td><td>{r.codigoTrabajo}</td>
                  <td>{r.detalle}{r.anulado ? ` (anulado: ${r.motivoAnulacion})` : ''}</td><td className="text-end">{formato.horas(r.horas)}</td>
                  <td>{r.comentarios}</td><td>{r.tipoRegistro}</td><td>{r.naturaleza}</td><td>{r.categoria}</td><td>{r.planificada ? 'Sí' : 'No'}</td>
                  <td className="text-end">{formato.horas(r.horasDelDia)}</td><td className="text-danger small">{r.alertas}</td>
                </tr>
              ))}
              {regs.length === 0 && <tr><td colSpan={13} className="text-muted">Sin registros en el mes.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Carga semanal" sub="% de la capacidad asignable; la línea negra es el 100 %">
        <Barras
          max={180}
          items={f.carga.map((c) => ({
            l: `Semana del ${formato.fecha(c.semana)}`,
            v: c.pctCarga == null ? 0 : c.pctCarga * 100,
            meta: 100,
            s: c.pctCarga > 1 ? 'r' : c.pctCarga >= 0.85 ? 'a' : 'n',
            txt: c.pctCarga == null ? '—' : `${Math.round(c.pctCarga * 100)} %`,
          }))}
        />
      </Seccion>

      <Seccion titulo="Tickets abiertos asignados">
        <p className="small text-muted mb-0">Los tickets llegan con el MVP 2 (módulo de tickets y SLA). Por ahora, las horas en tickets se ven en la Hoja de Tareas.</p>
      </Seccion>
    </>
  )
}
