import { Link } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { MVP_ACTUAL, tablerosDe } from '../permisos.js'

/** Tableros que el rol puede ver (RF-TAB-10), con los de MVP posteriores marcados. */
export default function Tableros() {
  const { usuario } = useAuth()
  const lista = tablerosDe(usuario)
  return (
    <>
      <h1 className="titulo">Tableros</h1>
      <p className="q">Cada tablero tiene tres niveles: indicador, detalle y ficha del ítem. Se entregan con su MVP.</p>
      <div className="row g-3">
        {lista.map((t) => (
          <div className="col-md-6 col-xl-4" key={t.id}>
            {t.mvp <= MVP_ACTUAL ? (
              <Link to={`/tableros/${t.id}`} className="tarjeta d-block text-decoration-none text-reset h-100">
                <div className="fw-semibold">{t.nombre} →</div>
                <div className="small text-muted">Disponible</div>
              </Link>
            ) : (
              <div className="tarjeta h-100 text-muted">
                <div className="fw-semibold">{t.nombre}</div>
                <div className="small">Disponible en el MVP {t.mvp}</div>
              </div>
            )}
          </div>
        ))}
        {lista.length === 0 && <p className="text-muted">Su rol no tiene tableros asignados.</p>}
      </div>
    </>
  )
}
