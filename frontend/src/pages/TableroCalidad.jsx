import { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { formato } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import { Apiladas, Barras, Etiqueta, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'
import { semSituacion } from './Items.jsx'

const FICHAS = [
  { n: 'Acciones cerradas en plazo (fecha vigente)', t: 'KPI', f: 'Acciones correctivas, preventivas y de mejora terminadas con fin real ≤ fecha vigente ÷ acciones terminadas', fu: 'MAT_Items', fr: 'Mensual', m: '≥ 90 %', u: 'Verde ≥ 90 %; ámbar ≥ 75 %; rojo < 75 % (ejemplo)', r: 'Juan Ramirez' },
  { n: 'Eficacia comprobada', t: 'KPI', f: 'Hallazgos y acciones con verificación Eficaz ÷ verificados (Eficaz o No eficaz)', fu: 'Verificación de eficacia', fr: 'Mensual', m: '100 %', u: 'Verde 100 %; ámbar menos', r: 'Juan Ramirez' },
  { n: 'Hallazgos vencidos de severidad alta', t: 'KRI', f: 'Hallazgos abiertos de severidad Alta o Crítica con la fecha vigente superada', fu: 'MAT_Items', fr: 'Semanal', m: '0', u: 'Rojo desde 1', r: 'Juan Ramirez' },
  { n: 'Acuerdos de comité cumplidos en plazo', t: 'KPI', f: 'Acuerdos cumplidos con fecha de cumplimiento ≤ fecha vigente ÷ acuerdos cumplidos', fu: 'ACU_Acuerdos', fr: 'Semanal', m: '≥ 90 %', u: 'Verde ≥ 90 %; ámbar menos', r: 'Coordinador' },
  { n: 'Índice de calidad del dato', t: 'KPI', f: 'Campos obligatorios completos ÷ campos evaluados según el tipo y el estado de cada ítem, acuerdo y ticket (RN-19)', fu: 'Todos los módulos', fr: 'Diaria', m: '≥ 90 %', u: 'Verde ≥ umbral del parámetro', r: 'Juan Ramirez' },
]

/** P-20 · Tablero de Calidad y Mejora Continua (RF-TAB-01 a 04): ¿las acciones cierran a tiempo, son eficaces y los datos son confiables? */
export default function TableroCalidad() {
  const { usuario } = useAuth()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [t, setT] = useState(null)
  const [error, setError] = useState(null)
  const [cortes, setCortes] = useState([])
  const corte = params.get('corte') ?? ''
  const frente = params.get('frente') ?? ''
  const consulta = useMemo(() => {
    const q = new URLSearchParams()
    if (corte) q.set('corte', corte)
    if (frente) q.set('frente', frente)
    return q.toString()
  }, [corte, frente])
  useEffect(() => {
    setError(null)
    api.get(`/api/tableros/calidad?${consulta}`).then(setT).catch((e) => { setT(null); setError(e) })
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
  const ir = (enlace) => {
    if (!enlace) return
    if (enlace.startsWith('#')) document.getElementById(enlace.slice(1))?.scrollIntoView({ behavior: 'smooth' })
    else navigate('/' + enlace.replace(/^\//, '') + (frente ? (enlace.includes('?') ? '&' : '?') + 'frente=' + encodeURIComponent(frente) : ''))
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
          <label className="form-label small mb-0">Frente de los ítems y acuerdos</label>
          <select className="form-select form-select-sm" value={frente} onChange={(e) => cambiar('frente', e.target.value)}>
            <option value="">Todos</option>
            {['Infraestructura', 'Mantenimiento y Soporte', 'Proyectos Estratégicos', 'Calidad y Mejora Continua'].map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <Link className="btn btn-sm btn-outline-primary" to="/comites/agenda?comite=Calidad y Mejora Continua">Agenda del comité</Link>
        {t && (
          <div className="ms-auto d-flex flex-wrap gap-2">
            <span className="pill">{t.fuente === 'Corte' ? `Corte ${t.tipoCorte} · ${formato.fechaHora(t.fechaCorteUtc)}` : `En línea · ${formato.fechaHora(t.fechaCorteUtc)}`}</span>
            <span className="pill">Calidad del dato: <b>{formato.pct0(t.indiceCalidad)}</b></span>
          </div>
        )}
      </div>
      <Aviso error={error} />
      {!t && !error && <p className="text-muted">Cargando…</p>}
      {t && (
        <>
          <h1 className="titulo">Calidad y Mejora Continua</h1>
          <p className="q">¿Las acciones de mejora cierran a tiempo y son eficaces, se cumplen los acuerdos y los datos son confiables? · {t.titular}</p>

          <Seccion titulo="Excepciones" sub="Ítems vencidos o fuera del plazo de remediación, sin causa raíz, pendientes de eficacia, acuerdos vencidos y posibles incidentes sin hallazgo">
            <div className="tabla-scroll">
              <table className="table table-sm tabla mb-0">
                <thead><tr><th /><th>Ítem</th><th>Detalle</th><th>Responsable</th><th>Frente</th></tr></thead>
                <tbody>
                  {t.alertas.slice(0, 15).map((a) => (
                    <tr key={a.id + a.tipo} className="fila-click" onClick={() => navigate(a.enlace)}>
                      <td><Etiqueta s={a.nivel}>{a.tipo}</Etiqueta></td><td className="id">{a.id}</td><td>{a.texto}</td><td className="small">{a.responsable}</td><td className="small">{a.frente}</td>
                    </tr>
                  ))}
                  {t.alertas.length === 0 && <tr><td colSpan={5} className="text-muted">Sin excepciones.</td></tr>}
                </tbody>
              </table>
            </div>
          </Seccion>

          <Seccion titulo="Indicadores del frente" sub="Clic en un indicador para ver el detalle (nivel 2)">
            <Tiles>{t.indicadores.map((i) => <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle} onClick={() => ir(i.enlace)} />)}</Tiles>
          </Seccion>

          <div className="row g-3 sec">
            <div className="col-lg-6">
              <Tarjeta titulo="Hallazgos y acciones por origen y situación">
                <Apiladas unidad="" colores={['#2e9d6a', '#7aa6d6', '#e3a72f', '#d64541']} leyenda={['Cerrada', 'Abierta', 'En implementación o verificación', 'Vencida']}
                  items={t.hallazgosPorOrigen.map((x) => ({ l: x.nombre, v: x.detalle.split(';').map(Number) }))} />
              </Tarjeta>
            </div>
            <div className="col-lg-6">
              <Tarjeta titulo="Acuerdos de comité por frente" sub="Clic para la agenda del comité">
                <Apiladas unidad="" colores={['#2e9d6a', '#7aa6d6', '#e3a72f', '#d64541']} leyenda={['Cumplido', 'Pendiente', 'En curso', 'Vencido']}
                  items={t.acuerdosPorFrente.map((x) => ({ l: x.nombre, v: x.detalle.split(';').map(Number), onClick: () => navigate(`/comites/agenda?comite=${encodeURIComponent(x.clave)}`) }))} />
              </Tarjeta>
            </div>
            <div className="col-lg-4">
              <Tarjeta titulo="Vencidos por severidad" sub="Ítems abiertos vencidos o fuera del plazo de remediación">
                <Barras max={Math.max(1, ...t.vencidosPorSeveridad.map((x) => x.evaluados))} items={t.vencidosPorSeveridad.map((x) => ({ l: x.nombre, v: x.evaluados, s: ['Crítica', 'Alta'].includes(x.nombre) ? 'r' : 'a', txt: `${x.evaluados}` }))} />
              </Tarjeta>
            </div>
            <div className="col-lg-4">
              <Tarjeta titulo="Origen de los temas" sub="Ítems por origen (abiertos de total)">
                <Barras max={Math.max(1, ...t.origenTemas.map((x) => x.evaluados))} items={t.origenTemas.map((x) => ({ l: x.nombre, v: x.evaluados, txt: `${x.cumplidos} de ${x.evaluados}` }))} />
              </Tarjeta>
            </div>
            <div className="col-lg-4" id="seguridad">
              <Tarjeta titulo="Posibles incidentes de seguridad" sub="Tickets marcados (RF-TCK-11) y su hallazgo">
                <ul className="list-unstyled small mb-0">
                  {t.base.ticketsSeguridad.map((x) => (
                    <li key={x.idTicket} className="mb-1">
                      <Link to={`/tickets/${x.idTicket}`}>{x.idTicket}</Link> {x.descripcion} · {x.estado} ·{' '}
                      {x.idHallazgo ? <Link to={`/items/${x.idHallazgo}`}>{x.idHallazgo}</Link> : <span className="text-danger">sin hallazgo</span>}
                    </li>
                  ))}
                  {t.base.ticketsSeguridad.length === 0 && <li className="text-muted">Ninguno.</li>}
                </ul>
              </Tarjeta>
            </div>
          </div>

          <Seccion titulo="Acuerdos abiertos" sub="Compromisos de los comités con su fecha vigente">
            <div className="tabla-scroll">
              <table className="table table-sm tabla mb-0">
                <thead><tr><th>ID</th><th>Comité</th><th>Acuerdo</th><th>Responsable</th><th>Vigente</th><th>Situación</th></tr></thead>
                <tbody>
                  {t.base.acuerdos.filter((a) => a.abierto).map((a) => (
                    <tr key={a.idAcuerdo} className="fila-click" onClick={() => navigate(`/acuerdos/${a.idAcuerdo}`)}>
                      <td className="id">{a.idAcuerdo}</td><td className="small">{a.comite}</td><td>{a.texto}</td><td className="small">{a.responsable}</td>
                      <td className="small">{formato.fecha(a.fechaComprometidaVigente)}</td><td><Etiqueta s={semSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Seccion>

          <div className="row g-3 sec" id="calidad">
            <div className="col-lg-6">
              <Tarjeta titulo="Calidad del dato por responsable" sub="% de campos obligatorios completos en sus ítems, acuerdos y tickets (RN-19)">
                <Barras max={100} items={t.calidadPorResponsable.map((x) => ({
                  l: x.nombre, v: Math.round((x.pct ?? 0) * 100), meta: Math.round(t.base.umbralCalidad * 100),
                  s: x.pct >= t.base.umbralCalidad ? 'g' : 'r', txt: `${formato.pct0(x.pct)} · ${x.cumplidos}/${x.evaluados}`,
                }))} />
              </Tarjeta>
            </div>
            <div className="col-lg-6">
              <Tarjeta titulo="Calidad del dato del frente" sub="Por módulo, e ítems sin defectos">
                <Barras max={100} items={[...t.calidadPorModulo, ...t.defectosCalidad].map((x) => ({
                  l: x.nombre, v: Math.round((x.pct ?? 0) * 100), meta: Math.round(t.base.umbralCalidad * 100),
                  s: x.pct >= t.base.umbralCalidad ? 'g' : 'r', txt: `${formato.pct0(x.pct)} · ${x.cumplidos}/${x.evaluados}`,
                }))} />
              </Tarjeta>
            </div>
          </div>

          <Seccion titulo="Ficha técnica de los indicadores" sub="RF-TAB-06 · sección 6.9 del documento v3.1">
            <div className="tabla-scroll">
              <table className="table table-sm tabla mb-0">
                <thead><tr><th>Indicador</th><th>Tipo</th><th>Fórmula</th><th>Fuente</th><th>Frecuencia</th><th>Meta</th><th>Umbrales</th><th>Responsable</th></tr></thead>
                <tbody>{FICHAS.map((x) => <tr key={x.n}><td>{x.n}</td><td>{x.t}</td><td className="small">{x.f}</td><td className="small">{x.fu}</td><td>{x.fr}</td><td>{x.m}</td><td className="small">{x.u}</td><td>{x.r}</td></tr>)}</tbody>
              </table>
            </div>
          </Seccion>
        </>
      )}
    </>
  )
}
