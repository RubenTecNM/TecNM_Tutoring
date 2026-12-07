<script setup lang="ts">
import DeliveryContextBanner from '../components/DeliveryContextBanner.vue'
import { computed, ref, toRaw, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiText,
} from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { useUnsavedChangesGuard } from '../../../shared/composables/useUnsavedChangesGuard'
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { complianceApi, isPersistedTask } from '../api/complianceApi'
import { DeliverableStatusBadge } from '../components'
import type {
  Anexo14IncidenceCode,
  DeliverableTask,
  PlanTrabajoSignatureMode,
  SeguimientoMensualTabKey,
} from '../types/compliance'
import DeliverablePreviewPane from '../components/DeliverablePreviewPane.vue'
import { useWorkbookTabRoute } from '../composables/useWorkbookTabRoute'

interface TabMeta {
  tabKey: SeguimientoMensualTabKey
  label: string
  excelSheetName: string
}

const TABS: TabMeta[] = [
  {
    tabKey: 'anexo_14_trayectoria_academica',
    label: 'ANEXO 14 Trayectoria Academica',
    excelSheetName: 'ANEXO 14 Trayectoria Academica',
  },
  {
    tabKey: 'anexo_15_desempeno_acad',
    label: 'ANEXO 15 desempeño acad',
    excelSheetName: 'ANEXO 15 desempeño acad ',
  },
  {
    tabKey: 'seguimiento_ind_reprob',
    label: 'SEGUIMIENTO IND. REPROB.',
    excelSheetName: 'SEGUIMIENTO IND. REPROB.',
  },
  {
    tabKey: 'anexo_19a_mensual_tutor',
    label: 'Anexo 19A Mensual del tutor',
    excelSheetName: 'Anexo 19A Mensual del tutor',
  },
  {
    tabKey: 'seguimiento_individual',
    label: 'SEGUIMIENTO INDIVIDUAL',
    excelSheetName: 'SEGUIMIENTO INDIVIDUAL',
  },
  {
    tabKey: 'lista_asistencia',
    label: 'LISTA DE ASISTENCIA',
    excelSheetName: 'LISTA DE ASISTENCIA',
  },
]

const TOPIC_HEADERS = ['I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII'] as const
const INCIDENCE_CODES: Anexo14IncidenceCode[] = [1, 2, 3, 4, 5, 6, 7]
const PASSING_GRADE = 70

const REFERRED_AREAS = [
  '',
  'Psicología',
  'Trabajo Social',
  'Enfermería',
  'Tutorías',
  'Académico',
  'Desempeño',
  'Actividades Deportivas',
  'Beca Manutención',
  'Beca Transporte',
  'Beca Alimenticia',
]

const SIGNATURE_MODE_OPTIONS: { value: PlanTrabajoSignatureMode; label: string }[] = [
  { value: 'name_confirmation', label: 'Confirmación con nombre del tutor' },
  { value: 'canvas', label: 'Firma dibujada en pantalla (canvas)' },
  { value: 'image', label: 'Cargar imagen de firma (PNG/JPG)' },
]

const BASE_ROSTER = [
  { matricula: 'I21050012', name: 'Ana Sofía Rodríguez Fuentes' },
  { matricula: 'I22050411', name: 'Luis Fernando Torres Aguilar' },
  { matricula: 'I21050330', name: 'Jorge Eduardo Morales Dávila' },
  { matricula: 'I20050844', name: 'Mateo Alejandro Garza Silva' },
  { matricula: 'I22050189', name: 'Mariana Lizeth Cantú Ortiz' },
]

const route = useRoute()
const router = useRouter()

const currentUser = ref<UserResponse | null>(null)
const task = ref<DeliverableTask | null>(null)
const completedTabs = ref<Set<SeguimientoMensualTabKey>>(new Set())

const isLoading = ref(true)
const isSaving = ref(false)
const isReviewing = ref(false)
const isExporting = ref(false)
const isTabDirty = ref(false)
const { activeTabKey, selectTab } = useWorkbookTabRoute(TABS, 'anexo_14_trayectoria_academica', isTabDirty, isSaving)
const errorMessage = ref('')
const successMessage = ref('')

// Vista previa
const isPreviewOpen = ref(false)
const previewError = ref('')

// Encabezado compartido del libro
const header = ref({
  tutorName: '',
  periodLabel: 'Enero - Junio 2026',
  monthLabel: 'Mayo',
  groupName: '1°A',
  career: 'Ingeniería en Sistemas Computacionales',
  shift: 'Matutino',
})

// Firma del tutor
const tutorSignatureConfirmed = ref(false)
const tutorSignedAt = ref<string | undefined>(undefined)
const signatureMode = ref<PlanTrabajoSignatureMode>('name_confirmation')
const signatureDataUrl = ref<string | undefined>(undefined)
const signatureCanvas = ref<HTMLCanvasElement | null>(null)
const isDrawing = ref(false)

// Estado por pestaña
const tab14Rows = ref(
  BASE_ROSTER.map((s, idx) => ({
    listNumber: idx + 1,
    matricula: s.matricula,
    studentName: s.name,
    incidences: [] as Anexo14IncidenceCode[],
    notes: '',
  })),
)
const tab14Observations = ref('')

const tab15Rows = ref(
  ['Cálculo Diferencial', 'Fundamentos de Programación', 'Taller de Ética', 'Matemáticas Discretas', 'Taller de Administración', 'Fundamentos de Investigación', ''].map(
    (subjectName, idx) => ({
      rowNumber: idx + 1,
      subjectName,
      topics: ['', '', '', '', '', '', '', ''],
      observations: '',
    }),
  ),
)

const tabReprobRows = ref([
  {
    claveMateria: 'ACF-0901',
    subjectName: 'Cálculo Diferencial',
    enrolled: '35',
    failed: '0',
    failedUnits: '',
    preventiveAction: '',
  },
  {
    claveMateria: 'AED-1026',
    subjectName: 'Fundamentos de Programación',
    enrolled: '35',
    failed: '0',
    failedUnits: '',
    preventiveAction: '',
  },
])

const tab19ARows = ref(
  BASE_ROSTER.map((s, idx) => ({
    listNumber: idx + 1,
    studentName: s.name,
    groupCount: '',
    individualCount: '',
    referredCount: '',
    referredArea: '',
  })),
)
const tab19AObservations = ref('')

const tabIndividualRows = ref([
  {
    matricula: BASE_ROSTER[0].matricula,
    studentName: BASE_ROSTER[0].name,
    sessionDate: new Date().toISOString().slice(0, 10),
    reason: '',
    agreements: '',
    referred: false,
  },
])

const tabAttendanceRows = ref(
  BASE_ROSTER.map((s, idx) => ({
    listNumber: idx + 1,
    matricula: s.matricula,
    studentName: s.name,
    s1: true,
    s2: true,
    s3: false,
    s4: false,
  })),
)

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const isRealWorkbook = computed(() => Boolean(task.value && isPersistedTask(task.value.id)))
const isSubmitted = computed(() => isRealWorkbook.value && task.value?.status !== 'Pending')
const isReadOnly = computed(() =>
  isAdmin.value || isSubmitted.value || Boolean(task.value?.blockingReport),
)
const canReview = computed(() => isAdmin.value && isSubmitted.value && !task.value?.reviewedAt)
const readOnlyReason = computed(() => {
  if (isAdmin.value) return 'Vista de consulta para Coordinación (solo lectura). Puedes previsualizar, exportar .xlsx o marcar como revisado.'
  if (isSubmitted.value) return 'Este libro mensual ya fue entregado y se encuentra en modo solo lectura.'
  if (task.value?.blockingReport) return `Completa el informe ${task.value.blockingReport.number} para habilitar la captura de este libro.`
  return ''
})
let defaultHeader = { ...header.value }
const demoRows = {
  tab14: structuredClone(toRaw(tab14Rows.value)),
  tab15: structuredClone(toRaw(tab15Rows.value)),
  reprob: structuredClone(toRaw(tabReprobRows.value)),
  tab19a: structuredClone(toRaw(tab19ARows.value)),
  individual: structuredClone(toRaw(tabIndividualRows.value)),
  attendance: structuredClone(toRaw(tabAttendanceRows.value)),
}
const activeTabMeta = computed(() => TABS.find((t) => t.tabKey === activeTabKey.value) ?? TABS[0])

function toText(raw: string | number | null | undefined): string {
  return raw === null || raw === undefined ? '' : String(raw).trim()
}

function parseIntSafe(raw: string | number | null | undefined): number {
  const clean = toText(raw)
  if (!clean) return 0
  const n = Number(clean)
  return Number.isInteger(n) && n >= 0 ? n : 0
}

function isFailingGrade(raw: string | number | null | undefined): boolean {
  const clean = toText(raw)
  if (!clean) return false
  const n = Number(clean)
  return Number.isFinite(n) && n >= 0 && n < PASSING_GRADE
}

function isRow15Alert(topics: string[]): boolean {
  return topics.filter((t) => isFailingGrade(t)).length > 1
}

function calcFailurePercent(enrolled: string, failed: string): number {
  const e = parseIntSafe(enrolled)
  const f = parseIntSafe(failed)
  if (e <= 0) return 0
  return Number(((Math.min(f, e) * 100) / e).toFixed(1))
}

function calcAttendancePercent(row: { s1: boolean; s2: boolean; s3: boolean; s4: boolean }): number {
  const present = [row.s1, row.s2, row.s3, row.s4].filter(Boolean).length
  return Math.round((present / 4) * 100)
}

function markDirty(): void {
  isTabDirty.value = true
}

function toggleTab14Incidence(row: { incidences: Anexo14IncidenceCode[] }, code: Anexo14IncidenceCode): void {
  if (isReadOnly.value) return
  if (row.incidences.includes(code)) {
    row.incidences = row.incidences.filter((c) => c !== code)
  } else {
    row.incidences = [...row.incidences, code].sort((a, b) => a - b)
  }
  markDirty()
}

function updateTopic(row: { topics: string[] }, idx: number, event: Event): void {
  row.topics[idx] = (event.target as HTMLInputElement).value
  markDirty()
}

function updateStringField<T extends Record<string, unknown>>(obj: T, key: keyof T, event: Event): void {
  obj[key] = (event.target as HTMLInputElement | HTMLSelectElement).value as T[keyof T]
  markDirty()
}

function getTabPayload(tabKey: SeguimientoMensualTabKey): Record<string, unknown> {
  const safeHeader = {
    tutorName: toText(header.value.tutorName),
    periodLabel: toText(header.value.periodLabel),
    monthLabel: toText(header.value.monthLabel),
    groupName: toText(header.value.groupName),
    career: toText(header.value.career),
    shift: toText(header.value.shift),
  }
  const common = {
    sheetKey: tabKey,
    excelSheetName: TABS.find((t) => t.tabKey === tabKey)?.excelSheetName ?? tabKey,
    header: safeHeader,
    signature: {
      tutorName: safeHeader.tutorName,
      confirmed: tutorSignatureConfirmed.value,
      ...(tutorSignedAt.value ? { signedAt: tutorSignedAt.value } : {}),
      mode: signatureMode.value,
      ...(signatureDataUrl.value ? { dataUrl: signatureDataUrl.value } : {}),
    },
  }

  switch (tabKey) {
    case 'anexo_14_trayectoria_academica':
      return { ...common, rows: tab14Rows.value, observations: toText(tab14Observations.value) }
    case 'anexo_15_desempeno_acad':
      return {
        ...common,
        rows: tab15Rows.value.map((r) => ({
          ...r,
          subjectName: toText(r.subjectName),
          topics: r.topics.map((t) => toText(t)),
          observations: toText(r.observations),
        })),
      }
    case 'seguimiento_ind_reprob':
      return { ...common, rows: tabReprobRows.value }
    case 'anexo_19a_mensual_tutor':
      return { ...common, rows: tab19ARows.value, observations: toText(tab19AObservations.value) }
    case 'seguimiento_individual':
      return { ...common, rows: tabIndividualRows.value }
    case 'lista_asistencia':
      return { ...common, rows: tabAttendanceRows.value }
  }
}

function hydrateTabFromTask(loadedTask: DeliverableTask, tabKey: SeguimientoMensualTabKey): void {
  const tabsMap = (loadedTask.formPayload?.tabs as Record<string, Record<string, unknown>> | undefined) ?? {}
  const saved = tabsMap[tabKey] ?? {}

  header.value = { ...defaultHeader, ...(saved.header as Partial<typeof defaultHeader> | undefined) }
  const signature = saved.signature as Record<string, unknown> | undefined
  tutorSignatureConfirmed.value = signature?.confirmed === true
  tutorSignedAt.value = signature?.signedAt as string | undefined
  signatureMode.value = (signature?.mode as PlanTrabajoSignatureMode | undefined) ?? 'name_confirmation'
  signatureDataUrl.value = signature?.dataUrl as string | undefined
  const readRows = <T,>(fallback: T[]): T[] => Array.isArray(saved.rows)
    ? structuredClone(toRaw(saved.rows)) as T[]
    : structuredClone(fallback)

  const groupRoster = loadedTask.groupStudents ?? []

  if (tabKey === 'anexo_14_trayectoria_academica') {
    const realTab14 = groupRoster.map((s, idx) => ({
      listNumber: idx + 1,
      matricula: s.controlNumber,
      studentName: s.fullName,
      incidences: [] as Anexo14IncidenceCode[],
      notes: '',
    }))
    tab14Rows.value = readRows(isRealWorkbook.value ? realTab14 : demoRows.tab14)
    tab14Observations.value = toText(saved.observations as string)
  } else if (tabKey === 'anexo_15_desempeno_acad') {
    tab15Rows.value = readRows(isRealWorkbook.value
      ? demoRows.tab15.map((row) => ({ ...row, subjectName: '' }))
      : demoRows.tab15).map((row, idx) => ({
      rowNumber: idx + 1,
      subjectName: toText(row.subjectName),
      topics: Array.from({ length: 8 }, (_, i) => toText(row.topics?.[i])),
      observations: toText(row.observations),
    }))
  } else if (tabKey === 'seguimiento_ind_reprob') {
    const emptyReprob = [{ claveMateria: '', subjectName: '', enrolled: '0', failed: '0', failedUnits: '', preventiveAction: '' }]
    tabReprobRows.value = readRows(isRealWorkbook.value ? emptyReprob : demoRows.reprob)
  } else if (tabKey === 'anexo_19a_mensual_tutor') {
    const realTab19A = groupRoster.map((s, idx) => ({
      listNumber: idx + 1,
      studentName: s.fullName,
      groupCount: '',
      individualCount: '',
      referredCount: '',
      referredArea: '',
    }))
    tab19ARows.value = readRows(isRealWorkbook.value ? realTab19A : demoRows.tab19a)
    tab19AObservations.value = toText(saved.observations as string)
  } else if (tabKey === 'seguimiento_individual') {
    const emptyIndividual = [{ matricula: '', studentName: '', sessionDate: new Date().toISOString().slice(0, 10), reason: '', agreements: '', referred: false }]
    tabIndividualRows.value = readRows(isRealWorkbook.value ? emptyIndividual : demoRows.individual)
  } else if (tabKey === 'lista_asistencia') {
    const realAttendance = groupRoster.map((s, idx) => ({
      listNumber: idx + 1,
      matricula: s.controlNumber,
      studentName: s.fullName,
      s1: true,
      s2: true,
      s3: true,
      s4: true,
    }))
    tabAttendanceRows.value = readRows(isRealWorkbook.value ? realAttendance : demoRows.attendance)
  }

  isTabDirty.value = false
}

function hydrateCompletedTabs(loadedTask: DeliverableTask): void {
  const tabsMap = (loadedTask.formPayload?.tabs as Record<string, Record<string, unknown>> | undefined) ?? {}
  const done = new Set<SeguimientoMensualTabKey>()
  for (const t of TABS) {
    if (tabsMap[t.tabKey] && Object.keys(tabsMap[t.tabKey]).length > 2) {
      done.add(t.tabKey)
    }
  }
  completedTabs.value = done
}

let loadSequence = 0

async function loadWorkbook(deliverableId: string): Promise<void> {
  const sequence = ++loadSequence
  isLoading.value = true
  task.value = null
  isTabDirty.value = false
  errorMessage.value = ''
  successMessage.value = ''

  try {
    const user = await me()
    if (sequence !== loadSequence) return
    const loaded = await complianceApi.getDeliverableForm(deliverableId, activeTabKey.value)
    if (sequence !== loadSequence) return
    currentUser.value = user
    task.value = loaded

    const pre = loaded.prefilledData ?? {}
    const month = loaded.reportingMonth
    defaultHeader = {
      tutorName: String(pre.docente_nombre ?? currentUser.value?.name ?? 'Docente Tutor'),
      periodLabel: String(pre.periodo ?? `Periodo ${loaded.periodoId}`),
      monthLabel: month
        ? new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' }).format(Date.UTC(2000, month - 1))
        : '',
      groupName: String(pre.grupo ?? (isRealWorkbook.value ? '' : '1°A')),
      career: String(pre.carrera ?? (isRealWorkbook.value ? '' : 'Ingeniería en Sistemas Computacionales')),
      shift: String(pre.turno ?? (isRealWorkbook.value ? '' : 'Matutino')),
    }

    hydrateCompletedTabs(loaded)
    hydrateTabFromTask(loaded, activeTabKey.value)
  } catch (error) {
    if (sequence === loadSequence) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (sequence === loadSequence) isLoading.value = false
  }
}

watch(() => String(route.params.deliverableId ?? ''), deliverableId => {
  void loadWorkbook(deliverableId)
}, { immediate: true })

watch(activeTabKey, tabKey => {
  if (!task.value) return
  errorMessage.value = ''
  successMessage.value = ''
  hydrateTabFromTask(task.value, tabKey)
})

function addRosterRow(): void {
  if (isReadOnly.value) return
  if (activeTabKey.value === 'anexo_14_trayectoria_academica') {
    tab14Rows.value.push({
      listNumber: tab14Rows.value.length + 1, matricula: '', studentName: '', incidences: [], notes: '',
    })
  } else if (activeTabKey.value === 'anexo_19a_mensual_tutor') {
    tab19ARows.value.push({
      listNumber: tab19ARows.value.length + 1, studentName: '',
      groupCount: '', individualCount: '', referredCount: '', referredArea: '',
    })
  } else if (activeTabKey.value === 'lista_asistencia') {
    tabAttendanceRows.value.push({
      listNumber: tabAttendanceRows.value.length + 1, matricula: '', studentName: '',
      s1: false, s2: false, s3: false, s4: false,
    })
  }
  markDirty()
}

function validateActiveTab(strictSubmit: boolean): string | null {
  if (activeTabKey.value === 'anexo_15_desempeno_acad') {
    for (const row of tab15Rows.value) {
      for (const grade of row.topics) {
        const clean = toText(grade)
        if (clean) {
          const n = Number(clean)
          if (!Number.isFinite(n) || n < 0 || n > 100) {
            return `ANEXO 15 fila ${row.rowNumber}: las calificaciones deben estar entre 0 y 100.`
          }
        }
      }
    }
  }
  if (activeTabKey.value === 'seguimiento_ind_reprob') {
    for (const row of tabReprobRows.value) {
      const e = parseIntSafe(row.enrolled)
      const f = parseIntSafe(row.failed)
      if (f > e) {
        return `SEGUIMIENTO IND. REPROB. (${row.subjectName}): los reprobados no pueden superar el total inscrito.`
      }
    }
  }
  if (strictSubmit && isRealWorkbook.value && TABS.some(({ tabKey }) =>
    tabKey !== activeTabKey.value && !completedTabs.value.has(tabKey),
  )) {
    return 'Guarda las seis pestañas del libro antes de entregarlo.'
  }
  if (strictSubmit && !tutorSignatureConfirmed.value) {
    return 'Confirma la firma del tutor antes de entregar el libro mensual.'
  }
  return null
}

async function handleSaveTab(submit: boolean): Promise<void> {
  if (!task.value || isSaving.value || isReadOnly.value) return

  const err = validateActiveTab(submit)
  if (err) {
    errorMessage.value = err
    return
  }

  isSaving.value = true
  errorMessage.value = ''
  successMessage.value = ''

  try {
    const updated = await complianceApi.saveDeliverableForm(task.value.id, {
      tabKey: activeTabKey.value,
      formPayload: getTabPayload(activeTabKey.value),
      submit,
    })
    task.value = updated
    hydrateCompletedTabs(updated)
    isTabDirty.value = false
    successMessage.value = submit
      ? 'Libro de Seguimiento Mensual entregado correctamente.'
      : `Pestaña "${activeTabMeta.value.label}" guardada.`
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isSaving.value = false
  }
}

async function handleReview(): Promise<void> {
  if (!canReview.value || !task.value || isReviewing.value) return

  isReviewing.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    task.value = await complianceApi.reviewDeliverable(task.value.id)
    successMessage.value = 'Seguimiento Mensual marcado como revisado.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isReviewing.value = false
  }
}

function onSignatureToggle(): void {
  tutorSignedAt.value = tutorSignatureConfirmed.value ? new Date().toLocaleString('es-MX') : undefined
  markDirty()
}

function startDrawing(event: PointerEvent): void {
  const canvas = signatureCanvas.value
  if (!canvas || isReadOnly.value) return
  const ctx = canvas.getContext('2d')
  if (!ctx) return
  const rect = canvas.getBoundingClientRect()
  isDrawing.value = true
  ctx.lineWidth = 2
  ctx.lineCap = 'round'
  ctx.strokeStyle = '#1b396a'
  ctx.beginPath()
  ctx.moveTo(event.clientX - rect.left, event.clientY - rect.top)
}

function drawMove(event: PointerEvent): void {
  if (!isDrawing.value || !signatureCanvas.value) return
  const ctx = signatureCanvas.value.getContext('2d')
  if (!ctx) return
  const rect = signatureCanvas.value.getBoundingClientRect()
  ctx.lineTo(event.clientX - rect.left, event.clientY - rect.top)
  ctx.stroke()
}

function endDrawing(): void {
  if (!isDrawing.value || !signatureCanvas.value) return
  isDrawing.value = false
  signatureDataUrl.value = signatureCanvas.value.toDataURL('image/png')
  markDirty()
}

function clearCanvas(): void {
  signatureCanvas.value?.getContext('2d')?.clearRect(0, 0, 340, 110)
  signatureDataUrl.value = undefined
  markDirty()
}

function handleSignatureImageUpload(event: Event): void {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type)) {
    errorMessage.value = 'Formato de firma inválido. Usa PNG, JPG o WEBP (415).'
    input.value = ''
    return
  }
  if (file.size > 2 * 1024 * 1024) {
    errorMessage.value = 'La imagen de firma excede 2 MB (413).'
    input.value = ''
    return
  }
  const reader = new FileReader()
  reader.onload = () => {
    signatureDataUrl.value = String(reader.result ?? '')
    markDirty()
  }
  reader.readAsDataURL(file)
  input.value = ''
}

function openPreview(): void {
  if (!task.value) return
  previewError.value = ''
  isPreviewOpen.value = true
}

async function handleExport(): Promise<void> {
  if (!task.value || isExporting.value) return
  isExporting.value = true
  errorMessage.value = ''
  previewError.value = ''

  try {
    await complianceApi.downloadDeliverableTemplate(task.value, activeTabKey.value)
    successMessage.value = 'Hoja del libro mensual exportada desde plantilla oficial (.xlsx).'
  } catch (error) {
    const normalized = normalizeApiError(error)
    const msg =
      normalized.status === 404 || normalized.status === 0
        ? 'El servicio de exportación .xlsx en backend aún no está activo.'
        : normalized.message
    if (isPreviewOpen.value) previewError.value = msg
    else errorMessage.value = msg
  } finally {
    isExporting.value = false
  }
}

function goBack(): void {
  void router.push({ name: 'compliance-dashboard' })
}

useUnsavedChangesGuard(isTabDirty)

</script>

<template>
  <UiBasePage
    fluid
    title="Seguimiento Mensual del Tutor (6 Pestañas)"
    description="Plantilla oficial: Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx · Persistencia independiente por hoja conservando fórmulas."
  >
    <template #actions>
      <div class="top-actions">
        <UiButton variant="secondary" @click="goBack">← Volver a Cumplimiento</UiButton>
        <UiButton variant="secondary" :disabled="isLoading" @click="openPreview">
          Vista previa
        </UiButton>
        <UiButton variant="secondary" :loading="isExporting" :disabled="isLoading" @click="handleExport">
          Exportar .xlsx
        </UiButton>
        <UiButton v-if="canReview" variant="primary" :loading="isReviewing" @click="handleReview">
          Marcar como revisado
        </UiButton>
        <UiButton v-if="!isReadOnly" variant="secondary" :loading="isSaving" :disabled="isLoading" @click="handleSaveTab(false)">
          Guardar pestaña
        </UiButton>
        <UiButton v-if="!isReadOnly" variant="primary" :loading="isSaving" :disabled="isLoading" @click="handleSaveTab(true)">
          Entregar libro mensual
        </UiButton>
      </div>
    </template>

    <DeliveryContextBanner v-if="task" :task="task" />

    <UiAlert v-if="readOnlyReason" tone="info" title="Modo solo lectura">
      <UiText>{{ readOnlyReason }}</UiText>
    </UiAlert>

    <UiAlert v-if="successMessage" tone="success" title="Operación exitosa" dismissible @dismiss="successMessage = ''">
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="errorMessage" tone="danger" title="Validación">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="isLoading" tone="info" title="Cargando libro de Seguimiento Mensual..." />

    <template v-else-if="task">
      <!-- Encabezado compartido -->
      <div class="wb-block">
        <UiCard title="Datos Generales del Libro Mensual" description="Pre-rellenado desde PostgreSQL para las 6 hojas del libro.">
          <div class="status-strip">
            <div class="status-meta">
              <DeliverableStatusBadge :status="task.status" />
              <UiBadge v-if="task.reviewedAt" tone="success">Revisado</UiBadge>
              <UiBadge tone="info">Pestañas guardadas: {{ completedTabs.size }} / 6</UiBadge>
              <code class="meta-code">Hoja activa: {{ activeTabMeta.excelSheetName.trim() }}</code>
            </div>
            <UiBadge v-if="isTabDirty" tone="warning">Cambios sin guardar en esta pestaña</UiBadge>
          </div>
          <div class="header-grid">
            <UiField v-model="header.tutorName" label="Tutor" :disabled="true" />
            <UiField v-model="header.periodLabel" label="Periodo" :disabled="true" />
            <UiField v-model="header.monthLabel" label="Mes" :disabled="isReadOnly" @update:model-value="markDirty" />
            <UiField v-model="header.groupName" label="Grupo" :disabled="isReadOnly" @update:model-value="markDirty" />
            <UiField v-model="header.career" label="Carrera" :disabled="isReadOnly" @update:model-value="markDirty" />
            <UiField v-model="header.shift" label="Turno" :disabled="isReadOnly" @update:model-value="markDirty" />
          </div>
        </UiCard>
      </div>

      <!-- Barra de 6 pestañas -->
      <div class="wb-block">
        <UiCard :title="activeTabMeta.label" :description="`Clave de hoja: ${activeTabMeta.tabKey} → Excel: '${activeTabMeta.excelSheetName}'`">
          <div class="sheet-tabs" role="tablist" aria-label="Hojas del libro mensual">
            <button
              v-for="tab in TABS"
              :key="tab.tabKey"
              type="button"
              role="tab"
              class="sheet-tab-btn"
              :class="{ active: tab.tabKey === activeTabKey }"
              :aria-selected="tab.tabKey === activeTabKey"
              @click="selectTab(tab.tabKey)"
            >
              <span>{{ tab.label }}</span>
              <span v-if="tab.tabKey === activeTabKey && isTabDirty" class="tab-dirty-dot" title="Cambios sin guardar">●</span>
              <span v-else-if="completedTabs.has(tab.tabKey)" class="tab-check" aria-label="Guardada">✓</span>
            </button>
          </div>

          <!-- Pestaña 1: ANEXO 14 Trayectoria Academica -->
          <div v-if="activeTabKey === 'anexo_14_trayectoria_academica'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Matrícula</th>
                    <th>Estudiante</th>
                    <th>Incidencias (1–7)</th>
                    <th>Notas de trayectoria</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tab14Rows" :key="row.listNumber">
                    <td class="col-num">{{ row.listNumber }}</td>
                    <td><input v-model="row.matricula" aria-label="Matrícula" class="cell-input" :disabled="isReadOnly" @input="markDirty" /></td>
                    <td><input v-model="row.studentName" aria-label="Nombre del alumno" class="cell-input" :disabled="isReadOnly" @input="markDirty" /></td>
                    <td>
                      <div class="inc-pills">
                        <button
                          v-for="code in INCIDENCE_CODES"
                          :key="code"
                          type="button"
                          class="inc-btn"
                          :class="{ active: row.incidences.includes(code) }"
                          :disabled="isReadOnly"
                          @click="toggleTab14Incidence(row, code)"
                        >
                          {{ code }}
                        </button>
                      </div>
                    </td>
                    <td>
                      <input :value="row.notes" type="text" class="cell-input" :disabled="isReadOnly" @input="updateStringField(row, 'notes', $event)" />
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <UiField v-model="tab14Observations" label="Observaciones de Trayectoria Académica" :disabled="isReadOnly" @update:model-value="markDirty" />
          </div>

          <!-- Pestaña 2: ANEXO 15 desempeño acad -->
          <div v-else-if="activeTabKey === 'anexo_15_desempeno_acad'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Asignatura</th>
                    <th v-for="t in TOPIC_HEADERS" :key="t" class="col-num-cell">{{ t }}</th>
                    <th>Observaciones</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tab15Rows" :key="row.rowNumber" :class="{ 'row-alert': isRow15Alert(row.topics) }">
                    <td class="col-num">{{ row.rowNumber }}</td>
                    <td>
                      <input :value="row.subjectName" type="text" class="cell-input" :disabled="isReadOnly" @input="updateStringField(row, 'subjectName', $event)" />
                      <span v-if="isRow15Alert(row.topics)" class="alert-pill">Foco de alerta</span>
                    </td>
                    <td v-for="(t, idx) in TOPIC_HEADERS" :key="`${row.rowNumber}-${t}`" class="col-num-cell">
                      <input
                        :value="row.topics[idx]"
                        type="number"
                        min="0"
                        max="100"
                        class="num-input"
                        :class="{ failing: isFailingGrade(row.topics[idx]) }"
                        placeholder="—"
                        :disabled="isReadOnly"
                        @input="updateTopic(row, idx, $event)"
                      />
                    </td>
                    <td>
                      <input :value="row.observations" type="text" class="cell-input" :disabled="isReadOnly" @input="updateStringField(row, 'observations', $event)" />
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>

          <!-- Pestaña 3: SEGUIMIENTO IND. REPROB. -->
          <div v-else-if="activeTabKey === 'seguimiento_ind_reprob'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>Clave</th>
                    <th>Materia</th>
                    <th class="col-num-cell">Inscritos</th>
                    <th class="col-num-cell">Reprobados</th>
                    <th class="col-num-cell">% Reprob.</th>
                    <th>Unidades</th>
                    <th>Acción preventiva</th>
                    <th v-if="!isReadOnly" class="col-action" aria-label="Acciones" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, idx) in tabReprobRows" :key="idx">
                    <td><input :value="row.claveMateria" type="text" class="cell-input col-code" :disabled="isReadOnly" @input="updateStringField(row, 'claveMateria', $event)" /></td>
                    <td><input :value="row.subjectName" type="text" class="cell-input col-wide" :disabled="isReadOnly" @input="updateStringField(row, 'subjectName', $event)" /></td>
                    <td class="col-num-cell"><input :value="row.enrolled" type="number" min="0" class="num-input" :disabled="isReadOnly" @input="updateStringField(row, 'enrolled', $event)" /></td>
                    <td class="col-num-cell"><input :value="row.failed" type="number" min="0" class="num-input" :disabled="isReadOnly" @input="updateStringField(row, 'failed', $event)" /></td>
                    <td class="col-num-cell">
                      <strong :class="{ 'text-danger': calcFailurePercent(row.enrolled, row.failed) > 30 }">
                        {{ calcFailurePercent(row.enrolled, row.failed) }}%
                      </strong>
                    </td>
                    <td><input :value="row.failedUnits" type="text" class="cell-input col-code" placeholder="I, II" :disabled="isReadOnly" @input="updateStringField(row, 'failedUnits', $event)" /></td>
                    <td><input :value="row.preventiveAction" type="text" class="cell-input col-wide" :disabled="isReadOnly" @input="updateStringField(row, 'preventiveAction', $event)" /></td>
                    <td v-if="!isReadOnly" class="col-action">
                      <button
                        type="button"
                        class="remove-row-btn"
                        :disabled="tabReprobRows.length <= 1"
                        aria-label="Eliminar fila"
                        title="Eliminar fila"
                        @click="tabReprobRows.splice(idx, 1); markDirty()"
                      >
                        ×
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <UiButton
              v-if="!isReadOnly"
              variant="secondary"
              class="btn-sm"
              @click="tabReprobRows.push({ claveMateria: '', subjectName: '', enrolled: '0', failed: '0', failedUnits: '', preventiveAction: '' }); markDirty()"
            >
              + Agregar materia
            </UiButton>
          </div>

          <!-- Pestaña 4: Anexo 19A Mensual del tutor -->
          <div v-else-if="activeTabKey === 'anexo_19a_mensual_tutor'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Estudiante</th>
                    <th class="col-num-cell">Grupal</th>
                    <th class="col-num-cell">Individual</th>
                    <th class="col-num-cell">Canalizados</th>
                    <th>Área canalizada</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tab19ARows" :key="row.listNumber">
                    <td class="col-num">{{ row.listNumber }}</td>
                    <td><input v-model="row.studentName" aria-label="Nombre del alumno" class="cell-input" :disabled="isReadOnly" @input="markDirty" /></td>
                    <td class="col-num-cell"><input :value="row.groupCount" type="number" min="0" class="num-input" placeholder="0" :disabled="isReadOnly" @input="updateStringField(row, 'groupCount', $event)" /></td>
                    <td class="col-num-cell"><input :value="row.individualCount" type="number" min="0" class="num-input" placeholder="0" :disabled="isReadOnly" @input="updateStringField(row, 'individualCount', $event)" /></td>
                    <td class="col-num-cell"><input :value="row.referredCount" type="number" min="0" class="num-input" placeholder="0" :disabled="isReadOnly" @input="updateStringField(row, 'referredCount', $event)" /></td>
                    <td>
                      <select :value="row.referredArea" class="cell-input" :disabled="isReadOnly" @change="updateStringField(row, 'referredArea', $event)">
                        <option v-for="area in REFERRED_AREAS" :key="area" :value="area">{{ area || 'Ninguna' }}</option>
                      </select>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <UiField v-model="tab19AObservations" label="Observaciones mensuales del tutor" :disabled="isReadOnly" @update:model-value="markDirty" />
          </div>

          <!-- Pestaña 5: SEGUIMIENTO INDIVIDUAL -->
          <div v-else-if="activeTabKey === 'seguimiento_individual'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>Matrícula</th>
                    <th>Estudiante</th>
                    <th>Fecha</th>
                    <th>Motivo / Problemática</th>
                    <th>Acuerdos / Seguimiento</th>
                    <th>Canalizado</th>
                    <th v-if="!isReadOnly" class="col-action" aria-label="Acciones" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, idx) in tabIndividualRows" :key="idx">
                    <td><input :value="row.matricula" type="text" class="cell-input col-code" :disabled="isReadOnly" @input="updateStringField(row, 'matricula', $event)" /></td>
                    <td><input :value="row.studentName" type="text" class="cell-input col-wide" :disabled="isReadOnly" @input="updateStringField(row, 'studentName', $event)" /></td>
                    <td><input :value="row.sessionDate" type="date" class="cell-input col-date" :disabled="isReadOnly" @input="updateStringField(row, 'sessionDate', $event)" /></td>
                    <td><input :value="row.reason" type="text" class="cell-input col-wide" :disabled="isReadOnly" @input="updateStringField(row, 'reason', $event)" /></td>
                    <td><input :value="row.agreements" type="text" class="cell-input col-wide" :disabled="isReadOnly" @input="updateStringField(row, 'agreements', $event)" /></td>
                    <td class="col-num"><input v-model="row.referred" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td v-if="!isReadOnly" class="col-action">
                      <button
                        type="button"
                        class="remove-row-btn"
                        :disabled="tabIndividualRows.length <= 1"
                        aria-label="Eliminar sesión"
                        title="Eliminar sesión"
                        @click="tabIndividualRows.splice(idx, 1); markDirty()"
                      >
                        ×
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <UiButton
              v-if="!isReadOnly"
              variant="secondary"
              class="btn-sm"
              @click="tabIndividualRows.push({ matricula: '', studentName: '', sessionDate: new Date().toISOString().slice(0, 10), reason: '', agreements: '', referred: false }); markDirty()"
            >
              + Agregar sesión individual
            </UiButton>
          </div>

          <!-- Pestaña 6: LISTA DE ASISTENCIA -->
          <div v-else-if="activeTabKey === 'lista_asistencia'" class="tab-panel">
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Matrícula</th>
                    <th>Estudiante</th>
                    <th class="col-num">S1</th>
                    <th class="col-num">S2</th>
                    <th class="col-num">S3</th>
                    <th class="col-num">S4</th>
                    <th class="col-num-cell">% Asistencia</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tabAttendanceRows" :key="row.listNumber">
                    <td class="col-num">{{ row.listNumber }}</td>
                    <td><input v-model="row.matricula" aria-label="Matrícula" class="cell-input" :disabled="isReadOnly" @input="markDirty" /></td>
                    <td><input v-model="row.studentName" aria-label="Nombre del alumno" class="cell-input" :disabled="isReadOnly" @input="markDirty" /></td>
                    <td class="col-num"><input v-model="row.s1" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td class="col-num"><input v-model="row.s2" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td class="col-num"><input v-model="row.s3" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td class="col-num"><input v-model="row.s4" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td class="col-num-cell"><strong>{{ calcAttendancePercent(row) }}%</strong></td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>
          <div
            v-if="!isReadOnly && ['anexo_14_trayectoria_academica', 'anexo_19a_mensual_tutor', 'lista_asistencia'].includes(activeTabKey)"
            class="tab-footer-actions"
          >
            <UiButton variant="secondary" class="btn-sm" @click="addRosterRow">
              + Agregar alumno
            </UiButton>
          </div>
        </UiCard>
      </div>

      <!-- Firma del tutor -->
      <div class="wb-block">
        <UiCard title="Validación y Firma del Tutor">
          <div class="sign-row">
            <UiField
              :model-value="signatureMode"
              label="Modalidad de firma"
              as="select"
              :options="SIGNATURE_MODE_OPTIONS"
              :disabled="isReadOnly"
              @update:model-value="(val) => { signatureMode = val as PlanTrabajoSignatureMode; markDirty() }"
            />
          </div>
          <div v-if="signatureMode === 'canvas' && !isReadOnly" class="canvas-wrap">
            <canvas
              ref="signatureCanvas"
              width="340"
              height="110"
              class="signature-canvas"
              @pointerdown="startDrawing"
              @pointermove="drawMove"
              @pointerup="endDrawing"
              @pointerleave="endDrawing"
            />
            <UiButton variant="secondary" class="btn-sm" @click="clearCanvas">Limpiar firma</UiButton>
          </div>
          <div v-if="signatureMode === 'image' && !isReadOnly">
            <input type="file" accept="image/png,image/jpeg,image/webp" @change="handleSignatureImageUpload" />
          </div>
          <img v-if="signatureDataUrl" :src="signatureDataUrl" alt="Firma del tutor" class="signature-img" />
          <label class="confirm-checkbox">
            <input v-model="tutorSignatureConfirmed" type="checkbox" :disabled="isReadOnly" @change="onSignatureToggle" />
            <span>
              Confirmo y firmo como Tutor: <strong>{{ header.tutorName }}</strong>
              <template v-if="tutorSignedAt"> ({{ tutorSignedAt }})</template>
            </span>
          </label>
        </UiCard>
      </div>
    </template>

    <!-- Diálogo de vista previa -->
    <UiDialog v-model="isPreviewOpen" :title="`Vista previa: ${activeTabMeta.label}`" class="compliance-preview-dialog">
      <div class="dialog-body">
        <UiAlert v-if="isTabDirty" tone="warning" title="Cambios sin guardar">
          <UiText>La vista previa y la exportación muestran la última versión guardada.</UiText>
        </UiAlert>
        <UiAlert v-if="previewError" tone="danger" title="No se pudo descargar"><UiText>{{ previewError }}</UiText></UiAlert>
        <DeliverablePreviewPane v-if="task" :task="task" :tab-key="activeTabKey" />
        <div class="dialog-actions">
          <UiButton variant="secondary" @click="isPreviewOpen = false">Cerrar</UiButton>
          <UiButton variant="primary" :loading="isExporting" @click="handleExport">Exportar .xlsx</UiButton>
        </div>
      </div>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.wb-block { margin-bottom: 1.25rem; }
.wb-block:last-child { margin-bottom: 0; }
.top-actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
.status-strip { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 0.75rem; margin-bottom: 1rem; }
.status-meta { display: flex; align-items: center; flex-wrap: wrap; gap: 0.5rem; }
.meta-code { font-family: monospace; font-size: 0.78rem; padding: 0.15rem 0.45rem; background-color: var(--color-gray-100, #f1f5f9); border-radius: 4px; }
.header-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 0.875rem; }
.sheet-tabs { display: flex; flex-wrap: wrap; gap: 0.375rem; padding-bottom: 0.75rem; margin-bottom: 1rem; border-bottom: 1px solid var(--color-border, #e2e8f0); }
.sheet-tab-btn { display: inline-flex; align-items: center; gap: 0.35rem; padding: 0.4rem 0.75rem; font-size: 0.8rem; font-weight: 500; border: 1px solid var(--color-border, #e2e8f0); border-radius: 6px; background-color: var(--color-gray-100, #f1f5f9); color: var(--color-text-secondary, #475569); cursor: pointer; }
.sheet-tab-btn.active { background-color: var(--color-primary, #1b396a); border-color: var(--color-primary, #1b396a); color: #ffffff; }
.tab-panel { display: flex; flex-direction: column; gap: 0.875rem; min-width: 0; }
.tab-footer-actions { margin-top: 0.75rem; display: flex; justify-content: flex-start; }
.table-wrap { width: 100%; overflow-x: auto; border: 1px solid var(--color-border, #e2e8f0); border-radius: 8px; }
.data-table { width: 100%; min-width: 780px; border-collapse: collapse; font-size: 0.82rem; background-color: var(--color-surface-white, #ffffff); }
.data-table th, .data-table td { border: 1px solid var(--color-border, #e2e8f0); padding: 0.45rem 0.5rem; vertical-align: middle; }
.data-table th { background-color: var(--color-bg-light, #f8fafc); color: var(--color-primary, #1b396a); font-weight: 700; white-space: nowrap; }
.data-table tr.row-alert { background-color: var(--color-danger-bg, #fef2f2); }
.col-num { width: 44px; min-width: 44px; text-align: center; font-weight: 600; }
.col-num-cell { min-width: 82px; width: 82px; text-align: center; }
.cell-input, .num-input { box-sizing: border-box; width: 100%; min-width: 115px; min-height: 34px; padding: 0.35rem 0.5rem; font-size: 0.82rem; border: 1px solid var(--input-border, #cbd5e1); border-radius: 5px; background-color: var(--input-bg, #ffffff); color: var(--color-text-primary, #0f172a); }
.cell-input.col-code { min-width: 105px; }
.cell-input.col-date { min-width: 140px; }
.cell-input.col-wide { min-width: 170px; }
.cell-input:disabled, .num-input:disabled { background-color: var(--color-bg-light, #f8fafc); color: var(--color-text-secondary, #475569); cursor: not-allowed; opacity: 0.9; }
.num-input { min-width: 68px; text-align: center; font-weight: 600; font-variant-numeric: tabular-nums; appearance: textfield; -moz-appearance: textfield; }
.num-input::-webkit-inner-spin-button, .num-input::-webkit-outer-spin-button { -webkit-appearance: none; margin: 0; }
.num-input.failing { color: var(--color-danger-strong, #dc2626); background-color: var(--color-danger-bg, #fef2f2); border-color: var(--color-danger, #ef4444); }
.text-danger { color: var(--color-danger-strong, #dc2626); }
.alert-pill { display: inline-block; margin-top: 0.2rem; font-size: 0.68rem; font-weight: 700; padding: 0.06rem 0.4rem; border-radius: 999px; background-color: var(--color-danger-badge, #fee2e2); color: var(--color-danger-text, #991b1b); }
.inc-pills { display: flex; flex-wrap: nowrap; gap: 0.25rem; min-width: 196px; }
.inc-btn { width: 26px; height: 26px; padding: 0; border-radius: 4px; border: 1px solid var(--color-border-medium, #cbd5e1); background: var(--color-surface-white, #ffffff); color: var(--color-text-primary, #1e293b); font-size: 0.74rem; font-weight: 700; cursor: pointer; }
.inc-btn.active { background-color: var(--color-primary, #1b396a); border-color: var(--color-primary, #1b396a); color: #ffffff; }
.inc-btn:disabled { opacity: 0.6; cursor: not-allowed; }
.tab-dirty-dot { color: #f59e0b; font-size: 0.7rem; }
.tab-check { font-weight: 700; }
.col-action { width: 40px; min-width: 40px; text-align: center; }
.remove-row-btn { width: 28px; height: 28px; padding: 0; border: 1px solid var(--color-border, #e2e8f0); border-radius: 4px; background: transparent; color: var(--color-text-secondary, #64748b); font-size: 1rem; line-height: 1; cursor: pointer; }
.remove-row-btn:hover:not(:disabled) { color: var(--color-danger-strong, #dc2626); border-color: var(--color-danger, #ef4444); background: var(--color-danger-bg, #fef2f2); }
.remove-row-btn:disabled { opacity: 0.35; cursor: not-allowed; }
.sign-row { max-width: 340px; margin-bottom: 0.75rem; }
.canvas-wrap { display: flex; flex-direction: column; gap: 0.5rem; margin-bottom: 0.75rem; }
.signature-canvas { border: 1px dashed var(--color-border-medium, #94a3b8); border-radius: 6px; background: #ffffff; touch-action: none; max-width: 100%; }
.signature-img { max-height: 70px; max-width: 220px; border: 1px solid var(--color-border, #e2e8f0); border-radius: 4px; background: #ffffff; padding: 0.25rem; margin-bottom: 0.5rem; display: block; }
.confirm-checkbox { display: flex; align-items: center; gap: 0.5rem; font-size: 0.85rem; cursor: pointer; }
.dialog-body { display: flex; flex-direction: column; gap: 1rem; }
.dialog-actions { display: flex; justify-content: flex-end; align-items: center; gap: 0.5rem; flex-wrap: wrap; }
.dialog-actions { justify-content: flex-end; }
.btn-sm { padding: 0.3rem 0.7rem; font-size: 0.8125rem; width: fit-content; }
</style>
