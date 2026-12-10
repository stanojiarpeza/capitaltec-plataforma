import { ErrorApi } from '../api.js'

/*
  RF-TAB-09 · Exporta a Excel o CSV las columnas de una lista en pantalla.
  columnas: [{ t: 'Título', v: (fila) => valor }]. La exportación queda en la auditoría.
*/
export async function exportar(nombre, columnas, filas, formatoArchivo = 'xlsx') {
  const cuerpo = {
    nombre,
    formato: formatoArchivo,
    columnas: columnas.map((c) => c.t),
    filas: filas.map((f) => columnas.map((c) => {
      const v = c.v(f)
      return v === undefined ? null : v
    })),
  }
  const r = await fetch('/api/exportar', {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(cuerpo),
  })
  if (!r.ok) {
    let m = `Error ${r.status} al exportar.`
    try {
      m = (await r.json()).mensaje ?? m
    } catch {
      /* sin cuerpo */
    }
    throw new ErrorApi(m, null, r.status)
  }
  const blob = await r.blob()
  const disp = r.headers.get('Content-Disposition') ?? ''
  const archivo = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disp)?.[1] ?? `${nombre}.${formatoArchivo}`
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = decodeURIComponent(archivo)
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 2000)
}
