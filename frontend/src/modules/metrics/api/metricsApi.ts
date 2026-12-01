import { http } from '../../../shared/api/http'
import type { PreviewFormat } from '../../compliance/types/compliance'
import type {
  CoordinatorFormatKey,
  CoordinatorSheetKey,
  CoordinatorWorkbook,
  CreateFailureReportRequest,
  FailureReportItem,
  FinalReportReadiness,
  MetricsFilters,
  PaginatedFailureReports,
  SaveCoordinatorTabPayload,
  SaveUnitFailureTrackingRequest,
  UnitFailureTrackingPayload,
  UnitResultsImportResponse,
  WorkbookPreviewResult,
} from '../types/metrics'

const MOCK_WORKBOOKS_KEY = 'tecnm_metrics_workbooks_v1'
const MOCK_COMPLIANCE_TASKS_KEY = 'tecnm_compliance_tasks_v3'

const BUSINESS_ERROR_STATUSES = new Set([409, 413, 415, 422])

function shouldRethrowBusinessError(error: unknown): boolean {
  const status = (error as { response?: { status?: number } })?.response?.status
  return status !== undefined && BUSINESS_ERROR_STATUSES.has(status)
}

function loadJson<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key)
    if (raw) return JSON.parse(raw) as T
  } catch {
    // Ignorar error de almacenamiento local
  }
  return fallback
}

function saveJson(key: string, value: unknown): void {
  try {
    localStorage.setItem(key, JSON.stringify(value))
  } catch {
    // Ignorar cuota localStorage
  }
}

function computeMockReadiness(periodoId: number): FinalReportReadiness {
  const complianceStore = loadJson<Record<string, { docenteClave: string; status: string }[]>>(
    MOCK_COMPLIANCE_TASKS_KEY,
    {},
  )
  const periodTasks = complianceStore[String(periodoId)] ?? []

  if (periodTasks.length > 0) {
    const totalExpected = periodTasks.length
    const completed = periodTasks.filter(
      (t) => t.status === 'OnTime' || t.status === 'Late',
    ).length
    const totalTutors = new Set(periodTasks.map((t) => t.docenteClave)).size
    const percentage = totalExpected > 0 ? Number(((completed * 100) / totalExpected).toFixed(2)) : 0
    return {
      periodoId,
      totalTutors,
      completedDeliveries: completed,
      totalExpectedDeliveries: totalExpected,
      compliancePercentage: percentage,
      requiredThresholdPercentage: 90,
      canGenerateFinalReport: percentage >= 90,
    }
  }

  // Fallback determinista: 9 de 10 (90%) en periodo 1 para validar flujo completo, 6 de 10 (60%) en periodo 2
  const completed = periodoId === 1 ? 9 : 6
  const totalExpected = 10
  const percentage = Number(((completed * 100) / totalExpected).toFixed(2))
  return {
    periodoId,
    totalTutors: 54,
    completedDeliveries: completed,
    totalExpectedDeliveries: totalExpected,
    compliancePercentage: percentage,
    requiredThresholdPercentage: 90,
    canGenerateFinalReport: percentage >= 90,
  }
}

function buildDefaultWorkbook(
  formatKey: CoordinatorFormatKey,
  periodoId: number,
): CoordinatorWorkbook {
  const readiness = computeMockReadiness(periodoId)

  if (formatKey === 'ReporteSemestralCoordinador') {
    return {
      id: `wb-reporte-semestral-${periodoId}`,
      periodoId,
      formatKey,
      title: 'Reporte Semestral del Coordinador Institucional de Tutoría',
      templateFileName: 'REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx',
      status: readiness.canGenerateFinalReport ? 'Ready' : 'Draft',
      compliancePercentage: readiness.compliancePercentage,
      rowVersion: 1,
      tabs: [
        {
          tabKey: 'hoja1',
          label: 'hoja1 — Concentrado General',
          excelSheetName: 'hoja1',
          isCompleted: false,
          rowVersion: 1,
          prefilledData: {
            plantel: 'TecNM Campus Monclova',
            periodo_id: periodoId,
            total_tutores: readiness.totalTutors,
            porcentaje_cumplimiento: `${readiness.compliancePercentage}%`,
          },
          tabPayload: {
            totalAttendedStudents: 0,
            totalReferrals: 0,
            summaryNotes: '',
          },
        },
        {
          tabKey: 'hoja2',
          label: 'hoja2 — Indicadores y Evidencias',
          excelSheetName: 'hoja2',
          isCompleted: false,
          rowVersion: 1,
          prefilledData: {
            periodo_id: periodoId,
            umbral_requerido: '90% (9 de 10 entregas)',
          },
          tabPayload: {
            highRiskSubjectsCount: 0,
            interventionActions: '',
            summaryNotes: '',
          },
        },
      ],
    }
  }

  return {
    id: `wb-matriz-control-${periodoId}`,
    periodoId,
    formatKey,
    title: 'Matriz de Control de Coordinación',
    templateFileName: 'tutores a-d 2026.xlsx',
    status: 'Draft',
    compliancePercentage: readiness.compliancePercentage,
    rowVersion: 1,
    tabs: [
      {
        tabKey: 'actividades',
        label: 'actividades',
        excelSheetName: 'actividades',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: 'actividades' },
        tabPayload: { completedActivities: 0, summaryNotes: '' },
      },
      {
        tabKey: 'asesores',
        label: 'asesores',
        excelSheetName: 'asesores',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: 'asesores' },
        tabPayload: { activeAdvisors: 0, summaryNotes: '' },
      },
      {
        tabKey: 'primero_y_tercero',
        label: '1º y 3º',
        excelSheetName: '1º y 3º',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: '1º y 3º' },
        tabPayload: { groupsMonitored: 0, summaryNotes: '' },
      },
      {
        tabKey: 'quinto_y_septimo',
        label: '5º y 7º',
        excelSheetName: '5º y 7º',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: '5º y 7º' },
        tabPayload: { groupsMonitored: 0, summaryNotes: '' },
      },
    ],
  }
}

function getMockWorkbooksMap(): Record<string, CoordinatorWorkbook> {
  return loadJson<Record<string, CoordinatorWorkbook>>(MOCK_WORKBOOKS_KEY, {})
}

export const metricsApi = {
  async getReadiness(periodoId: number): Promise<FinalReportReadiness> {
    try {
      const { data } = await http.get<FinalReportReadiness>('/metrics/readiness', {
        params: { periodoId },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      return computeMockReadiness(periodoId)
    }
  },

  async getFailureReports(
    filters: MetricsFilters,
    page = 1,
    limit = 10,
  ): Promise<PaginatedFailureReports> {
    const { data } = await http.get<PaginatedFailureReports>('/metrics/failures', {
      params: { ...filters, page, limit },
    })
    return data
  },

  async createFailureReport(payload: CreateFailureReportRequest): Promise<FailureReportItem> {
    const { data } = await http.post<FailureReportItem>('/metrics/failures', payload)
    return data
  },

  async importUnitResults(periodoId: number, file: File): Promise<UnitResultsImportResponse> {
    const formData = new FormData()
    formData.append('periodoId', String(periodoId))
    formData.append('file', file)

    const { data } = await http.post<UnitResultsImportResponse>('/metrics/imports/unit-results', formData)
    return data
  },

  async getUnitFailureTracking(periodoId: number): Promise<UnitFailureTrackingPayload> {
    const { data } = await http.get<UnitFailureTrackingPayload>('/metrics/unit-failure-tracking', {
      params: { periodoId },
    })
    return data
  },

  async saveUnitFailureTracking(payload: SaveUnitFailureTrackingRequest): Promise<UnitFailureTrackingPayload> {
    const { data } = await http.put<UnitFailureTrackingPayload>('/metrics/unit-failure-tracking', payload)
    return data
  },

  async getCoordinatorWorkbook(
    formatKey: CoordinatorFormatKey,
    periodoId: number,
    tabKey?: CoordinatorSheetKey,
  ): Promise<CoordinatorWorkbook> {
    try {
      const { data } = await http.get<CoordinatorWorkbook>(`/metrics/workbooks/${formatKey}`, {
        params: { periodoId, tabKey },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = getMockWorkbooksMap()
      const key = `${formatKey}-${periodoId}`
      if (!map[key]) {
        map[key] = buildDefaultWorkbook(formatKey, periodoId)
        saveJson(MOCK_WORKBOOKS_KEY, map)
      }
      const readiness = computeMockReadiness(periodoId)
      map[key].compliancePercentage = readiness.compliancePercentage
      return { ...map[key] }
    }
  },

  async saveCoordinatorTab(
    workbookId: string,
    payload: SaveCoordinatorTabPayload,
  ): Promise<CoordinatorWorkbook> {
    try {
      const { data } = await http.put<CoordinatorWorkbook>(
        `/metrics/workbooks/${workbookId}/tabs`,
        payload,
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = getMockWorkbooksMap()
      const entryKey = Object.keys(map).find((k) => map[k].id === workbookId)
      if (!entryKey) {
        throw new Error('Libro de coordinación no encontrado.')
      }
      const wb = map[entryKey]
      const tab = wb.tabs.find((t) => t.tabKey === payload.tabKey)
      if (tab) {
        tab.tabPayload = { ...tab.tabPayload, ...payload.tabPayload }
        tab.isCompleted = Boolean(payload.markCompleted ?? tab.isCompleted)
        tab.rowVersion += 1
      }
      wb.rowVersion += 1
      wb.updatedAt = new Date().toISOString()
      saveJson(MOCK_WORKBOOKS_KEY, map)
      return { ...wb }
    }
  },

  async finalizeFinalReport(periodoId: number): Promise<CoordinatorWorkbook> {
    try {
      const { data } = await http.post<CoordinatorWorkbook>('/metrics/final-report/finalize', {
        periodoId,
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const readiness = computeMockReadiness(periodoId)
      if (!readiness.canGenerateFinalReport) {
        throw {
          response: {
            status: 409,
            data: {
              code: 'THRESHOLD_NOT_MET',
              message: `Umbral insuficiente (${readiness.compliancePercentage}%). Se requiere al menos 90% (9 de 10 entregas).`,
            },
          },
        }
      }
      const map = getMockWorkbooksMap()
      const key = `ReporteSemestralCoordinador-${periodoId}`
      if (!map[key]) {
        map[key] = buildDefaultWorkbook('ReporteSemestralCoordinador', periodoId)
      }
      map[key].status = 'Finalized'
      map[key].finalizedAt = new Date().toISOString()
      map[key].rowVersion += 1
      saveJson(MOCK_WORKBOOKS_KEY, map)
      return { ...map[key] }
    }
  },

  async previewWorkbook(
    workbookId: string,
    tabKey?: CoordinatorSheetKey,
    format: PreviewFormat = 'pdf',
  ): Promise<WorkbookPreviewResult> {
    try {
      const { data } = await http.get<WorkbookPreviewResult>(
        `/metrics/workbooks/${workbookId}/preview`,
        { params: { tabKey, format } },
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      return {
        workbookId,
        tabKey,
        previewFormat: format,
        previewUrlOrContent: '',
        fileName: `${workbookId}${tabKey ? `_${tabKey}` : ''}.${format}`,
      }
    }
  },

  async exportWorkbook(workbookId: string, tabKey?: CoordinatorSheetKey): Promise<Blob> {
    const { data } = await http.get<Blob>(`/metrics/workbooks/${workbookId}/export`, {
      params: { tabKey },
      responseType: 'blob',
    })
    return data
  },
}
