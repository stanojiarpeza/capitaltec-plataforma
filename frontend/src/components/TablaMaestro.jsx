import { useCallback, useEffect, useMemo, useState } from 'react'
import { api } from '../api.js'
import { formato, useCatalogos, useLista } from '../lib/datos.js'
import Aviso from './Aviso.jsx'
import Modal from './Modal.jsx'

/*
  Tabla genérica para maestros, catálogos y parámetros (P-04, P-05).
  campos: [{ k, label, tipo, requerido, clave, catalogo, opciones, ref, enTabla, ayuda, soloLectura }]
  tipos: texto | area | numero | porcentaje | bool | fecha | catalogo | opciones | ref
  No hay botón de borrar: los registros se desactivan (RN-02).
*/
export default function TablaMaestro({ titulo, descripcion, ruta, campos, puedeEditar, nuevo, accionesFila, filtroExtra, alGuardar }) {
  const [filas, setFilas] = useState(null)
  const [error, setError] = useState(null)
  const [buscar, setBuscar] = useState('')
  const [verInactivos, setVerInactivos] = useState(false)
  const [editando, setEditando] = useState(null) // { valores, esNuevo }
  const catalogos = useCatalogos()
  const clave = campos.find((c) => c.clave)
  const tieneActivo = campos.some((c) => c.k === 'activo')

  const cargar = useCallback(() => {
    setError(null)
    api.get(ruta).then(setFilas).catch((e) => {
      setFilas([])
      setError(e)
    })
  }, [ruta])

  useEffect(() => {
    setFilas(null)
    cargar()
  }, [cargar])

  const visibles = useMemo(() => {
    const t = buscar.trim().toLowerCase()
    return (filas ?? [])
      .filter((f) => verInactivos || !tieneActivo || f.activo)
      .filter((f) => !filtroExtra || filtroExtra(f))
      .filter((f) => !t || campos.some((c) => String(f[c.k] ?? '').toLowerCase().includes(t)))
  }, [filas, buscar, verInactivos, tieneActivo, campos, filtroExtra])

  const columnas = campos.filter((c) => c.enTabla !== false)

  const abrirNuevo = () => {
    const v = {}
    campos.forEach((c) => (v[c.k] = c.tipo === 'bool' ? c.k === 'activo' : ''))
    setEditando({ valores: { ...v, ...(nuevo ?? {}) }, esNuevo: true })
  }

  return (
    <div>
      {titulo && <h2 className="h5 mb-1">{titulo}</h2>}
      {descripcion && <p className="q">{descripcion}</p>}

      <div className="d-flex flex-wrap gap-2 align-items-center mb-2">
        <input className="form-control" style={{ maxWidth: 280 }} placeholder="Buscar…" value={buscar} onChange={(e) => setBuscar(e.target.value)} />
        {tieneActivo && (
          <div className="form-check ms-1">
            <input className="form-check-input" type="checkbox" id={`inact-${ruta}`} checked={verInactivos} onChange={(e) => setVerInactivos(e.target.checked)} />
            <label className="form-check-label small" htmlFor={`inact-${ruta}`}>
              Mostrar inactivos
            </label>
          </div>
        )}
        <span className="small text-muted ms-auto">{filas ? `${visibles.length} de ${filas.length}` : ''}</span>
        {puedeEditar && (
          <button className="btn btn-primary" onClick={abrirNuevo}>
            + Nuevo
          </button>
        )}
      </div>

      <Aviso error={error} />

      <div className="tabla-scroll">
        <table className="table table-sm table-hover tabla mb-0">
          <thead>
            <tr>
              {columnas.map((c) => (
                <th key={c.k} className={['numero', 'porcentaje'].includes(c.tipo) ? 'text-end' : ''}>
                  {c.label}
                </th>
              ))}
              {accionesFila && <th />}
            </tr>
          </thead>
          <tbody>
            {filas === null && (
              <tr>
                <td colSpan={columnas.length + 1} className="text-muted">
                  Cargando…
                </td>
              </tr>
            )}
            {filas && visibles.length === 0 && (
              <tr>
                <td colSpan={columnas.length + 1} className="text-muted">
                  Sin registros. {puedeEditar ? 'Use "+ Nuevo" o la Carga inicial desde la plantilla.' : ''}
                </td>
              </tr>
            )}
            {visibles.map((f) => (
              <tr
                key={String(f[clave.k])}
                className={`fila-click ${tieneActivo && !f.activo ? 'inactivo' : ''}`}
                onClick={() => setEditando({ valores: { ...f }, esNuevo: false })}
              >
                {columnas.map((c) => (
                  <td key={c.k} className={['numero', 'porcentaje'].includes(c.tipo) ? 'text-end' : ''}>
                    {c.clave ? <span className="id">{mostrar(c, f[c.k])}</span> : mostrar(c, f[c.k])}
                  </td>
                ))}
                {accionesFila && <td onClick={(e) => e.stopPropagation()}>{accionesFila(f, cargar)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {editando && (
        <Formulario
          titulo={titulo}
          campos={campos}
          catalogos={catalogos}
          inicial={editando.valores}
          esNuevo={editando.esNuevo}
          soloLectura={!puedeEditar}
          ruta={ruta}
          clave={clave}
          onCerrar={() => setEditando(null)}
          onGuardado={() => {
            setEditando(null)
            cargar()
            alGuardar?.()
          }}
        />
      )}
    </div>
  )
}

function mostrar(c, v) {
  switch (c.tipo) {
    case 'bool':
      return formato.siNo(v)
    case 'numero':
      return formato.numero(v)
    case 'porcentaje':
      return formato.porcentaje(v)
    case 'fecha':
      return formato.fecha(v)
    default:
      return v ?? ''
  }
}

function Formulario({ titulo, campos, catalogos, inicial, esNuevo, soloLectura, ruta, clave, onCerrar, onGuardado }) {
  const [v, setV] = useState(inicial)
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)

  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    setError(null)
    try {
      const cuerpo = {}
      for (const c of campos) {
        let x = v[c.k]
        if (['numero', 'porcentaje'].includes(c.tipo)) x = x === '' || x === null || x === undefined ? (c.clave ? 0 : null) : Number(x)
        if (['fecha', 'catalogo', 'opciones', 'ref', 'texto', 'area'].includes(c.tipo) && x === '') x = null
        cuerpo[c.k] = x
      }
      // Campos que la tabla no muestra (por ejemplo el Id interno) se conservan
      for (const k of Object.keys(inicial)) if (!(k in cuerpo)) cuerpo[k] = inicial[k]
      if (esNuevo) await api.post(ruta, cuerpo)
      else await api.put(`${ruta}/${encodeURIComponent(inicial[clave.k])}`, cuerpo)
      onGuardado()
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }

  const pie = soloLectura ? (
    <button className="btn btn-outline-secondary" onClick={onCerrar}>
      Cerrar
    </button>
  ) : (
    <>
      <button type="button" className="btn btn-outline-secondary" onClick={onCerrar} disabled={guardando}>
        Cancelar
      </button>
      <button type="submit" form="form-maestro" className="btn btn-primary" disabled={guardando}>
        {guardando ? 'Guardando…' : 'Guardar'}
      </button>
    </>
  )

  return (
    <Modal titulo={`${esNuevo ? 'Nuevo' : soloLectura ? 'Detalle' : 'Editar'} · ${titulo ?? ''}`} onCerrar={onCerrar} pie={pie}>
      <Aviso error={error} />
      <form id="form-maestro" onSubmit={guardar}>
        <div className="row g-3">
          {campos.map((c) => (
            <div key={c.k} className={c.tipo === 'area' ? 'col-12' : c.tipo === 'bool' ? 'col-md-4' : 'col-md-6'}>
              <Campo
                c={c}
                valor={v[c.k]}
                catalogos={catalogos}
                deshabilitado={soloLectura || c.soloLectura || (c.clave && !esNuevo)}
                onChange={(x) => setV((prev) => ({ ...prev, [c.k]: x }))}
              />
            </div>
          ))}
        </div>
        {!esNuevo && !soloLectura && clave && <p className="small text-muted mt-3 mb-0">El código no se puede cambiar. Los cambios quedan en la auditoría.</p>}
      </form>
    </Modal>
  )
}

function Campo({ c, valor, catalogos, deshabilitado, onChange }) {
  const id = `campo-${c.k}`
  const etiqueta = (
    <label className="form-label small fw-semibold" htmlFor={id}>
      {c.label}
      {c.requerido && ' *'}
    </label>
  )
  const ayuda = c.ayuda && <div className="form-text">{c.ayuda}</div>
  const comun = { id, disabled: deshabilitado, required: c.requerido }

  if (c.tipo === 'bool')
    return (
      <div className="form-check form-switch mt-4">
        <input className="form-check-input" type="checkbox" {...comun} required={false} checked={!!valor} onChange={(e) => onChange(e.target.checked)} />
        <label className="form-check-label" htmlFor={id}>
          {c.label}
        </label>
      </div>
    )

  if (c.tipo === 'area')
    return (
      <>
        {etiqueta}
        <textarea className="form-control" rows={2} {...comun} value={valor ?? ''} onChange={(e) => onChange(e.target.value)} />
        {ayuda}
      </>
    )

  if (c.tipo === 'catalogo' || c.tipo === 'opciones' || c.tipo === 'ref') {
    return (
      <>
        {etiqueta}
        <Selector c={c} catalogos={catalogos} comun={comun} valor={valor} onChange={onChange} />
        {ayuda}
      </>
    )
  }

  if (c.tipo === 'porcentaje')
    return (
      <>
        {etiqueta}
        <div className="input-group">
          <input type="number" className="form-control" step="0.1" min="0" max="100" {...comun}
            value={valor === '' || valor === null || valor === undefined ? '' : Math.round(Number(valor) * 1000) / 10}
            onChange={(e) => onChange(e.target.value === '' ? '' : Number(e.target.value) / 100)} />
          <span className="input-group-text">%</span>
        </div>
        {ayuda}
      </>
    )

  return (
    <>
      {etiqueta}
      <input
        className="form-control"
        type={c.tipo === 'numero' ? 'number' : c.tipo === 'fecha' ? 'date' : 'text'}
        step={c.tipo === 'numero' ? 'any' : undefined}
        placeholder={c.placeholder}
        {...comun}
        value={c.tipo === 'fecha' ? String(valor ?? '').slice(0, 10) : valor ?? ''}
        onChange={(e) => onChange(e.target.value)}
      />
      {ayuda}
    </>
  )
}

function Selector({ c, catalogos, comun, valor, onChange }) {
  const lista = useLista(c.tipo === 'ref' ? c.ref.ruta : null)
  let opciones = []
  if (c.tipo === 'catalogo')
    opciones = [
      ...(catalogos[c.catalogo] ?? []).map((x) => ({ v: x.valor, t: x.descripcion ? `${x.valor} · ${x.descripcion}` : x.valor })),
      ...(c.extra ?? []).map((x) => ({ v: x, t: x })),
    ]
  if (c.tipo === 'opciones') opciones = c.opciones.map((x) => ({ v: x, t: x }))
  if (c.tipo === 'ref') opciones = [...(c.ref.extra ?? []), ...lista.map((x) => ({ v: x[c.ref.valor], t: `${x[c.ref.valor]} · ${x[c.ref.texto]}` }))]
  // Si el valor guardado ya no está en la lista, se muestra igual para no perderlo
  if (valor && !opciones.some((o) => o.v === valor)) opciones = [{ v: valor, t: valor }, ...opciones]
  return (
    <select className="form-select" {...comun} value={valor ?? ''} onChange={(e) => onChange(e.target.value)}>
      <option value="">{c.requerido ? 'Seleccione…' : '(ninguno)'}</option>
      {opciones.map((o) => (
        <option key={o.v} value={o.v}>
          {o.t}
        </option>
      ))}
    </select>
  )
}
