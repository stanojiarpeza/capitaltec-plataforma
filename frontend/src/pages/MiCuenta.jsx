import { useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { ROLES } from '../permisos.js'
import Aviso from '../components/Aviso.jsx'

export default function MiCuenta() {
  const { usuario } = useAuth()
  const [v, setV] = useState({ actual: '', nueva: '', repetir: '' })
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)

  const cambiar = async (ev) => {
    ev.preventDefault()
    setError(null)
    setExito(null)
    if (v.nueva !== v.repetir) return setError(new Error('La nueva contraseña no coincide en los dos campos.'))
    try {
      await api.post('/api/auth/cambiar-contrasena', { actual: v.actual, nueva: v.nueva })
      setExito('Contraseña cambiada.')
      setV({ actual: '', nueva: '', repetir: '' })
    } catch (e) {
      setError(e)
    }
  }

  return (
    <>
      <h1 className="titulo">Mi cuenta</h1>
      <p className="q">
        {usuario.usuario} · {usuario.roles.map((r) => ROLES[r] ?? r).join(', ')}
        {usuario.idPersona ? ` · persona ${usuario.idPersona}` : ''}
      </p>
      <form className="tarjeta" style={{ maxWidth: 460 }} onSubmit={cambiar}>
        <h2 className="h6">Cambiar contraseña</h2>
        <Aviso error={error} exito={exito} />
        {[
          ['actual', 'Contraseña actual', 'current-password'],
          ['nueva', 'Nueva contraseña', 'new-password'],
          ['repetir', 'Repita la nueva contraseña', 'new-password'],
        ].map(([k, t, ac]) => (
          <div className="mb-3" key={k}>
            <label className="form-label small fw-semibold">{t}</label>
            <input type="password" className="form-control" autoComplete={ac} required value={v[k]} onChange={(e) => setV({ ...v, [k]: e.target.value })} />
          </div>
        ))}
        <div className="form-text mb-3">Mínimo 10 caracteres con mayúscula, minúscula, número y símbolo.</div>
        <button className="btn btn-primary">Cambiar contraseña</button>
      </form>
    </>
  )
}
