import { useCallback, useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { formato, useCatalogos } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Formulario, Campo } from '../components/Formulario.jsx'
import { BotonesExportar, Etiqueta, Tile, Tiles } from '../components/Graficos.jsx'

// Columnas de MAT_Items de la plantilla v3.1 (exportación RF-TAB-09)
export const COLS_ITEM = [
  { t: 'ID_Item', v: (i) => i.idItem },
  { t: 'Frente', v: (i) => i.frente },
  { t: 'Tipo de ítem', v: (i) => i.tipoItem },
  { t: 'Origen', v: (i) => i.origen },
  { t: 'ID de origen', v: (i) => i.idOrigen },
  { t: 'Título', v: (i) => i.titulo },
  { t: 'ID_Cliente', v: (i) => i.idCliente },
  { t: 'Prioridad', v: (i) => i.prioridad },
  { t: 'Severidad', v: (i) => i.severidad },
  { t: 'Control ISO/IEC 27001:2022 vinculado', v: (i) => i.controlIso },
  { t: 'Líder del frente', v: (i) => i.lider },
  { t: 'Dueño del seguimiento', v: (i) => i.duenoSeguimiento },
  { t: 'Ejecutor', v: (i) => i.ejecutor },
  { t: 'Fecha de registro', v: (i) => i.fechaRegistro },
  { t: 'Fecha comprometida original', v: (i) => i.fechaComprometidaOriginal },
  { t: 'Fecha comprometida vigente', v: (i) => i.fechaComprometidaVigente },
  { t: 'N° de reprogramaciones', v: (i) => i.reprogramaciones },
  { t: 'Motivo de la última reprogramación', v: (i) => i.motivoUltimaReprogramacion },
  { t: 'Fecha de inicio real', v: (i) => i.fechaInicioReal },
  { t: 'Fecha de fin real', v: (i) => i.fechaFinReal },
  { t: 'Estado', v: (i) => i.estado },
  { t: '% de avance', v: (i) => i.pctAvance },
  { t: 'Bloqueo', v: (i) => i.bloqueo },
  { t: 'Requiere decisión del comité', v: (i) => (i.requiereDecision ? 'Sí' : 'No') },
  { t: 'Decisión solicitada', v: (i) => i.decisionSolicitada },
  { t: 'Próximo paso', v: (i) => i.proximoPaso },
  { t: 'Fecha de última actualización', v: (i) => i.fechaUltimaActualizacion },
  { t: 'Causa raíz', v: (i) => i.causaRaiz },
  { t: 'Fecha de verificación de eficacia', v: (i) => i.fechaVerificacion },
  { t: 'Resultado de la verificación', v: (i) => i.resultadoVerificacion },
  { t: 'Evidencia de la verificación', v: (i) => i.evidenciaVerificacion },
  { t: 'Horas-hombre registradas', v: (i) => i.hhRegistradas },
  { t: 'Fecha límite de remediación', v: (i) => i.limiteRemediacion },
  { t: 'Días de desvío vs. fecha original', v: (i) => i.diasDesvio },
  { t: 'Situación', v: (i) => i.situacion },
  { t: 'Alertas', v: (i) => i.alertas },
  { t: 'Alerta de eficacia', v: (i) => i.alertaEficacia },
]

export const semSituacion = (s) =>
  ({ Vencido: 'r', Reprogramado: 'a', 'En plazo': 'g', 'Sin fecha': 'a', 'Cumplido en fecha original': 'g', 'Cumplido en fecha reprogramada': 'a', 'Cumplido con atraso': 'r' })[s] ?? 'n'

const FRENTES = ['Infraestructura', 'Mantenimiento y Soporte', 'Proyectos Estratégicos', 'Calidad y Mejora Continua']

/** P-11 · Ítems de Infraestructura y de Calidad (MOD-08): lista con filtros, alta y exportación. */
export default function Items() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const [filas, setFilas] = useState(null)
  const [op, setOp] = useState(null)
  const [error, setError] = useState(null)
  const [nuevo, setNuevo] = useState(false)
  const f = (k) => params.get(k) ?? ''

  const cargar = useCallback(() => {
    api.get('/api/items').then(setFilas).catch((e) => { setFilas([]); setError(e) })
  }, [])
  useEffect(cargar, [cargar])
  useEffect(() => {
    api.get('/api/items/opciones').then(setOp).catch(() => setOp(null))
  }, [])
  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  const tipo = f('tipo')
  const lista = (filas ?? []).filter((i) =>
    (!f('frente') || i.frente === f('frente')) &&
    (!tipo || (tipo === 'accion' ? i.esAccion : i.tipoItem === tipo)) &&
    (!f('situacion') || i.situacion === f('situacion')) &&
    (f('todos') === '1' || i.abierto || (f('eficacia') && i.alertaEficacia)) &&
    (!f('eficacia') || (f('eficacia') === 'pendiente' ? i.alertaEficacia?.startsWith('Pendiente') : ['Eficaz', 'No eficaz'].includes(i.resultadoVerificacion))),
  )
  const abiertos = (filas ?? []).filter((i) => i.abierto)
  const tipos = [...new Set((filas ?? []).map((i) => i.tipoItem))].sort()

  return (
    <>
      <h1 className="titulo">Ítems de Infraestructura y de Calidad</h1>
      <p className="q">Vulnerabilidades con plazo de remediación, cambios y mantenimientos, iniciativas internas, hallazgos y acciones con causa raíz, control ISO y verificación de eficacia.</p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Tiles>
        <Tile l="Ítems abiertos" v={abiertos.length} onClick={() => setParams({})} />
        <Tile l="Vencidos" v={abiertos.filter((i) => i.situacion === 'Vencido').length} s={abiertos.some((i) => i.situacion === 'Vencido') ? 'r' : 'g'} onClick={() => cambiar('situacion', 'Vencido')} />
        <Tile l="Vulnerabilidades fuera de plazo" v={abiertos.filter((i) => i.alertas.includes('remediación')).length} s={abiertos.some((i) => i.alertas.includes('remediación')) ? 'r' : 'g'} onClick={() => cambiar('tipo', 'Vulnerabilidad')} />
        <Tile l="Requieren decisión del comité" v={abiertos.filter((i) => i.requiereDecision).length} s="a" />
        <Tile l="Pendientes de verificación de eficacia" v={(filas ?? []).filter((i) => i.alertaEficacia?.startsWith('Pendiente')).length} onClick={() => cambiar('eficacia', 'pendiente')} />
      </Tiles>

      <div className="d-flex flex-wrap gap-2 align-items-end my-2">
        <div>
          <label className="form-label small mb-0">Frente</label>
          <select className="form-select form-select-sm" value={f('frente')} onChange={(e) => cambiar('frente', e.target.value)}>
            <option value="">Todos</option>
            {FRENTES.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Tipo</label>
          <select className="form-select form-select-sm" value={tipo} onChange={(e) => cambiar('tipo', e.target.value)}>
            <option value="">Todos</option>
            <option value="accion">Acciones (correctiva, preventiva, de mejora)</option>
            {tipos.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Situación</label>
          <select className="form-select form-select-sm" value={f('situacion')} onChange={(e) => cambiar('situacion', e.target.value)}>
            <option value="">Todas</option>
            {['Vencido', 'Reprogramado', 'En plazo', 'Sin fecha', 'Cumplido en fecha original', 'Cumplido en fecha reprogramada', 'Cumplido con atraso'].map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div className="form-check form-switch ms-2">
          <input className="form-check-input" type="checkbox" id="sw-it" checked={f('todos') === '1'} onChange={(e) => cambiar('todos', e.target.checked ? '1' : '')} />
          <label className="form-check-label small" htmlFor="sw-it">Incluir terminados y cancelados</label>
        </div>
        <div className="ms-auto d-flex gap-2">
          <BotonesExportar onExportar={(fmt) => exportar('items', COLS_ITEM, lista, fmt).catch(setError)} />
          {op?.frentesGestiona?.length > 0 && <button className="btn btn-sm btn-primary" onClick={() => setNuevo(true)}>Nuevo ítem (ITM-)</button>}
        </div>
      </div>

      {!filas ? <p className="text-muted">Cargando…</p> : (
        <div className="tabla-scroll">
          <table className="table table-sm tabla">
            <thead>
              <tr><th>ID</th><th>Frente</th><th>Tipo</th><th>Título</th><th>Severidad</th><th>Dueño</th><th>Original</th><th>Vigente</th><th className="text-end">Desvío</th><th>Límite remediación</th><th>Estado</th><th>Situación</th><th>Alertas</th></tr>
            </thead>
            <tbody>
              {lista.map((i) => (
                <tr key={i.idItem} className={`fila-click ${i.abierto ? '' : 'inactivo'}`} onClick={() => navigate(`/items/${i.idItem}`)}>
                  <td className="id">{i.idItem}</td>
                  <td className="small">{i.frente}</td>
                  <td className="small">{i.tipoItem}</td>
                  <td>{i.titulo}</td>
                  <td>{i.severidad}</td>
                  <td className="small">{i.duenoSeguimiento}</td>
                  <td className="small">{formato.fecha(i.fechaComprometidaOriginal)}</td>
                  <td className="small">{formato.fecha(i.fechaComprometidaVigente)}{i.reprogramaciones > 0 ? ` (${i.reprogramaciones})` : ''}</td>
                  <td className="text-end">{i.diasDesvio ?? ''}</td>
                  <td className={`small ${i.alertas.includes('remediación') ? 'text-danger fw-semibold' : ''}`}>{formato.fecha(i.limiteRemediacion)}</td>
                  <td className="small">{i.estado}</td>
                  <td><Etiqueta s={semSituacion(i.situacion)}>{i.situacion}</Etiqueta></td>
                  <td className="small text-danger">{[i.alertas, i.alertaEficacia].filter(Boolean).join(' ')}</td>
                </tr>
              ))}
              {lista.length === 0 && <tr><td colSpan={13} className="text-muted">Sin ítems con estos filtros.</td></tr>}
            </tbody>
          </table>
        </div>
      )}

      {nuevo && op && (
        <NuevoItem op={op} onCerrar={() => setNuevo(false)} onGuardar={async (v) => {
          try {
            const r = await api.post('/api/items', v)
            setNuevo(false)
            navigate(`/items/${r.idItem}`)
          } catch (e) {
            setError(e)
            setNuevo(false)
          }
        }} />
      )}
    </>
  )
}

function NuevoItem({ op, onCerrar, onGuardar }) {
  const cat = useCatalogos()
  const [v, setV] = useState({
    frente: op.frentesGestiona[0], tipoItem: '', origen: '', idOrigen: '', titulo: '', idCliente: '', prioridad: '', severidad: '', controlIso: '',
    duenoSeguimiento: op.usuario ?? '', ejecutor: '', fechaComprometida: '', causaRaiz: '', requiereDecision: false, decisionSolicitada: '', proximoPaso: '',
  })
  const set = (k) => (e) => setV({ ...v, [k]: e.target.value })
  const sel = (k, c, req = false) => (
    <select className="form-select" required={req} value={v[k]} onChange={set(k)}>
      <option value="">—</option>
      {(cat[c] ?? []).map((x) => <option key={x.valor}>{x.valor}</option>)}
    </select>
  )
  const plazo = op.plazos.find((p) => p.severidad === v.severidad)
  const n = (x) => (x === '' ? null : x)
  return (
    <Formulario titulo="Nuevo ítem de Infraestructura o de Calidad" boton="Registrar" ancho="modal-xl" onCerrar={onCerrar}
      onGuardar={() => onGuardar({ ...v, origen: n(v.origen), idOrigen: n(v.idOrigen), idCliente: n(v.idCliente), prioridad: n(v.prioridad), severidad: n(v.severidad), controlIso: n(v.controlIso), ejecutor: n(v.ejecutor), causaRaiz: n(v.causaRaiz), decisionSolicitada: n(v.decisionSolicitada), proximoPaso: n(v.proximoPaso), fechaComprometida: n(v.fechaComprometida) })}>
      <Campo l="Frente *" col="col-md-4">
        <select className="form-select" value={v.frente} onChange={set('frente')}>{op.frentesGestiona.map((x) => <option key={x}>{x}</option>)}</select>
      </Campo>
      <Campo l="Tipo de ítem *" col="col-md-4">{sel('tipoItem', 'Tipo de ítem', true)}</Campo>
      <Campo l="Prioridad" col="col-md-4">{sel('prioridad', 'Prioridad')}</Campo>
      <Campo l="Título *"><input className="form-control" required value={v.titulo} onChange={set('titulo')} /></Campo>
      <Campo l="Origen" col="col-md-4">{sel('origen', 'Origen')}</Campo>
      <Campo l="ID de origen" col="col-md-4" ayuda="Ticket, acuerdo o ítem que lo originó"><input className="form-control" value={v.idOrigen} onChange={set('idOrigen')} placeholder="TCK-00002, ACU-CAL-001…" /></Campo>
      <Campo l="Cliente" col="col-md-4">
        <select className="form-select" value={v.idCliente} onChange={set('idCliente')}>
          <option value="">—</option>
          {op.clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
        </select>
      </Campo>
      <Campo l={['Vulnerabilidad', 'Hallazgo'].includes(v.tipoItem) ? 'Severidad *' : 'Severidad'} col="col-md-4"
        ayuda={v.tipoItem === 'Vulnerabilidad' && plazo ? `Plazo de remediación: ${plazo.dias} días desde hoy` : null}>
        {sel('severidad', 'Severidad', ['Vulnerabilidad', 'Hallazgo'].includes(v.tipoItem))}
      </Campo>
      <Campo l="Control ISO/IEC 27001:2022" col="col-md-8">{sel('controlIso', 'Control ISO/IEC 27001:2022 (Anexo A, denominación referencial)')}</Campo>
      <Campo l="Dueño del seguimiento" col="col-md-4">
        <input className="form-control" list="per-itm" value={v.duenoSeguimiento} onChange={set('duenoSeguimiento')} />
        <datalist id="per-itm">{op.personas.map((p) => <option key={p.idPersona} value={p.nombre} />)}</datalist>
      </Campo>
      <Campo l="Ejecutor" col="col-md-4"><input className="form-control" list="per-itm" value={v.ejecutor} onChange={set('ejecutor')} /></Campo>
      <Campo l="Fecha comprometida *" col="col-md-4" ayuda="Queda como fecha original: no cambia"><input type="date" className="form-control" required value={v.fechaComprometida} onChange={set('fechaComprometida')} /></Campo>
      {['Hallazgo', 'Acción correctiva', 'Acción preventiva', 'Acción de mejora'].includes(v.tipoItem) && (
        <Campo l="Causa raíz" ayuda="Obligatoria para terminar un hallazgo o una acción correctiva (RF-ITM-03)"><textarea className="form-control" rows={2} value={v.causaRaiz} onChange={set('causaRaiz')} /></Campo>
      )}
      <Campo l="Próximo paso" col="col-md-8"><input className="form-control" value={v.proximoPaso} onChange={set('proximoPaso')} /></Campo>
      <div className="col-md-4 d-flex align-items-end">
        <div className="form-check">
          <input className="form-check-input" type="checkbox" id="req-dec" checked={v.requiereDecision} onChange={(e) => setV({ ...v, requiereDecision: e.target.checked })} />
          <label className="form-check-label" htmlFor="req-dec">Requiere decisión del comité</label>
        </div>
      </div>
      {v.requiereDecision && <Campo l="Decisión solicitada (una frase) *"><input className="form-control" required value={v.decisionSolicitada} onChange={set('decisionSolicitada')} /></Campo>}
      {v.tipoItem === 'Iniciativa' && <p className="col-12 small text-muted mb-0">Una iniciativa interna nace en Propuesta y avanza solo con un acuerdo de comité vinculado (RF-TCK-15).</p>}
    </Formulario>
  )
}
