import { useEffect, useState } from 'react'
import { api } from '../api.js'

// Catálogos cerrados (RF-MAE-07): se cargan una vez y se comparten entre pantallas
let cacheCatalogos = null
const suscriptores = new Set()

export async function recargarCatalogos() {
  const lista = await api.get('/api/catalogos')
  const mapa = {}
  for (const c of lista) {
    if (!c.activo) continue
    ;(mapa[c.catalogo] ??= []).push(c)
  }
  cacheCatalogos = mapa
  suscriptores.forEach((f) => f(mapa))
  return mapa
}

export function useCatalogos() {
  const [mapa, setMapa] = useState(cacheCatalogos)
  useEffect(() => {
    suscriptores.add(setMapa)
    if (!cacheCatalogos) recargarCatalogos().catch(() => setMapa({}))
    return () => suscriptores.delete(setMapa)
  }, [])
  return mapa ?? {}
}

// Lista de otra entidad para un selector (por ejemplo, clientes para un servicio)
export function useLista(ruta) {
  const [lista, setLista] = useState([])
  useEffect(() => {
    if (!ruta) return
    api.get(ruta).then(setLista).catch(() => setLista([]))
  }, [ruta])
  return lista
}

// Formatos de pantalla (RNF-15): dd/mm/aaaa, coma decimal, hora de Lima
const fNum = new Intl.NumberFormat('es-PE', { maximumFractionDigits: 3 })
const fPct = new Intl.NumberFormat('es-PE', { style: 'percent', maximumFractionDigits: 1 })
const fFechaHora = new Intl.DateTimeFormat('es-PE', { dateStyle: 'short', timeStyle: 'medium', timeZone: 'America/Lima' })

export const formato = {
  numero: (v) => (v === null || v === undefined || v === '' ? '' : fNum.format(Number(v))),
  porcentaje: (v) => (v === null || v === undefined || v === '' ? '' : fPct.format(Number(v))),
  fecha: (v) => {
    if (!v) return ''
    const [a, m, d] = String(v).slice(0, 10).split('-')
    return `${d}/${m}/${a}`
  },
  fechaHora: (v) => (v ? fFechaHora.format(new Date(String(v).endsWith('Z') ? v : v + 'Z')) : ''),
  siNo: (v) => (v ? 'Sí' : 'No'),
  // Fecha y hora ya expresadas en hora de Lima (sin zona): dd/mm/aaaa hh:mm
  lima: (v) => {
    if (!v) return ''
    const s = String(v)
    const [a, m, d] = s.slice(0, 10).split('-')
    return `${d}/${m}/${a} ${s.slice(11, 16)}`
  },
  // Valor para <input type="datetime-local">
  inputLima: (v) => (v ? String(v).slice(0, 16) : ''),
  horas: (v) => (v === null || v === undefined || v === '' ? '' : fHoras.format(Number(v))),
  pct0: (v) => (v === null || v === undefined || v === '' ? '—' : fPct0.format(Number(v))),
  mes: (v) => {
    if (!v) return ''
    const [a, m] = String(v).slice(0, 7).split('-')
    return new Intl.DateTimeFormat('es-PE', { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(Date.UTC(+a, +m - 1, 1)))
  },
  diaCorto: (v) => {
    if (!v) return ''
    const [, m, d] = String(v).slice(0, 10).split('-')
    return `${d}/${m}`
  },
}

const fHoras = new Intl.NumberFormat('es-PE', { minimumFractionDigits: 0, maximumFractionDigits: 2 })
const fPct0 = new Intl.NumberFormat('es-PE', { style: 'percent', maximumFractionDigits: 0 })

// Fechas como texto aaaa-mm-dd (sin desfase de zona horaria)
export const fechas = {
  hoyLima: () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima' }).format(new Date()),
  mesDe: (iso) => String(iso).slice(0, 7),
  sumarMeses: (mes, n) => {
    const [a, m] = mes.split('-').map(Number)
    const d = new Date(Date.UTC(a, m - 1 + n, 1))
    return `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, '0')}`
  },
  diaSemana: (iso) => new Date(iso + 'T12:00:00Z').getUTCDay(), // 0 = domingo
}

/** Ahora en hora de Lima para <input type="datetime-local">: aaaa-mm-ddThh:mm */
export function ahoraLimaInput() {
  const p = Object.fromEntries(
    new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
      .formatToParts(new Date())
      .map((x) => [x.type, x.value]),
  )
  return `${p.year}-${p.month}-${p.day}T${p.hour}:${p.minute}`
}
