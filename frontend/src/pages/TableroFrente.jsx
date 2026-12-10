import { useEffect, useMemo, useState } from 'react'
import { Link, Route, Routes, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { puede } from '../permisos.js'
import { fechas, formato } from '../lib/datos.js'
import { exportar } from '../lib/exportar.js'
import Aviso from '../components/Aviso.jsx'
import { Barras, BotonesExportar, Etiqueta, Kv, Seccion, Tarjeta, Tile, Tiles } from '../components/Graficos.jsx'
import { COLS_TICKET, semSla, textoSla } from './Tickets.jsx'

const CONFIG = {
  infraestructura: {
    frente: 'Infraestructura',
    pregunta: '¿Los servicios están disponibles y seguros según lo pactado?',
    mvp4: ['Disponibilidad promedio del mes', 'Servidores que cumplen el SLA de uptime', 'Respaldos exitosos'],
    secciones4: ['Uptime de servidores por cliente frente al SLA contratado (mes en curso y últimos seis meses)', 'Disponibilidad por servicio', 'Respaldos'],
  },
  soporte: {
    frente: 'Mantenimiento y Soporte',
    pregunta: '¿Atendemos a tiempo y con calidad a cada cliente?',
    mvp4: ['Horas consumidas de la bolsa mensual y horas adicionales, por cliente'],
    secciones4: ['Tickets atendidos del mes y bolsa de horas por cliente (selector de mes y exportación)'],
  },
}

// RF-TAB-06 · ficha técnica de los indicadores del frente (sección 6.9 del documento v3.1)
const FICHAS = [
  { n: 'Cumplimiento de SLA contractual y de SLA interno, por compromiso', t: 'KPI', f: 'Tickets atendidos dentro del compromiso ÷ tickets atendidos con ese compromiso; por ID SLA, sin sumar porcentajes de reglas distintas (RF-SLA-04)', fu: 'Tickets, Matriz SLA, pausas', fr: 'Diaria', m: 'Por compromiso (cláusula del contrato)', u: 'Verde ≥ 95 %; ámbar ≥ 85 %; rojo < 85 % (ejemplo)', r: 'Responsable del frente' },
  { n: 'Tiempo de acuse y de atención (mediana y percentil 90)', t: 'KPI', f: 'Horas desde la recepción hasta el acuse y hasta la atención, con las pausas permitidas descontadas (RF-SLA-05)', fu: 'Fechas canónicas del ticket', fr: 'Semanal', m: 'Por definir en comité', u: 'Informativo', r: 'Responsable del frente' },
  { n: 'Ítems abiertos con más del 75 % del SLA consumido', t: 'KRI', f: 'Tickets sin atender con % de SLA de atención consumido ≥ umbral amarillo (RN-06)', fu: 'Recepción, objetivo SLA, pausas', fr: 'Diaria', m: '0', u: 'Amarillo desde 75 %; rojo desde 90 %; vencido sobre 100 %', r: 'Responsable del frente' },
  { n: 'Tasa de reapertura', t: 'KPI', f: 'Tickets cerrados en el periodo que fueron reabiertos ÷ tickets cerrados en el periodo (RF-TCK-09)', fu: 'Estado Reabierto', fr: 'Mensual', m: 'Por definir', u: 'Informativo', r: 'Luigi Limaylla' },
]

/** Tableros de Infraestructura (P-17) y de Mantenimiento y Soporte (P-18), con sus niveles 2 y 3 (RF-TAB-01 a 04). */
export default function TableroFrente({ tipo }) {
  const cfg = CONFIG[tipo]
  const { usuario } = useAuth()
  const [params, setParams] = useSearchParams()
  const [t, setT] = useState(null)
  const [error, setError] = useState(null)
  const [cortes, setCortes] = useState([])
  const [clientes, setClientes] = useState([])

  const mes = params.get('mes') ?? fechas.mesDe(fechas.hoyLima())
  const corte = params.get('corte') ?? ''
  const cliente = params.get('cliente') ?? ''
  const prioridad = params.get('prioridad') ?? ''
  const consulta = useMemo(() => {
    const q = new URLSearchParams()
    if (corte) q.set('corte', corte)
    else q.set('mes', mes)
    if (cliente) q.set('cliente', cliente)
    if (prioridad) q.set('prioridad', prioridad)
    return q.toString()
  }, [mes, corte, cliente, prioridad])

  useEffect(() => {
    setError(null)
    api.get(`/api/tableros/${tipo}?${consulta}`).then(setT).catch((e) => {
      setT(null)
      setError(e)
    })
  }, [tipo, consulta])
  // MVP 4B · disponibilidad y bolsa del mismo mes o corte
  const [op, setOp] = useState(null)
  useEffect(() => {
    api.get(`/api/tableros/operacion?${corte ? `corte=${corte}` : `mes=${mes}`}`).then(setOp).catch(() => setOp(null))
  }, [corte, mes])
  useEffect(() => {
    if (puede.leerCortes(usuario)) api.get('/api/cortes').then(setCortes).catch(() => setCortes([]))
    api.get('/api/tickets/opciones').then((o) => setClientes(o.clientes)).catch(() => setClientes([]))
  }, [usuario])

  const cambiar = (k, v) => {
    const q = new URLSearchParams(params)
    if (v) q.set(k, v)
    else q.delete(k)
    setParams(q)
  }

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div>
          <label className="form-label small mb-0">Mes</label>
          <input type="month" className="form-control form-control-sm" value={mes} disabled={!!corte} onChange={(e) => cambiar('mes', e.target.value)} />
        </div>
        {puede.leerCortes(usuario) && (
          <div>
            <label className="form-label small mb-0">Datos</label>
            <select className="form-select form-select-sm" value={corte} onChange={(e) => cambiar('corte', e.target.value)}>
              <option value="">En línea</option>
              {cortes.map((c) => <option key={c.id} value={c.id}>Corte {c.tipo.toLowerCase()} v{c.version} · {formato.fecha(c.fechaDatos)}{c.comite ? ` · ${c.comite}` : ''}</option>)}
            </select>
          </div>
        )}
        <div>
          <label className="form-label small mb-0">Cliente</label>
          <select className="form-select form-select-sm" value={cliente} onChange={(e) => cambiar('cliente', e.target.value)}>
            <option value="">Todos</option>
            {clientes.map((c) => <option key={c.idCliente} value={c.idCliente}>{c.idCliente} · {c.nombre}</option>)}
          </select>
        </div>
        <div>
          <label className="form-label small mb-0">Prioridad</label>
          <select className="form-select form-select-sm" value={prioridad} onChange={(e) => cambiar('prioridad', e.target.value)}>
            <option value="">Todas</option>
            {['P1 Crítica', 'P2 Alta', 'P3 Media', 'P4 Baja'].map((p) => <option key={p}>{p}</option>)}
          </select>
        </div>
        {t && (
          <div className="ms-auto d-flex flex-wrap gap-2">
            <span className="pill">{t.fuente === 'Corte' ? `Corte ${t.tipoCorte} · ${formato.fechaHora(t.fechaCorteUtc)}` : `En línea · ${formato.fechaHora(t.fechaCorteUtc)}`}</span>
            <span className="pill" title="Índice de calidad del dato (RN-19)">Calidad del dato: <b>{formato.pct0(t.indiceCalidad)}</b></span>
          </div>
        )}
      </div>
      <Aviso error={error} />
      {!t && !error && <p className="text-muted">Cargando…</p>}
      {t && (
        <Routes>
          <Route index element={<Nivel1 t={t} cfg={cfg} tipo={tipo} op={op} />} />
          <Route path="tickets" element={<ListaTickets t={t} />} />
          <Route path="cliente/:id" element={<Cliente t={t} />} />
          <Route path="metricas" element={<Metricas t={t} />} />
        </Routes>
      )}
    </>
  )
}

function useIr() {
  const navigate = useNavigate()
  const { search } = useLocation()
  return (ruta) => {
    if (ruta.startsWith('/')) return navigate(ruta)
    const [camino, extra] = ruta.split('?')
    const q = new URLSearchParams(search)
    if (extra) new URLSearchParams(extra).forEach((v, k) => q.set(k, v))
    navigate(`${camino}?${q}`)
  }
}

function Migas({ actual }) {
  const { search } = useLocation()
  const { pathname } = useLocation()
  const base = pathname.split('/').slice(0, 3).join('/')
  return (
    <div className="migas">
      <Link to={`${base}${search}`}>← Tablero</Link>
      {actual && <span className="text-muted"> / {actual}</span>}
    </div>
  )
}

function TablaTickets({ filas, vacio = 'Sin tickets.' }) {
  const navigate = useNavigate()
  return (
    <div className="tabla-scroll">
      <table className="table table-sm table-hover tabla mb-0">
        <thead>
          <tr><th>ID</th><th>Recepción</th><th>Cliente</th><th>Descripción</th><th>Prioridad</th><th>Asignado a</th><th>Estado</th><th>SLA de atención</th><th>Objetivo</th><th>Alertas</th></tr>
        </thead>
        <tbody>
          {filas.map((x) => (
            <tr key={x.idTicket} className="fila-click" onClick={() => navigate(`/tickets/${x.idTicket}`)}>
              <td className="id">{x.idTicket}</td>
              <td className="text-nowrap">{formato.lima(x.fechaRecepcion)}</td>
              <td>{x.idCliente}</td>
              <td>{x.descripcion}</td>
              <td className="text-nowrap">{x.prioridad}</td>
              <td>{x.ejecutor}</td>
              <td className="text-nowrap">{x.estado}</td>
              <td className="text-nowrap"><Etiqueta s={semSla(x.slaAtencion)}>{textoSla(x.slaAtencion)}</Etiqueta></td>
              <td className="small text-nowrap">{formato.lima(x.slaAtencion?.fechaObjetivo)}</td>
              <td className="small text-danger">{x.alertas.join(' ')}</td>
            </tr>
          ))}
          {filas.length === 0 && <tr><td colSpan={10} className="text-muted">{vacio}</td></tr>}
        </tbody>
      </table>
    </div>
  )
}

const pctTxt = (x) => (x.pct == null ? '—' : `${Math.round(x.pct * 100)} %`)
const semPct = (p) => (p == null ? 'n' : p >= 0.95 ? 'g' : p >= 0.85 ? 'a' : 'r')

// ---------------------------------------------------------------- Nivel 1

function Nivel1({ t, cfg, tipo, op }) {
  const ir = useIr()
  const b = t.base
  const destino = { tickets: 'tickets', riesgo: 'tickets?vista=riesgo', compromisos: '#compromisos', metricas: 'metricas' }
  const abiertos = b.tickets.filter((x) => x.abierto && x.estado !== 'Cancelado')
  const top = abiertos.filter((x) => !x.fechaAtencion && x.slaAtencion?.pct != null).sort((x, y) => y.slaAtencion.pct - x.slaAtencion.pct).slice(0, 12)
  const requerimientos = abiertos.filter((x) => x.tipoTicket === 'Requerimiento')
  // RF-PRY-02 · backlog BKL- por cliente (MVP 3): requerimientos RQ- abiertos y horas por completar
  const [backlog, setBacklog] = useState(null)
  useEffect(() => {
    if (tipo !== 'soporte') return
    api.get('/api/proyectos/actividades?tipo=Backlog&soloAbiertas=true').then(setBacklog).catch(() => setBacklog([]))
  }, [tipo])
  const reqPorCliente = Object.entries((backlog ?? []).reduce((a, x) => {
    const k = x.idCliente ?? '(sin cliente)'
    a[k] ??= { n: 0, h: 0 }
    a[k].n++
    a[k].h += x.horasPorCompletar ?? 0
    return a
  }, {}))
  // MVP 4 · vulnerabilidades del frente de Infraestructura (MOD-08)
  const [vulns, setVulns] = useState(null)
  useEffect(() => {
    if (tipo !== 'infraestructura') return
    api.get('/api/items?frente=Infraestructura&tipo=Vulnerabilidad').then(setVulns).catch(() => setVulns([]))
  }, [tipo])
  const vulnsFuera = (vulns ?? []).filter((x) => x.abierto && x.alertas.includes('remediación') && ['Crítica', 'Alta'].includes(x.severidad))
  const atendidosMes = b.tickets.filter((x) => x.fechaAtencion && x.fechaAtencion.slice(0, 7) === b.mes.slice(0, 7))
  const tramos = ['0-1', '1-3', '3-7', '7+']
  const prioridades = [...new Set(t.antiguedad.map((a) => a.nombre))]

  return (
    <>
      <h1 className="titulo">{t.titular}</h1>
      <p className="q"><b>Tablero de {cfg.frente}</b> · {cfg.pregunta} · Fuentes: tickets, Matriz SLA, pausas y Hoja de Tareas · {formato.mes(b.mes)} · hora de Lima</p>

      <Seccion titulo="Indicadores del frente" sub="Clic para el detalle">
        <Tiles>
          {t.indicadores.map((i) => (
            <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle}
              onClick={i.enlace ? () => (i.enlace === 'compromisos' ? document.getElementById('compromisos')?.scrollIntoView({ behavior: 'smooth' }) : ir(destino[i.enlace])) : undefined} />
          ))}
          {tipo === 'infraestructura' && vulns && (
            <Tile l="Vulnerabilidades críticas y altas fuera de plazo (KRI)" v={vulnsFuera.length} s={vulnsFuera.length > 0 ? 'r' : 'g'}
              sub={`${vulns.filter((x) => x.abierto).length} vulnerabilidades abiertas`} onClick={() => ir('/items?frente=Infraestructura&tipo=Vulnerabilidad')} />
          )}
          {op && (tipo === 'infraestructura' ? op.infra : op.bolsa).map((i) => (
            <Tile key={i.id} l={i.nombre} v={i.valor} s={i.semaforo} sub={i.detalle}
              onClick={i.enlace ? () => ir(i.enlace === 'bolsa' ? '/bolsa' : `/disponibilidad${t.fuente === 'Corte' ? '' : `?mes=${b.mes.slice(0, 7)}`}`) : undefined} />
          ))}
          {!op && cfg.mvp4.map((n) => <Tile key={n} l={n} v="—" s="n" sub="Sin datos de disponibilidad o bolsa (cortes anteriores al MVP 4B)" />)}
        </Tiles>
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Excepciones y alertas" sub={`${t.alertas.length} alertas de tickets (RF-ALE-01) · clic para la ficha`}>
            <div className="list-group" style={{ maxHeight: 300, overflow: 'auto' }}>
              {t.alertas.slice(0, 40).map((a, i) => (
                <Link key={i} to={`/tickets/${a.idTicket}`} className="list-group-item list-group-item-action small">
                  <Etiqueta s={a.nivel}>{a.tipo}</Etiqueta> <b>{a.idTicket}</b> · {a.cliente} · {a.texto}
                  <div className="text-muted">Debe actuar: {a.responsable}</div>
                </Link>
              ))}
              {t.alertas.length === 0 && <div className="list-group-item small text-muted">Sin alertas.</div>}
            </div>
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Cumplimiento de SLA por cliente" sub="Tickets atendidos en el mes · según la ventana de cada contrato · clic para sus compromisos">
            <Barras items={t.porCliente.map((c) => ({ l: `${c.clave} · ${c.nombre}`, v: c.pct == null ? 0 : c.pct * 100, meta: 95, s: semPct(c.pct), txt: c.evaluados ? `${pctTxt(c)} (${c.cumplidos}/${c.evaluados})` : 'sin atenciones', onClick: () => ir(`cliente/${c.clave}`) }))} />
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Tickets abiertos con mayor consumo de SLA" sub="Sin atender, ordenados por % del SLA de atención consumido · clic para la ficha (nivel 3)"
        acciones={<button className="btn btn-sm btn-outline-primary" onClick={() => ir('tickets')}>Ver todos los tickets del frente →</button>}>
        <TablaTickets filas={top} vacio="Sin tickets abiertos con SLA en curso." />
      </Seccion>

      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Antigüedad del backlog por prioridad" sub="Tickets abiertos según los días desde la recepción">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Prioridad</th><th className="text-end">&lt; 1 día</th><th className="text-end">1 a 3</th><th className="text-end">3 a 7</th><th className="text-end">&gt; 7 días</th></tr></thead>
              <tbody>
                {prioridades.map((p) => (
                  <tr key={p}>
                    <td>{p}</td>
                    {tramos.map((tr) => {
                      const n = t.antiguedad.find((a) => a.nombre === p && a.clave === tr)?.evaluados ?? 0
                      return <td key={tr} className={`text-end ${n && tr === '7+' ? 'calor-r' : n && tr === '3-7' ? 'calor-a' : ''}`}>{n || ''}</td>
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Cumplimiento de SLA por semana" sub="Tickets atendidos cada semana dentro del compromiso de atención">
            <Barras items={t.porSemana.map((s) => ({ l: s.nombre, v: s.pct == null ? 0 : s.pct * 100, meta: 95, s: semPct(s.pct), txt: s.evaluados ? `${pctTxt(s)} (${s.cumplidos}/${s.evaluados})` : '—' }))} />
          </Tarjeta>
        </div>
      </div>

      <Seccion titulo="Compromisos y SLA" sub="Cumplimiento por ID de compromiso, sin sumar porcentajes de reglas distintas (RF-SLA-04)">
        <div id="compromisos" className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>ID SLA</th><th>Compromiso</th><th className="text-end">Evaluados</th><th className="text-end">Cumplidos</th><th className="text-end">%</th><th>Clientes</th></tr></thead>
            <tbody>
              {t.porCompromiso.map((c) => (
                <tr key={c.clave}><td className="id">{c.clave}</td><td>{c.nombre}</td><td className="text-end">{c.evaluados}</td><td className="text-end">{c.cumplidos}</td><td className="text-end"><Etiqueta s={semPct(c.pct)}>{pctTxt(c)}</Etiqueta></td><td className="small">{c.detalle}</td></tr>
              ))}
              {t.porCompromiso.length === 0 && <tr><td colSpan={6} className="text-muted">Sin compromisos medidos en el mes.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {tipo === 'soporte' && (
        <div className="row g-3 sec">
          <div className="col-lg-6">
            <Tarjeta titulo="Tickets atendidos en el mes" sub={`${atendidosMes.length} tickets · horas de la Hoja de Tareas · la bolsa por cliente se calcula en el MVP 4`}>
              <table className="table table-sm tabla mb-0">
                <thead><tr><th>ID</th><th>Cliente</th><th>Atención</th><th className="text-end">H/H</th><th>SLA</th></tr></thead>
                <tbody>
                  {atendidosMes.slice(0, 15).map((x) => (
                    <tr key={x.idTicket}><td><Link className="id" to={`/tickets/${x.idTicket}`}>{x.idTicket}</Link></td><td>{x.idCliente}</td><td className="small">{formato.lima(x.fechaAtencion)}</td><td className="text-end">{formato.horas(x.hhRegistradas)}</td><td><Etiqueta s={semSla(x.slaAtencion)}>{textoSla(x.slaAtencion)}</Etiqueta></td></tr>
                  ))}
                  {atendidosMes.length === 0 && <tr><td colSpan={5} className="text-muted">Sin tickets atendidos en el mes.</td></tr>}
                </tbody>
              </table>
            </Tarjeta>
          </div>
          <div className="col-lg-6">
            <Tarjeta titulo="Backlog de requerimientos por cliente" sub={`Requerimientos RQ- abiertos en el backlog BKL- de cada cliente · ${requerimientos.length} tickets abiertos de tipo Requerimiento en la mesa`}>
              <Barras max={Math.max(1, ...reqPorCliente.map((r) => r[1].n))}
                items={reqPorCliente.map(([c, x]) => ({ l: c, v: x.n, txt: `${x.n} RQ · ${formato.horas(x.h)} h`, onClick: () => ir(`/proyectos?vista=backlog&cliente=${c}`) }))} />
            </Tarjeta>
          </div>
        </div>
      )}

      <Seccion titulo="Carga y responsables" sub="Tickets abiertos por ejecutor · la carga en horas está en el tablero de Especialistas">
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Ejecutor</th><th className="text-end">Abiertos</th><th className="text-end">SLA en rojo</th><th>Detalle</th></tr></thead>
            <tbody>
              {t.porResponsable.map((r) => (
                <tr key={r.clave || 'sin'}>
                  <td>{r.clave ? <Link to={`/tableros/especialistas/persona/${r.clave}`}>{r.nombre}</Link> : <span className="text-danger">{r.nombre}</span>}</td>
                  <td className="text-end">{r.evaluados}</td><td className="text-end">{r.cumplidos || ''}</td><td className="small">{r.detalle}</td>
                </tr>
              ))}
              {t.porResponsable.length === 0 && <tr><td colSpan={4} className="text-muted">Sin tickets abiertos.</td></tr>}
            </tbody>
          </table>
        </div>
      </Seccion>

      {tipo === 'infraestructura' && vulns && (
        <Seccion titulo="Vulnerabilidades y plazos de remediación" sub="Ítems ITM- de tipo Vulnerabilidad · plazo según la severidad (parámetro) · RF-ITM-02">
          <div className="tabla-scroll">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>ID</th><th>Vulnerabilidad</th><th>Cliente</th><th>Severidad</th><th>Registro</th><th>Límite</th><th>Estado</th><th>Alertas</th></tr></thead>
              <tbody>
                {vulns.filter((x) => x.abierto).map((x) => (
                  <tr key={x.idItem}>
                    <td><Link className="id" to={`/items/${x.idItem}`}>{x.idItem}</Link></td><td>{x.titulo}</td><td>{x.idCliente}</td><td>{x.severidad}</td>
                    <td className="small">{formato.fecha(x.fechaRegistro)}</td>
                    <td className={`small ${x.alertas.includes('remediación') ? 'text-danger fw-semibold' : ''}`}>{formato.fecha(x.limiteRemediacion)}</td>
                    <td className="small">{x.estado}</td><td className="small text-danger">{x.alertas}</td>
                  </tr>
                ))}
                {vulns.filter((x) => x.abierto).length === 0 && <tr><td colSpan={8} className="text-muted">Sin vulnerabilidades abiertas.</td></tr>}
              </tbody>
            </table>
          </div>
        </Seccion>
      )}

      {op && tipo === 'infraestructura' && <UptimeFrente op={op.b} />}
      {op && tipo === 'soporte' && <BolsaFrente op={op.b} />}

      <Seccion titulo="Origen y calidad del dato" sub="RF-TAB-02 · RN-19">
        <div className="row g-3">
          <div className="col-lg-5">
            <Tarjeta titulo={`Índice de calidad del dato: ${formato.pct0(t.indiceCalidad)}`} sub={`Umbral: ${formato.pct0(b.umbralCalidad)} · campos obligatorios por estado (FSD 5.2)`}>
              <Kv pares={[
                ['Tickets del frente (incluye sin frente)', b.tickets.length],
                ['Abiertos', abiertos.length],
                ['Campos evaluados', b.tickets.reduce((a, x) => a + x.camposEvaluados, 0)],
                ['Campos completos', b.tickets.reduce((a, x) => a + x.camposCompletos, 0)],
                ['Umbrales del semáforo SLA', `amarillo ${formato.pct0(b.umbralAmarillo)} · rojo ${formato.pct0(b.umbralRojo)}`],
                ['Datos', t.fuente === 'Corte' ? `Corte ${t.tipoCorte} (inalterable)` : 'En línea'],
              ]} />
            </Tarjeta>
          </div>
          <div className="col-lg-7">
            <Tarjeta titulo="Ficha técnica de los indicadores" sub="RF-TAB-06 · sección 6.9 del documento v3.1">
              <div className="tabla-scroll" style={{ maxHeight: 260 }}>
                <table className="table table-sm tabla mb-0">
                  <thead><tr><th>Indicador</th><th>Tipo</th><th>Fórmula</th><th>Fuente</th><th>Frecuencia</th><th>Meta</th><th>Umbrales</th><th>Responsable</th></tr></thead>
                  <tbody>{FICHAS.map((x) => <tr key={x.n}><td>{x.n}</td><td>{x.t}</td><td>{x.f}</td><td>{x.fu}</td><td>{x.fr}</td><td>{x.m}</td><td>{x.u}</td><td>{x.r}</td></tr>)}</tbody>
                </table>
              </div>
            </Tarjeta>
          </div>
        </div>
      </Seccion>
    </>
  )
}

// ---------------------------------------------------------------- Nivel 2

function ListaTickets({ t }) {
  const [params] = useSearchParams()
  const [error, setError] = useState(null)
  const [alerta, setAlerta] = useState(params.get('vista') === 'riesgo' ? 'riesgo' : '')
  const [soloAbiertos, setSoloAbiertos] = useState(true)
  const tipos = [...new Set(t.alertas.map((a) => a.tipo))].sort()
  const filas = t.base.tickets
    .filter((x) => !soloAbiertos || (x.abierto && x.estado !== 'Cancelado'))
    .filter((x) => !alerta || (alerta === 'riesgo' ? !x.fechaAtencion && x.slaAtencion?.pct >= t.base.umbralAmarillo : x.alertas.some((a) => a.startsWith(alerta))))
    .sort((x, y) => (y.slaAtencion?.pct ?? -1) - (x.slaAtencion?.pct ?? -1))
  return (
    <>
      <Migas actual="Tickets por alerta" />
      <h1 className="titulo">Tickets del frente {t.base.frente}</h1>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <div className="d-flex flex-wrap gap-2 align-items-end mb-2">
        <div>
          <label className="form-label small mb-0">Alerta</label>
          <select className="form-select form-select-sm" value={alerta} onChange={(e) => setAlerta(e.target.value)}>
            <option value="">Todas</option>
            <option value="riesgo">Más del 75 % del SLA consumido (KRI)</option>
            {tipos.map((x) => <option key={x}>{x}</option>)}
          </select>
        </div>
        <div className="form-check mb-1">
          <input id="ab" type="checkbox" className="form-check-input" checked={soloAbiertos} onChange={(e) => setSoloAbiertos(e.target.checked)} />
          <label htmlFor="ab" className="form-check-label small">Solo abiertos</label>
        </div>
        <div className="ms-auto"><BotonesExportar onExportar={(fmt) => exportar(`tickets-${t.base.frente}`, COLS_TICKET, filas, fmt).catch(setError)} /></div>
      </div>
      <TablaTickets filas={filas} />
    </>
  )
}

function Cliente({ t }) {
  const { id } = useParams()
  const [error, setError] = useState(null)
  const tk = t.base.tickets.filter((x) => x.idCliente === id)
  const c = t.porCliente.find((x) => x.clave === id)
  const nombre = tk[0]?.cliente ?? id
  const medidos = tk.flatMap((x) => [x.slaContractual, x.slaInternoAtencion, x.slaAcuse, x.slaAsignacion].filter((m) => m && (m.resultado === 'Cumplido' || m.resultado === 'Incumplido')))
  const porId = Object.values(medidos.reduce((a, m) => {
    a[m.idSla] ??= { idSla: m.idSla, nombre: `${m.tipo} · ${m.compromiso} · ${formato.horas(m.valorHoras)} h ${m.calendario}`, n: 0, ok: 0 }
    a[m.idSla].n++
    if (m.resultado === 'Cumplido') a[m.idSla].ok++
    return a
  }, {}))
  return (
    <>
      <Migas actual={nombre} />
      <h1 className="titulo">{nombre}: {c?.pct == null ? 'sin atenciones medidas en el mes' : `${Math.round(c.pct * 100)} % de cumplimiento del SLA de atención`}</h1>
      <p className="q">Ventana de servicio del contrato: {tk[0]?.ventanaServicio ?? '—'} · compromisos medidos por ID, en todo el historial de tickets del frente</p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Seccion titulo="Compromisos SLA del cliente">
        <table className="table table-sm tabla mb-0">
          <thead><tr><th>ID SLA</th><th>Compromiso</th><th className="text-end">Evaluados</th><th className="text-end">Cumplidos</th><th className="text-end">%</th></tr></thead>
          <tbody>
            {porId.map((x) => <tr key={x.idSla}><td className="id">{x.idSla}</td><td>{x.nombre}</td><td className="text-end">{x.n}</td><td className="text-end">{x.ok}</td><td className="text-end">{Math.round((100 * x.ok) / x.n)} %</td></tr>)}
            {porId.length === 0 && <tr><td colSpan={5} className="text-muted">Sin compromisos medidos.</td></tr>}
          </tbody>
        </table>
      </Seccion>
      <Seccion titulo="Tickets del cliente" acciones={<BotonesExportar onExportar={(fmt) => exportar(`tickets-${id}`, COLS_TICKET, tk, fmt).catch(setError)} />}>
        <TablaTickets filas={tk} />
      </Seccion>
    </>
  )
}

function Metricas({ t }) {
  const [error, setError] = useState(null)
  const cols = [
    { t: 'Grupo', v: (m) => m.grupo }, { t: 'Métrica', v: (m) => m.valor }, { t: 'N', v: (m) => m.n },
    { t: 'Promedio (h)', v: (m) => m.promedio }, { t: 'Mediana (h)', v: (m) => m.mediana }, { t: 'Percentil 90 (h)', v: (m) => m.p90 },
  ]
  return (
    <>
      <Migas actual="Métricas de tiempo" />
      <h1 className="titulo">Métricas de tiempo del frente {t.base.frente}</h1>
      <p className="q">RF-SLA-05: acuse, atención (con pausas permitidas descontadas), hasta cierre y demora de registro · horas calendario · {formato.mes(t.base.mes)}</p>
      <Aviso error={error} onCerrar={() => setError(null)} />
      <Seccion titulo="Por cliente, prioridad y tipo" acciones={<BotonesExportar onExportar={(fmt) => exportar('metricas-de-tiempo', cols, t.metricas, fmt).catch(setError)} />}>
        <table className="table table-sm tabla mb-0">
          <thead><tr><th>Grupo</th><th>Métrica</th><th className="text-end">N</th><th className="text-end">Promedio</th><th className="text-end">Mediana</th><th className="text-end">P90</th></tr></thead>
          <tbody>
            {t.metricas.map((m, i) => <tr key={i}><td>{m.grupo}</td><td>{m.valor}</td><td className="text-end">{m.n}</td><td className="text-end">{formato.horas(m.promedio)} h</td><td className="text-end">{formato.horas(m.mediana)} h</td><td className="text-end">{formato.horas(m.p90)} h</td></tr>)}
            {t.metricas.length === 0 && <tr><td colSpan={6} className="text-muted">Sin datos en el mes.</td></tr>}
          </tbody>
        </table>
      </Seccion>
    </>
  )
}

// ---------------------------------------------------------------- MVP 4B · disponibilidad y bolsa

const pctUp = (v, d = 2) => (v == null ? '—' : `${(v * 100).toLocaleString('es-PE', { minimumFractionDigits: d, maximumFractionDigits: d })} %`)
const semUp = (s) => ({ Cumple: 'g', 'En riesgo': 'a', Incumple: 'r' })[s] ?? 'n'
const semBol = (s) => ({ 'Dentro de la bolsa': 'g', 'Bolsa casi agotada': 'a', 'Con horas adicionales': 'r' })[s] ?? 'n'

function UptimeFrente({ op }) {
  const navigate = useNavigate()
  const delMes = op.uptime.filter((u) => u.mes === op.mes)
  const meses = [...new Set(op.uptime.map((u) => u.mes))].sort()
  const servidores = [...new Set(op.uptime.map((u) => u.idServidor))]
  return (
    <>
      <div className="row g-3 sec">
        <div className="col-lg-6">
          <Tarjeta titulo="Uptime del mes por servidor" sub="Línea: SLA contratado · clic para los eventos del servidor (MOD-10)">
            <Barras items={delMes.map((u) => ({
              l: `${u.idServidor} · ${u.idCliente}`, v: u.uptime == null ? 0 : u.uptime * 100, max: 100, meta: u.sla * 100, s: semUp(u.situacion),
              txt: pctUp(u.uptime, 3), onClick: () => navigate(`/disponibilidad?mes=${u.mes.slice(0, 7)}&servidor=${u.idServidor}`),
            }))} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <Tarjeta titulo="Cumplimiento del SLA de uptime · últimos 6 meses" sub="RF-UPT-05 · por servidor">
            <div className="tabla-scroll">
              <table className="table table-sm tabla mb-0">
                <thead><tr><th>Servidor</th>{meses.map((m) => <th key={m} className="text-end">{formato.mes(m).slice(0, 3)}</th>)}</tr></thead>
                <tbody>
                  {servidores.map((sv) => (
                    <tr key={sv}>
                      <td className="id">{sv}</td>
                      {meses.map((m) => {
                        const u = op.uptime.find((x) => x.idServidor === sv && x.mes === m)
                        return <td key={m} className="text-end">{u?.uptime == null ? '—' : <Etiqueta s={semUp(u.situacion)}>{pctUp(u.uptime)}</Etiqueta>}</td>
                      })}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Tarjeta>
        </div>
      </div>
      <Seccion titulo="Uptime de servidores por cliente frente al SLA contratado" sub="RN-15 y RN-16 · el mantenimiento planificado notificado se excluye solo si el contrato lo permite"
        acciones={<Link className="btn btn-sm btn-outline-primary" to={`/disponibilidad?mes=${op.mes.slice(0, 7)}`}>Eventos y uptime →</Link>}>
        <div className="tabla-scroll">
          <table className="table table-sm tabla mb-0">
            <thead><tr><th>Cliente</th><th>Servidor</th><th className="text-end">SLA</th><th className="text-end">Uptime</th><th className="text-end">Indisponibilidad</th><th className="text-end">Mant. excluido</th><th className="text-end">Margen</th><th>Situación</th></tr></thead>
            <tbody>
              {delMes.map((u) => (
                <tr key={u.idServidor} className="fila-click" onClick={() => navigate(`/disponibilidad?mes=${u.mes.slice(0, 7)}&servidor=${u.idServidor}`)}>
                  <td>{u.idCliente} · {u.cliente}</td><td className="id">{u.idServidor}</td><td className="text-end">{pctUp(u.sla, 1)}</td>
                  <td className="text-end fw-semibold">{pctUp(u.uptime, 3)}</td><td className="text-end">{u.minutosIndisponibilidad} min</td>
                  <td className="text-end">{u.minutosPlanificadosExcluidos} min</td><td className="text-end">{u.margen ?? '—'} de {u.minutosPermitidos}</td>
                  <td><Etiqueta s={semUp(u.situacion)}>{u.situacion}</Etiqueta></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="small text-muted mt-2 mb-0">Respaldos: sin fuente de datos todavía (la herramienta de monitoreo y respaldos está por definir, actividad A48).</p>
      </Seccion>
    </>
  )
}

function BolsaFrente({ op }) {
  const navigate = useNavigate()
  const delMes = op.bolsa.filter((x) => x.mes === op.mes)
  return (
    <Seccion titulo="Tickets atendidos y bolsa mensual de horas" sub="RN-12 · por cliente · clic para el reporte del cliente (selector de mes y exportación)"
      acciones={<Link className="btn btn-sm btn-outline-primary" to={`/bolsa?mes=${op.mes.slice(0, 7)}`}>Reporte de bolsa →</Link>}>
      <div className="row g-3">
        <div className="col-lg-6">
          <Tarjeta titulo="Consumo de la bolsa por cliente" sub="Línea: bolsa contratada">
            <Barras items={delMes.map((x) => ({
              l: `${x.idCliente} · ${x.cliente}`, v: x.horasComputadas, max: Math.max(x.bolsa, x.horasComputadas, 1), meta: x.bolsa, s: semBol(x.situacion),
              txt: `${formato.horas(x.horasComputadas)} de ${formato.horas(x.bolsa)} h`, onClick: () => navigate(`/bolsa?cliente=${x.idCliente}&mes=${x.mes.slice(0, 7)}`),
            }))} />
          </Tarjeta>
        </div>
        <div className="col-lg-6">
          <div className="tabla-scroll">
            <table className="table table-sm tabla mb-0">
              <thead><tr><th>Cliente</th><th className="text-end">Bolsa</th><th className="text-end">Dentro</th><th className="text-end">Adicionales</th><th className="text-end">Cerrados</th><th className="text-end">Pend. cierre</th><th>Situación</th></tr></thead>
              <tbody>
                {delMes.map((x) => (
                  <tr key={x.idCliente} className="fila-click" onClick={() => navigate(`/bolsa?cliente=${x.idCliente}&mes=${x.mes.slice(0, 7)}`)}>
                    <td>{x.idCliente}</td><td className="text-end">{formato.horas(x.bolsa)}</td><td className="text-end">{formato.horas(x.dentro)}</td>
                    <td className="text-end">{formato.horas(x.adicionales)}</td><td className="text-end">{x.ticketsCerrados}</td><td className="text-end">{x.pendientesCierre}</td>
                    <td><Etiqueta s={semBol(x.situacion)}>{x.situacion}</Etiqueta></td>
                  </tr>
                ))}
                {delMes.length === 0 && <tr><td colSpan={7} className="text-muted">Ningún cliente tiene bolsa mensual.</td></tr>}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </Seccion>
  )
}
