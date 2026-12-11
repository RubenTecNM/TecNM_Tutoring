<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import {
  academicMonthLabel,
  academicPeriodErrorMessage,
  getAcademicPeriods,
  reportMonthOptions,
  selectAcademicPeriod,
  type AcademicPeriod,
} from '../../../shared/api/academicPeriods'
import { useRouter } from 'vue-router'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiTable,
  UiText,
} from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { useUnsavedChangesGuard } from '../../../shared/composables/useUnsavedChangesGuard'
import { me } from '../../auth/api/authApi'
import { getCachedAuthUser } from '../../auth/composables/useAuthSession'
import type { UserResponse } from '../../auth/types/auth'
import { complianceApi, isPersistedTask, type AssignableFormatKey } from '../api/complianceApi'
import {
  ComplianceFiltersBar,
  ComplianceKpiCards,
  CoordinatorDeliverySchedulePanel,
  DeliverableStatusBadge,
} from '../components'
import type {
  ComplianceFilters,
  ComplianceSummaryTotals,
  DeliverableTask,
  DocenteComplianceSummary,
  FormatTaskAction,
  TutorDeliveryGroup,
} from '../types/compliance'
import DeliveryProgressPanel from '../components/DeliveryProgressPanel.vue'
import FormatCompliancePanel from '../components/FormatCompliancePanel.vue'
import ScheduledFormButton from '../components/ScheduledFormButton.vue'
import DeliverablePreviewPane from '../components/DeliverablePreviewPane.vue'
import FormatDocumentPreview from '../components/FormatDocumentPreview.vue'

interface SummaryRow extends DocenteComplianceSummary {
  id: string
  actions?: string
}

interface StructuredTabDraft {
  enrolledCount: string
  attendedCount: string
  attendanceRate: string
  incidenceSummary: string
  checklistConfirmed: boolean
  observations: string
}

const MAX_PHOTO_SIZE_BYTES = 5 * 1024 * 1024
const ALLOWED_PHOTO_MIMES = new Set(['image/jpeg', 'image/png', 'image/webp'])

const router = useRouter()
const currentUser = ref<UserResponse | null>(null)
const isAdmin = computed(() => currentUser.value?.role === 'Admin')

const isLoading = ref(true)
const errorMessage = ref('')
const successMessage = ref('')

// Filtros y paginación
const academicPeriods = ref<AcademicPeriod[]>([])
const filters = ref<ComplianceFilters>({
  periodoId: 0,
  entregaNumero: undefined,
  month: undefined,
  formatKey: undefined,
  status: undefined,
  search: undefined,
})
const hasSelectedPeriod = computed(() => filters.value.periodoId > 0)

const page = ref(1)
const limit = ref(10)
const totalItems = ref(0)
const totalPages = computed(() => Math.max(1, Math.ceil(totalItems.value / limit.value)))

// Datos paginados
const deliveryGroups = ref<TutorDeliveryGroup[]>([])
const tasks = computed(() => deliveryGroups.value.flatMap(group => group.tasks))
const docenteSummaries = ref<DocenteComplianceSummary[]>([])
const adminKpis = ref<ComplianceSummaryTotals>({
  totalDeliverables: 0,
  requiredTotal: 0,
  pending: 0,
  pendingRequired: 0,
  pendingOptional: 0,
  onTime: 0,
  late: 0,
  totalDelayDays: 0,
})

// Modal de formulario estructurado (Tutor)
const isFormModalOpen = ref(false)
const activeTask = ref<DeliverableTask | null>(null)
const activeTabKey = ref<string | undefined>(undefined)
const isLoadingForm = ref(false)
const isSavingForm = ref(false)
const isTabDirty = ref(false)
useUnsavedChangesGuard(computed(() => isFormModalOpen.value && isTabDirty.value))
const formError = ref('')
const pendingPhotos = ref<File[]>([])
const photoError = ref('')

const draft = ref<StructuredTabDraft>({
  enrolledCount: '0',
  attendedCount: '0',
  attendanceRate: '100',
  incidenceSummary: '',
  checklistConfirmed: false,
  observations: '',
})

// Modal de detalle por docente (Admin)
const isDocenteDetailModalOpen = ref(false)
const selectedDocenteSummary = ref<DocenteComplianceSummary | null>(null)
const docenteModalTasks = ref<DeliverableTask[]>([])
const isLoadingDocenteModal = ref(false)
const isAssigningDeliverable = ref(false)
const assignmentMonth = ref('')
const docenteDetailError = ref('')
const docenteDetailPeriod = ref(0)
const docenteDetailReport = ref('')
let docenteDetailVersion = 0
const docenteDetailPeriodLabel = computed(() =>
  academicPeriods.value.find(period => period.id === docenteDetailPeriod.value)?.label,
)
const docenteDetailOptions = computed(() => {
  const reports = new Map(docenteModalTasks.value.flatMap(task =>
    task.deliveryReport ? [[task.deliveryReport.number, task.deliveryReport] as const] : [],
  ))
  const options = [
    { value: '', label: 'Todos los informes' },
    ...[...reports.values()].sort((a, b) => a.number - b.number).map(report => ({
      value: String(report.number),
      label: `Informe ${report.number} · ${academicMonthLabel(report.month)}`,
    })),
  ]
  if (docenteModalTasks.value.some(task => !task.deliveryReport))
    options.push({ value: 'unscheduled', label: 'Fuera del calendario' })
  return options
})
const docenteDetailRows = computed(() => docenteModalTasks.value
  .filter(task => !docenteDetailReport.value
    || docenteDetailReport.value === String(task.deliveryReport?.number ?? 'unscheduled'))
  .map(task => ({ ...task, actions: '' }))
  .sort((a, b) => (a.deliveryReport?.number ?? 5) - (b.deliveryReport?.number ?? 5)),
)
const assignableFormats: { key: AssignableFormatKey; label: string }[] = [
  { key: 'PlanTrabajo', label: 'Plan de Trabajo' },
  { key: 'DiagnosticoInicial', label: 'Diagnóstico Inicial' },
  { key: 'SeguimientoMensual', label: 'Seguimiento Mensual' },
  { key: 'SeguimientoFinal', label: 'Seguimiento Final' },
  { key: 'Anexo14', label: 'Anexo 14' },
  { key: 'Anexo15', label: 'Anexo 15' },
  { key: 'Anexo19AMensual', label: 'Anexo 19A' },
]
const monthlyFormats = new Set<AssignableFormatKey>(['SeguimientoMensual', 'Anexo14', 'Anexo15', 'Anexo19AMensual'])
const availableAssignments = computed(() => assignableFormats.filter(({ key }) =>
  !docenteModalTasks.value.some((task) => task.formatKey === key && isPersistedTask(task.id)
    && (!monthlyFormats.has(key) || task.reportingMonth === Number(assignmentMonth.value))),
))

function canOpenPersistedForm(task: DeliverableTask): boolean {
  return isPersistedTask(task.id) && assignableFormats.some(({ key }) => key === task.formatKey)
}

// Modal de vista previa y exportación desde plantilla
const isPreviewModalOpen = ref(false)
const isLoadingFormatAction = ref(false)
const formatRefreshVersion = ref(0)
const returnToDocenteDetail = ref(false)
const previewTask = ref<DeliverableTask | null>(null)
const previewTabKey = ref<string | undefined>(undefined)
const previewPeriodLabel = computed(() =>
  academicPeriods.value.find(period => period.id === previewTask.value?.periodoId)?.label,
)
const previewTabOptions = computed(() => [
  { value: '', label: 'Libro completo' },
  ...(previewTask.value?.tabs ?? []).map((tab) => ({ value: tab.tabKey, label: tab.label })),
])
const isPreviewing = ref(false)
const isExporting = ref(false)
const previewError = ref('')
const exportWarning = ref('')

const adminColumns: { key: keyof SummaryRow & string; label: string }[] = [
  { key: 'docenteClave', label: 'Clave' },
  { key: 'docenteName', label: 'Docente Tutor' },
  { key: 'requiredTotal', label: 'Total req.' },
  { key: 'onTime', label: 'En Tiempo' },
  { key: 'late', label: 'Con Retraso' },
  { key: 'pendingRequired', label: 'Pendientes obligatorios' },
  { key: 'totalDelayDays', label: 'Días de retraso' },
  { key: 'actions', label: 'Acciones' },
]

const assignmentMonthOptions = computed(() => [
  { value: '', label: 'Selecciona un mes' },
  ...reportMonthOptions(academicPeriods.value.find(period => period.id === docenteDetailPeriod.value)),
])

const prefilledLabels: Record<string, string> = {
  periodo: 'Periodo escolar',
  docente_clave: 'Clave docente',
  docente_nombre: 'Docente tutor',
  periodo_id: 'Periodo',
  plantel: 'Plantel',
  carrera: 'Carrera',
  semestre: 'Semestre',
  grupo: 'Grupo',
  turno: 'Turno',
}

const tableSummaryRows = computed<SummaryRow[]>(() =>
  [...docenteSummaries.value]
    .sort((a, b) =>
      a.docenteName.localeCompare(b.docenteName, 'es', { sensitivity: 'base' })
      || a.docenteClave.localeCompare(b.docenteClave, 'es', { sensitivity: 'base' }),
    )
    .map((s) => {
      const pendingOpt = s.pendingOptional ?? Math.max(0, s.pending - s.pendingRequired)
      return {
        ...s,
        pendingOptional: pendingOpt,
        requiredTotal: s.requiredTotal ?? Math.max(0, s.totalDeliverables - pendingOpt),
        id: s.docenteClave,
        actions: '',
      }
    }),
)

const adminOptionalPending = computed(
  () => adminKpis.value.pendingOptional ?? Math.max(0, adminKpis.value.pending - adminKpis.value.pendingRequired),
)
const adminRequiredTotal = computed(
  () => adminKpis.value.requiredTotal ?? Math.max(0, adminKpis.value.totalDeliverables - adminOptionalPending.value),
)

const docenteKpis = computed(() => {
  const onTime = tasks.value.filter((d) => d.status === 'OnTime').length
  const late = tasks.value.filter((d) => d.status === 'Late').length
  const pendingAll = tasks.value.filter((d) => d.status === 'Pending')
  const pendingRequired = pendingAll.filter(
    (d) => d.formatKey !== 'Anexo15' && !d.deliveryReport?.optional,
  ).length
  const pendingOptional = pendingAll.length - pendingRequired
  const requiredTotal = onTime + late + pendingRequired
  const delayDays = tasks.value.reduce((acc, curr) => acc + (curr.delayDays || 0), 0)
  return { onTime, late, pendingRequired, pendingOptional, requiredTotal, delayDays }
})

const activeTabMeta = computed(() => {
  if (!activeTask.value?.hasTabs || !activeTask.value.tabs) return undefined
  return activeTask.value.tabs.find((t) => t.tabKey === activeTabKey.value)
})

const requiresPhotoForActiveView = computed(() => {
  if (!activeTask.value) return false
  if (activeTabMeta.value?.requiresPhotoEvidence !== undefined) {
    return activeTabMeta.value.requiresPhotoEvidence
  }
  return activeTask.value.requiresPhotoEvidence
})

const prefilledEntries = computed(() => {
  const source = activeTask.value?.prefilledData ?? {}
  return Object.entries(source).map(([key, value]) => ({
    key,
    label: prefilledLabels[key] ?? key,
    value: value === null || value === undefined ? '—' : String(value),
  }))
})

function readSectionPayload(task: DeliverableTask, tabKey?: string): Record<string, unknown> {
  if (task.hasTabs && tabKey) {
    const tabsMap = (task.formPayload.tabs as Record<string, Record<string, unknown>> | undefined) ?? {}
    return tabsMap[tabKey] ?? {}
  }
  return task.formPayload ?? {}
}

function hydrateDraftFromTask(task: DeliverableTask, tabKey?: string): void {
  const section = readSectionPayload(task, tabKey)
  draft.value = {
    enrolledCount: String(section.enrolledCount ?? 0),
    attendedCount: String(section.attendedCount ?? 0),
    attendanceRate: String(section.attendanceRate ?? 100),
    incidenceSummary: String(section.incidenceSummary ?? ''),
    checklistConfirmed: Boolean(section.checklistConfirmed ?? false),
    observations: String(section.observations ?? ''),
  }
  pendingPhotos.value = []
  photoError.value = ''
  formError.value = ''
  isTabDirty.value = false
}

function markDirty(): void {
  isTabDirty.value = true
}

function validateDraft(): string | null {
  const enrolled = Number(draft.value.enrolledCount)
  const attended = Number(draft.value.attendedCount)
  const rate = Number(draft.value.attendanceRate)

  if (!Number.isInteger(enrolled) || enrolled < 0) {
    return 'El total de alumnos debe ser un número entero mayor o igual a 0.'
  }
  if (!Number.isInteger(attended) || attended < 0) {
    return 'Los alumnos atendidos deben ser un número entero mayor o igual a 0.'
  }
  if (enrolled > 0 && attended > enrolled) {
    return 'Los alumnos atendidos no pueden superar el total inscrito.'
  }
  if (Number.isNaN(rate) || rate < 0 || rate > 100) {
    return 'El porcentaje / índice debe encontrarse entre 0 y 100.'
  }
  return null
}

function getMissingFieldsWarning(task: DeliverableTask, tabKey?: string): string {
  const section = readSectionPayload(task, tabKey)
  const obs = String(section.observations ?? '').trim()
  const confirmed = Boolean(section.checklistConfirmed)
  if (!obs && !confirmed && task.status === 'Pending') {
    return 'Advertencia: la tarea aún tiene campos pendientes de captura antes de su entrega oficial.'
  }
  return ''
}

let loadVersion = 0

async function loadData(): Promise<void> {
  if (!filters.value.periodoId) return

  const version = ++loadVersion
  isLoading.value = true
  errorMessage.value = ''

  try {
    if (!currentUser.value) {
      const user = await me()
      if (version !== loadVersion) return
      currentUser.value = user
    }

    if (isAdmin.value) {
      const res = await complianceApi.getDocenteSummaries(filters.value, page.value, limit.value)
      if (version !== loadVersion) return
      docenteSummaries.value = res.data
      adminKpis.value = res.summary
      totalItems.value = res.total
    } else {
      const groups = await complianceApi.getTutorDeliveryGroups(filters.value)
      if (version !== loadVersion) return
      deliveryGroups.value = groups
    }
  } catch (error) {
    if (version !== loadVersion) return
    deliveryGroups.value = []
    docenteSummaries.value = []
    totalItems.value = 0
    errorMessage.value = normalizeApiError(error).message
  } finally {
    if (version === loadVersion) isLoading.value = false
  }
}

watch(
  filters,
  () => {
    page.value = 1
    void loadData()
  },
  { deep: true },
)

function goToPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > totalPages.value || nextPage === page.value) return
  page.value = nextPage
  void loadData()
}

watch(isPreviewModalOpen, (open) => {
  if (!open) returnToDocenteDetail.value = false
})

watch(isDocenteDetailModalOpen, (open) => {
  if (open) return
  docenteDetailVersion++
  selectedDocenteSummary.value = null
  docenteModalTasks.value = []
})

// Apertura y guardado de formulario estructurado (Tutor)
const taskFormRoutes: Record<AssignableFormatKey, string> = {
  PlanTrabajo: 'compliance-plan-trabajo',
  DiagnosticoInicial: 'compliance-diagnostico-inicial',
  Anexo14: 'compliance-anexo-14',
  Anexo15: 'compliance-anexo-15',
  Anexo19AMensual: 'compliance-anexo-19a',
  SeguimientoMensual: 'compliance-seguimiento-mensual',
  SeguimientoFinal: 'compliance-seguimiento-final',
}

let isOpeningForm = false

async function openTaskForm(task: DeliverableTask, tabKey?: string): Promise<void> {
  const name = taskFormRoutes[task.formatKey as AssignableFormatKey]
  if (name) {
    if (isOpeningForm) return
    const target = {
      name,
      params: { deliverableId: task.id },
      query: tabKey ? { tabKey } : undefined,
    }
    let assetLoadFailed = false
    const onPreloadError = () => { assetLoadFailed = true }
    isOpeningForm = true
    errorMessage.value = ''
    docenteDetailError.value = ''
    window.addEventListener('vite:preloadError', onPreloadError)
    try {
      await router.push(target)
    } catch {
      if (assetLoadFailed && !(isFormModalOpen.value && isTabDirty.value)) {
        window.location.assign(router.resolve(target).href)
        return
      }

      const message = assetLoadFailed
        ? 'Guarda los cambios antes de recargar la página y volver a abrir el formulario.'
        : 'No se pudo abrir el formulario. Intenta nuevamente.'
      if (isDocenteDetailModalOpen.value) docenteDetailError.value = message
      else errorMessage.value = message
    } finally {
      window.removeEventListener('vite:preloadError', onPreloadError)
      isOpeningForm = false
    }
    return
  }

  isFormModalOpen.value = true
  isLoadingForm.value = true
  formError.value = ''

  try {
    const initialTab = task.hasTabs ? (task.activeTabKey ?? task.tabs?.[0]?.tabKey) : undefined
    const loaded = await complianceApi.getDeliverableForm(task.id, initialTab)
    activeTask.value = loaded
    activeTabKey.value = loaded.hasTabs
      ? (loaded.activeTabKey ?? loaded.tabs?.[0]?.tabKey)
      : undefined
    hydrateDraftFromTask(loaded, activeTabKey.value)
  } catch (error) {
    formError.value = normalizeApiError(error).message
  } finally {
    isLoadingForm.value = false
  }
}

function handleSwitchTab(nextTabKey: string): void {
  if (!activeTask.value || nextTabKey === activeTabKey.value || isSavingForm.value) return
  if (isTabDirty.value) {
    const proceed = window.confirm(
      'Hay cambios sin guardar en la pestaña actual. ¿Deseas descartarlos y cambiar de pestaña?',
    )
    if (!proceed) return
  }
  activeTabKey.value = nextTabKey
  hydrateDraftFromTask(activeTask.value, nextTabKey)
}

function handleCloseFormModal(): void {
  if (isSavingForm.value) return
  if (isTabDirty.value) {
    const proceed = window.confirm('Hay cambios sin guardar. ¿Deseas cerrar sin guardar?')
    if (!proceed) return
  }
  isFormModalOpen.value = false
  activeTask.value = null
  activeTabKey.value = undefined
  isTabDirty.value = false
  pendingPhotos.value = []
}

function handlePhotoSelection(event: Event): void {
  const input = event.target as HTMLInputElement
  if (!input.files || input.files.length === 0) return

  const validFiles: File[] = []
  photoError.value = ''

  for (const file of Array.from(input.files)) {
    if (!ALLOWED_PHOTO_MIMES.has(file.type)) {
      photoError.value = 'Formato de evidencia no permitido. Usa únicamente JPG, PNG o WEBP (415).'
      continue
    }
    if (file.size > MAX_PHOTO_SIZE_BYTES) {
      photoError.value = `La imagen "${file.name}" supera el máximo de 5 MB (413).`
      continue
    }
    validFiles.push(file)
  }

  if (validFiles.length > 0) {
    pendingPhotos.value = [...pendingPhotos.value, ...validFiles].slice(0, 5)
    isTabDirty.value = true
  }
  input.value = ''
}

function removePendingPhoto(index: number): void {
  pendingPhotos.value.splice(index, 1)
  isTabDirty.value = true
}

async function handleSaveForm(submit: boolean): Promise<void> {
  if (!activeTask.value || isSavingForm.value || activeTask.value.blockingReport) return

  const validationError = validateDraft()
  if (validationError) {
    formError.value = validationError
    return
  }

  if (submit && !draft.value.checklistConfirmed) {
    formError.value = 'Confirma la verificación de datos antes de enviar la entrega.'
    return
  }

  isSavingForm.value = true
  formError.value = ''

  try {
    const payloadData: Record<string, unknown> = {
      enrolledCount: Number(draft.value.enrolledCount),
      attendedCount: Number(draft.value.attendedCount),
      attendanceRate: Number(draft.value.attendanceRate),
      incidenceSummary: draft.value.incidenceSummary.trim(),
      checklistConfirmed: draft.value.checklistConfirmed,
      observations: draft.value.observations.trim(),
    }

    const updated = await complianceApi.saveDeliverableForm(activeTask.value.id, {
      tabKey: activeTask.value.hasTabs ? activeTabKey.value : undefined,
      formPayload: payloadData,
      photoEvidenceFiles: requiresPhotoForActiveView.value ? pendingPhotos.value : undefined,
      submit,
    })

    activeTask.value = updated
    pendingPhotos.value = []
    isTabDirty.value = false
    successMessage.value = submit
      ? `Entrega registrada correctamente para "${updated.title}".`
      : `Avance guardado en "${activeTabMeta.value?.label ?? updated.title}".`

    await loadData()
    if (submit) {
      isFormModalOpen.value = false
    }
  } catch (error) {
    formError.value = normalizeApiError(error).message
  } finally {
    isSavingForm.value = false
  }
}

// Vista previa en navegador y exportación desde plantilla
async function openPreviewModal(
  task: DeliverableTask, tabKey?: string, source?: 'teacher' | 'format',
): Promise<void> {
  if (isPreviewing.value) return

  previewTask.value = task
  previewTabKey.value = tabKey
  returnToDocenteDetail.value = source === 'teacher'
  previewError.value = ''
  exportWarning.value = ''
  isPreviewModalOpen.value = true

  isPreviewing.value = true
  try {
    const loaded = source === 'format' || !isPersistedTask(task.id)
      ? task
      : await complianceApi.getDeliverableForm(task.id)
    previewTask.value = loaded
    exportWarning.value = getMissingFieldsWarning(loaded, previewTabKey.value)
  } catch (error) {
    previewTask.value = null
    previewError.value = normalizeApiError(error).message
  } finally {
    isPreviewing.value = false
  }
}

function changePreviewTab(value: string): void {
  if (!previewTask.value || isPreviewing.value) return

  previewTabKey.value = value || undefined
  exportWarning.value = getMissingFieldsWarning(previewTask.value, previewTabKey.value)
}

async function handleExportTemplate(task: DeliverableTask, tabKey?: string, source?: 'teacher'): Promise<void> {
  if (isExporting.value) return

  isExporting.value = true
  errorMessage.value = ''
  previewError.value = ''
  if (source === 'teacher') docenteDetailError.value = ''

  try {
    const capture = source === 'teacher' ? await complianceApi.getDeliverableForm(task.id) : task
    const warning = getMissingFieldsWarning(capture, tabKey)
    if (warning && !window.confirm(`${warning}\n\n¿Deseas continuar con la exportación desde plantilla?`)) return

    const periodLabel = academicPeriods.value.find((period) => period.id === capture.periodoId)?.label
    await complianceApi.downloadDeliverableTemplate(capture, tabKey, periodLabel)
    successMessage.value = `Plantilla exportada correctamente (${task.title}).`
  } catch (error) {
    const normalized = normalizeApiError(error)
    const msg =
      normalized.status === 404 || normalized.status === 0
        ? 'El servicio de exportación de plantillas en backend aún no está activo.'
        : normalized.message
    if (isPreviewModalOpen.value) {
      previewError.value = msg
    } else if (source === 'teacher' && selectedDocenteSummary.value?.docenteClave === task.docenteClave) {
      docenteDetailError.value = msg
    } else {
      errorMessage.value = msg
    }
  } finally {
    isExporting.value = false
  }
}

// Modal de detalle por docente (Admin)
async function handleFormatTaskAction(action: FormatTaskAction, taskId: string, tabKey?: string): Promise<void> {
  if (isLoadingFormatAction.value) return
  isLoadingFormatAction.value = true
  errorMessage.value = ''
  try {
    const task = await complianceApi.getDeliverableForm(taskId)
    if (action === 'open') await openTaskForm(task, tabKey)
    if (action === 'preview') await openPreviewModal(task, tabKey, 'format')
    if (action === 'export') await handleExportTemplate(task, tabKey)
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoadingFormatAction.value = false
  }
}

async function openDocenteDetail(summary: DocenteComplianceSummary): Promise<void> {
  selectedDocenteSummary.value = summary
  docenteDetailPeriod.value = filters.value.periodoId
  docenteDetailReport.value = filters.value.entregaNumero?.toString() ?? ''
  assignmentMonth.value = filters.value.month ? String(filters.value.month) : ''
  docenteDetailError.value = ''
  docenteModalTasks.value = []
  isDocenteDetailModalOpen.value = true
  await loadDocenteDetail(summary.docenteClave)
}

async function loadDocenteDetail(teacherKey: string): Promise<void> {
  const version = ++docenteDetailVersion
  isLoadingDocenteModal.value = true

  try {
    const res = await complianceApi.getDeliverables(
      teacherKey,
      docenteDetailPeriod.value,
      1,
      100,
    )
    if (version !== docenteDetailVersion) return
    docenteModalTasks.value = res.data
    if (!docenteDetailOptions.value.some(option => option.value === docenteDetailReport.value))
      docenteDetailReport.value = ''
  } catch (error) {
    if (version === docenteDetailVersion) docenteDetailError.value = normalizeApiError(error).message
  } finally {
    if (version === docenteDetailVersion) isLoadingDocenteModal.value = false
  }
}

async function handleAssignDeliverable(formatKey: AssignableFormatKey): Promise<void> {
  const teacher = selectedDocenteSummary.value
  if (!teacher || !assignmentMonth.value || isAssigningDeliverable.value) return

  isAssigningDeliverable.value = true
  docenteDetailError.value = ''
  try {
    await complianceApi.assignDeliverable(
      formatKey, teacher.docenteClave, docenteDetailPeriod.value, Number(assignmentMonth.value),
    )
    formatRefreshVersion.value++
    const reloadDetail = isDocenteDetailModalOpen.value && selectedDocenteSummary.value === teacher
      ? loadDocenteDetail(teacher.docenteClave)
      : undefined
    await Promise.all([reloadDetail, loadData()])
  } catch (error) {
    docenteDetailError.value = normalizeApiError(error).message
  } finally {
    isAssigningDeliverable.value = false
  }
}

function handleScheduleSaved(): void {
  formatRefreshVersion.value++
  void loadData()
}

onMounted(async () => {
  try {
    const [user, periods] = await Promise.all([
      getCachedAuthUser() ? Promise.resolve(getCachedAuthUser()!) : me(),
      getAcademicPeriods(),
    ])
    currentUser.value = user
    academicPeriods.value = periods
    filters.value.periodoId = selectAcademicPeriod(periods).id
  } catch (error) {
    errorMessage.value = academicPeriodErrorMessage(error)
    isLoading.value = false
  }
})
</script>

<template>
  <UiBasePage
    fluid
    :title="isAdmin ? 'Supervisión de Cumplimiento Institucional' : 'Mis Tareas y Formatos de Tutoría'"
    :description="
      isAdmin
        ? 'Lista general de los 54 docentes tutores, revisión de tareas estructuradas y seguimiento de entregas.'
        : 'Captura estructurada de los 7 formatos institucionales pre-rellenados desde BD, con vista previa y exportación.'
    "
  >
    <UiAlert
      v-if="successMessage"
      tone="success"
      title="Operación exitosa"
      dismissible
      @dismiss="successMessage = ''"
    >
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="errorMessage" tone="danger" title="Aviso">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <!-- Bloque 1: Filtros -->
    <div class="compliance-block">
      <ComplianceFiltersBar v-model="filters" :available-periodos="academicPeriods" :show-teacher-search="isAdmin" :show-report-filter="currentUser?.role === 'User'" />
    </div>

    <CoordinatorDeliverySchedulePanel
      v-if="currentUser && hasSelectedPeriod"
      :key="filters.periodoId"
      class="compliance-block"
      :periodo-id="filters.periodoId"
      :can-edit="isAdmin"
      @saved="handleScheduleSaved"
    />

    <!-- Bloque 2: Tarjetas KPI -->
    <div class="compliance-block">
      <ComplianceKpiCards
        v-if="isAdmin"
        :on-time-count="adminKpis.onTime"
        :late-count="adminKpis.late"
        :pending-count="adminKpis.pendingRequired"
        :optional-pending-count="adminOptionalPending"
        :total-count="adminRequiredTotal"
        :total-delay-days="adminKpis.totalDelayDays"
        required-only
      />
      <ComplianceKpiCards
        v-else
        :on-time-count="docenteKpis.onTime"
        :late-count="docenteKpis.late"
        :pending-count="docenteKpis.pendingRequired"
        :optional-pending-count="docenteKpis.pendingOptional"
        :total-count="docenteKpis.requiredTotal"
        :total-delay-days="docenteKpis.delayDays"
        required-only
      />
    </div>

    <FormatCompliancePanel
      v-if="isAdmin && hasSelectedPeriod"
      :key="filters.periodoId"
      :periodo-id="filters.periodoId"
      :busy="isLoadingFormatAction"
      :refresh-version="formatRefreshVersion"
      class="compliance-block"
      @task-action="handleFormatTaskAction"
    />

    <DeliveryProgressPanel
      v-if="currentUser && !isAdmin && hasSelectedPeriod"
      class="compliance-block"
      :groups="deliveryGroups"
      :loading="isLoading"
      :busy-preview="isPreviewing"
      :busy-export="isExporting"
      @open="openTaskForm"
      @preview="openPreviewModal"
      @export="handleExportTemplate"
    />

    <!-- Bloque 3B: Vista Coordinador / Admin -->
    <div v-if="isAdmin" class="compliance-block">
      <UiCard
        title="Lista de Docentes Tutores"
        description="Seguimiento consolidado de entregas estructuradas y días de retraso"
        :aria-busy="isLoading"
      >
        <UiAlert v-if="isLoading" tone="info" title="Cargando lista de docentes..." />
        <UiTable
          v-else
          label="Lista consolidada de tutores"
          :columns="adminColumns"
          :rows="tableSummaryRows"
        >
          <template #cell-docenteClave="{ row }">
            <code class="docente-clave">{{ row.docenteClave }}</code>
          </template>

          <template #cell-docenteName="{ row }">
            <span class="docente-name">{{ row.docenteName }}</span>
          </template>

          <template #cell-onTime="{ row }">
            <span class="text-ontime">{{ row.onTime }}</span>
          </template>

          <template #cell-late="{ row }">
            <span :class="{ 'text-late': row.late > 0 }">{{ row.late }}</span>
          </template>

          <template #cell-pendingRequired="{ row }">
            <span :class="{ 'text-pending': row.pendingRequired > 0 }">{{ row.pendingRequired }}</span>
            <small v-if="(row.pendingOptional ?? 0) > 0" class="optional-pending-inline">
              (+{{ row.pendingOptional }} opc.)
            </small>
          </template>

          <template #cell-totalDelayDays="{ row }">
            <span :class="['retraso-counter', { 'retraso-alert': row.totalDelayDays > 0 }]">
              {{ row.totalDelayDays > 0 ? `${row.totalDelayDays} días` : 'Sin retraso' }}
            </span>
          </template>

          <template #cell-actions="{ row }">
            <UiButton variant="secondary" class="btn-sm" @click="openDocenteDetail(row)">
              Ver detalle
            </UiButton>
          </template>
        </UiTable>

        <div v-if="!isLoading && totalItems > 0" class="pagination-bar">
          <span class="pagination-info">
            Página {{ page }} de {{ totalPages }} ({{ totalItems }} docentes)
          </span>
          <div class="pagination-actions">
            <UiButton variant="secondary" class="btn-sm" :disabled="page <= 1" @click="goToPage(page - 1)">
              Anterior
            </UiButton>
            <UiButton variant="secondary" class="btn-sm" :disabled="page >= totalPages" @click="goToPage(page + 1)">
              Siguiente
            </UiButton>
          </div>
        </div>
      </UiCard>
    </div>

    <!-- DIÁLOGO: FORMULARIO ESTRUCTURADO (VENTANA ÚNICA O PESTAÑAS) -->
    <UiDialog
      v-model="isFormModalOpen"
      :title="activeTask ? activeTask.title : 'Captura de Formato'"
      class="task-form-dialog"
    >
      <div class="dialog-body">
        <UiAlert v-if="isLoadingForm" tone="info" title="Cargando datos pre-rellenados..." />

        <template v-else-if="activeTask">
          <UiAlert v-if="activeTask.blockingReport" tone="warning" title="Informe bloqueado">
            <UiText>Completa el informe {{ activeTask.blockingReport.number }} antes de continuar.</UiText>
          </UiAlert>
          <UiAlert v-if="formError" tone="danger" title="Error de validación">
            <UiText>{{ formError }}</UiText>
          </UiAlert>

          <!-- Datos maestros pre-rellenados desde BD (solo lectura) -->
          <div class="prefilled-panel">
            <span class="panel-heading">Datos maestros pre-rellenados (PostgreSQL)</span>
            <div class="prefilled-grid">
              <div v-for="entry in prefilledEntries" :key="entry.key" class="prefilled-item">
                <span class="field-label">{{ entry.label }}</span>
                <strong>{{ entry.value }}</strong>
              </div>
            </div>
          </div>

          <!-- Pestañas independientes para libros multi-hoja (.xlsx) -->
          <div
            v-if="activeTask.hasTabs && activeTask.tabs?.length"
            class="sheet-tabs"
            role="tablist"
            aria-label="Pestañas del libro oficial"
          >
            <button
              v-for="tab in activeTask.tabs"
              :key="tab.tabKey"
              type="button"
              role="tab"
              class="sheet-tab-btn"
              :class="{ active: tab.tabKey === activeTabKey }"
              :aria-selected="tab.tabKey === activeTabKey"
              @click="handleSwitchTab(tab.tabKey)"
            >
              {{ tab.label }}
            </button>
          </div>

          <!-- Campos estructurados de captura -->
          <div class="structured-fields">
            <div class="numeric-grid">
              <UiField
                v-model="draft.enrolledCount"
                label="Alumnos inscritos (entero >= 0)"
                type="number"
                min="0"
                @update:model-value="markDirty"
              />
              <UiField
                v-model="draft.attendedCount"
                label="Alumnos atendidos (entero >= 0)"
                type="number"
                min="0"
                @update:model-value="markDirty"
              />
              <UiField
                v-model="draft.attendanceRate"
                label="Índice / porcentaje (0 - 100%)"
                type="number"
                min="0"
                max="100"
                @update:model-value="markDirty"
              />
            </div>

            <UiField
              v-model="draft.incidenceSummary"
              label="Incidencias / seguimiento académico"
              placeholder="Ej. Canalizaciones, materias en riesgo o sesiones realizadas"
              @update:model-value="markDirty"
            />

            <div class="form-field-textarea">
              <label for="task-observations" class="textarea-label">Observaciones del tutor</label>
              <textarea
                id="task-observations"
                v-model="draft.observations"
                rows="3"
                class="custom-textarea"
                placeholder="Registra observaciones y acuerdos de la sesión o pestaña activa..."
                @input="markDirty"
              />
            </div>

            <label class="checklist-row">
              <input
                v-model="draft.checklistConfirmed"
                type="checkbox"
                @change="markDirty"
              />
              <span>Confirmo que los datos capturados en esta sección corresponden a mi grupo asignado.</span>
            </label>
          </div>

          <!-- Evidencia fotográfica condicional -->
          <div v-if="requiresPhotoForActiveView" class="photo-evidence-section">
            <span class="panel-heading">Evidencias fotográficas (requeridas para este formato)</span>
            <UiAlert v-if="photoError" tone="danger" title="Error en imagen">
              <UiText>{{ photoError }}</UiText>
            </UiAlert>
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              multiple
              @change="handlePhotoSelection"
            />
            <span class="upload-hint">JPG, PNG o WEBP · Máx. 5 MB por archivo (hasta 5 imágenes).</span>

            <div v-if="pendingPhotos.length > 0" class="photo-list">
              <div v-for="(file, idx) in pendingPhotos" :key="`${file.name}-${idx}`" class="photo-pill">
                <span>{{ file.name }} ({{ (file.size / 1024).toFixed(0) }} KB)</span>
                <button type="button" class="remove-photo-btn" @click="removePendingPhoto(idx)">
                  Quitar
                </button>
              </div>
            </div>

            <div v-if="activeTask.photoEvidenceUrls?.length" class="photo-thumbs">
              <img
                v-for="(url, idx) in activeTask.photoEvidenceUrls"
                :key="`${url}-${idx}`"
                :src="url"
                alt="Evidencia fotográfica adjunta"
                class="photo-thumb"
              />
            </div>
          </div>

          <div class="dialog-actions">
            <UiButton variant="secondary" :disabled="isSavingForm" @click="handleCloseFormModal">
              Cerrar
            </UiButton>
            <UiButton
              variant="secondary"
              :disabled="isSavingForm || isPreviewing"
              @click="openPreviewModal(activeTask, activeTabKey)"
            >
              Vista previa
            </UiButton>
            <UiButton
              variant="secondary"
              :loading="isSavingForm"
              :disabled="Boolean(activeTask.blockingReport)"
              @click="handleSaveForm(false)"
            >
              Guardar borrador
            </UiButton>
            <UiButton
              variant="primary"
              :loading="isSavingForm"
              :disabled="Boolean(activeTask.blockingReport)"
              @click="handleSaveForm(true)"
            >
              Guardar y entregar
            </UiButton>
          </div>
        </template>
      </div>
    </UiDialog>

    <UiDialog
      v-model="isPreviewModalOpen"
      :title="previewTask ? `Vista previa: ${previewTask.title}` : 'Vista previa de plantilla'"
      class="compliance-preview-dialog"
    >
      <div class="dialog-body">
        <UiAlert v-if="previewError" tone="danger" title="Aviso de vista previa">
          <UiText>{{ previewError }}</UiText>
        </UiAlert>
        <UiAlert v-if="isPreviewing" tone="info" title="Cargando captura guardada…" />
        <template v-else-if="previewTask">
          <UiField
            v-if="previewTask.hasTabs && previewTask.tabs?.length"
            :model-value="previewTabKey ?? ''"
            label="Hoja para vista previa"
            as="select"
            :options="previewTabOptions"
            @update:model-value="changePreviewTab"
          />
          <DeliverablePreviewPane :task="previewTask" :tab-key="previewTabKey">
            <template v-if="!previewTask.hasTabs" #default>
              <FormatDocumentPreview :task="previewTask" :period-label="previewPeriodLabel" />
            </template>
            <template #actions>
              <UiButton
                variant="primary"
                :loading="isExporting"
                :disabled="!isPersistedTask(previewTask.id)"
                @click="handleExportTemplate(previewTask, previewTabKey)"
              >
                Exportar archivo
              </UiButton>
            </template>
          </DeliverablePreviewPane>
          <p v-if="exportWarning" class="preview-note">{{ exportWarning }}</p>
        </template>

        <div class="dialog-actions">
          <UiButton variant="secondary" @click="isPreviewModalOpen = false">
            {{ returnToDocenteDetail ? 'Volver a detalles' : 'Cerrar' }}
          </UiButton>
        </div>
      </div>
    </UiDialog>

    <!-- DIÁLOGO: DETALLE POR DOCENTE (ADMIN) -->
    <UiDialog
      v-model="isDocenteDetailModalOpen"
      :title="selectedDocenteSummary ? `Detalle: ${selectedDocenteSummary.docenteName}` : 'Detalle del Docente'"
      class="detail-dialog"
    >
      <div v-if="selectedDocenteSummary" class="dialog-body">
        <div class="dialog-summary-bar">
          <div><strong>Clave:</strong> {{ selectedDocenteSummary.docenteClave }}</div>
          <div v-if="docenteDetailPeriodLabel"><strong>Periodo:</strong> {{ docenteDetailPeriodLabel }}</div>
          <div><strong>Pendientes obligatorios:</strong> {{ selectedDocenteSummary.pendingRequired }}</div>
          <div v-if="(selectedDocenteSummary.pendingOptional ?? (selectedDocenteSummary.pending - selectedDocenteSummary.pendingRequired)) > 0">
            <strong>Pendientes opcionales:</strong>
            {{ selectedDocenteSummary.pendingOptional ?? (selectedDocenteSummary.pending - selectedDocenteSummary.pendingRequired) }}
          </div>
          <div><strong>Días de retraso acumulados:</strong> {{ selectedDocenteSummary.totalDelayDays }} días</div>
        </div>

        <UiAlert v-if="docenteDetailError" tone="danger" title="Aviso">
          <UiText>{{ docenteDetailError }}</UiText>
        </UiAlert>

        <div class="docente-detail-controls">
          <UiField
            v-if="docenteDetailOptions.length > 1"
            v-model="docenteDetailReport"
            label="Informe"
            as="select"
            :options="docenteDetailOptions"
          />
          <details v-if="availableAssignments.length" class="docente-assignment">
            <summary>Asignar formatos</summary>
            <UiField
              v-model="assignmentMonth"
              label="Mes de entrega"
              as="select"
              :options="assignmentMonthOptions"
              :disabled="isLoadingDocenteModal || isAssigningDeliverable"
            />
            <div class="assignment-actions">
              <UiButton
                v-for="format in availableAssignments"
                :key="format.key"
                variant="primary"
                :disabled="!assignmentMonth || isLoadingDocenteModal || isAssigningDeliverable"
                @click="handleAssignDeliverable(format.key)"
              >
                Asignar {{ format.label }}
              </UiButton>
            </div>
          </details>
        </div>

        <UiAlert v-if="isLoadingDocenteModal" tone="info" title="Consultando tareas del docente..." />
        <UiAlert v-else-if="!docenteDetailRows.length && !docenteDetailError" tone="info"
          title="Sin entregas asignadas" />
        <UiTable
          v-else-if="docenteDetailRows.length"
          class="docente-detail-table"
          label="Detalle de tareas de cumplimiento del docente"
          :columns="[
            { key: 'deliveryReport', label: 'Entrega / mes' },
            { key: 'title', label: 'Formato' },
            { key: 'status', label: 'Estado' },
            { key: 'delayDays', label: 'Retraso' },
            { key: 'actions', label: 'Acciones' },
          ]"
          :rows="docenteDetailRows"
        >
          <template #cell-deliveryReport="{ row }">
            <div v-if="row.deliveryReport" class="docente-detail-cell">
              <strong>Informe {{ row.deliveryReport.number }}</strong>
              <small>{{ academicMonthLabel(row.deliveryReport.month) }} {{ row.deliveryReport.year }}</small>
            </div>
            <div v-else class="docente-detail-cell">
              <strong>Fuera del calendario</strong>
              <small v-if="row.reportingMonth">{{ academicMonthLabel(row.reportingMonth) }}</small>
            </div>
          </template>
          <template #cell-title="{ row }">
            <div class="docente-detail-cell">
              <span>{{ row.title }}</span>
              <UiBadge v-if="row.deliveryReport?.optional" tone="warning">Opcional</UiBadge>
            </div>
          </template>
          <template #cell-status="{ row }">
            <DeliverableStatusBadge :status="row.status" />
            <UiBadge v-if="row.reviewedAt" tone="success">Revisado</UiBadge>
          </template>
          <template #cell-delayDays="{ row }">
            <span :class="{ 'retraso-badge': row.delayDays > 0 }">
              {{ row.delayDays > 0 ? `${row.delayDays} días` : '0 días' }}
            </span>
          </template>
          <template #cell-actions="{ row }">
            <ScheduledFormButton
              v-if="canOpenPersistedForm(row)"
              :tabs="row.scheduledTabs"
              label="Ver modificaciones"
              @open="tabKey => openTaskForm(row, tabKey)"
            >
              <template #actions="{ tabKey }">
                <UiButton
                  variant="secondary"
                  class="btn-sm"
                  :disabled="isPreviewing || isAssigningDeliverable"
                  @click="openPreviewModal(row, tabKey, 'teacher')"
                >
                  Vista previa
                </UiButton>
                <UiButton
                  variant="secondary"
                  class="btn-sm"
                  :disabled="isExporting"
                  @click="handleExportTemplate(row, tabKey, 'teacher')"
                >
                  Descargar
                </UiButton>
              </template>
            </ScheduledFormButton>
            <UiButton v-else variant="secondary" class="btn-sm" :disabled="isPreviewing"
              @click="openPreviewModal(row, undefined, 'teacher')">
              Vista previa
            </UiButton>
          </template>
        </UiTable>

        <div class="dialog-actions">
          <UiButton variant="primary" @click="isDocenteDetailModalOpen = false">
            Cerrar
          </UiButton>
        </div>
      </div>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.compliance-block {
  margin-bottom: 1.25rem;
}

.compliance-block:last-child {
  margin-bottom: 0;
}

.docente-clave {
  font-family: monospace;
  font-weight: 600;
  background-color: var(--color-gray-100, #f1f5f9);
  padding: 0.125rem 0.375rem;
  border-radius: 4px;
}

.docente-name {
  font-weight: 500;
  color: var(--color-text-primary, #0f172a);
}

.text-ontime {
  color: var(--color-success-strong, #15803d);
  font-weight: 600;
}

.text-late,
.retraso-badge,
.retraso-alert {
  color: var(--color-danger-hover, #b91c1c);
  font-weight: 600;
}

.text-pending {
  color: var(--color-warning-strong, #d97706);
  font-weight: 600;
}

.optional-pending-inline {
  margin-left: 0.35rem;
  color: var(--color-text-secondary, #64748b);
  font-size: 0.75rem;
}

.retraso-counter {
  font-weight: 500;
  color: var(--color-text-secondary, #64748b);
}

.row-actions {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.375rem;
}

.btn-sm {
  padding: 0.25rem 0.625rem;
  font-size: 0.8125rem;
}

.pagination-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-top: 1rem;
  padding-top: 0.75rem;
  border-top: 1px solid var(--color-border, #e2e8f0);
}

.pagination-info {
  font-size: 0.8125rem;
  color: var(--color-text-secondary, #64748b);
}

.pagination-actions {
  display: flex;
  gap: 0.5rem;
}

.task-form-dialog {
  max-width: 760px;
}

:global(dialog.detail-dialog) {
  box-sizing: border-box;
  width: min(57.5rem, calc(100vw - 2rem));
  max-width: none;
  max-height: calc(100dvh - 2rem);
  padding: clamp(0.75rem, 2vw, 1.5rem);
  overscroll-behavior: contain;
}

.docente-detail-controls {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 0.75rem;
}

.docente-detail-controls > .field {
  max-width: 20rem;
}

.docente-assignment {
  padding: 0.65rem 1rem;
  border: 1px solid var(--color-border-medium);
  border-radius: 8px;
}

.docente-assignment summary {
  cursor: pointer;
  font-weight: 600;
}

.docente-assignment .field {
  max-width: 14rem;
  margin-block: 0.65rem;
}

.assignment-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.docente-detail-table {
  max-height: min(28rem, 48dvh);
  margin: 0;
  border: 1px solid var(--color-border-medium);
  border-radius: 8px;
}

.docente-detail-table :deep(th) {
  position: sticky;
  top: 0;
  z-index: 1;
}

.docente-detail-table :deep(td),
.docente-detail-table :deep(th) {
  padding: 0.65rem 0.75rem;
}

.docente-detail-table :deep(td:nth-child(2)) {
  min-width: 9rem;
  white-space: normal;
}

.docente-detail-cell {
  display: grid;
  justify-items: start;
  gap: 0.25rem;
}

.docente-detail-cell small {
  color: var(--color-text-secondary);
}

.dialog-body {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.prefilled-panel {
  padding: 0.875rem 1rem;
  background-color: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
}

.panel-heading {
  display: block;
  font-size: 0.78rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.03em;
  color: var(--color-primary, #1b396a);
  margin-bottom: 0.5rem;
}

.prefilled-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(160px, 1fr));
  gap: 0.625rem 1rem;
}

.prefilled-item {
  display: flex;
  flex-direction: column;
  font-size: 0.8125rem;
}

.field-label {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}

.sheet-tabs {
  display: flex;
  flex-wrap: wrap;
  gap: 0.375rem;
  border-bottom: 1px solid var(--color-border, #e2e8f0);
  padding-bottom: 0.625rem;
}

.sheet-tab-btn {
  padding: 0.375rem 0.75rem;
  font-size: 0.8125rem;
  font-weight: 500;
  color: var(--color-text-secondary, #475569);
  background-color: var(--color-gray-100, #f1f5f9);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 6px;
  cursor: pointer;
}

.sheet-tab-btn.active {
  color: var(--color-white, #ffffff);
  background-color: var(--color-primary, #1b396a);
  border-color: var(--color-primary, #1b396a);
}

.structured-fields {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
}

.numeric-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 0.75rem;
}

.form-field-textarea {
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
}

.textarea-label {
  font-size: 0.875rem;
  font-weight: 500;
  color: var(--color-text-primary, #0f172a);
}

.custom-textarea {
  width: 100%;
  padding: 0.625rem 0.75rem;
  font-family: inherit;
  font-size: 0.875rem;
  color: var(--color-text-primary, #0f172a);
  background-color: var(--input-bg, #ffffff);
  border: 1px solid var(--input-border, #cbd5e1);
  border-radius: 6px;
  resize: vertical;
}

.checklist-row {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.875rem;
  color: var(--color-text-primary, #0f172a);
  cursor: pointer;
}

.photo-evidence-section {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  padding: 0.875rem;
  background-color: var(--color-purple-bg, #ede9fe);
  border: 1px solid var(--color-purple-border, #ddd6fe);
  border-radius: 8px;
}

.upload-hint {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}

.photo-list {
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
}

.photo-pill {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 0.375rem 0.625rem;
  background-color: var(--color-surface-white, #ffffff);
  border-radius: 6px;
  font-size: 0.8125rem;
}

.remove-photo-btn {
  border: 0;
  background: transparent;
  color: var(--color-danger-strong, #dc2626);
  font-size: 0.75rem;
  font-weight: 600;
  cursor: pointer;
}

.photo-thumbs {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.photo-thumb {
  width: 72px;
  height: 72px;
  object-fit: cover;
  border-radius: 6px;
  border: 1px solid var(--color-border, #e2e8f0);
}

.preview-note {
  margin: 0;
  color: var(--color-text-secondary);
  font-size: 0.875rem;
}

.dialog-summary-bar {
  display: flex;
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 0.75rem;
  background-color: var(--color-bg-light, #f8fafc);
  padding: 0.75rem 1rem;
  border-radius: 6px;
  font-size: 0.875rem;
}

.dialog-actions {
  display: flex;
  justify-content: flex-end;
  flex-wrap: wrap;
  gap: 0.625rem;
  margin-top: 0.25rem;
}
</style>
