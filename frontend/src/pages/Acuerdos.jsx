import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { BotonesExportar, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'
import { Reprogramar } from './FichaItem.jsx'
import { semSituacion } from './Items.jsx'

const hoyLima = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima' }).format(new Date())

export const COLS_ACUERDO = [
  { t: 'ID_Acuerdo', v: (a) => a.idAcuerdo },
  { t: 'Comité', v: (a) => a.comite },
  { t: 'Fecha de sesión', v: (a) => a.fechaSesion },
  { t: 'N° de acta', v: (a) => a.numeroActa },
  { t: 'Enlace al acta (Drive)', v: (a) => a.enlaceActa },
  { t: 'Acuerdo', v: (a) => a.texto },
  { t: 'Responsable', v: (a) => a.responsable },
  { t: 'Fecha comprometida original', v: (a) => a.fechaComprometidaOriginal },
  { t: 'Fecha comprometida vigente', v: (a) => a.fechaComprometidaVigente },
  { t: 'N° de reprogramaciones', v: (a) => a.reprogramaciones },
  { t: 'Estado', v: (a) => a.estado },
  { t: 'Fecha de cumplimiento', v: (a) => a.fechaCumplimiento },
  { t: 'Evidencia', v: (a) => a.evidencia },
  { t: 'Ítem relacionado', v: (a) => a.itemRelacionado },
  { t: 'Situación', v: (a) => a.situacion },
  { t: 'Días de desvío vs. fecha original', v: (a) => a.diasDesvio },
  { t: 'Migrado de acta anterior', v: (a) => (a.migrado ? 'Sí' : 'No') },
]

/** P-12 · Acuerdos de comité (MOD-09) y acceso a la agenda por excepción de cada comité. */
export default function Acuerdos() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const [filas, setFilas] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [nuevo, setNuevo] = useState(false)
  const comite = params.get('comite') ?? ''
  const todos = params.get('todos') === '1'

  const cargar = useCallback(() => {
    api.get('/api/acuerdos').then(setFilas).catch((e) => { setFilas([]); setError(e) })
  }, [])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/acuerdos/opciones').then(setOp).catch(() => setOp(null))
  }, [])
  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }
  const lista = (filas ?? []).filter((a) => (!comite || a.comite === comite) && (todos || a.abierto))
  const abiertos = (filas ?? []).filter((a) => a.abierto && (!comite || a.comite === comite))

  return (
    <>
      <h1 className="titulo">Comités y acuerdos</h1>
      <p className="q">Acuerdos con ID, acta, responsable, fecha comprometida original y vigente, estado y evidencia. La agenda por excepción de cada comité se arma sola con los datos de los módulos.</p>
      <Aviso error={error} onCerrar={() => setError(null)} />

      {op && (
        <div className="row g-3 mb-2">
          {op.comites.map((c) => (
            <div className="col-md-6 col-xl-3" key={c}>
              <div className="tarjeta h-100">
                <div className="fw-semibold">{c}</div>
                <div className="small text-muted mb-2">
                  {(filas ?? []).filter((a) => a.comite === c && a.abierto).length} acuerdos abiertos ·{' '}
                  <span className="text-danger">{(filas ?? []).filter((a) => a.comite === c && a.situacion === 'Vencido').length} vencidos</span>
                </div>
                <div className="d-flex gap-2">
                  <Link className="btn btn-sm btn-primary" to={`/comites/agenda?comite=${encodeURIComponent(c)}`}>Agenda por excepción</Link>
                  <button className="btn btn-sm btn-outline-secondary" onClick={() => cambiar('comite', comite === c ? '' : c)}>{comite === c ? 'Ver todos' : 'Filtrar'}</button>
                </div>
              </div>
            </div>
          ))}
        </div>
      )}

      <Tiles>
        <Tile l="Acuerdos abiertos" v={abiertos.length} />
        <Tile l="Vencidos" v={abiertos.filter((a) => a.situacion === 'Vencido').length} s={abiertos.some((a) => a.situacion === 'Vencido') ? 'r' : 'g'} />
        <Tile l="Reprogramados" v={abiertos.filter((a) => a.reprogramaciones > 0).length} s="a" />
        <Tile l="Migrados de actas anteriores" v={(filas ?? []).filter((a) => a.migrado).length} sub="RF-ACU-02" />
      </Tiles>

      <div className="d-flex flex-wrap gap-2 align-items-center my-2">
        <div className="form-check form-switch">
          <input className="form-check-input" type="checkbox" id="sw-acu" checked={todos} onChange={(e) => cambiar('todos', e.target.checked ? '1' : '')} />
          <label className="form-check-label small" htmlFor="sw-acu">Incluir cumplidos y dejados sin efecto</label>
        </div>
        {comite && <span className="pill">Comité: {comite}</span>}
        <div className="ms-auto d-flex gap-2">
          <BotonesExportar onExportar={(fmt) => exportar('acuerdos', COLS_ACUERDO, lista, fmt).catch(setError)} />
          {op?.comitesGestiona?.length > 0 && <button className="btn btn-sm btn-primary" onClick={() => setNuevo(true)}>Nuevo acuerdo</button>}
        </div>
      </div>

      {!filas ? <p className="text-muted">Cargando…</p> : (
        <div className="tabla-scroll">
          <table className="table table-sm tabla">
            <thead><tr><th>ID</th><th>Comité</th><th>Sesión</th><th>Acta</th><th>Acuerdo</th><th>Responsable</th><th>Original</th><th>Vigente</th><th>Estado</th><th>Situación</th><th>Ítem</th></tr></thead>
            <tbody>
              {lista.map((a) => (
                <tr key={a.idAcuerdo} className={`fila-click ${a.abierto ? '' : 'inactivo'}`} onClick={() => navigate(`/acuerdos/${a.idAcuerdo}`)}>
                  <td className="id">{a.idAcuerdo}</td><td className="small">{a.comite}</td><td className="small">{formato.fecha(a.fechaSesion)}</td>
                  <td className="small">{a.numeroActa}{a.migrado ? <div className="text-muted">migrado</div> : null}</td><td>{a.texto}</td><td className="small">{a.responsable}</td>
                  <td className="small">{formato.fecha(a.fechaComprometidaOriginal)}</td>
                  <td className="small">{formato.fecha(a.fechaComprometidaVigente)}{a.reprogramaciones > 0 ? ` (${a.reprogramaciones})` : ''}</td>
                  <td className="small">{a.estado}</td><td><Etiqueta s={semSituacion(a.situacion)}>{a.situacion}</Etiqueta></td><td className="small">{a.itemRelacionado}</td>
                </tr>
              ))}
              {lista.length === 0 && <tr><td colSpan={11} className="text-muted">Sin acuerdos.</td></tr>}
            </tbody>
          </table>
        </div>
      )}

      {nuevo && op && (
        <NuevoAcuerdo op={op} comite={comite} onCerrar={() => setNuevo(false)} onGuardar={async (v) => {
          try {
            const r = await api.post('/api/acuerdos', v)
            setNuevo(false)
            navigate(`/acuerdos/${r.idAcuerdo}`)
          } catch (e) {
            setError(e)
            setNuevo(false)
          }
        }} />
      )}
    </>
  )
}

function NuevoAcuerdo({ op, comite, onCerrar, onGuardar }) {
  const [v, setV] = useState({
    comite: op.comitesGestiona.includes(comite) ? comite : op.comitesGestiona[0], fechaSesion: hoyLima(), numeroActa: '', enlaceActa: '',
    texto: '', responsable: '', fechaComprometida: '', itemRelacionado: '',
  })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const n = (x) => (x === '' ? null : x)
  return (
    <Formulario titulo="Nuevo acuerdo de comité" boton="Registrar acuerdo" ancho="modal-lg" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, numeroActa: n(v.numeroActa), enlaceActa: n(v.enlaceActa), itemRelacionado: n(v.itemRelacionado), fechaComprometida: n(v.fechaComprometida) })}>
      <Campo l="Comité *" col="col-md-6">
        <select className="form-select" value={v.comite} onChange={set('comite')}>{op.comitesGestiona.map((c) => <option key={c}>{c}</option>)}</select>
      </Campo>
      <Campo l="Fecha de sesión *" col="col-md-3"><input type="date" className="form-control" required value={v.fechaSesion} onChange={set('fechaSesion')} /></Campo>
      <Campo l="N° de acta" col="col-md-3"><input className="form-control" value={v.numeroActa} onChange={set('numeroActa')} placeholder="PRY-2026-49" /></Campo>
      <Campo l="Enlace al acta en Drive"><input className="form-control" value={v.enlaceActa} onChange={set('enlaceActa')} placeholder="https://drive.google.com/…" /></Campo>
      <Campo l="Acuerdo *"><textarea className="form-control" rows={2} required value={v.texto} onChange={set('texto')} /></Campo>
      <Campo l="Responsable *" col="col-md-4">
        <input className="form-control" list="per-acu" required value={v.responsable} onChange={set('responsable')} />
        <datalist id="per-acu">{op.personas.map((p) => <option key={p.idPersona} value={p.nombre} />)}</datalist>
      </Campo>
      <Campo l="Fecha comprometida *" col="col-md-4" ayuda="Queda como fecha original"><input type="date" className="form-control" required value={v.fechaComprometida} onChange={set('fechaComprometida')} /></Campo>
      <Campo l="Ítem relacionado" col="col-md-4"><input className="form-control" value={v.itemRelacionado} onChange={set('itemRelacionado')} placeholder="PRY-003, ITM-0006…" /></Campo>
      <p className="col-12 small text-muted mb-0">El ID (ACU-INF-, ACU-MYS-, ACU-PRY- o ACU-CAL- con su número) lo genera el sistema.</p>
    </Formulario>
  )
}

/** Ficha del acuerdo (nivel 3): fechas, cumplimiento con evidencia, ítems y líneas base vinculados, historial. */
export function FichaAcuerdo() {
  const { id } = useParams()
  const [f, setF] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)
  const cargar = useCallback(() => {
    api.get(`/api/acuerdos/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])
  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const a = f.fila
  const enviar = async (metodo, ruta, cuerpo, msg) => {
    try {
      await api[metodo](ruta, cuerpo)
      setModal(null)
      setError(null)
      setExito(msg)
      cargar()
    } catch (e) {
      setError(e)
    }
  }
  return (
    <>
      <div className="migas"><Link to="/acuerdos">← Comités y acuerdos</Link>{' · '}<Link to={`/comites/agenda?comite=${encodeURIComponent(a.comite)}`}>Agenda de {a.comite}</Link></div>
      <h1 className="titulo">{a.idAcuerdo} · {a.texto}</h1>
      <p className="q">Comité de {a.comite} · sesión {formato.fecha(a.fechaSesion)} · acta {a.numeroActa ?? '—'} · responsable {a.responsable} · estado <b>{a.estado}</b>{a.migrado ? ' · migrado de un acta anterior' : ''}</p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />
      <div className="d-flex flex-wrap gap-2 mb-3">
        {f.puedeGestionar && a.abierto && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('editar')}>Editar</button>}
        {f.puedeGestionar && a.abierto && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('reprogramar')}>Reprogramar fecha vigente</button>}
        {f.siguientes.map((e) => <button key={e} className={`btn btn-sm ${e === 'Cumplido' ? 'btn-success' : e === 'Dejado sin efecto' ? 'btn-outline-danger' : 'btn-outline-dark'}`} onClick={() => setModal({ estado: e })}>→ {e}</button>)}
      </div>
      <Tiles>
        <Tile l="Situación" v={<span style={{ fontSize: 18 }}>{a.situacion}</span>} s={semSituacion(a.situacion)} sub={a.alertas || 'Sin alertas'} />
        <Tile l="Desvío vs. fecha original" v={a.diasDesvio == null ? '—' : `${a.diasDesvio > 0 ? '+' : ''}${a.diasDesvio} d`} s={a.diasDesvio > 0 ? 'a' : 'g'}
          sub={`Original ${formato.fecha(a.fechaComprometidaOriginal) || '—'} · vigente ${formato.fecha(a.fechaComprometidaVigente) || '—'} · ${a.reprogramaciones} reprogramaciones`} />
        <Tile l="Cumplimiento" v={<span style={{ fontSize: 18 }}>{formato.fecha(a.fechaCumplimiento) || '—'}</span>} sub={a.evidencia ?? 'Sin evidencia'} />
      </Tiles>
      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Acta">
            <Kv pares={[['N° de acta', a.numeroActa], ['Enlace', a.enlaceActa ? <a href={a.enlaceActa} target="_blank" rel="noreferrer">{a.enlaceActa}</a> : null], ['Ítem relacionado', a.itemRelacionado], ['Fuente', a.fuente]]} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Qué se aprobó con este acuerdo" sub="Ítems e iniciativas vinculados y líneas base de proyectos (RF-PRY-05, RF-TCK-15)">
            <ul className="list-unstyled small mb-0">
              {f.items.map((i) => <li key={i.idItem}><Link to={`/items/${i.idItem}`}>{i.idItem}</Link> {i.titulo} · {i.estado}</li>)}
              {f.lineasBase.map((l) => <li key={l.idProyecto + l.version}><Link to={`/proyectos/${l.idProyecto}`}>{l.idProyecto}</Link> línea base v{l.version}: {formato.fecha(l.inicio)} – {formato.fecha(l.fin)} · {l.motivo}</li>)}
              {f.items.length === 0 && f.lineasBase.length === 0 && <li className="text-muted">Nada vinculado todavía.</li>}
            </ul>
          </Tarjeta>
        </div>
      </div>
      <Seccion titulo="Historial" sub="Estados, reprogramaciones y cumplimiento · no se puede modificar">
        <table className="table table-sm tabla mb-0">
          <thead><tr><th>Fecha y hora</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Detalle</th><th>Usuario</th></tr></thead>
          <tbody>
            {f.eventos.map((e) => <tr key={e.id}><td className="text-nowrap">{formato.lima(e.fecha)}</td><td>{e.tipo}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td>{e.usuario}</td></tr>)}
            {f.eventos.length === 0 && <tr><td colSpan={6} className="text-muted">Migrado de un acta: su historial anterior está en el acta.</td></tr>}
          </tbody>
        </table>
      </Seccion>
      {modal === 'reprogramar' && <Reprogramar actual={a.fechaComprometidaVigente} conCatalogo={false} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/acuerdos/${id}/reprogramar`, v, 'Fecha vigente reprogramada.')} />}
      {modal === 'editar' && <EditarAcuerdo a={a} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('put', `/api/acuerdos/${id}`, v, 'Acuerdo actualizado.')} />}
      {modal?.estado && <EstadoAcuerdo a={a} estado={modal.estado} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/acuerdos/${id}/estado`, v, `Estado cambiado a ${modal.estado}.`)} />}
    </>
  )
}

function EditarAcuerdo({ a, onCerrar, onGuardar }) {
  const [v, setV] = useState({ texto: a.texto, responsable: a.responsable, numeroActa: a.numeroActa ?? '', enlaceActa: a.enlaceActa ?? '', itemRelacionado: a.itemRelacionado ?? '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo={`Editar ${a.idAcuerdo}`} onCerrar={onCerrar} onGuardar={() => onGuardar(v)}>
      <Campo l="Acuerdo *"><textarea className="form-control" rows={2} required value={v.texto} onChange={set('texto')} /></Campo>
      <Campo l="Responsable *" col="col-md-6"><input className="form-control" required value={v.responsable} onChange={set('responsable')} /></Campo>
      <Campo l="N° de acta" col="col-md-6"><input className="form-control" value={v.numeroActa} onChange={set('numeroActa')} /></Campo>
      <Campo l="Enlace al acta"><input className="form-control" value={v.enlaceActa} onChange={set('enlaceActa')} /></Campo>
      <Campo l="Ítem relacionado" col="col-md-6"><input className="form-control" value={v.itemRelacionado} onChange={set('itemRelacionado')} /></Campo>
    </Formulario>
  )
}

function EstadoAcuerdo({ a, estado, onCerrar, onGuardar }) {
  const [v, setV] = useState({ fecha: hoyLima(), evidencia: '', comentario: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo={`${a.idAcuerdo}: ${a.estado} → ${estado}`} boton={`Pasar a ${estado}`} onCerrar={onCerrar}
      onGuardar={() => onGuardar({ estado, fecha: estado === 'Cumplido' ? v.fecha : null, evidencia: v.evidencia || null, comentario: v.comentario || null })}>
      {estado === 'Cumplido' && (
        <>
          <Campo l="Fecha de cumplimiento *" col="col-md-6"><input type="date" className="form-control" required value={v.fecha} onChange={set('fecha')} /></Campo>
          <Campo l="Evidencia *" ayuda="Un acuerdo Cumplido exige evidencia (RF-ACU-01)"><textarea className="form-control" rows={2} required value={v.evidencia} onChange={set('evidencia')} /></Campo>
        </>
      )}
      <Campo l={estado === 'Dejado sin efecto' ? 'Motivo *' : 'Comentario'}><textarea className="form-control" rows={2} required={estado === 'Dejado sin efecto'} value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}

/** RF-ACU-03 y 04 · Agenda por excepción del comité, lista para imprimir o exportar con su fecha y hora. */
export function Agenda() {
  const [params, setParams] = useSearchParams()
  const comite = params.get('comite') ?? 'Calidad y Mejora Continua'
  const [ag, setAg] = useState(null)
  const [error, setError] = useState(null)
  useEffect(() => {
    setAg(null)
    api.get(`/api/comites/agenda?comite=${encodeURIComponent(comite)}`).then(setAg).catch(setError)
  }, [comite])
  const total = ag ? ag.secciones.reduce((s, x) => s + x.filas.length, 0) : 0
  const exportarAgenda = (fmt) =>
    exportar(`agenda-${comite}`, [
      { t: 'Sección', v: (r) => r.seccion }, { t: 'ID', v: (r) => r.id }, { t: 'Tema', v: (r) => r.texto }, { t: 'Responsable', v: (r) => r.responsable }, { t: 'Detalle', v: (r) => r.detalle },
    ], ag.secciones.flatMap((s) => s.filas.map((r) => ({ ...r, seccion: s.titulo }))), fmt).catch(setError)
  return (
    <>
      <div className="migas no-print"><Link to="/acuerdos">← Comités y acuerdos</Link></div>
      <div className="d-flex flex-wrap align-items-end gap-2 no-print mb-2">
        <div>
          <label className="form-label small mb-0">Comité</label>
          <select className="form-select form-select-sm" value={comite} onChange={(e) => setParams({ comite: e.target.value })}>
            {['Infraestructura', 'Mantenimiento y Soporte', 'Proyectos Estratégicos', 'Calidad y Mejora Continua'].map((c) => <option key={c}>{c}</option>)}
          </select>
        </div>
        <div className="ms-auto d-flex gap-2">
          {ag && <BotonesExportar onExportar={exportarAgenda} />}
          <button className="btn btn-sm btn-primary" onClick={() => window.print()}>Imprimir</button>
        </div>
      </div>
      <Aviso error={error} />
      {!ag && !error && <p className="text-muted">Armando la agenda…</p>}
      {ag && (
        <>
          <h1 className="titulo">Agenda por excepción · Comité de {ag.comite}</h1>
          <p className="q">Generada el {formato.lima(ag.generada)} (hora de Lima) con los datos en línea · líder {ag.lider ?? '—'} · {total} temas. Solo se discute lo que está fuera de lo previsto.</p>
          {ag.secciones.map((s) => (
            <Seccion key={s.clave} titulo={s.titulo} sub={`${s.filas.length} ${s.filas.length === 1 ? 'tema' : 'temas'}`}>
              {s.filas.length === 0 ? <p className="small text-muted mb-0">Sin temas.</p> : (
                <table className="table table-sm tabla mb-0">
                  <thead><tr><th>ID</th><th>Tema</th><th>Responsable</th><th>Detalle</th></tr></thead>
                  <tbody>
                    {s.filas.map((r) => (
                      <tr key={s.clave + r.id}><td className="id"><Link to={r.enlace}>{r.id}</Link></td><td>{r.texto}</td><td className="small">{r.responsable}</td><td className="small">{r.detalle}</td></tr>
                    ))}
                  </tbody>
                </table>
              )}
            </Seccion>
          ))}
        </>
      )}
    </>
  )
}
