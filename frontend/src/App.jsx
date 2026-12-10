import { Navigate, Route, Routes } from 'react-router-dom'
import { RequiereSesion, useAuth } from './auth.jsx'
import { puede } from './permisos.js'
import Layout from './components/Layout.jsx'
import Login from './pages/Login.jsx'
import Inicio from './pages/Inicio.jsx'
import Usuarios from './pages/Usuarios.jsx'
import Auditoria from './pages/Auditoria.jsx'
import Maestros from './pages/Maestros.jsx'
import Parametros from './pages/Parametros.jsx'
import CargaInicial from './pages/CargaInicial.jsx'
import MiCuenta from './pages/MiCuenta.jsx'
import HojaTareas from './pages/HojaTareas.jsx'
import Asignaciones from './pages/Asignaciones.jsx'
import FichaAsignacion from './pages/FichaAsignacion.jsx'
import TableroEspecialistas from './pages/TableroEspecialistas.jsx'
import Cortes from './pages/Cortes.jsx'
import Tickets from './pages/Tickets.jsx'
import FichaTicket from './pages/FichaTicket.jsx'
import TableroFrente from './pages/TableroFrente.jsx'
import Tableros from './pages/Tableros.jsx'
import Proyectos from './pages/Proyectos.jsx'
import FichaProyecto from './pages/FichaProyecto.jsx'
import FichaActividad from './pages/FichaActividad.jsx'
import TableroProyectos from './pages/TableroProyectos.jsx'
import Items from './pages/Items.jsx'
import FichaItem from './pages/FichaItem.jsx'
import Acuerdos, { Agenda, FichaAcuerdo } from './pages/Acuerdos.jsx'
import Disponibilidad from './pages/Disponibilidad.jsx'
import Bolsa from './pages/Bolsa.jsx'
import TableroConsolidado from './pages/TableroConsolidado.jsx'
import TableroCalidad from './pages/TableroCalidad.jsx'

function Solo({ si, children }) {
  const { usuario } = useAuth()
  return si(usuario) ? children : <p className="text-muted">Su rol no tiene acceso a esta pantalla.</p>
}

export default function App() {
  return (
    <Routes>
      <Route path="/ingresar" element={<Login />} />
      <Route
        element={
          <RequiereSesion>
            <Layout />
          </RequiereSesion>
        }
      >
        <Route index element={<Inicio />} />
        <Route path="maestros/*" element={<Maestros />} />
        <Route path="parametros/*" element={<Parametros />} />
        <Route path="usuarios" element={<Solo si={puede.verUsuarios}><Usuarios /></Solo>} />
        <Route path="auditoria" element={<Solo si={puede.verAuditoria}><Auditoria /></Solo>} />
        <Route path="carga-inicial" element={<Solo si={puede.cargaInicial}><CargaInicial /></Solo>} />
        <Route path="mi-cuenta" element={<MiCuenta />} />
        <Route path="hoja-tareas" element={<Solo si={puede.hojaTareas}><HojaTareas /></Solo>} />
        <Route path="asignaciones" element={<Solo si={puede.leerAsignaciones}><Asignaciones /></Solo>} />
        <Route path="asignaciones/:id" element={<Solo si={puede.leerAsignaciones}><FichaAsignacion /></Solo>} />
        <Route path="tableros/especialistas/*" element={<Solo si={puede.tableroEspecialistas}><TableroEspecialistas /></Solo>} />
        <Route path="cortes" element={<Solo si={puede.leerCortes}><Cortes /></Solo>} />
        <Route path="tickets" element={<Solo si={puede.leerTickets}><Tickets /></Solo>} />
        <Route path="tickets/:id" element={<Solo si={puede.leerTickets}><FichaTicket /></Solo>} />
        <Route path="proyectos" element={<Solo si={puede.leerProyectos}><Proyectos /></Solo>} />
        <Route path="proyectos/actividades/:id" element={<Solo si={puede.leerProyectos}><FichaActividad /></Solo>} />
        <Route path="proyectos/:id" element={<Solo si={puede.leerProyectos}><FichaProyecto /></Solo>} />
        <Route path="items" element={<Solo si={puede.leerItems}><Items /></Solo>} />
        <Route path="items/:id" element={<Solo si={puede.leerItems}><FichaItem /></Solo>} />
        <Route path="acuerdos" element={<Solo si={puede.leerAcuerdos}><Acuerdos /></Solo>} />
        <Route path="acuerdos/:id" element={<Solo si={puede.leerAcuerdos}><FichaAcuerdo /></Solo>} />
        <Route path="comites/agenda" element={<Solo si={puede.leerAcuerdos}><Agenda /></Solo>} />
        <Route path="disponibilidad" element={<Solo si={puede.leerDisponibilidad}><Disponibilidad /></Solo>} />
        <Route path="bolsa" element={<Solo si={puede.leerBolsa}><Bolsa /></Solo>} />
        <Route path="tableros/consolidado" element={<Solo si={puede.tableroConsolidado}><TableroConsolidado /></Solo>} />
        <Route path="tableros" element={<Tableros />} />
        <Route path="tableros/calidad/*" element={<Solo si={puede.tableroCalidad}><TableroCalidad /></Solo>} />
        <Route path="tableros/proyectos/*" element={<Solo si={puede.tableroProyectos}><TableroProyectos /></Solo>} />
        <Route path="tableros/infraestructura/*" element={<TableroFrente key="infra" tipo="infraestructura" />} />
        <Route path="tableros/soporte/*" element={<TableroFrente key="soporte" tipo="soporte" />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
