import {
  getMonthName,
  getPeriodLabel,
  getReportWindowForEntrega,
  resolveAcademicPeriodReports,
  type AcademicReportWindow,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import { isDemoSeedEnabled } from '../../../shared/mocks/realisticSeed'
import type {
  DeliverableTask,
  DeliveryContextMetadata,
  DocumentDueDayConfig,
  FormatKey,
  FormatTabDefinition,
  SaveDocumentDueDayItem,
} from '../types/compliance'

export const ANEXO_15_OPTIONAL_NOTE =
  'Opcional: solo se proporciona a estudiantes cuando no conocen sus evaluaciones; su omisión no bloquea el cumplimiento de la entrega ni el avance al siguiente informe.'

export const DOCUMENT_DUE_DAYS_STORAGE_KEY = 'tecnm_compliance_due_days_v1'

export const MENSUAL_TABS: FormatTabDefinition[] = [
  { tabKey: 'anexo_14_trayectoria_academica', label: 'ANEXO 14 Trayectoria Academica' },
  { tabKey: 'anexo_15_desempeno_acad', label: 'ANEXO 15 desempeño acad' },
  { tabKey: 'seguimiento_ind_reprob', label: 'SEGUIMIENTO IND. REPROB.' },
  { tabKey: 'anexo_19a_mensual_tutor', label: 'Anexo 19A Mensual del tutor' },
  { tabKey: 'seguimiento_individual', label: 'SEGUIMIENTO INDIVIDUAL' },
  { tabKey: 'lista_asistencia', label: 'LISTA DE ASISTENCIA' },
]

export const FINAL_TABS: FormatTabDefinition[] = [
  { tabKey: 'caracteristicas_gpo', label: 'CARACTERISTICAS DEL GPO.' },
  { tabKey: 'resultados_indice_reprob', label: 'RESULTADOS DE INDICE DE REPROB.' },
  { tabKey: 'anexo_19_reporte_semestral', label: 'Anexo 19 Reporte Semestral' },
  { tabKey: 'informe_final_tutores', label: 'informe final de tutores', requiresPhotoEvidence: true },
]

export interface DeliveryItemBlueprint {
  entregaNumero: EntregaNumero
  orderInDelivery: number
  itemKey: string
  formatKey: FormatKey
  title: string
  opcional: boolean
  optionalNote?: string
  coordinatorOnly?: boolean
  hasTabs: boolean
  tabs?: FormatTabDefinition[]
  defaultTabKey?: string
  requiresPhotoEvidence: boolean
  defaultDemoDay: number
}

/**
 * Entregas asignadas a tutores (Informes 1 a 4):
 * - 1er informe (Feb / Sep): Plan de Trabajo, Informe Diagnóstico, Anexo 14, Anexo 15 (opcional), Anexo 19-A, Lista de asistencia.
 * - 2do informe (Mar / Oct): Anexo 14, Anexo 15 (opcional), Anexo 19-A, Índice de reprobación, Lista de asistencia.
 * - 3er informe (Abr / Nov): Anexo 14, Anexo 15 (opcional), Anexo 19-A, Índice de reprobación, Lista de asistencia.
 * - 4to informe — Informe final (May / Dic): Características de grupo, Índice de reprobación, Anexo 19 Reporte semestral, Informe final de tutores.
 */
export const DELIVERY_ITEM_BLUEPRINTS: DeliveryItemBlueprint[] = [
  // Primera entrega (Febrero en P1 / Septiembre en P2)
  {
    entregaNumero: 1,
    orderInDelivery: 1,
    itemKey: 'PlanTrabajo',
    formatKey: 'PlanTrabajo',
    title: 'Plan de Trabajo',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 12,
  },
  {
    entregaNumero: 1,
    orderInDelivery: 2,
    itemKey: 'DiagnosticoInicial',
    formatKey: 'DiagnosticoInicial',
    title: 'Informe Diagnóstico',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 14,
  },
  {
    entregaNumero: 1,
    orderInDelivery: 3,
    itemKey: 'Anexo14',
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 1,
    orderInDelivery: 4,
    itemKey: 'Anexo15',
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    opcional: true,
    optionalNote: ANEXO_15_OPTIONAL_NOTE,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 1,
    orderInDelivery: 5,
    itemKey: 'Anexo19AMensual',
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte del Tutor',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 26,
  },
  {
    entregaNumero: 1,
    orderInDelivery: 6,
    itemKey: 'ListaAsistencia',
    formatKey: 'SeguimientoMensual',
    title: 'Lista de asistencia',
    opcional: false,
    hasTabs: true,
    tabs: MENSUAL_TABS,
    defaultTabKey: 'lista_asistencia',
    requiresPhotoEvidence: false,
    defaultDemoDay: 27,
  },

  // Segundo informe (Marzo en P1 / Octubre en P2)
  {
    entregaNumero: 2,
    orderInDelivery: 1,
    itemKey: 'Anexo14',
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 2,
    orderInDelivery: 2,
    itemKey: 'Anexo15',
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    opcional: true,
    optionalNote: ANEXO_15_OPTIONAL_NOTE,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 2,
    orderInDelivery: 3,
    itemKey: 'Anexo19AMensual',
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte del Tutor',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 26,
  },
  {
    entregaNumero: 2,
    orderInDelivery: 4,
    itemKey: 'IndiceReprobacion',
    formatKey: 'SeguimientoMensual',
    title: 'Índice de reprobación',
    opcional: false,
    hasTabs: true,
    tabs: MENSUAL_TABS,
    defaultTabKey: 'seguimiento_ind_reprob',
    requiresPhotoEvidence: false,
    defaultDemoDay: 27,
  },
  {
    entregaNumero: 2,
    orderInDelivery: 5,
    itemKey: 'ListaAsistencia',
    formatKey: 'SeguimientoMensual',
    title: 'Lista de asistencia',
    opcional: false,
    hasTabs: true,
    tabs: MENSUAL_TABS,
    defaultTabKey: 'lista_asistencia',
    requiresPhotoEvidence: false,
    defaultDemoDay: 28,
  },

  // Tercer informe (Abril en P1 / Noviembre en P2)
  {
    entregaNumero: 3,
    orderInDelivery: 1,
    itemKey: 'Anexo14',
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 3,
    orderInDelivery: 2,
    itemKey: 'Anexo15',
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    opcional: true,
    optionalNote: ANEXO_15_OPTIONAL_NOTE,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 3,
    orderInDelivery: 3,
    itemKey: 'Anexo19AMensual',
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte del Tutor',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
    defaultDemoDay: 26,
  },
  {
    entregaNumero: 3,
    orderInDelivery: 4,
    itemKey: 'IndiceReprobacion',
    formatKey: 'SeguimientoMensual',
    title: 'Índice de reprobación',
    opcional: false,
    hasTabs: true,
    tabs: MENSUAL_TABS,
    defaultTabKey: 'seguimiento_ind_reprob',
    requiresPhotoEvidence: false,
    defaultDemoDay: 27,
  },
  {
    entregaNumero: 3,
    orderInDelivery: 5,
    itemKey: 'ListaAsistencia',
    formatKey: 'SeguimientoMensual',
    title: 'Lista de asistencia',
    opcional: false,
    hasTabs: true,
    tabs: MENSUAL_TABS,
    defaultTabKey: 'lista_asistencia',
    requiresPhotoEvidence: false,
    defaultDemoDay: 28,
  },

  // Cuarto informe — Informe final (Mayo en P1 / Diciembre en P2)
  {
    entregaNumero: 4,
    orderInDelivery: 1,
    itemKey: 'CaracteristicasGrupo',
    formatKey: 'SeguimientoFinal',
    title: 'Características de grupo',
    opcional: false,
    hasTabs: true,
    tabs: FINAL_TABS,
    defaultTabKey: 'caracteristicas_gpo',
    requiresPhotoEvidence: false,
    defaultDemoDay: 22,
  },
  {
    entregaNumero: 4,
    orderInDelivery: 2,
    itemKey: 'IndiceReprobacionFinal',
    formatKey: 'SeguimientoFinal',
    title: 'Índice de reprobación (Final)',
    opcional: false,
    hasTabs: true,
    tabs: FINAL_TABS,
    defaultTabKey: 'resultados_indice_reprob',
    requiresPhotoEvidence: false,
    defaultDemoDay: 24,
  },
  {
    entregaNumero: 4,
    orderInDelivery: 3,
    itemKey: 'Anexo19ReporteSemestral',
    formatKey: 'SeguimientoFinal',
    title: 'Anexo 19 Reporte semestral',
    opcional: false,
    hasTabs: true,
    tabs: FINAL_TABS,
    defaultTabKey: 'anexo_19_reporte_semestral',
    requiresPhotoEvidence: false,
    defaultDemoDay: 26,
  },
  {
    entregaNumero: 4,
    orderInDelivery: 4,
    itemKey: 'InformeFinalTutores',
    formatKey: 'SeguimientoFinal',
    title: 'Informe final de tutores',
    opcional: false,
    hasTabs: true,
    tabs: FINAL_TABS,
    defaultTabKey: 'informe_final_tutores',
    requiresPhotoEvidence: true,
    defaultDemoDay: 28,
  },
]

/**
 * Quinto informe — Solo Coordinación (Junio en P1 / Enero año+1 en P2).
 * No se asigna como entrega obligatoria de tutor.
 */
export const COORDINATOR_FIFTH_REPORT_BLUEPRINT: DeliveryItemBlueprint = {
  entregaNumero: 5,
  orderInDelivery: 1,
  itemKey: 'InformeFinalCoordinacion',
  formatKey: 'SeguimientoFinal',
  title: 'Informe final coordinación',
  opcional: false,
  coordinatorOnly: true,
  hasTabs: false,
  requiresPhotoEvidence: false,
  defaultDemoDay: 20,
}

export const ALL_SCHEDULE_BLUEPRINTS: DeliveryItemBlueprint[] = [
  ...DELIVERY_ITEM_BLUEPRINTS,
  COORDINATOR_FIFTH_REPORT_BLUEPRINT,
]

export function buildDocumentScheduleKey(entregaNumero: EntregaNumero, itemKey: string): string {
  return `${entregaNumero}:${itemKey}`
}

export function buildDueDateIso(
  dueYear: number,
  fixedMonth: number,
  assignedDueDay: number | null,
): string | undefined {
  if (assignedDueDay === null || !Number.isInteger(assignedDueDay)) return undefined
  const mm = String(fixedMonth).padStart(2, '0')
  const dd = String(assignedDueDay).padStart(2, '0')
  return `${dueYear}-${mm}-${dd}`
}

export function formatDueDateLabel(
  dueYear: number,
  fixedMonth: number,
  assignedDueDay: number | null,
): string {
  const monthLabel = getMonthName(fixedMonth)
  if (assignedDueDay === null || !Number.isInteger(assignedDueDay)) {
    return `Día pendiente de asignar (${monthLabel} ${dueYear})`
  }
  return `${assignedDueDay} de ${monthLabel} de ${dueYear}`
}

export function validateAssignedDueDay(
  dueDay: number | null | undefined,
  maxDay: number,
  label: string,
): string | null {
  if (dueDay === null || dueDay === undefined) return null
  if (!Number.isInteger(dueDay) || dueDay < 1 || dueDay > maxDay) {
    return `${label}: el día de entrega debe ser un entero entre 1 y ${maxDay}.`
  }
  return null
}

function loadDueDaysStore(): Record<string, Record<string, number | null>> {
  if (typeof window === 'undefined' || !window.localStorage) return {}
  try {
    const raw = window.localStorage.getItem(DOCUMENT_DUE_DAYS_STORAGE_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as Record<string, Record<string, number | null>>
      if (parsed && typeof parsed === 'object') return parsed
    }
  } catch {
    // Ignorar errores de storage
  }
  return {}
}

function saveDueDaysStore(store: Record<string, Record<string, number | null>>): void {
  if (typeof window === 'undefined' || !window.localStorage) return
  try {
    window.localStorage.setItem(DOCUMENT_DUE_DAYS_STORAGE_KEY, JSON.stringify(store))
  } catch {
    // Ignorar cuota de storage
  }
}

export function getDueDayMapForPeriod(periodoId: number): Record<string, number | null> {
  const store = loadDueDaysStore()
  const key = String(periodoId)
  if (store[key]) return store[key]

  const initial: Record<string, number | null> = {}
  const useDemoDefaults = isDemoSeedEnabled()
  for (const bp of ALL_SCHEDULE_BLUEPRINTS) {
    const win = getReportWindowForEntrega(periodoId, bp.entregaNumero)
    initial[buildDocumentScheduleKey(bp.entregaNumero, bp.itemKey)] = useDemoDefaults
      ? Math.min(bp.defaultDemoDay, win.maxDay)
      : null
  }
  return initial
}

export function saveDueDayMapForPeriod(
  periodoId: number,
  items: SaveDocumentDueDayItem[],
): DocumentDueDayConfig[] {
  const store = loadDueDaysStore()
  const key = String(periodoId)
  const current = { ...getDueDayMapForPeriod(periodoId) }

  for (const item of items) {
    const win = getReportWindowForEntrega(periodoId, item.entregaNumero)
    const bp = ALL_SCHEDULE_BLUEPRINTS.find(
      (b) => b.entregaNumero === item.entregaNumero && b.itemKey === item.itemKey,
    )
    const err = validateAssignedDueDay(
      item.assignedDueDay,
      win.maxDay,
      `${bp?.title ?? item.itemKey} (${win.fixedMonthLabel} ${win.dueYear})`,
    )
    if (err) {
      throw {
        response: {
          status: 422,
          data: { code: 'VALIDATION_ERROR', message: err },
        },
      }
    }
    current[buildDocumentScheduleKey(item.entregaNumero, item.itemKey)] = item.assignedDueDay
  }

  store[key] = current
  saveDueDaysStore(store)
  return buildDocumentDueDayList(periodoId)
}

export function getAssignedDueDayForDocument(
  periodoId: number,
  entregaNumero: EntregaNumero,
  itemKey?: string,
): number | null {
  if (!itemKey) return null
  const map = getDueDayMapForPeriod(periodoId)
  const key = buildDocumentScheduleKey(entregaNumero, itemKey)
  const raw = map[key]
  if (raw === null || raw === undefined) return null
  const win = getReportWindowForEntrega(periodoId, entregaNumero)
  return Math.max(1, Math.min(win.maxDay, raw))
}

export function buildDocumentDueDayList(periodoId: number): DocumentDueDayConfig[] {
  const map = getDueDayMapForPeriod(periodoId)
  return ALL_SCHEDULE_BLUEPRINTS.map((bp) => {
    const win = getReportWindowForEntrega(periodoId, bp.entregaNumero)
    const key = buildDocumentScheduleKey(bp.entregaNumero, bp.itemKey)
    const rawDay = map[key] ?? null
    const assignedDueDay =
      rawDay !== null && Number.isInteger(rawDay)
        ? Math.max(1, Math.min(win.maxDay, rawDay))
        : null
    return {
      periodoId,
      entregaNumero: bp.entregaNumero,
      orderInDelivery: bp.orderInDelivery,
      itemKey: bp.itemKey,
      title: bp.title,
      opcional: bp.opcional,
      coordinatorOnly: bp.coordinatorOnly,
      fixedMonth: win.fixedMonth,
      fixedMonthLabel: win.fixedMonthLabel,
      dueYear: win.dueYear,
      maxDay: win.maxDay,
      assignedDueDay,
      dueDateIso: buildDueDateIso(win.dueYear, win.fixedMonth, assignedDueDay),
      dueDateLabel: formatDueDateLabel(win.dueYear, win.fixedMonth, assignedDueDay),
    }
  })
}

export function isTaskSubmitted(task: Pick<DeliverableTask, 'status'>): boolean {
  return task.status === 'OnTime' || task.status === 'Late'
}

export function buildDeliveryContext(
  periodoId: number,
  entregaNumero: EntregaNumero,
  opcional?: boolean,
  itemKey?: string,
  explicitDueDay?: number | null,
): DeliveryContextMetadata {
  const win = getReportWindowForEntrega(periodoId, entregaNumero)
  const assignedDueDay =
    explicitDueDay !== undefined
      ? explicitDueDay
      : getAssignedDueDayForDocument(periodoId, entregaNumero, itemKey)
  return {
    entregaNumero,
    deliveryLabel: win.deliveryLabel,
    reportLabel: win.reportLabel,
    bimesterLabel: win.bimesterLabel,
    elaborationWindowLabel: win.elaborationWindowLabel,
    finalReportNote: win.finalReportNote,
    periodoId,
    periodLabel: getPeriodLabel(periodoId),
    fixedMonth: win.fixedMonth,
    fixedMonthLabel: win.fixedMonthLabel,
    dueYear: win.dueYear,
    maxDay: win.maxDay,
    assignedDueDay,
    dueDateIso: buildDueDateIso(win.dueYear, win.fixedMonth, assignedDueDay),
    dueDateLabel: formatDueDateLabel(win.dueYear, win.fixedMonth, assignedDueDay),
    coordinatorOnly: win.coordinatorOnly,
    opcional: Boolean(opcional),
    optionalNote: opcional ? ANEXO_15_OPTIONAL_NOTE : undefined,
  }
}

export function resolveTaskDeliveryContext(task: DeliverableTask): DeliveryContextMetadata {
  const entregaNumero: EntregaNumero = task.entregaNumero ?? 1
  return buildDeliveryContext(
    task.periodoId,
    entregaNumero,
    task.opcional,
    task.itemKey,
    task.assignedDueDay !== undefined ? task.assignedDueDay : undefined,
  )
}

export interface DeliveryGroupSummary {
  entregaNumero: EntregaNumero
  window: AcademicReportWindow
  tasks: DeliverableTask[]
  mandatoryTotal: number
  mandatoryCompleted: number
  optionalTotal: number
  optionalCompleted: number
  isComplete: boolean
  isLocked: boolean
  blockingEntrega?: EntregaNumero
  missingMandatoryTitles: string[]
}

/**
 * Calcula el estado secuencial de las 4 entregas del tutor (el 5to informe es exclusivo de coordinación):
 * - Solo los formatos obligatorios bloquean el avance (Anexo 15 es opcional y no bloquea).
 * - Si falta algún obligatorio en la entrega N, la entrega N+1 (y subsecuentes) permanecen bloqueadas.
 */
export function computeDeliveryGroups(
  allTutorTasks: DeliverableTask[],
  periodoId: number,
): DeliveryGroupSummary[] {
  const windows = resolveAcademicPeriodReports(periodoId, undefined, {
    includeCoordinatorOnly: false,
  })
  const groups: DeliveryGroupSummary[] = []
  let previousChainComplete = true
  let firstBlockingEntrega: EntregaNumero | undefined
  let firstMissingTitles: string[] = []

  for (const win of windows) {
    const entrega = win.entregaNumero
    const tasks = allTutorTasks
      .filter((t) => (t.entregaNumero ?? 1) === entrega)
      .sort((a, b) => (a.orderInDelivery ?? 99) - (b.orderInDelivery ?? 99))

    const mandatory = tasks.filter((t) => !t.opcional)
    const optional = tasks.filter((t) => Boolean(t.opcional))
    const mandatoryCompleted = mandatory.filter((t) => isTaskSubmitted(t)).length
    const optionalCompleted = optional.filter((t) => isTaskSubmitted(t)).length
    const missingInThis = mandatory.filter((t) => !isTaskSubmitted(t)).map((t) => t.title)

    const isComplete = mandatory.length > 0 && mandatoryCompleted >= mandatory.length
    const isLocked = entrega === 1 ? false : !previousChainComplete

    groups.push({
      entregaNumero: entrega,
      window: win,
      tasks,
      mandatoryTotal: mandatory.length,
      mandatoryCompleted,
      optionalTotal: optional.length,
      optionalCompleted,
      isComplete,
      isLocked,
      blockingEntrega: isLocked ? firstBlockingEntrega : undefined,
      missingMandatoryTitles: isLocked ? firstMissingTitles : [],
    })

    if (previousChainComplete && !isComplete) {
      previousChainComplete = false
      firstBlockingEntrega = entrega
      firstMissingTitles = missingInThis
    }
  }

  return groups
}

export function getTaskLockState(
  task: DeliverableTask,
  allTutorTasks: DeliverableTask[],
): { locked: boolean; reason: string; blockingEntrega?: EntregaNumero } {
  const entrega: EntregaNumero = task.entregaNumero ?? 1
  if (entrega === 1) return { locked: false, reason: '' }

  const groups = computeDeliveryGroups(allTutorTasks, task.periodoId)
  const group = groups.find((g) => g.entregaNumero === entrega)
  if (!group || !group.isLocked) {
    return { locked: false, reason: '' }
  }

  const prevLabel = group.blockingEntrega
    ? `la Entrega ${group.blockingEntrega}`
    : `la Entrega ${entrega - 1}`
  const pendingList =
    group.missingMandatoryTitles.length > 0
      ? ` Pendientes: ${group.missingMandatoryTitles.join(', ')}.`
      : ''
  return {
    locked: true,
    blockingEntrega: group.blockingEntrega,
    reason: `Bloqueada hasta enviar todos los formatos obligatorios de ${prevLabel}.${pendingList} (El Anexo 15 es opcional y no bloquea el avance.)`,
  }
}

export function resolveBlueprintByItemKey(itemKey: string): DeliveryItemBlueprint | undefined {
  return ALL_SCHEDULE_BLUEPRINTS.find((b) => b.itemKey === itemKey)
}
