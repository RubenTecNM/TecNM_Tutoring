import { http } from '../../../shared/api/http'
import type {
  ComplianceFilters,
  ComplianceSummaryPage,
  DeliverableTask,
  DeliveryReportProgress,
  DeliverySchedule,
  DeliveryScheduleChange,
  FormatComplianceOverview,
  FormatKey,
  FormatTutorEntry,
  FormatTabDefinition,
  PaginatedResponse,
  TutorDeliveryGroup,
  WorksheetPreviewSheet,
} from '../types/compliance'

export type AssignableFormatKey = FormatKey

type DeliverableListItem = Pick<DeliverableTask,
  'id' | 'docenteClave' | 'periodoId' | 'formatKey' | 'reportingMonth' | 'status' | 'delayDays' | 'totalDelayDays'
  | 'delayLabel' | 'hasCapture' | 'dueDate' | 'graceDeadlineDate' | 'toleranceDays' | 'reviewedAt' | 'verifiedAt'
  | 'verifiedBy' | 'verificationNotes' | 'coordinatorSignedAt' | 'coordinatorSignedBy' | 'scheduledTabs' | 'deliveryReport'
> & { updatedAt: string | null }

// Los ID generados por PostgreSQL se atienden exclusivamente en la API.
export const isPersistedTask = (id: string): boolean =>
  /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id)

const MENSUAL_TABS: FormatTabDefinition[] = [
  { tabKey: 'anexo_14_trayectoria_academica', label: 'ANEXO 14 Trayectoria Academica' },
  { tabKey: 'anexo_15_desempeno_acad', label: 'ANEXO 15 desempeño acad' },
  { tabKey: 'seguimiento_ind_reprob', label: 'SEGUIMIENTO IND. REPROB.' },
  { tabKey: 'anexo_19a_mensual_tutor', label: 'Anexo 19A Mensual del tutor' },
  { tabKey: 'seguimiento_individual', label: 'SEGUIMIENTO INDIVIDUAL' },
  { tabKey: 'lista_asistencia', label: 'LISTA DE ASISTENCIA' },
]

const FINAL_TABS: FormatTabDefinition[] = [
  { tabKey: 'anexo_19_reporte_semestral', label: 'Anexo 19 Reporte Semestral' },
  { tabKey: 'informe_final_tutores', label: 'informe final de tutores' },
  { tabKey: 'resultados_indice_reprob', label: 'RESULTADOS DE INDICE DE REPROB.' },
  { tabKey: 'caracteristicas_gpo', label: 'CARACTERISTICAS DEL GPO.' },
]

const FORMAT_CATALOG: {
  formatKey: FormatKey
  title: string
  hasTabs: boolean
  tabs?: FormatTabDefinition[]
  requiresPhotoEvidence: boolean
}[] = [
  {
    formatKey: 'PlanTrabajo',
    title: 'Plan de trabajo del tutor',
    hasTabs: false,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'DiagnosticoInicial',
    title: 'Informe del Diagnóstico',
    hasTabs: false,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    hasTabs: false,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    hasTabs: false,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte Mensual del Tutor',
    hasTabs: false,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'SeguimientoMensual',
    title: 'Seguimiento Mensual del Tutor (6 hojas)',
    hasTabs: true,
    tabs: MENSUAL_TABS,
    requiresPhotoEvidence: false,
  },
  {
    formatKey: 'SeguimientoFinal',
    title: 'Seguimiento Final del Tutor (4 hojas)',
    hasTabs: true,
    tabs: FINAL_TABS,
    requiresPhotoEvidence: true,
  },
]

export function getFormatTabs(formatKey: FormatKey): readonly FormatTabDefinition[] {
  return FORMAT_CATALOG.find(format => format.formatKey === formatKey)?.tabs ?? []
}

export function resolveDocenteClave(username?: string): string {
  return (username ?? '').trim()
}

function hydrateListItem(item: DeliverableListItem): DeliverableTask {
  const format = FORMAT_CATALOG.find((entry) => entry.formatKey === item.formatKey)
  return {
    ...item,
    updatedAt: item.updatedAt ?? undefined,
    title: format?.title ?? item.formatKey,
    hasTabs: format?.hasTabs ?? false,
    tabs: format?.tabs,
    requiresPhotoEvidence: format?.requiresPhotoEvidence ?? false,
    prefilledData: {},
    formPayload: {},
  }
}

export const complianceApi = {
  async getTutorDeliveryGroups(filters: ComplianceFilters): Promise<TutorDeliveryGroup[]> {
    const { periodoId, entregaNumero, month, formatKey, status } = filters
    const { data } = await http.get<Array<Omit<TutorDeliveryGroup, 'tasks'> & { tasks: DeliverableListItem[] }>>(
      `/compliance/deliveries/${periodoId}`,
      { params: { entregaNumero, month, formatKey, status } },
    )
    return data.map(group => ({ ...group, tasks: group.tasks.map(hydrateListItem) }))
  },

  async getFormatsOverview(periodoId: number, entregaNumero: number): Promise<FormatComplianceOverview[]> {
    const { data } = await http.get<FormatComplianceOverview[]>('/compliance/formats/overview', {
      params: { periodoId, entregaNumero },
    })
    return data
  },

  async getFormatTutors(periodoId: number, entregaNumero: number, formatKey: FormatKey): Promise<FormatTutorEntry[]> {
    const { data } = await http.get<FormatTutorEntry[]>(`/compliance/formats/${formatKey}/tutors`, {
      params: { periodoId, entregaNumero },
    })
    return data
  },

  async getDeliveryProgress(periodoId: number): Promise<DeliveryReportProgress[]> {
    const { data } = await http.get<DeliveryReportProgress[]>(`/compliance/progress/${periodoId}`)
    return data
  },

  async getDeliverySchedule(periodoId: number): Promise<DeliverySchedule> {
    const { data } = await http.get<DeliverySchedule>(`/compliance/schedule/${periodoId}`)
    return data
  },

  async saveDeliverySchedule(
    periodoId: number,
    version: number,
    items: DeliveryScheduleChange[],
  ): Promise<DeliverySchedule> {
    const { data } = await http.put<DeliverySchedule>(`/compliance/schedule/${periodoId}`, { version, items })
    return data
  },

  async assignDeliverable(
    formatKey: AssignableFormatKey, docenteClave: string, periodoId: number, reportingMonth: number,
  ): Promise<DeliverableTask> {
    const { data } = await http.post<DeliverableTask>('/compliance/assignments', {
      formatKey,
      docenteClave,
      periodoId,
      reportingMonth,
    })
    return data
  },

  async assignReportDeliverables(
    docenteClave: string,
    periodoId: number,
    entregaNumero: number,
  ): Promise<{ assignedCount: number; existingCount: number; tasks: DeliverableTask[] }> {
    const { data } = await http.post<{ assignedCount: number; existingCount: number; tasks: DeliverableTask[] }>(
      '/compliance/assignments/report',
      { docenteClave, periodoId, entregaNumero },
    )
    return data
  },

  async unassignDeliverable(deliverableId: string): Promise<void> {
    await http.delete(`/compliance/assignments/${deliverableId}`)
  },

  async verifyDeliverable(deliverableId: string, notes?: string): Promise<DeliverableTask> {
    const { data } = await http.post<DeliverableTask>(`/compliance/tasks/${deliverableId}/verify`, {
      notes: notes?.trim() || null,
    })
    return data
  },

  async authorizeSignDeliverable(deliverableId: string): Promise<DeliverableTask> {
    const { data } = await http.post<DeliverableTask>(`/compliance/tasks/${deliverableId}/authorize-sign`)
    return data
  },

  async reviewDeliverable(deliverableId: string): Promise<DeliverableTask> {
    const { data } = await http.put<DeliverableTask>(`/compliance/tasks/${deliverableId}/review`)
    return data
  },

  async getDeliverables(
    docenteClave: string,
    periodoId: number,
    page = 1,
    limit = 20,
    filters?: Pick<ComplianceFilters, 'month' | 'formatKey' | 'status'>,
  ): Promise<PaginatedResponse<DeliverableTask>> {
    const normalizedClave = resolveDocenteClave(docenteClave)
    const { data } = await http.get<PaginatedResponse<DeliverableListItem>>(
      `/compliance/${encodeURIComponent(normalizedClave)}/${periodoId}`,
      { params: { page, limit, ...filters } },
    )
    return {
      ...data,
      data: data.data.map(hydrateListItem),
    }
  },

  async getDocenteSummaries(
    filters: ComplianceFilters,
    page = 1,
    limit = 20,
  ): Promise<ComplianceSummaryPage> {
    const { data } = await http.get<ComplianceSummaryPage>(
      '/compliance/summary',
      { params: { ...filters, page, limit } },
    )
    return data
  },

  async getDeliverableForm(deliverableId: string, tabKey?: string): Promise<DeliverableTask> {
    const { data } = await http.get<DeliverableTask>(`/compliance/tasks/${deliverableId}`, {
      params: { tabKey },
    })
    return data
  },

  async getPhotoEvidence(deliverableId: string, photoId: string): Promise<Blob> {
    const { data } = await http.get<Blob>(`/compliance/tasks/${deliverableId}/evidence/${photoId}`, {
      responseType: 'blob',
    })
    return data
  },

  async saveDeliverableForm(
    deliverableId: string,
    payload: {
      tabKey?: string
      formPayload: Record<string, unknown>
      photoEvidenceFiles?: File[]
      submit?: boolean
    },
  ): Promise<DeliverableTask> {
    const hasFiles = Boolean(payload.photoEvidenceFiles && payload.photoEvidenceFiles.length > 0)
    if (hasFiles) {
      const formData = new FormData()
      formData.append('formPayload', JSON.stringify(payload.formPayload))
      if (payload.tabKey) formData.append('tabKey', payload.tabKey)
      formData.append('submit', String(Boolean(payload.submit)))
      payload.photoEvidenceFiles!.forEach((file) => formData.append('photoEvidenceFiles', file))
      const { data } = await http.post<DeliverableTask>(
        `/compliance/tasks/${deliverableId}/form`,
        formData,
      )
      return data
    }

    const { data } = await http.put<DeliverableTask>(
      `/compliance/tasks/${deliverableId}/form`,
      {
        tabKey: payload.tabKey,
        formPayload: payload.formPayload,
        submit: Boolean(payload.submit),
      },
    )
    return data
  },

  async previewWorksheets(deliverableId: string, tabKey?: string, signal?: AbortSignal): Promise<WorksheetPreviewSheet[]> {
    const { data } = await http.get<WorksheetPreviewSheet[]>(
      `/compliance/tasks/${deliverableId}/preview/worksheets`, { params: { tabKey }, signal },
    )
    return data
  },

  async exportDeliverableTemplate(
    deliverableId: string,
    tabKey?: string,
    format?: 'docx' | 'xlsx',
  ): Promise<Blob> {
    const normalizedTab = tabKey === 'informe_del_diagnostico' ? undefined : tabKey
    const { data } = await http.get<Blob>(`/compliance/tasks/${deliverableId}/export`, {
      params: { tabKey: normalizedTab, format },
      responseType: 'blob',
    })
    return data
  },

  async downloadDeliverableTemplate(
    task: Pick<DeliverableTask, 'id' | 'formatKey' | 'hasTabs' | 'docenteClave' | 'periodoId' | 'reportingMonth' | 'deliveryReport' | 'prefilledData'>,
    tabKey?: string,
    fallbackPeriodLabel?: string,
    format?: 'docx' | 'xlsx',
  ): Promise<string> {
    const normalizedTab = tabKey === 'informe_del_diagnostico' ? undefined : tabKey
    const response = await http.get<Blob>(`/compliance/tasks/${task.id}/export`, {
      params: { tabKey: normalizedTab, format },
      responseType: 'blob',
    })
    const disposition = String(response.headers['content-disposition'] ?? '')
    const utf8Match = /filename\*=UTF-8''([^;\s]+)/i.exec(disposition)
    const plainMatch = /(?:^|;\s*)filename="?([^";]+)"?/i.exec(disposition)
    const headerName = utf8Match?.[1]
      ? decodeURIComponent(utf8Match[1])
      : plainMatch?.[1]?.trim()
    let fileName = headerName || buildDeliverableDownloadName(task, normalizedTab, fallbackPeriodLabel)
    if (format && !fileName.toLowerCase().endsWith(`.${format}`)) {
      fileName = fileName.replace(/\.(docx|xlsx)$/i, `.${format}`)
    }

    const url = URL.createObjectURL(response.data)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    link.remove()
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
    return fileName
  },
}

const FORMAT_DOWNLOAD_SLUGS: Record<FormatKey, string> = {
  PlanTrabajo: 'Plan-de-Trabajo',
  DiagnosticoInicial: 'Informe-Diagnostico',
  Anexo14: 'Anexo-14',
  Anexo15: 'Anexo-15',
  Anexo19AMensual: 'Anexo-19A',
  SeguimientoMensual: 'Seguimiento-Mensual',
  SeguimientoFinal: 'Seguimiento-Final',
}

function sanitizeDownloadSegment(raw: string): string {
  return raw
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-zA-Z0-9_]+/g, '-')
    .replace(/^-+|-+$/g, '')
}

export function buildDeliverableDownloadName(
  task: Pick<DeliverableTask, 'formatKey' | 'hasTabs' | 'docenteClave' | 'periodoId' | 'reportingMonth' | 'deliveryReport' | 'prefilledData'>,
  tabKey?: string,
  fallbackPeriodLabel?: string,
): string {
  const ext = task.hasTabs || task.formatKey === 'DiagnosticoInicial' ? 'xlsx' : 'docx'
  const formatSlug = FORMAT_DOWNLOAD_SLUGS[task.formatKey] ?? sanitizeDownloadSegment(task.formatKey)
  const rawPeriod = String(task.prefilledData?.periodo ?? fallbackPeriodLabel ?? `Periodo-${task.periodoId}`)
  const periodSlug = sanitizeDownloadSegment(rawPeriod)
  const teacherSlug = sanitizeDownloadSegment(task.docenteClave)
  const deliveryNumber = task.deliveryReport?.number
    ?? (task.formatKey === 'PlanTrabajo' || task.formatKey === 'DiagnosticoInicial' ? 1
      : task.formatKey === 'SeguimientoFinal' ? 4 : undefined)
  const deliverySlug = deliveryNumber
    ? `Entrega${deliveryNumber}`
    : task.reportingMonth
      ? `Mes${String(task.reportingMonth).padStart(2, '0')}`
      : ''
  const sheetSlug = tabKey && tabKey !== 'informe_del_diagnostico' ? sanitizeDownloadSegment(tabKey) : ''
  const parts = [formatSlug, periodSlug, teacherSlug, deliverySlug, sheetSlug].filter(Boolean)
  return `${parts.join('_')}.${ext}`
}
