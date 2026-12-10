import { useCallback, useEffect, useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { ROLES, puede } from '../permisos.js'
import { useCatalogos, useLista } from '../lib/datos.js'
import Aviso from '../components/Aviso.jsx'
import Modal from '../components/Modal.jsx'

// P-03 · Usuarios y roles (RF-SEG-03, RF-SEG-04). Los usuarios no se borran: se desactivan.
export default function Usuarios() {
  const { usuario } = useAuth()
  const admin = puede.administrarUsuarios(usuario)
  const [lista, setLista] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [editando, setEditando] = useState(null)

  const cargar = useCallback(() => {
    api.get('/api/usuarios').then(setLista).catch((e) => {
      setLista([])
      setError(e)
    })
  }, [])
  useEffect(cargar, [cargar])

  const accion = async (u, ruta, texto, cuerpo) => {
    setError(null)
    setExito(null)
    try {
      await api.post(`/api/usuarios/${u.id}/${ruta}`, cuerpo)
      setExito(texto)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  const restablecerContrasena = (u) => {
    const temporal = window.prompt(`Contraseña temporal para ${u.usuario} (mínimo 10 caracteres, con mayúscula, minúscula, número y símbolo):`)
    if (temporal) accion(u, 'restablecer-contrasena', `Contraseña de ${u.usuario} restablecida. Entréguela por un canal seguro.`, { contrasenaTemporal: temporal })
  }

  return (
    <>
      <div className="d-flex flex-wrap align-items-start gap-2">
        <div className="me-auto">
          <h1 className="titulo">Usuarios y roles</h1>
          <p className="q">Cada usuario entra con contraseña y segundo factor. Un usuario no se borra: se desactiva y conserva su historial.</p>
        </div>
        {admin && (
          <button className="btn btn-primary" onClick={() => setEditando({ nuevo: true, roles: [], frentes: [] })}>
            + Nuevo usuario
          </button>
        )}
      </div>

      <Aviso error={error} exito={exito} onCerrar={() => { setError(null); setExito(null) }} />

      <div className="tabla-scroll">
        <table className="table table-sm table-hover tabla mb-0">
          <thead>
            <tr>
              <th>Usuario</th>
              <th>Nombre</th>
              <th>Roles</th>
              <th>Frentes</th>
              <th>Persona</th>
              <th>Segundo factor</th>
              <th>Estado</th>
              {admin && <th>Acciones</th>}
            </tr>
          </thead>
          <tbody>
            {lista === null && (
              <tr>
                <td colSpan={8} className="text-muted">Cargando…</td>
              </tr>
            )}
            {lista?.map((u) => (
              <tr key={u.id} className={u.activo ? '' : 'inactivo'}>
                <td className="id">{u.usuario}</td>
                <td>{u.nombreCompleto}</td>
                <td>{u.roles.map((r) => <span key={r} className="badge text-bg-light border me-1">{ROLES[r] ?? r}</span>)}</td>
                <td className="small">{u.frentes.join(', ')}</td>
                <td>{u.idPersona}</td>
                <td>{u.mfaConfigurado ? 'Configurado' : <span className="text-warning">Pendiente</span>}</td>
                <td>{!u.activo ? 'Desactivado' : u.bloqueado ? <span className="text-danger">Bloqueado</span> : 'Activo'}</td>
                {admin && (
                  <td className="text-nowrap">
                    <button className="btn btn-sm btn-outline-primary me-1" onClick={() => setEditando({ ...u })}>Editar</button>
                    {u.activo ? (
                      <button className="btn btn-sm btn-outline-danger me-1" onClick={() => window.confirm(`¿Desactivar a ${u.usuario}? Se cerrarán sus sesiones.`) && accion(u, 'desactivar', `${u.usuario} desactivado.`)}>Desactivar</button>
                    ) : (
                      <button className="btn btn-sm btn-outline-success me-1" onClick={() => accion(u, 'reactivar', `${u.usuario} reactivado.`)}>Reactivar</button>
                    )}
                    <button className="btn btn-sm btn-outline-secondary me-1" onClick={() => window.confirm(`¿Restablecer el segundo factor de ${u.usuario}? Deberá configurarlo de nuevo al ingresar.`) && accion(u, 'restablecer-mfa', `Segundo factor de ${u.usuario} restablecido.`)}>Restablecer MFA</button>
                    <button className="btn btn-sm btn-outline-secondary" onClick={() => restablecerContrasena(u)}>Contraseña</button>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {editando && (
        <FormUsuario
          inicial={editando}
          onCerrar={() => setEditando(null)}
          onGuardado={(texto) => {
            setEditando(null)
            setExito(texto)
            cargar()
          }}
        />
      )}
    </>
  )
}

function FormUsuario({ inicial, onCerrar, onGuardado }) {
  const catalogos = useCatalogos()
  const personas = useLista('/api/maestros/personas')
  const frentes = (catalogos['Frente'] ?? []).map((f) => f.valor)
  const [v, setV] = useState({
    usuario: inicial.usuario ?? '',
    nombreCompleto: inicial.nombreCompleto ?? '',
    correo: inicial.correo ?? '',
    idPersona: inicial.idPersona ?? '',
    contrasenaTemporal: '',
    roles: inicial.roles ?? [],
    frentes: inicial.frentes ?? [],
  })
  const [error, setError] = useState(null)
  const [guardando, setGuardando] = useState(false)
  const alternar = (k, x) => setV((p) => ({ ...p, [k]: p[k].includes(x) ? p[k].filter((y) => y !== x) : [...p[k], x] }))

  const guardar = async (ev) => {
    ev.preventDefault()
    setGuardando(true)
    setError(null)
    const cuerpo = { ...v, correo: v.correo || null, idPersona: v.idPersona || null }
    try {
      if (inicial.nuevo) await api.post('/api/usuarios', cuerpo)
      else await api.put(`/api/usuarios/${inicial.id}`, cuerpo)
      onGuardado(inicial.nuevo ? `Usuario ${v.usuario} creado. Configurará su segundo factor al ingresar por primera vez.` : `Usuario ${v.usuario} actualizado.`)
    } catch (e) {
      setError(e)
    } finally {
      setGuardando(false)
    }
  }

  return (
    <Modal
      titulo={inicial.nuevo ? 'Nuevo usuario' : `Editar · ${inicial.usuario}`}
      onCerrar={onCerrar}
      pie={
        <>
          <button className="btn btn-outline-secondary" onClick={onCerrar}>Cancelar</button>
          <button className="btn btn-primary" type="submit" form="form-usuario" disabled={guardando}>{guardando ? 'Guardando…' : 'Guardar'}</button>
        </>
      }
    >
      <Aviso error={error} />
      <form id="form-usuario" onSubmit={guardar} className="row g-3">
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Usuario *</label>
          <input className="form-control" required disabled={!inicial.nuevo} value={v.usuario} onChange={(e) => setV({ ...v, usuario: e.target.value })} />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Nombre completo *</label>
          <input className="form-control" required value={v.nombreCompleto} onChange={(e) => setV({ ...v, nombreCompleto: e.target.value })} />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Correo</label>
          <input className="form-control" type="email" value={v.correo} onChange={(e) => setV({ ...v, correo: e.target.value })} />
        </div>
        <div className="col-md-6">
          <label className="form-label small fw-semibold">Persona (maestro)</label>
          <select className="form-select" value={v.idPersona} onChange={(e) => setV({ ...v, idPersona: e.target.value })}>
            <option value="">(ninguna)</option>
            {personas.map((p) => (
              <option key={p.idPersona} value={p.idPersona}>{p.idPersona} · {p.nombre}</option>
            ))}
          </select>
          <div className="form-text">Vincula al especialista con su Hoja de Tareas (MVP 1).</div>
        </div>
        {inicial.nuevo && (
          <div className="col-md-6">
            <label className="form-label small fw-semibold">Contraseña temporal *</label>
            <input className="form-control" type="text" required value={v.contrasenaTemporal} onChange={(e) => setV({ ...v, contrasenaTemporal: e.target.value })} />
            <div className="form-text">Mínimo 10 caracteres con mayúscula, minúscula, número y símbolo.</div>
          </div>
        )}
        <div className="col-12">
          <div className="form-label small fw-semibold">Roles *</div>
          <div className="d-flex flex-wrap gap-3">
            {Object.entries(ROLES).map(([k, t]) => (
              <div className="form-check" key={k}>
                <input className="form-check-input" type="checkbox" id={`rol-${k}`} checked={v.roles.includes(k)} onChange={() => alternar('roles', k)} />
                <label className="form-check-label" htmlFor={`rol-${k}`}>{t}</label>
              </div>
            ))}
          </div>
        </div>
        {v.roles.includes('LiderFrente') && (
          <div className="col-12">
            <div className="form-label small fw-semibold">Frentes que lidera *</div>
            <div className="d-flex flex-wrap gap-3">
              {frentes.map((f) => (
                <div className="form-check" key={f}>
                  <input className="form-check-input" type="checkbox" id={`fr-${f}`} checked={v.frentes.includes(f)} onChange={() => alternar('frentes', f)} />
                  <label className="form-check-label" htmlFor={`fr-${f}`}>{f}</label>
                </div>
              ))}
              {frentes.length === 0 && <span className="small text-muted">Primero cargue los catálogos (Carga inicial).</span>}
            </div>
          </div>
        )}
      </form>
    </Modal>
  )
}
