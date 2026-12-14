import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { MVP_ACTUAL, ROLES, puede, tablerosDe } from '../permisos.js'
import { formato } from '../lib/datos.js'
import { Etiqueta } from '../components/Graficos.jsx'

// P-02 · Inicio por rol: tableros permitidos y bandeja de alertas (RF-ALE-04)
export default function Inicio() {
  const { usuario } = useAuth()
  const tableros = tablerosDe(usuario)
  const [alertas, setAlertas] = useState(null)
  const [tipo, setTipo] = useState('')
  const [persona, setPersona] = useState('')

  useEffect(() => {
    api.get('/api/alertas').then(setAlertas).catch(() => setAlertas([]))
  }, [])

  const tipos = useMemo(() => [...new Set((alertas ?? []).map((a) => a.tipo))].sort(), [alertas])
  const personas = useMemo(() => [...new Set((alertas ?? []).map((a) => a.persona).filter(Boolean))].sort(), [alertas])
  const visibles = (alertas ?? []).filter((a) => (!tipo || a.tipo === tipo) && (!persona || a.persona === persona))

  const accesos = [
    { si: puede.leerTickets, a: '/tickets', t: 'Mesa de ayuda', d: 'Registrar, clasificar, asignar y seguir tickets con su SLA.' },
    { si: puede.hojaTareas, a: '/hoja-tareas', t: usuario.roles.includes('Especialista') ? 'Registrar mi Hoja de Tareas' : 'Revisar la Hoja de Tareas', d: 'Registro diario: mínimo 0,50 h y tramos de 0,25 h.' },
    { si: puede.leerAsignaciones, a: '/asignaciones', t: 'Cuadro de asignación', d: 'Asignar, aprobar y actualizar fechas con motivo.' },
    { si: puede.tableroEspecialistas, a: '/tableros/especialistas', t: 'Tablero de Especialistas', d: 'Registro diario, horas, asignaciones en riesgo y carga.' },
    { si: puede.leerCortes, a: '/cortes', t: 'Cortes', d: 'Fotografías inalterables para el comité y el cierre de mes.' },
    { si: puede.cargaInicial, a: '/carga-inicial', t: 'Cargar la plantilla v3.1', d: 'Maestros, trabajos, asignaciones y Hoja de Tareas del piloto.' },
    { si: puede.administrarUsuarios, a: '/usuarios', t: 'Usuarios y roles', d: 'Vincule a cada especialista con su persona del maestro.' },
  ].filter((x) => x.si(usuario))

  return (
    <>
      <h1 className="titulo">Hola, {usuario.nombre?.split(' ')[0] || usuario.usuario}</h1>
      <p className="q">Rol: {usuario.roles.map((r) => ROLES[r] ?? r).join(', ')}. Versión MVP {MVP_ACTUAL}B: disponibilidad y uptime, bolsa mensual de horas, tablero Consolidado, ítems de Infraestructura y Calidad, acuerdos y agenda de comité, proyectos y backlog por cliente, tickets y SLA, tableros de Calidad, Proyectos, Infraestructura, Soporte y Especialistas, Cuadro de asignación, Hoja de Tareas, alertas y cortes.</p>

      <div className="row g-3">
        <div className="col-lg-5">
          <div className="tarjeta h-100">
            <h2 className="h6">Sus tableros</h2>
            <p className="small text-muted">Según su rol (FSD, sección 7). Cada tablero se entrega con su MVP.</p>
            <div className="list-group">
              {tableros.map((t) =>
                t.mvp <= MVP_ACTUAL ? (
                  <Link key={t.id} to={`/tableros/${t.id}`} className="list-group-item list-group-item-action d-flex justify-content-between align-items-center">
                    <span className="fw-semibold">{t.nombre}</span>
                    <span className="pill">Abrir →</span>
                  </Link>
                ) : (
                  <div key={t.id} className="list-group-item d-flex justify-content-between align-items-center text-muted">
                    <span>{t.nombre}</span>
                    <span className="pill">Disponible en el MVP {t.mvp}</span>
                  </div>
                ),
              )}
              {tableros.length === 0 && <div className="list-group-item text-muted">Su rol no tiene tableros asignados.</div>}
            </div>
          </div>
        </div>
        <div className="col-lg-7">
          <div className="tarjeta h-100">
            <div className="d-flex flex-wrap align-items-center gap-2 mb-2">
              <h2 className="h6 mb-0 me-auto">Bandeja de alertas {alertas ? `(${visibles.length})` : ''}</h2>
              {tipos.length > 1 && (
                <select className="form-select form-select-sm w-auto" value={tipo} onChange={(e) => setTipo(e.target.value)}>
                  <option value="">Todas</option>
                  {tipos.map((t) => <option key={t}>{t}</option>)}
                </select>
              )}
              {personas.length > 1 && (
                <select className="form-select form-select-sm w-auto" value={persona} onChange={(e) => setPersona(e.target.value)}>
                  <option value="">Todas las personas</option>
                  {personas.map((p) => <option key={p}>{p}</option>)}
                </select>
              )}
            </div>
            {alertas === null && <p className="small text-muted mb-0">Cargando…</p>}
            {alertas && visibles.length === 0 && <p className="small text-muted mb-0">Sin alertas.</p>}
            <div className="list-group" style={{ maxHeight: 420, overflow: 'auto' }}>
              {visibles.map((a, i) => (
                <Link key={i} to={a.enlace} className="list-group-item list-group-item-action">
                  <div className="d-flex gap-2 align-items-baseline">
                    <Etiqueta s={a.nivel}>{a.tipo}</Etiqueta>
                    {a.persona && <span className="small fw-semibold">{a.persona}</span>}
                    <span className="small text-muted ms-auto">{formato.fecha(a.fecha)}</span>
                  </div>
                  <div className="small mt-1">{a.texto}</div>
                </Link>
              ))}
            </div>
          </div>
        </div>
      </div>

      {accesos.length > 0 && (
        <>
          <h2 className="h6 mt-4">Accesos</h2>
          <div className="row g-3">
            {accesos.map((x) => (
              <div className="col-md-6 col-xl-4" key={x.a}>
                <Link to={x.a} className="tarjeta d-block text-decoration-none text-reset h-100">
                  <div className="fw-semibold">{x.t} →</div>
                  <div className="small text-muted">{x.d}</div>
                </Link>
              </div>
            ))}
          </div>
        </>
      )}
    </>
  )
}
