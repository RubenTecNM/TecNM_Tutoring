import { isAxiosError } from 'axios'
import { http } from '../../../shared/api/http'
import type {
  ComplianceFilters,
  ComplianceSummaryPage,
  ComplianceSummaryTotals,
  DeliverableStatus,
  DeliverableTask,
  DeliveryReportProgress,
  DeliverySchedule,
  DeliveryScheduleChange,
  DocenteComplianceSummary,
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
  'id' | 'docenteClave' | 'periodoId' | 'formatKey' | 'reportingMonth' | 'status' | 'delayDays' | 'reviewedAt'
  | 'scheduledTabs' | 'deliveryReport'> & { updatedAt: string | null }

// Los ID generados por PostgreSQL se atienden exclusivamente en la API.
export const isPersistedTask = (id: string): boolean =>
  /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id)

const MOCK_COMPLIANCE_TASKS_KEY = 'tecnm_compliance_tasks_v3'

const DOCENTES_CATALOG = [
  { clave: 'D0001', name: 'Ing. Carlos Alberto Mendoza Gómez' },
  { clave: 'D0002', name: 'M.C. Laura Elena Sánchez Morales' },
  { clave: 'D0003', name: 'Dr. Roberto García Villarreal' },
  { clave: 'D0004', name: 'Ing. Patricia Guadalupe Garza Reyes' },
  { clave: 'D0005', name: 'Lic. Fernando Ortiz Domínguez' },
  { clave: 'D0006', name: 'M.A. Silvia Margarita Treviño Luna' },
]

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
  monthP1: number
  monthP2: number
  requiresPhotoEvidence: boolean
  defaultStatus: DeliverableStatus
  defaultDelay: number
}[] = [
  {
    formatKey: 'PlanTrabajo',
    title: 'Plan de trabajo del tutor',
    hasTabs: false,
    monthP1: 2,
    monthP2: 9,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'DiagnosticoInicial',
    title: 'Informe del Diagnóstico',
    hasTabs: false,
    monthP1: 2,
    monthP2: 9,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    hasTabs: false,
    monthP1: 3,
    monthP2: 10,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    hasTabs: false,
    monthP1: 4,
    monthP2: 11,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte Mensual del Tutor',
    hasTabs: false,
    monthP1: 4,
    monthP2: 11,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'SeguimientoMensual',
    title: 'Seguimiento Mensual del Tutor (6 hojas)',
    hasTabs: true,
    tabs: MENSUAL_TABS,
    monthP1: 5,
    monthP2: 12,
    requiresPhotoEvidence: false,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
  {
    formatKey: 'SeguimientoFinal',
    title: 'Seguimiento Final del Tutor (4 hojas)',
    hasTabs: true,
    tabs: FINAL_TABS,
    monthP1: 6,
    monthP2: 12,
    requiresPhotoEvidence: true,
    defaultStatus: 'Pending',
    defaultDelay: 0,
  },
]

export function getFormatTabs(formatKey: FormatKey): readonly FormatTabDefinition[] {
  return FORMAT_CATALOG.find(format => format.formatKey === formatKey)?.tabs ?? []
}

export function resolveDocenteClave(username?: string): string {
  if (!username) return 'D0001'
  if (username === 'usuario') return 'D0001'
  if (username === 'usuario2') return 'D0002'
  return username
}

function buildDefaultTasks(periodoId: number): DeliverableTask[] {
  const all: DeliverableTask[] = []

  for (const doc of DOCENTES_CATALOG) {
    FORMAT_CATALOG.forEach((fmt) => {
      const tabsPayload = fmt.tabs
        ? Object.fromEntries(fmt.tabs.map((t) => [t.tabKey, { observations: '', items: [] }]))
        : undefined

      all.push({
        id: `${doc.clave}-${fmt.formatKey}-${periodoId}`,
        docenteClave: doc.clave,
        periodoId,
        formatKey: fmt.formatKey,
        title: fmt.title,
        hasTabs: fmt.hasTabs,
        tabs: fmt.tabs,
        activeTabKey: fmt.tabs?.[0]?.tabKey,
        reportingMonth: periodoId === 2 ? fmt.monthP2 : fmt.monthP1,
        status: fmt.defaultStatus,
        delayDays: fmt.defaultDelay,
        requiresPhotoEvidence: fmt.requiresPhotoEvidence,
        photoEvidenceUrls: [],
        prefilledData: {
          docente_clave: doc.clave,
          docente_nombre: doc.name,
          periodo_id: periodoId,
          plantel: 'TecNM Campus Monclova',
        },
        formPayload: fmt.hasTabs
          ? { tabs: tabsPayload, observations: '' }
          : { checklist: [], observations: '' },
      })
    })
  }

  return all
}

function loadMockStore(): Record<string, DeliverableTask[]> {
  try {
    const raw = localStorage.getItem(MOCK_COMPLIANCE_TASKS_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as Record<string, DeliverableTask[]>
      if (parsed && typeof parsed === 'object') return parsed
    }
  } catch {
    // Ignorar errores de acceso a localStorage
  }
  return {}
}

function saveMockStore(store: Record<string, DeliverableTask[]>): void {
  try {
    localStorage.setItem(MOCK_COMPLIANCE_TASKS_KEY, JSON.stringify(store))
  } catch {
    // Ignorar errores de cuota
  }
}

function getMockTasksForPeriod(periodoId: number): DeliverableTask[] {
  const store = loadMockStore()
  const key = String(periodoId)
  if (!store[key] || store[key].length === 0) {
    store[key] = buildDefaultTasks(periodoId)
    saveMockStore(store)
  }
  return store[key]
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
    demoTeacherKey?: string,
  ): Promise<PaginatedResponse<DeliverableTask>> {
    const normalizedClave = resolveDocenteClave(docenteClave)
    try {
      const { data } = await http.get<PaginatedResponse<DeliverableListItem>>(
        `/compliance/${encodeURIComponent(normalizedClave)}/${periodoId}`,
        { params: { page, limit, ...filters } },
      )
      return {
        ...data,
        data: data.data.map(hydrateListItem),
      }
    } catch (error) {
      if (isAxiosError(error) && [400, 401, 403].includes(error.response?.status ?? 0)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)
      const mockKey = demoTeacherKey ?? normalizedClave
      let items = periodItems.filter((d) => d.docenteClave === mockKey)
      if (items.length === 0) {
        items = periodItems.filter((d) => d.docenteClave === 'D0001')
      }
      if (filters?.month) items = items.filter((i) => i.reportingMonth === filters.month)
      if (filters?.formatKey) items = items.filter((i) => i.formatKey === filters.formatKey)
      if (filters?.status) items = items.filter((i) => i.status === filters.status)

      const total = items.length
      const start = (page - 1) * limit
      return {
        data: items.slice(start, start + limit),
        page,
        limit,
        total,
      }
    }
  },

  async getDocenteSummaries(
    filters: ComplianceFilters,
    page = 1,
    limit = 20,
  ): Promise<ComplianceSummaryPage> {
    try {
      const { data } = await http.get<ComplianceSummaryPage>(
        '/compliance/summary',
        { params: { ...filters, page, limit } },
      )
      return data
    } catch (error) {
      if (isAxiosError(error) && [400, 401, 403].includes(error.response?.status ?? 0)) throw error
      const periodItems = getMockTasksForPeriod(filters.periodoId)

      let summaries: DocenteComplianceSummary[] = DOCENTES_CATALOG.map((doc) => {
        let docItems = periodItems.filter((d) => d.docenteClave === doc.clave)
        if (filters.month) docItems = docItems.filter((i) => i.reportingMonth === filters.month)
        if (filters.formatKey) docItems = docItems.filter((i) => i.formatKey === filters.formatKey)
        if (filters.status) docItems = docItems.filter((i) => i.status === filters.status)

        const onTime = docItems.filter((d) => d.status === 'OnTime').length
        const late = docItems.filter((d) => d.status === 'Late').length
        const pending = docItems.filter((d) => d.status === 'Pending').length
        const pendingRequired = docItems.filter((d) => d.status === 'Pending' && d.formatKey !== 'Anexo15').length
        const pendingOptional = pending - pendingRequired
        const totalDelayDays = docItems.reduce((acc, curr) => acc + curr.delayDays, 0)

        return {
          docenteClave: doc.clave,
          docenteName: doc.name,
          totalDeliverables: docItems.length,
          requiredTotal: docItems.length - pendingOptional,
          onTime,
          late,
          pending,
          pendingRequired,
          pendingOptional,
          totalDelayDays,
        }
      })

      if (filters.search?.trim()) {
        const q = filters.search.trim().toLowerCase()
        summaries = summaries.filter(
          (s) => s.docenteClave.toLowerCase().includes(q) || s.docenteName.toLowerCase().includes(q),
        )
      }

      const total = summaries.length
      const start = (page - 1) * limit
      const summary = summaries.reduce<ComplianceSummaryTotals>((totals, row) => ({
        totalDeliverables: totals.totalDeliverables + row.totalDeliverables,
        requiredTotal: (totals.requiredTotal ?? 0) + (row.requiredTotal ?? row.totalDeliverables),
        pending: totals.pending + row.pending,
        pendingRequired: totals.pendingRequired + row.pendingRequired,
        pendingOptional: (totals.pendingOptional ?? 0) + (row.pendingOptional ?? 0),
        onTime: totals.onTime + row.onTime,
        late: totals.late + row.late,
        totalDelayDays: totals.totalDelayDays + row.totalDelayDays,
      }), { totalDeliverables: 0, requiredTotal: 0, pending: 0, pendingRequired: 0, pendingOptional: 0, onTime: 0, late: 0, totalDelayDays: 0 })
      return {
        data: summaries.slice(start, start + limit),
        page,
        limit,
        total,
        summary,
      }
    }
  },

  async getDeliverableForm(deliverableId: string, tabKey?: string): Promise<DeliverableTask> {
    try {
      const { data } = await http.get<DeliverableTask>(`/compliance/tasks/${deliverableId}`, {
        params: { tabKey },
      })
      return data
    } catch (error) {
      if (isPersistedTask(deliverableId)) throw error
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const found = store[key].find((t) => t.id === deliverableId)
        if (found) {
          return {
            ...found,
            activeTabKey: tabKey ?? found.activeTabKey ?? found.tabs?.[0]?.tabKey,
          }
        }
      }
      throw new Error(`Tarea no encontrada: ${deliverableId}`)
    }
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
    try {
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
    } catch (error: unknown) {
      const status = (error as { response?: { status?: number } })?.response?.status
      if (payload.photoEvidenceFiles?.length || isPersistedTask(deliverableId) || status === 401 || status === 403 || status === 409 || status === 413 || status === 415 || status === 422) {
        throw error
      }
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const item = store[key].find((t) => t.id === deliverableId)
        if (item) {
          if (payload.tabKey && item.hasTabs) {
            const currentTabs =
              (item.formPayload.tabs as Record<string, unknown> | undefined) ?? {}
            item.formPayload = {
              ...item.formPayload,
              tabs: {
                ...currentTabs,
                [payload.tabKey]: payload.formPayload,
              },
            }
            item.activeTabKey = payload.tabKey
          } else {
            item.formPayload = {
              ...item.formPayload,
              ...payload.formPayload,
            }
          }

          if (item.requiresPhotoEvidence && payload.photoEvidenceFiles?.length) {
            const newUrls = payload.photoEvidenceFiles.map((f) => URL.createObjectURL(f))
            item.photoEvidenceUrls = [...(item.photoEvidenceUrls ?? []), ...newUrls]
          }

          if (payload.submit) {
            item.status = 'OnTime'
            item.delayDays = 0
          }
          item.updatedAt = new Date().toISOString()
          saveMockStore(store)
          return { ...item }
        }
      }
      throw new Error(`No se pudo guardar la tarea: ${deliverableId}`)
    }
  },

  async previewWorksheets(deliverableId: string, tabKey?: string, signal?: AbortSignal): Promise<WorksheetPreviewSheet[]> {
    const { data } = await http.get<WorksheetPreviewSheet[]>(
      `/compliance/tasks/${deliverableId}/preview/worksheets`, { params: { tabKey }, signal },
    )
    return data
  },

  async exportDeliverableTemplate(deliverableId: string, tabKey?: string): Promise<Blob> {
    const normalizedTab = tabKey === 'informe_del_diagnostico' ? undefined : tabKey
    const { data } = await http.get<Blob>(`/compliance/tasks/${deliverableId}/export`, {
      params: { tabKey: normalizedTab },
      responseType: 'blob',
    })
    return data
  },

  async downloadDeliverableTemplate(
    task: Pick<DeliverableTask, 'id' | 'formatKey' | 'hasTabs' | 'docenteClave' | 'periodoId' | 'reportingMonth' | 'deliveryReport' | 'prefilledData'>,
    tabKey?: string,
    fallbackPeriodLabel?: string,
  ): Promise<string> {
    const normalizedTab = tabKey === 'informe_del_diagnostico' ? undefined : tabKey
    const response = await http.get<Blob>(`/compliance/tasks/${task.id}/export`, {
      params: { tabKey: normalizedTab },
      responseType: 'blob',
    })
    const disposition = String(response.headers['content-disposition'] ?? '')
    const utf8Match = /filename\*=UTF-8''([^;\s]+)/i.exec(disposition)
    const plainMatch = /(?:^|;\s*)filename="?([^";]+)"?/i.exec(disposition)
    const headerName = utf8Match?.[1]
      ? decodeURIComponent(utf8Match[1])
      : plainMatch?.[1]?.trim()
    const fileName = headerName || buildDeliverableDownloadName(task, normalizedTab, fallbackPeriodLabel)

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
