import { useEffect, useState } from 'react'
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
      <Telegram />
    </>
  )
}

// Vinculación con el bot de Telegram para registrar horas
function Telegram() {
  const [estado, setEstado] = useState(null)
  const [codigo, setCodigo] = useState(null)
  const [error, setError] = useState(null)

  const cargar = () => api.get('/api/telegram/estado').then(setEstado).catch(setError)
  useEffect(() => {
    cargar()
  }, [])

  const generar = async () => {
    setError(null)
    try {
      setCodigo(await api.post('/api/telegram/codigo'))
    } catch (e) {
      setError(e)
    }
  }

  const desvincular = async () => {
    setError(null)
    try {
      await api.post('/api/telegram/desvincular')
      setCodigo(null)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  if (!estado?.activo) return null
  const bot = estado.bot ? `@${estado.bot}` : 'el bot de horas'

  return (
    <div className="tarjeta mt-3" style={{ maxWidth: 460 }}>
      <h2 className="h6">Registro de horas por Telegram</h2>
      <Aviso error={error} />
      {estado.vinculado ? (
        <>
          <p className="small mb-2">
            Tu Telegram está vinculado{estado.nombreTelegram ? ` (${estado.nombreTelegram})` : ''}. Registra horas escribiendo a {bot}, por
            ejemplo: <code>/horas 3 ACT-039 detalle</code>
          </p>
          <button type="button" className="btn btn-outline-secondary btn-sm" onClick={desvincular}>
            Desvincular
          </button>
        </>
      ) : !estado.puedeVincular ? (
        <p className="small mb-0">Tu usuario no está vinculado a una persona del maestro. Pide al administrador que lo vincule.</p>
      ) : (
        <>
          <p className="small mb-2">
            Genera un código y envíalo en un chat privado a {bot} con <code>/vincular</code>. El código dura 10 minutos.
          </p>
          {codigo && (
            <div className="alert alert-info py-2">
              Escribe a {bot}: <code className="fs-6">/vincular {codigo.codigo}</code>
            </div>
          )}
          <div className="d-flex gap-2">
            <button type="button" className="btn btn-primary btn-sm" onClick={generar}>
              {codigo ? 'Generar otro código' : 'Generar código'}
            </button>
            {codigo && (
              <button type="button" className="btn btn-outline-secondary btn-sm" onClick={cargar}>
                Ya lo envié
              </button>
            )}
          </div>
        </>
      )}
    </div>
  )
}
