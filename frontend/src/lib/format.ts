import type {
  ActaStatus, ActaType, AssetCondition, AssetStatus, AssignmentStatus,
  CompanyRole, EmployeeStatus, TicketPriority, TicketSource, TicketStatus,
} from './types'

const dateFormatter = new Intl.DateTimeFormat('es-EC', { day: '2-digit', month: 'short', year: 'numeric' })
const dateTimeFormatter = new Intl.DateTimeFormat('es-EC', {
  day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit',
})
const moneyFormatter = new Intl.NumberFormat('es-EC', { style: 'currency', currency: 'USD' })

/**
 * Las fechas sin hora (fecha del acta, compra, garantía) llegan como "2026-09-07".
 * `new Date()` las interpretaría como medianoche UTC y en Ecuador (UTC-5) se mostrarían
 * un día antes, así que se arman con los componentes locales.
 */
export function formatDate(value?: string | null) {
  if (!value) return '—'

  const dateOnly = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)
  const date = dateOnly
    ? new Date(Number(dateOnly[1]), Number(dateOnly[2]) - 1, Number(dateOnly[3]))
    : new Date(value)

  return dateFormatter.format(date)
}
export const formatDateTime = (value?: string | null) => (value ? dateTimeFormatter.format(new Date(value)) : '—')
export const formatMoney = (value?: number | null) => (value == null ? '—' : moneyFormatter.format(value))

/** "hace 3 h", "en 2 d" — para vencimientos de SLA y actividad reciente. */
export function relativeTime(value?: string | null): string {
  if (!value) return '—'
  const diffMs = new Date(value).getTime() - Date.now()
  const units: [Intl.RelativeTimeFormatUnit, number][] = [
    ['minute', 60_000], ['hour', 3_600_000], ['day', 86_400_000], ['week', 604_800_000],
  ]

  const formatter = new Intl.RelativeTimeFormat('es-EC', { numeric: 'auto', style: 'short' })
  let chosen: [Intl.RelativeTimeFormatUnit, number] = units[0]
  for (const unit of units) if (Math.abs(diffMs) >= unit[1]) chosen = unit

  return formatter.format(Math.round(diffMs / chosen[1]), chosen[0])
}

export const assetStatusLabel: Record<AssetStatus, string> = {
  Available: 'Disponible',
  Assigned: 'Asignado',
  InService: 'En servicio',
  InRepair: 'En reparación',
  Reserved: 'Reservado',
  Retired: 'Dado de baja',
  Lost: 'Extraviado',
  Stolen: 'Robado',
}

export const assetConditionLabel: Record<AssetCondition, string> = {
  New: 'Nuevo', Good: 'Bueno', Fair: 'Regular', Poor: 'Malo', Damaged: 'Dañado',
}

export const assignmentStatusLabel: Record<AssignmentStatus, string> = {
  Active: 'Vigente', Returned: 'Devuelto', Cancelled: 'Anulado',
}

export const locationKindLabel: Record<import('./types').LocationKind, string> = {
  Office: 'Oficina',
  MeetingRoom: 'Sala de reuniones',
  Reception: 'Recepción',
  Warehouse: 'Bodega',
  ServerRoom: 'Cuarto de equipos',
  CommonArea: 'Área común',
  Other: 'Otro',
}

export const employeeStatusLabel: Record<EmployeeStatus, string> = {
  Active: 'Activo', OnLeave: 'De licencia', Inactive: 'Inactivo',
}

export const actaTypeLabel: Record<ActaType, string> = { Delivery: 'Entrega', Return: 'Devolución' }

export const actaStatusLabel: Record<ActaStatus, string> = {
  Draft: 'Borrador', Issued: 'Emitida', Signed: 'Firmada', Voided: 'Anulada',
}

export const ticketStatusLabel: Record<TicketStatus, string> = {
  New: 'Nuevo', Open: 'Abierto', Pending: 'En espera', OnHold: 'Pausado',
  Resolved: 'Resuelto', Closed: 'Cerrado', Cancelled: 'Anulado',
}

export const ticketPriorityLabel: Record<TicketPriority, string> = {
  Low: 'Baja', Medium: 'Media', High: 'Alta', Critical: 'Crítica',
}

export const ticketSourceLabel: Record<TicketSource, string> = {
  Manual: 'Panel', Portal: 'Portal', Email: 'Correo', Api: 'API',
  Telegram: 'Telegram', WhatsApp: 'WhatsApp', Phone: 'Teléfono', Monitoring: 'Monitoreo',
}

export const roleLabel: Record<CompanyRole, string> = {
  Employee: 'Empleado', Technician: 'Técnico', CompanyAdmin: 'Administrador',
}

/** Estado de SLA de un ticket. El color nunca va solo: siempre acompaña a esta etiqueta. */
export function slaState(ticket: { resolutionDueAt: string | null; resolutionBreached: boolean; firstResponseBreached: boolean; status: TicketStatus }) {
  if (ticket.status === 'Closed' || ticket.status === 'Resolved' || ticket.status === 'Cancelled') {
    return { tone: 'neutral' as const, label: 'Sin reloj' }
  }
  if (ticket.resolutionBreached || ticket.firstResponseBreached) {
    return { tone: 'critical' as const, label: 'SLA incumplido' }
  }
  if (ticket.resolutionDueAt) {
    const remainingMs = new Date(ticket.resolutionDueAt).getTime() - Date.now()
    if (remainingMs < 2 * 3_600_000) return { tone: 'warning' as const, label: 'Vence pronto' }
  }
  return { tone: 'good' as const, label: 'En plazo' }
}

export const environmentLabel: Record<import('./types').DigitalEnvironment, string> = {
  NotApplicable: 'No aplica',
  Production: 'Producción',
  Staging: 'Pruebas',
  Development: 'Desarrollo',
}

export const billingCycleLabel: Record<import('./types').BillingCycle, string> = {
  None: 'Sin costo',
  Monthly: 'Mensual',
  Annual: 'Anual',
  Metered: 'Por consumo',
  OneTime: 'Pago único',
}

export const credentialKindLabel: Record<import('./types').CredentialKind, string> = {
  UserPassword: 'Usuario y contraseña',
  ApiKey: 'Clave de API',
  Token: 'Token',
  SshKey: 'Llave SSH',
  Certificate: 'Certificado',
  ConnectionString: 'Cadena de conexión',
  RecoveryCodes: 'Códigos de recuperación',
  Other: 'Otro',
}

/** Tamaño legible: 122566 -> «120 KB». */
export const formatBytes = (value?: number | null) => {
  if (value == null) return '—'
  if (value < 1024) return `${value} B`
  const unidades = ['KB', 'MB', 'GB', 'TB']
  let n = value / 1024
  let i = 0
  while (n >= 1024 && i < unidades.length - 1) { n /= 1024; i += 1 }
  return `${n < 10 ? n.toFixed(1) : Math.round(n)} ${unidades[i]}`
}

