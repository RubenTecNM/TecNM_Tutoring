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
  requiresPhotoEvidence: boolean
  photoEvidenceUrls?: string[]
  photoEvidence?: DeliverablePhoto[]
  prefilledData: Record<string, unknown>
  formPayload: Record<string, unknown>
  updatedAt?: string
  reviewedAt?: string | null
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
  task: Pick<DeliverableTask, 'id' | 'status' | 'delayDays' | 'reviewedAt' | 'updatedAt'> | null
  hasUpdates: boolean
  updatedTabKeys?: string[]
}

export type FormatTaskAction = 'open' | 'preview' | 'export'

export interface TutorDeliveryGroup {
  number: number | null
  reportingMonth: number | null
  progress: DeliveryReportProgress | null
  tasks: DeliverableTask[]
}

export type { WorksheetPreviewSheet } from '../../../shared/types/worksheetPreview'
