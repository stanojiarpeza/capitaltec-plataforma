import { useState } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { QRCodeSVG } from 'qrcode.react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import Aviso from '../components/Aviso.jsx'

// P-01 · Inicio de sesión: contraseña y segundo factor (RF-SEG-02)
export default function Login() {
  const { usuario, setUsuario } = useAuth()
  const nav = useNavigate()
  const loc = useLocation()
  const [paso, setPaso] = useState('credenciales') // credenciales | configurar | codigo
  const [form, setForm] = useState({ usuario: '', contrasena: '' })
  const [codigo, setCodigo] = useState('')
  const [mfa, setMfa] = useState(null)
  const [error, setError] = useState(null)
  const [enviando, setEnviando] = useState(false)

  if (usuario) return <Navigate to={loc.state?.desde ?? '/'} replace />

  const ejecutar = async (fn) => {
    setEnviando(true)
    setError(null)
    try {
      await fn()
    } catch (e) {
      setError(e)
    } finally {
      setEnviando(false)
    }
  }

  const enviarCredenciales = (ev) => {
    ev.preventDefault()
    ejecutar(async () => {
      const r = await api.post('/api/auth/login', form)
      if (r.mfaConfigurado) setPaso('codigo')
      else {
        setMfa(await api.post('/api/auth/mfa/configurar'))
        setPaso('configurar')
      }
    })
  }

  const enviarCodigo = (ev) => {
    ev.preventDefault()
    ejecutar(async () => {
      const perfil = await api.post('/api/auth/mfa/verificar', { codigo })
      setUsuario(perfil)
      nav(loc.state?.desde ?? '/', { replace: true })
    })
  }

  const volver = () => {
    setPaso('credenciales')
    setCodigo('')
    setError(null)
  }

  return (
    <div className="login">
      <div className="caja">
        <div className="brand mb-1">
          <b className="fs-5">
            CapitalTec <span>·</span> Plataforma de gestión
          </b>
        </div>
        <p className="text-muted small mb-4">Acceso del personal autorizado</p>

        <Aviso error={error} />

        {paso === 'credenciales' && (
          <form onSubmit={enviarCredenciales}>
            <div className="mb-3">
              <label className="form-label">Usuario</label>
              <input className="form-control" autoComplete="username" autoFocus required value={form.usuario}
                onChange={(e) => setForm({ ...form, usuario: e.target.value })} />
            </div>
            <div className="mb-4">
              <label className="form-label">Contraseña</label>
              <input type="password" className="form-control" autoComplete="current-password" required value={form.contrasena}
                onChange={(e) => setForm({ ...form, contrasena: e.target.value })} />
            </div>
            <button className="btn btn-primary w-100" disabled={enviando}>
              {enviando ? 'Verificando…' : 'Continuar'}
            </button>
          </form>
        )}

        {paso === 'configurar' && mfa && (
          <form onSubmit={enviarCodigo}>
            <h2 className="h6">Configure su segundo factor</h2>
            <p className="small text-muted">
              Es su primer ingreso. Abra Google Authenticator, Microsoft Authenticator u otra aplicación similar en su
              teléfono, agregue una cuenta y escanee este código.
            </p>
            <div className="text-center my-3">
              <QRCodeSVG value={mfa.uri} size={180} />
            </div>
            <p className="small text-muted mb-1">Si no puede escanearlo, ingrese esta clave a mano:</p>
            <p className="font-monospace small bg-light rounded p-2 text-center">{mfa.clave}</p>
            <CampoCodigo codigo={codigo} setCodigo={setCodigo} />
            <button className="btn btn-primary w-100" disabled={enviando || codigo.length < 6}>
              {enviando ? 'Verificando…' : 'Activar y entrar'}
            </button>
            <button type="button" className="btn btn-link w-100 mt-1" onClick={volver}>
              Volver
            </button>
          </form>
        )}

        {paso === 'codigo' && (
          <form onSubmit={enviarCodigo}>
            <p className="small text-muted">Ingrese el código de 6 dígitos de su aplicación autenticadora.</p>
            <CampoCodigo codigo={codigo} setCodigo={setCodigo} autoFocus />
            <button className="btn btn-primary w-100" disabled={enviando || codigo.length < 6}>
              {enviando ? 'Verificando…' : 'Entrar'}
            </button>
            <button type="button" className="btn btn-link w-100 mt-1" onClick={volver}>
              Volver
            </button>
          </form>
        )}

        <p className="small text-muted mt-4 mb-0">
          Por seguridad, la cuenta se bloquea temporalmente tras varios intentos fallidos y la sesión se cierra tras 30
          minutos sin actividad.
        </p>
      </div>
    </div>
  )
}

function CampoCodigo({ codigo, setCodigo, autoFocus }) {
  return (
    <div className="mb-3">
      <label className="form-label">Código</label>
      <input
        className="form-control codigo"
        inputMode="numeric"
        autoComplete="one-time-code"
        maxLength={6}
        autoFocus={autoFocus}
        value={codigo}
        onChange={(e) => setCodigo(e.target.value.replace(/\D/g, ''))}
      />
    </div>
  )
}
