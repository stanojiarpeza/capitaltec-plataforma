import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { ahoraLimaInput, formato, useCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'
import { Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { semSla, textoSla } from './Tickets.jsx'

/** P-09 · Ficha del ticket (nivel 3): fechas canónicas, SLA consumido, pausas, Hoja de Tareas, vínculos e historial. */
export default function FichaTicket() {
  const { id } = useParams()
  const [f, setF] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null)
  const { usuario } = useAuth()

  const cargar = useCallback(() => {
    api.get(`/api/tickets/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/tickets/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const t = f.fila
  const listo = (msg) => {
    setModal(null)
    setExito(msg)
    setError(null)
    cargar()
  }
  const accion = async (ruta, cuerpo, msg) => {
    try {
      await api.post(`/api/tickets/${id}/${ruta}`, cuerpo)
      listo(msg)
    } catch (e) {
      setError(e)
    }
  }
  const m = t.slaAtencion

  return (
    <>
      <div className="migas"><Link to="/tickets">← Mesa de ayuda</Link></div>
      <h1 className="titulo">{t.idTicket} · {t.descripcion}</h1>
      <p className="q">
        {t.cliente} ({t.ventanaServicio}) · {t.tipoTicket ?? 'sin calificar'} · {t.prioridad ?? 'sin prioridad'} · {t.frente ?? 'sin frente'} · estado <b>{t.estado}</b>
        {t.reaperturas > 0 ? ` · reabierto ${t.reaperturas} ${t.reaperturas === 1 ? 'vez' : 'veces'}` : ''}
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="d-flex flex-wrap gap-2 mb-3">
        {f.puedeGestionar && t.estado !== 'Cerrado' && t.estado !== 'Cancelado' && (
          <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('clasificar')}>{t.prioridad ? 'Reclasificar' : 'Clasificar'}</button>
        )}
        {f.puedeGestionar && t.abierto && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('derivar')}>Derivar</button>}
        {f.puedeGestionar && ['Clasificado', 'Asignado', 'En atención', 'Reabierto'].includes(t.estado) && (
          <button className="btn btn-sm btn-primary" onClick={() => setModal('asignar')}>Asignar especialistas</button>
        )}
        {(f.puedeGestionar || f.esEjecutor) && !t.fechaAcuse && t.abierto && (
          <button className="btn btn-sm btn-outline-secondary" onClick={() => setModal('acuse')}>Registrar acuse</button>
        )}
        {f.siguientes.filter((e) => e !== 'Clasificado' && e !== 'Asignado').map((e) => (
          <button key={e} className={`btn btn-sm ${e === 'Cancelado' ? 'btn-outline-danger' : 'btn-outline-dark'}`} onClick={() => setModal({ estado: e })}>
            → {e}
          </button>
        ))}
        {(f.puedeGestionar || f.esEjecutor) && t.abierto && <button className="btn btn-sm btn-outline-secondary" onClick={() => setModal('pausa')}>Registrar pausa</button>}
        {f.puedeGestionar && <button className="btn btn-sm btn-outline-secondary" onClick={() => setModal('compromiso')}>Fecha comprometida</button>}
        {(f.puedeGestionar || f.esEjecutor) && <button className="btn btn-sm btn-outline-secondary" onClick={() => setModal('seguridad')}>Seguridad</button>}
        {(f.puedeGestionar || f.esEjecutor) && <button className="btn btn-sm btn-outline-secondary" onClick={() => setModal('vinculo')}>Vincular ítem</button>}
        {f.puedeGestionar && t.tipoTicket === 'Requerimiento' && !f.vinculos.some((v) => v.tipoItem === 'Requerimiento') && (
          <button className="btn btn-sm btn-outline-success" onClick={() => setModal('backlog')}>Pasar al backlog del cliente (RQ-)</button>
        )}
        {usuario.roles.includes('LiderFrente') && !f.vinculos.some((v) => v.tipoItem === 'Proyecto') && (
          <button className="btn btn-sm btn-outline-success" onClick={() => setModal('proyecto')}>Calificar como proyecto</button>
        )}
      </div>

      <Tiles>
        <Tile l="SLA de atención" v={m ? (m.pct == null ? m.resultado : `${Math.round(m.pct * 100)} %`) : '—'} s={semSla(m)}
          sub={m ? `${m.tipo} ${m.idSla} · ${formato.horas(m.valorHoras)} h ${m.calendario} · ${m.resultado}` : 'Se asigna al clasificar'} />
        <Tile l="Fecha objetivo (no editable)" v={<span style={{ fontSize: 17 }}>{m ? formato.lima(m.fechaObjetivo) : '—'}</span>} sub="Recepción + compromiso en su calendario (RN-04)" />
        <Tile l="Horas hasta atención" v={t.horasHastaAtencion == null ? (m?.horasTranscurridas == null ? '—' : `${formato.horas(m.horasTranscurridas)} h`) : `${formato.horas(t.horasHastaAtencion)} h`}
          sub={`Pausas descontadas: ${formato.horas(t.horasPausaDescontadas)} h${t.horasPausaNoDescontadas ? ` · no descontadas: ${formato.horas(t.horasPausaNoDescontadas)} h` : ''}`} />
        <Tile l="Horas-hombre registradas" v={`${formato.horas(t.hhRegistradas)} h`} sub="Hoja de Tareas con este código" />
        <Tile l="Alertas" v={t.alertas.length} s={t.alertas.length ? 'r' : 'g'} sub={t.alertas.join(' ') || 'Sin alertas'} />
      </Tiles>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Fechas canónicas" sub="Hora de Lima · el registro es automático y no se edita">
            <Kv pares={[
              ['Recepción', formato.lima(t.fechaRecepcion)],
              ['Registro', formato.lima(t.fechaRegistro)],
              ['Calificación', formato.lima(t.fechaCalificacion)],
              ['Derivación', formato.lima(t.fechaDerivacion)],
              ['Asignación', formato.lima(t.fechaAsignacion)],
              ['Acuse de recibo', formato.lima(t.fechaAcuse)],
              ['Inicio de atención', formato.lima(t.fechaInicioAtencion)],
              ['Atención', formato.lima(t.fechaAtencion)],
              ['Cierre', formato.lima(t.fechaCierre)],
              ['Comprometida original', formato.lima(t.fechaComprometidaOriginal)],
              ['Comprometida vigente', t.fechaComprometidaVigente ? `${formato.lima(t.fechaComprometidaVigente)} · ${t.reprogramaciones} reprogramaciones` : ''],
            ]} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Consumo de SLA por compromiso" sub="Contractual según la ventana del contrato; interno siempre en horas calendario (RF-SLA-02)">
            <table className="table table-sm tabla mb-2">
              <thead><tr><th>Compromiso</th><th>ID</th><th className="text-end">Valor</th><th className="text-end">Transcurrido</th><th>Resultado</th></tr></thead>
              <tbody>
                {[['Atención · contractual', t.slaContractual], ['Atención · interno', t.slaInternoAtencion], ['Acuse · interno', t.slaAcuse], ['Asignación · interno', t.slaAsignacion]].map(([n, x]) => (
                  <tr key={n}>
                    <td>{n}</td>
                    <td className="id">{x?.idSla ?? '—'}</td>
                    <td className="text-end text-nowrap">{x ? `${formato.horas(x.valorHoras)} h ${x.calendario}` : ''}</td>
                    <td className="text-end">{x?.horasTranscurridas == null ? '' : `${formato.horas(x.horasTranscurridas)} h`}</td>
                    <td><Etiqueta s={semSla(x)}>{x ? textoSla(x) : 'Sin compromiso'}</Etiqueta></td>
                  </tr>
                ))}
              </tbody>
            </table>
            <Kv pares={[
              ['Dueño del seguimiento', t.duenoSeguimiento],
              ['Ejecutor', t.ejecutor],
              ['Solicitante', `${t.solicitante} · ${t.canal}`],
              ['Registrado por', t.registradoPor],
              ['Categoría', t.categoria],
              ['Impacto × urgencia', t.impacto ? `${t.impacto} × ${t.urgencia} → ${t.prioridad}` : ''],
              ['Bloqueo', t.bloqueo],
              ['Horas en el estado actual', t.horasEnEstado == null ? '' : `${formato.horas(t.horasEnEstado)} h${t.horasMaximasEstado ? ` (máximo ${formato.horas(t.horasMaximasEstado)} h)` : ''}`],
              ['Posible incidente de seguridad', t.posibleIncidenteSeguridad ? `Sí · hallazgo ${t.idHallazgo ?? 'sin vincular'}` : 'No'],
              ['Bolsa mensual del cliente', 'Se calcula en el MVP 4 (MOD-11)'],
            ]} />
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Pausas" sub="Solo se descuentan del SLA las permitidas por contrato o regla interna y con motivo (RN-05)">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Inicio</th><th>Fin</th><th>Horas</th><th>Motivo</th><th>¿Permitida?</th><th>Comentario</th><th>Usuario</th><th /></tr></thead>
            <tbody>
              {f.pausas.map((p) => (
                <tr key={p.id}>
                  <td>{formato.lima(p.inicio)}</td>
                  <td>{p.fin ? formato.lima(p.fin) : p.horasRegistradas ? '' : <span className="text-warning">En curso</span>}</td>
                  <td>{p.horasRegistradas != null ? `${formato.horas(p.horasRegistradas)} h` : ''}</td>
                  <td>{p.motivo ?? <span className="text-danger">Sin motivo</span>}</td>
                  <td>{p.permitida ? 'Sí' : 'No'}</td>
                  <td>{p.comentario}</td>
                  <td>{p.usuario}</td>
                  <td>{!p.fin && p.horasRegistradas == null && (f.puedeGestionar || f.esEjecutor) && (
                    <button className="btn btn-sm btn-link p-0" onClick={() => accion(`pausas/${p.id}/finalizar`, { fecha: null }, 'Pausa finalizada.')}>Finalizar ahora</button>
                  )}</td>
                </tr>
              ))}
              {f.pausas.length === 0 && <tr><td colSpan={8} className="text-muted">Sin pausas.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Cuadro de asignación" sub="Asignaciones creadas al asignar el ticket (RF-TCK-05)">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>ID</th><th>Especialista</th><th className="text-end">H/H est.</th><th className="text-end">Consumidas</th><th>Estado</th><th>Situación</th></tr></thead>
              <tbody>
                {f.asignaciones.map((a) => (
                  <tr key={a.idAsignacion}>
                    <td><Link to={`/asignaciones/${a.idAsignacion}`} className="id">{a.idAsignacion}</Link></td>
                    <td>{a.especialista}</td><td className="text-end">{formato.horas(a.hhEstimada)}</td><td className="text-end">{formato.horas(a.hhConsumidas)}</td>
                    <td>{a.estado}</td><td><Etiqueta s={semaforoSituacion(a.situacion)}>{a.situacion}</Etiqueta></td>
                  </tr>
                ))}
                {f.asignaciones.length === 0 && <tr><td colSpan={6} className="text-muted">Sin asignaciones.</td></tr>}
              </tbody>
            </table>
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Ítems relacionados" sub="RF-TCK-12">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Tipo</th><th>ID</th><th>Nota</th><th>Usuario</th></tr></thead>
              <tbody>
                {f.vinculos.map((v) => (
                  <tr key={v.id}>
                    <td>{v.tipoItem}</td>
                    <td className="id">
                      {v.tipoItem === 'Proyecto' ? <Link to={`/proyectos/${v.idItem}`}>{v.idItem}</Link>
                        : /^(RQ|ACT)-/.test(v.idItem) ? <Link to={`/proyectos/actividades/${v.idItem}`}>{v.idItem}</Link> : v.idItem}
                    </td>
                    <td>{v.nota}</td><td>{v.usuario}</td>
                  </tr>
                ))}
                {f.vinculos.length === 0 && <tr><td colSpan={4} className="text-muted">Sin vínculos.</td></tr>}
              </tbody>
            </table>
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Registros de la Hoja de Tareas" sub={`${f.registros.length} registros con el código ${t.idTicket}`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Fecha</th><th>Especialista</th><th>Detalle</th><th className="text-end">H/H</th><th>Comentarios</th></tr></thead>
            <tbody>
              {f.registros.map((r) => (
                <tr key={r.id} className={r.anulado ? 'inactivo' : ''}><td className="id">{r.idHt}</td><td>{formato.fecha(r.fecha)}</td><td>{r.especialista}</td><td>{r.detalle}</td><td className="text-end">{formato.horas(r.horas)}</td><td>{r.comentarios}</td></tr>
              ))}
              {f.registros.length === 0 && <tr><td colSpan={6} className="text-muted">Aún no hay horas registradas con este código.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Historial" sub="Estados, derivaciones, asignaciones, pausas y compromisos · no se puede modificar">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Fecha y hora</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Detalle</th><th>Usuario</th></tr></thead>
            <tbody>
              {f.eventos.map((e) => (
                <tr key={e.id}><td className="text-nowrap">{formato.lima(e.fecha)}</td><td>{e.tipo}</td><td>{e.antes}</td><td>{e.despues}</td><td>{e.detalle}</td><td>{e.usuario}</td></tr>
              ))}
              {f.eventos.length === 0 && <tr><td colSpan={6} className="text-muted">Ticket migrado de la plantilla: su historial anterior está en la auditoría de la carga.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {modal === 'clasificar' && <Clasificar t={t} op={op} onCerrar={() => setModal(null)} onGuardar={(v) => accion('clasificar', v, 'Ticket clasificado: prioridad y fecha objetivo calculadas.')} />}
      {modal === 'derivar' && <Derivar t={t} onCerrar={() => setModal(null)} onGuardar={(v) => accion('derivar', v, 'Ticket derivado.')} />}
      {modal === 'asignar' && op && <Asignar t={t} op={op} onCerrar={() => setModal(null)} onGuardar={(v) => accion('asignar', v, 'Ticket asignado: se creó la fila en el Cuadro de asignación.')} />}
      {modal === 'acuse' && <UnaFecha titulo="Acuse de recibo" ayuda="Primera respuesta válida comunicada al cliente." onCerrar={() => setModal(null)} onGuardar={(fecha) => accion('acuse', { fecha }, 'Acuse registrado.')} />}
      {modal === 'pausa' && <Pausa onCerrar={() => setModal(null)} onGuardar={(v) => accion('pausas', v, 'Pausa registrada.')} />}
      {modal === 'compromiso' && <Compromiso t={t} onCerrar={() => setModal(null)} onGuardar={(v) => accion('compromiso', v, 'Fecha comprometida registrada.')} />}
      {modal === 'seguridad' && <Seguridad t={t} onCerrar={() => setModal(null)} onGuardar={(v) => accion('seguridad', v, 'Marca de seguridad actualizada.')} />}
      {modal === 'vinculo' && <Vinculo onCerrar={() => setModal(null)} onGuardar={(v) => accion('vinculos', v, 'Vínculo agregado.')} />}
      {modal === 'backlog' && <PasarBacklog t={t} onCerrar={() => setModal(null)} onGuardar={async (v) => {
        try { const r = await api.post(`/api/proyectos/desde-ticket/${id}/requerimiento`, v); listo(`Requerimiento ${r.idActividad} registrado en el backlog ${r.idProyecto}.`) } catch (e) { setError(e) }
      }} />}
      {modal === 'proyecto' && <CalificarProyecto t={t} onCerrar={() => setModal(null)} onGuardar={async (v) => {
        try { const r = await api.post('/api/proyectos/escalar', { ...v, origen: id }); listo(`Calificado como proyecto: se creó ${r.idProyecto} en estado Propuesto.`) } catch (e) { setError(e) }
      }} />}
      {modal?.estado && <CambioEstado estado={modal.estado} t={t} usuario={op?.usuario} onCerrar={() => setModal(null)} onGuardar={(v) => accion('estado', v, `Estado cambiado a ${modal.estado}.`)} />}
    </>
  )
}

// ---------------------------------------------------------------- modales

function Formulario({ titulo, onCerrar, onGuardar, children, boton = 'Guardar' }) {
  return (
    <Modal titulo={titulo} ancho="" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-modal" className="btn btn-primary">{boton}</button></>}>
      <form id="form-modal" className="row g-3" onSubmit={(e) => { e.preventDefault(); onGuardar() }}>{children}</form>
    </Modal>
  )
}

function Campo({ l, children, col = 'col-12' }) {
  return (<div className={col}><label className="form-label small fw-semibold">{l}</label>{children}</div>)
}

function Clasificar({ t, op, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({ tipoTicket: t.tipoTicket ?? '', categoria: t.categoria ?? '', impacto: t.impacto ?? '', urgencia: t.urgencia ?? '', frente: t.frente ?? '', origen: t.origen ?? '', servicio: t.servicio ?? '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const sel = (k, c) => (
    <select className="form-select" required value={v[k]} onChange={set(k)}>
      <option value="" />
      {(cat[c] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
    </select>
  )
  return (
    <Formulario titulo={`Clasificar ${t.idTicket}`} onCerrar={onCerrar} onGuardar={() => onGuardar({ ...v, frente: v.frente || null, origen: v.origen || null, servicio: v.servicio || null })}>
      <Campo l="Tipo de ticket *" col="col-6">{sel('tipoTicket', 'Tipo de ticket')}</Campo>
      <Campo l="Categoría *" col="col-6"><input className="form-control" required value={v.categoria} onChange={set('categoria')} placeholder="Base de datos, red, módulo…" /></Campo>
      <Campo l="Impacto *" col="col-6">{sel('impacto', 'Impacto')}</Campo>
      <Campo l="Urgencia *" col="col-6">{sel('urgencia', 'Urgencia')}</Campo>
      <Campo l="Frente" col="col-6">
        <select className="form-select" value={v.frente} onChange={set('frente')}>
          <option value="">Sin cambio</option><option>Infraestructura</option><option>Mantenimiento y Soporte</option>
        </select>
      </Campo>
      <Campo l="Producto – cliente" col="col-6">
        <select className="form-select" value={v.servicio} onChange={set('servicio')}>
          <option value="" />
          {(op?.servicios ?? []).filter((s) => s.idCliente === t.idCliente).map((s) => <option key={s.nombre}>{s.nombre}</option>)}
        </select>
      </Campo>
      <p className="small text-muted mb-0">La prioridad la calcula la matriz impacto × urgencia y la fecha objetivo sale del compromiso SLA aplicable; si cambia la prioridad, se recalcula y queda en la auditoría (RF-SLA-01).</p>
    </Formulario>
  )
}

function Derivar({ t, onCerrar, onGuardar }) {
  const [v, setV] = useState({ frente: t.frente === 'Infraestructura' ? 'Mantenimiento y Soporte' : 'Infraestructura', comentario: '' })
  return (
    <Formulario titulo={`Derivar ${t.idTicket}`} onCerrar={onCerrar} onGuardar={() => onGuardar(v)}>
      <Campo l="Frente *">
        <select className="form-select" value={v.frente} onChange={(e) => setV({ ...v, frente: e.target.value })}><option>Infraestructura</option><option>Mantenimiento y Soporte</option></select>
      </Campo>
      <Campo l="Comentario"><input className="form-control" value={v.comentario} onChange={(e) => setV({ ...v, comentario: e.target.value })} /></Campo>
      <p className="small text-muted mb-0">Infraestructura la asigna Luis Moreno; el resto, Luigi Limaylla. La derivación registra quién y cuándo (RF-TCK-04).</p>
    </Formulario>
  )
}

function Asignar({ t, op, onCerrar, onGuardar }) {
  const resp = op.responsables.find((r) => r.frente === t.frente)?.nombre ?? op.usuario
  const [v, setV] = useState({ especialistas: t.idEjecutor ? [t.idEjecutor] : [], idEjecutor: t.idEjecutor ?? '', duenoSeguimiento: t.duenoSeguimiento ?? resp, hhEstimada: '', servicio: t.servicio ?? '', comentario: '' })
  const toggle = (id) => {
    const lista = v.especialistas.includes(id) ? v.especialistas.filter((x) => x !== id) : [...v.especialistas, id]
    setV({ ...v, especialistas: lista, idEjecutor: lista.includes(v.idEjecutor) ? v.idEjecutor : lista[0] ?? '' })
  }
  return (
    <Formulario titulo={`Asignar ${t.idTicket}`} onCerrar={onCerrar} onGuardar={() => onGuardar({ ...v, hhEstimada: Number(v.hhEstimada), servicio: v.servicio || null })}>
      <Campo l="Especialistas *">
        <div className="border rounded p-2" style={{ maxHeight: 180, overflow: 'auto' }}>
          {op.especialistas.map((p) => (
            <div className="form-check" key={p.idPersona}>
              <input className="form-check-input" type="checkbox" id={`e-${p.idPersona}`} checked={v.especialistas.includes(p.idPersona)} onChange={() => toggle(p.idPersona)} />
              <label className="form-check-label small" htmlFor={`e-${p.idPersona}`}>{p.nombre} · {p.frente}</label>
            </div>
          ))}
        </div>
      </Campo>
      <Campo l="Ejecutor principal *" col="col-6">
        <select className="form-select" required value={v.idEjecutor} onChange={(e) => setV({ ...v, idEjecutor: e.target.value })}>
          <option value="" />
          {op.especialistas.filter((p) => v.especialistas.includes(p.idPersona)).map((p) => <option key={p.idPersona} value={p.idPersona}>{p.nombre}</option>)}
        </select>
      </Campo>
      <Campo l="Dueño del seguimiento *" col="col-6"><input className="form-control" required value={v.duenoSeguimiento} onChange={(e) => setV({ ...v, duenoSeguimiento: e.target.value })} /></Campo>
      <Campo l="H/H estimadas (por especialista) *" col="col-6"><input type="number" min="0.25" step="0.25" className="form-control" required value={v.hhEstimada} onChange={(e) => setV({ ...v, hhEstimada: e.target.value })} /></Campo>
      <Campo l="Producto – cliente *" col="col-6">
        <select className="form-select" required value={v.servicio} onChange={(e) => setV({ ...v, servicio: e.target.value })}>
          <option value="" />
          {op.servicios.filter((s) => s.idCliente === t.idCliente).map((s) => <option key={s.nombre}>{s.nombre}</option>)}
        </select>
      </Campo>
      <Campo l="Comentario"><input className="form-control" value={v.comentario} onChange={(e) => setV({ ...v, comentario: e.target.value })} /></Campo>
      <p className="col-12 small text-muted mb-0">Se crea una fila en el Cuadro de asignación por especialista, con cierre planificado en la fecha objetivo del SLA (RF-TCK-05).</p>
    </Formulario>
  )
}

function UnaFecha({ titulo, ayuda, onCerrar, onGuardar }) {
  const [fecha, setFecha] = useState(ahoraLimaInput())
  return (
    <Formulario titulo={titulo} onCerrar={onCerrar} onGuardar={() => onGuardar(fecha)}>
      <Campo l="Fecha y hora (Lima) *"><input type="datetime-local" className="form-control" required value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
      <p className="small text-muted mb-0">{ayuda}</p>
    </Formulario>
  )
}

function Pausa({ onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({ inicio: ahoraLimaInput(), fin: '', motivo: '', permitida: true, comentario: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value })
  return (
    <Formulario titulo="Registrar pausa" onCerrar={onCerrar} onGuardar={() => onGuardar({ ...v, fin: v.fin || null, motivo: v.motivo || null })}>
      <Campo l="Inicio *" col="col-6"><input type="datetime-local" className="form-control" required value={v.inicio} onChange={set('inicio')} /></Campo>
      <Campo l="Fin (vacío si sigue en pausa)" col="col-6"><input type="datetime-local" className="form-control" value={v.fin} onChange={set('fin')} /></Campo>
      <Campo l="Motivo">
        <select className="form-select" value={v.motivo} onChange={set('motivo')}>
          <option value="">(sin motivo: genera alerta y no se descuenta)</option>
          {(cat['Motivo de pausa'] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
        </select>
      </Campo>
      <div className="col-12 form-check ms-2">
        <input id="perm" type="checkbox" className="form-check-input" checked={v.permitida} onChange={set('permitida')} />
        <label htmlFor="perm" className="form-check-label small">Permitida por el contrato o la regla interna</label>
      </div>
      <Campo l="Comentario"><input className="form-control" value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}

function Compromiso({ t, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const primera = !t.fechaComprometidaOriginal
  const [v, setV] = useState({ fecha: '', motivo: '', aprobador: '', comunicado: false })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value })
  return (
    <Formulario titulo={primera ? 'Fecha comprometida original' : 'Reprogramar la fecha comprometida'} onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, motivo: v.motivo || null, aprobador: v.aprobador || null })}>
      <Campo l="Fecha y hora (Lima) *"><input type="datetime-local" className="form-control" required value={v.fecha} onChange={set('fecha')} /></Campo>
      {!primera && (
        <>
          <Campo l="Motivo *" col="col-6">
            <select className="form-select" required value={v.motivo} onChange={set('motivo')}>
              <option value="" />
              {(cat['Motivo de reprogramación'] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
            </select>
          </Campo>
          <Campo l="Aprobador *" col="col-6"><input className="form-control" required value={v.aprobador} onChange={set('aprobador')} /></Campo>
        </>
      )}
      <div className="col-12 form-check ms-2">
        <input id="com" type="checkbox" className="form-check-input" checked={v.comunicado} onChange={set('comunicado')} />
        <label htmlFor="com" className="form-check-label small">Se comunicó al cliente</label>
      </div>
      <p className="small text-muted mb-0">La fecha original nunca cambia; el cumplimiento se mide contra la original y contra la vigente por separado (RF-SLA-06).</p>
    </Formulario>
  )
}

function Seguridad({ t, onCerrar, onGuardar }) {
  const [v, setV] = useState({ posible: t.posibleIncidenteSeguridad, idHallazgo: t.idHallazgo ?? '' })
  return (
    <Formulario titulo="Posible incidente de seguridad" onCerrar={onCerrar} onGuardar={() => onGuardar(v)}>
      <div className="col-12 form-check ms-2">
        <input id="pos" type="checkbox" className="form-check-input" checked={v.posible} onChange={(e) => setV({ ...v, posible: e.target.checked })} />
        <label htmlFor="pos" className="form-check-label">Es un posible incidente de seguridad de la información</label>
      </div>
      <Campo l="ID del hallazgo (ITM-)"><input className="form-control" value={v.idHallazgo} onChange={(e) => setV({ ...v, idHallazgo: e.target.value })} placeholder="ITM-0004" /></Campo>
      <p className="small text-muted mb-0">Sin hallazgo vinculado se genera una alerta para Calidad y Mejora Continua (RF-TCK-11).</p>
    </Formulario>
  )
}

// RF-TCK-13: el requerimiento entra al backlog BKL- de su cliente
function PasarBacklog({ t, onCerrar, onGuardar }) {
  const [v, setV] = useState({ nombre: t.descripcion.slice(0, 300), necesidad: '', fechaEsperada: '' })
  return (
    <Formulario titulo={`${t.idTicket} → backlog de ${t.idCliente}`} boton="Registrar requerimiento" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ nombre: v.nombre, necesidad: v.necesidad, fechaEsperada: v.fechaEsperada || null })}>
      <p className="col-12 small text-muted mb-0">Se crea un requerimiento RQ- en el backlog BKL-{t.idCliente} (si no existe, se crea). El ticket y el requerimiento quedan vinculados.</p>
      <Campo l="Título del requerimiento *"><input className="form-control" required value={v.nombre} onChange={(e) => setV({ ...v, nombre: e.target.value })} /></Campo>
      <Campo l="Necesidad del cliente *"><textarea className="form-control" rows={3} required value={v.necesidad} onChange={(e) => setV({ ...v, necesidad: e.target.value })} /></Campo>
      <Campo l="Fecha esperada por el cliente" col="col-6"><input type="date" className="form-control" value={v.fechaEsperada} onChange={(e) => setV({ ...v, fechaEsperada: e.target.value })} /></Campo>
    </Formulario>
  )
}

// RF-TCK-14 y RN-21: decisión por envergadura de un responsable de frente, con justificación
function CalificarProyecto({ t, onCerrar, onGuardar }) {
  const [v, setV] = useState({ nombre: '', justificacion: '', sponsor: '' })
  return (
    <Formulario titulo={`Calificar ${t.idTicket} como proyecto`} boton="Crear proyecto" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ nombre: v.nombre, justificacion: v.justificacion, sponsor: v.sponsor || null })}>
      <p className="col-12 small text-muted mb-0">Se crea un proyecto PRY- en estado Propuesto, en el frente Proyectos Estratégicos, con su decisión registrada (quién, cuándo y por qué).</p>
      <Campo l="Nombre del proyecto *"><input className="form-control" required value={v.nombre} onChange={(e) => setV({ ...v, nombre: e.target.value })} /></Campo>
      <Campo l="Justificación (envergadura) *"><textarea className="form-control" rows={3} required value={v.justificacion} onChange={(e) => setV({ ...v, justificacion: e.target.value })} /></Campo>
      <Campo l="Sponsor" col="col-6"><input className="form-control" value={v.sponsor} onChange={(e) => setV({ ...v, sponsor: e.target.value })} placeholder="Gerente del cliente" /></Campo>
    </Formulario>
  )
}

function Vinculo({ onCerrar, onGuardar }) {
  const [v, setV] = useState({ tipoItem: 'Problema', idItem: '', nota: '' })
  return (
    <Formulario titulo="Vincular ítem" onCerrar={onCerrar} onGuardar={() => onGuardar(v)}>
      <Campo l="Tipo *" col="col-6">
        <select className="form-select" value={v.tipoItem} onChange={(e) => setV({ ...v, tipoItem: e.target.value })}>
          {['Ticket', 'Problema', 'Cambio', 'Requerimiento', 'Proyecto', 'Actividad', 'Acuerdo', 'Hallazgo'].map((x) => <option key={x}>{x}</option>)}
        </select>
      </Campo>
      <Campo l="ID *" col="col-6"><input className="form-control" required value={v.idItem} onChange={(e) => setV({ ...v, idItem: e.target.value })} placeholder="TCK-00010, RQ-102030, PRY-001…" /></Campo>
      <Campo l="Nota"><input className="form-control" value={v.nota} onChange={(e) => setV({ ...v, nota: e.target.value })} /></Campo>
    </Formulario>
  )
}

function CambioEstado({ estado, t, usuario, onCerrar, onGuardar }) {
  const [v, setV] = useState({ fecha: ahoraLimaInput(), comentario: '', codigoResolucion: '', evidenciaResolucion: '', validadoPor: t.duenoSeguimiento ?? usuario ?? '', motivoCancelacion: '', autorizadoPor: '' })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const conFecha = ['En atención', 'Resuelto', 'Cerrado'].includes(estado)
  return (
    <Formulario titulo={`${t.idTicket}: ${t.estado} → ${estado}`} boton={`Pasar a ${estado}`} onCerrar={onCerrar}
      onGuardar={() => onGuardar({ estado, fecha: conFecha ? v.fecha : null, comentario: v.comentario || null, codigoResolucion: v.codigoResolucion || null, evidenciaResolucion: v.evidenciaResolucion || null, validadoPor: v.validadoPor || null, motivoCancelacion: v.motivoCancelacion || null, autorizadoPor: v.autorizadoPor || null })}>
      {conFecha && (
        <Campo l={estado === 'En atención' ? 'Inicio de atención (Lima)' : estado === 'Resuelto' ? 'Fecha de atención (Lima)' : 'Fecha de cierre (Lima)'}>
          <input type="datetime-local" className="form-control" required value={v.fecha} onChange={set('fecha')} />
        </Campo>
      )}
      {estado === 'Resuelto' && (
        <>
          <Campo l="Código de resolución *"><input className="form-control" required value={v.codigoResolucion} onChange={set('codigoResolucion')} placeholder="Corrección de datos, configuración, despliegue…" /></Campo>
          <Campo l="Evidencia *"><input className="form-control" required value={v.evidenciaResolucion} onChange={set('evidenciaResolucion')} placeholder="Enlace, correo de conformidad, captura" /></Campo>
        </>
      )}
      {estado === 'Cerrado' && <Campo l="Validado por *"><input className="form-control" required value={v.validadoPor} onChange={set('validadoPor')} /></Campo>}
      {estado === 'Cancelado' && (
        <>
          <Campo l="Motivo *"><input className="form-control" required value={v.motivoCancelacion} onChange={set('motivoCancelacion')} /></Campo>
          <Campo l="Autorizado por *"><input className="form-control" required value={v.autorizadoPor} onChange={set('autorizadoPor')} /></Campo>
          <p className="small text-muted mb-0">Solo antes de la atención (RF-TCK-10).</p>
        </>
      )}
      {estado === 'Reabierto' && <p className="small mb-0">Vuelve a atención como Reabierto y suma una reapertura (RF-TCK-09). Solo dentro del plazo de la política.</p>}
      <Campo l="Comentario"><input className="form-control" value={v.comentario} onChange={set('comentario')} /></Campo>
    </Formulario>
  )
}
