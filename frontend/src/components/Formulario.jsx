import Modal from './Modal.jsx'

/** Formulario en ventana modal: el botón del pie envía el formulario (validación nativa del navegador). */
export function Formulario({ titulo, onCerrar, onGuardar, children, boton = 'Guardar', ancho = '' }) {
  return (
    <Modal titulo={titulo} ancho={ancho} onCerrar={onCerrar}
      pie={<><button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button><button form="form-modal" className="btn btn-primary">{boton}</button></>}>
      <form id="form-modal" className="row g-3" onSubmit={(e) => { e.preventDefault(); onGuardar() }}>{children}</form>
    </Modal>
  )
}

export function Campo({ l, children, col = 'col-12', ayuda }) {
  return (
    <div className={col}>
      <label className="form-label small fw-semibold">{l}</label>
      {children}
      {ayuda && <div className="form-text">{ayuda}</div>}
    </div>
  )
}
