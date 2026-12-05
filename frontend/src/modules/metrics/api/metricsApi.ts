import { isAxiosError } from 'axios'
import { http } from '../../../shared/api/http'
import type { WorksheetPreviewSheet } from '../../../shared/types/worksheetPreview'
import type {
  CoordinatorFormatKey,
  CoordinatorSheetKey,
  CoordinatorWorkbook,
  CreateFailureReportRequest,
  FailureReportItem,
  FinalReportReadiness,
  MetricsFilters,
  PaginatedFailureReports,
  ReportsAnalytics,
  SaveCoordinatorTabPayload,
  SaveUnitFailureTrackingRequest,
  UnitFailureTrackingPayload,
  UnitResultsImportResponse,
} from '../types/metrics'

const LEGACY_WORKBOOKS_KEY = 'tecnm_metrics_workbooks_v1'

function readLegacyWorkbook(formatKey: CoordinatorFormatKey, periodoId: number): CoordinatorWorkbook | undefined {
  try {
    const raw = localStorage.getItem(LEGACY_WORKBOOKS_KEY)
    const workbooks = raw ? JSON.parse(raw) as Record<string, CoordinatorWorkbook> : {}
    const workbook = workbooks?.[`${formatKey}-${periodoId}`]
    return Array.isArray(workbook?.tabs) ? workbook : undefined
  } catch {
    return undefined
  }
}

async function restoreJsonError(error: unknown): Promise<never> {
  if (isAxiosError(error) && error.response?.data instanceof Blob && error.response.data.type.includes('json')) {
    try {
      error.response.data = JSON.parse(await error.response.data.text())
    } catch {
      // El normalizador conserva el código HTTP si la respuesta no se puede leer.
    }
  }
  throw error
}

export const metricsApi = {
  async getReportsAnalytics(filters: MetricsFilters, signal?: AbortSignal): Promise<ReportsAnalytics> {
    const { data } = await http.get<ReportsAnalytics>('/metrics/analytics/reports', { params: filters, signal })
    return data
  },

  async getReadiness(periodoId: number): Promise<FinalReportReadiness> {
    const { data } = await http.get<FinalReportReadiness>('/metrics/readiness', { params: { periodoId } })
    return data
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
    const path = `/metrics/workbooks/${formatKey}`
    const params = { periodoId, tabKey }
    const { data } = await http.get<CoordinatorWorkbook>(path, { params })
    if (data.status === 'Finalized') return data

    const legacyWorkbook = readLegacyWorkbook(formatKey, periodoId)
    let workbook = data
    for (const localTab of legacyWorkbook?.tabs ?? []) {
      const savedTab = workbook.tabs.find(tab => tab.tabKey === localTab.tabKey)
      if (localTab.rowVersion <= 1 || savedTab?.rowVersion !== 1) continue

      try {
        workbook = await this.saveCoordinatorTab(workbook.id, {
          tabKey: localTab.tabKey,
          rowVersion: savedTab.rowVersion,
          tabPayload: localTab.tabPayload,
          markCompleted: localTab.isCompleted,
        })
      } catch (error) {
        if (!isAxiosError(error) || error.response?.status !== 409) throw error
        workbook = (await http.get<CoordinatorWorkbook>(path, { params })).data
      }
    }
    return workbook
  },

  async saveCoordinatorTab(
    workbookId: string,
    payload: SaveCoordinatorTabPayload,
  ): Promise<CoordinatorWorkbook> {
    const { data } = await http.put<CoordinatorWorkbook>(`/metrics/workbooks/${workbookId}/tabs`, payload)
    return data
  },

  async finalizeFinalReport(periodoId: number): Promise<CoordinatorWorkbook> {
    const { data } = await http.post<CoordinatorWorkbook>('/metrics/final-report/finalize', { periodoId })
    return data
  },

  async previewWorkbookSheets(
    workbookId: string, tabKey: CoordinatorSheetKey, signal: AbortSignal,
  ): Promise<WorksheetPreviewSheet[]> {
    const { data } = await http.get<WorksheetPreviewSheet[]>(`/metrics/workbooks/${workbookId}/preview`, {
      params: { tabKey, format: 'xlsx' },
      signal,
    })
    return data
  },

  async exportWorkbook(workbookId: string, tabKey: CoordinatorSheetKey): Promise<void> {
    const response = await http.get<Blob>(`/metrics/workbooks/${workbookId}/export`, {
      params: { tabKey },
      responseType: 'blob',
    }).catch(restoreJsonError)
    const disposition = String(response.headers['content-disposition'] ?? '')
    const fileName = /(?:^|;\s*)filename="?([^";]+)"?/.exec(disposition)?.[1] ?? `${workbookId}-${tabKey}.xlsx`
    const url = URL.createObjectURL(response.data)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    link.remove()
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
  },
}
