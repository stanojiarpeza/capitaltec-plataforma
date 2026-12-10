import { useState } from 'react'
import { api } from '../api.js'
import { recargarCatalogos } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'

// RF-MAE-09 · Carga inicial desde la Plantilla Piloto de Matrices v3.1, con informe de rechazos
export default function CargaInicial() {
  const [archivo, setArchivo] = useState(null)
  const [resultado, setResultado] = useState(null)
  const [error, setError] = useState(null)
  const [cargando, setCargando] = useState(false)

  const cargar = async (ev) => {
    ev.preventDefault()
    if (!archivo) return
    setCargando(true)
    setError(null)
    setResultado(null)
    try {
      const fd = new FormData()
      fd.append('archivo', archivo)
      setResultado(await api.subir('/api/carga-inicial', fd))
      await recargarCatalogos()
    } catch (e) {
      setError(e)
    } finally {
      setCargando(false)
    }
  }

  const tot = (k) => (resultado ?? []).reduce((s, r) => s + (k === 'rechazos' ? r.rechazos.length : r[k]), 0)

  return (
    <>
      <h1 className="titulo">Carga inicial desde la plantilla</h1>
      <p className="q">
        Carga catálogos (CAT_), parámetros (PAR_) y maestros (MAE_) de la Plantilla Piloto de Matrices v3.1. Se puede repetir: los
        códigos existentes se actualizan. Las filas rechazadas se informan con su motivo para corregirlas en origen.
      </p>

      <form className="tarjeta d-flex flex-wrap gap-2 align-items-center mb-3" onSubmit={cargar}>
        <input type="file" accept=".xlsx" className="form-control" style={{ maxWidth: 460 }} onChange={(e) => setArchivo(e.target.files?.[0] ?? null)} />
        <button className="btn btn-primary" disabled={!archivo || cargando}>
          {cargando ? 'Cargando…' : 'Cargar plantilla'}
        </button>
        <span className="small text-muted">CapitalTec_Plantilla_Piloto_Matrices_v3.1.xlsx</span>
      </form>

      <Aviso error={error} />

      {resultado && (
        <>
          <div className="alert alert-light border">
            <strong>Resultado:</strong> {tot('nuevos')} registros nuevos, {tot('actualizados')} actualizados y {tot('rechazos')} rechazados. La
            carga quedó registrada en la auditoría.
          </div>
          <div className="tabla-scroll">
            <table className="table table-sm tabla mb-0">
              <thead>
                <tr>
                  <th>Hoja</th>
                  <th className="text-end">Nuevos</th>
                  <th className="text-end">Actualizados</th>
                  <th className="text-end">Rechazados</th>
                  <th>Motivos de rechazo</th>
                </tr>
              </thead>
              <tbody>
                {resultado.map((r) => (
                  <tr key={r.hoja}>
                    <td className="fw-semibold">{r.hoja}</td>
                    <td className="text-end">{r.nuevos}</td>
                    <td className="text-end">{r.actualizados}</td>
                    <td className={`text-end ${r.rechazos.length ? 'text-danger fw-semibold' : ''}`}>{r.rechazos.length}</td>
                    <td className="small">
                      {r.rechazos.map((x, i) => (
                        <div key={i}>{x.fila ? `Fila ${x.fila}: ` : ''}{x.motivo}</div>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </>
  )
}
