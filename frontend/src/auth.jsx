import { createContext, useCallback, useContext, useEffect, useState } from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import { api } from './api.js'

const Ctx = createContext(null)

export function AuthProvider({ children }) {
  const [usuario, setUsuario] = useState(undefined) // undefined = comprobando; null = sin sesión

  const refrescar = useCallback(async () => {
    try {
      setUsuario(await api.get('/api/auth/yo'))
    } catch {
      setUsuario(null)
    }
  }, [])

  useEffect(() => {
    refrescar()
    const alExpirar = () => setUsuario(null)
    window.addEventListener('sesion-expirada', alExpirar)
    return () => window.removeEventListener('sesion-expirada', alExpirar)
  }, [refrescar])

  const salir = async () => {
    try {
      await api.post('/api/auth/logout')
    } finally {
      setUsuario(null)
    }
  }

  return <Ctx.Provider value={{ usuario, setUsuario, salir, refrescar }}>{children}</Ctx.Provider>
}

export const useAuth = () => useContext(Ctx)

export function RequiereSesion({ children }) {
  const { usuario } = useAuth()
  const loc = useLocation()
  if (usuario === undefined) return <p className="p-4 text-muted">Cargando…</p>
  if (!usuario) return <Navigate to="/ingresar" replace state={{ desde: loc.pathname }} />
  return children
}
