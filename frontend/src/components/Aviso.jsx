// Muestra un error de la API (mensaje y detalle) o un aviso de éxito
export default function Aviso({ error, exito, onCerrar }) {
  if (!error && !exito) return null
  return (
    <div className={`alert ${error ? 'alert-danger' : 'alert-success'} py-2 d-flex gap-2 align-items-start`}>
      <div className="flex-grow-1">
        <strong>{error ? error.message : exito}</strong>
        {error?.detalle && <div className="small mt-1">{error.detalle}</div>}
      </div>
      {onCerrar && <button type="button" className="btn-close" aria-label="Cerrar" onClick={onCerrar} />}
    </div>
  )
}
