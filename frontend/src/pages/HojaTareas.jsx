import { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { fechas, formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'
import { BotonesExportar, Seccion, Tile, Tiles } from '../components/Graficos.jsx'
import { colsRegistro } from './TableroEspecialistas.jsx'

const DIAS = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom']
const vacio = (fecha) => ({ fecha, proyecto: '', codigoTrabajo: '', detalle: '', horas: '', comentarios: '', motivoCorreccion: '' })

/** P-06 · Mi Hoja de Tareas: calendario del mes, registro del día, alertas y meses anteriores (MOD-04). */
export default function HojaTareas() {
  const [params, setParams] = useSearchParams()
  const [m, setM] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [aviso, setAviso] = useState(null)
  const [dia, setDia] = useState(null)
  const [form, setForm] = useState(null) // { v, id? }
  const [copiar, setCopiar] = useState(false)

  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const persona = params.get('persona') ?? ''

  const cargar = useCallback(() => {
    const q = new URLSearchParams({ mes })
    if (persona) q.set('persona', persona)
    api.get(`/api/hoja-tareas?${q}`).then(setM).catch((e) => {
      setM(null)
      setError(e)
    })
  }, [mes, persona])
  useEffect(cargar, [cargar])

  const idPersona = m?.persona?.idPersona
  useEffect(() => {
    if (!idPersona) return
    api.get(`/api/hoja-tareas/opciones?persona=${idPersona}`).then(setOp).catch(() => setOp(null))
  }, [idPersona])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
    setDia(null)
  }

  const semanas = useMemo(() => {
    if (!m) return []
    const celdas = []
    const primero = m.dias[0]?.fecha
    const desfase = primero ? (fechas.diaSemana(primero) + 6) % 7 : 0
    for (let i = 0; i < desfase; i++) celdas.push(null)
    m.dias.forEach((d) => celdas.push(d))
    return celdas
  }, [m])

  if (!m) return (<><h1 className="titulo">Hoja de Tareas</h1><Aviso error={error} />{!error && <p className="text-muted">Cargando…</p>}</>)

  const puedeEscribir = m.puedeRegistrar || m.puedeCorregir
  const corrige = !m.puedeRegistrar && m.puedeCorregir
  const visibles = dia ? m.registros.filter((r) => r.fecha === dia) : m.registros
  const hoy = m.hoy

  const anular = async (r) => {
    const motivo = window.prompt(`Motivo para anular ${r.idHt} (el registro no se borra; queda anulado):`)
    if (!motivo) return
    try {
      await api.post(`/api/hoja-tareas/${r.id}/anular`, { motivo })
      setAviso(`${r.idHt} anulado.`)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <>
      <h1 className="titulo">{m.persona ? `Hoja de Tareas · ${m.persona.nombre}` : 'Hoja de Tareas'}</h1>
      <p className="q">
        La Hoja de Tareas es la unidad mínima de información: su registro diario es condición para que el tablero sirva para gestionar. Mínimo{' '}
        {formato.horas(m.minimo)} h por registro y tramos de {formato.horas(m.incremento)} h; jornada de referencia {formato.horas(m.jornada)} h.
      </p>

      <div className="d-flex flex-wrap gap-2 align-items-end mb-3">
        {m.personas.length > 1 && (
          <div>
            <label className="form-label small mb-0">Especialista</label>
            <select className="form-select form-select-sm" value={idPersona ?? ''} onChange={(e) => cambiar('persona', e.target.value)}>
              {m.personas.map((p) => <option key={p.idPersona} value={p.idPersona}>{p.nombre} · {p.frente}</option>)}
            </select>
          </div>
        )}
        <div className="btn-group btn-group-sm mb-0" role="group" aria-label="Mes">
          <button className="btn btn-outline-dark" onClick={() => cambiar('mes', fechas.sumarMeses(mes, -1))}>‹</button>
          <span className="btn btn-dark disabled text-capitalize" style={{ minWidth: 150 }}>{formato.mes(mes)}</span>
          <button className="btn btn-outline-dark" onClick={() => cambiar('mes', fechas.sumarMeses(mes, 1))}>›</button>
        </div>
        {m.cerrado && <span className="pill">Mes cerrado por el corte mensual · solo correcciones autorizadas</span>}
        {corrige && <span className="pill">Usted puede corregir esta hoja con motivo (queda en la auditoría)</span>}
        <div className="ms-auto d-flex gap-2">
          <BotonesExportar onExportar={(fmt) => exportar(`hoja-tareas-${idPersona}-${mes}`, colsRegistro, m.registros, fmt).catch(setError)} />
          {puedeEscribir && m.persona && (
            <>
              <button className="btn btn-sm btn-outline-primary" onClick={() => setCopiar(true)}>Copiar de un día anterior</button>
              <button className="btn btn-sm btn-primary" onClick={() => setForm({ v: vacio(dia ?? (hoy.startsWith(mes) ? hoy : `${mes}-01`)) })}>+ Registrar</button>
            </>
          )}
        </div>
      </div>

      <Aviso error={error} exito={aviso} onCerrar={() => { setError(null); setAviso(null) }} />
      {!m.persona && <p className="text-muted">Su usuario no está vinculado a una persona del maestro. Pida al administrador que lo vincule en Usuarios y roles.</p>}

      {m.persona && (
        <>
          <Tiles>
            <Tile l="Registro diario" v={formato.pct0(m.resumen.pctRegistro)} s={m.resumen.pctRegistro == null ? 'n' : m.resumen.pctRegistro >= 0.95 ? 'g' : m.resumen.pctRegistro >= 0.8 ? 'a' : 'r'} sub={`${m.resumen.diasConRegistro} de ${m.resumen.diasHabilesTranscurridos} días hábiles con registro`} />
            <Tile l="Horas registradas" v={`${formato.horas(m.resumen.horas)} h`} sub={`Planificadas ${formato.horas(m.resumen.planificadas)} h · administrativas ${formato.horas(m.resumen.administrativas)} h`} />
            <Tile l="Días hábiles sin registro" v={m.resumen.diasSinRegistro} s={m.resumen.diasSinRegistro ? 'r' : 'g'} sub="Hasta ayer; marcados en rojo en el calendario" />
            <Tile l="Registros con horas no válidas" v={m.resumen.noValidos} s={m.resumen.noValidos ? 'a' : 'g'} />
          </Tiles>

          <Seccion titulo="Calendario del mes" sub="Rojo: día hábil sin registro · ámbar: más de la jornada · clic en un día para ver o registrar">
            <div className="mes-cal">
              {DIAS.map((d) => <div key={d} className="cab">{d}</div>)}
              {semanas.map((d, i) => {
                if (!d) return <div key={`v${i}`} className="vacio" />
                const clase = !d.habil ? 'no-habil' : d.futuro ? '' : d.horas === 0 ? (d.fecha === hoy ? '' : 'sin') : d.horas > m.jornada ? 'mas' : 'ok'
                return (
                  <button type="button" key={d.fecha} className={`${clase} ${dia === d.fecha ? 'sel' : ''} ${d.fecha === hoy ? 'hoy' : ''}`}
                    onClick={() => setDia(dia === d.fecha ? null : d.fecha)} title={d.feriado ? 'Feriado' : undefined}>
                    <span className="num">{Number(d.fecha.slice(8))}</span>
                    {d.feriado && <span className="ms-1">feriado</span>}
                    {d.horas > 0 && <span className="h">{formato.horas(d.horas)} h</span>}
                  </button>
                )
              })}
            </div>
          </Seccion>

          <Seccion titulo={dia ? `Registros del ${formato.fecha(dia)}` : `Registros de ${formato.mes(mes)}`} sub={`${visibles.length} registros${dia ? ' · clic de nuevo en el día para ver todo el mes' : ''}`}
            acciones={dia && puedeEscribir && dia <= hoy ? <button className="btn btn-sm btn-primary" onClick={() => setForm({ v: vacio(dia) })}>+ Registrar en este día</button> : null}>
            <div className="tabla-scroll">
              <table className="table table-sm tabla mb-0">
                <thead>
                  <tr>
                    <th>ID</th><th>Fecha</th><th>Proyecto</th><th>Actividad / Tarea</th><th>Detalle del trabajo</th><th className="text-end">H/H</th><th>Comentarios</th>
                    <th>Tipo</th><th>Naturaleza</th><th>Categoría</th><th>¿Planif.?</th><th className="text-end">Horas del día</th><th>Alertas</th>{puedeEscribir && <th />}
                  </tr>
                </thead>
                <tbody>
                  {visibles.map((r) => (
                    <tr key={r.id} className={r.anulado ? 'inactivo' : ''}>
                      <td className="id">{r.idHt}</td>
                      <td>{formato.fecha(r.fecha)}</td>
                      <td>{r.proyecto}</td>
                      <td>{r.codigoTrabajo}</td>
                      <td>{r.detalle}{r.anulado ? ` (anulado: ${r.motivoAnulacion})` : ''}{r.motivoCorreccion ? <div className="small text-muted">Corrección: {r.motivoCorreccion}</div> : null}</td>
                      <td className="text-end">{formato.horas(r.horas)}</td>
                      <td>{r.comentarios}</td>
                      <td>{r.tipoRegistro}</td>
                      <td>{r.naturaleza}</td>
                      <td>{r.categoria}</td>
                      <td>{r.planificada ? 'Sí' : 'No'}</td>
                      <td className={`text-end ${r.horasDelDia > m.jornada ? 'text-danger fw-semibold' : ''}`}>{formato.horas(r.horasDelDia)}</td>
                      <td className="small text-danger">{r.alertas}</td>
                      {puedeEscribir && (
                        <td className="text-nowrap">
                          {!r.anulado && (
                            <>
                              <button className="btn btn-sm btn-link p-0 me-2" onClick={() => setForm({ id: r.id, v: { fecha: r.fecha, proyecto: r.proyecto, codigoTrabajo: r.codigoTrabajo, detalle: r.detalle, horas: r.horas, comentarios: r.comentarios ?? '', motivoCorreccion: '' } })}>Editar</button>
                              <button className="btn btn-sm btn-link p-0 text-danger" onClick={() => anular(r)}>Anular</button>
                            </>
                          )}
                        </td>
                      )}
                    </tr>
                  ))}
                  {visibles.length === 0 && <tr><td colSpan={14} className="text-muted">Sin registros.</td></tr>}
                </tbody>
              </table>
            </div>
          </Seccion>
        </>
      )}

      {form && op && (
        <FormularioRegistro
          inicial={form.v}
          id={form.id}
          op={op}
          m={m}
          corrige={corrige || m.cerrado}
          onCerrar={() => setForm(null)}
          onGuardado={(msg) => {
            setForm(null)
            setAviso(msg)
            cargar()
          }}
        />
      )}
      {copiar && op && (
        <Copiar
          m={m}
          persona={idPersona}
          onCerrar={() => setCopiar(false)}
          onElegir={(r) => {
            setCopiar(false)
            // RF-HT-10: el registro copiado conserva proyecto y código, sin horas
            setForm({ v: { ...vacio(dia ?? hoy), proyecto: r.proyecto, codigoTrabajo: r.codigoTrabajo, detalle: r.detalle } })
          }}
        />
      )}
    </>
  )
}

function FormularioRegistro({ inicial, id, op, m, corrige, onCerrar, onGuardado }) {
  const [v, setV] = useState(inicial)
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })

  const h = Number(v.horas)
  const horasValidas = v.horas === '' || (h >= m.minimo && Math.round(h * 100) % Math.round(m.incremento * 100) === 0)
  const yaEnElDia = m.registros.filter((r) => r.fecha === v.fecha && !r.anulado && r.id !== id).reduce((a, r) => a + r.horas, 0)
  const totalDia = yaEnElDia + (Number.isFinite(h) ? h : 0)

  const elegirCodigo = (codigo) => {
    const asg = op.asignados.find((x) => x.codigo === codigo)
    setV({ ...v, codigoTrabajo: codigo, proyecto: asg?.proyecto ?? v.proyecto, detalle: v.detalle })
  }

  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    setError(null)
    const cuerpo = {
      idPersona: m.persona.idPersona, fecha: v.fecha, proyecto: v.proyecto, codigoTrabajo: v.codigoTrabajo, detalle: v.detalle,
      horas: Number(v.horas), comentarios: v.comentarios || null, motivoCorreccion: v.motivoCorreccion || null,
    }
    try {
      const r = id ? await api.put(`/api/hoja-tareas/${id}`, cuerpo) : await api.post('/api/hoja-tareas', cuerpo)
      onGuardado(`${r.fila.idHt} guardado.${r.aviso ? ' ⚠ ' + r.aviso : ''}`)
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }

  return (
    <Modal titulo={id ? 'Editar registro' : 'Registrar en la Hoja de Tareas'} onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-ht" className="btn btn-primary" disabled={guardando}>{guardando ? 'Guardando…' : 'Guardar'}</button></>}>
      <Aviso error={error} />
      <form id="form-ht" onSubmit={guardar} className="row g-3">
        <div className="col-md-4">
          <label className="form-label small fw-semibold">Fecha *</label>
          <input type="date" className="form-control" required max={m.hoy} value={v.fecha} onChange={set('fecha')} />
        </div>
        <div className="col-md-8">
          <label className="form-label small fw-semibold">Actividad / Tarea *</label>
          <select className="form-select" required value={v.codigoTrabajo} onChange={(e) => elegirCodigo(e.target.value)}>
            <option value="" />
            {op.asignados.length > 0 && (
              <optgroup label="Asignados a usted (planificadas)">
                {op.asignados.map((t) => <option key={t.idAsignacion} value={t.codigo}>{t.codigo} · {t.detalle}</option>)}
              </optgroup>
            )}
            <optgroup label="Otros trabajos abiertos (no planificadas)">
              {op.otros.map((t) => <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.titulo}</option>)}
            </optgroup>
            <optgroup label="Actividades administrativas (ADM-)">
              {op.adm.map((t) => <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.titulo}</option>)}
            </optgroup>
            {v.codigoTrabajo && ![...op.asignados, ...op.otros, ...op.adm].some((t) => t.codigo === v.codigoTrabajo) && (
              <option value={v.codigoTrabajo}>{v.codigoTrabajo} (cerrado)</option>
            )}
          </select>
          <div className="form-text">Primero los trabajos asignados a usted; no se admite "n/a" (RN-08).</div>
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Proyecto (producto – cliente) *</label>
          <select className="form-select" required value={v.proyecto} onChange={set('proyecto')}>
            <option value="" />
            {op.servicios.map((s) => <option key={s}>{s}</option>)}
          </select>
        </div>
        <div className="col-md-3">
          <label className="form-label small fw-semibold">H/H consumidas *</label>
          <input type="number" className={`form-control ${horasValidas ? '' : 'is-invalid'}`} required min={m.minimo} step={m.incremento} value={v.horas} onChange={set('horas')} />
          {!horasValidas && <div className="invalid-feedback">Mínimo {formato.horas(m.minimo)} h y tramos de {formato.horas(m.incremento)} h.</div>}
        </div>
        <div className="col-md-3">
          <label className="form-label small">Horas del día</label>
          <div className={`form-control-plaintext fw-semibold ${totalDia > m.jornada ? 'text-danger' : ''}`}>
            {formato.horas(totalDia)} h{totalDia > m.jornada ? ` (más de ${formato.horas(m.jornada)} h)` : ''}
          </div>
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Detalle del trabajo *</label>
          <textarea className="form-control" rows={2} required value={v.detalle} onChange={set('detalle')} placeholder="Qué se hizo" />
        </div>
        <div className="col-12">
          <label className="form-label small fw-semibold">Comentarios / observaciones</label>
          <input className="form-control" value={v.comentarios} onChange={set('comentarios')} placeholder='Situación del trabajo, por ejemplo "En revisión usuario"' />
        </div>
        {corrige && (
          <div className="col-12">
            <label className="form-label small fw-semibold">Motivo de la corrección</label>
            <input className="form-control" value={v.motivoCorreccion} onChange={set('motivoCorreccion')} placeholder="Obligatorio si corrige la hoja de otra persona o un mes cerrado" />
            <div className="form-text">La corrección queda en la auditoría (RF-HT-08).</div>
          </div>
        )}
      </form>
    </Modal>
  )
}

/** RF-HT-10 · Ingreso rápido: elegir un registro de un día anterior para copiarlo (sin horas). */
function Copiar({ m, persona, onCerrar, onElegir }) {
  const [fecha, setFecha] = useState('')
  const [regs, setRegs] = useState(null)
  const anteriores = [...new Set(m.registros.filter((r) => !r.anulado).map((r) => r.fecha))].sort().reverse()

  useEffect(() => {
    if (!fecha) return setRegs(null)
    const enMes = m.registros.filter((r) => r.fecha === fecha && !r.anulado)
    if (enMes.length || fecha.slice(0, 7) === String(m.mes).slice(0, 7)) return setRegs(enMes)
    api.get(`/api/hoja-tareas?persona=${persona}&mes=${fecha.slice(0, 7)}`).then((x) => setRegs(x.registros.filter((r) => r.fecha === fecha && !r.anulado))).catch(() => setRegs([]))
  }, [fecha, m, persona])

  return (
    <Modal titulo="Copiar de un día anterior" ancho="" onCerrar={onCerrar}>
      <p className="small text-muted">El registro copiado conserva proyecto, código y detalle; las horas se ingresan de nuevo.</p>
      <div className="d-flex gap-2 mb-3 flex-wrap">
        <input type="date" className="form-control" style={{ maxWidth: 180 }} max={m.hoy} value={fecha} onChange={(e) => setFecha(e.target.value)} />
        {anteriores.slice(0, 5).map((f) => (
          <button key={f} className="btn btn-sm btn-outline-secondary" onClick={() => setFecha(f)}>{formato.fecha(f)}</button>
        ))}
      </div>
      {regs && regs.length === 0 && <p className="text-muted small">Sin registros ese día.</p>}
      {regs?.map((r) => (
        <button key={r.id} className="btn btn-outline-primary w-100 text-start mb-2" onClick={() => onElegir(r)}>
          <b>{r.codigoTrabajo}</b> · {r.proyecto}
          <div className="small">{r.detalle}</div>
        </button>
      ))}
    </Modal>
  )
}
