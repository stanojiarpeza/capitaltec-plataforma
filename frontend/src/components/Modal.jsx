import { useEffect } from 'react'

// Ventana modal sin el JavaScript de Bootstrap (se cierra con Escape)
export default function Modal({ titulo, onCerrar, children, pie, ancho = 'modal-lg' }) {
  useEffect(() => {
    const tecla = (e) => e.key === 'Escape' && onCerrar()
    document.addEventListener('keydown', tecla)
    return () => document.removeEventListener('keydown', tecla)
  }, [onCerrar])

  return (
    <div className="modal mostrar" role="dialog" aria-modal="true" onMouseDown={(e) => e.target === e.currentTarget && onCerrar()}>
      <div className={`modal-dialog modal-dialog-scrollable ${ancho}`}>
        <div className="modal-content">
          <div className="modal-header">
            <h2 className="modal-title h5">{titulo}</h2>
            <button type="button" className="btn-close" aria-label="Cerrar" onClick={onCerrar} />
          </div>
          <div className="modal-body">{children}</div>
          {pie && <div className="modal-footer">{pie}</div>}
        </div>
      </div>
    </div>
  )
}
