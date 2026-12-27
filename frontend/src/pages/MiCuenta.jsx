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
      <ConectarClaude />
      {usuario.roles.includes('Administrador') && <Recordatorios />}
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

// Recordatorio diario por correo a quien no registró horas (solo administrador)
function Recordatorios() {
  const [vista, setVista] = useState(null)
  const [para, setPara] = useState('')
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)
  const [enviando, setEnviando] = useState(false)

  useEffect(() => {
    api.get('/api/recordatorios/vista').then(setVista).catch(setError)
  }, [])

  const accion = async (fn) => {
    setError(null)
    setExito(null)
    setEnviando(true)
    try {
      const r = await fn()
      setExito(r?.mensaje ?? 'Listo.')
    } catch (e) {
      setError(e)
    } finally {
      setEnviando(false)
    }
  }

  if (!vista) return <Aviso error={error} />
  const fecha = new Date(vista.fecha + 'T12:00:00').toLocaleDateString('es-PE', { weekday: 'long', day: 'numeric', month: 'long' })

  return (
    <div className="tarjeta mt-3" style={{ maxWidth: 760 }}>
      <h2 className="h6">Recordatorio diario de horas por correo</h2>
      <Aviso error={error} exito={exito} />
      <p className="small mb-2">
        {vista.activo ? (
          <>
            Activo{vista.modoPrueba ? <b> en modo prueba</b> : ''}: cada día hábil a las 6:00 a. m. se escribe a quien no registró horas el día hábil
            anterior, con copia a su líder de frente y a gerencia.
          </>
        ) : (
          <>Desactivado: falta configurar el servidor de correo (SMTP) en el servidor.</>
        )}
      </p>
      <p className="small fw-semibold mb-1">
        Sin registro el {fecha}: {vista.lista.length}
      </p>
      {vista.lista.length > 0 && (
        <div className="table-responsive mb-3" style={{ maxHeight: 260 }}>
          <table className="table table-sm small mb-0">
            <thead>
              <tr>
                <th>Persona</th>
                <th>Frente</th>
                <th>Para</th>
                <th>Copia</th>
              </tr>
            </thead>
            <tbody>
              {vista.lista.map((p) => (
                <tr key={p.idPersona}>
                  <td>
                    {p.nombre} {p.yaEnviado && <span className="badge text-bg-success">enviado</span>}
                  </td>
                  <td>{p.frente}</td>
                  <td>{p.para ?? <span className="text-danger">sin correo</span>}</td>
                  <td>{p.copia.join(', ') || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {vista.activo && (
        <div className="d-flex flex-wrap gap-2 align-items-center">
          <input type="email" className="form-control form-control-sm" style={{ maxWidth: 260 }} placeholder="correo para la prueba" value={para} onChange={(e) => setPara(e.target.value)} />
          <button type="button" className="btn btn-outline-primary btn-sm" disabled={enviando || !para} onClick={() => accion(() => api.post('/api/recordatorios/prueba', { para }))}>
            Enviar correo de prueba
          </button>
          {vista.modoPrueba && (
            <button type="button" className="btn btn-outline-secondary btn-sm" disabled={enviando} onClick={() => accion(() => api.post('/api/recordatorios/enviar-prueba'))}>
              Enviar recordatorios ahora (prueba)
            </button>
          )}
        </div>
      )}
    </div>
  )
}

// Conexión con Claude Desktop por MCP: token personal que actúa con los permisos del usuario
function ConectarClaude() {
  const [tokens, setTokens] = useState(null)
  const [nuevo, setNuevo] = useState(null)
  const [error, setError] = useState(null)
  const [exito, setExito] = useState(null)

  const cargar = () => api.get('/api/mcp-tokens').then(setTokens).catch(setError)
  useEffect(() => {
    cargar()
  }, [])

  const generar = async () => {
    setError(null)
    setExito(null)
    try {
      setNuevo(await api.post('/api/mcp-tokens'))
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  const revocar = async (id) => {
    setError(null)
    try {
      const r = await api.post(`/api/mcp-tokens/${id}/revocar`)
      setExito(r.mensaje)
      setNuevo(null)
      cargar()
    } catch (e) {
      setError(e)
    }
  }

  const url = `${window.location.origin}/api/mcp`
  const config = nuevo
    ? JSON.stringify(
        {
          mcpServers: {
            capitaltec: {
              command: 'npx',
              args: ['-y', 'mcp-remote', url, ...(url.startsWith('http://') ? ['--allow-http'] : []), '--header', 'Authorization:${CAPITALTEC_TOKEN}'],
              env: { CAPITALTEC_TOKEN: `Bearer ${nuevo.token}` },
            },
          },
        },
        null,
        2,
      )
    : ''
  const fecha = (d) => (d ? new Date(d).toLocaleString('es-PE') : '—')

  return (
    <div className="tarjeta mt-3" style={{ maxWidth: 760 }}>
      <h2 className="h6">Conectar con Claude (asistente de IA)</h2>
      <Aviso error={error} exito={exito} />
      <p className="small mb-2">
        Con un token personal, Claude Desktop puede consultar tus horas y registrarlas por ti («registra 3 horas de ayer en ACT-002»). Actúa con tus
        permisos y puedes revocarlo cuando quieras. Vence a los 90 días.
      </p>

      {nuevo && (
        <div className="alert alert-warning small">
          <b>Copia esta configuración ahora: el token no se volverá a mostrar.</b> Pégala en el archivo de configuración de Claude Desktop
          (Configuración → Desarrollador → Editar configuración) y reinicia Claude Desktop. No compartas este token con nadie.
          <textarea className="form-control form-control-sm font-monospace mt-2" rows={12} readOnly value={config} onFocus={(e) => e.target.select()} />
        </div>
      )}

      {tokens && tokens.length > 0 && (
        <table className="table table-sm small mb-2">
          <thead>
            <tr>
              <th>Token</th>
              <th>Creado</th>
              <th>Último uso</th>
              <th>Vence</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {tokens.map((t) => (
              <tr key={t.id}>
                <td className="font-monospace">{t.prefijo}…</td>
                <td>{fecha(t.creadoEnUtc)}</td>
                <td>{fecha(t.ultimoUsoUtc)}</td>
                <td>{fecha(t.expiraEnUtc)}</td>
                <td>
                  <button type="button" className="btn btn-outline-danger btn-sm" onClick={() => revocar(t.id)}>
                    Revocar
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <button type="button" className="btn btn-outline-primary btn-sm" onClick={generar}>
        Generar token para Claude
      </button>
    </div>
  )
}
