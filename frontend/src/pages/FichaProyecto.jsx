import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { Cronograma, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { Avance, NuevoRequerimiento, TablaActividades, desvio, semDesvio } from './Proyectos.jsx'

/** Ficha del proyecto, backlog u operación (nivel 3): indicadores, cronograma, actividades, línea base e historial. */
export default function FichaProyecto() {
  const { id } = useParams()
  const navigate = useNavigate()
  const [f, setF] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)

  const cargar = useCallback(() => {
    api.get(`/api/proyectos/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/proyectos/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const p = f.fila
  const esProyecto = p.tipo === 'Proyecto'
  const listo = (msg) => {
    setModal(null)
    setError(null)
    setExito(msg)
    cargar()
  }
  const enviar = async (metodo, ruta, cuerpo, msg) => {
    try {
      const r = await api[metodo](ruta, cuerpo)
      listo(typeof msg === 'function' ? msg(r) : msg)
    } catch (e) {
      setError(e)
    }
  }

  // Versiones de la línea base: { version: [filas] }
  const versiones = {}
  for (const l of f.lineasBase) (versiones[l.version] ??= []).push(l)
  const migas = p.tipo === 'Backlog' ? '?vista=backlog' : p.tipo === 'Operación recurrente' ? '?vista=operacion' : ''

  return (
    <>
      <div className="migas">
        <Link to={`/proyectos${migas}`}>← Proyectos y backlog</Link>
        {esProyecto && <>{' · '}<Link to="/tableros/proyectos">Tablero de Proyectos Estratégicos</Link></>}
      </div>
      <h1 className="titulo">{p.idProyecto} · {p.nombre}</h1>
      <p className="q">
        {p.tipo} · {p.cliente ?? p.idCliente ?? 'sin cliente'} · {p.frente} · responsable {p.responsable ?? '—'} · estado <b>{p.estado}</b>
        {esProyecto && (p.lineaBaseAprobada ? ` · línea base v${p.versionLineaBase} aprobada en ${p.acuerdoLineaBase}` : ' · línea base sin aprobar')}
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="d-flex flex-wrap gap-2 mb-3">
        {f.puedeGestionar && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('editar')}>Editar datos</button>}
        {f.puedeGestionar && p.tipo !== 'Backlog' && p.estado !== 'Cerrado' && <button className="btn btn-sm btn-primary" onClick={() => setModal('actividad')}>Nueva actividad (ACT-)</button>}
        {p.tipo === 'Backlog' && op?.puedeRegistrarRequerimiento && p.estado !== 'Cerrado' && <button className="btn btn-sm btn-primary" onClick={() => setModal('rq')}>Nuevo requerimiento (RQ-)</button>}
        {f.puedeAprobar && esProyecto && !['Propuesto', 'Cerrado'].includes(p.estado) && (
          <button className={`btn btn-sm ${p.lineaBaseAprobada ? 'btn-outline-danger' : 'btn-success'}`} onClick={() => setModal('linea')}>
            {p.lineaBaseAprobada ? 'Cambiar línea base (acuerdo de comité)' : 'Aprobar línea base (acuerdo de comité)'}
          </button>
        )}
        {f.siguientes.map((e) => (
          <button key={e} className="btn btn-sm btn-outline-dark" onClick={() => setModal({ estado: e })}>→ {e}</button>
        ))}
      </div>

      <Tiles>
        <Tile l="Avance real vs esperado" v={formato.pct0(p.pctAvance)} s={p.pctEsperado == null || p.pctAvance == null ? 'n' : p.pctAvance >= p.pctEsperado ? 'g' : p.pctAvance >= p.pctEsperado - 0.1 ? 'a' : 'r'}
          sub={`Esperado según la línea base: ${formato.pct0(p.pctEsperado)} · ponderado por horas`} />
        <Tile l="Desvío de fin" v={desvio(p.diasDesvio)} s={semDesvio(p.diasDesvio)} sub={`Fin proyectado ${formato.fecha(p.finProyectado) || '—'} · línea base ${formato.fecha(p.finPlan) || '—'}`} />
        <Tile l="Horas plan / reales / por completar" v={<span style={{ fontSize: 18 }}>{formato.horas(p.horasPlanificadas)} / {formato.horas(p.horasReales)} / {formato.horas(p.horasPorCompletar)}</span>}
          sub="Plan = Cuadro de asignación · reales = Hoja de Tareas" />
        <Tile l="Horas de exceso" v={`${formato.horas(p.horasExceso)} h`} s={p.horasExceso > 0 ? 'r' : 'g'} sub="Reales + por completar − planificadas" />
        <Tile l="Actividades vencidas" v={p.actividadesVencidas} s={p.actividadesVencidas > 0 ? 'r' : 'g'} sub={`${p.actividadesAbiertas} abiertas de ${p.actividades} · ${p.actividadesBloqueadas} bloqueadas`}
          onClick={p.actividadesVencidas > 0 ? () => document.getElementById('actividades')?.scrollIntoView({ behavior: 'smooth' }) : undefined} />
      </Tiles>
      {p.alertas && <p className="small text-danger mt-2 mb-0">{p.alertas}</p>}

      <div className="row g-3 sec">
        <div className={p.decididoPor ? 'col-lg-6' : 'col-12'}>
          <Tarjeta titulo="Datos del proyecto">
            <Kv pares={[
              ['Cliente', p.cliente ? `${p.idCliente} · ${p.cliente}` : p.idCliente],
              ['Sponsor', p.sponsor],
              ['Responsable', p.responsable],
              ['Frente', p.frente],
              ['Inicio planificado (línea base)', formato.fecha(p.inicioPlan)],
              ['Fin planificado (línea base)', formato.fecha(p.finPlan)],
              ['OKR vinculado', p.okr],
              ['Descripción', p.descripcion],
              ['Última actualización', formato.fecha(p.fechaUltimaActualizacion)],
              ['Fuente', p.fuente],
            ]} />
          </Tarjeta>
        </div>
        {p.decididoPor && (
          <div className="col-lg-6">
            <Tarjeta titulo="Calificación como proyecto" sub="RF-TCK-14 · RN-21">
              <Kv pares={[
                ['Decidió', p.decididoPor],
                ['Fecha', formato.lima(p.fechaDecision)],
                ['Justificación', p.justificacion],
                ['Ticket de origen', p.idTicketOrigen ? <Link to={`/tickets/${p.idTicketOrigen}`}>{p.idTicketOrigen}</Link> : null],
                ['Requerimiento de origen', p.idRequerimientoOrigen ? <Link to={`/proyectos/actividades/${p.idRequerimientoOrigen}`}>{p.idRequerimientoOrigen}</Link> : null],
              ]} />
            </Tarjeta>
          </div>
        )}
      </div>

      <Seccion titulo="Cronograma: línea base frente a estimado" sub="RF-PRY-07 · las actividades vencidas en rojo · clic para ver la ficha">
        <Cronograma hoy={f.hoy} filas={[
          ...(p.inicioPlan ? [{ id: p.idProyecto, l: `${p.idProyecto} (proyecto)`, ini: p.inicioPlan, fin: p.finPlan, iniEst: p.inicioPlan, finEst: p.finProyectado ?? p.finPlan, s: semaforoSituacion(p.situacion) }] : []),
          ...f.actividades.map((a) => ({
            id: a.idActividad, l: `${a.idActividad} · ${a.nombre}`, sub: a.grupo, ini: a.inicioPlan, fin: a.finPlan,
            iniEst: a.inicioReal ?? a.inicioPlan, finEst: a.finProyectado, s: semaforoSituacion(a.situacion),
            onClick: () => navigate(`/proyectos/actividades/${a.idActividad}`),
          })),
        ]} />
      </Seccion>

      <Seccion titulo={p.tipo === 'Backlog' ? 'Requerimientos' : 'Actividades'} sub={`${f.actividades.length} · mismas fórmulas que PRY_Actividades`}>
        <div id="actividades" />
        <TablaActividades filas={f.actividades} onClick={(a) => navigate(`/proyectos/actividades/${a.idActividad}`)} />
      </Seccion>

      <Seccion titulo="Especialistas asignados" sub={`${f.asignaciones.length} filas del Cuadro de asignación con códigos de este proyecto · su suma de H/H es la hora planificada`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Especialista</th><th>Código</th><th>Detalle</th><th className="text-end">H/H estimada</th><th className="text-end">H/H consumidas</th><th>Plan</th><th>Estado</th><th>Situación</th></tr></thead>
            <tbody>
              {f.asignaciones.map((a) => (
                <tr key={a.idAsignacion} className="fila-click" onClick={() => navigate(`/asignaciones/${a.idAsignacion}`)}>
                  <td className="id">{a.idAsignacion}</td><td>{a.especialista}</td><td className="id">{a.codigoTrabajo}</td><td>{a.detalle}</td>
                  <td className="text-end">{formato.horas(a.hhEstimada)}</td><td className="text-end">{formato.horas(a.hhConsumidas)}</td>
                  <td className="small text-nowrap">{formato.fecha(a.fInicioPlan)} – {formato.fecha(a.fCierrePlan)}</td><td>{a.estado}</td>
                  <td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                </tr>
              ))}
              {f.asignaciones.length === 0 && <tr><td colSpan={9} className="text-muted">Aún no hay especialistas asignados. Se asignan en el Cuadro de asignación con el código de la actividad.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {esProyecto && (
        <Seccion titulo="Historial de líneas base" sub="RF-PRY-05 · cada cambio exige un acuerdo de comité y motivo; las versiones anteriores se conservan">
          {Object.keys(versiones).length === 0 && <p className="small text-muted">La línea base aún no se aprueba.</p>}
          {Object.entries(versiones).reverse().map(([ver, filas]) => {
            const cab = filas.find((x) => x.idElemento === p.idProyecto) ?? filas[0]
            return (
              <details key={ver} className="mb-2" open={Number(ver) === p.versionLineaBase}>
                <summary>
                  <b>v{ver}</b> · {cab.acuerdo ?? 'sin acuerdo'} · {cab.motivo} · {cab.usuario} · {formato.fechaHora(cab.fechaUtc)}
                  {Number(ver) === p.versionLineaBase && <Etiqueta s="g">vigente</Etiqueta>}
                </summary>
                <table className="table table-sm tabla mt-1">
                  <thead><tr><th>Elemento</th><th>Inicio</th><th>Fin</th><th>Motivo</th></tr></thead>
                  <tbody>
                    {filas.map((l) => <tr key={l.id}><td className="id">{l.idElemento}</td><td>{formato.fecha(l.inicio)}</td><td>{formato.fecha(l.fin)}</td><td className="small">{l.motivo}</td></tr>)}
                  </tbody>
                </table>
              </details>
            )
          })}
        </Seccion>
      )}

      <Seccion titulo="Historial" sub="Estados, línea base, fin estimado, avance y calificaciones · no se puede modificar">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Fecha y hora</th><th>Elemento</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Detalle</th><th>Usuario</th></tr></thead>
            <tbody>
              {f.eventos.map((e) => (
                <tr key={e.id}><td className="text-nowrap">{formato.lima(e.fecha)}</td><td className="id">{e.idActividad ?? p.idProyecto}</td><td>{e.tipo}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td>{e.usuario}</td></tr>
              ))}
              {f.eventos.length === 0 && <tr><td colSpan={7} className="text-muted">Migrado de la plantilla: su historial anterior está en la auditoría de la carga.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {modal === 'editar' && op && <EditarProyecto p={p} op={op} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('put', `/api/proyectos/${id}`, v, 'Datos guardados.')} />}
      {modal === 'actividad' && op && <NuevaActividad p={p} op={op} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/proyectos/${id}/actividades`, v, (r) => `Actividad ${r.idActividad} creada.`)} />}
      {modal === 'rq' && op && <NuevoRequerimiento op={op} clienteFijo={p.idCliente} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', '/api/proyectos/requerimientos', v, (r) => `Requerimiento ${r.idActividad} registrado.`)} />}
      {modal === 'linea' && <LineaBase p={p} actividades={f.actividades} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/proyectos/${id}/linea-base`, v, (r) => `Línea base v${r.version} guardada.`)} />}
      {modal?.estado && <EstadoProyecto p={p} estado={modal.estado} onCerrar={() => setModal(null)} onGuardar={(v) => enviar('post', `/api/proyectos/${id}/estado`, v, `Estado cambiado a ${modal.estado}.`)} />}
    </>
  )
}

function EditarProyecto({ p, op, onCerrar, onGuardar }) {
  const [v, setV] = useState({ nombre: p.nombre, idCliente: p.idCliente ?? '', sponsor: p.sponsor ?? '', responsable: p.responsable ?? '', inicioPlan: p.inicioPlan ?? '', finPlan: p.finPlan ?? '', okr: p.okr ?? '', descripcion: p.descripcion ?? '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  return (
    <Formulario titulo={`Editar ${p.idProyecto}`} ancho="modal-lg" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, tipo: p.tipo, idCliente: v.idCliente || null, inicioPlan: v.inicioPlan || null, finPlan: v.finPlan || null })}>
      <Campo l="Nombre *"><input className="form-control" required value={v.nombre} onChange={set('nombre')} /></Campo>
      {p.tipo === 'Proyecto' && (
        <Campo l="Cliente" col="col-md-6">
          <select className="form-select" value={v.idCliente} onChange={set('idCliente')}>
            <option value="">—</option>
            {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
          </select>
        </Campo>
      )}
      <Campo l="Sponsor" col="col-md-6"><input className="form-control" value={v.sponsor} onChange={set('sponsor')} /></Campo>
      <Campo l="Responsable" col="col-md-6">
        <input className="form-control" list="personas-ed" value={v.responsable} onChange={set('responsable')} />
        <datalist id="personas-ed">{op.personas.map((x) => <option key={x.idPersona} value={x.nombre} />)}</datalist>
      </Campo>
      <Campo l="OKR vinculado" col="col-md-6"><input className="form-control" value={v.okr} onChange={set('okr')} /></Campo>
      <Campo l="Inicio planificado" col="col-md-6" ayuda={p.lineaBaseAprobada ? 'Bloqueado: línea base aprobada' : null}>
        <input type="date" className="form-control" disabled={p.lineaBaseAprobada} value={v.inicioPlan} onChange={set('inicioPlan')} />
      </Campo>
      <Campo l="Fin planificado" col="col-md-6" ayuda={p.lineaBaseAprobada ? 'Bloqueado: línea base aprobada' : null}>
        <input type="date" className="form-control" disabled={p.lineaBaseAprobada} value={v.finPlan} onChange={set('finPlan')} />
      </Campo>
      <Campo l="Descripción"><textarea className="form-control" rows={2} value={v.descripcion} onChange={set('descripcion')} /></Campo>
    </Formulario>
  )
}

function NuevaActividad({ p, op, onCerrar, onGuardar }) {
  const [v, setV] = useState({ nombre: '', grupo: '', dueno: p.responsable ?? '', inicioPlan: '', finPlan: '', horasPorCompletar: '', acuerdo: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const conAcuerdo = p.tipo === 'Proyecto' && p.lineaBaseAprobada
  return (
    <Formulario titulo={`Nueva actividad en ${p.idProyecto}`} boton="Crear actividad" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, horasPorCompletar: v.horasPorCompletar === '' ? null : Number(v.horasPorCompletar), acuerdo: v.acuerdo || null })}>
      <Campo l="Actividad *"><input className="form-control" required value={v.nombre} onChange={set('nombre')} /></Campo>
      <Campo l="Grupo de actividades" col="col-md-6"><input className="form-control" value={v.grupo} onChange={set('grupo')} placeholder="Módulo X" /></Campo>
      <Campo l="Dueño del seguimiento" col="col-md-6">
        <input className="form-control" list="personas-act" value={v.dueno} onChange={set('dueno')} />
        <datalist id="personas-act">{op.personas.map((x) => <option key={x.idPersona} value={x.nombre} />)}</datalist>
      </Campo>
      <Campo l="Inicio planificado *" col="col-md-6"><input type="date" className="form-control" required value={v.inicioPlan} onChange={set('inicioPlan')} /></Campo>
      <Campo l="Fin planificado *" col="col-md-6"><input type="date" className="form-control" required value={v.finPlan} onChange={set('finPlan')} /></Campo>
      <Campo l="Horas por completar" col="col-md-6" ayuda="Estimación inicial; las horas planificadas salen del Cuadro de asignación">
        <input type="number" min="0" step="0.25" className="form-control" value={v.horasPorCompletar} onChange={set('horasPorCompletar')} />
      </Campo>
      {conAcuerdo && <Campo l="Acuerdo de comité *" col="col-md-6" ayuda="La línea base está aprobada (RF-PRY-05)"><input className="form-control" required value={v.acuerdo} onChange={set('acuerdo')} placeholder="ACU-PRY-002" /></Campo>}
    </Formulario>
  )
}

function LineaBase({ p, actividades, onCerrar, onGuardar }) {
  const cambio = p.lineaBaseAprobada
  const [v, setV] = useState({ acuerdo: '', motivo: '', inicioPlan: p.inicioPlan ?? '', finPlan: p.finPlan ?? '' })
  const [acts, setActs] = useState(() => Object.fromEntries(actividades.map((a) => [a.idActividad, { inicioPlan: a.inicioPlan ?? '', finPlan: a.finPlan ?? '' }])))
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const setA = (id, k) => (e) => setActs({ ...acts, [id]: { ...acts[id], [k]: e.target.value } })
  const guardar = () => onGuardar({
    acuerdo: v.acuerdo, motivo: v.motivo || null, inicioPlan: v.inicioPlan || null, finPlan: v.finPlan || null,
    actividades: actividades
      .filter((a) => acts[a.idActividad].inicioPlan !== (a.inicioPlan ?? '') || acts[a.idActividad].finPlan !== (a.finPlan ?? ''))
      .map((a) => ({ idActividad: a.idActividad, inicioPlan: acts[a.idActividad].inicioPlan || null, finPlan: acts[a.idActividad].finPlan || null })),
  })
  return (
    <Formulario titulo={cambio ? `Cambiar la línea base de ${p.idProyecto} (v${p.versionLineaBase} → v${p.versionLineaBase + 1})` : `Aprobar la línea base de ${p.idProyecto}`}
      boton={cambio ? 'Guardar nueva línea base' : 'Aprobar línea base'} ancho="modal-xl" onCerrar={onCerrar} onGuardar={guardar}>
      <p className="col-12 small text-muted mb-0">
        {cambio
          ? 'RF-PRY-05: el cambio exige el acuerdo de comité y el motivo. Se guarda una nueva versión completa; la anterior se conserva en el historial.'
          : 'RF-PRY-01: al aprobar, las fechas planificadas del proyecto y de sus actividades quedan bloqueadas y el proyecto puede pasar a En ejecución.'}
      </p>
      <Campo l="Acuerdo de comité *" col="col-md-4" ayuda="Debe estar registrado en Comités y acuerdos"><input className="form-control" required value={v.acuerdo} onChange={set('acuerdo')} placeholder="ACU-PRY-003" /></Campo>
      <Campo l={cambio ? 'Motivo *' : 'Motivo'} col="col-md-8"><input className="form-control" required={cambio} value={v.motivo} onChange={set('motivo')} placeholder={cambio ? 'Cambio de alcance aprobado en comité' : 'Aprobación de la línea base'} /></Campo>
      <Campo l="Inicio planificado del proyecto *" col="col-md-4"><input type="date" className="form-control" required value={v.inicioPlan} onChange={set('inicioPlan')} /></Campo>
      <Campo l="Fin planificado del proyecto *" col="col-md-4"><input type="date" className="form-control" required value={v.finPlan} onChange={set('finPlan')} /></Campo>
      <div className="col-12">
        <table className="table table-sm tabla mb-0">
          <thead><tr><th>Actividad</th><th>Estado</th><th>Inicio planificado</th><th>Fin planificado</th><th>Fin estimado</th></tr></thead>
          <tbody>
            {actividades.map((a) => (
              <tr key={a.idActividad}>
                <td><span className="id">{a.idActividad}</span> {a.nombre}</td>
                <td className="small">{a.estado}</td>
                <td><input type="date" className="form-control form-control-sm" value={acts[a.idActividad].inicioPlan} onChange={setA(a.idActividad, 'inicioPlan')} /></td>
                <td><input type="date" className="form-control form-control-sm" value={acts[a.idActividad].finPlan} onChange={setA(a.idActividad, 'finPlan')} /></td>
                <td className="small">{formato.fecha(a.finEstimado)}</td>
              </tr>
            ))}
            {actividades.length === 0 && <tr><td colSpan={5} className="text-muted">El proyecto aún no tiene actividades.</td></tr>}
          </tbody>
        </table>
      </div>
    </Formulario>
  )
}

function EstadoProyecto({ p, estado, onCerrar, onGuardar }) {
  const [v, setV] = useState({ comentario: '', acuerdo: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const exigeComentario = ['Suspendido', 'Cerrado'].includes(estado)
  return (
    <Formulario titulo={`${p.idProyecto}: ${p.estado} → ${estado}`} boton={`Pasar a ${estado}`} onCerrar={onCerrar}
      onGuardar={() => onGuardar({ estado, comentario: v.comentario || null, acuerdo: v.acuerdo || null })}>
      {estado === 'Aprobado' && <Campo l="Acuerdo de comité o decisión" col="col-md-6"><input className="form-control" value={v.acuerdo} onChange={set('acuerdo')} placeholder="ACU-PRY-003" /></Campo>}
      {estado === 'En ejecución' && p.tipo === 'Proyecto' && !p.lineaBaseAprobada && (
        <p className="col-12 text-danger small mb-0">Este proyecto no tiene línea base aprobada: la plataforma no lo dejará pasar a En ejecución (RF-PRY-01).</p>
      )}
      <Campo l={exigeComentario ? 'Motivo *' : 'Comentario'}><textarea className="form-control" rows={2} required={exigeComentario} value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}
