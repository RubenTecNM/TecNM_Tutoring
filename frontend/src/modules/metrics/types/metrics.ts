import type { PaginatedResponse } from '../../compliance/types/compliance'

export type CoordinatorFormatKey =
  | 'ReporteSemestralCoordinador'
  | 'MatrizControlCoordinacion'

export type CoordinatorSheetKey =
  | 'hoja1'
  | 'hoja2'
  | 'actividades'
  | 'asesores'
  | 'primero_y_tercero'
  | 'quinto_y_septimo'

export type RiskLevel = 'Low' | 'Medium' | 'High' | 'Critical'

export type WorkbookStatus = 'Draft' | 'Ready' | 'Finalized'

export interface FinalReportReadiness {
  periodoId: number
  totalTutors: number
  completedDeliveries: number
  totalExpectedDeliveries: number
  compliancePercentage: number
  requiredThresholdPercentage: number
  canGenerateFinalReport: boolean
}

export interface CoordinatorWorkbookTab {
  tabKey: CoordinatorSheetKey
  label: string
  excelSheetName: string
  isCompleted: boolean
  prefilledData: Record<string, unknown>
  tabPayload: Record<string, unknown>
  rowVersion: number
}

export interface CoordinatorWorkbook {
  id: string
  periodoId: number
  formatKey: CoordinatorFormatKey
  title: string
  templateFileName: string
  status: WorkbookStatus
  compliancePercentage: number
  tabs: CoordinatorWorkbookTab[]
  rowVersion: number
  finalizedAt?: string
  updatedAt?: string
}

export interface SaveCoordinatorTabPayload {
  tabKey: CoordinatorSheetKey
  tabPayload: Record<string, unknown>
  rowVersion: number
  markCompleted?: boolean
}

export interface FailureReportItem {
  id: string
  periodoId: number
  docenteClave: string
  docenteName?: string
  claveMateria: string
  subjectName?: string
  grupo: string
  reportingMonth: number
  totalStudents: number
  failedStudents: number
  failurePercentage: number
  failedUnits?: string
  riskLevel: RiskLevel
  preventiveActions?: string
  requiresIntervention: boolean
  createdAt?: string
}

export interface CreateFailureReportRequest {
  periodoId: number
  claveMateria: string
  grupo: string
  reportingMonth: number
  totalStudents: number
  failedStudents: number
  failedUnits?: string
  preventiveActions?: string
}

export interface MetricsFilters {
  periodoId: number
  entregaNumero?: number
  month?: number
  riskLevel?: RiskLevel
  search?: string
}

export interface UnitResultsImportResponse {
  importId: string
  periodoId: number
  fileName: string
  importedRows: number
  highRiskSubjects: number
  importedAt: string
}

export interface UnitFailureCapture {
  claveMateria: string
  grupo: string
  units: (number | null)[]
}

export interface UnitFailureRow extends UnitFailureCapture {
  id: string
  subjectName: string
  docenteClave: string
  teacherName: string
  averageFailure: number | null
}

export interface SaveUnitFailureTrackingRequest {
  periodoId: number
  version: number
  rows: UnitFailureCapture[]
  comments: string
}

export interface UnitFailureTrackingPayload {
  periodoId: number
  periodLabel: string
  version: number
  rows: UnitFailureRow[]
  comments: string
  teacherComments: { docenteClave: string; teacherName: string; text: string }[]
  averageFailure: number | null
  updatedAt: string | null
}

export interface FailureReportSummary {
  interventionCount: number
  criticalCount: number
  avgFailure: number
}

export type PaginatedFailureReports = PaginatedResponse<FailureReportItem> & {
  summary: FailureReportSummary
}

export type FailureChartSource = 'Metrics' | 'MonthlyFollowUp' | 'FinalFollowUp'

export interface MonthlyFailureMetric {
  month: number
  totalStudents: number
  failedStudents: number
  failurePercentage: number
  sources: FailureChartSource[]
}

export type ReferralAreaCode = 'SP' | 'SS' | 'AA' | 'APAA' | 'AS' | 'AD' | 'BM' | 'BT' | 'BA'

export interface ReferralAreaMetric {
  areaCode: ReferralAreaCode | string
  areaLabel: string
  count: number
  percentage: number
}

export interface MonthlyReferralMetric {
  month: number
  count: number
  totalStudents: number | null
  percentage: number | null
}

export interface MonthlyAnalyticsPoint {
  month: number
  reportNumber?: number
  failure?: MonthlyFailureMetric
  referral?: MonthlyReferralMetric
}

export interface ReportsAnalytics {
  monthlySeries: MonthlyFailureMetric[]
  referralAreas: ReferralAreaMetric[]
  totalReferrals: number
  monthlyReferrals: MonthlyReferralMetric[]
}
