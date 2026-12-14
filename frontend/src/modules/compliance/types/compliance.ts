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

export interface FormatTabDefinition {
  tabKey: string
  label: string
  requiresPhotoEvidence?: boolean
}

export type ScheduledWorkbookTab = Pick<FormatTabDefinition, 'tabKey' | 'label'>

export interface DeliverableReportContext {
  number: number
  month: number
  year: number
  optional: boolean
}

export interface PrefilledFieldValue {
  key: string
  label: string
  value: string | number | boolean | null
}

export interface DeliverablePhoto {
  id: string
  fileName: string
}

export interface GroupStudentItem {
  listNumber: number
  controlNumber: string
  fullName: string
}

export interface GroupSubjectItem {
  order: number
  subjectCode: string
  subjectName: string
  teacherName: string
}

export interface DeliverableTask {
  id: string
  docenteClave: string
  periodoId: number
  formatKey: FormatKey
  reportType?: ReportType
  title: string
  hasTabs: boolean
  tabs?: FormatTabDefinition[]
  scheduledTabs?: ScheduledWorkbookTab[]
  deliveryReport?: DeliverableReportContext | null
  groupStudents?: GroupStudentItem[]
  groupSubjects?: GroupSubjectItem[]
  activeTabKey?: string
  reportingMonth?: number
  status: DeliverableStatus
  blockingReport?: DeliveryBlockingReport | null
  delayDays: number
  totalDelayDays?: number
  delayLabel?: string | null
  hasCapture?: boolean
  dueDate?: string | null
  graceDeadlineDate?: string | null
  toleranceDays?: number
  carriedOverFromMonth?: number | null
  verifiedAt?: string | null
  verifiedBy?: string | null
  verificationNotes?: string | null
  coordinatorSignedAt?: string | null
  coordinatorSignedBy?: string | null
  hasTutorDigitalSignature?: boolean
  hasCoordinatorDigitalSignature?: boolean
  requiresPhotoEvidence: boolean
  photoEvidenceUrls?: string[]
  photoEvidence?: DeliverablePhoto[]
  suggestedIndividualSessions?: SuggestedIndividualSession[]
  prefilledData: Record<string, unknown>
  formPayload: Record<string, unknown>
  updatedAt?: string
  reviewedAt?: string | null
  // Campos legados opcionales por compatibilidad temporal
  fileId?: number
  fileName?: string
  uploadedAt?: string
}

export interface SuggestedIndividualSession {
  matricula: string
  studentName: string
  sessionDate: string
  reason: string
  referredArea: string
  referred: boolean
  sourceLabel: string
}

/** Alias de compatibilidad para código existente */
export type Deliverable = DeliverableTask

export interface DocenteComplianceSummary {
  docenteClave: string
  docenteName: string
  totalDeliverables: number
  requiredTotal?: number
  pending: number
  pendingRequired: number
  pendingOptional?: number
  onTime: number
  late: number
  totalDelayDays: number
  deliverables?: DeliverableTask[]
}

export interface ComplianceFilters {
  periodoId: number
  entregaNumero?: number
  month?: number
  formatKey?: FormatKey
  reportType?: ReportType
  status?: DeliverableStatus
  search?: string
}

export interface PaginatedResponse<T> {
  data: T[]
  page: number
  limit: number
  total: number
}

export type ComplianceSummaryTotals = Pick<DocenteComplianceSummary,
  'totalDeliverables' | 'requiredTotal' | 'pending' | 'pendingRequired' | 'pendingOptional' | 'onTime' | 'late' | 'totalDelayDays'>

export type ComplianceSummaryPage = PaginatedResponse<DocenteComplianceSummary> & {
  summary: ComplianceSummaryTotals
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
}

export type Anexo14IncidenceCode = 1 | 2 | 3 | 4 | 5 | 6 | 7

export interface Anexo14StudentRow {
  listNumber: number
  controlNumber: string
  studentName: string
  /** Mapa índice de asignatura (0..N-1) -> lista de códigos de incidencia marcados (1..7) */
  incidencesBySubject: Record<number, Anexo14IncidenceCode[]>
  /** Observaciones individuales por estudiante */
  observations?: string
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
export interface DeliveryScheduleChange {
  entregaNumero: number
  itemKey: string
  assignedDueDay: number | null
}

export interface DeliveryScheduleDocument extends DeliveryScheduleChange {
  tabKey: string | null
  formatKey: FormatKey
  orderInDelivery: number
  title: string
  opcional: boolean
  fixedMonth: number
  dueYear: number
  maxDay: number
  dueDate: string | null
}

export interface DeliverySchedule {
  periodLabel: string
  version: number
  items: DeliveryScheduleDocument[]
}

export interface PendingDeliveryFormat {
  title: string
  isAssigned: boolean
}

export interface DeliveryBlockingReport {
  number: number
  pending: PendingDeliveryFormat[]
}

export interface DeliveryReportProgress {
  number: number
  requiredCount: number
  pending: PendingDeliveryFormat[]
  blockingReport: DeliveryBlockingReport | null
}

export interface FormatComplianceOverview {
  scheduledTabs: ScheduledWorkbookTab[]
  formatKey: FormatKey
  title: string
  reportingMonth: number
  optional: boolean
  totalTutors: number
  onTime: number
  late: number
  pending: number
  unassigned: number
  updatedCount: number
  latestUpdateAt: string | null
}

export interface FormatTutorEntry {
  docenteClave: string
  docenteName: string
  task: Pick<
    DeliverableTask,
    | 'id'
    | 'status'
    | 'delayDays'
    | 'delayLabel'
    | 'reviewedAt'
    | 'verifiedAt'
    | 'verifiedBy'
    | 'coordinatorSignedAt'
    | 'coordinatorSignedBy'
    | 'updatedAt'
  > | null
  hasUpdates: boolean
  updatedTabKeys?: string[]
}

export function formatDelayDuration(delayDays?: number | null, serverLabel?: string | null): string {
  if (serverLabel) return serverLabel
  const days = delayDays ?? 0
  if (days <= 0) return 'Sin retraso'
  if (days < 7) return days === 1 ? '1 día' : `${days} días`
  if (days < 30) {
    const weeks = Math.floor(days / 7)
    const rem = days % 7
    const w = weeks === 1 ? '1 semana' : `${weeks} semanas`
    return rem === 0 ? w : `${w} y ${rem === 1 ? '1 día' : `${rem} días`}`
  }
  const months = Math.floor(days / 30)
  const rem = days % 30
  const m = months === 1 ? '1 mes' : `${months} meses`
  if (rem < 7) return rem === 0 ? m : `${m} y ${rem === 1 ? '1 día' : `${rem} días`}`
  const remWeeks = Math.floor(rem / 7)
  return `${m} y ${remWeeks === 1 ? '1 semana' : `${remWeeks} semanas`}`
}

export type FormatTaskAction = 'open' | 'preview' | 'export'

export interface TutorDeliveryGroup {
  number: number | null
  reportingMonth: number | null
  progress: DeliveryReportProgress | null
  tasks: DeliverableTask[]
}

export type { WorksheetPreviewSheet } from '../../../shared/types/worksheetPreview'
