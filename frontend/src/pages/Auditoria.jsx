import { Fragment, useCallback, useEffect, useState } from 'react'
import { api } from '../api.js'
import { formato } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'

// P-03 · Consulta de la auditoría (RF-SEG-07, RF-SEG-08). Solo lectura.
export default function Auditoria() {
  const [f, setF] = useState({ desde: '', hasta: '', usuario: '', accion: '', entidad: '' })
  const [pagina, setPagina] = useState(1)
  const [datos, setDatos] = useState(null)
  const [opciones, setOpciones] = useState({ acciones: [], entidades: [] })
  const [abierto, setAbierto] = useState(null)
  const [error, setError] = useState(null)

  const consultar = useCallback(
    (p = 1) => {
      const q = new URLSearchParams({ pagina: p, tamano: 50 })
      // Los días se interpretan en hora de Lima (UTC-5)
      if (f.desde) q.set('desde', `${f.desde}T00:00:00-05:00`)
      if (f.hasta) q.set('hasta', `${f.hasta}T23:59:59-05:00`)
      for (const k of ['usuario', 'accion', 'entidad']) if (f[k]) q.set(k, f[k])
      setError(null)
      api.get(`/api/auditoria?${q}`).then((d) => {
        setDatos(d)
        setPagina(p)
      }).catch(setError)
    },
    [f],
  )

  useEffect(() => {
    api.get('/api/auditoria/opciones').then(setOpciones).catch(() => {})
    consultar(1)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const paginas = datos ? Math.max(1, Math.ceil(datos.total / datos.tamano)) : 1

  return (
    <>
      <h1 className="titulo">Auditoría</h1>
      <p className="q">Inicios de sesión, cambios de datos con su valor anterior y nuevo, cambios de rol y cargas. Nadie puede modificarla ni borrarla.</p>

      <form className="row g-2 align-items-end mb-3" onSubmit={(e) => { e.preventDefault(); consultar(1) }}>
        <div className="col-6 col-md-2">
          <label className="form-label small">Desde</label>
          <input type="date" className="form-control" value={f.desde} onChange={(e) => setF({ ...f, desde: e.target.value })} />
        </div>
        <div className="col-6 col-md-2">
          <label className="form-label small">Hasta</label>
          <input type="date" className="form-control" value={f.hasta} onChange={(e) => setF({ ...f, hasta: e.target.value })} />
        </div>
        <div className="col-md-2">
          <label className="form-label small">Usuario</label>
          <input className="form-control" value={f.usuario} onChange={(e) => setF({ ...f, usuario: e.target.value })} />
        </div>
        <div className="col-md-2">
          <label className="form-label small">Acción</label>
          <select className="form-select" value={f.accion} onChange={(e) => setF({ ...f, accion: e.target.value })}>
            <option value="">Todas</option>
            {opciones.acciones.map((a) => <option key={a}>{a}</option>)}
          </select>
        </div>
        <div className="col-md-2">
          <label className="form-label small">Entidad</label>
          <select className="form-select" value={f.entidad} onChange={(e) => setF({ ...f, entidad: e.target.value })}>
            <option value="">Todas</option>
            {opciones.entidades.map((a) => <option key={a}>{a}</option>)}
          </select>
        </div>
        <div className="col-md-2">
          <button className="btn btn-primary w-100">Filtrar</button>
        </div>
      </form>

      <Aviso error={error} />

      <div className="tabla-scroll">
        <table className="table table-sm tabla mb-0">
          <thead>
            <tr>
              <th>Fecha y hora</th>
              <th>Usuario</th>
              <th>Acción</th>
              <th>Entidad</th>
              <th>ID</th>
              <th>Detalle</th>
              <th>Origen</th>
            </tr>
          </thead>
          <tbody>
            {datos?.filas.map((e) => (
              <Fragment key={e.id}>
                <tr className="fila-click" onClick={() => setAbierto(abierto === e.id ? null : e.id)}>
                  <td className="text-nowrap">{formato.fechaHora(e.fechaUtc)}</td>
                  <td>{e.usuario}<div className="small text-muted">{e.roles}</div></td>
                  <td><span className="badge text-bg-light border">{e.accion}</span></td>
                  <td>{e.entidad}</td>
                  <td className="small">{e.entidadId}</td>
                  <td className="small">{e.detalle}{(e.valoresAnteriores || e.valoresNuevos) && <span className="text-primary"> · ver cambios</span>}</td>
                  <td className="small">{e.origen}</td>
                </tr>
                {abierto === e.id && (e.valoresAnteriores || e.valoresNuevos) && (
                  <tr>
                    <td colSpan={7}>
                      <div className="row g-2">
                        <div className="col-md-6">
                          <div className="small fw-semibold">Valor anterior</div>
                          <pre className="json">{bonito(e.valoresAnteriores)}</pre>
                        </div>
                        <div className="col-md-6">
                          <div className="small fw-semibold">Valor nuevo</div>
                          <pre className="json">{bonito(e.valoresNuevos)}</pre>
                        </div>
                      </div>
                    </td>
                  </tr>
                )}
              </Fragment>
            ))}
            {datos && datos.filas.length === 0 && (
              <tr>
                <td colSpan={7} className="text-muted">Sin eventos para estos filtros.</td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {datos && (
        <div className="d-flex align-items-center gap-2 mt-2 small">
          <button className="btn btn-sm btn-outline-secondary" disabled={pagina <= 1} onClick={() => consultar(pagina - 1)}>← Anterior</button>
          <span>Página {pagina} de {paginas} · {datos.total} eventos</span>
          <button className="btn btn-sm btn-outline-secondary" disabled={pagina >= paginas} onClick={() => consultar(pagina + 1)}>Siguiente →</button>
        </div>
      )}
    </>
  )
}

const bonito = (j) => {
  if (!j) return '—'
  try {
    return JSON.stringify(JSON.parse(j), null, 2)
  } catch {
    return j
  }
}
