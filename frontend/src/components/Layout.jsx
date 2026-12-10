import { NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { ROLES, puede } from '../permisos.js'

const hoy = new Intl.DateTimeFormat('es-PE', { dateStyle: 'full', timeZone: 'America/Lima' }).format(new Date())

export default function Layout() {
  const { usuario, salir } = useAuth()

  const pestanas = [
    { a: '/', t: 'Inicio', si: () => true, fin: true },
    { a: '/tableros', t: 'Tableros', si: () => true },
    { a: '/tickets', t: 'Mesa de ayuda', si: puede.leerTickets },
    { a: '/proyectos', t: 'Proyectos y backlog', si: puede.leerProyectos },
    { a: '/items', t: 'Ítems', si: puede.leerItems },
    { a: '/acuerdos', t: 'Comités y acuerdos', si: puede.leerAcuerdos },
    { a: '/disponibilidad', t: 'Disponibilidad', si: puede.leerDisponibilidad },
    { a: '/bolsa', t: 'Bolsa de horas', si: puede.leerBolsa },
    { a: '/hoja-tareas', t: usuario.roles.includes('Especialista') ? 'Mi Hoja de Tareas' : 'Hoja de Tareas', si: puede.hojaTareas },
    { a: '/asignaciones', t: 'Cuadro de asignación', si: puede.leerAsignaciones },
    { a: '/cortes', t: 'Cortes', si: puede.leerCortes },
    { a: '/maestros', t: 'Maestros', si: () => true },
    { a: '/parametros', t: 'Parámetros y catálogos', si: () => true },
    { a: '/usuarios', t: 'Usuarios y roles', si: puede.verUsuarios },
    { a: '/auditoria', t: 'Auditoría', si: puede.verAuditoria },
    { a: '/carga-inicial', t: 'Carga inicial', si: puede.cargaInicial },
  ].filter((p) => p.si(usuario))

  return (
    <>
      <header className="top no-print">
        <div className="d-flex flex-wrap align-items-baseline gap-3">
          <div className="brand d-flex flex-wrap align-items-baseline gap-3 me-auto">
            <b>
              CapitalTec <span>·</span> Plataforma de gestión y tableros
            </b>
            <small>MVP 4B · Disponibilidad y uptime, bolsa mensual de horas y tablero Consolidado</small>
          </div>
          <div className="usuario d-flex align-items-center gap-2">
            <span>
              <b className="text-white">{usuario.nombre || usuario.usuario}</b> · {usuario.roles.map((r) => ROLES[r] ?? r).join(', ')}
            </span>
            <NavLink to="/mi-cuenta" className="btn btn-sm btn-outline-light">
              Mi cuenta
            </NavLink>
            <button className="btn btn-sm btn-light" onClick={salir}>
              Salir
            </button>
          </div>
        </div>
        <nav className="tabs" aria-label="Secciones">
          {pestanas.map((p) => (
            <NavLink key={p.a} to={p.a} end={p.fin}>
              {p.t}
            </NavLink>
          ))}
        </nav>
      </header>
      <div className="ctx no-print">
        <span>
          Sesión de <strong>{usuario.usuario}</strong>
          {usuario.frentes?.length ? ' · frentes: ' + usuario.frentes.join(', ') : ''}
        </span>
        <span className="pill">{hoy}</span>
        <span className="pill">Hora de Lima (America/Lima)</span>
      </div>
      <main className="contenido">
        <Outlet />
      </main>
    </>
  )
}
