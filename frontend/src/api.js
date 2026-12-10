// Cliente de la API. La sesión viaja en una cookie HttpOnly; el navegador la envía solo.
export class ErrorApi extends Error {
  constructor(mensaje, detalle, estado) {
    super(mensaje)
    this.detalle = detalle
    this.estado = estado
  }
}

async function pedir(metodo, ruta, cuerpo, { formulario = false } = {}) {
  let r
  try {
    r = await fetch(ruta, {
      method: metodo,
      credentials: 'same-origin',
      headers: cuerpo && !formulario ? { 'Content-Type': 'application/json' } : undefined,
      body: cuerpo ? (formulario ? cuerpo : JSON.stringify(cuerpo)) : undefined,
    })
  } catch {
    throw new ErrorApi('No se pudo conectar con la API. ¿Está corriendo el backend?')
  }

  const texto = await r.text()
  let datos = null
  try {
    datos = texto ? JSON.parse(texto) : null
  } catch {
    datos = null
  }

  if (!r.ok) {
    // Sesión vencida o cerrada: la aplicación vuelve al inicio de sesión
    if (r.status === 401 && !ruta.startsWith('/api/auth/')) window.dispatchEvent(new Event('sesion-expirada'))
    if (datos?.mensaje) throw new ErrorApi(datos.mensaje, datos.detalle, r.status)
    if (datos?.errors) throw new ErrorApi('Hay datos inválidos.', Object.values(datos.errors).flat().join(' '), r.status)
    if (r.status === 403) throw new ErrorApi('Su rol no tiene permiso para esta acción.', null, 403)
    if ([500, 502, 503, 504].includes(r.status) && !datos)
      throw new ErrorApi('No se pudo conectar con la API. ¿Está corriendo el backend en el puerto 5080?', null, r.status)
    throw new ErrorApi(`Error ${r.status} en la API.`, null, r.status)
  }
  return datos
}

export const api = {
  get: (ruta) => pedir('GET', ruta),
  post: (ruta, cuerpo) => pedir('POST', ruta, cuerpo ?? {}),
  put: (ruta, cuerpo) => pedir('PUT', ruta, cuerpo),
  subir: (ruta, formData) => pedir('POST', ruta, formData, { formulario: true }),
}
