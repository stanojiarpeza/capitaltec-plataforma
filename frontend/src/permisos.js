// Espejo en pantalla de la matriz de permisos del FSD (sección 7).
// La API vuelve a validar todo: esto solo decide qué se muestra.
export const ROLES = {
  Administrador: 'Administrador',
  Gerencia: 'Gerencia',
  Coordinador: 'Coordinador',
  LiderFrente: 'Líder de frente',
  MesaAyuda: 'Mesa de ayuda',
  Especialista: 'Especialista',
  SecretariaComite: 'Secretaría de comité',
}

const tiene = (u, ...roles) => !!u && u.roles.some((r) => roles.includes(r))

export const puede = {
  verUsuarios: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador'),
  administrarUsuarios: (u) => tiene(u, 'Administrador'),
  verAuditoria: (u) => tiene(u, 'Administrador', 'Gerencia'),
  leerMaestros: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda'),
  editarMaestros: (u) => tiene(u, 'Administrador', 'Coordinador'),
  leerSla: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda'),
  editarSla: (u) => tiene(u, 'Coordinador'),
  aprobarSla: (u) => tiene(u, 'Gerencia'),
  editarParametros: (u) => tiene(u, 'Administrador', 'Coordinador'),
  cargaInicial: (u) => tiene(u, 'Administrador', 'Coordinador'),
  // MVP 1
  editarTrabajos: (u) => tiene(u, 'Administrador', 'Coordinador', 'LiderFrente'),
  leerAsignaciones: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'Especialista'),
  hojaTareas: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'Especialista'),
  leerCapacidad: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente'),
  editarCapacidad: (u) => tiene(u, 'Coordinador', 'LiderFrente'),
  leerCortes: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda'),
  corteManual: (u) => tiene(u, 'Coordinador'),
  tableroEspecialistas: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'Especialista'),
  verTodo: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador'),
  // MVP 2
  leerTickets: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda', 'Especialista'),
  registrarTickets: (u) => tiene(u, 'MesaAyuda') || (tiene(u, 'LiderFrente') && u.frentes.some((f) => ['Infraestructura', 'Mantenimiento y Soporte'].includes(f))),
  // MVP 3
  leerProyectos: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda', 'Especialista'),
  // MVP 4
  leerItems: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'MesaAyuda', 'Especialista'),
  leerAcuerdos: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente', 'SecretariaComite'),
  tableroCalidad: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador') || (tiene(u, 'LiderFrente') && u.frentes.includes('Calidad y Mejora Continua')),
  // MVP 4B
  leerDisponibilidad: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente'),
  leerBolsa: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'MesaAyuda') || (tiene(u, 'LiderFrente') && u.frentes.includes('Mantenimiento y Soporte')),
  tableroConsolidado: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador', 'LiderFrente'),
  tableroProyectos: (u) => tiene(u, 'Administrador', 'Gerencia', 'Coordinador') || (tiene(u, 'LiderFrente') && u.frentes.includes('Proyectos Estratégicos')),
}

// MVP en curso (4B): los tableros de MVP posteriores se muestran como "Disponible en el MVP n"
export const MVP_ACTUAL = 4

// Tableros que ve cada rol (FSD sección 7) y el MVP en que se entregan (RF-TAB-01)
export const TABLEROS = [
  { id: 'especialistas', nombre: 'Especialistas', mvp: 1 },
  { id: 'infraestructura', nombre: 'Infraestructura', mvp: 2, frente: 'Infraestructura' },
  { id: 'soporte', nombre: 'Mantenimiento y Soporte', mvp: 2, frente: 'Mantenimiento y Soporte' },
  { id: 'proyectos', nombre: 'Proyectos Estratégicos', mvp: 3, frente: 'Proyectos Estratégicos' },
  { id: 'calidad', nombre: 'Calidad y Mejora Continua', mvp: 4, frente: 'Calidad y Mejora Continua' },
  { id: 'consolidado', nombre: 'Consolidado', mvp: 4 },
]

export function tablerosDe(u) {
  if (!u) return []
  if (tiene(u, 'Administrador', 'Gerencia', 'Coordinador')) return TABLEROS
  const ids = new Set()
  if (tiene(u, 'LiderFrente')) {
    TABLEROS.filter((t) => t.frente && u.frentes.includes(t.frente)).forEach((t) => ids.add(t.id))
    ids.add('especialistas')
    ids.add('consolidado')
  }
  if (tiene(u, 'MesaAyuda')) {
    ids.add('infraestructura')
    ids.add('soporte')
  }
  if (tiene(u, 'Especialista')) ids.add('especialistas')
  return TABLEROS.filter((t) => ids.has(t.id))
}
