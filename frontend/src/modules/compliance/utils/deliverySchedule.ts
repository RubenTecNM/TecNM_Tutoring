import {
  getPeriodLabel,
  getReportWindowForEntrega,
  resolveAcademicPeriodReports,
  type AcademicReportWindow,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import type {
  DeliverableTask,
  DeliveryContextMetadata,
  FormatKey,
  FormatTabDefinition,
} from '../types/compliance'

export const ANEXO_15_OPTIONAL_NOTE =
  'Opcional: solo se proporciona a estudiantes cuando no conocen sus evaluaciones; su omisión no bloquea el cumplimiento de la entrega ni el avance al siguiente bimestre.'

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
  hasTabs: boolean
  tabs?: FormatTabDefinition[]
  defaultTabKey?: string
  requiresPhotoEvidence: boolean
}

export const DELIVERY_ITEM_BLUEPRINTS: DeliveryItemBlueprint[] = [
  // Primera entrega (Primer reporte)
  {
    entregaNumero: 1,
    orderInDelivery: 1,
    itemKey: 'PlanTrabajo',
    formatKey: 'PlanTrabajo',
    title: 'Plan de Trabajo',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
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
  },

  // Segunda entrega (Segundo reporte)
  {
    entregaNumero: 2,
    orderInDelivery: 1,
    itemKey: 'Anexo14',
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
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
  },

  // Tercera entrega (Tercer reporte)
  {
    entregaNumero: 3,
    orderInDelivery: 1,
    itemKey: 'Anexo14',
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    opcional: false,
    hasTabs: false,
    requiresPhotoEvidence: false,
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
  },

  // Cuarta entrega (Informe final)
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
  },
]

export function isTaskSubmitted(task: Pick<DeliverableTask, 'status'>): boolean {
  return task.status === 'OnTime' || task.status === 'Late'
}

export function buildDeliveryContext(
  periodoId: number,
  entregaNumero: EntregaNumero,
  opcional?: boolean,
): DeliveryContextMetadata {
  const win = getReportWindowForEntrega(periodoId, entregaNumero)
  return {
    entregaNumero,
    deliveryLabel: win.deliveryLabel,
    reportLabel: win.reportLabel,
    bimesterLabel: win.bimesterLabel,
    elaborationWindowLabel: win.elaborationWindowLabel,
    finalReportNote: win.finalReportNote,
    periodoId,
    periodLabel: getPeriodLabel(periodoId),
    opcional: Boolean(opcional),
    optionalNote: opcional ? ANEXO_15_OPTIONAL_NOTE : undefined,
  }
}

export function resolveTaskDeliveryContext(task: DeliverableTask): DeliveryContextMetadata {
  if (task.deliveryContext) return task.deliveryContext
  const entregaNumero: EntregaNumero = task.entregaNumero ?? 1
  return buildDeliveryContext(task.periodoId, entregaNumero, task.opcional)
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
 * Calcula el estado secuencial de las 4 entregas de un tutor:
 * - Solo los formatos obligatorios bloquean el avance (Anexo 15 es opcional y no bloquea).
 * - Si falta algún obligatorio en la entrega N, la entrega N+1 (y subsecuentes) permanecen bloqueadas.
 */
export function computeDeliveryGroups(
  allTutorTasks: DeliverableTask[],
  periodoId: number,
): DeliveryGroupSummary[] {
  const windows = resolveAcademicPeriodReports(periodoId)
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
  return DELIVERY_ITEM_BLUEPRINTS.find((b) => b.itemKey === itemKey)
}
