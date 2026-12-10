import { formato } from '../lib/datos.js'

/*
  Piezas visuales del prototipo v3.1: tarjetas de indicador, barras con meta, barras apiladas,
  mapa de calor de carga y calendario de registro diario. Sin librerías externas.
  Semáforo: g (verde), a (ámbar), r (rojo), n (neutro).
*/

export function Seccion({ titulo, sub, children, acciones }) {
  return (
    <section className="sec">
      <div className="d-flex flex-wrap align-items-baseline gap-2 mb-2">
        <h2 className="h6 mb-0 me-2">{titulo}</h2>
        {sub && <span className="small text-muted">{sub}</span>}
        {acciones && <div className="ms-auto d-flex gap-2">{acciones}</div>}
      </div>
      {children}
    </section>
  )
}

export function Tarjeta({ titulo, sub, children }) {
  return (
    <div className="tarjeta h-100">
      <h3 className="h6 mb-1">{titulo}</h3>
      {sub && <p className="small text-muted mb-2">{sub}</p>}
      {children}
    </div>
  )
}

export function Tile({ l, v, s = 'n', sub, onClick, titulo }) {
  const Comp = onClick ? 'button' : 'div'
  return (
    <Comp type={onClick ? 'button' : undefined} className={`tile tile-${s} ${onClick ? 'tile-click' : ''}`} onClick={onClick} title={titulo}>
      <div className="tile-l">{l}</div>
      <div className="tile-v">{v}</div>
      {sub && <div className="tile-sub">{sub}</div>}
    </Comp>
  )
}

export function Tiles({ children }) {
  return <div className="tiles">{children}</div>
}

/** Barras horizontales; v en la misma escala que max; meta dibuja una línea vertical. */
export function Barras({ items, max = 100, unidad = '' }) {
  return (
    <div className="barras">
      {items.map((it, i) => {
        const tope = it.max ?? max
        const ancho = Math.max(0, Math.min(100, (100 * (it.v ?? 0)) / tope))
        const Comp = it.onClick ? 'button' : 'div'
        return (
          <Comp type={it.onClick ? 'button' : undefined} key={i} className={`barra ${it.onClick ? 'barra-click' : ''}`} onClick={it.onClick}>
            <span className="barra-l" title={it.l}>{it.l}</span>
            <span className="barra-pista">
              <span className={`barra-v s-${it.s ?? 'n'}`} style={{ width: `${ancho}%` }} />
              {it.meta != null && <span className="barra-meta" style={{ left: `${Math.min(100, (100 * it.meta) / tope)}%` }} />}
            </span>
            <span className="barra-t">{it.txt ?? `${formato.horas(it.v)}${unidad}`}</span>
          </Comp>
        )
      })}
      {items.length === 0 && <p className="small text-muted mb-0">Sin datos.</p>}
    </div>
  )
}

/** Barras apiladas horizontales con leyenda. items: [{ l, v: [n1, n2, …], onClick }] */
export function Apiladas({ items, colores, leyenda, max, unidad = ' h' }) {
  const tope = max ?? Math.max(1, ...items.map((it) => it.v.reduce((a, b) => a + b, 0)))
  return (
    <div>
      <div className="leyenda">
        {leyenda.map((t, i) => (
          <span key={t}>
            <i style={{ background: colores[i] }} /> {t}
          </span>
        ))}
      </div>
      <div className="barras">
        {items.map((it, i) => {
          const total = it.v.reduce((a, b) => a + b, 0)
          const Comp = it.onClick ? 'button' : 'div'
          return (
            <Comp type={it.onClick ? 'button' : undefined} key={i} className={`barra ${it.onClick ? 'barra-click' : ''}`} onClick={it.onClick}>
              <span className="barra-l" title={it.l}>{it.l}</span>
              <span className="barra-pista">
                {it.v.map((x, j) =>
                  x > 0 ? (
                    <span key={j} className="barra-seg" title={`${leyenda[j]}: ${formato.horas(x)}${unidad}`} style={{ width: `${(100 * x) / tope}%`, background: colores[j] }} />
                  ) : null,
                )}
              </span>
              <span className="barra-t">{formato.horas(total)}{unidad}</span>
            </Comp>
          )
        })}
        {items.length === 0 && <p className="small text-muted mb-0">Sin datos.</p>}
      </div>
    </div>
  )
}

const colorCarga = (p) => (p == null ? 'calor-0' : p > 1 ? 'calor-r' : p >= 0.85 ? 'calor-a' : p > 0 ? 'calor-g' : 'calor-0')

/** Mapa de calor de carga: filas = especialistas, columnas = semanas (% de la capacidad asignable). */
export function Calor({ filas, semanas, onClick }) {
  return (
    <div className="tabla-scroll">
      <table className="table table-sm tabla calor mb-0">
        <thead>
          <tr>
            <th>Especialista</th>
            {semanas.map((s) => (
              <th key={s} className="text-center">
                Sem. {formato.diaCorto(s)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {filas.map((f) => (
            <tr key={f.id} className={onClick ? 'fila-click' : ''} onClick={onClick ? () => onClick(f.id) : undefined}>
              <td className="text-nowrap">{f.l}</td>
              {f.carga.map((c) => (
                <td key={c.semana} className={`text-center ${colorCarga(c.pctCarga)}`} title={`${formato.horas(c.hhPendientes)} h pendientes de ${formato.horas(c.horasAsignables)} h asignables · ${c.situacion}`}>
                  {c.pctCarga == null ? '—' : `${Math.round(c.pctCarga * 100)} %`}
                </td>
              ))}
            </tr>
          ))}
          {filas.length === 0 && (
            <tr>
              <td colSpan={semanas.length + 1} className="text-muted">Sin especialistas.</td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  )
}

/** Calendario de registro diario: horas por especialista y día hábil; en rojo los días sin registro. */
export function CalendarioRegistro({ filas, dias, hoy, jornada, onClick }) {
  return (
    <div className="tabla-scroll">
      <table className="table table-sm tabla cal mb-0">
        <thead>
          <tr>
            <th>Especialista</th>
            {dias.map((d) => (
              <th key={d} className="text-center">{formato.diaCorto(d)}</th>
            ))}
            <th className="text-end">Días</th>
          </tr>
        </thead>
        <tbody>
          {filas.map((f) => (
            <tr key={f.id} className={onClick ? 'fila-click' : ''} onClick={onClick ? () => onClick(f.id) : undefined}>
              <td className="text-nowrap">{f.l}</td>
              {dias.map((d) => {
                const h = f.horasPorDia?.[d] ?? 0
                const futuro = d > hoy
                const hoyMismo = d === hoy
                const clase = futuro ? 'cal-fut' : h === 0 ? (hoyMismo ? 'cal-hoy' : 'cal-sin') : h > jornada ? 'cal-mas' : 'cal-ok'
                return (
                  <td key={d} className={`text-center ${clase}`} title={`${formato.fecha(d)}: ${formato.horas(h)} h`}>
                    {futuro ? '' : h === 0 ? (hoyMismo ? '·' : '0') : formato.horas(h)}
                  </td>
                )
              })}
              <td className="text-end text-nowrap">{f.resumen}</td>
            </tr>
          ))}
          {filas.length === 0 && (
            <tr>
              <td colSpan={dias.length + 2} className="text-muted">Sin especialistas.</td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  )
}

export function Etiqueta({ s = 'n', children }) {
  return <span className={`etq etq-${s}`}>{children}</span>
}

export const semaforoSituacion = (sit) =>
  ({
    Vencida: 'r', 'En riesgo': 'a', 'Inicio atrasado': 'a', 'En plazo': 'g', 'Terminada a tiempo': 'g', 'Terminada con desvío': 'a',
    'Sin línea base': 'a', 'Con actividades vencidas': 'r', 'Con desvío': 'a',
  })[sit] ?? 'n'

export const semaforoRegistro = (sit) => ({ 'Al día': 'g', 'Con omisiones': 'a', Crítico: 'r' })[sit] ?? 'n'

/** Tabla simple de pares etiqueta → valor (ficha). */
export function Kv({ pares }) {
  return (
    <dl className="kv mb-0">
      {pares.map(([k, v]) => (
        <div key={k}>
          <dt>{k}</dt>
          <dd>{v === null || v === undefined || v === '' ? '—' : v}</dd>
        </div>
      ))}
    </dl>
  )
}

/** Botones de exportación a Excel y CSV. */
export function BotonesExportar({ onExportar }) {
  return (
    <>
      <button type="button" className="btn btn-sm btn-outline-secondary" onClick={() => onExportar('xlsx')}>
        Exportar Excel
      </button>
      <button type="button" className="btn btn-sm btn-outline-secondary" onClick={() => onExportar('csv')}>
        CSV
      </button>
    </>
  )
}

/*
  RF-PRY-07 · Cronograma: por cada fila, la barra gris es la línea base (inicio y fin planificados) y la barra
  de color es lo estimado (inicio real o planificado → fin real, estimado o planificado). La línea vertical es hoy.
  filas: [{ id, l, sub, ini, fin, iniEst, finEst, s, onClick }] con fechas aaaa-mm-dd.
*/
const dia = (iso) => Math.round(Date.parse(String(iso).slice(0, 10) + 'T00:00:00Z') / 86400000)

export function Cronograma({ filas, hoy }) {
  const conFechas = filas.filter((f) => f.ini || f.iniEst)
  if (conFechas.length === 0) return <p className="small text-muted mb-0">Sin fechas planificadas.</p>
  const todas = conFechas.flatMap((f) => [f.ini, f.fin, f.iniEst, f.finEst]).filter(Boolean).map(dia)
  if (hoy) todas.push(dia(hoy))
  const min = Math.min(...todas)
  const max = Math.max(...todas) + 1
  const x = (iso) => (100 * (dia(iso) - min)) / (max - min)
  const ancho = (a, b) => Math.max(0.6, (100 * (dia(b) - dia(a) + 1)) / (max - min))
  // Marcas de mes
  const meses = []
  const d0 = new Date(min * 86400000)
  for (let m = new Date(Date.UTC(d0.getUTCFullYear(), d0.getUTCMonth() + 1, 1)); m.getTime() / 86400000 < max; m = new Date(Date.UTC(m.getUTCFullYear(), m.getUTCMonth() + 1, 1)))
    meses.push(m.toISOString().slice(0, 10))
  return (
    <div className="crono">
      <div className="crono-fila crono-eje">
        <span className="crono-l" />
        <span className="crono-pista">
          <span className="crono-mes" style={{ left: 0 }}>{formato.fecha(new Date(min * 86400000).toISOString())}</span>
          {meses.map((m) => <span key={m} className="crono-mes" style={{ left: `${x(m)}%` }}>{formato.mes(m)}</span>)}
        </span>
      </div>
      {filas.map((f) => {
        const Comp = f.onClick ? 'button' : 'div'
        const iniE = f.iniEst ?? f.ini
        const finE = f.finEst ?? f.fin
        return (
          <Comp type={f.onClick ? 'button' : undefined} key={f.id} className={`crono-fila ${f.onClick ? 'barra-click' : ''}`} onClick={f.onClick}>
            <span className="crono-l" title={f.l}>
              {f.l}
              {f.sub && <small className="d-block text-muted">{f.sub}</small>}
            </span>
            <span className="crono-pista">
              {f.ini && f.fin && (
                <span className="crono-base" style={{ left: `${x(f.ini)}%`, width: `${ancho(f.ini, f.fin)}%` }}
                  title={`Línea base: ${formato.fecha(f.ini)} – ${formato.fecha(f.fin)}`} />
              )}
              {iniE && finE && (
                <span className={`crono-est s-${f.s ?? 'n'}`} style={{ left: `${x(iniE)}%`, width: `${ancho(iniE, finE)}%` }}
                  title={`Estimado: ${formato.fecha(iniE)} – ${formato.fecha(finE)}`} />
              )}
              {hoy && <span className="crono-hoy" style={{ left: `${x(hoy)}%` }} />}
            </span>
          </Comp>
        )
      })}
      <div className="leyenda mt-1">
        <span><i style={{ background: '#c9ced6' }} /> Línea base</span>
        <span><i className="s-g" /> Estimado en plazo</span>
        <span><i className="s-a" /> En riesgo o con desvío</span>
        <span><i className="s-r" /> Vencida</span>
        <span><i style={{ background: '#1d3557', width: 2 }} /> Hoy</span>
      </div>
    </div>
  )
}
