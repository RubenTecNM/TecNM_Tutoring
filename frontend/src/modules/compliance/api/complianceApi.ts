import { http } from '../../../shared/api/http'
import { shouldFallbackToLocal } from '../../../shared/api/apiFallback'
import {
  getReportWindowForEntrega,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import {
  buildDeliveryContext,
  DELIVERY_ITEM_BLUEPRINTS,
  getTaskLockState,
  resolveBlueprintByItemKey,
} from '../utils/deliverySchedule'
import {
  getOfficialTemplateMeta,
  getOfficialTemplateUrl,
  OFFICIAL_FORMAT_TEMPLATES,
} from '../utils/templateCatalog'
import { fillOfficialTemplate } from '../utils/templateFiller'
import type {
  ComplianceFilters,
  DeliverableTask,
  DeliveryContextMetadata,
  DocenteComplianceSummary,
  FormatComplianceOverview,
  FormatKey,
  FormatTutorEntry,
  PaginatedResponse,
  PreviewFormat,
  TemplatePreviewResult,
} from '../types/compliance'

export const MOCK_COMPLIANCE_TASKS_KEY = 'tecnm_compliance_tasks_v4'

const DOCENTES_CATALOG = [
  { clave: 'D0001', name: 'Ing. Carlos Alberto Mendoza Gómez' },
  { clave: 'D0002', name: 'M.C. Laura Elena Sánchez Morales' },
  { clave: 'D0003', name: 'Dr. Roberto García Villarreal' },
  { clave: 'D0004', name: 'Ing. Patricia Guadalupe Garza Reyes' },
  { clave: 'D0005', name: 'Lic. Fernando Ortiz Domínguez' },
  { clave: 'D0006', name: 'M.A. Silvia Margarita Treviño Luna' },
]

export function resolveDocenteClave(username?: string): string {
  if (!username) return 'D0001'
  if (username === 'usuario') return 'D0001'
  if (username === 'usuario2') return 'D0002'
  return username
}

function buildDefaultTasks(periodoId: number): DeliverableTask[] {
  const all: DeliverableTask[] = []

  for (const doc of DOCENTES_CATALOG) {
    DELIVERY_ITEM_BLUEPRINTS.forEach((bp) => {
      const reportWindow = getReportWindowForEntrega(periodoId, bp.entregaNumero)
      const deliveryContext = buildDeliveryContext(periodoId, bp.entregaNumero, bp.opcional)
      const tabsPayload = bp.tabs
        ? Object.fromEntries(bp.tabs.map((t) => [t.tabKey, { observations: '', items: [] }]))
        : undefined

      all.push({
        id: `${doc.clave}-E${bp.entregaNumero}-${bp.itemKey}-${periodoId}`,
        docenteClave: doc.clave,
        periodoId,
        entregaNumero: bp.entregaNumero,
        itemKey: bp.itemKey,
        orderInDelivery: bp.orderInDelivery,
        formatKey: bp.formatKey,
        title: bp.title,
        opcional: bp.opcional,
        optionalNote: bp.optionalNote,
        hasTabs: bp.hasTabs,
        tabs: bp.tabs,
        activeTabKey: bp.defaultTabKey ?? bp.tabs?.[0]?.tabKey,
        defaultTabKey: bp.defaultTabKey,
        reportingMonth: reportWindow.defaultMonth,
        reportLabel: reportWindow.reportLabel,
        bimesterLabel: reportWindow.bimesterLabel,
        elaborationWindowLabel: reportWindow.elaborationWindowLabel,
        finalReportNote: reportWindow.finalReportNote,
        deliveryContext,
        status: 'Pending',
        delayDays: 0,
        requiresPhotoEvidence: bp.requiresPhotoEvidence,
        photoEvidenceUrls: [],
        prefilledData: {
          docente_clave: doc.clave,
          docente_nombre: doc.name,
          periodo_id: periodoId,
          entrega_numero: bp.entregaNumero,
          reporte_label: reportWindow.reportLabel,
          bimestre_label: reportWindow.bimesterLabel,
          ventana_elaboracion: reportWindow.elaborationWindowLabel,
          plantel: 'TecNM Campus Monclova',
        },
        formPayload: bp.hasTabs
          ? { tabs: tabsPayload, observations: '', deliveryContext }
          : { checklist: [], observations: '', deliveryContext },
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

function hydrateTaskMetadata(task: DeliverableTask): DeliverableTask {
  const entregaNumero: EntregaNumero = task.entregaNumero ?? 1
  const win = getReportWindowForEntrega(task.periodoId, entregaNumero)
  const deliveryContext = buildDeliveryContext(task.periodoId, entregaNumero, task.opcional)
  return {
    ...task,
    entregaNumero,
    reportingMonth: task.reportingMonth ?? win.defaultMonth,
    reportLabel: win.reportLabel,
    bimesterLabel: win.bimesterLabel,
    elaborationWindowLabel: win.elaborationWindowLabel,
    finalReportNote: win.finalReportNote,
    deliveryContext,
  }
}

function getMockTasksForPeriod(periodoId: number): DeliverableTask[] {
  const store = loadMockStore()
  const key = String(periodoId)
  if (!store[key] || store[key].length === 0) {
    store[key] = buildDefaultTasks(periodoId)
    saveMockStore(store)
  }
  return store[key].map(hydrateTaskMetadata)
}

export const complianceApi = {
  async getDeliverables(
    docenteClave: string,
    periodoId: number,
    page = 1,
    limit = 40,
    filters?: Pick<ComplianceFilters, 'entregaNumero' | 'month' | 'formatKey' | 'status'>,
  ): Promise<PaginatedResponse<DeliverableTask>> {
    const normalizedClave = resolveDocenteClave(docenteClave)
    try {
      const { data } = await http.get<PaginatedResponse<DeliverableTask>>(
        `/compliance/${normalizedClave}/${periodoId}`,
        { params: { page, limit, ...filters } },
      )
      return {
        ...data,
        data: data.data.map(hydrateTaskMetadata),
      }
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)
      let items = periodItems.filter((d) => d.docenteClave === normalizedClave)
      if (items.length === 0) {
        items = periodItems.filter((d) => d.docenteClave === 'D0001')
      }
      if (filters?.entregaNumero) {
        items = items.filter((i) => i.entregaNumero === filters.entregaNumero)
      }
      if (filters?.month) {
        items = items.filter((i) => {
          const win = getReportWindowForEntrega(periodoId, i.entregaNumero)
          return i.reportingMonth === filters.month || win.months.includes(filters.month!)
        })
      }
      if (filters?.formatKey) items = items.filter((i) => i.formatKey === filters.formatKey)
      if (filters?.status) items = items.filter((i) => i.status === filters.status)

      items.sort(
        (a, b) => a.entregaNumero - b.entregaNumero || a.orderInDelivery - b.orderInDelivery,
      )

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
  ): Promise<PaginatedResponse<DocenteComplianceSummary>> {
    try {
      const { data } = await http.get<PaginatedResponse<DocenteComplianceSummary>>(
        '/compliance/summary',
        { params: { ...filters, page, limit } },
      )
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(filters.periodoId)

      let summaries: DocenteComplianceSummary[] = DOCENTES_CATALOG.map((doc) => {
        let docItems = periodItems.filter((d) => d.docenteClave === doc.clave)
        if (filters.entregaNumero) {
          docItems = docItems.filter((i) => i.entregaNumero === filters.entregaNumero)
        }
        if (filters.month) {
          docItems = docItems.filter((i) => {
            const win = getReportWindowForEntrega(filters.periodoId, i.entregaNumero)
            return i.reportingMonth === filters.month || win.months.includes(filters.month!)
          })
        }
        if (filters.formatKey) docItems = docItems.filter((i) => i.formatKey === filters.formatKey)
        if (filters.status) docItems = docItems.filter((i) => i.status === filters.status)

        const mandatoryItems = docItems.filter((d) => !d.opcional)
        const onTime = docItems.filter((d) => d.status === 'OnTime').length
        const late = docItems.filter((d) => d.status === 'Late').length
        // Pendientes obligatorios para reflejar cumplimiento real sin penalizar Anexo 15 opcional
        const pending = mandatoryItems.filter((d) => d.status === 'Pending').length
        const totalDelayDays = docItems.reduce((acc, curr) => acc + curr.delayDays, 0)

        return {
          docenteClave: doc.clave,
          docenteName: doc.name,
          totalDeliverables: docItems.length,
          mandatoryDeliverables: mandatoryItems.length,
          onTime,
          late,
          pending,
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
      return {
        data: summaries.slice(start, start + limit),
        page,
        limit,
        total,
      }
    }
  },

  async getDeliverableForm(deliverableId: string, tabKey?: string): Promise<DeliverableTask> {
    try {
      const { data } = await http.get<DeliverableTask>(`/compliance/tasks/${deliverableId}`, {
        params: { tabKey },
      })
      return hydrateTaskMetadata(data)
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const found = store[key].find((t) => t.id === deliverableId)
        if (found) {
          const hydrated = hydrateTaskMetadata(found)
          return {
            ...hydrated,
            activeTabKey:
              tabKey ?? hydrated.defaultTabKey ?? hydrated.activeTabKey ?? hydrated.tabs?.[0]?.tabKey,
          }
        }
      }
      throw new Error(`Tarea no encontrada: ${deliverableId}`)
    }
  },

  async saveDeliverableForm(
    deliverableId: string,
    payload: {
      tabKey?: string
      formPayload: Record<string, unknown>
      photoEvidenceFiles?: File[]
      submit?: boolean
      deliveryContext?: DeliveryContextMetadata
    },
  ): Promise<DeliverableTask> {
    try {
      const hasFiles = Boolean(payload.photoEvidenceFiles && payload.photoEvidenceFiles.length > 0)
      const enrichedPayload: Record<string, unknown> = payload.deliveryContext
        ? { ...payload.formPayload, deliveryContext: payload.deliveryContext }
        : payload.formPayload

      if (hasFiles) {
        const formData = new FormData()
        formData.append('formPayload', JSON.stringify(enrichedPayload))
        if (payload.tabKey) formData.append('tabKey', payload.tabKey)
        if (payload.deliveryContext) {
          formData.append('deliveryContext', JSON.stringify(payload.deliveryContext))
        }
        formData.append('submit', String(Boolean(payload.submit)))
        payload.photoEvidenceFiles!.forEach((file) => formData.append('photoEvidenceFiles', file))
        const { data } = await http.post<DeliverableTask>(
          `/compliance/tasks/${deliverableId}/form`,
          formData,
        )
        return hydrateTaskMetadata(data)
      }

      const { data } = await http.put<DeliverableTask>(
        `/compliance/tasks/${deliverableId}/form`,
        {
          tabKey: payload.tabKey,
          formPayload: enrichedPayload,
          deliveryContext: payload.deliveryContext,
          submit: Boolean(payload.submit),
        },
      )
      return hydrateTaskMetadata(data)
    } catch (error: unknown) {
      if (!shouldFallbackToLocal(error)) {
        throw error
      }
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const item = store[key].find((t) => t.id === deliverableId)
        if (item) {
          const tutorTasks = store[key]
            .filter((t) => t.docenteClave === item.docenteClave)
            .map(hydrateTaskMetadata)
          const lockState = getTaskLockState(hydrateTaskMetadata(item), tutorTasks)
          if (lockState.locked) {
            throw {
              response: {
                status: 409,
                data: {
                  code: 'DELIVERY_LOCKED',
                  message: lockState.reason,
                },
              },
            }
          }

          const resolvedContext =
            payload.deliveryContext ??
            buildDeliveryContext(item.periodoId, item.entregaNumero ?? 1, item.opcional)
          const enrichedFormPayload = {
            ...payload.formPayload,
            deliveryContext: resolvedContext,
          }

          if (payload.tabKey && item.hasTabs) {
            const currentTabs =
              (item.formPayload.tabs as Record<string, unknown> | undefined) ?? {}
            item.formPayload = {
              ...item.formPayload,
              deliveryContext: resolvedContext,
              tabs: {
                ...currentTabs,
                [payload.tabKey]: enrichedFormPayload,
              },
            }
            item.activeTabKey = payload.tabKey
          } else {
            item.formPayload = {
              ...item.formPayload,
              ...enrichedFormPayload,
            }
          }

          if (item.requiresPhotoEvidence && payload.photoEvidenceFiles?.length) {
            const newRefs = payload.photoEvidenceFiles.map(
              (f) => `local-evidence://${encodeURIComponent(f.name)}`,
            )
            item.photoEvidenceUrls = [...(item.photoEvidenceUrls ?? []), ...newRefs]
          }

          if (payload.submit) {
            item.status = 'OnTime'
            item.delayDays = 0
          }
          item.deliveryContext = resolvedContext
          item.updatedAt = new Date().toISOString()
          saveMockStore(store)
          return hydrateTaskMetadata({ ...item })
        }
      }
      throw new Error(`No se pudo guardar la tarea: ${deliverableId}`)
    }
  },

  async previewDeliverableTemplate(
    deliverableId: string,
    tabKey?: string,
    format: PreviewFormat = 'pdf',
  ): Promise<TemplatePreviewResult> {
    try {
      const { data } = await http.get<TemplatePreviewResult>(
        `/compliance/tasks/${deliverableId}/preview`,
        { params: { tabKey, format } },
      )
      return data
    } catch {
      return {
        deliverableId,
        tabKey,
        previewFormat: format,
        previewUrlOrContent: '',
        fileName: `${deliverableId}${tabKey ? `_${tabKey}` : ''}.${format}`,
      }
    }
  },

  async exportDeliverableTemplate(
    deliverableId: string,
    tabKey?: string,
    formatKey?: FormatKey,
    taskSnapshot?: DeliverableTask,
  ): Promise<Blob> {
    try {
      const { data } = await http.get<Blob>(`/compliance/tasks/${deliverableId}/export`, {
        params: { tabKey },
        responseType: 'blob',
      })
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const task = taskSnapshot ?? findTaskInMockStore(deliverableId)
      const resolvedFormatKey =
        task?.formatKey ?? formatKey ?? resolveFormatKeyFromId(deliverableId)
      if (!resolvedFormatKey) throw error

      const templateRes = await fetch(getOfficialTemplateUrl(resolvedFormatKey))
      if (!templateRes.ok) throw error
      const rawTemplate = await templateRes.blob()
      if (!task) return rawTemplate
      return await fillOfficialTemplate(rawTemplate, task)
    }
  },

  async getFormatsOverview(
    periodoId: number,
    entregaNumero?: EntregaNumero,
  ): Promise<FormatComplianceOverview[]> {
    try {
      const { data } = await http.get<FormatComplianceOverview[]>('/compliance/formats/overview', {
        params: { periodoId, entregaNumero },
      })
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)

      return OFFICIAL_FORMAT_TEMPLATES.filter((meta) =>
        entregaNumero ? meta.deliveries.includes(entregaNumero) : true,
      ).map((meta) => {
        const formatTasks = periodItems.filter(
          (t) =>
            t.formatKey === meta.formatKey &&
            (entregaNumero ? t.entregaNumero === entregaNumero : true),
        )
        const updatedTutors = new Set(
          formatTasks.filter((t) => hasTaskUpdates(t)).map((t) => t.docenteClave),
        )
        const deliveredCount = formatTasks.filter(
          (t) => t.status === 'OnTime' || t.status === 'Late',
        ).length
        const latestUpdateAt = formatTasks
          .filter((t) => hasTaskUpdates(t))
          .map((t) => t.updatedAt)
          .filter((d): d is string => Boolean(d))
          .sort()
          .pop()

        return {
          ...meta,
          totalTutors: DOCENTES_CATALOG.length,
          updatedCount: updatedTutors.size,
          deliveredCount,
          pendingCount: formatTasks.filter((t) => t.status === 'Pending').length,
          latestUpdateAt,
        }
      })
    }
  },

  async getFormatTutorEntries(
    formatKey: FormatKey,
    periodoId: number,
    entregaNumero?: EntregaNumero,
  ): Promise<FormatTutorEntry[]> {
    try {
      const { data } = await http.get<FormatTutorEntry[]>(
        `/compliance/formats/${formatKey}/tutors`,
        { params: { periodoId, entregaNumero } },
      )
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)
      const matchingTasks = periodItems.filter(
        (t) =>
          t.formatKey === formatKey &&
          (entregaNumero ? t.entregaNumero === entregaNumero : true),
      )

      const entries: FormatTutorEntry[] = []
      for (const doc of DOCENTES_CATALOG) {
        const docTasks = matchingTasks.filter((t) => t.docenteClave === doc.clave)
        for (const task of docTasks) {
          const updated = hasTaskUpdates(task)
          entries.push({
            docenteClave: doc.clave,
            docenteName: doc.name,
            task,
            hasUpdates: updated,
            updatedAt: task.updatedAt,
            updatedSummary: describeTaskUpdate(task, updated),
          })
        }
      }
      return entries
    }
  },

  async getDeliverableLockReason(task: DeliverableTask, role?: string): Promise<string> {
    if (role === 'Admin' || (task.entregaNumero ?? 1) <= 1) return ''
    try {
      const res = await this.getDeliverables(task.docenteClave, task.periodoId, 1, 50)
      return getTaskLockState(task, res.data).reason
    } catch {
      return ''
    }
  },
}

function findTaskInMockStore(deliverableId: string): DeliverableTask | undefined {
  const store = loadMockStore()
  for (const key of Object.keys(store)) {
    const found = store[key].find((t) => t.id === deliverableId)
    if (found) return hydrateTaskMetadata(found)
  }
  return undefined
}

function resolveFormatKeyFromId(deliverableId: string): FormatKey | undefined {
  const direct = OFFICIAL_FORMAT_TEMPLATES.find((m) =>
    deliverableId.includes(`-${m.formatKey}-`),
  )?.formatKey
  if (direct) return direct

  const match = deliverableId.match(/-E[1-4]-([^-]+)-/)
  if (match?.[1]) {
    return resolveBlueprintByItemKey(match[1])?.formatKey
  }
  return undefined
}

function hasTaskUpdates(task: DeliverableTask): boolean {
  if (task.updatedAt || task.status !== 'Pending') return true
  if (task.photoEvidenceUrls && task.photoEvidenceUrls.length > 0) return true
  if (task.hasTabs && task.formPayload?.tabs && typeof task.formPayload.tabs === 'object') {
    const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
    return Object.values(tabs).some((tab) => tab && Object.keys(tab).length > 2)
  }
  const keys = Object.keys(task.formPayload ?? {}).filter(
    (k) => k !== 'checklist' && k !== 'observations' && k !== 'deliveryContext',
  )
  const obs = String(task.formPayload?.observations ?? '').trim()
  return keys.length > 0 || obs.length > 0
}

function describeTaskUpdate(task: DeliverableTask, hasUpdates: boolean): string {
  const entregaPrefix = `Entrega ${task.entregaNumero} (${task.bimesterLabel ?? ''})`
  if (!hasUpdates) {
    return task.opcional
      ? `${entregaPrefix} · Opcional sin captura`
      : `${entregaPrefix} · Sin modificaciones registradas`
  }
  const meta = getOfficialTemplateMeta(task.formatKey)
  if (task.hasTabs && task.formPayload?.tabs && typeof task.formPayload.tabs === 'object') {
    const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
    const savedTabs = Object.values(tabs).filter((t) => t && Object.keys(t).length > 2).length
    return task.status === 'Pending'
      ? `${entregaPrefix} · Borrador (${savedTabs}/${meta.tabsCount} hojas)`
      : `${entregaPrefix} · Entregado (${savedTabs}/${meta.tabsCount} hojas)`
  }
  return task.status === 'Pending'
    ? `${entregaPrefix} · Borrador con modificaciones`
    : `${entregaPrefix} · Documento entregado`
}
