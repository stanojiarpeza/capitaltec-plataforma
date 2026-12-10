import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato, useCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { semSituacion } from './Items.jsx'

const hoyLima = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima' }).format(new Date())

/** Ficha del ítem (nivel 3): fechas original y vigente, remediación, causa raíz, eficacia, horas, vínculos e historial. */
export default function FichaItem() {
  const { id } = useParams()
  const navigate = useNavigate()
  const [f, setF] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)

  const cargar = useCallback(() => {
    api.get(`/api/items/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/items/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const i = f.fila
  const enviar = async (metodo, ruta, cuerpo, msg) => {
    try {
      const r = await api[metodo](ruta, cuerpo)
      setModal(null)
      setError(null)
      setExito(typeof msg === 'function' ? msg(r) : msg)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <>
      <div className="migas"><Link to="/items">← Ítems de Infraestructura y de Calidad</Link></div>
      <h1 className="titulo">{i.idItem} · {i.titulo}</h1>
      <p className="q">
        {i.tipoItem} · {i.frente} (líder {i.lider ?? '—'}) · {i.origen ?? 'sin origen'}{i.idOrigen ? ` ${i.idOrigen}` : ''} · estado <b>{i.estado}</b>
        {i.idAcuerdo ? ` · acuerdo ${i.idAcuerdo}` : ''}
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="d-flex flex-wrap gap-2 mb-3">
        {f.puedeGestionar && i.abierto && <button className="btn btn-sm btn-primary" onClick={() => setModal('seguimiento')}>Actualizar seguimiento</button>}
        {f.puedeGestionar && i.abierto && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('reprogramar')}>Reprogramar fecha vigente</button>}
        {f.siguientes.map((e) => (
          <button key={e} className={`btn btn-sm ${e === 'Cancelado' ? 'btn-outline-danger' : 'btn-outline-dark'}`} onClick={() => setModal({ estado: e })}>→ {e}</button>
        ))}
        {f.puedeGestionar && f.exigeEficacia && ['Terminado', 'Cerrado'].includes(i.estado) && (
          <button className="btn btn-sm btn-success" onClick={() => setModal('eficacia')}>Verificar eficacia</button>
        )}
        {f.puedeGestionar && <Link className="btn btn-sm btn-outline-secondary" to={`/asignaciones?codigo=${i.idItem}`}>Cuadro de asignación</Link>}
      </div>

      <Tiles>
        <Tile l="Situación" v={<span style={{ fontSize: 18 }}>{i.situacion}</span>} s={semSituacion(i.situacion)} sub={i.alertas || 'Sin alertas'} />
        <Tile l="Desvío vs. fecha original" v={i.diasDesvio == null ? '—' : `${i.diasDesvio > 0 ? '+' : ''}${i.diasDesvio} d`} s={i.diasDesvio > 0 ? 'a' : 'g'}
          sub={`Original ${formato.fecha(i.fechaComprometidaOriginal) || '—'} · vigente ${formato.fecha(i.fechaComprometidaVigente) || '—'} · ${i.reprogramaciones} reprogramaciones`} />
        {i.tipoItem === 'Vulnerabilidad' && (
          <Tile l="Límite de remediación" v={<span style={{ fontSize: 18 }}>{formato.fecha(i.limiteRemediacion) || '—'}</span>}
            s={i.alertas.includes('remediación') ? 'r' : 'g'} sub={`Registro ${formato.fecha(i.fechaRegistro)} + plazo de severidad ${i.severidad ?? '—'}`} />
        )}
        <Tile l="Avance" v={formato.pct0(i.pctAvance)} sub={`${formato.horas(i.hhRegistradas)} h en la Hoja de Tareas`} />
        {f.exigeEficacia && (
          <Tile l="Verificación de eficacia" v={<span style={{ fontSize: 18 }}>{i.resultadoVerificacion ?? 'Pendiente'}</span>}
            s={i.resultadoVerificacion === 'Eficaz' ? 'g' : i.resultadoVerificacion === 'No eficaz' ? 'r' : 'a'} sub={i.alertaEficacia ?? formato.fecha(i.fechaVerificacion)} />
        )}
      </Tiles>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Datos y seguimiento">
            <Kv pares={[
              ['Cliente', i.idCliente], ['Prioridad', i.prioridad], ['Severidad', i.severidad], ['Control ISO/IEC 27001:2022', i.controlIso],
              ['Dueño del seguimiento', i.duenoSeguimiento], ['Ejecutor', i.ejecutor], ['Fecha de registro', formato.fecha(i.fechaRegistro)],
              ['Inicio real', formato.fecha(i.fechaInicioReal)], ['Fin real', formato.fecha(i.fechaFinReal)], ['Bloqueo', i.bloqueo],
              ['Requiere decisión del comité', i.requiereDecision ? `Sí: ${i.decisionSolicitada}` : 'No'], ['Próximo paso', i.proximoPaso],
              ['Última actualización', formato.fecha(i.fechaUltimaActualizacion)], ['Fuente', i.fuente],
            ]} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Causa raíz y eficacia" sub="RF-ITM-03 y 04">
            <Kv pares={[
              ['Causa raíz', i.causaRaiz ?? (['Hallazgo', 'Acción correctiva'].includes(i.tipoItem) ? <span className="text-danger">Sin causa raíz</span> : null)],
              ['Fecha de verificación', formato.fecha(i.fechaVerificacion)], ['Resultado', i.resultadoVerificacion], ['Evidencia', i.evidenciaVerificacion],
            ]} />
          </Tarjeta>
          {(f.ticketsSeguridad.length > 0 || f.acuerdos.length > 0 || f.derivados.length > 0) && (
            <div className="mt-3">
              <Tarjeta titulo="Ítems relacionados">
                <ul className="list-unstyled small mb-0">
                  {f.ticketsSeguridad.map((t) => <li key={t.idTicket}><Etiqueta s="r">Posible incidente</Etiqueta> <Link to={`/tickets/${t.idTicket}`}>{t.idTicket}</Link> {t.descripcion} ({t.estado})</li>)}
                  {f.acuerdos.map((a) => <li key={a.idAcuerdo}><Etiqueta s="n">Acuerdo</Etiqueta> <Link to={`/acuerdos/${a.idAcuerdo}`}>{a.idAcuerdo}</Link> {a.texto} · {a.situacion}</li>)}
                  {f.derivados.map((d) => <li key={d.idItem}><Etiqueta s="a">Acción derivada</Etiqueta> <Link to={`/items/${d.idItem}`}>{d.idItem}</Link> {d.titulo} · {d.estado}</li>)}
                </ul>
              </Tarjeta>
            </div>
          )}
        </div>
      </div>

      <Seccion titulo="Asignaciones y horas" sub={`${f.asignaciones.length} asignaciones y ${f.registros.length} registros de la Hoja de Tareas con el código ${i.idItem}`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Especialista</th><th className="text-end">H/H estimada</th><th className="text-end">H/H consumidas</th><th>Plan</th><th>Estado</th><th>Situación</th></tr></thead>
            <tbody>
              {f.asignaciones.map((a) => (
                <tr key={a.idAsignacion} className="fila-click" onClick={() => navigate(`/asignaciones/${a.idAsignacion}`)}>
                  <td className="id">{a.idAsignacion}</td><td>{a.especialista}</td><td className="text-end">{formato.horas(a.hhEstimada)}</td><td className="text-end">{formato.horas(a.hhConsumidas)}</td>
                  <td className="small">{formato.fecha(a.fInicioPlan)} – {formato.fecha(a.fCierrePlan)}</td><td>{a.estado}</td><td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                </tr>
              ))}
              {f.asignaciones.length === 0 && <tr><td colSpan={7} className="text-muted">Sin asignaciones en el Cuadro.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Historial" sub="Estados, reprogramaciones, avance y verificaciones · no se puede modificar">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Fecha y hora</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Detalle</th><th>Usuario</th></tr></thead>
            <tbody>
              {f.eventos.map((e) => <tr key={e.id}><td className="text-nowrap">{formato.lima(e.fecha)}</td><td>{e.tipo}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td>{e.usuario}</td></tr>)}
              {f.eventos.length === 0 && <tr><td colSpan={6} className="text-muted">Migrado de la plantilla: su historial anterior está en la auditoría de la carga.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {modal === 'seguimiento' && op && <Seguimiento i={i} op={op} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('put', `/api/items/${id}`, v, 'Seguimiento actualizado.')} />}
      {modal === 'reprogramar' && <Reprogramar actual={i.fechaComprometidaVigente} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/items/${id}/reprogramar`, v, 'Fecha vigente reprogramada.')} />}
      {modal === 'eficacia' && <Eficacia i={i} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/items/${id}/verificacion`, v, (r) => r?.nueva ? `Verificación registrada: se creó la acción ${r.nueva}.` : 'Verificación registrada.')} />}
      {modal?.estado && <CambioEstado i={i} estado={modal.estado} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/items/${id}/estado`, v, `Estado cambiado a ${modal.estado}.`)} />}
    </>
  )
}

function Seguimiento({ i, op, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({
    titulo: i.titulo, idCliente: i.idCliente ?? '', prioridad: i.prioridad ?? '', severidad: i.severidad ?? '', controlIso: i.controlIso ?? '',
    duenoSeguimiento: i.duenoSeguimiento ?? '', ejecutor: i.ejecutor ?? '', fechaInicioReal: i.fechaInicioReal ?? '',
    pct: i.pctAvance == null ? '' : Math.round(i.pctAvance * 100), bloqueo: i.bloqueo ?? 'Ninguno', requiereDecision: i.requiereDecision,
    decisionSolicitada: i.decisionSolicitada ?? '', proximoPaso: i.proximoPaso ?? '', causaRaiz: i.causaRaiz ?? '',
  })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const sel = (k, c) => (
    <select className="form-select" value={v[k]} onChange={set(k)}>
      <option value="">—</option>
      {(cat[c] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
    </select>
  )
  const n = (x) => (x === '' ? null : x)
  return (
    <Formulario titulo={`Seguimiento de ${i.idItem}`} ancho="modal-xl" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, idCliente: n(v.idCliente), prioridad: n(v.prioridad), severidad: n(v.severidad), controlIso: n(v.controlIso), ejecutor: n(v.ejecutor), fechaInicioReal: n(v.fechaInicioReal), pctAvance: v.pct === '' ? null : Number(v.pct) / 100, decisionSolicitada: n(v.decisionSolicitada), proximoPaso: n(v.proximoPaso), causaRaiz: n(v.causaRaiz) })}>
      <Campo l="Título *"><input className="form-control" required value={v.titulo} onChange={set('titulo')} /></Campo>
      <Campo l="Prioridad" col="col-md-4">{sel('prioridad', 'Prioridad')}</Campo>
      <Campo l="Severidad" col="col-md-4">{sel('severidad', 'Severidad')}</Campo>
      <Campo l="Cliente" col="col-md-4">
        <select className="form-select" value={v.idCliente} onChange={set('idCliente')}>
          <option value="">—</option>
          {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
        </select>
      </Campo>
      <Campo l="Control ISO/IEC 27001:2022" col="col-md-8">{sel('controlIso', 'Control ISO/IEC 27001:2022 (Anexo A, denominación referencial)')}</Campo>
      <Campo l="Inicio real" col="col-md-4"><input type="date" className="form-control" value={v.fechaInicioReal} onChange={set('fechaInicioReal')} /></Campo>
      <Campo l="Dueño del seguimiento" col="col-md-4">
        <input className="form-control" list="per-fi" value={v.duenoSeguimiento} onChange={set('duenoSeguimiento')} />
        <datalist id="per-fi">{op.personas.map((p) => <option key={p.idPersona} value={p.nombre} />)}</datalist>
      </Campo>
      <Campo l="Ejecutor" col="col-md-4"><input className="form-control" list="per-fi" value={v.ejecutor} onChange={set('ejecutor')} /></Campo>
      <Campo l="% de avance" col="col-md-2"><input type="number" min="0" max="100" className="form-control" value={v.pct} onChange={set('pct')} /></Campo>
      <Campo l="Bloqueo" col="col-md-2">
        <select className="form-select" value={v.bloqueo} onChange={set('bloqueo')}>{(cat['Tipo de bloqueo'] ?? [{ valor: 'Ninguno' }]).map((x) => <option key={x.valor}>{x.valor}</option>)}</select>
      </Campo>
      <Campo l="Causa raíz"><textarea className="form-control" rows={2} value={v.causaRaiz} onChange={set('causaRaiz')} /></Campo>
      <Campo l="Próximo paso" col="col-md-8"><input className="form-control" value={v.proximoPaso} onChange={set('proximoPaso')} /></Campo>
      <div className="col-md-4 d-flex align-items-end">
        <div className="form-check">
          <input className="form-check-input" type="checkbox" id="rd" checked={v.requiereDecision} onChange={(e) => setV({ ...v, requiereDecision: e.target.checked })} />
          <label className="form-check-label" htmlFor="rd">Requiere decisión del comité</label>
        </div>
      </div>
      {v.requiereDecision && <Campo l="Decisión solicitada (una frase) *"><input className="form-control" required value={v.decisionSolicitada} onChange={set('decisionSolicitada')} /></Campo>}
    </Formulario>
  )
}

export function Reprogramar({ actual, onCerrar, onGuardar, conCatalogo = true }) {
  const cat = useCatalogos()
  const [v, setV] = useState({ fecha: actual ?? '', motivo: '', comentario: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo="Reprogramar la fecha vigente" boton="Reprogramar" onCerrar={onCerrar} onGuardar={() => onGuardar({ ...v, comentario: v.comentario || null })}>
      <p className="col-12 small text-muted mb-0">La fecha original no cambia: el cumplimiento se mide contra la original y contra la vigente por separado.</p>
      <Campo l="Nueva fecha vigente *" col="col-md-6"><input type="date" className="form-control" required value={v.fecha} onChange={set('fecha')} /></Campo>
      <Campo l="Motivo *" col="col-md-6">
        {conCatalogo ? (
          <select className="form-select" required value={v.motivo} onChange={set('motivo')}>
            <option value="">Elija…</option>
            {(cat['Motivo de reprogramación'] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
          </select>
        ) : <input className="form-control" required value={v.motivo} onChange={set('motivo')} />}
      </Campo>
      <Campo l="Comentario"><input className="form-control" value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}

function Eficacia({ i, onCerrar, onGuardar }) {
  const [v, setV] = useState({ fecha: hoyLima(), resultado: 'Eficaz', evidencia: '', accion: 'Nueva' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo={`Verificación de eficacia de ${i.idItem}`} boton="Registrar verificación" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, accion: v.resultado === 'No eficaz' ? v.accion : null })}>
      <Campo l="Fecha *" col="col-md-6"><input type="date" className="form-control" required value={v.fecha} onChange={set('fecha')} /></Campo>
      <Campo l="Resultado *" col="col-md-6">
        <select className="form-select" value={v.resultado} onChange={set('resultado')}><option>Eficaz</option><option>No eficaz</option></select>
      </Campo>
      <Campo l="Evidencia *"><textarea className="form-control" rows={2} required value={v.evidencia} onChange={set('evidencia')} placeholder="Qué se revisó y qué se encontró; enlace al registro" /></Campo>
      {v.resultado === 'No eficaz' && (
        <Campo l="¿Qué hacer? (RF-ITM-04)">
          <select className="form-select" value={v.accion} onChange={set('accion')}>
            <option value="Nueva">Crear una nueva acción correctiva vinculada</option>
            <option value="Reabrir">Reabrir esta acción</option>
          </select>
        </Campo>
      )}
    </Formulario>
  )
}

function CambioEstado({ i, estado, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({ fecha: hoyLima(), comentario: '', idAcuerdo: i.idAcuerdo ?? '', bloqueo: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const conFecha = ['En curso', 'Terminado'].includes(estado)
  return (
    <Formulario titulo={`${i.idItem}: ${i.estado} → ${estado}`} boton={`Pasar a ${estado}`} onCerrar={onCerrar}
      onGuardar={() => onGuardar({ estado, fecha: conFecha ? v.fecha : null, comentario: v.comentario || null, idAcuerdo: v.idAcuerdo || null, bloqueo: v.bloqueo || null })}>
      {conFecha && <Campo l={estado === 'Terminado' ? 'Fecha de fin real' : 'Fecha de inicio real'} col="col-md-6"><input type="date" className="form-control" required value={v.fecha} onChange={set('fecha')} /></Campo>}
      {i.estado === 'Propuesta' && estado === 'En curso' && (
        <Campo l="Acuerdo de comité que la aprueba *" col="col-md-6" ayuda="RF-TCK-15: debe estar registrado en Comités y acuerdos">
          <input className="form-control" required value={v.idAcuerdo} onChange={set('idAcuerdo')} placeholder="ACU-PRY-002" />
        </Campo>
      )}
      {estado === 'Bloqueado' && (
        <Campo l="Tipo de bloqueo *" col="col-md-6">
          <select className="form-select" required value={v.bloqueo} onChange={set('bloqueo')}>
            <option value="">Elija…</option>
            {(cat['Tipo de bloqueo'] ?? []).filter((x) => x.valor !== 'Ninguno').map((x) => <option key={x.valor}>{x.valor}</option>)}
          </select>
        </Campo>
      )}
      {estado === 'Terminado' && ['Hallazgo', 'Acción correctiva'].includes(i.tipoItem) && !i.causaRaiz && (
        <p className="col-12 small text-danger mb-0">Este ítem no tiene causa raíz: la plataforma no lo dejará terminar (RF-ITM-03). Regístrela en "Actualizar seguimiento".</p>
      )}
      <Campo l={estado === 'Cancelado' ? 'Motivo *' : 'Comentario'}><textarea className="form-control" rows={2} required={estado === 'Cancelado'} value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}
