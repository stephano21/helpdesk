export type CompanyRole = 'Employee' | 'Technician' | 'CompanyAdmin'

export interface AuthCompany {
  id: string
  code: string
  name: string
  role: CompanyRole
  primaryColor: string
}

export interface AuthUser {
  id: string
  email: string
  fullName: string
  isSuperAdmin: boolean
  mustChangePassword: boolean
}

export interface AuthResponse {
  accessToken: string
  refreshToken: string
  expiresAt: string
  user: AuthUser
  companies: AuthCompany[]
  activeCompanyId: string | null
}

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
  totalPages: number
}

export type AssetStatus = 'Available' | 'Assigned' | 'InService' | 'InRepair' | 'Reserved' | 'Retired' | 'Lost' | 'Stolen'
export type LocationKind = 'Office' | 'MeetingRoom' | 'Reception' | 'Warehouse' | 'ServerRoom' | 'CommonArea' | 'Other'
/** Quién custodia un equipo: una persona, o una ubicación de la oficina. */
export type CustodyKind = 'Employee' | 'Location'
export type AssetCondition = 'New' | 'Good' | 'Fair' | 'Poor' | 'Damaged'
export type AssignmentStatus = 'Active' | 'Returned' | 'Cancelled'
export type EmployeeStatus = 'Active' | 'OnLeave' | 'Inactive'
export type ActaType = 'Delivery' | 'Return'
export type ActaStatus = 'Draft' | 'Issued' | 'Signed' | 'Voided'
export type TicketStatus = 'New' | 'Open' | 'Pending' | 'OnHold' | 'Resolved' | 'Closed' | 'Cancelled'
export type TicketPriority = 'Low' | 'Medium' | 'High' | 'Critical'
export type TicketSource = 'Manual' | 'Portal' | 'Email' | 'Api' | 'Telegram' | 'WhatsApp' | 'Phone' | 'Monitoring'

export interface AssetCategory {
  id: string
  code: string
  name: string
  icon: string | null
  requiresSerial: boolean
  tracksSpecs: boolean
  sortOrder: number
  isActive: boolean
  /** Equipos registrados con este tipo en todo el grupo. */
  assetCount: number
}

export interface Location {
  id: string
  name: string
  kind: LocationKind
  description: string | null
  responsibleEmployeeId: string | null
  responsibleName: string | null
  responsiblePosition: string | null
  isActive: boolean
  /** Equipos en servicio aquí ahora mismo, bajo responsabilidad del área. */
  assetsInService: number
  /** Equipos cuya ficha apunta aquí, estén o no bajo custodia del área. */
  assetsOnSite: number
}

/**
 * Tenencia vigente de un equipo. El custodio es una persona o una ubicación —nunca los dos—, así
 * que `custodianName` trae ya resuelto el nombre que toca pintar.
 */
export interface AssignmentSummary {
  assignmentId: string
  kind: CustodyKind
  employeeId: string | null
  employeeName: string | null
  employeePosition: string | null
  locationId: string | null
  locationName: string | null
  custodianName: string
  assignedAt: string
  expectedReturnAt: string | null
  deliveryActaNumber: string | null
  deliveryActaId: string | null
}

export interface Asset {
  id: string
  assetTag: string
  name: string
  categoryId: string
  categoryName: string
  brand: string | null
  model: string | null
  serialNumber: string | null
  characteristics: string | null
  storage: string | null
  condition: AssetCondition
  status: AssetStatus
  purchaseDate: string | null
  purchaseCost: number | null
  currency: string
  supplierName: string | null
  invoiceNumber: string | null
  warrantyUntil: string | null
  /** Dónde está físicamente. Dato de referencia: la custodia la lleva `currentAssignment`. */
  locationId: string | null
  locationName: string | null
  notes: string | null
  currentAssignment: AssignmentSummary | null
  macAddress: string | null
  imeiOrPhoneNumber: string | null
}

export interface AssetHistoryEntry {
  id: string
  type: string
  description: string
  occurredAt: string
  performedBy: string | null
  actaId: string | null
  actaNumber: string | null
  ticketId: string | null
  employeeName: string | null
}

export interface Assignment {
  id: string
  assetId: string
  assetTag: string
  assetName: string
  categoryName: string
  kind: CustodyKind
  employeeId: string | null
  employeeName: string | null
  locationId: string | null
  locationName: string | null
  custodianName: string
  assignedAt: string
  expectedReturnAt: string | null
  returnedAt: string | null
  status: AssignmentStatus
  conditionOnDelivery: AssetCondition
  conditionOnReturn: AssetCondition | null
  deliveryActaNumber: string | null
  deliveryActaId: string | null
  returnActaNumber: string | null
  returnActaId: string | null
  notes: string | null
}

export interface Employee {
  id: string
  fullName: string
  code: string | null
  documentId: string | null
  position: string | null
  department: string | null
  email: string | null
  phone: string | null
  location: string | null
  status: EmployeeStatus
  hireDate: string | null
  terminationDate: string | null
  /** Cuenta del portal vinculada, si la persona entra al sistema. */
  userId: string | null
  userEmail: string | null
  assignedAssetsCount: number
  openTicketsCount: number
}

export interface ActaItem {
  lineNumber: number
  assetId: string | null
  assetTag: string | null
  emitterLabel: string
  receiverLabel: string
  assetType: string
  characteristics: string | null
  storage: string | null
  serialNumber: string | null
  condition: string
  quantity: number
  /** Tenencia que abrió o cerró esta línea. La necesita la reemisión de una devolución. */
  assignmentId: string | null
}

export interface Acta {
  id: string
  number: string
  type: ActaType
  status: ActaStatus
  city: string
  actaDate: string
  emitterName: string
  emitterPosition: string | null
  receiverName: string
  receiverPosition: string | null
  observations: string | null
  declarationText: string
  title: string
  /** Ubicación por la que se firmó, cuando el acta formaliza una custodia de área. */
  locationId: string | null
  locationName: string | null
  /** Las partes, para poder reemitir el acta con los mismos datos. */
  emitterEmployeeId: string | null
  receiverEmployeeId: string | null
  /** Acta anulada a la que ésta sustituye. */
  replacesActaId: string | null
  replacesActaNumber: string | null
  /** Acta que sustituyó a ésta, si se corrigió emitiendo otra. */
  replacedByActaId: string | null
  replacedByActaNumber: string | null
  issuedAt: string | null
  emitterSignedAt: string | null
  receiverSignedAt: string | null
  hasPdf: boolean
  hasSignedScan: boolean
  /** Acta anterior al sistema, cargada para completar el histórico. */
  isLegacy: boolean
  voidReason: string | null
  items: ActaItem[]
}

export interface ActaListItem {
  id: string
  number: string
  type: ActaType
  status: ActaStatus
  actaDate: string
  emitterName: string
  receiverName: string
  itemCount: number
  hasSignedScan: boolean
  isLegacy: boolean
  locationName: string | null
}

export interface TicketListItem {
  id: string
  number: string
  subject: string
  status: TicketStatus
  priority: TicketPriority
  source: TicketSource
  categoryName: string | null
  categoryColor: string | null
  requesterName: string
  assignedToName: string | null
  assetTag: string | null
  createdAt: string
  resolutionDueAt: string | null
  firstResponseBreached: boolean
  resolutionBreached: boolean
}

export interface TicketComment {
  id: string
  body: string
  isInternal: boolean
  authorName: string
  source: TicketSource
  createdAt: string
  attachments: AttachmentInfo[]
}

export interface AttachmentInfo {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  createdAt: string
}

export interface TicketEventInfo {
  id: string
  type: string
  description: string
  performedBy: string | null
  createdAt: string
}

export interface Ticket {
  id: string
  number: string
  subject: string
  description: string
  status: TicketStatus
  priority: TicketPriority
  source: TicketSource
  categoryId: string | null
  categoryName: string | null
  requesterEmployeeId: string | null
  requesterName: string
  requesterEmail: string | null
  requesterPhone: string | null
  assignedToUserId: string | null
  assignedToName: string | null
  assetId: string | null
  assetTag: string | null
  assetName: string | null
  createdAt: string
  firstResponseDueAt: string | null
  resolutionDueAt: string | null
  firstRespondedAt: string | null
  resolvedAt: string | null
  closedAt: string | null
  firstResponseBreached: boolean
  resolutionBreached: boolean
  resolution: string | null
  tags: string | null
  comments: TicketComment[]
  events: TicketEventInfo[]
  attachments: AttachmentInfo[]
}

export interface TicketCategory {
  id: string
  name: string
  description: string | null
  color: string | null
  defaultPriority: TicketPriority
  defaultAssigneeUserId: string | null
  slaPolicyId: string | null
  sortOrder: number
  isActive: boolean
}

export interface SlaPolicy {
  id: string
  name: string
  priority: TicketPriority
  firstResponseMinutes: number
  resolutionMinutes: number
  businessHoursOnly: boolean
  businessStart: string
  businessEnd: string
  businessDays: string
  isActive: boolean
  isDefault: boolean
}

export interface Company {
  id: string
  code: string
  name: string
  legalName: string | null
  taxId: string | null
  city: string
  address: string | null
  phone: string | null
  email: string | null
  primaryColor: string
  /** Color del título del acta; en ICARGY es distinto al de la banda. */
  titleColor: string
  /** Band = banda de color a sangre completa; Plain = sólo logo, sin banda. */
  actaHeaderStyle: 'Band' | 'Plain'
  logoPath: string | null
  itDepartmentName: string
  actaDeliveryPrefix: string
  actaReturnPrefix: string
  ticketPrefix: string
  deliveryTitle: string
  returnTitle: string
  deliveryDeclaration: string
  returnDeclaration: string
  isActive: boolean
}

export interface Technician {
  id: string
  fullName: string
  email: string
}

export interface DashboardSummary {
  assets: {
    total: number
    available: number
    assigned: number
    inService: number
    inRepair: number
    retired: number
    totalValue: number
  }
  tickets: {
    open: number
    new: number
    pending: number
    resolvedLast30Days: number
    breached: number
    avgResolutionHours: number
  }
  assetsByCategory: { name: string; color: string | null; count: number }[]
  ticketsByCategory: { name: string; color: string | null; count: number }[]
  recentTickets: TicketListItem[]
  recentActas: ActaListItem[]
  overdueAssignments: {
    assignmentId: string
    assetTag: string
    assetName: string
    /** Quién lo tiene: la persona, o la ubicación donde está en servicio. */
    custodianName: string
    expectedReturnAt: string
    daysOverdue: number
  }[]
}

export interface ApiKey {
  id: string
  name: string
  prefix: string
  scopes: string
  isActive: boolean
  expiresAt: string | null
  lastUsedAt: string | null
  createdAt: string
}

export interface Webhook {
  id: string
  name: string
  url: string
  events: string
  isActive: boolean
  maxAttempts: number
  lastSuccessAt: string | null
  lastError: string | null
}

export interface InboundEmailAccount {
  id: string
  name: string
  emailAddress: string
  host: string
  port: number
  useSsl: boolean
  username: string
  folder: string
  pollIntervalSeconds: number
  defaultCategoryId: string | null
  defaultPriority: TicketPriority
  markAsRead: boolean
  isActive: boolean
  lastSyncAt: string | null
  lastError: string | null
}

export interface ChatIntegration {
  id: string
  provider: 'Telegram' | 'WhatsApp'
  name: string
  phoneNumberId: string | null
  webhookSlug: string
  webhookUrl: string
  defaultCategoryId: string | null
  defaultPriority: TicketPriority
  isActive: boolean
  lastMessageAt: string | null
  lastError: string | null
}

export interface UserAccount {
  id: string
  email: string
  fullName: string
  phone: string | null
  isActive: boolean
  isSuperAdmin: boolean
  lastLoginAt: string | null
  companies: { companyId: string; companyName: string; role: CompanyRole; isDefault: boolean }[]
}

export interface CompanyOverview {
  id: string
  code: string
  name: string
  primaryColor: string
  isActive: boolean
  users: number
  employees: number
  assets: number
  tickets: number
  actas: number
}

export interface MembershipInput {
  companyId: string
  role: CompanyRole
  isDefault: boolean
}

export interface SavedSignature {
  id: string
  name: string
  position: string | null
  isDefault: boolean
  timesUsed: number
  lastUsedAt: string | null
  createdAt: string
}

export interface SequenceInfo {
  scope: string
  label: string
  lastValue: number
  nextNumber: string
  highestUsed: number
}

export type DigitalEnvironment = 'NotApplicable' | 'Production' | 'Staging' | 'Development'
export type BillingCycle = 'None' | 'Monthly' | 'Annual' | 'Metered' | 'OneTime'
export type CredentialKind =
  | 'UserPassword' | 'ApiKey' | 'Token' | 'SshKey'
  | 'Certificate' | 'ConnectionString' | 'RecoveryCodes' | 'Other'

export interface DigitalAssetType {
  id: string
  code: string
  name: string
  icon: string | null
  isContainer: boolean
  identifierLabel: string | null
  sortOrder: number
  isActive: boolean
  nodeCount: number
}

export interface DigitalAssetNode {
  id: string
  parentId: string | null
  typeId: string
  typeCode: string
  typeName: string
  icon: string | null
  name: string
  identifier: string | null
  url: string | null
  provider: string | null
  region: string | null
  environment: DigitalEnvironment
  isPaid: boolean
  cost: number | null
  currency: string
  billingCycle: BillingCycle
  renewsAt: string | null
  path: string
  depth: number
  isActive: boolean
  credentialCount: number
  childCount: number
}

export interface CredentialSummary {
  id: string
  label: string
  kind: CredentialKind
  username: string | null
  url: string | null
  notes: string | null
  hasTwoFactor: boolean
  twoFactorNotes: string | null
  rotatedAt: string | null
  expiresAt: string | null
  revealCount: number
  lastRevealedAt: string | null
  lastRevealedBy: string | null
}

export interface DigitalAssetDetail {
  id: string
  parentId: string | null
  typeId: string
  typeName: string
  identifierLabel: string | null
  name: string
  identifier: string | null
  url: string | null
  provider: string | null
  region: string | null
  environment: DigitalEnvironment
  isPaid: boolean
  cost: number | null
  currency: string
  billingCycle: BillingCycle
  renewsAt: string | null
  paymentMethod: string | null
  ownerEmployeeId: string | null
  ownerName: string | null
  notes: string | null
  attributes: string | null
  path: string
  depth: number
  isActive: boolean
  createdAt: string
  updatedAt: string | null
  breadcrumb: { id: string; name: string; typeName: string }[]
  children: DigitalAssetNode[]
  credentials: CredentialSummary[]
}

export interface DigitalAssetSearchResult {
  id: string
  name: string
  typeName: string
  icon: string | null
  path: string
  identifier: string | null
  url: string | null
  provider: string | null
  region: string | null
  environment: DigitalEnvironment
  credentialCount: number
}

export interface UpcomingExpiry {
  assetId: string
  assetName: string
  path: string
  kind: string
  detail: string
  date: string
  daysLeft: number
  cost: number | null
  currency: string | null
}

export interface DeletedDigitalAsset {
  id: string
  name: string
  path: string
  typeName: string
  depth: number
  deletedAt: string
  parentAlsoDeleted: boolean
  credentials: number
}

export interface DeletedCredential {
  id: string
  label: string
  kind: string
  assetName: string
  assetPath: string
  deletedAt: string
}

export interface BackupRun {
  id: string
  status: 'Running' | 'Completed' | 'Failed'
  fileName: string
  startedAt: string
  finishedAt: string | null
  sizeBytes: number | null
  tableCount: number | null
  isEncrypted: boolean
  error: string | null
  requestedByName: string | null
  available: boolean
  deletedAt: string | null
}

export interface BackupStatus {
  canBackup: boolean
  tool: string
  storage: string
  running: boolean
  lastCompletedAt: string | null
}


/* ---------- Resúmenes de listado ----------
   Cifras del listado con los filtros puestos, para la franja que va sobre la tabla. No incluyen
   la página: no dependen de ella, y por eso viajan en su propia consulta. */

export interface AssetListSummary {
  total: number
  available: number
  assigned: number
  inService: number
  inRepair: number
  retired: number
  totalValue: number
}

export interface EmployeeListSummary {
  total: number
  active: number
  onLeave: number
  inactive: number
  withAssets: number
  withPortalAccess: number
}

export interface ActaListSummary {
  total: number
  deliveries: number
  returns: number
  signed: number
  pendingSignature: number
  voided: number
}

export interface TicketListSummary {
  total: number
  new: number
  open: number
  pending: number
  resolved: number
  closed: number
  breached: number
}

/** Ficha de la misma persona en otra empresa del grupo. */
export interface EmployeeElsewhere {
  employeeId: string
  companyId: string
  companyCode: string
  companyName: string
  fullName: string
  position: string | null
  status: EmployeeStatus
  activeAssets: number
}

export interface TransferEmployeeResult {
  employeeId: string
  companyName: string
  closedInOrigin: boolean
}
