import type { EntregaNumero } from '../../../shared/utils/academicPeriod'

export type { EntregaNumero }

export type FormatKey =
  | 'PlanTrabajo'
  | 'DiagnosticoInicial'
  | 'Anexo14'
  | 'Anexo15'
  | 'Anexo19AMensual'
  | 'SeguimientoMensual'
  | 'SeguimientoFinal'

/**
 * Unión de claves de formato/anexo (incluye alias históricos para no romper vistas previas).
 */
export type ReportType =
  | FormatKey
  | 'Asistencia'
  | 'Anexo19Final'

export type DeliverableStatus = 'Pending' | 'OnTime' | 'Late'

export type PreviewFormat = 'pdf' | 'xlsx'

export interface FormatTabDefinition {
  tabKey: string
  label: string
  requiresPhotoEvidence?: boolean
}

export interface PrefilledFieldValue {
  key: string
  label: string
  value: string | number | boolean | null
}

export interface DeliveryContextMetadata {
  entregaNumero: EntregaNumero
  deliveryLabel: string
  reportLabel: string
  bimesterLabel: string
  elaborationWindowLabel: string
  finalReportNote?: string
  periodoId: number
  periodLabel: string
  /** Mes fijo asignado al informe (1..12), no modificable */
  fixedMonth: number
  fixedMonthLabel: string
  /** Año calendario correspondiente al mes fijo */
  dueYear: number
  /** Último día válido del mes fijo (28, 29, 30 o 31) */
  maxDay: number
  /** Día exacto asignado únicamente por Coordinación (1..maxDay) o null si aún no se asigna */
  assignedDueDay: number | null
  /** Fecha límite ISO (YYYY-MM-DD) cuando el coordinador asignó día */
  dueDateIso?: string
  /** Etiqueta legible de fecha límite para UI y vista previa */
  dueDateLabel: string
  coordinatorOnly?: boolean
  opcional?: boolean
  optionalNote?: string
}

export interface DocumentDueDayConfig {
  periodoId: number
  entregaNumero: EntregaNumero
  orderInDelivery: number
  itemKey: string
  title: string
  opcional?: boolean
  coordinatorOnly?: boolean
  fixedMonth: number
  fixedMonthLabel: string
  dueYear: number
  maxDay: number
  assignedDueDay: number | null
  dueDateIso?: string
  dueDateLabel: string
}

export interface SaveDocumentDueDayItem {
  entregaNumero: EntregaNumero
  itemKey: string
  assignedDueDay: number | null
}

export interface DeliverableTask {
  id: string
  docenteClave: string
  periodoId: number
  entregaNumero: EntregaNumero
  itemKey: string
  orderInDelivery: number
  formatKey: FormatKey
  reportType?: ReportType
  title: string
  opcional?: boolean
  optionalNote?: string
  hasTabs: boolean
  tabs?: FormatTabDefinition[]
  activeTabKey?: string
  defaultTabKey?: string
  reportingMonth?: number
  fixedMonth?: number
  fixedMonthLabel?: string
  dueYear?: number
  assignedDueDay?: number | null
  dueDateIso?: string
  dueDateLabel?: string
  reportLabel?: string
  bimesterLabel?: string
  elaborationWindowLabel?: string
  finalReportNote?: string
  deliveryContext?: DeliveryContextMetadata
  status: DeliverableStatus
  delayDays: number
  requiresPhotoEvidence: boolean
  photoEvidenceUrls?: string[]
  prefilledData: Record<string, unknown>
  formPayload: Record<string, unknown>
  updatedAt?: string
  // Campos legados opcionales por compatibilidad temporal
  fileId?: number
  fileName?: string
  uploadedAt?: string
}

/** Alias de compatibilidad para código existente */
export type Deliverable = DeliverableTask

export interface DocenteComplianceSummary {
  docenteClave: string
  docenteName: string
  totalDeliverables: number
  mandatoryDeliverables?: number
  pending: number
  onTime: number
  late: number
  totalDelayDays: number
  deliverables?: DeliverableTask[]
}

export interface FormatComplianceOverview {
  formatKey: FormatKey
  title: string
  templateFileName: string
  extension: 'docx' | 'xlsx'
  hasTabs: boolean
  tabsCount: number
  description: string
  deliveries: EntregaNumero[]
  opcional?: boolean
  totalTutors: number
  updatedCount: number
  deliveredCount: number
  pendingCount: number
  latestUpdateAt?: string
}

export interface FormatTutorEntry {
  docenteClave: string
  docenteName: string
  task: DeliverableTask
  hasUpdates: boolean
  updatedAt?: string
  updatedSummary: string
}

export interface ComplianceFilters {
  periodoId: number
  entregaNumero?: EntregaNumero
  month?: number
  formatKey?: FormatKey
  reportType?: ReportType
  status?: DeliverableStatus
  search?: string
}

export interface TemplatePreviewResult {
  deliverableId: string
  tabKey?: string
  previewFormat: PreviewFormat
  previewUrlOrContent: string
  fileName: string
}

export interface PaginatedResponse<T> {
  data: T[]
  page: number
  limit: number
  total: number
}

export type PlanTrabajoSignatureMode = 'name_confirmation' | 'canvas' | 'image'

export interface PlanTrabajoSession {
  sessionNumber: number
  dateRange: string
  title: string
  objective: string
  strategicActivities: string
}

export interface PlanTrabajoPayload {
  semesterLabel: string
  groupSemester: string
  career: string
  shift: 'Matutino' | 'Vespertino'
  generalObjective: string
  sessions: PlanTrabajoSession[]
  monthlyActivitiesConfirmed: boolean
  monthlyActivitiesNotes: string
  tutorName: string
  tutorSignatureConfirmed: boolean
  signatureMode: PlanTrabajoSignatureMode
  signatureDataUrl?: string
  deliveryContext?: DeliveryContextMetadata
}

export interface DiagnosticoInicialPayload {
  sheetKey: 'informe_del_diagnostico'
  excelSheetName: string
  tutorName: string
  reportDate: string
  groupName: string
  shift: 'Matutino' | 'Vespertino'
  periodLabel: string
  totalReceivedStudents: number
  droppedOutCount: number
  dropoutReasons: string
  approvedCount: number
  failedCount: number
  groupCharacteristics: string
  deliveryContext?: DeliveryContextMetadata
}

export type Anexo14IncidenceCode = 1 | 2 | 3 | 4 | 5 | 6 | 7

export interface Anexo14StudentRow {
  listNumber: number
  controlNumber: string
  studentName: string
  /** Mapa índice de asignatura (0..5) -> lista de códigos de incidencia marcados (1..7) */
  incidencesBySubject: Record<number, Anexo14IncidenceCode[]>
}

export interface Anexo14Payload {
  instituteName: string
  career: string
  semester: string
  monthLabel: string
  tutorName: string
  groupName: string
  classroom: string
  partialEvaluation: string
  subjects: string[]
  students: Anexo14StudentRow[]
  individualSessions: number
  groupSessions: number
  observations: string
  reportDate: string
  tutorSignatureConfirmed: boolean
  signatureMode: PlanTrabajoSignatureMode
  signatureDataUrl?: string
  coordinatorName: string
  deliveryContext?: DeliveryContextMetadata
}

export interface Anexo15SubjectRow {
  rowNumber: number
  subjectName: string
  /** Calificaciones de temas I..VIII (índices 0..7); cadena vacía si no evaluado, 0..100 si evaluado */
  topics: string[]
  observations: string
}

export interface Anexo15Payload {
  semester: string
  studentControlNumber?: string
  studentName: string
  passingGrade: number
  subjects: Anexo15SubjectRow[]
  opcional?: boolean
  deliveryContext?: DeliveryContextMetadata
}

export interface Anexo19AStudentRow {
  listNumber: number
  studentName: string
  groupTutoringCount: string
  individualTutoringCount: string
  referredCount: string
  referredArea: string
}

export interface Anexo19APayload {
  instituteName: string
  tutorName: string
  reportDate: string
  educationalProgram: string
  groupName: string
  scheduleHour: string
  students: Anexo19AStudentRow[]
  observations: string
  deliveryDate: string
  tutorSignatureConfirmed: boolean
  tutorSignedAt?: string
  signatureMode: PlanTrabajoSignatureMode
  signatureDataUrl?: string
  coordinatorName: string
  departmentHeadName: string
  deliveryContext?: DeliveryContextMetadata
}

export type SeguimientoMensualTabKey =
  | 'anexo_14_trayectoria_academica'
  | 'anexo_15_desempeno_acad'
  | 'seguimiento_ind_reprob'
  | 'anexo_19a_mensual_tutor'
  | 'seguimiento_individual'
  | 'lista_asistencia'

export type SeguimientoFinalTabKey =
  | 'anexo_19_reporte_semestral'
  | 'informe_final_tutores'
  | 'resultados_indice_reprob'
  | 'caracteristicas_gpo'
