<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { getAcademicPeriods, selectAcademicPeriod, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { UiAlert, UiBadge, UiBasePage, UiButton, UiCard, UiDialog, UiText, UiToggle } from '../../../shared/components'
import { tutorRosterApi } from '../api/tutorRosterApi'
import AdminBackupsPanel from '../components/AdminBackupsPanel.vue'
import DigitalSignatureCard from '../components/DigitalSignatureCard.vue'
import type {
  CoordinatorTutorRosterResponse,
  GroupStudentRow,
  GroupSubjectRow,
  PendingUserRosterItem,
  RosterImportResponse,
  TutorOwnRosterResponse,
  TutorRosterItem,
} from '../types/tutorRoster'

const COORDINATOR_CAREER_OPTIONS = [
  'Informática',
  'Industrial',
  'Electrónica',
  'Energías Renovables',
  'Mecánica',
  'Gestión Empresarial',
  'Mecatrónica',
] as const

const SINGLE_GROUP_LABEL = 'Único'

interface ManualTutorRow {
  rowKey: string
  source: 'pending' | 'authorized' | 'manual'
  userId: string | null
  assignmentId: string | null
  email: string
  fullName: string
  careerName: string
  shift: 'Matutino' | 'Vespertino'
  group: string
  hasMultipleGroups: boolean
  semester: number
}

const currentUser = ref<UserResponse | null>(null)
const periods = ref<AcademicPeriod[]>([])
const selectedPeriodId = ref<number>(0)

const isLoading = ref(false)
const isSubmitting = ref(false)
const busyRowKey = ref('')
const errorMessage = ref('')
const successMessage = ref('')
const importSummary = ref<RosterImportResponse | null>(null)

const coordinatorData = ref<CoordinatorTutorRosterResponse | null>(null)
const tutorData = ref<TutorOwnRosterResponse | null>(null)

const REJECTION_REASON_PRESETS = [
  'No pertenece al área',
  'Cuenta duplicada',
  'Pendiente de validación institucional',
  'Otro motivo',
] as const

const MANUAL_PAGE_SIZE = 5
const AUTHORIZED_PAGE_SIZE = 10

const fileInputRef = ref<HTMLInputElement | null>(null)
const manualSectionRef = ref<HTMLElement | null>(null)
const activeBottomTab = ref<'authorized' | 'pending' | 'rejections'>('authorized')
const focusedRowKey = ref('')
const manualRows = ref<ManualTutorRow[]>([])
const manualSearch = ref('')
const rosterSearch = ref('')
const manualPage = ref(1)
const authorizedPage = ref(1)
let manualRowSeq = 0

// Modal de rechazo / baja de solicitud pendiente con motivo
const isRejectDialogOpen = ref(false)
const rejectTarget = ref<{ userId: string; fullName: string; email: string; rowKey?: string } | null>(null)
const rejectPreset = ref<string>(REJECTION_REASON_PRESETS[0])
const rejectCustomReason = ref('')

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const activeWindow = computed(() =>
  isAdmin.value ? coordinatorData.value?.editWindow ?? null : tutorData.value?.editWindow ?? null,
)
const isEditable = computed(() => Boolean(activeWindow.value?.isEditable))
const careers = computed(() =>
  isAdmin.value ? coordinatorData.value?.careers ?? [] : tutorData.value?.careers ?? [],
)
const allowedSemesters = computed<number[]>(() => {
  const fromApi = isAdmin.value
    ? coordinatorData.value?.allowedSemesters
    : tutorData.value?.allowedSemesters
  return fromApi?.length ? fromApi : [2, 4, 6, 8, 10]
})
const semesterParityLabel = computed(() => {
  const parity = isAdmin.value
    ? coordinatorData.value?.semesterParity
    : tutorData.value?.semesterParity
  return parity === 'odd'
    ? `Semestres impares (${allowedSemesters.value.join(', ')})`
    : `Semestres pares (${allowedSemesters.value.join(', ')})`
})
const pendingUsers = computed(() =>
  [...(coordinatorData.value?.pendingUsers ?? [])].sort((a, b) =>
    a.fullName.localeCompare(b.fullName, 'es', { sensitivity: 'base' })
    || a.email.localeCompare(b.email, 'es', { sensitivity: 'base' }),
  ),
)
const rejectionHistory = computed(() => coordinatorData.value?.rejectionHistory ?? [])
const authorizedTutors = computed(() =>
  [...(coordinatorData.value?.tutors ?? [])].sort((a, b) =>
    a.fullName.localeCompare(b.fullName, 'es', { sensitivity: 'base' })
    || a.email.localeCompare(b.email, 'es', { sensitivity: 'base' }),
  ),
)
const resetStatus = computed(() => coordinatorData.value?.resetStatus ?? null)

const filteredManualRows = computed(() => {
  const q = normalizeTextKey(manualSearch.value)
  if (!q) return manualRows.value
  return manualRows.value.filter(row =>
    normalizeTextKey(`${row.fullName} ${row.email} ${row.careerName} ${row.group}`).includes(q),
  )
})

const filteredAuthorizedTutors = computed(() => {
  const q = normalizeTextKey(rosterSearch.value)
  if (!q) return authorizedTutors.value
  return authorizedTutors.value.filter(item =>
    normalizeTextKey(`${item.fullName} ${item.email} ${item.teacherKey} ${item.careerName} ${item.group}`).includes(q),
  )
})

const filteredPendingUsers = computed(() => {
  const q = normalizeTextKey(rosterSearch.value)
  if (!q) return pendingUsers.value
  return pendingUsers.value.filter(item =>
    normalizeTextKey(`${item.fullName} ${item.email}`).includes(q),
  )
})

const filteredRejectionHistory = computed(() => {
  const q = normalizeTextKey(rosterSearch.value)
  if (!q) return rejectionHistory.value
  return rejectionHistory.value.filter(item =>
    normalizeTextKey(`${item.fullName} ${item.email} ${item.reason} ${item.rejectedBy}`).includes(q),
  )
})

const manualTotalPages = computed(() => Math.max(1, Math.ceil(filteredManualRows.value.length / MANUAL_PAGE_SIZE)))
const paginatedManualRows = computed(() =>
  filteredManualRows.value.slice((manualPage.value - 1) * MANUAL_PAGE_SIZE, manualPage.value * MANUAL_PAGE_SIZE),
)

const authorizedTotalPages = computed(() => Math.max(1, Math.ceil(filteredAuthorizedTutors.value.length / AUTHORIZED_PAGE_SIZE)))
const paginatedAuthorizedTutors = computed(() =>
  filteredAuthorizedTutors.value.slice(
    (authorizedPage.value - 1) * AUTHORIZED_PAGE_SIZE,
    authorizedPage.value * AUTHORIZED_PAGE_SIZE,
  ),
)

watch(manualTotalPages, nextTotal => {
  if (manualPage.value > nextTotal) manualPage.value = nextTotal
})

watch(authorizedTotalPages, nextTotal => {
  if (authorizedPage.value > nextTotal) authorizedPage.value = nextTotal
})

watch(manualSearch, () => {
  manualPage.value = 1
})

watch(rosterSearch, () => {
  authorizedPage.value = 1
})

watch(activeBottomTab, () => {
  authorizedPage.value = 1
})

function goToManualPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > manualTotalPages.value || nextPage === manualPage.value) return
  manualPage.value = nextPage
}

function goToAuthorizedPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > authorizedTotalPages.value || nextPage === authorizedPage.value) return
  authorizedPage.value = nextPage
}

function normalizeTextKey(raw?: string | null): string {
  return (raw ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim()
    .replace(/\s+/g, ' ')
    .toLowerCase()
}

function normalizeGroupKey(raw?: string | null): string {
  return (raw ?? '').trim().replace(/\s+/g, ' ').toUpperCase()
}

function findDuplicateAuthorizedTutor(row: ManualTutorRow): TutorRosterItem | undefined {
  const targetCareer = normalizeTextKey(normalizeCareerOption(row.careerName))
  const targetGroup = normalizeGroupKey(row.group)
  const targetIsSingle = !row.hasMultipleGroups || isSingleGroupValue(row.group)
  const rowEmail = row.email.trim().toLowerCase()
  if (!targetCareer || (!targetIsSingle && !targetGroup)) return undefined

  return authorizedTutors.value.find(item => {
    if (!item.hasGroupAssigned) return false
    if (row.assignmentId && item.assignmentId === row.assignmentId) return false
    if (rowEmail && item.email.trim().toLowerCase() === rowEmail) return false
    if (item.semester !== Number(row.semester)) return false
    if (normalizeTextKey(normalizeCareerOption(item.careerName)) !== targetCareer) return false
    return targetIsSingle
      ? isSingleGroupValue(item.group)
      : !isSingleGroupValue(item.group) && normalizeGroupKey(item.group) === targetGroup
  })
}

function getSingleGroupConflict(row: ManualTutorRow): TutorRosterItem | undefined {
  if (row.hasMultipleGroups) return undefined
  return findDuplicateAuthorizedTutor({ ...row, group: SINGLE_GROUP_LABEL, hasMultipleGroups: false })
}

const dateFormatter = new Intl.DateTimeFormat('es-MX', {
  dateStyle: 'short',
  timeStyle: 'short',
  timeZone: 'America/Monterrey',
})

// Formulario manual de Alumno (User)
const studentForm = reactive({
  id: '' as string,
  matricula: '',
  firstNames: '',
  paternalLastName: '',
  maternalLastName: '',
  sex: '',
  isRepeatingSemester: false,
})

const sortedTutorStudents = computed(() =>
  [...(tutorData.value?.students ?? [])].sort((a, b) =>
    a.fullName.localeCompare(b.fullName, 'es', { sensitivity: 'base' })
    || a.matricula.localeCompare(b.matricula, 'es', { sensitivity: 'base' }),
  ),
)

const studentExportNamePreview = computed(() => {
  const parts = [
    studentForm.paternalLastName.trim(),
    studentForm.maternalLastName.trim(),
    studentForm.firstNames.trim(),
  ].filter(Boolean)
  return parts.join(' ')
})

// Formulario manual de Asignatura (User, máx. 10)
const subjectForm = reactive({
  id: '' as string,
  subjectCode: '',
  subjectName: '',
  teacherName: '',
})

const tutorSubjects = computed(() => tutorData.value?.subjects ?? [])
const maxSubjects = computed(() => tutorData.value?.maxSubjects ?? 10)
const hasReachedMaxSubjects = computed(() => !subjectForm.id && tutorSubjects.value.length >= maxSubjects.value)
const subjectCopySources = computed(() => tutorData.value?.subjectCopySources ?? [])
const selectedCopySourceId = ref<string>('')

function normalizeMatricula(raw?: string | null): string {
  return (raw ?? '').replace(/\s+/g, '').toUpperCase()
}

function normalizeSubjectCode(raw?: string | null): string {
  return (raw ?? '').trim().replace(/\s+/g, ' ').toUpperCase()
}

const duplicateStudentMatricula = computed(() => {
  const code = normalizeMatricula(studentForm.matricula)
  if (!code) return null
  return sortedTutorStudents.value.find(
    row => normalizeMatricula(row.matricula) === code && row.id !== studentForm.id,
  ) ?? null
})

const duplicateSubjectCode = computed(() => {
  const code = normalizeSubjectCode(subjectForm.subjectCode)
  if (!code) return null
  return tutorSubjects.value.find(
    row => normalizeSubjectCode(row.subjectCode) === code && row.id !== subjectForm.id,
  ) ?? null
})

watch(subjectCopySources, sources => {
  if (sources.length === 0) {
    selectedCopySourceId.value = ''
  } else if (!sources.some(s => s.assignmentId === selectedCopySourceId.value)) {
    selectedCopySourceId.value = sources[0]!.assignmentId
  }
}, { immediate: true })

function normalizeCareerOption(raw?: string | null): string {
  const text = (raw ?? '').trim()
  if (!text) return COORDINATOR_CAREER_OPTIONS[0]
  const norm = text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
  const matched = COORDINATOR_CAREER_OPTIONS.find(opt => {
    const optNorm = opt.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
    return norm === optNorm || norm.includes(optNorm)
  })
  return matched ?? text
}

function defaultSemester(): number {
  return allowedSemesters.value[0] ?? 2
}

function normalizeSemester(raw?: number | null): number {
  if (raw && allowedSemesters.value.includes(raw)) return raw
  return defaultSemester()
}

function isSingleGroupValue(raw?: string | null): boolean {
  const norm = normalizeTextKey(raw)
  return !norm || norm === 'unico' || norm === 'grupo unico'
}

function handleToggleMultipleGroups(row: ManualTutorRow, enabled: boolean): void {
  row.hasMultipleGroups = enabled
  if (!enabled) {
    row.group = SINGLE_GROUP_LABEL
  } else if (isSingleGroupValue(row.group)) {
    row.group = ''
  }
}

function buildManualRowFromPending(p: PendingUserRosterItem, existing?: ManualTutorRow): ManualTutorRow {
  const hasMultipleGroups = existing?.hasMultipleGroups ?? false
  return {
    rowKey: `pending:${p.userId}`,
    source: 'pending',
    userId: p.userId,
    assignmentId: null,
    email: existing?.email || p.email,
    fullName: existing?.fullName || p.fullName,
    careerName: existing?.careerName || COORDINATOR_CAREER_OPTIONS[0],
    shift: existing?.shift || 'Matutino',
    group: existing ? existing.group : SINGLE_GROUP_LABEL,
    hasMultipleGroups,
    semester: normalizeSemester(existing?.semester),
  }
}

function syncManualRowsFromRoster(data: CoordinatorTutorRosterResponse): void {
  const existingByEmail = new Map(
    manualRows.value.map(row => [row.email.trim().toLowerCase(), row]),
  )

  const nextRows: ManualTutorRow[] = []
  const seenEmails = new Set<string>()

  // 1. Mantener filas enfocadas o editadas manualmente que siguen siendo relevantes (ej. recién autorizadas sin grupo)
  for (const row of manualRows.value) {
    const key = row.email.trim().toLowerCase()
    if (row.source === 'authorized' || row.source === 'manual') {
      const stillAssigned = data.tutors.find(t => t.email.trim().toLowerCase() === key)
      if (row.source === 'authorized' && stillAssigned?.hasGroupAssigned && row.assignmentId !== stillAssigned.assignmentId) {
        continue
      }
      if (key) seenEmails.add(key)
      nextRows.push({ ...row, semester: normalizeSemester(row.semester) })
    }
  }

  // 2. Auto-ajustar con todos los usuarios pendientes actuales
  for (const pending of data.pendingUsers) {
    const key = pending.email.trim().toLowerCase()
    if (seenEmails.has(key)) continue
    seenEmails.add(key)
    nextRows.push(buildManualRowFromPending(pending, existingByEmail.get(key)))
  }

  // 3. Si no hay filas pendientes ni enfocadas, mostrar una fila vacía lista para captura manual
  if (nextRows.length === 0) {
    nextRows.push(createBlankManualRow())
  }

  manualRows.value = nextRows
}

function createBlankManualRow(): ManualTutorRow {
  return {
    rowKey: `manual:${++manualRowSeq}`,
    source: 'manual',
    userId: null,
    assignmentId: null,
    email: '',
    fullName: '',
    careerName: COORDINATOR_CAREER_OPTIONS[0],
    shift: 'Matutino',
    group: SINGLE_GROUP_LABEL,
    hasMultipleGroups: false,
    semester: defaultSemester(),
  }
}

function addBlankManualRow(): void {
  const row = createBlankManualRow()
  manualRows.value.push(row)
  manualPage.value = Math.max(1, Math.ceil(manualRows.value.length / MANUAL_PAGE_SIZE))
  focusedRowKey.value = row.rowKey
}

async function focusManualSection(rowKey: string): Promise<void> {
  const idx = manualRows.value.findIndex(r => r.rowKey === rowKey)
  if (idx >= 0) {
    manualPage.value = Math.floor(idx / MANUAL_PAGE_SIZE) + 1
  }
  focusedRowKey.value = rowKey
  await nextTick()
  manualSectionRef.value?.scrollIntoView({ behavior: 'smooth', block: 'start' })
}

function loadTutorIntoManualTable(item: TutorRosterItem): void {
  const emailKey = item.email.trim().toLowerCase()
  const rowKey = item.assignmentId ? `assign:${item.assignmentId}` : `auth:${item.userId}`
  const existingIdx = manualRows.value.findIndex(
    r => r.rowKey === rowKey || (emailKey && r.email.trim().toLowerCase() === emailKey),
  )

  const hasCustomGroup = item.hasGroupAssigned && !isSingleGroupValue(item.group)
  const row: ManualTutorRow = {
    rowKey,
    source: 'authorized',
    userId: item.userId || null,
    assignmentId: item.assignmentId,
    email: item.email,
    fullName: item.fullName,
    careerName: normalizeCareerOption(item.careerName),
    shift: item.shift === 'Vespertino' ? 'Vespertino' : 'Matutino',
    group: hasCustomGroup ? item.group : SINGLE_GROUP_LABEL,
    hasMultipleGroups: hasCustomGroup,
    semester: normalizeSemester(item.semester),
  }

  if (existingIdx >= 0) {
    manualRows.value.splice(existingIdx, 1, row)
  } else {
    // Quitar fila vacía inicial si era la única y no tenía datos
    if (
      manualRows.value.length === 1
      && manualRows.value[0]!.source === 'manual'
      && !manualRows.value[0]!.email.trim()
      && !manualRows.value[0]!.fullName.trim()
    ) {
      manualRows.value = [row]
    } else {
      manualRows.value.unshift(row)
    }
  }

  void focusManualSection(row.rowKey)
}

function resetStudentForm(): void {
  studentForm.id = ''
  studentForm.matricula = ''
  studentForm.firstNames = ''
  studentForm.paternalLastName = ''
  studentForm.maternalLastName = ''
  studentForm.sex = ''
  studentForm.isRepeatingSemester = false
}

function editStudentRow(row: GroupStudentRow): void {
  studentForm.id = row.id
  studentForm.matricula = row.matricula
  studentForm.firstNames = row.firstNames
  studentForm.paternalLastName = row.paternalLastName
  studentForm.maternalLastName = row.maternalLastName
  studentForm.sex = row.sex ?? ''
  studentForm.isRepeatingSemester = row.isRepeatingSemester
}

function resetSubjectForm(): void {
  subjectForm.id = ''
  subjectForm.subjectCode = ''
  subjectForm.subjectName = ''
  subjectForm.teacherName = ''
}

function editSubjectRow(row: GroupSubjectRow): void {
  subjectForm.id = row.id
  subjectForm.subjectCode = row.subjectCode
  subjectForm.subjectName = row.subjectName
  subjectForm.teacherName = row.teacherName
}

async function loadRoster(): Promise<void> {
  if (!selectedPeriodId.value || !currentUser.value) return
  isLoading.value = true
  errorMessage.value = ''
  try {
    if (isAdmin.value) {
      const data = await tutorRosterApi.getCoordinatorRoster(selectedPeriodId.value)
      coordinatorData.value = data
      syncManualRowsFromRoster(data)
    } else {
      tutorData.value = await tutorRosterApi.getTutorOwnRoster(selectedPeriodId.value)
      resetStudentForm()
      resetSubjectForm()
    }
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isLoading.value = false
  }
}

onMounted(async () => {
  try {
    currentUser.value = await me()
    periods.value = await getAcademicPeriods()
    const current = selectAcademicPeriod(periods.value)
    selectedPeriodId.value = current.id
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  }
})

watch(selectedPeriodId, (next, prev) => {
  if (next && next !== prev) {
    importSummary.value = null
    successMessage.value = ''
    manualRows.value = []
    manualPage.value = 1
    authorizedPage.value = 1
    focusedRowKey.value = ''
    void loadRoster()
  }
})

function triggerFilePicker(): void {
  if (!isEditable.value || isSubmitting.value) return
  fileInputRef.value?.click()
}

async function handleFileSelected(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file || !selectedPeriodId.value || isSubmitting.value) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  importSummary.value = null

  try {
    const result = isAdmin.value
      ? await tutorRosterApi.importTutorsExcel(selectedPeriodId.value, file)
      : await tutorRosterApi.importStudentsExcel(selectedPeriodId.value, file)

    importSummary.value = result
    successMessage.value = isAdmin.value
      ? `Importación completada: ${result.createdCount} nuevo(s), ${result.updatedCount} actualizado(s).`
      : `Lista cargada: ${result.createdCount} alumno(s) registrados para el prellenado de formatos.`
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleDownloadTemplate(): Promise<void> {
  if (isSubmitting.value) return
  isSubmitting.value = true
  errorMessage.value = ''
  try {
    if (isAdmin.value) {
      await tutorRosterApi.downloadTutorsTemplate()
    } else {
      await tutorRosterApi.downloadStudentsTemplate()
    }
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleSaveManualRow(row: ManualTutorRow, mode: 'save' | 'update'): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  const email = row.email.trim()
  const fullName = row.fullName.trim()
  const group = row.hasMultipleGroups ? row.group.trim() : SINGLE_GROUP_LABEL

  if (!email || !email.includes('@')) {
    errorMessage.value = 'Ingresa un correo institucional válido en la fila seleccionada.'
    return
  }
  if (!fullName) {
    errorMessage.value = 'Ingresa el nombre completo del tutor en la fila seleccionada.'
    return
  }
  if (!row.careerName) {
    errorMessage.value = 'Selecciona una carrera para el tutor.'
    return
  }
  if (!group) {
    errorMessage.value = 'Captura el identificador del grupo (ej. A, B, 1, 2) o deja el switch apagado para grupo único.'
    return
  }
  if (!allowedSemesters.value.includes(row.semester)) {
    errorMessage.value = `Selecciona un semestre válido para este periodo: ${allowedSemesters.value.join(', ')}.`
    return
  }

  const singleGroupConflict = getSingleGroupConflict(row)
  if (singleGroupConflict) {
    errorMessage.value = `Ya existe un tutor (${singleGroupConflict.fullName}) con grupo único en ${singleGroupConflict.careerName}, ${row.semester}° semestre para este periodo. Activa el switch de varios grupos y asigna un grupo específico (ej. 1, 2, A, B) o cambia de carrera/semestre.`
    return
  }

  const duplicate = findDuplicateAuthorizedTutor({ ...row, group })
  if (duplicate) {
    errorMessage.value = `Ya existe otro tutor (${duplicate.fullName}) asignado a ${duplicate.careerName}, ${row.semester}° semestre, grupo ${normalizeGroupKey(group)} en este periodo. Puedes asignar un grupo distinto (ej. A, B, 1, 2).`
    return
  }

  isSubmitting.value = true
  busyRowKey.value = row.rowKey
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.upsertTutor({
      assignmentId: row.assignmentId,
      periodId: selectedPeriodId.value,
      email,
      fullName,
      careerName: row.careerName,
      semester: Number(row.semester),
      group,
      shift: row.shift,
    })

    // Remover la fila procesada del borrador manual antes de recargar
    manualRows.value = manualRows.value.filter(r => r.rowKey !== row.rowKey)
    if (focusedRowKey.value === row.rowKey) focusedRowKey.value = ''

    successMessage.value = mode === 'update'
      ? `Asignación de ${fullName} actualizada correctamente.`
      : `${fullName} autorizado(a) y asignado(a) al grupo ${group.toUpperCase()} (${row.semester}°).`
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
    busyRowKey.value = ''
  }
}

function openRejectDialog(target: { userId: string; fullName: string; email: string; rowKey?: string }): void {
  rejectTarget.value = target
  rejectPreset.value = REJECTION_REASON_PRESETS[0]
  rejectCustomReason.value = ''
  isRejectDialogOpen.value = true
}

async function confirmRejectPending(): Promise<void> {
  if (!rejectTarget.value || isSubmitting.value) return
  const target = rejectTarget.value
  const reason = rejectPreset.value === 'Otro motivo'
    ? rejectCustomReason.value.trim() || 'Otro motivo'
    : rejectCustomReason.value.trim()
      ? `${rejectPreset.value}: ${rejectCustomReason.value.trim()}`
      : rejectPreset.value

  isSubmitting.value = true
  busyRowKey.value = target.rowKey ?? `pending:${target.userId}`
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.rejectPendingUser(target.userId, reason)
    manualRows.value = manualRows.value.filter(
      r => r.userId !== target.userId && r.email.trim().toLowerCase() !== target.email.trim().toLowerCase(),
    )
    isRejectDialogOpen.value = false
    rejectTarget.value = null
    successMessage.value = `Solicitud de ${target.fullName} rechazada y registrada en el historial (${reason}).`
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
    busyRowKey.value = ''
  }
}

async function handleDeleteManualRow(row: ManualTutorRow): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return

  if (row.source === 'manual' && !row.assignmentId && !row.userId) {
    manualRows.value = manualRows.value.filter(r => r.rowKey !== row.rowKey)
    if (manualRows.value.length === 0) manualRows.value.push(createBlankManualRow())
    return
  }

  if (row.source === 'pending' && row.userId) {
    openRejectDialog({
      userId: row.userId,
      fullName: row.fullName,
      email: row.email,
      rowKey: row.rowKey,
    })
    return
  }

  if (row.assignmentId) {
    const ok = window.confirm(
      `¿Quitar la asignación de ${row.fullName} (${row.email}) del periodo actual? Su cuenta pasará a rol Pendiente.`,
    )
    if (!ok) return
    isSubmitting.value = true
    busyRowKey.value = row.rowKey
    errorMessage.value = ''
    successMessage.value = ''
    try {
      await tutorRosterApi.removeTutor(row.assignmentId)
      manualRows.value = manualRows.value.filter(r => r.rowKey !== row.rowKey)
      successMessage.value = `Asignación de ${row.fullName} eliminada.`
      await loadRoster()
    } catch (err) {
      errorMessage.value = normalizeApiError(err).message
    } finally {
      isSubmitting.value = false
      busyRowKey.value = ''
    }
    return
  }

  // Fila enfocada de tutor autorizado sin grupo aún: solo quitar de la tabla de captura
  manualRows.value = manualRows.value.filter(r => r.rowKey !== row.rowKey)
  if (manualRows.value.length === 0) manualRows.value.push(createBlankManualRow())
}

async function handleAuthorizePending(pending: PendingUserRosterItem, role: 'User' | 'Reviewer' = 'User'): Promise<void> {
  if (isSubmitting.value) return
  if (role === 'User' && !isEditable.value) return
  if (role === 'Reviewer') {
    const ok = window.confirm(
      `¿Autorizar a ${pending.fullName} (${pending.email}) con rol Revisor(a) de Trabajo Social?\n\nPodrá revisar y dar luz verde a los informes, pero no firmará documentos.`,
    )
    if (!ok) return
  }

  isSubmitting.value = true
  busyRowKey.value = `pending:${pending.userId}:${role}`
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const authorized = await tutorRosterApi.authorizePendingUser(pending.userId, selectedPeriodId.value, role)
    manualRows.value = manualRows.value.filter(
      r => r.userId !== pending.userId && r.email.trim().toLowerCase() !== pending.email.trim().toLowerCase(),
    )
    await loadRoster()
    if (role === 'Reviewer') {
      successMessage.value = `${pending.fullName} (${pending.email}) fue autorizado(a) con rol Revisor(a) de Trabajo Social.`
    } else {
      loadTutorIntoManualTable(authorized)
      successMessage.value = `${pending.fullName} fue autorizado(a) como Tutor. Completa carrera, turno, grupo y semestre en la tabla superior y haz clic en Guardar.`
    }
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
    busyRowKey.value = ''
  }
}

async function handleReleaseTutorGroup(item: TutorRosterItem): Promise<void> {
  if (!isEditable.value || isSubmitting.value || !item.assignmentId) return
  const ok = window.confirm(
    `¿Liberar el grupo ${item.group} (${item.careerName}, ${item.semester}°) de ${item.fullName}?\n\nSu cuenta de tutor permanecerá autorizada con estado "Sin grupo asignado" para reasignarla cuando lo decidas.`,
  )
  if (!ok) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.releaseTutorGroup(item.assignmentId)
    successMessage.value = `Grupo liberado. ${item.fullName} permanece en Tutores autorizados sin grupo asignado.`
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleRemoveTutor(item: TutorRosterItem): Promise<void> {
  if (!isEditable.value || isSubmitting.value || !item.assignmentId) return
  const ok = window.confirm(
    `¿Quitar a ${item.fullName} (${item.email}) del periodo actual? Su cuenta pasará a rol Pendiente (bloqueado) hasta ser reasignado.`,
  )
  if (!ok) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.removeTutor(item.assignmentId)
    successMessage.value = `Se retiró a ${item.fullName} y su acceso regresó a estado pendiente.`
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleResetPeriod(): Promise<void> {
  if (!resetStatus.value?.canReset || isSubmitting.value || !coordinatorData.value) return
  const ok = window.confirm(
    `¿Confirmas el reinicio de fin de periodo para ${coordinatorData.value.periodLabel}?\n\n`
    + `Se desvincularán ${resetStatus.value.activeAssignmentsCount} asignación(es) de grupo y todos los tutores autorizados permanecerán en "Tutores autorizados" sin grupo asignado para el siguiente ciclo.`,
  )
  if (!ok) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await tutorRosterApi.resetPeriodAssignments(selectedPeriodId.value)
    successMessage.value = result.message
    manualRows.value = []
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleSaveStudent(): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  const normalizedMatricula = normalizeMatricula(studentForm.matricula)
  if (!normalizedMatricula) {
    errorMessage.value = 'Ingresa una matrícula válida.'
    return
  }
  if (duplicateStudentMatricula.value) {
    errorMessage.value = `La matrícula ${normalizedMatricula} ya está registrada en tu grupo (${duplicateStudentMatricula.value.fullName}).`
    return
  }

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.upsertStudent({
      id: studentForm.id || null,
      periodId: selectedPeriodId.value,
      matricula: normalizedMatricula,
      firstNames: studentForm.firstNames,
      paternalLastName: studentForm.paternalLastName,
      maternalLastName: studentForm.maternalLastName,
      sex: studentForm.sex || null,
      isRepeatingSemester: studentForm.isRepeatingSemester,
    })
    successMessage.value = studentForm.id ? 'Alumno actualizado en la lista.' : 'Alumno agregado a tu lista.'
    resetStudentForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

function escapeCsvCell(value: string): string {
  if (/[",\r\n]/.test(value)) return `"${value.replace(/"/g, '""')}"`
  return value
}

function handleExportStudentsCsv(): void {
  if (!tutorData.value || sortedTutorStudents.value.length === 0) return
  const headers = [
    'No.',
    'Matrícula',
    'Nombre para informes',
    'Apellido paterno',
    'Apellido materno',
    'Nombre(s)',
    'Sexo',
    'Recursando semestre',
  ]
  const lines = [
    headers.map(escapeCsvCell).join(','),
    ...sortedTutorStudents.value.map((row, idx) =>
      [
        String(idx + 1),
        row.matricula,
        row.fullName,
        row.paternalLastName || '',
        row.maternalLastName || '',
        row.firstNames || '',
        row.sex || '',
        row.isRepeatingSemester ? 'Sí' : 'No',
      ].map(escapeCsvCell).join(','),
    ),
  ]
  const blob = new Blob(['\uFEFF' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8;' })
  const safePeriod = (tutorData.value.periodLabel || 'periodo').replace(/[^a-zA-Z0-9_-]+/g, '_')
  const safeGroup = (tutorData.value.assignment?.group || 'grupo').replace(/[^a-zA-Z0-9_-]+/g, '_')
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = `Lista_Alumnos_${safePeriod}_${safeGroup}.csv`
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(url)
}

async function handleRemoveStudent(row: GroupStudentRow): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  if (!window.confirm(`¿Eliminar a ${row.fullName} (${row.matricula}) de la lista?`)) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.removeStudent(row.id)
    successMessage.value = `Alumno ${row.matricula} eliminado.`
    if (studentForm.id === row.id) resetStudentForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleSaveSubject(): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  if (hasReachedMaxSubjects.value) {
    errorMessage.value = `Has alcanzado el límite máximo de ${maxSubjects.value} asignaturas para este grupo/periodo.`
    return
  }
  const normalizedCode = normalizeSubjectCode(subjectForm.subjectCode)
  if (!normalizedCode) {
    errorMessage.value = 'Ingresa una clave de asignatura válida.'
    return
  }
  if (duplicateSubjectCode.value) {
    errorMessage.value = `La clave ${normalizedCode} ya está registrada en tu grupo (${duplicateSubjectCode.value.subjectName}).`
    return
  }

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.upsertSubject({
      id: subjectForm.id || null,
      periodId: selectedPeriodId.value,
      subjectCode: normalizedCode,
      subjectName: subjectForm.subjectName,
      teacherName: subjectForm.teacherName,
    })
    successMessage.value = subjectForm.id
      ? 'Asignatura actualizada correctamente.'
      : 'Asignatura agregada a tu lista.'
    resetSubjectForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleCopySubjects(): Promise<void> {
  if (!isEditable.value || isSubmitting.value || !selectedCopySourceId.value) return
  if (tutorSubjects.value.length >= maxSubjects.value) {
    errorMessage.value = `Ya alcanzaste el límite máximo de ${maxSubjects.value} asignaturas en este grupo.`
    return
  }

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await tutorRosterApi.copySubjects({
      targetPeriodId: selectedPeriodId.value,
      sourceAssignmentId: selectedCopySourceId.value,
    })
    successMessage.value = result.message
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleRemoveSubject(row: GroupSubjectRow): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  if (!window.confirm(`¿Eliminar la asignatura ${row.subjectCode} — ${row.subjectName} de tu lista?`)) return

  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.removeSubject(row.id)
    successMessage.value = `Asignatura ${row.subjectCode} eliminada.`
    if (subjectForm.id === row.id) resetSubjectForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}
</script>

<template>
  <UiBasePage
    fluid
    :title="isAdmin ? 'Asignación de Tutores (Excel)' : 'Mi Grupo y Lista de Alumnos'"
    :description="
      isAdmin
        ? 'Carga la lista de tutores desde Excel, autoriza cuentas pendientes y asigna grupos por periodo académico.'
        : 'Confirma los datos de tu grupo y sube la lista Excel de alumnos para prellenar automáticamente tus formatos e informes.'
    "
  >
    <div class="roster-stack">
      <!-- Barra superior: Periodo + Plantilla + Carga Excel -->
      <UiCard>
        <div class="roster-toolbar">
          <label class="field-inline">
            <span>Periodo académico</span>
            <select v-model.number="selectedPeriodId" :disabled="isLoading || isSubmitting">
              <option v-for="p in periods" :key="p.id" :value="p.id">{{ p.label }}</option>
            </select>
          </label>

          <div class="toolbar-actions">
            <input
              ref="fileInputRef"
              type="file"
              accept=".xlsx"
              class="sr-only"
              @change="handleFileSelected"
            />
            <UiButton variant="secondary" :disabled="isSubmitting" @click="handleDownloadTemplate">
              Descargar plantilla Excel
            </UiButton>
            <UiButton
              variant="primary"
              :disabled="!isEditable || isSubmitting || (!isAdmin && !tutorData?.assignment)"
              @click="triggerFilePicker"
            >
              {{ isSubmitting ? 'Procesando...' : isAdmin ? 'Cargar Excel de tutores' : 'Cargar Excel de alumnos' }}
            </UiButton>
          </div>
        </div>

        <UiAlert v-if="activeWindow" :tone="activeWindow.isEditable ? 'info' : 'warning'" class="mt-12">
          {{ activeWindow.message }}
        </UiAlert>
      </UiCard>

      <UiAlert v-if="errorMessage" tone="danger" role="alert">{{ errorMessage }}</UiAlert>
      <UiAlert v-if="successMessage" tone="success" role="status">{{ successMessage }}</UiAlert>

      <UiCard v-if="importSummary && importSummary.errors.length > 0">
        <UiText variant="body">
          <strong>Observaciones de importación ({{ importSummary.errors.length }}):</strong>
        </UiText>
        <ul class="error-list">
          <li v-for="(err, i) in importSummary.errors" :key="i">
            Fila {{ err.rowNumber }}: {{ err.message }}
          </li>
        </ul>
      </UiCard>

      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <!-- VISTA COORDINACIÓN (Admin)                                          -->
      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <template v-if="isAdmin && coordinatorData">
        <!-- Apartado 1: Tabla dinámica "Agregar o actualizar tutor manualmente" -->
        <div ref="manualSectionRef">
          <UiCard v-if="isEditable">
            <div class="section-head">
              <div>
                <h3 class="section-title">Agregar o actualizar tutor manualmente</h3>
                <p class="section-subtitle">
                  Las cuentas con rol pendiente aparecen automáticamente para asignarles carrera, turno, grupo y semestre.
                </p>
              </div>
              <div class="section-head-actions">
                <input
                  v-model="manualSearch"
                  type="search"
                  class="search-input"
                  placeholder="Filtrar filas por nombre, correo, carrera o grupo..."
                  aria-label="Filtrar tabla manual de tutores"
                />
                <UiBadge tone="info">{{ semesterParityLabel }}</UiBadge>
                <UiButton variant="secondary" class="btn-sm" :disabled="isSubmitting" @click="addBlankManualRow">
                  + Agregar fila
                </UiButton>
              </div>
            </div>

            <div class="table-wrap">
              <table class="roster-table manual-table">
                <thead>
                  <tr>
                    <th class="col-email">Correo institucional *</th>
                    <th class="col-fullname">Nombre completo *</th>
                    <th class="col-career">Carrera *</th>
                    <th class="col-shift">Turno</th>
                    <th class="col-group">Grupo *</th>
                    <th class="col-semester">Semestre *</th>
                    <th class="col-actions">Acciones</th>
                  </tr>
                </thead>
                <tbody>
                  <tr
                    v-for="row in paginatedManualRows"
                    :key="row.rowKey"
                    :class="{ 'row-focused': focusedRowKey === row.rowKey }"
                  >
                    <td class="col-email">
                      <div class="email-cell-stack">
                        <input
                          v-model="row.email"
                          type="email"
                          class="cell-input"
                          placeholder="nombre@monclova.tecnm.mx"
                          :disabled="isSubmitting"
                        />
                        <UiBadge v-if="row.source === 'pending'" tone="warning">
                          Pendiente
                        </UiBadge>
                        <UiBadge v-else-if="row.source === 'authorized' && !row.assignmentId" tone="success">
                          Activo · asignar grupo
                        </UiBadge>
                        <UiBadge v-else-if="row.source === 'authorized'" tone="info">
                          Activo · en edición
                        </UiBadge>
                      </div>
                    </td>
                    <td class="col-fullname">
                      <input
                        v-model="row.fullName"
                        type="text"
                        class="cell-input cell-input-name"
                        placeholder="Nombre completo del tutor"
                        :disabled="isSubmitting"
                      />
                    </td>
                    <td class="col-career">
                      <select v-model="row.careerName" class="cell-select" :disabled="isSubmitting">
                        <option
                          v-for="career in COORDINATOR_CAREER_OPTIONS"
                          :key="career"
                          :value="career"
                        >
                          {{ career }}
                        </option>
                      </select>
                    </td>
                    <td class="col-shift">
                      <select v-model="row.shift" class="cell-select" :disabled="isSubmitting">
                        <option value="Matutino">Matutino</option>
                        <option value="Vespertino">Vespertino</option>
                      </select>
                    </td>
                    <td class="col-group">
                      <div class="group-cell-stack">
                        <input
                          v-model="row.group"
                          type="text"
                          maxlength="16"
                          class="cell-input cell-input-xs"
                          :class="{ 'cell-input-conflict': Boolean(getSingleGroupConflict(row)) }"
                          :placeholder="row.hasMultipleGroups ? 'Ej. A, B, 1, 2' : 'Único'"
                          :disabled="isSubmitting || !row.hasMultipleGroups"
                        />
                        <UiToggle
                          :model-value="row.hasMultipleGroups"
                          type="switch"
                          class="group-switch"
                          :label="row.hasMultipleGroups ? 'Varios grupos' : 'Grupo único'"
                          :disabled="isSubmitting"
                          @update:model-value="val => handleToggleMultipleGroups(row, val)"
                        />
                        <span v-if="getSingleGroupConflict(row)" class="group-conflict-hint" role="alert">
                          Grupo único ocupado ({{ getSingleGroupConflict(row)!.fullName }}). Activa el switch para otro grupo (1, 2, A, B) o cambia carrera/semestre.
                        </span>
                      </div>
                    </td>
                    <td class="col-semester">
                      <select v-model.number="row.semester" class="cell-select cell-select-xs" :disabled="isSubmitting">
                        <option v-for="sem in allowedSemesters" :key="sem" :value="sem">
                          {{ sem }}°
                        </option>
                      </select>
                    </td>
                    <td class="col-actions">
                      <div class="manual-actions">
                        <UiButton
                          variant="primary"
                          class="btn-sm"
                          :disabled="isSubmitting || Boolean(getSingleGroupConflict(row))"
                          :loading="busyRowKey === row.rowKey"
                          @click="handleSaveManualRow(row, 'save')"
                        >
                          Guardar
                        </UiButton>
                        <UiButton
                          variant="secondary"
                          class="btn-sm"
                          :disabled="isSubmitting || Boolean(getSingleGroupConflict(row))"
                          @click="handleSaveManualRow(row, 'update')"
                        >
                          Actualizar
                        </UiButton>
                        <UiButton
                          variant="secondary"
                          class="btn-sm btn-danger-outline"
                          :disabled="isSubmitting"
                          @click="handleDeleteManualRow(row)"
                        >
                          Eliminar
                        </UiButton>
                      </div>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>

            <div v-if="filteredManualRows.length > 0" class="pagination-bar">
              <span class="pagination-info">
                Página {{ manualPage }} de {{ manualTotalPages }} ({{ filteredManualRows.length }} registros)
              </span>
              <div class="pagination-actions">
                <UiButton variant="secondary" class="btn-sm" :disabled="manualPage <= 1" @click="goToManualPage(manualPage - 1)">
                  Anterior
                </UiButton>
                <UiButton variant="secondary" class="btn-sm" :disabled="manualPage >= manualTotalPages" @click="goToManualPage(manualPage + 1)">
                  Siguiente
                </UiButton>
              </div>
            </div>
          </UiCard>
        </div>

        <!-- Apartado 2: Pestañas "Tutores autorizados" / "Sin autorizar / Pendientes" / "Historial de rechazos" -->
        <UiCard>
          <div class="roster-tabs-header">
            <div class="roster-tabs-bar" role="tablist" aria-label="Listados de tutores del periodo">
              <button
                type="button"
                role="tab"
                :aria-selected="activeBottomTab === 'authorized'"
                class="roster-tab-btn"
                :class="{ active: activeBottomTab === 'authorized' }"
                @click="activeBottomTab = 'authorized'"
              >
                Tutores autorizados ({{ authorizedTutors.length }})
              </button>
              <button
                type="button"
                role="tab"
                :aria-selected="activeBottomTab === 'pending'"
                class="roster-tab-btn"
                :class="{ active: activeBottomTab === 'pending' }"
                @click="activeBottomTab = 'pending'"
              >
                Sin autorizar / Pendientes ({{ pendingUsers.length }})
              </button>
              <button
                type="button"
                role="tab"
                :aria-selected="activeBottomTab === 'rejections'"
                class="roster-tab-btn"
                :class="{ active: activeBottomTab === 'rejections' }"
                @click="activeBottomTab = 'rejections'"
              >
                Historial de rechazos ({{ rejectionHistory.length }})
              </button>
            </div>
            <div class="roster-search-box">
              <input
                v-model="rosterSearch"
                type="search"
                class="search-input"
                placeholder="Buscar por nombre, correo, clave, carrera o grupo..."
                aria-label="Buscar en padrón y pendientes"
              />
            </div>
          </div>

          <!-- Pestaña 1: Tutores autorizados -->
          <div v-if="activeBottomTab === 'authorized'" role="tabpanel">
            <h3 class="section-title">
              Tutores autorizados en {{ coordinatorData.periodLabel }} ({{ filteredAuthorizedTutors.length }})
            </h3>
            <div v-if="filteredAuthorizedTutors.length === 0" class="empty-state">
              <UiText variant="body">
                {{ rosterSearch.trim()
                  ? 'No se encontraron tutores autorizados que coincidan con la búsqueda.'
                  : 'Aún no hay tutores autorizados registrados. Autoriza una cuenta pendiente o carga la lista oficial desde Excel.' }}
              </UiText>
            </div>
            <template v-else>
              <div class="table-wrap">
                <table class="roster-table authorized-table">
                  <thead>
                    <tr>
                      <th class="auth-col-key">Clave</th>
                      <th class="auth-col-email">Correo institucional</th>
                      <th class="auth-col-name">Nombre del tutor</th>
                      <th class="auth-col-career">Carrera</th>
                      <th class="auth-col-shift">Turno</th>
                      <th class="auth-col-group">Grupo</th>
                      <th class="auth-col-sem">Sem.</th>
                      <th class="auth-col-students">Alumnos</th>
                      <th class="auth-col-status">Acceso / Grupo</th>
                      <th v-if="isEditable" class="auth-col-actions">Acciones</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr v-for="item in paginatedAuthorizedTutors" :key="item.assignmentId ?? item.userId">
                      <td><code>{{ item.teacherKey || '—' }}</code></td>
                      <td>{{ item.email || '—' }}</td>
                      <td>{{ item.fullName }}</td>
                      <td>{{ item.hasGroupAssigned ? item.careerName : '—' }}</td>
                      <td>{{ item.hasGroupAssigned ? (item.shift || '—') : '—' }}</td>
                      <td>{{ item.hasGroupAssigned ? item.group : '—' }}</td>
                      <td>{{ item.hasGroupAssigned && item.semester ? `${item.semester}°` : '—' }}</td>
                      <td>{{ item.studentCount }}</td>
                      <td>
                        <div class="status-pills">
                          <UiBadge tone="success">Autorizado</UiBadge>
                          <UiBadge v-if="!item.hasGroupAssigned" tone="warning">Sin grupo asignado</UiBadge>
                        </div>
                      </td>
                      <td v-if="isEditable">
                        <div class="row-actions">
                          <button type="button" class="link-btn" @click="loadTutorIntoManualTable(item)">
                            {{ item.hasGroupAssigned ? 'Editar' : 'Asignar grupo' }}
                          </button>
                          <button
                            v-if="item.hasGroupAssigned && item.assignmentId"
                            type="button"
                            class="link-btn warning-link"
                            @click="handleReleaseTutorGroup(item)"
                          >
                            Liberar grupo
                          </button>
                          <button
                            v-if="item.assignmentId"
                            type="button"
                            class="link-btn danger"
                            @click="handleRemoveTutor(item)"
                          >
                            Quitar
                          </button>
                        </div>
                      </td>
                    </tr>
                  </tbody>
                </table>
              </div>

              <div class="pagination-bar">
                <span class="pagination-info">
                  Página {{ authorizedPage }} de {{ authorizedTotalPages }} ({{ filteredAuthorizedTutors.length }} tutores)
                </span>
                <div class="pagination-actions">
                  <UiButton variant="secondary" class="btn-sm" :disabled="authorizedPage <= 1" @click="goToAuthorizedPage(authorizedPage - 1)">
                    Anterior
                  </UiButton>
                  <UiButton variant="secondary" class="btn-sm" :disabled="authorizedPage >= authorizedTotalPages" @click="goToAuthorizedPage(authorizedPage + 1)">
                    Siguiente
                  </UiButton>
                </div>
              </div>
            </template>
          </div>

          <!-- Pestaña 2: Sin autorizar / Pendientes -->
          <div v-else-if="activeBottomTab === 'pending'" role="tabpanel">
            <h3 class="section-title">
              Cuentas sin autorizar / Pendientes ({{ filteredPendingUsers.length }})
            </h3>
            <div v-if="filteredPendingUsers.length === 0" class="empty-state">
              <UiText variant="body">
                {{ rosterSearch.trim()
                  ? 'No se encontraron solicitudes pendientes que coincidan con la búsqueda.'
                  : 'No hay cuentas pendientes de autorización en este momento.' }}
              </UiText>
            </div>
            <div v-else class="table-wrap">
              <table class="roster-table">
                <thead>
                  <tr>
                    <th class="pend-col-email">Correo institucional</th>
                    <th class="pend-col-name">Nombre completo</th>
                    <th class="pend-col-status">Estado</th>
                    <th class="pend-col-date">Registro</th>
                    <th v-if="isEditable" class="pend-col-actions">Acciones</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="pending in filteredPendingUsers" :key="pending.userId">
                    <td>{{ pending.email }}</td>
                    <td>{{ pending.fullName }}</td>
                    <td><UiBadge tone="warning">Pendiente</UiBadge></td>
                    <td>{{ dateFormatter.format(new Date(pending.createdAt)) }}</td>
                    <td v-if="isEditable">
                      <div class="row-actions">
                        <UiButton
                          variant="primary"
                          class="btn-sm"
                          :disabled="isSubmitting"
                          :loading="busyRowKey === `pending:${pending.userId}:User`"
                          @click="handleAuthorizePending(pending, 'User')"
                        >
                          Autorizar Tutor
                        </UiButton>
                        <UiButton
                          variant="secondary"
                          class="btn-sm"
                          :disabled="isSubmitting"
                          :loading="busyRowKey === `pending:${pending.userId}:Reviewer`"
                          @click="handleAuthorizePending(pending, 'Reviewer')"
                        >
                          Autorizar Revisor(a)
                        </UiButton>
                        <UiButton
                          variant="secondary"
                          class="btn-sm btn-danger-outline"
                          :disabled="isSubmitting"
                          @click="openRejectDialog({ userId: pending.userId, fullName: pending.fullName, email: pending.email })"
                        >
                          Rechazar
                        </UiButton>
                      </div>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>

          <!-- Pestaña 3: Historial de rechazos / bajas de solicitudes pendientes -->
          <div v-else role="tabpanel">
            <h3 class="section-title">
              Historial de rechazos y bajas de pendientes ({{ filteredRejectionHistory.length }})
            </h3>
            <div v-if="filteredRejectionHistory.length === 0" class="empty-state">
              <UiText variant="body">
                {{ rosterSearch.trim()
                  ? 'No se encontraron registros en el historial que coincidan con la búsqueda.'
                  : 'Aún no hay solicitudes pendientes rechazadas o dadas de baja.' }}
              </UiText>
            </div>
            <div v-else class="table-wrap">
              <table class="roster-table">
                <thead>
                  <tr>
                    <th class="rej-col-email">Correo institucional</th>
                    <th class="rej-col-name">Nombre completo</th>
                    <th class="rej-col-reason">Motivo</th>
                    <th class="rej-col-date">Fecha</th>
                    <th class="rej-col-actor">Registrado por</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="item in filteredRejectionHistory" :key="item.id">
                    <td>{{ item.email }}</td>
                    <td>{{ item.fullName }}</td>
                    <td>{{ item.reason }}</td>
                    <td>{{ dateFormatter.format(new Date(item.rejectedAt)) }}</td>
                    <td>{{ item.rejectedBy }}</td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>
        </UiCard>

        <!-- Diálogo: motivo al rechazar / dar de baja una solicitud pendiente -->
        <UiDialog v-model="isRejectDialogOpen" title="Rechazar solicitud pendiente">
          <div v-if="rejectTarget" class="reject-dialog-body">
            <UiText variant="body">
              Indica el motivo para dar de baja la solicitud de <strong>{{ rejectTarget.fullName }}</strong>
              (<code>{{ rejectTarget.email }}</code>). Quedará registrado en el historial y auditoría.
            </UiText>
            <label class="reject-field">
              <span>Motivo rápido</span>
              <select v-model="rejectPreset" class="cell-select" :disabled="isSubmitting">
                <option v-for="preset in REJECTION_REASON_PRESETS" :key="preset" :value="preset">
                  {{ preset }}
                </option>
              </select>
            </label>
            <label class="reject-field">
              <span>Detalle adicional {{ rejectPreset === 'Otro motivo' ? '(requerido)' : '(opcional)' }}</span>
              <textarea
                v-model="rejectCustomReason"
                rows="3"
                maxlength="240"
                class="cell-input"
                placeholder="Ej. Docente adscrito a otro departamento o cuenta duplicada..."
                :disabled="isSubmitting"
              />
            </label>
            <div class="reject-dialog-actions">
              <UiButton variant="secondary" :disabled="isSubmitting" @click="isRejectDialogOpen = false">
                Cancelar
              </UiButton>
              <UiButton
                variant="primary"
                :loading="isSubmitting"
                :disabled="isSubmitting || (rejectPreset === 'Otro motivo' && !rejectCustomReason.trim())"
                @click="confirmRejectPending"
              >
                Confirmar rechazo
              </UiButton>
            </div>
          </div>
        </UiDialog>

        <!-- Apartado 3 (al final del módulo): Reinicio de fin de periodo -->
        <UiCard v-if="resetStatus">
          <div class="section-head">
            <div>
              <h3 class="section-title">Reinicio de fin de periodo ({{ coordinatorData.periodLabel }})</h3>
              <p class="section-subtitle">{{ resetStatus.message }}</p>
            </div>
            <UiButton
              variant="primary"
              class="btn-sm"
              :disabled="!resetStatus.canReset || isSubmitting"
              @click="handleResetPeriod"
            >
              Reiniciar asignaciones de fin de periodo
            </UiButton>
          </div>
          <div class="reset-checks">
            <UiBadge :tone="resetStatus.allReportsSubmitted ? 'success' : 'warning'">
              Informes enviados: {{ resetStatus.completedDeliveries }}/{{ resetStatus.totalExpectedDeliveries }}
            </UiBadge>
            <UiBadge :tone="resetStatus.coordinatorFinalized ? 'success' : 'warning'">
              {{ resetStatus.coordinatorFinalized ? 'Cierre finalizado por Coordinación' : 'Cierre pendiente en Reporte Semestral' }}
            </UiBadge>
            <UiBadge :tone="resetStatus.periodConcludedOrFinalized ? 'success' : 'info'">
              {{ resetStatus.periodConcludedOrFinalized ? 'Periodo concluido / finalizado' : 'Periodo en curso' }}
            </UiBadge>
            <UiBadge tone="info">
              Grupos activos: {{ resetStatus.activeAssignmentsCount }}
            </UiBadge>
          </div>
        </UiCard>

        <!-- Firma digital de la Coordinadora -->
        <DigitalSignatureCard role-label="Coordinadora" />

        <!-- Apartado 4 (solo Admin): Respaldos de Base de Datos (manual + automático 11:59 p.m.) -->
        <AdminBackupsPanel />
      </template>

      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <!-- VISTA TUTOR (User)                                                  -->
      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <template v-else-if="!isAdmin && tutorData">
        <UiCard>
          <div class="section-head">
            <div>
              <h3 class="section-title">Datos de mi grupo ({{ tutorData.periodLabel }})</h3>
              <p class="section-subtitle">
                Información asignada por Coordinación de Tutorías (solo lectura).
              </p>
            </div>
            <div class="section-head-actions">
              <UiBadge tone="info">{{ semesterParityLabel }}</UiBadge>
              <UiBadge v-if="tutorData.assignment" tone="success">Solo lectura</UiBadge>
              <UiBadge v-else tone="warning">Sin grupo asignado</UiBadge>
            </div>
          </div>

          <UiAlert v-if="!tutorData.assignment" tone="warning" title="Grupo pendiente de asignación">
            <UiText>
              Aún no cuentas con un grupo asignado para el periodo <strong>{{ tutorData.periodLabel }}</strong>.
              Consulta con Coordinación de Tutorías para habilitar tu grupo y cargar tu lista de alumnos.
            </UiText>
          </UiAlert>

          <div v-else class="roster-form readonly-group-grid">
            <label>
              <span>Carrera</span>
              <input :value="tutorData.assignment.careerName" type="text" disabled readonly />
            </label>
            <label>
              <span>Semestre</span>
              <input :value="tutorData.assignment.semester ? `${tutorData.assignment.semester}°` : '—'" type="text" disabled readonly />
            </label>
            <label>
              <span>Grupo</span>
              <input :value="tutorData.assignment.group" type="text" disabled readonly />
            </label>
            <label>
              <span>Turno</span>
              <input :value="tutorData.assignment.shift || '—'" type="text" disabled readonly />
            </label>
          </div>
        </UiCard>

        <!-- Firma digital del Tutor -->
        <DigitalSignatureCard role-label="Tutor" />

        <!-- Indicador visual de conexión y prellenado hacia Informes / Formatos -->
        <UiCard v-if="tutorData.assignment">
          <div class="section-head">
            <div>
              <h3 class="section-title">Conexión automática con tus informes y formatos</h3>
              <p class="section-subtitle">
                Verifica que tu lista de alumnos y asignaturas estén completas antes de capturar tus informes del periodo.
              </p>
            </div>
            <div class="section-head-actions">
              <UiBadge :tone="sortedTutorStudents.length > 0 ? 'success' : 'warning'">
                Alumnos: {{ sortedTutorStudents.length }} {{ sortedTutorStudents.length === 1 ? 'registrado' : 'registrados' }}
              </UiBadge>
              <UiBadge :tone="tutorSubjects.length > 0 ? 'success' : 'warning'">
                Asignaturas: {{ tutorSubjects.length }} / {{ maxSubjects }}
              </UiBadge>
            </div>
          </div>
          <div class="prefill-map-grid">
            <div class="prefill-map-item">
              <strong>Lista de alumnos (A–Z · Apellido Paterno Apellido Materno Nombre(s))</strong>
              <span>
                Prellena automáticamente: <em>Diagnóstico Inicial</em>, <em>Plan de Trabajo</em>, <em>Anexo 14</em>,
                <em>Anexo 15</em>, <em>Seguimiento Mensual</em>, <em>Seguimiento Final</em> y <em>Anexo 19-A</em>.
              </span>
            </div>
            <div class="prefill-map-item">
              <strong>Lista de asignaturas (Clave, Asignatura y Docente)</strong>
              <span>
                Prellena automáticamente: <em>Anexo 14</em>, <em>Anexo 15</em>, <em>Seguimiento Mensual</em>
                (Desempeño e Índice de Reprobación) y <em>Seguimiento Final</em> (Informe Final y Resultados de Reprobación).
              </span>
            </div>
          </div>
        </UiCard>

        <UiCard v-if="tutorData.assignment">
          <div class="section-head">
            <div>
              <h3 class="section-title">
                Lista de alumnos ({{ sortedTutorStudents.length }})
              </h3>
              <p class="section-subtitle">
                Carga tu archivo desde Excel o registra manualmente cada alumno. Orden automático A–Z y formato para informes:
                <strong>Apellido Paterno Apellido Materno Nombre(s)</strong>.
              </p>
            </div>
            <div class="section-head-actions">
              <UiButton
                variant="secondary"
                class="btn-sm"
                :disabled="sortedTutorStudents.length === 0"
                @click="handleExportStudentsCsv"
              >
                Descargar respaldo (CSV)
              </UiButton>
            </div>
          </div>

          <form v-if="isEditable" class="roster-form student-entry-form" @submit.prevent="handleSaveStudent">
            <label>
              <span>Matrícula *</span>
              <input v-model="studentForm.matricula" type="text" required maxlength="32" placeholder="Ej. I23050362" :disabled="isSubmitting" />
            </label>
            <label>
              <span>Nombre(s) *</span>
              <input v-model="studentForm.firstNames" type="text" required maxlength="120" placeholder="Ej. Ana Lucía" :disabled="isSubmitting" />
            </label>
            <label>
              <span>Apellido paterno *</span>
              <input v-model="studentForm.paternalLastName" type="text" required maxlength="80" placeholder="Ej. Martínez" :disabled="isSubmitting" />
            </label>
            <label>
              <span>Apellido materno</span>
              <input v-model="studentForm.maternalLastName" type="text" maxlength="80" placeholder="Ej. Garza" :disabled="isSubmitting" />
            </label>
            <label>
              <span>Sexo (H/M)</span>
              <select v-model="studentForm.sex" :disabled="isSubmitting">
                <option value="">Sin especificar</option>
                <option value="H">H (Hombre)</option>
                <option value="M">M (Mujer)</option>
              </select>
            </label>
            <div class="repeating-field">
              <UiToggle
                v-model="studentForm.isRepeatingSemester"
                type="switch"
                label="Recursando semestre"
                :disabled="isSubmitting"
              />
            </div>
            <div class="form-actions">
              <UiButton v-if="studentForm.id" type="button" variant="secondary" :disabled="isSubmitting" @click="resetStudentForm">
                Cancelar
              </UiButton>
              <UiButton type="submit" variant="primary" :disabled="isSubmitting || Boolean(duplicateStudentMatricula)">
                {{ studentForm.id ? 'Guardar cambios' : 'Agregar alumno' }}
              </UiButton>
            </div>
          </form>

          <UiAlert
            v-if="isEditable && duplicateStudentMatricula"
            tone="warning"
            class="mb-12"
            title="Matrícula duplicada"
          >
            <UiText>
              La matrícula <code>{{ normalizeMatricula(studentForm.matricula) }}</code> ya pertenece a
              <strong>{{ duplicateStudentMatricula.fullName }}</strong> en este grupo.
            </UiText>
          </UiAlert>

          <p v-if="isEditable && studentExportNamePreview" class="export-preview-hint">
            Nombre en informes y exportación: <strong>{{ studentExportNamePreview }}</strong>
          </p>

          <div v-if="sortedTutorStudents.length === 0" class="empty-state">
            <UiText variant="body">
              Aún no has registrado alumnos en este periodo. Sube tu archivo Excel o agrégalos manualmente para precargar tus formatos e informes.
            </UiText>
          </div>
          <div v-else class="table-wrap student-table-wrap">
            <table class="roster-table">
              <thead>
                <tr>
                  <th class="stu-col-no">No.</th>
                  <th class="stu-col-mat">Matrícula</th>
                  <th class="stu-col-first">Nombre(s)</th>
                  <th class="stu-col-pat">Apellido paterno</th>
                  <th class="stu-col-mat-last">Apellido materno</th>
                  <th class="stu-col-sex">Sexo</th>
                  <th class="stu-col-rep">Recursando</th>
                  <th v-if="isEditable" class="stu-col-actions">Acciones</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(row, idx) in sortedTutorStudents" :key="row.id">
                  <td>{{ idx + 1 }}</td>
                  <td><code>{{ row.matricula }}</code></td>
                  <td>{{ row.firstNames || '—' }}</td>
                  <td>{{ row.paternalLastName || '—' }}</td>
                  <td>{{ row.maternalLastName || '—' }}</td>
                  <td>{{ row.sex || '—' }}</td>
                  <td>
                    <UiBadge :tone="row.isRepeatingSemester ? 'warning' : 'info'">
                      {{ row.isRepeatingSemester ? 'Sí' : 'No' }}
                    </UiBadge>
                  </td>
                  <td v-if="isEditable">
                    <div class="row-actions">
                      <button type="button" class="link-btn" @click="editStudentRow(row)">Editar</button>
                      <button type="button" class="link-btn danger" @click="handleRemoveStudent(row)">Eliminar</button>
                    </div>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </UiCard>

        <!-- Lista de asignaturas del grupo (máx. 10) -->
        <UiCard v-if="tutorData.assignment">
          <div class="section-head">
            <div>
              <h3 class="section-title">
                Lista de asignaturas ({{ tutorSubjects.length }} / {{ maxSubjects }})
              </h3>
              <p class="section-subtitle">
                Registra manualmente las asignaturas de tu grupo (máximo {{ maxSubjects }}) para prellenar automáticamente tus informes y anexos.
              </p>
            </div>
            <UiBadge :tone="tutorSubjects.length >= maxSubjects ? 'warning' : 'info'">
              {{ tutorSubjects.length }} / {{ maxSubjects }} asignaturas
            </UiBadge>
          </div>

          <UiAlert
            v-if="isEditable && hasReachedMaxSubjects"
            tone="warning"
            class="mb-12"
            title="Límite máximo alcanzado"
          >
            <UiText>
              Ya registraste el máximo de {{ maxSubjects }} asignaturas para este grupo/periodo. Puedes editar o eliminar una existente si necesitas cambiarla.
            </UiText>
          </UiAlert>

          <div v-if="isEditable && subjectCopySources.length > 0" class="copy-subjects-bar">
            <label class="copy-subjects-field">
              <span>Copiar asignaturas desde un periodo o grupo previo</span>
              <select
                v-model="selectedCopySourceId"
                class="cell-select"
                :disabled="isSubmitting || tutorSubjects.length >= maxSubjects"
              >
                <option v-for="src in subjectCopySources" :key="src.assignmentId" :value="src.assignmentId">
                  {{ src.periodLabel }} — {{ src.careerName }} {{ src.semester }}° {{ src.group }} ({{ src.subjectCount }} {{ src.subjectCount === 1 ? 'asignatura' : 'asignaturas' }})
                </option>
              </select>
            </label>
            <UiButton
              type="button"
              variant="secondary"
              class="btn-sm"
              :disabled="isSubmitting || tutorSubjects.length >= maxSubjects || !selectedCopySourceId"
              @click="handleCopySubjects"
            >
              Copiar asignaturas
            </UiButton>
          </div>

          <form v-if="isEditable" class="roster-form student-entry-form" @submit.prevent="handleSaveSubject">
            <label>
              <span>Clave de asignatura *</span>
              <input
                v-model="subjectForm.subjectCode"
                type="text"
                required
                maxlength="32"
                placeholder="Ej. SCD-1008"
                :disabled="isSubmitting || hasReachedMaxSubjects"
              />
            </label>
            <label>
              <span>Nombre de la asignatura *</span>
              <input
                v-model="subjectForm.subjectName"
                type="text"
                required
                maxlength="160"
                placeholder="Ej. Estructura de Datos"
                :disabled="isSubmitting || hasReachedMaxSubjects"
              />
            </label>
            <label>
              <span>Docente que imparte *</span>
              <input
                v-model="subjectForm.teacherName"
                type="text"
                required
                maxlength="160"
                placeholder="Nombre completo del docente"
                :disabled="isSubmitting || hasReachedMaxSubjects"
              />
            </label>
            <div class="form-actions">
              <UiButton v-if="subjectForm.id" type="button" variant="secondary" :disabled="isSubmitting" @click="resetSubjectForm">
                Cancelar
              </UiButton>
              <UiButton
                type="submit"
                variant="primary"
                :disabled="isSubmitting || hasReachedMaxSubjects || Boolean(duplicateSubjectCode)"
              >
                {{ subjectForm.id ? 'Guardar cambios' : 'Agregar asignatura' }}
              </UiButton>
            </div>
          </form>

          <UiAlert
            v-if="isEditable && duplicateSubjectCode"
            tone="warning"
            class="mb-12"
            title="Clave de asignatura duplicada"
          >
            <UiText>
              La clave <code>{{ normalizeSubjectCode(subjectForm.subjectCode) }}</code> ya está registrada en tu grupo como
              <strong>{{ duplicateSubjectCode.subjectName }}</strong>.
            </UiText>
          </UiAlert>

          <div v-if="tutorSubjects.length === 0" class="empty-state">
            <UiText variant="body">
              Aún no has registrado asignaturas en este periodo. Agrega hasta {{ maxSubjects }} asignaturas para prellenar automáticamente tus formatos e informes.
            </UiText>
          </div>
          <div v-else class="table-wrap student-table-wrap">
            <table class="roster-table">
              <thead>
                <tr>
                  <th class="subj-col-no">#</th>
                  <th class="subj-col-code">Clave</th>
                  <th class="subj-col-name">Asignatura</th>
                  <th class="subj-col-teacher">Docente</th>
                  <th v-if="isEditable" class="subj-col-actions">Acciones</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(row, idx) in tutorSubjects" :key="row.id">
                  <td>{{ idx + 1 }}</td>
                  <td><code>{{ row.subjectCode }}</code></td>
                  <td>{{ row.subjectName }}</td>
                  <td>{{ row.teacherName }}</td>
                  <td v-if="isEditable">
                    <div class="row-actions">
                      <button type="button" class="link-btn" @click="editSubjectRow(row)">Editar</button>
                      <button type="button" class="link-btn danger" @click="handleRemoveSubject(row)">Eliminar</button>
                    </div>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </UiCard>
      </template>
    </div>
  </UiBasePage>
</template>

<style scoped>
.roster-stack {
  display: flex;
  flex-direction: column;
  gap: 1rem;
  width: 100%;
  max-width: 100%;
  min-width: 0;
  overflow-x: hidden;
  box-sizing: border-box;
}
.roster-stack > * {
  width: 100%;
  min-width: 0;
  max-width: 100%;
  box-sizing: border-box;
}
.roster-stack :deep(.card) {
  width: 100%;
  min-width: 0;
  max-width: 100%;
  overflow-x: hidden;
  box-sizing: border-box;
}
.roster-stack :deep(.message) {
  min-width: 0;
  max-width: 100%;
  overflow-wrap: anywhere;
  box-sizing: border-box;
}
.roster-stack :deep(.message > *) {
  min-width: 0;
}
.roster-stack :deep(.badge) {
  white-space: normal;
  max-width: 100%;
  text-align: left;
}
.roster-stack :deep(.btn) {
  max-width: 100%;
  white-space: normal;
}
.roster-toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1rem;
  width: 100%;
  min-width: 0;
}
.toolbar-actions { display: flex; flex-wrap: wrap; gap: 0.75rem; min-width: 0; max-width: 100%; }
.field-inline { display: flex; flex-direction: column; gap: 0.35rem; flex: 1 1 220px; min-width: 0; max-width: 100%; }
.field-inline span { font-size: 0.85rem; font-weight: 600; }
.field-inline select,
.roster-form input,
.roster-form select,
.cell-input,
.cell-select {
  box-sizing: border-box;
  width: 100%;
  min-width: 0;
  max-width: 100%;
  padding: 0.42rem 0.55rem;
  border: 1px solid var(--input-border, var(--color-border));
  border-radius: 6px;
  background: var(--input-bg, var(--color-surface-white, #ffffff));
  color: var(--color-text-primary, inherit);
  font-size: 0.85rem;
}
.col-email { width: 18%; }
.col-fullname { width: 20%; }
.col-career { width: 15%; }
.col-shift { width: 11%; }
.col-group { width: 12%; }
.col-semester { width: 8%; }
.col-actions { width: 16%; }
.auth-col-key { width: 6%; }
.auth-col-email { width: 17%; }
.auth-col-name { width: 16%; }
.auth-col-career { width: 15%; }
.auth-col-shift { width: 8%; }
.auth-col-group { width: 7%; }
.auth-col-sem { width: 5%; }
.auth-col-students { width: 6%; }
.auth-col-status { width: 10%; }
.auth-col-actions { width: 10%; }
.pend-col-email { width: 26%; }
.pend-col-name { width: 26%; }
.pend-col-status { width: 12%; }
.pend-col-date { width: 16%; }
.pend-col-actions { width: 20%; }
.rej-col-email { width: 22%; }
.rej-col-name { width: 20%; }
.rej-col-reason { width: 28%; }
.rej-col-date { width: 14%; }
.rej-col-actor { width: 16%; }
.stu-col-no { width: 5%; }
.stu-col-mat { width: 13%; }
.stu-col-first { width: 20%; }
.stu-col-pat { width: 16%; }
.stu-col-mat-last { width: 16%; }
.stu-col-sex { width: 7%; }
.stu-col-rep { width: 11%; }
.stu-col-actions { width: 12%; }
.subj-col-no { width: 6%; }
.subj-col-code { width: 16%; }
.subj-col-name { width: 34%; }
.subj-col-teacher { width: 30%; }
.subj-col-actions { width: 14%; }
.mb-12 { margin-bottom: 0.75rem; }
.student-entry-form { margin-bottom: 0.75rem; }
.repeating-field {
  display: flex;
  align-items: center;
  min-height: 38px;
}
.export-preview-hint {
  margin: 0 0 0.85rem;
  font-size: 0.82rem;
  color: var(--color-text-secondary, #64748b);
}
.student-table-wrap { margin: 0.5rem 0 0; }
.search-input {
  box-sizing: border-box;
  width: min(100%, 300px);
  padding: 0.42rem 0.65rem;
  border: 1px solid var(--input-border, var(--color-border));
  border-radius: 6px;
  background: var(--input-bg, var(--color-surface-white, #ffffff));
  color: var(--color-text-primary, inherit);
  font-size: 0.84rem;
}
.roster-tabs-header {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  border-bottom: 1px solid var(--color-border);
  padding-bottom: 0.65rem;
  margin-bottom: 1rem;
}
.roster-tabs-header .roster-tabs-bar {
  border-bottom: 0;
  padding-bottom: 0;
  margin-bottom: 0;
}
.roster-search-box {
  flex: 1 1 240px;
  display: flex;
  justify-content: flex-end;
  min-width: 0;
}
.warning-link { color: var(--color-warning-strong, #d97706); }
.reject-dialog-body {
  display: flex;
  flex-direction: column;
  gap: 0.85rem;
}
.reject-field {
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
  font-size: 0.85rem;
  font-weight: 600;
}
.reject-dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
  margin-top: 0.25rem;
}
.email-cell-stack,
.group-cell-stack {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.38rem;
  width: 100%;
  min-width: 0;
}
.group-switch {
  font-size: 0.74rem;
  line-height: 1.2;
  color: var(--color-text-secondary, #64748b);
  max-width: 100%;
}
.cell-input:disabled {
  opacity: 0.72;
  cursor: not-allowed;
}
.cell-input-conflict {
  border-color: var(--color-danger-strong, #dc2626);
}
.group-conflict-hint {
  font-size: 0.72rem;
  line-height: 1.25;
  font-weight: 600;
  color: var(--color-danger-strong, #dc2626);
}
.mt-12 { margin-top: 0.75rem; }
.section-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.75rem;
  margin-bottom: 0.85rem;
  width: 100%;
  min-width: 0;
}
.section-head > div:first-child { flex: 1 1 240px; min-width: 0; }
.section-head-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; min-width: 0; max-width: 100%; }
.section-title { margin: 0 0 0.35rem; font-size: 1.05rem; overflow-wrap: anywhere; }
.section-subtitle { margin: 0; font-size: 0.85rem; color: var(--color-text-secondary, #64748b); overflow-wrap: anywhere; }
.roster-form {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 170px), 1fr));
  gap: 0.85rem;
  align-items: end;
  width: 100%;
  min-width: 0;
}
.roster-form label { display: flex; flex-direction: column; gap: 0.3rem; font-size: 0.85rem; min-width: 0; }
.form-actions { display: flex; flex-wrap: wrap; gap: 0.5rem; justify-content: flex-end; align-items: center; min-width: 0; max-width: 100%; }
.table-wrap {
  margin: 0.75rem 0 0;
  border-radius: 0;
  width: 100%;
  max-width: 100%;
  min-width: 0;
  overflow-x: hidden;
}
.roster-table {
  width: 100%;
  max-width: 100%;
  table-layout: fixed;
  border-collapse: collapse;
  font-size: 0.86rem;
  white-space: normal;
}
.roster-table code {
  overflow-wrap: anywhere;
  word-break: break-word;
}
.roster-table th,
.roster-table td {
  text-align: left;
  padding: 0.52rem 0.45rem;
  border-bottom: 1px solid var(--color-border);
  vertical-align: middle;
  white-space: normal;
  overflow-wrap: anywhere;
  min-width: 0;
}
.roster-table th { font-weight: 600; font-size: 0.82rem; }
.manual-table td { vertical-align: top; }
.row-focused { background-color: var(--color-primary-subtle, rgba(27, 57, 106, 0.08)); }
.row-hint { display: inline-block; margin-top: 0.25rem; font-size: 0.72rem; font-weight: 600; color: var(--color-warning-strong, #d97706); }
.row-hint.hint-ok { color: var(--color-success-strong, #15803d); }
.manual-actions { display: flex; flex-wrap: wrap; gap: 0.3rem; align-items: center; }
.row-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; }
.status-pills { display: flex; flex-wrap: wrap; gap: 0.35rem; align-items: center; }
.reset-checks { display: flex; flex-wrap: wrap; gap: 0.5rem; align-items: center; }
.roster-tabs-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  border-bottom: 1px solid var(--color-border);
  padding-bottom: 0.65rem;
  margin-bottom: 1rem;
}
.roster-tab-btn {
  padding: 0.45rem 0.9rem;
  font-size: 0.875rem;
  font-weight: 600;
  color: var(--color-text-secondary, #475569);
  background: var(--color-bg-light, transparent);
  border: 1px solid var(--color-border);
  border-radius: 8px;
  cursor: pointer;
  transition: background-color 0.15s ease, border-color 0.15s ease, color 0.15s ease;
}
.roster-tab-btn:hover {
  border-color: var(--color-primary, #1b396a);
  color: var(--color-text-primary, inherit);
}
.roster-tab-btn.active {
  color: var(--color-white, #ffffff);
  background: var(--color-primary, #1b396a);
  border-color: var(--color-primary, #1b396a);
}
.link-btn { background: none; border: none; padding: 0; color: var(--color-accent, #1b396a); cursor: pointer; font-weight: 600; }
.link-btn.danger { color: var(--color-danger-strong, #dc2626); }
.btn-sm { padding: 0.28rem 0.6rem; font-size: 0.8rem; }
.btn-danger-outline { color: var(--color-danger-strong, #dc2626); border-color: var(--color-danger-strong, #dc2626); }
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
.error-list { margin: 0.5rem 0 0; padding-left: 1.25rem; font-size: 0.88rem; }
.empty-state { padding: 1rem 0; color: var(--color-text-muted); }
.prefill-map-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 260px), 1fr));
  gap: 0.75rem;
  width: 100%;
  min-width: 0;
}
.prefill-map-item {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  padding: 0.75rem 0.9rem;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  font-size: 0.84rem;
  line-height: 1.4;
  min-width: 0;
  max-width: 100%;
  overflow-wrap: anywhere;
  box-sizing: border-box;
}
.prefill-map-item span { color: var(--color-text-muted); }
.copy-subjects-bar {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.75rem;
  margin-bottom: 1rem;
  padding: 0.75rem;
  border: 1px dashed var(--color-border);
  border-radius: 8px;
  width: 100%;
  max-width: 100%;
  min-width: 0;
  box-sizing: border-box;
}
.copy-subjects-field {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  flex: 1 1 240px;
  min-width: 0;
  max-width: 100%;
  font-size: 0.84rem;
  font-weight: 600;
}
.copy-subjects-field select {
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
}
.sr-only {
  display: none;
}
</style>
