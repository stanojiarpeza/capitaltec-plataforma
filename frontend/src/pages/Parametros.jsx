import { useMemo, useState } from 'react'
import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { formato, recargarCatalogos, useCatalogos } from '../lib/datos.js'
import TablaMaestro from '../components/TablaMaestro.jsx'

const valorParametro = (p) => (p.tipo === 'Porcentaje' ? formato.porcentaje(p.valor) : p.tipo === 'Número' ? formato.numero(p.valor) : p.valor)

const SECCIONES = [
  {
    id: 'generales',
    titulo: 'Parámetros',
    ruta: '/api/parametros',
    descripcion: 'Cambiar un parámetro modifica los cálculos desde ese momento y queda en la auditoría. Los valores de ejemplo se marcan como tales hasta su aprobación (RF-MAE-08).',
    campos: [
      { k: 'clave', label: 'Clave', tipo: 'texto', clave: true, requerido: true, enTabla: false },
      { k: 'nombre', label: 'Parámetro', tipo: 'texto', requerido: true },
      { k: 'valor', label: 'Valor', tipo: 'texto', requerido: true, ayuda: 'Porcentaje como fracción (0.9 = 90 %); hora como 09:00; fecha como 2026-11-16.' },
      { k: 'tipo', label: 'Tipo', tipo: 'opciones', opciones: ['Número', 'Porcentaje', 'Hora', 'Fecha', 'Texto'], requerido: true },
      { k: 'unidad', label: 'Unidad', tipo: 'texto' },
      { k: 'estado', label: 'Estado', tipo: 'opciones', opciones: ['Ejemplo', 'Aprobado'], requerido: true },
      { k: 'nota', label: 'Nota', tipo: 'area', enTabla: false },
    ],
  },
  {
    id: 'matriz',
    titulo: 'Matriz impacto × urgencia',
    ruta: '/api/parametros/matriz-prioridad',
    descripcion: 'La prioridad de un ticket se calcula con esta matriz; no se digita (RN-03).',
    campos: [
      { k: 'id', label: 'N.°', tipo: 'numero', clave: true, enTabla: false, soloLectura: true },
      { k: 'impacto', label: 'Impacto', tipo: 'catalogo', catalogo: 'Impacto', requerido: true },
      { k: 'urgencia', label: 'Urgencia', tipo: 'catalogo', catalogo: 'Urgencia', requerido: true },
      { k: 'prioridad', label: 'Prioridad', tipo: 'catalogo', catalogo: 'Prioridad', requerido: true },
    ],
  },
  {
    id: 'horas-estado',
    titulo: 'Horas máximas por estado',
    ruta: '/api/parametros/horas-por-estado',
    descripcion: 'Un ticket que supera las horas de su estado genera la alerta indicada (RF-ALE-01, MVP 2).',
    campos: [
      { k: 'estado', label: 'Estado del ticket', tipo: 'catalogo', catalogo: 'Estado ticket', clave: true, requerido: true },
      { k: 'horasMaximas', label: 'Horas máximas', tipo: 'numero' },
      { k: 'alerta', label: 'Alerta que genera', tipo: 'texto' },
    ],
  },
  {
    id: 'plazos',
    titulo: 'Plazos de remediación',
    ruta: '/api/parametros/plazos-remediacion',
    descripcion: 'Días para remediar una vulnerabilidad según su severidad (RF-ITM-02, MVP 4).',
    campos: [
      { k: 'severidad', label: 'Severidad', tipo: 'catalogo', catalogo: 'Severidad', clave: true, requerido: true },
      { k: 'dias', label: 'Plazo (días)', tipo: 'numero', requerido: true },
    ],
  },
  {
    id: 'feriados',
    titulo: 'Feriados',
    ruta: '/api/maestros/feriados',
    descripcion: 'Un feriado no cuenta como día hábil en el registro diario ni en el SLA 5×8 (RF-MAE-06).',
    campos: [
      { k: 'fecha', label: 'Fecha', tipo: 'fecha', clave: true, requerido: true },
      { k: 'descripcion', label: 'Descripción', tipo: 'texto', requerido: true },
    ],
  },
  { id: 'catalogos', titulo: 'Catálogos' },
]

// P-05 · Parámetros, y catálogos cerrados (RF-MAE-07)
export default function Parametros() {
  const { usuario } = useAuth()
  const editar = puede.editarParametros(usuario)
  return (
    <>
      <h1 className="titulo">Parámetros y catálogos</h1>
      <p className="q">Reglas y umbrales parametrizados: ningún cálculo usa valores fijos en el código (RNF-14).</p>
      <ul className="nav nav-tabs subtabs mb-3">
        {SECCIONES.map((s) => (
          <li className="nav-item" key={s.id}>
            <NavLink className="nav-link" to={`/parametros/${s.id}`}>
              {s.titulo}
            </NavLink>
          </li>
        ))}
      </ul>
      <Routes>
        <Route index element={<Navigate to="generales" replace />} />
        {SECCIONES.filter((s) => s.ruta).map((s) => (
          <Route
            key={s.id}
            path={s.id}
            element={
              s.id === 'generales' ? (
                <TablaParametros s={s} editar={editar} />
              ) : (
                <TablaMaestro key={s.id} titulo={s.titulo} descripcion={s.descripcion} ruta={s.ruta} campos={s.campos} puedeEditar={editar} />
              )
            }
          />
        ))}
        <Route path="catalogos" element={<Catalogos editar={editar} />} />
      </Routes>
    </>
  )
}

function TablaParametros({ s, editar }) {
  // La última columna muestra el valor con formato (90 %, 09:00)
  return (
    <TablaMaestro
      titulo={s.titulo}
      descripcion={s.descripcion}
      ruta={s.ruta}
      campos={s.campos}
      puedeEditar={editar}
      accionesFila={(f) => <span className="small text-muted text-nowrap">{valorParametro(f)}</span>}
    />
  )
}

function Catalogos({ editar }) {
  const mapa = useCatalogos()
  const nombres = Object.keys(mapa).sort((a, b) => a.localeCompare(b, 'es'))
  const [sel, setSel] = useState('')
  const filtro = useMemo(() => (sel ? (f) => f.catalogo === sel : null), [sel])

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-center mb-2">
        <label className="small fw-semibold">Catálogo</label>
        <select className="form-select" style={{ maxWidth: 420 }} value={sel} onChange={(e) => setSel(e.target.value)}>
          <option value="">Todos ({nombres.length})</option>
          {nombres.map((n) => (
            <option key={n} value={n}>
              {n} ({mapa[n].length})
            </option>
          ))}
        </select>
      </div>
      <TablaMaestro
        key={sel}
        titulo="Catálogos"
        descripcion="Listas cerradas para todos los módulos, incluidos los códigos administrativos ADM-. Cada edición queda en la auditoría (RF-MAE-07)."
        ruta="/api/catalogos"
        campos={[
          { k: 'id', label: 'N.°', tipo: 'numero', clave: true, enTabla: false, soloLectura: true },
          { k: 'catalogo', label: 'Catálogo', tipo: 'opciones', opciones: nombres, requerido: true },
          { k: 'valor', label: 'Valor', tipo: 'texto', requerido: true },
          { k: 'descripcion', label: 'Descripción', tipo: 'texto' },
          { k: 'orden', label: 'Orden', tipo: 'numero', requerido: true },
          { k: 'activo', label: 'Activo', tipo: 'bool' },
        ]}
        puedeEditar={editar}
        nuevo={sel ? { catalogo: sel, orden: (mapa[sel]?.length ?? 0) + 1 } : undefined}
        filtroExtra={filtro}
        alGuardar={recargarCatalogos}
      />
    </>
  )
}
