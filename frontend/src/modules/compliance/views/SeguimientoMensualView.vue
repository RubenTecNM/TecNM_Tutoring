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
  periodLabel: '',
  monthLabel: '',
  groupName: '',
  career: '',
  shift: '',
})

// Firma del tutor
const tutorSignatureConfirmed = ref(false)
const tutorSignedAt = ref<string | undefined>(undefined)
const signatureMode = ref<PlanTrabajoSignatureMode>('name_confirmation')
const signatureDataUrl = ref<string | undefined>(undefined)
const signatureCanvas = ref<HTMLCanvasElement | null>(null)
const isDrawing = ref(false)

function buildEmptyTab15Rows() {
  return Array.from({ length: 7 }, (_, idx) => ({
    rowNumber: idx + 1,
    subjectName: '',
    topics: ['', '', '', '', '', '', '', ''],
    observations: '',
  }))
}

// Estado por pestaña
const tab14Rows = ref<{ listNumber: number; matricula: string; studentName: string; incidences: Anexo14IncidenceCode[]; notes: string }[]>([])
const tab14Observations = ref('')

const tab15Rows = ref(buildEmptyTab15Rows())

const tabReprobRows = ref([
  {
    claveMateria: '',
    subjectName: '',
    enrolled: '0',
    failed: '0',
    failedUnits: '',
    preventiveAction: '',
  },
])

const tab19ARows = ref<{ listNumber: number; studentName: string; groupCount: string; individualCount: string; referredCount: string; referredArea: string }[]>([])
const tab19AObservations = ref('')

interface IndividualSessionRow {
  matricula: string
  studentName: string
  sessionDate: string
  reason: string
  attention: string
  referred: boolean
  referredArea: string
  agreements: string
  outcome: '' | 'favorable' | 'unfavorable'
}

const OUTCOME_OPTIONS = [
  { value: '', label: 'Sin definir' },
  { value: 'favorable', label: 'Favorable' },
  { value: 'unfavorable', label: 'No favorable' },
]

const tabIndividualRows = ref<IndividualSessionRow[]>([
  {
    matricula: '',
    studentName: '',
    sessionDate: new Date().toISOString().slice(0, 10),
    reason: '',
    attention: '',
    referred: false,
    referredArea: '',
    agreements: '',
    outcome: '',
  },
])
const individualSearch = ref('')
const selectedRosterStudent = ref('')

const rosterControlSet = computed(() =>
  new Set((task.value?.groupStudents ?? []).map((s) => s.controlNumber.trim().toUpperCase()).filter(Boolean)),
)

const filteredRosterForIndividual = computed(() => {
  const q = individualSearch.value.trim().toLocaleLowerCase('es-MX')
  const roster = [...(task.value?.groupStudents ?? [])].sort((a, b) =>
    a.fullName.localeCompare(b.fullName, 'es', { sensitivity: 'base' }),
  )
  if (!q) return roster
  return roster.filter((s) =>
    `${s.controlNumber} ${s.fullName}`.toLocaleLowerCase('es-MX').includes(q),
  )
})

const filteredIndividualRows = computed(() => {
  const q = individualSearch.value.trim().toLocaleLowerCase('es-MX')
  return tabIndividualRows.value
    .map((row, originalIndex) => ({ row, originalIndex }))
    .filter(({ row }) =>
      !q || `${row.matricula} ${row.studentName} ${row.reason} ${row.agreements}`.toLocaleLowerCase('es-MX').includes(q),
    )
})

const pendingSuggestedSessions = computed(() => {
  const suggestions = task.value?.suggestedIndividualSessions ?? []
  return suggestions.filter((sug) => !tabIndividualRows.value.some((r) =>
    (sug.matricula && r.matricula.trim().toUpperCase() === sug.matricula.trim().toUpperCase())
    || (sug.studentName && r.studentName.trim().toLocaleLowerCase('es-MX') === sug.studentName.trim().toLocaleLowerCase('es-MX')),
  ))
})

function isIndividualStudentLocked(row: IndividualSessionRow): boolean {
  const ctrl = row.matricula.trim().toUpperCase()
  return ctrl.length > 0 && rosterControlSet.value.has(ctrl)
}

function addIndividualSessionForRoster(controlNumber?: string): void {
  if (isReadOnly.value) return
  const ctrl = (controlNumber ?? selectedRosterStudent.value).trim()
  const found = (task.value?.groupStudents ?? []).find(
    (s) => s.controlNumber.trim().toUpperCase() === ctrl.toUpperCase(),
  )
  const newRow: IndividualSessionRow = {
    matricula: found?.controlNumber ?? '',
    studentName: found?.fullName ?? '',
    sessionDate: new Date().toISOString().slice(0, 10),
    reason: '',
    attention: '',
    referred: false,
    referredArea: '',
    agreements: '',
    outcome: '',
  }
  if (
    tabIndividualRows.value.length === 1
    && !toText(tabIndividualRows.value[0].matricula)
    && !toText(tabIndividualRows.value[0].studentName)
    && !toText(tabIndividualRows.value[0].reason)
  ) {
    tabIndividualRows.value[0] = newRow
  } else {
    tabIndividualRows.value.push(newRow)
  }
  selectedRosterStudent.value = ''
  markDirty()
}

function importSuggestedSessions(onlyOne?: { matricula: string; studentName: string; sessionDate: string; reason: string; referredArea: string; referred: boolean }): void {
  if (isReadOnly.value) return
  const list = onlyOne ? [onlyOne] : pendingSuggestedSessions.value
  if (!list.length) return
  const hasSingleBlank =
    tabIndividualRows.value.length === 1
    && !toText(tabIndividualRows.value[0].matricula)
    && !toText(tabIndividualRows.value[0].studentName)
    && !toText(tabIndividualRows.value[0].reason)
  if (hasSingleBlank) tabIndividualRows.value = []

  for (const sug of list) {
    tabIndividualRows.value.push({
      matricula: sug.matricula,
      studentName: sug.studentName,
      sessionDate: sug.sessionDate || new Date().toISOString().slice(0, 10),
      reason: sug.reason,
      attention: '',
      referred: sug.referred,
      referredArea: sug.referredArea,
      agreements: '',
      outcome: '',
    })
  }
  markDirty()
}

interface AttendanceSessionDef {
  date: string
}

interface AttendanceStudentRow {
  listNumber: number
  matricula: string
  studentName: string
  sessions: boolean[]
}

const tabAttendanceSessions = ref<AttendanceSessionDef[]>([
  { date: '' },
  { date: '' },
  { date: '' },
  { date: '' },
])
const tabAttendanceRows = ref<AttendanceStudentRow[]>([])

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const isRealWorkbook = computed(() => Boolean(task.value && isPersistedTask(task.value.id)))
const isSubmitted = computed(() => isRealWorkbook.value && task.value?.status !== 'Pending')
const isReadOnly = computed(() => isAdmin.value || isSubmitted.value)
const canReview = computed(() => isAdmin.value && isSubmitted.value && !task.value?.reviewedAt)
const readOnlyReason = computed(() => {
  if (isAdmin.value) return 'Vista de consulta para Coordinación (solo lectura). Puedes previsualizar, exportar .xlsx o marcar como revisado.'
  if (isSubmitted.value) return 'Este libro mensual ya fue entregado y se encuentra en modo solo lectura.'
  return ''
})
let defaultHeader = { ...header.value }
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

function calcAttendancePercent(row: AttendanceStudentRow): number {
  const total = tabAttendanceSessions.value.length
  if (total <= 0) return 0
  const present = row.sessions.slice(0, total).filter(Boolean).length
  return Math.round((present / total) * 100)
}

function addAttendanceSession(): void {
  if (isReadOnly.value || tabAttendanceSessions.value.length >= 20) return
  tabAttendanceSessions.value.push({ date: '' })
  tabAttendanceRows.value.forEach((row) => {
    row.sessions.push(true)
  })
  markDirty()
}

function removeAttendanceSession(idx: number): void {
  if (isReadOnly.value || tabAttendanceSessions.value.length <= 1) return
  tabAttendanceSessions.value.splice(idx, 1)
  tabAttendanceRows.value.forEach((row) => {
    row.sessions.splice(idx, 1)
  })
  markDirty()
}

function addTab15Subject(): void {
  if (isReadOnly.value || tab15Rows.value.length >= 20) return
  tab15Rows.value.push({
    rowNumber: tab15Rows.value.length + 1,
    subjectName: '',
    topics: ['', '', '', '', '', '', '', ''],
    observations: '',
  })
  markDirty()
}

function removeTab15Subject(idx: number): void {
  if (isReadOnly.value || tab15Rows.value.length <= 1) return
  tab15Rows.value.splice(idx, 1)
  tab15Rows.value.forEach((r, i) => {
    r.rowNumber = i + 1
  })
  markDirty()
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
      return {
        ...common,
        sessions: tabAttendanceSessions.value.map((s) => ({ date: toText(s.date) })),
        rows: tabAttendanceRows.value.map((r, idx) => ({
          listNumber: idx + 1,
          matricula: toText(r.matricula),
          studentName: toText(r.studentName),
          sessions: tabAttendanceSessions.value.map((_, sIdx) => Boolean(r.sessions[sIdx])),
        })),
      }
  }
}

function hydrateTabFromTask(loadedTask: DeliverableTask, tabKey: SeguimientoMensualTabKey): void {
  const tabsMap = (loadedTask.formPayload?.tabs as Record<string, Record<string, unknown>> | undefined) ?? {}
  const saved = tabsMap[tabKey] ?? {}
  const savedHeader = (saved.header as Partial<typeof defaultHeader> | undefined) ?? {}

  header.value = {
    tutorName: defaultHeader.tutorName || savedHeader.tutorName || '',
    periodLabel: defaultHeader.periodLabel || savedHeader.periodLabel || '',
    monthLabel: defaultHeader.monthLabel || savedHeader.monthLabel || '',
    groupName: defaultHeader.groupName || savedHeader.groupName || '',
    career: defaultHeader.career || savedHeader.career || '',
    shift: defaultHeader.shift || savedHeader.shift || '',
  }
  const signature = saved.signature as Record<string, unknown> | undefined
  tutorSignatureConfirmed.value = signature?.confirmed === true
  tutorSignedAt.value = signature?.signedAt as string | undefined
  signatureMode.value = (signature?.mode as PlanTrabajoSignatureMode | undefined) ?? 'name_confirmation'
  signatureDataUrl.value = signature?.dataUrl as string | undefined
  const readRows = <T,>(fallback: T[]): T[] => Array.isArray(saved.rows)
    ? structuredClone(toRaw(saved.rows)) as T[]
    : structuredClone(fallback)

  const groupRoster = loadedTask.groupStudents ?? []
  const groupSubjects = loadedTask.groupSubjects ?? []

  if (tabKey === 'anexo_14_trayectoria_academica') {
    const realTab14 = groupRoster.map((s, idx) => ({
      listNumber: idx + 1,
      matricula: s.controlNumber,
      studentName: s.fullName,
      incidences: [] as Anexo14IncidenceCode[],
      notes: '',
    }))
    tab14Rows.value = readRows(realTab14)
    tab14Observations.value = toText(saved.observations as string)
  } else if (tabKey === 'anexo_15_desempeno_acad') {
    const prefilledTab15 = groupSubjects.length > 0
      ? groupSubjects.map((s, idx) => ({
          rowNumber: idx + 1,
          subjectName: s.subjectName,
          topics: ['', '', '', '', '', '', '', ''],
          observations: '',
        }))
      : buildEmptyTab15Rows()
    tab15Rows.value = readRows(prefilledTab15).map((row, idx) => ({
      rowNumber: idx + 1,
      subjectName: toText(row.subjectName),
      topics: Array.from({ length: 8 }, (_, i) => toText(row.topics?.[i])),
      observations: toText(row.observations),
    }))
  } else if (tabKey === 'seguimiento_ind_reprob') {
    const prefilledReprob = groupSubjects.length > 0
      ? groupSubjects.map((s) => ({
          claveMateria: s.subjectCode,
          subjectName: s.subjectName,
          enrolled: String(groupRoster.length),
          failed: '0',
          failedUnits: '',
          preventiveAction: '',
        }))
      : [{ claveMateria: '', subjectName: '', enrolled: '0', failed: '0', failedUnits: '', preventiveAction: '' }]
    tabReprobRows.value = readRows(prefilledReprob)
  } else if (tabKey === 'anexo_19a_mensual_tutor') {
    const realTab19A = groupRoster.map((s, idx) => ({
      listNumber: idx + 1,
      studentName: s.fullName,
      groupCount: '',
      individualCount: '',
      referredCount: '',
      referredArea: '',
    }))
    tab19ARows.value = readRows(realTab19A)
    tab19AObservations.value = toText(saved.observations as string)
  } else if (tabKey === 'seguimiento_individual') {
    const emptyIndividual: IndividualSessionRow[] = [{
      matricula: '',
      studentName: '',
      sessionDate: new Date().toISOString().slice(0, 10),
      reason: '',
      attention: '',
      referred: false,
      referredArea: '',
      agreements: '',
      outcome: '',
    }]
    if (Array.isArray(saved.rows) && saved.rows.length > 0) {
      tabIndividualRows.value = (saved.rows as Record<string, unknown>[]).map((r) => ({
        matricula: toText(r.matricula as string),
        studentName: toText(r.studentName as string),
        sessionDate: toText(r.sessionDate as string) || new Date().toISOString().slice(0, 10),
        reason: toText(r.reason as string),
        attention: toText(r.attention as string),
        referred: r.referred === true,
        referredArea: toText(r.referredArea as string),
        agreements: toText(r.agreements as string),
        outcome: (r.outcome === 'favorable' || r.outcome === 'unfavorable') ? r.outcome : '',
      }))
    } else {
      tabIndividualRows.value = emptyIndividual
    }
  } else if (tabKey === 'lista_asistencia') {
    const savedSessions = Array.isArray(saved.sessions) && saved.sessions.length > 0
      ? (saved.sessions as { date?: string }[]).map((s) => ({ date: toText(s?.date) }))
      : [{ date: '' }, { date: '' }, { date: '' }, { date: '' }]
    tabAttendanceSessions.value = savedSessions

    if (Array.isArray(saved.rows) && saved.rows.length > 0) {
      tabAttendanceRows.value = (saved.rows as Record<string, unknown>[]).map((r, idx) => {
        const marks = Array.isArray(r.sessions)
          ? savedSessions.map((_, sIdx) => Boolean((r.sessions as unknown[])[sIdx]))
          : savedSessions.map((_, sIdx) => Boolean(r[`s${sIdx + 1}`] ?? true))
        return {
          listNumber: idx + 1,
          matricula: toText(r.matricula as string),
          studentName: toText(r.studentName as string),
          sessions: marks,
        }
      })
    } else {
      tabAttendanceRows.value = groupRoster.map((s, idx) => ({
        listNumber: idx + 1,
        matricula: s.controlNumber,
        studentName: s.fullName,
        sessions: savedSessions.map(() => true),
      }))
    }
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
    const rawMonth = month
      ? new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' }).format(Date.UTC(2000, month - 1))
      : ''
    defaultHeader = {
      tutorName: String(pre.docente_nombre ?? currentUser.value?.name ?? 'Docente Tutor'),
      periodLabel: String(pre.periodo ?? `Periodo ${loaded.periodoId}`),
      monthLabel: rawMonth ? rawMonth.charAt(0).toUpperCase() + rawMonth.slice(1) : '',
      groupName: String(pre.grupo ?? ''),
      career: String(pre.carrera ?? ''),
      shift: String(pre.turno ?? ''),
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
      listNumber: tabAttendanceRows.value.length + 1,
      matricula: '',
      studentName: '',
      sessions: tabAttendanceSessions.value.map(() => false),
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
            <UiField v-model="header.monthLabel" label="Mes" :disabled="true" />
            <UiField v-model="header.groupName" label="Grupo" :disabled="isReadOnly || Boolean(task?.prefilledData?.grupo)" @update:model-value="markDirty" />
            <UiField v-model="header.career" label="Carrera" :disabled="isReadOnly || Boolean(task?.prefilledData?.carrera)" @update:model-value="markDirty" />
            <UiField v-model="header.shift" label="Turno" :disabled="isReadOnly || Boolean(task?.prefilledData?.turno)" @update:model-value="markDirty" />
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
                    <th v-if="!isReadOnly" class="col-action" aria-label="Acciones" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, rIdx) in tab15Rows" :key="row.rowNumber" :class="{ 'row-alert': isRow15Alert(row.topics) }">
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
                    <td v-if="!isReadOnly" class="col-action">
                      <button
                        type="button"
                        class="remove-row-btn"
                        :disabled="tab15Rows.length <= 1"
                        aria-label="Eliminar asignatura"
                        title="Eliminar asignatura"
                        @click="removeTab15Subject(rIdx)"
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
              :disabled="tab15Rows.length >= 20"
              @click="addTab15Subject"
            >
              + Agregar asignatura
            </UiButton>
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
            <div class="individual-toolbar">
              <div class="individual-search-group">
                <input
                  v-model="individualSearch"
                  type="search"
                  class="cell-input individual-search-input"
                  placeholder="Buscar alumno por matrícula o nombre (Apellido Paterno Apellido Materno Nombre)..."
                  aria-label="Buscar alumno en seguimiento individual"
                />
                <button
                  v-if="individualSearch"
                  type="button"
                  class="remove-sess-btn"
                  title="Limpiar búsqueda"
                  @click="individualSearch = ''"
                >
                  ×
                </button>
              </div>
              <div v-if="!isReadOnly" class="individual-quick-add">
                <select
                  v-model="selectedRosterStudent"
                  class="cell-input roster-select"
                  aria-label="Seleccionar alumno del padrón"
                >
                  <option value="">Seleccionar alumno del padrón ({{ filteredRosterForIndividual.length }})...</option>
                  <option
                    v-for="stu in filteredRosterForIndividual"
                    :key="stu.controlNumber"
                    :value="stu.controlNumber"
                  >
                    {{ stu.controlNumber }} · {{ stu.fullName }}
                  </option>
                </select>
                <UiButton
                  variant="secondary"
                  class="btn-sm"
                  :disabled="!selectedRosterStudent"
                  @click="addIndividualSessionForRoster()"
                >
                  + Agregar ficha del alumno
                </UiButton>
                <UiButton
                  variant="secondary"
                  class="btn-sm"
                  :loading="isExporting"
                  @click="handleExport"
                >
                  Exportar fichas (.xlsx)
                </UiButton>
              </div>
            </div>

            <div v-if="!isReadOnly && pendingSuggestedSessions.length > 0" class="suggestions-banner">
              <div class="suggestions-head">
                <strong>Se detectaron {{ pendingSuggestedSessions.length }} atenciones/canalizaciones en otros anexos de este mes:</strong>
                <UiButton variant="primary" class="btn-sm" @click="importSuggestedSessions()">
                  Importar todas ({{ pendingSuggestedSessions.length }})
                </UiButton>
              </div>
              <div class="suggestions-list">
                <div
                  v-for="(sug, sIdx) in pendingSuggestedSessions"
                  :key="`sug-${sIdx}`"
                  class="suggestion-chip"
                >
                  <span>
                    <strong>{{ sug.sourceLabel }}</strong> · {{ sug.matricula ? `${sug.matricula} · ` : '' }}{{ sug.studentName }}
                    <small v-if="sug.referredArea"> ({{ sug.referredArea }})</small>
                  </span>
                  <button
                    type="button"
                    class="import-one-btn"
                    @click="importSuggestedSessions(sug)"
                  >
                    + Agregar
                  </button>
                </div>
              </div>
            </div>

            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>Matrícula</th>
                    <th>Estudiante</th>
                    <th>Fecha</th>
                    <th>1. Problemática identificada</th>
                    <th>2. Atención otorgada</th>
                    <th>3. Canalizado</th>
                    <th>Área canalizada</th>
                    <th>4. Seguimiento / Acuerdos</th>
                    <th>5. Resultado</th>
                    <th v-if="!isReadOnly" class="col-action" aria-label="Acciones" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="{ row, originalIndex } in filteredIndividualRows" :key="originalIndex">
                    <td>
                      <input
                        :value="row.matricula"
                        type="text"
                        class="cell-input col-code"
                        :disabled="isReadOnly || isIndividualStudentLocked(row)"
                        @input="updateStringField(row, 'matricula', $event)"
                      />
                    </td>
                    <td>
                      <input
                        :value="row.studentName"
                        type="text"
                        class="cell-input col-wide"
                        :disabled="isReadOnly || isIndividualStudentLocked(row)"
                        @input="updateStringField(row, 'studentName', $event)"
                      />
                    </td>
                    <td><input :value="row.sessionDate" type="date" class="cell-input col-date" :disabled="isReadOnly" @input="updateStringField(row, 'sessionDate', $event)" /></td>
                    <td><input :value="row.reason" type="text" class="cell-input col-wide" placeholder="Problemática..." :disabled="isReadOnly" @input="updateStringField(row, 'reason', $event)" /></td>
                    <td><input :value="row.attention" type="text" class="cell-input col-wide" placeholder="Atención otorgada..." :disabled="isReadOnly" @input="updateStringField(row, 'attention', $event)" /></td>
                    <td class="col-num"><input v-model="row.referred" type="checkbox" :disabled="isReadOnly" @change="markDirty" /></td>
                    <td>
                      <select :value="row.referredArea" class="cell-input" :disabled="isReadOnly || !row.referred" @change="updateStringField(row, 'referredArea', $event)">
                        <option v-for="area in REFERRED_AREAS" :key="area" :value="area">{{ area || 'Ninguna' }}</option>
                      </select>
                    </td>
                    <td><input :value="row.agreements" type="text" class="cell-input col-wide" placeholder="Seguimiento..." :disabled="isReadOnly" @input="updateStringField(row, 'agreements', $event)" /></td>
                    <td>
                      <select :value="row.outcome" class="cell-input" :disabled="isReadOnly" @change="updateStringField(row, 'outcome', $event)">
                        <option v-for="opt in OUTCOME_OPTIONS" :key="opt.value" :value="opt.value">{{ opt.label }}</option>
                      </select>
                    </td>
                    <td v-if="!isReadOnly" class="col-action">
                      <button
                        type="button"
                        class="remove-row-btn"
                        :disabled="tabIndividualRows.length <= 1"
                        aria-label="Eliminar sesión"
                        title="Eliminar sesión"
                        @click="tabIndividualRows.splice(originalIndex, 1); markDirty()"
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
              @click="addIndividualSessionForRoster('')"
            >
              + Agregar sesión individual manual
            </UiButton>
          </div>

          <!-- Pestaña 6: LISTA DE ASISTENCIA -->
          <div v-else-if="activeTabKey === 'lista_asistencia'" class="tab-panel">
            <div v-if="!isReadOnly" class="attendance-toolbar">
              <span class="attendance-hint">Sesiones del mes: <strong>{{ tabAttendanceSessions.length }}</strong> (captura la fecha en cada columna)</span>
              <UiButton
                variant="secondary"
                class="btn-sm"
                :disabled="tabAttendanceSessions.length >= 20"
                @click="addAttendanceSession"
              >
                + Agregar sesión
              </UiButton>
            </div>
            <div class="table-wrap attendance-table-wrap">
              <table class="data-table attendance-table">
                <thead>
                  <tr>
                    <th class="att-sticky att-col-num">#</th>
                    <th class="att-sticky att-col-ctrl">Matrícula</th>
                    <th class="att-sticky att-col-name">Estudiante</th>
                    <th v-for="(sess, sIdx) in tabAttendanceSessions" :key="`sess-h-${sIdx}`" class="col-sess-head">
                      <div class="sess-head-top">
                        <span>S{{ sIdx + 1 }}</span>
                        <button
                          v-if="!isReadOnly && tabAttendanceSessions.length > 1"
                          type="button"
                          class="remove-sess-btn"
                          :title="`Quitar sesión ${sIdx + 1}`"
                          @click="removeAttendanceSession(sIdx)"
                        >
                          ×
                        </button>
                      </div>
                      <input
                        v-model="sess.date"
                        type="date"
                        class="sess-date-input"
                        :disabled="isReadOnly"
                        :aria-label="`Fecha sesión ${sIdx + 1}`"
                        @change="markDirty"
                      />
                    </th>
                    <th class="att-col-pct">% Asistencia</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tabAttendanceRows" :key="row.listNumber">
                    <td class="col-num att-sticky att-col-num">{{ row.listNumber }}</td>
                    <td class="att-sticky att-col-ctrl">
                      <input v-model="row.matricula" aria-label="Matrícula" class="cell-input att-input-ctrl" :disabled="isReadOnly" @input="markDirty" />
                    </td>
                    <td class="att-sticky att-col-name">
                      <input v-model="row.studentName" aria-label="Nombre del alumno" class="cell-input att-input-name" :disabled="isReadOnly" @input="markDirty" />
                    </td>
                    <td v-for="(_, sIdx) in tabAttendanceSessions" :key="`att-${row.listNumber}-${sIdx}`" class="att-col-sess">
                      <input
                        v-model="row.sessions[sIdx]"
                        type="checkbox"
                        :disabled="isReadOnly"
                        :aria-label="`Asistencia fila ${row.listNumber} sesión ${sIdx + 1}`"
                        @change="markDirty"
                      />
                    </td>
                    <td class="att-col-pct"><strong>{{ calcAttendancePercent(row) }}%</strong></td>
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
.attendance-toolbar { display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; flex-wrap: wrap; margin-bottom: 0.5rem; }
.attendance-hint { font-size: 0.82rem; color: var(--color-text-muted, #64748b); }
.attendance-table-wrap { position: relative; max-width: 100%; overflow-x: auto; }
.attendance-table { width: max-content; min-width: 100%; border-collapse: separate; border-spacing: 0; }
.attendance-table th, .attendance-table td { border-top: 0; border-left: 0; border-right: 1px solid var(--color-border, #e2e8f0); border-bottom: 1px solid var(--color-border, #e2e8f0); }
.attendance-table .att-sticky { position: sticky; z-index: 2; background-color: var(--color-surface-white, #ffffff); }
.attendance-table thead th.att-sticky { z-index: 4; background-color: var(--color-bg-light, #f8fafc); }
.attendance-table .att-col-num { left: 0; width: 44px; min-width: 44px; max-width: 44px; text-align: center; }
.attendance-table .att-col-ctrl { left: 44px; width: 132px; min-width: 132px; max-width: 132px; }
.attendance-table .att-col-name { left: 176px; width: 260px; min-width: 260px; max-width: 280px; box-shadow: 2px 0 6px -2px rgba(15, 23, 42, 0.16); }
.att-input-ctrl { min-width: 112px; font-family: monospace; }
.att-input-name { min-width: 240px; }
.col-sess-head { width: 114px; min-width: 114px; max-width: 118px; text-align: center; padding: 0.35rem 0.35rem !important; }
.att-col-sess { width: 114px; min-width: 114px; max-width: 118px; text-align: center; }
.att-col-pct { width: 98px; min-width: 98px; text-align: center; white-space: nowrap; }
.sess-head-top { display: flex; align-items: center; justify-content: center; gap: 0.3rem; margin-bottom: 0.2rem; }
.remove-sess-btn { border: 1px solid var(--color-border, #cbd5e1); background: transparent; color: #dc2626; border-radius: 4px; width: 1.3rem; height: 1.3rem; line-height: 1; cursor: pointer; font-size: 0.85rem; }
.sess-date-input { box-sizing: border-box; width: 102px; font-size: 0.72rem; padding: 0.14rem 0.2rem; border: 1px solid var(--color-border, #cbd5e1); border-radius: 4px; background: var(--input-bg, #ffffff); color: inherit; }
.individual-toolbar { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.65rem; }
.individual-search-group { display: flex; align-items: center; gap: 0.35rem; flex: 1 1 260px; min-width: 0; }
.individual-search-input { flex: 1; min-width: 200px; }
.individual-quick-add { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; }
.roster-select { min-width: 240px; max-width: 340px; }
.suggestions-banner { display: flex; flex-direction: column; gap: 0.5rem; padding: 0.75rem 0.9rem; border-radius: 8px; border: 1px solid var(--color-info-border, #93c5fd); background: var(--color-info-bg, rgba(59, 130, 246, 0.08)); }
.suggestions-head { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 0.5rem; font-size: 0.84rem; }
.suggestions-list { display: flex; flex-wrap: wrap; gap: 0.45rem; }
.suggestion-chip { display: inline-flex; align-items: center; gap: 0.45rem; padding: 0.25rem 0.55rem; border-radius: 999px; border: 1px solid var(--color-border, #cbd5e1); background: var(--color-surface-white, #ffffff); font-size: 0.78rem; }
.import-one-btn { border: none; background: var(--color-primary, #1b396a); color: #ffffff; border-radius: 999px; padding: 0.12rem 0.5rem; font-size: 0.72rem; cursor: pointer; }
</style>
