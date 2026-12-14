import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { api } from '../api.js'
import TablaMaestro from '../components/TablaMaestro.jsx'
import Capacidad from './Capacidad.jsx'

const refCliente = { ruta: '/api/maestros/clientes', valor: 'idCliente', texto: 'nombre' }

// RF-MAE-01 a RF-MAE-06 (hojas MAE_ de la plantilla v3.1)
export const MAESTROS = {
  personas: {
    titulo: 'Personas',
    ruta: '/api/maestros/personas',
    descripcion: 'Responsables y especialistas. No se puede asignar trabajo a una persona inactiva (RF-MAE-01).',
    campos: [
      { k: 'idPersona', label: 'ID', tipo: 'texto', clave: true, requerido: true, placeholder: 'P001' },
      { k: 'nombre', label: 'Nombre', tipo: 'texto', requerido: true },
      { k: 'cargo', label: 'Cargo / rol', tipo: 'texto' },
      { k: 'frente', label: 'Frente', tipo: 'catalogo', catalogo: 'Frente', requerido: true },
      { k: 'especialidad', label: 'Especialidad', tipo: 'catalogo', catalogo: 'Rol del especialista' },
      { k: 'tipo', label: 'Tipo', tipo: 'catalogo', catalogo: 'Tipo de persona', requerido: true, enTabla: false },
      { k: 'correo', label: 'Correo', tipo: 'texto', enTabla: false },
      { k: 'horasSemanales', label: 'Horas semanales', tipo: 'numero', requerido: true, enTabla: false, ayuda: 'Base de 160 h al mes = 40 h por semana.' },
      { k: 'capacidadAsignable', label: '% capacidad asignable', tipo: 'porcentaje', requerido: true, ayuda: '90 % de 160 h = 144 h asignables al mes.' },
      { k: 'registraHojaTareas', label: 'Registra Hoja de Tareas', tipo: 'bool' },
      { k: 'activo', label: 'Activo', tipo: 'bool' },
    ],
  },
  clientes: {
    titulo: 'Clientes y contratos',
    ruta: '/api/maestros/clientes',
    descripcion: 'Sin ventana de servicio no se registran tickets con SLA contractual (RF-MAE-02).',
    campos: [
      { k: 'idCliente', label: 'ID', tipo: 'texto', clave: true, requerido: true, placeholder: 'CLI-XXXX' },
      { k: 'nombre', label: 'Razón social', tipo: 'texto', requerido: true },
      { k: 'idContrato', label: 'Contrato', tipo: 'texto' },
      { k: 'versionContrato', label: 'Versión / adenda', tipo: 'texto', enTabla: false },
      { k: 'serviciosContratados', label: 'Servicios contratados', tipo: 'area', enTabla: false },
      { k: 'criticidad', label: 'Criticidad', tipo: 'catalogo', catalogo: 'Criticidad del cliente' },
      { k: 'entornoAws', label: 'Entorno AWS', tipo: 'catalogo', catalogo: 'Entorno AWS' },
      { k: 'ventanaServicio', label: 'Ventana de servicio', tipo: 'catalogo', catalogo: 'Ventana de servicio' },
      { k: 'bolsaMensualHoras', label: 'Bolsa mensual (h)', tipo: 'numero' },
      { k: 'vigenteDesde', label: 'Vigente desde', tipo: 'fecha', enTabla: false },
      { k: 'vigenteHasta', label: 'Vigente hasta', tipo: 'fecha', enTabla: false },
      { k: 'responsableContractual', label: 'Responsable contractual', tipo: 'texto', enTabla: false },
      { k: 'reglaBolsa', label: 'Regla de cómputo de la bolsa', tipo: 'area', enTabla: false },
      { k: 'activo', label: 'Activo', tipo: 'bool' },
    ],
  },
  servicios: {
    titulo: 'Servicios (producto – cliente)',
    ruta: '/api/maestros/servicios',
    descripcion: '"Proyecto" en la Hoja de Tareas y el Cuadro de asignación, por ejemplo "Spectrum - BBXY SAF" (RF-MAE-03).',
    campos: [
      { k: 'nombre', label: 'Proyecto (producto – cliente)', tipo: 'texto', clave: true, requerido: true },
      { k: 'producto', label: 'Producto', tipo: 'texto', requerido: true },
      { k: 'idCliente', label: 'Cliente', tipo: 'ref', ref: refCliente, requerido: true },
      { k: 'tipo', label: 'Tipo', tipo: 'catalogo', catalogo: 'Tipo de proyecto / servicio', requerido: true },
      { k: 'activo', label: 'Activo', tipo: 'bool' },
    ],
  },
  servidores: {
    titulo: 'Servidores',
    ruta: '/api/maestros/servidores',
    descripcion: 'Cada servidor activo tiene cliente y SLA de uptime mensual (RF-MAE-05).',
    campos: [
      { k: 'idServidor', label: 'ID', tipo: 'texto', clave: true, requerido: true, placeholder: 'SRV-A-APP01' },
      { k: 'idCliente', label: 'Cliente', tipo: 'ref', ref: refCliente, requerido: true },
      { k: 'funcion', label: 'Función', tipo: 'catalogo', catalogo: 'Función del servidor' },
      { k: 'entornoAws', label: 'Entorno AWS', tipo: 'catalogo', catalogo: 'Entorno AWS' },
      { k: 'slaUptimePct', label: 'SLA de uptime (%)', tipo: 'numero', requerido: true, ayuda: 'Por ejemplo 99,9' },
      { k: 'excluyeMantenimientoPlanificado', label: 'Excluye mantenimiento planificado', tipo: 'bool', enTabla: false },
      { k: 'clausulaFuente', label: 'Cláusula fuente', tipo: 'area', enTabla: false },
      { k: 'responsable', label: 'Responsable', tipo: 'texto' },
      { k: 'activo', label: 'Activo', tipo: 'bool' },
    ],
  },
  sla: {
    titulo: 'Matriz SLA',
    ruta: '/api/maestros/sla',
    descripcion: 'Una fila por compromiso. Edita el Coordinador; la Gerencia aprueba. Un SLA contractual sin cláusula fuente no se activa (RF-MAE-04).',
    campos: [
      { k: 'idSla', label: 'ID', tipo: 'texto', clave: true, requerido: true, placeholder: 'SLA-INT-001' },
      { k: 'tipo', label: 'Tipo', tipo: 'catalogo', catalogo: 'Tipo de SLA', requerido: true },
      { k: 'idCliente', label: 'Cliente', tipo: 'ref', ref: { ...refCliente, extra: [{ v: 'TODOS', t: 'TODOS · todos los clientes' }] }, requerido: true },
      { k: 'idContrato', label: 'Contrato', tipo: 'texto', enTabla: false },
      { k: 'versionContrato', label: 'Versión del contrato', tipo: 'texto', enTabla: false },
      { k: 'servicio', label: 'Servicio', tipo: 'ref', ref: { ruta: '/api/maestros/servicios', valor: 'nombre', texto: 'producto' }, enTabla: false },
      { k: 'tipoItem', label: 'Tipo de ítem', tipo: 'catalogo', catalogo: 'Tipo de ticket', extra: ['Todos'], enTabla: false },
      { k: 'prioridad', label: 'Prioridad', tipo: 'catalogo', catalogo: 'Prioridad', extra: ['Todas'], requerido: true },
      { k: 'compromiso', label: 'Compromiso', tipo: 'catalogo', catalogo: 'Compromiso SLA', requerido: true },
      { k: 'valorHoras', label: 'Valor (h)', tipo: 'numero', requerido: true },
      { k: 'unidad', label: 'Unidad', tipo: 'opciones', opciones: ['Horas calendario', 'Horas hábiles'], requerido: true },
      { k: 'pausasPermitidas', label: 'Pausas permitidas', tipo: 'bool', enTabla: false },
      { k: 'clausulaFuente', label: 'Cláusula fuente', tipo: 'area', enTabla: false },
      { k: 'meta', label: 'Meta', tipo: 'texto', enTabla: false },
      { k: 'consecuencia', label: 'Consecuencia', tipo: 'area', enTabla: false },
      { k: 'vigenteDesde', label: 'Vigente desde', tipo: 'fecha', enTabla: false },
      { k: 'vigenteHasta', label: 'Vigente hasta', tipo: 'fecha', enTabla: false },
      { k: 'validadoPor', label: 'Validado por', tipo: 'texto', soloLectura: true, enTabla: false },
      { k: 'estado', label: 'Estado', tipo: 'opciones', opciones: ['Ejemplo', 'Vigente', 'Inactiva'], requerido: true },
    ],
  },
}

// MVP 1 · Registro de trabajos: códigos a los que se asigna y en los que se registran horas (RF-ASG-02, RF-HT-02)
MAESTROS.trabajos = {
  titulo: 'Registro de trabajos',
  ruta: '/api/trabajos',
  descripcion:
    'Códigos RQ-, ACT-, TCK- e ITM- que se asignan en el Cuadro y se usan en la Hoja de Tareas. Se cargan desde la plantilla (MAT_Tickets, MAT_Items, PRY_Actividades); desde el MVP 2 y 3 los crearán los módulos de tickets, ítems y proyectos.',
  campos: [
    { k: 'codigo', label: 'Código', tipo: 'texto', clave: true, requerido: true, placeholder: 'RQ-102040 / ACT-005 / TCK-00060 / ITM-0006' },
    { k: 'tipo', label: 'Tipo', tipo: 'texto', soloLectura: true, ayuda: 'Se deriva del prefijo del código.' },
    { k: 'titulo', label: 'Título', tipo: 'texto', requerido: true },
    { k: 'idAgrupador', label: 'Proyecto / backlog / operación', tipo: 'texto', placeholder: 'PRY-001, BKL-CLI-BBXY, OPS-MYS' },
    { k: 'frente', label: 'Frente', tipo: 'catalogo', catalogo: 'Frente' },
    { k: 'idCliente', label: 'Cliente', tipo: 'ref', ref: refCliente },
    { k: 'estado', label: 'Estado', tipo: 'texto' },
    { k: 'abierto', label: 'Abierto', tipo: 'bool' },
    { k: 'fuente', label: 'Fuente', tipo: 'texto', soloLectura: true },
  ],
}

const PESTANAS = [
  { id: 'personas', si: puede.leerMaestros },
  { id: 'clientes', si: puede.leerMaestros },
  { id: 'servicios', si: () => true },
  { id: 'servidores', si: puede.leerMaestros },
  { id: 'sla', si: puede.leerSla },
  { id: 'trabajos', si: () => true },
  { id: 'capacidad', si: puede.leerCapacidad, titulo: 'Capacidad (ausencias)' },
]

// P-04 · Maestros
export default function Maestros() {
  const { usuario } = useAuth()
  const visibles = PESTANAS.filter((p) => p.si(usuario))

  return (
    <>
      <h1 className="titulo">Maestros</h1>
      <p className="q">Alimentan las listas de selección de todos los módulos. Ningún campo de catálogo se digita libremente.</p>
      <ul className="nav nav-tabs subtabs mb-3">
        {visibles.map((p) => (
          <li className="nav-item" key={p.id}>
            <NavLink className="nav-link" to={`/maestros/${p.id}`}>
              {p.titulo ?? MAESTROS[p.id].titulo}
            </NavLink>
          </li>
        ))}
      </ul>
      <Routes>
        <Route index element={<Navigate to={visibles[0]?.id ?? 'servicios'} replace />} />
        {visibles.map((p) => (
          <Route key={p.id} path={p.id} element={<Pantalla id={p.id} usuario={usuario} />} />
        ))}
      </Routes>
    </>
  )
}

function Pantalla({ id, usuario }) {
  if (id === 'capacidad') return <Capacidad />
  const m = MAESTROS[id]
  const esSla = id === 'sla'
  const editar = esSla ? puede.editarSla(usuario) : id === 'trabajos' ? puede.editarTrabajos(usuario) : puede.editarMaestros(usuario)

  const aprobar =
    esSla && puede.aprobarSla(usuario)
      ? (fila, recargar) =>
          fila.estado !== 'Vigente' && (
            <button
              className="btn btn-sm btn-outline-success"
              onClick={async () => {
                try {
                  await api.post(`/api/maestros/sla/${encodeURIComponent(fila.idSla)}/aprobar`)
                  recargar()
                } catch (e) {
                  alert(e.message)
                }
              }}
            >
              Aprobar
            </button>
          )
      : null

  return (
    <TablaMaestro
      key={id}
      titulo={m.titulo}
      descripcion={m.descripcion}
      ruta={m.ruta}
      campos={m.campos}
      puedeEditar={editar}
      nuevo={esSla ? { estado: 'Ejemplo', idCliente: 'TODOS', unidad: 'Horas calendario' } : id === 'trabajos' ? { abierto: true, fuente: 'Registro manual', tipo: '' } : undefined}
      accionesFila={aprobar}
    />
  )
}
