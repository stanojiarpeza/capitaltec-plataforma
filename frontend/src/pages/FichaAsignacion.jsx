import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato, useCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'
import { Barras, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles, semaforoSituacion } from '../components/Graficos.jsx'
import { FormularioAsignacion } from './Asignaciones.jsx'

/** Ficha de la asignación (nivel 3): datos, seguimiento, reprogramaciones, Hoja de Tareas y bitácora. */
export default function FichaAsignacion() {
  const { id } = useParams()
  const [f, setF] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [modal, setModal] = useState(null) // 'plan' | 'seguimiento' | 'linea'
  const catalogos = useCatalogos()

  const cargar = useCallback(() => {
    api.get(`/api/asignaciones/${id}`).then(setF).catch(setError)
  }, [id])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/asignaciones/opciones').then(setOp).catch(() => setOp(null))
  }, [])

  if (!f) return (<><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)
  const a = f.fila
  const pct = a.pctConsumido == null ? 0 : a.pctConsumido * 100

  const aprobar = async () => {
    if (!window.confirm('Al aprobar, las fechas planificadas y las H/H estimadas quedan bloqueadas. ¿Continuar?')) return
    try {
      await api.post(`/api/asignaciones/${id}/aprobar`)
      setExito('Asignación aprobada: la línea base quedó bloqueada.')
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <>
      <div className="migas">
        <Link to="/asignaciones">← Cuadro de asignación</Link>
        {' · '}
        <Link to={`/tableros/especialistas/persona/${a.idPersona}`}>Tablero de {a.especialista}</Link>
      </div>
      <h1 className="titulo">
        {a.codigoTrabajo} · {a.detalle}
      </h1>
      <p className="q">
        {a.idAsignacion} · {a.especialista} · {a.proyecto} · {a.tipoTrabajo} · líder responsable {a.liderResponsable} ({a.frente}) · estado {a.estado}
        {a.aprobada ? ` · línea base aprobada por ${a.aprobadaPor}` : ' · sin aprobar'}
      </p>
      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      {f.puedeAdministrar && (
        <div className="d-flex flex-wrap gap-2 mb-2">
          {!a.aprobada && <button className="btn btn-sm btn-outline-primary" onClick={() => setModal('plan')}>Editar planificación</button>}
          {!a.aprobada && <button className="btn btn-sm btn-success" onClick={aprobar}>Aprobar (bloquear línea base)</button>}
          <button className="btn btn-sm btn-primary" onClick={() => setModal('seguimiento')}>Actualizar seguimiento</button>
        </div>
      )}
      {f.puedeCambiarLineaBase && a.aprobada && (
        <button className="btn btn-sm btn-outline-danger mb-2" onClick={() => setModal('linea')}>Cambiar línea base (acuerdo de comité)</button>
      )}

      <Tiles>
        <Tile l="H/H estimada" v={`${formato.horas(a.hhEstimada)} h`} />
        <Tile l="H/H consumidas" v={`${formato.horas(a.hhConsumidas)} h`} s={a.hhConsumidas > a.hhEstimada ? 'r' : 'n'} sub={`${formato.pct0(a.pctConsumido)} de lo estimado`} />
        <Tile l="Saldo de H/H" v={`${formato.horas(a.saldo)} h`} s={a.saldo < 0 ? 'r' : 'g'} />
        <Tile l="Días de desvío del cierre" v={a.diasDesvio == null ? '—' : `${a.diasDesvio > 0 ? '+' : ''}${a.diasDesvio} d`} s={a.diasDesvio > 3 ? 'r' : a.diasDesvio > 0 ? 'a' : 'g'} />
        <Tile l="Situación" v={<span style={{ fontSize: 18 }}>{a.situacion}</span>} s={semaforoSituacion(a.situacion)} sub={a.alertas} />
      </Tiles>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Fechas del Cuadro de asignación" sub="Planificadas al asignar; reales y estimadas, actualizadas por el líder">
            <Kv
              pares={[
                ['F. Inicio planificado', formato.fecha(a.fInicioPlan)],
                ['F. Cierre planificado', formato.fecha(a.fCierrePlan)],
                ['F. Inicio real', formato.fecha(a.fInicioReal)],
                ['F. Cierre estimada', formato.fecha(a.fCierreEstimada)],
                ['F. Cierre real', formato.fecha(a.fCierreReal)],
                ['Motivo de reprogramación', a.motivoReprogramacion],
                ['ID de origen', a.idOrigen],
                ['Rol', a.rol],
                ['Última actualización', formato.fecha(a.fechaUltimaActualizacion)],
              ]}
            />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Consumo de H/H" sub="La línea negra es la H/H estimada">
            <Barras max={160} items={[{ l: 'H/H consumidas', v: Math.min(160, pct), meta: 100, s: pct > 100 ? 'r' : pct >= 85 ? 'a' : 'g', txt: formato.pct0(a.pctConsumido) }]} />
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Historial de cambios de fecha" sub="Reprogramaciones (motivo, usuario y fecha) y cambios de línea base con acuerdo de comité · no se puede modificar">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Fecha y hora</th><th>Tipo</th><th>Antes</th><th>Después</th><th>Motivo</th><th>Acuerdo</th><th>Comentario</th><th>Usuario</th></tr></thead>
            <tbody>
              {f.cambios.map((c) => (
                <tr key={c.id}>
                  <td className="text-nowrap">{formato.fechaHora(c.fechaUtc)}</td><td>{c.tipo}</td>
                  <td>{/^\d{4}-\d{2}-\d{2}$/.test(c.valorAnterior ?? '') ? formato.fecha(c.valorAnterior) : c.valorAnterior}</td>
                  <td>{/^\d{4}-\d{2}-\d{2}$/.test(c.valorNuevo ?? '') ? formato.fecha(c.valorNuevo) : c.valorNuevo}</td>
                  <td>{c.motivo}</td><td>{c.acuerdoComite}</td><td>{c.comentario}</td><td>{c.usuario}</td>
                </tr>
              ))}
              {f.cambios.length === 0 && <tr><td colSpan={8} className="text-muted">Sin reprogramaciones registradas en la plataforma.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      <Seccion titulo="Registros de la Hoja de Tareas" sub={`${f.registros.length} registros de ${a.especialista} con el código ${a.codigoTrabajo}`}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID</th><th>Fecha</th><th>Proyecto</th><th>Detalle</th><th className="text-end">H/H</th><th>Comentarios</th><th>Alertas</th></tr></thead>
            <tbody>
              {f.registros.map((r) => (
                <tr key={r.id} className={r.anulado ? 'inactivo' : ''}>
                  <td className="id">{r.idHt}</td><td>{formato.fecha(r.fecha)}</td><td>{r.proyecto}</td><td>{r.detalle}{r.anulado ? ' (anulado)' : ''}</td>
                  <td className="text-end">{formato.horas(r.horas)}</td><td>{r.comentarios}</td><td className="small text-danger">{r.alertas}</td>
                </tr>
              ))}
              {f.registros.length === 0 && <tr><td colSpan={7} className="text-muted">Aún no hay horas registradas con este código.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {f.auditoria.length > 0 && (
        <Seccion titulo="Bitácora de cambios" sub="RF-COR-06 · explica por qué una cifra cambió entre dos cortes">
          <div className="tabla-scroll">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Fecha y hora</th><th>Usuario</th><th>Acción</th><th>Antes</th><th>Después</th></tr></thead>
              <tbody>
                {f.auditoria.map((e) => (
                  <tr key={e.id}>
                    <td className="text-nowrap">{formato.fechaHora(e.fechaUtc)}</td><td>{e.usuario}</td><td>{e.accion}</td>
                    <td><pre className="json">{e.valoresAnteriores}</pre></td><td><pre className="json">{e.valoresNuevos}</pre></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Seccion>
      )}

      {modal === 'plan' && op && (
        <FormularioAsignacion op={op} catalogos={catalogos} inicial={a} onCerrar={() => setModal(null)} onGuardado={() => { setModal(null); cargar() }} />
      )}
      {modal === 'seguimiento' && (
        <Seguimiento a={a} catalogos={catalogos} onCerrar={() => setModal(null)} onGuardado={() => { setModal(null); setExito('Seguimiento actualizado.'); cargar() }} />
      )}
      {modal === 'linea' && (
        <LineaBase a={a} onCerrar={() => setModal(null)} onGuardado={() => { setModal(null); setExito('Línea base cambiada; la versión anterior quedó en el historial.'); cargar() }} />
      )}
    </>
  )
}

function Seguimiento({ a, catalogos, onCerrar, onGuardado }) {
  const [v, setV] = useState({
    fInicioReal: a.fInicioReal ?? '', fCierreEstimada: a.fCierreEstimada ?? '', fCierreReal: a.fCierreReal ?? '',
    estado: a.estado, motivoReprogramacion: '', comentario: '',
  })
  const [error, setError] = useState(null)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const cambiaEstimada = (v.fCierreEstimada || null) !== (a.fCierreEstimada || null)

  const guardar = async (ev) => {
    ev.preventDefault()
    try {
      await api.post(`/api/asignaciones/${a.idAsignacion}/seguimiento`, {
        fInicioReal: v.fInicioReal || null, fCierreEstimada: v.fCierreEstimada || null, fCierreReal: v.fCierreReal || null,
        estado: v.estado, motivoReprogramacion: v.motivoReprogramacion || null, comentario: v.comentario || null,
      })
      onGuardado()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <Modal titulo={`Seguimiento · ${a.idAsignacion}`} ancho="" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-seg" className="btn btn-primary">Guardar</button></>}>
      <Aviso error={error} />
      <form id="form-seg" onSubmit={guardar} className="row g-3">
        <div className="col-6"><label className="form-label small fw-semibold">F. Inicio real</label><input type="date" className="form-control" value={v.fInicioReal} onChange={set('fInicioReal')} /></div>
        <div className="col-6"><label className="form-label small fw-semibold">Estado</label>
          <select className="form-select" value={v.estado} onChange={set('estado')}>{['Pendiente', 'En proceso', 'Terminado', 'Suspendido', 'Cancelado'].map((x) => <option key={x}>{x}</option>)}</select></div>
        <div className="col-6"><label className="form-label small fw-semibold">F. Cierre estimada</label><input type="date" className="form-control" value={v.fCierreEstimada} onChange={set('fCierreEstimada')} /></div>
        <div className="col-6"><label className="form-label small fw-semibold">F. Cierre real</label><input type="date" className="form-control" value={v.fCierreReal} onChange={set('fCierreReal')} /></div>
        {cambiaEstimada && (
          <div className="col-12">
            <label className="form-label small fw-semibold">Motivo de reprogramación *</label>
            <select className="form-select" required value={v.motivoReprogramacion} onChange={set('motivoReprogramacion')}>
              <option value="" />
              {(catalogos['Motivo de reprogramación'] ?? []).map((m) => <option key={m.valor}>{m.valor}</option>)}
            </select>
            <div className="form-text">Cada cambio del cierre estimado guarda motivo, usuario y fecha (RF-ASG-04).</div>
          </div>
        )}
        <div className="col-12"><label className="form-label small fw-semibold">Comentario</label><input className="form-control" value={v.comentario} onChange={set('comentario')} /></div>
        <p className="small text-muted mb-0">En proceso exige fecha de inicio real; Terminado exige fecha de cierre real. Se actualiza junto con el especialista.</p>
      </form>
    </Modal>
  )
}

function LineaBase({ a, onCerrar, onGuardado }) {
  const [v, setV] = useState({ hhEstimada: a.hhEstimada, fInicioPlan: a.fInicioPlan, fCierrePlan: a.fCierrePlan, acuerdoComite: '', motivo: '' })
  const [error, setError] = useState(null)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const guardar = async (ev) => {
    ev.preventDefault()
    try {
      await api.post(`/api/asignaciones/${a.idAsignacion}/linea-base`, { ...v, hhEstimada: Number(v.hhEstimada) })
      onGuardado()
    } catch (e) {
      setError(e)
    }
  }
  return (
    <Modal titulo={`Cambio de línea base · ${a.idAsignacion}`} ancho="" onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-lb" className="btn btn-danger">Cambiar línea base</button></>}>
      <Aviso error={error} />
      <p className="small">RN-07: las fechas y horas planificadas aprobadas solo cambian con acuerdo de comité; la versión anterior queda en el historial.</p>
      <form id="form-lb" onSubmit={guardar} className="row g-3">
        <div className="col-4"><label className="form-label small fw-semibold">H/H estimada</label><input type="number" step="0.25" min="0.25" className="form-control" required value={v.hhEstimada} onChange={set('hhEstimada')} /></div>
        <div className="col-4"><label className="form-label small fw-semibold">F. Inicio plan.</label><input type="date" className="form-control" required value={v.fInicioPlan} onChange={set('fInicioPlan')} /></div>
        <div className="col-4"><label className="form-label small fw-semibold">F. Cierre plan.</label><input type="date" className="form-control" required value={v.fCierrePlan} onChange={set('fCierrePlan')} /></div>
        <div className="col-6"><label className="form-label small fw-semibold">Acuerdo de comité *</label><input className="form-control" required placeholder="ACU-PRY-003" value={v.acuerdoComite} onChange={set('acuerdoComite')} /></div>
        <div className="col-6"><label className="form-label small fw-semibold">Motivo *</label><input className="form-control" required value={v.motivo} onChange={set('motivo')} /></div>
      </form>
    </Modal>
  )
}
