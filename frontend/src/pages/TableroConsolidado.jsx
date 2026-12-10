import { useEffect, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { fechas, formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { BotonesExportar, Etiqueta, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'

const NOMBRE_SEM = { g: 'Verde', a: 'Ámbar', r: 'Rojo', n: 'Sin datos' }

/** P-16 · Tablero Consolidado (RF-TAB-05): sin datos propios; cada cifra viene de los tableros de frente y baja hasta el ítem. */
export default function TableroConsolidado() {
  const { usuario } = useAuth()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [t, setT] = useState(null)
  const [error, setError] = useState(null)
  const [cortes, setCortes] = useState([])
  const [vista, setVista] = useState(null)
  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const corte = params.get('corte') ?? ''

  useEffect(() => {
    setError(null)
    api.get(`/api/tableros/consolidado?${corte ? `corte=${corte}` : `mes=${mes}`}`).then(setT).catch((e) => { setT(null); setError(e) })
  }, [mes, corte])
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
    if (enlace.startsWith('/')) navigate(enlace)
    else setVista(vista === enlace ? null : enlace)
  }

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2 no-print">
        <div className="me-auto"><Link to="/tableros" className="small">← Tableros</Link></div>
        <div>
          <label className="form-label small mb-0">Mes</label>
          <input type="month" className="form-control form-control-sm" value={mes} disabled={!!corte} onChange={(e) => cambiar('mes', e.target.value)} />
        </div>
        {cortes.length > 0 && (
          <div>
            <label className="form-label small mb-0">Datos</label>
            <select className="form-select form-select-sm" value={corte} onChange={(e) => cambiar('corte', e.target.value)}>
              <option value="">En línea</option>
              {cortes.map((c) => <option key={c.id} value={c.id}>{c.tipo} v{c.version} · {formato.fecha(c.fechaDatos)}</option>)}
            </select>
          </div>
        )}
        <button className="btn btn-sm btn-outline-secondary" onClick={() => window.print()}>Imprimir</button>
      </div>
      <Aviso error={error} onCerrar={() => setError(null)} />
      {!t && !error && <p className="text-muted">Calculando con los tableros de frente…</p>}
      {t && <Contenido t={t} ir={ir} vista={vista} setError={setError} />}
    </>
  )
}

function Contenido({ t, ir, vista, setError }) {
  return (
    <>
      <h1 className="titulo">{t.titular}</h1>
      <p className="q">
        ¿Dónde hay que actuar esta semana? · Consolidado de los cuatro frentes y Especialistas · {formato.mes(t.mes)} ·{' '}
        {t.fuente === 'Corte' ? `Corte ${t.tipoCorte} (inalterable)` : 'En línea'} · sin datos propios: cada cifra coincide con su tablero de frente (RF-TAB-05)
      </p>

      <Seccion titulo="Indicadores" sub="Clic para el detalle">
        <Tiles>
          {t.indicadores.map((i) => <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle} onClick={i.enlace ? () => ir(i.enlace) : undefined} />)}
        </Tiles>
      </Seccion>

      {vista === 'incumplidos' && <Lista titulo="Compromisos contractuales incumplidos (4 semanas)" filas={t.incumplidos} setError={setError} />}
      {vista === 'bloqueados' && <Lista titulo="Ítems bloqueados" filas={t.bloqueados} setError={setError} />}
      {vista === 'calidadDato' && (
        <Seccion titulo="Índice de calidad del dato por módulo" sub="Campos obligatorios completos ÷ evaluados (RN-19)">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Módulo</th><th className="text-end">Evaluados</th><th className="text-end">Completos</th><th className="text-end">Índice</th></tr></thead>
            <tbody>{t.calidadPorModulo.map((m) => <tr key={m.clave}><td>{m.nombre}</td><td className="text-end">{m.evaluados}</td><td className="text-end">{m.cumplidos}</td><td className="text-end">{formato.pct0(m.pct)}</td></tr>)}</tbody>
          </table>
        </Seccion>
      )}

      <Seccion titulo="Semáforo por frente" sub="El peor semáforo de los indicadores de cada tablero · clic para abrir el tablero">
        <div className="row g-3">
          {t.frentes.map((f) => (
            <div className="col-md-6 col-xl" key={f.id}>
              <button type="button" className={`tarjeta h-100 w-100 text-start borde-${f.semaforo}`} onClick={() => ir(f.enlace)}>
                <div className="d-flex align-items-center gap-2 mb-1">
                  <Etiqueta s={f.semaforo}>{NOMBRE_SEM[f.semaforo]}</Etiqueta>
                  <b>{f.frente}</b>
                </div>
                <div className="small mb-2">{f.titular}</div>
                <ul className="small mb-0 ps-3">
                  {f.indicadores.filter((i) => i.semaforo === 'r' || i.semaforo === 'a').slice(0, 4).map((i) => (
                    <li key={i.id}><Etiqueta s={i.semaforo}>{i.valor}</Etiqueta> {i.nombre}</li>
                  ))}
                  {f.indicadores.every((i) => i.semaforo !== 'r' && i.semaforo !== 'a') && <li className="text-muted">Sin indicadores en ámbar o rojo</li>}
                </ul>
                {f.alertas > 0 && <div className="small text-muted mt-1">{f.alertas} alertas</div>}
              </button>
            </div>
          ))}
        </div>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Riesgos transversales (KRI)" sub="El mismo valor del tablero de cada frente · clic para el detalle">
            <div className="list-group">
              {t.kris.map((k) => (
                <button key={k.id} type="button" className="list-group-item list-group-item-action small d-flex gap-2 align-items-start" onClick={() => ir(k.enlace)}>
                  <Etiqueta s={k.semaforo}>{k.valor}</Etiqueta>
                  <span className="flex-grow-1"><b>{k.nombre}</b> · {k.frente}{k.detalle && <div className="text-muted">{k.detalle}</div>}</span>
                </button>
              ))}
            </div>
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Excepciones por frente" sub="Plazo o SLA vencido o en riesgo · alertas de estado y bloqueos · acuerdos de comité vencidos">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Frente</th><th className="text-end">Plazo o SLA vencido o en riesgo</th><th className="text-end">Alertas de estado y bloqueos</th><th className="text-end">Acuerdos vencidos</th></tr></thead>
              <tbody>
                {t.excepciones.map((e) => (
                  <tr key={e.id} role="button" onClick={() => ir(e.enlace)}>
                    <td>{e.frente}</td>
                    <td className="text-end" title={e.detallePlazo}><Etiqueta s={e.plazoVencidoORiesgo > 0 ? 'r' : 'g'}>{e.plazoVencidoORiesgo}</Etiqueta></td>
                    <td className="text-end" title={e.detalleBloqueos}><Etiqueta s={e.alertasBloqueos > 0 ? 'a' : 'g'}>{e.alertasBloqueos}</Etiqueta></td>
                    <td className="text-end"><Etiqueta s={e.acuerdosVencidos > 0 ? 'r' : 'g'}>{e.acuerdosVencidos}</Etiqueta></td>
                  </tr>
                ))}
              </tbody>
            </table>
            <div className="small text-muted mt-2">Pase el cursor sobre una cifra para ver de dónde sale.</div>
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Carga de especialistas entre frentes" sub="Carga de la semana en curso y H/H estimadas de sus asignaciones abiertas por frente del trabajo">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Especialista</th><th>Frente propio</th><th className="text-end">Carga semana</th><th>Situación</th><th>H/H abiertas por frente</th><th className="text-end">Asignaciones</th></tr></thead>
            <tbody>
              {t.carga.map((c) => (
                <tr key={c.idPersona}>
                  <td><Link to={`/tableros/especialistas?persona=${c.idPersona}`}>{c.especialista}</Link></td>
                  <td className="small">{c.frentePropio}</td>
                  <td className="text-end"><Etiqueta s={c.pctCargaSemana > 1 ? 'r' : c.pctCargaSemana >= 0.85 ? 'a' : 'g'}>{formato.pct0(c.pctCargaSemana)}</Etiqueta></td>
                  <td className="small">{c.situacion}</td>
                  <td className="small">{Object.entries(c.hhAbiertasPorFrente).map(([f, v]) => `${f}: ${formato.horas(v)} h`).join(' · ') || '—'}</td>
                  <td className="text-end">{c.asignacionesAbiertas}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Decisiones pendientes del Comité" sub="Ítems que requieren decisión, proyectos sin línea base aprobada y acuerdos vencidos · clic para la ficha"
        acciones={<BotonesExportar onExportar={(f) => exportar('decisiones-pendientes', [
          { t: 'Tipo', v: (x) => x.tipo }, { t: 'Código', v: (x) => x.codigo }, { t: 'Texto', v: (x) => x.texto },
          { t: 'Frente o comité', v: (x) => x.frente }, { t: 'Responsable', v: (x) => x.responsable }, { t: 'Fecha', v: (x) => x.fecha },
        ], t.decisiones, f).catch(setError)} />}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Tipo</th><th>Código</th><th>Asunto</th><th>Frente o comité</th><th>Responsable</th><th>Fecha</th></tr></thead>
            <tbody>
              {t.decisiones.map((x) => (
                <tr key={x.tipo + x.codigo}>
                  <td className="small">{x.tipo}</td><td><Link className="id" to={x.enlace}>{x.codigo}</Link></td>
                  <td className="small">{x.texto}</td><td className="small">{x.frente}</td><td className="small">{x.responsable}</td>
                  <td className="small">{formato.fecha(x.fecha)}</td>
                </tr>
              ))}
              {t.decisiones.length === 0 && <tr><td colSpan={6} className="text-muted">Sin decisiones pendientes.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>
    </>
  )
}

function Lista({ titulo, filas, setError }) {
  const cols = [{ t: 'Tipo', v: (x) => x.tipo }, { t: 'Código', v: (x) => x.codigo }, { t: 'Detalle', v: (x) => x.texto }, { t: 'Frente', v: (x) => x.frente }]
  return (
    <Seccion titulo={titulo} sub="Nivel 2 · clic en el código para la ficha (nivel 3)" acciones={<BotonesExportar onExportar={(f) => exportar(titulo, cols, filas, f).catch(setError)} />}>
      <table className="table table-sm tabla mb-0">
        <thead><tr><th>Tipo</th><th>Código</th><th>Detalle</th><th>Frente</th></tr></thead>
        <tbody>
          {filas.map((x) => <tr key={x.tipo + x.codigo}><td className="small">{x.tipo}</td><td><Link className="id" to={x.enlace}>{x.codigo}</Link></td><td className="small">{x.texto}</td><td className="small">{x.frente}</td></tr>)}
          {filas.length === 0 && <tr><td colSpan={4} className="text-muted">Sin registros.</td></tr>}
        </tbody>
      </table>
    </Seccion>
  )
}
