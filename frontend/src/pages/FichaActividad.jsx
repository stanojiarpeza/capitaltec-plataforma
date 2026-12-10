import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato, useCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { Cronograma, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { desvio, semDesvio } from './Proyectos.jsx'

/** Ficha de la actividad (ACT-) o del requerimiento (RQ-), nivel 3: seguimiento, asignaciones, horas e historial del fin. */
export default function FichaActividad() {
  const { id } = useParams()
  const navigate = useNavigate()
  const [f, setF] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)

  const cargar = useCallback(() => {
    api.get(`/api/proyectos/actividades/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])

  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const a = f.fila
  const p = f.proyecto
  const rq = f.esRequerimiento
  const enviar = async (metodo, ruta, cuerpo, msg) => {
    try {
      const r = await api[metodo](ruta, cuerpo)
      setModal(null)
      setError(null)
      setExito(typeof msg === 'function' ? msg(r) : msg)
      cargar()
      return r
    } catch (e) {
      setError(e)
    }
  }
  const finEventos = f.eventos.filter((e) => e.tipo === 'Fin estimado')

  return (
    <>
      <div className="migas">
        <Link to={`/proyectos/${p.idProyecto}`}>← {p.idProyecto} · {p.nombre}</Link>
      </div>
      <h1 className="titulo">{a.idActividad} · {a.nombre}</h1>
      <p className="q">
        {a.tipo} · {p.tipo} {p.idProyecto} · {a.grupo ?? 'sin grupo'} · dueño {a.dueno ?? '—'} · estado <b>{rq ? `${a.estadoRequerimiento} (${a.estado})` : a.estado}</b>
        {a.bloqueo && a.bloqueo !== 'Ninguno' ? ` · bloqueo: ${a.bloqueo}` : ''}
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="d-flex flex-wrap gap-2 mb-3">
        {f.puedeGestionar && !['Aceptada', 'Cancelada'].includes(a.estado) && <button className="btn btn-sm btn-primary" onClick={() => setModal('seguimiento')}>Actualizar seguimiento</button>}
        {f.siguientes.map((e) => (
          <button key={e} className={`btn btn-sm ${['Cancelada', 'Rechazado'].includes(e) ? 'btn-outline-danger' : 'btn-outline-dark'}`} onClick={() => setModal({ estado: e })}>→ {e}</button>
        ))}
        {f.puedeEscalar && <button className="btn btn-sm btn-outline-success" onClick={() => setModal('escalar')}>Calificar como proyecto</button>}
        {f.puedeGestionar && <Link className="btn btn-sm btn-outline-secondary" to={`/asignaciones?codigo=${a.idActividad}`}>Cuadro de asignación</Link>}
      </div>

      <Tiles>
        <Tile l="Situación" v={<span style={{ fontSize: 18 }}>{a.situacion}</span>} s={semaforoSituacion(a.situacion)} sub={a.alertas || 'Sin alertas'} />
        <Tile l="Días de desvío" v={desvio(a.diasDesvio)} s={semDesvio(a.diasDesvio)} sub={`Fin proyectado ${formato.fecha(a.finProyectado) || '—'} · línea base ${formato.fecha(a.finPlan) || '—'}`} />
        <Tile l="Horas planificadas / reales" v={`${formato.horas(a.horasPlanificadas)} / ${formato.horas(a.horasReales)}`} sub={`${a.especialistas} ${a.especialistas === 1 ? 'asignación' : 'asignaciones'} en el Cuadro`} />
        <Tile l="Avance" v={formato.pct0(a.pctAvance)} sub={`${formato.horas(a.horasPorCompletar) || '—'} h por completar · ${formato.horas(a.horasGanadas)} h ganadas`} />
        <Tile l="Horas de exceso" v={`${formato.horas(a.horasExceso)} h`} s={a.horasExceso > 0 ? 'r' : 'g'} sub="Reales + por completar − planificadas" />
      </Tiles>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Fechas" sub={f.fechasBloqueadas ? 'Las fechas planificadas están bloqueadas por la línea base' : 'Las fechas planificadas aún se pueden editar'}>
            <Kv pares={[
              ['Inicio planificado (línea base)', formato.fecha(a.inicioPlan)],
              ['Fin planificado (línea base)', formato.fecha(a.finPlan)],
              ['Inicio real', formato.fecha(a.inicioReal)],
              ['Fin estimado (actual)', formato.fecha(a.finEstimado)],
              ['Motivo del cambio de fin estimado', a.motivoCambioFin],
              ['Fin real', formato.fecha(a.finReal)],
              ['Última actualización', formato.fecha(a.fechaUltimaActualizacion)],
            ]} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          {rq ? (
            <Tarjeta titulo="Requerimiento del cliente" sub="RF-TCK-13">
              <Kv pares={[
                ['Cliente', p.cliente ? `${p.idCliente} · ${p.cliente}` : p.idCliente],
                ['Contrato', a.idContrato],
                ['Solicitante', a.solicitante],
                ['Fecha de solicitud', formato.fecha(a.fechaSolicitud)],
                ['Fecha esperada', formato.fecha(a.fechaEsperada)],
                ['Necesidad', a.necesidad],
                ['Ticket de origen', a.idTicketOrigen ? <Link to={`/tickets/${a.idTicketOrigen}`}>{a.idTicketOrigen}</Link> : null],
                ['Calificado como proyecto', a.idProyectoEscalado ? <Link to={`/proyectos/${a.idProyectoEscalado}`}>{a.idProyectoEscalado}</Link> : null],
              ]} />
            </Tarjeta>
          ) : (
            <Tarjeta titulo="Línea base frente a estimado" sub="RF-PRY-07">
              <Cronograma hoy={null} filas={[{ id: a.idActividad, l: a.idActividad, ini: a.inicioPlan, fin: a.finPlan, iniEst: a.inicioReal ?? a.inicioPlan, finEst: a.finProyectado, s: semaforoSituacion(a.situacion) }]} />
            </Tarjeta>
          )}
        </div>
      </div>

      <Seccion titulo="Asignaciones" sub={`Filas del Cuadro de asignación con el código ${a.idActividad}: su H/H estimada suma las horas planificadas`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Especialista</th><th>Rol</th><th className="text-end">H/H estimada</th><th className="text-end">H/H consumidas</th><th>Plan</th><th>Cierre estimado</th><th>Estado</th><th>Situación</th></tr></thead>
            <tbody>
              {f.asignaciones.map((x) => (
                <tr key={x.idAsignacion} className="fila-click" onClick={() => navigate(`/asignaciones/${x.idAsignacion}`)}>
                  <td className="id">{x.idAsignacion}</td><td>{x.especialista}</td><td>{x.rol}</td>
                  <td className="text-end">{formato.horas(x.hhEstimada)}</td><td className="text-end">{formato.horas(x.hhConsumidas)}</td>
                  <td className="small text-nowrap">{formato.fecha(x.fInicioPlan)} – {formato.fecha(x.fCierrePlan)}</td>
                  <td className="small">{formato.fecha(x.fCierreEstimada)}</td><td>{x.estado}</td>
                  <td><Etiqueta s={semaforoSituacion(x.situacion)}>{x.situacion}</Etiqueta></td>
                </tr>
              ))}
              {f.asignaciones.length === 0 && <tr><td colSpan={9} className="text-muted">Sin especialista asignado: el líder lo asigna en el Cuadro de asignación con el código {a.idActividad}.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Horas de la Hoja de Tareas" sub={`${f.registros.length} registros con el código ${a.idActividad} · su suma son las horas reales`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Fecha</th><th>Especialista</th><th>Detalle</th><th className="text-end">H/H</th><th>Comentarios</th></tr></thead>
            <tbody>
              {f.registros.map((r) => (
                <tr key={r.id} className={r.anulado ? 'inactivo' : ''}><td className="id">{r.idHt}</td><td>{formato.fecha(r.fecha)}</td><td>{r.especialista}</td><td>{r.detalle}{r.anulado ? ' (anulado)' : ''}</td><td className="text-end">{formato.horas(r.horas)}</td><td>{r.comentarios}</td></tr>
              ))}
              {f.registros.length === 0 && <tr><td colSpan={6} className="text-muted">Aún no hay horas registradas con este código.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Historial de la fecha de fin" sub="Cambios del fin estimado con su motivo">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Fecha</th><th>Antes</th><th>Después</th><th>Motivo</th><th>Usuario</th></tr></thead>
              <tbody>
                {finEventos.map((e) => <tr key={e.id}><td className="text-nowrap small">{formato.lima(e.fecha)}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td className="small">{e.usuario}</td></tr>)}
                {finEventos.length === 0 && <tr><td colSpan={5} className="text-muted">{a.finEstimado ? `Fin estimado ${formato.fecha(a.finEstimado)} (migrado de la plantilla, motivo: ${a.motivoCambioFin ?? '—'}).` : 'Sin cambios del fin estimado.'}</td></tr>}
              </tbody>
            </table>
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Líneas base" sub="RF-PRY-05 · versiones aprobadas">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Versión</th><th>Inicio</th><th>Fin</th><th>Acuerdo</th><th>Motivo</th></tr></thead>
              <tbody>
                {f.lineasBase.map((l) => <tr key={l.id}><td>v{l.version}</td><td>{formato.fecha(l.inicio)}</td><td>{formato.fecha(l.fin)}</td><td>{l.acuerdo}</td><td className="small">{l.motivo}</td></tr>)}
                {f.lineasBase.length === 0 && <tr><td colSpan={5} className="text-muted">Sin línea base aprobada.</td></tr>}
              </tbody>
            </table>
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Historial" sub="Estados, avance y fin estimado · no se puede modificar">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Fecha y hora</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Detalle</th><th>Usuario</th></tr></thead>
            <tbody>
              {f.eventos.map((e) => <tr key={e.id}><td className="text-nowrap">{formato.lima(e.fecha)}</td><td>{e.tipo}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td>{e.usuario}</td></tr>)}
              {f.eventos.length === 0 && <tr><td colSpan={6} className="text-muted">Migrada de la plantilla: su historial anterior está en la auditoría de la carga.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {modal === 'seguimiento' && <Seguimiento a={a} bloqueadas={f.fechasBloqueadas} rq={rq} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('put', `/api/proyectos/actividades/${id}`, v, 'Seguimiento actualizado.')} />}
      {modal?.estado && <CambioEstado a={a} rq={rq} estado={modal.estado} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/proyectos/actividades/${id}/estado`, v, `Estado cambiado a ${modal.estado}.`)} />}
      {modal === 'escalar' && <Escalar a={a} onCerrar={() => setModal(null)} onGuardar={async (v) => {
        const r = await enviar('post', '/api/proyectos/escalar', { ...v, origen: id }, (x) => `Calificado como proyecto: se creó ${x.idProyecto}.`)
        if (r?.idProyecto) navigate(`/proyectos/${r.idProyecto}`)
      }} />}
    </>
  )
}

function Seguimiento({ a, bloqueadas, rq, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({
    nombre: a.nombre, grupo: a.grupo ?? '', dueno: a.dueno ?? '', inicioPlan: a.inicioPlan ?? '', finPlan: a.finPlan ?? '',
    inicioReal: a.inicioReal ?? '', finEstimado: a.finEstimado ?? '', motivoCambioFin: a.motivoCambioFin ?? '', finReal: a.finReal ?? '',
    horasPorCompletar: a.horasPorCompletar ?? '', pct: a.pctAvance == null ? '' : Math.round(a.pctAvance * 100), bloqueo: a.bloqueo ?? 'Ninguno',
    fechaEsperada: a.fechaEsperada ?? '', necesidad: a.necesidad ?? '',
  })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const finPlan = v.finPlan || a.finPlan
  const pasaLinea = v.finEstimado && finPlan && v.finEstimado > finPlan
  const n = (x) => (x === '' || x == null ? null : Number(x))
  return (
    <Formulario titulo={`Seguimiento de ${a.idActividad}`} ancho="modal-lg" onCerrar={onCerrar}
      onGuardar={() => onGuardar({
        nombre: v.nombre, grupo: v.grupo || null, dueno: v.dueno || null,
        inicioPlan: v.inicioPlan || null, finPlan: v.finPlan || null, inicioReal: v.inicioReal || null, finEstimado: v.finEstimado || null,
        motivoCambioFin: v.motivoCambioFin || null, finReal: v.finReal || null, horasPorCompletar: n(v.horasPorCompletar),
        pctAvance: v.pct === '' ? null : Number(v.pct) / 100, bloqueo: v.bloqueo || null,
        fechaEsperada: v.fechaEsperada || null, necesidad: v.necesidad || null,
      })}>
      <Campo l="Nombre" col="col-md-8"><input className="form-control" value={v.nombre} onChange={set('nombre')} /></Campo>
      <Campo l="Grupo" col="col-md-4"><input className="form-control" value={v.grupo} onChange={set('grupo')} /></Campo>
      <Campo l="Dueño del seguimiento" col="col-md-4"><input className="form-control" value={v.dueno} onChange={set('dueno')} /></Campo>
      <Campo l="Inicio planificado" col="col-md-4" ayuda={bloqueadas ? 'Bloqueado por la línea base' : null}>
        <input type="date" className="form-control" disabled={bloqueadas} value={v.inicioPlan} onChange={set('inicioPlan')} />
      </Campo>
      <Campo l="Fin planificado" col="col-md-4" ayuda={bloqueadas ? 'Bloqueado por la línea base' : null}>
        <input type="date" className="form-control" disabled={bloqueadas} value={v.finPlan} onChange={set('finPlan')} />
      </Campo>
      <Campo l="Inicio real" col="col-md-4"><input type="date" className="form-control" value={v.inicioReal} onChange={set('inicioReal')} /></Campo>
      <Campo l="Fin estimado (actual)" col="col-md-4"><input type="date" className="form-control" value={v.finEstimado} onChange={set('finEstimado')} /></Campo>
      <Campo l={pasaLinea ? 'Motivo del cambio de fin *' : 'Motivo del cambio de fin'} col="col-md-4" ayuda={pasaLinea ? 'El fin estimado pasa la línea base' : null}>
        <select className="form-select" required={pasaLinea} value={v.motivoCambioFin} onChange={set('motivoCambioFin')}>
          <option value="">—</option>
          {(cat['Motivo de reprogramación'] ?? []).map((c) => <option key={c.valor}>{c.valor}</option>)}
        </select>
      </Campo>
      <Campo l="Fin real" col="col-md-4"><input type="date" className="form-control" value={v.finReal} onChange={set('finReal')} /></Campo>
      <Campo l="Horas por completar" col="col-md-4"><input type="number" min="0" step="0.25" className="form-control" value={v.horasPorCompletar} onChange={set('horasPorCompletar')} /></Campo>
      <Campo l="% de avance" col="col-md-4"><input type="number" min="0" max="100" step="1" className="form-control" value={v.pct} onChange={set('pct')} /></Campo>
      <Campo l="Bloqueo" col="col-md-4">
        <select className="form-select" value={v.bloqueo} onChange={set('bloqueo')}>
          {(cat['Tipo de bloqueo'] ?? [{ valor: 'Ninguno' }]).map((c) => <option key={c.valor}>{c.valor}</option>)}
        </select>
      </Campo>
      {rq && <Campo l="Fecha esperada por el cliente" col="col-md-4"><input type="date" className="form-control" value={v.fechaEsperada} onChange={set('fechaEsperada')} /></Campo>}
      {rq && <Campo l="Necesidad"><textarea className="form-control" rows={2} value={v.necesidad} onChange={set('necesidad')} /></Campo>}
      <p className="col-12 small text-muted mb-0">La fecha de última actualización se registra sola. Sin actualización por más de los días del parámetro, la actividad entra en la agenda por excepción.</p>
    </Formulario>
  )
}

function CambioEstado({ a, rq, estado, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const hoy = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima' }).format(new Date())
  const [v, setV] = useState({ comentario: '', bloqueo: '', fecha: hoy, inicioPlan: a.inicioPlan ?? '', finPlan: a.finPlan ?? '', horasPorCompletar: a.horasPorCompletar ?? '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const conFecha = ['En curso', 'Terminada', 'En desarrollo', 'Entregado'].includes(estado)
  const exigeComentario = ['Cancelada', 'Rechazado'].includes(estado)
  return (
    <Formulario titulo={`${a.idActividad}: ${rq ? a.estadoRequerimiento : a.estado} → ${estado}`} boton={`Pasar a ${estado}`} onCerrar={onCerrar}
      onGuardar={() => onGuardar({
        estado, comentario: v.comentario || null, bloqueo: v.bloqueo || null, fecha: conFecha ? v.fecha : null,
        inicioPlan: v.inicioPlan || null, finPlan: v.finPlan || null, horasPorCompletar: v.horasPorCompletar === '' ? null : Number(v.horasPorCompletar),
      })}>
      {conFecha && (
        <Campo l={['Terminada', 'Entregado'].includes(estado) ? 'Fin real' : 'Inicio real'} col="col-md-6">
          <input type="date" className="form-control" required value={v.fecha} onChange={set('fecha')} />
        </Campo>
      )}
      {estado === 'Estimado' && (
        <Campo l="Horas estimadas *" col="col-md-6"><input type="number" min="0.25" step="0.25" className="form-control" required value={v.horasPorCompletar} onChange={set('horasPorCompletar')} /></Campo>
      )}
      {estado === 'Planificado' && (
        <>
          <Campo l="Inicio planificado *" col="col-md-6"><input type="date" className="form-control" required value={v.inicioPlan} onChange={set('inicioPlan')} /></Campo>
          <Campo l="Fin planificado *" col="col-md-6"><input type="date" className="form-control" required value={v.finPlan} onChange={set('finPlan')} /></Campo>
          <p className="col-12 small text-muted mb-0">Al planificar, estas fechas quedan como línea base del requerimiento; después solo cambia el fin estimado, con motivo.</p>
        </>
      )}
      {estado === 'Bloqueada' && (
        <Campo l="Tipo de bloqueo *" col="col-md-6">
          <select className="form-select" required value={v.bloqueo} onChange={set('bloqueo')}>
            <option value="">Elija…</option>
            {(cat['Tipo de bloqueo'] ?? []).filter((c) => c.valor !== 'Ninguno').map((c) => <option key={c.valor}>{c.valor}</option>)}
          </select>
        </Campo>
      )}
      <Campo l={exigeComentario ? 'Motivo *' : 'Comentario'}><textarea className="form-control" rows={2} required={exigeComentario} value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}

function Escalar({ a, onCerrar, onGuardar }) {
  const [v, setV] = useState({ nombre: a.nombre, justificacion: '', sponsor: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo={`Calificar ${a.idActividad} como proyecto`} boton="Crear proyecto" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ nombre: v.nombre, justificacion: v.justificacion, sponsor: v.sponsor || null })}>
      <p className="col-12 small text-muted mb-0">RF-TCK-14 y RN-21: decisión por envergadura de un responsable de frente. Se crea un PRY- en estado Propuesto vinculado a este requerimiento, que se cierra en el backlog.</p>
      <Campo l="Nombre del proyecto *"><input className="form-control" required value={v.nombre} onChange={set('nombre')} /></Campo>
      <Campo l="Justificación *"><textarea className="form-control" rows={3} required value={v.justificacion} onChange={set('justificacion')} /></Campo>
      <Campo l="Sponsor" col="col-md-6"><input className="form-control" value={v.sponsor} onChange={set('sponsor')} /></Campo>
    </Formulario>
  )
}
