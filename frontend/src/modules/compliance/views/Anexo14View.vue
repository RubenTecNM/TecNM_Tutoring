<script setup lang="ts">
import DeliveryContextBanner from '../components/DeliveryContextBanner.vue'
import { computed, onMounted, ref } from 'vue'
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
import { tutorRosterApi } from '../../tutor-roster/api/tutorRosterApi'
import type { UserSignatureResponse } from '../../tutor-roster/types/tutorRoster'
import {
  formatDelayDuration,
  type Anexo14IncidenceCode,
  type Anexo14Payload,
  type Anexo14StudentRow,
  type DeliverableTask,
  type PlanTrabajoSignatureMode,
} from '../types/compliance'
import DeliverablePreviewPane from '../components/DeliverablePreviewPane.vue'

const route = useRoute()
const router = useRouter()

const currentUser = ref<UserResponse | null>(null)
const task = ref<DeliverableTask | null>(null)
const isLoading = ref(true)
const isSaving = ref(false)
const isReviewing = ref(false)
const isExporting = ref(false)
const isDirty = ref(false)
const errorMessage = ref('')
const successMessage = ref('')

// Vista previa
const isPreviewOpen = ref(false)
const previewError = ref('')

// Firma digital registrada en "Asignación y listas" (/roster)
const rosterSignature = ref<UserSignatureResponse | null>(null)
const isVerifying = ref(false)

const INCIDENCE_CATALOG: { code: Anexo14IncidenceCode; short: string; label: string }[] = [
  { code: 1, short: '1', label: '1. Competencia no alcanzada' },
  { code: 2, short: '2', label: '2. Inasistencias' },
  { code: 3, short: '3', label: '3. Indisciplina' },
  { code: 4, short: '4', label: '4. No entrega trab/pract' },
  { code: 5, short: '5', label: '5. Apoyo psicológico' },
  { code: 6, short: '6', label: '6. Apoyo económico (beca)' },
  { code: 7, short: '7', label: '7. Otro' },
]

const CAREER_OPTIONS = [
  { value: 'Ingeniería Informática', label: 'Ingeniería Informática' },
  { value: 'Ingeniería Industrial', label: 'Ingeniería Industrial' },
  { value: 'Ingeniería Electrónica', label: 'Ingeniería Electrónica' },
  { value: 'Ingeniería en Energías Renovables', label: 'Ingeniería en Energías Renovables' },
  { value: 'Ingeniería Mecánica', label: 'Ingeniería Mecánica' },
  { value: 'Ingeniería en Gestión Empresarial', label: 'Ingeniería en Gestión Empresarial' },
  { value: 'Ingeniería Mecatrónica', label: 'Ingeniería Mecatrónica' },
  { value: 'Ingeniería en Sistemas Computacionales', label: 'Ingeniería en Sistemas Computacionales' },
]

const MONTH_OPTIONS = [
  { value: 'Febrero', label: 'Febrero' },
  { value: 'Marzo', label: 'Marzo' },
  { value: 'Abril', label: 'Abril' },
  { value: 'Mayo', label: 'Mayo' },
  { value: 'Junio', label: 'Junio' },
  { value: 'Septiembre', label: 'Septiembre' },
  { value: 'Octubre', label: 'Octubre' },
  { value: 'Noviembre', label: 'Noviembre' },
  { value: 'Diciembre', label: 'Diciembre' },
]

const EVALUATION_OPTIONS = [
  { value: '1ra Evaluación Parcial', label: '1ra Evaluación Parcial' },
  { value: '2da Evaluación Parcial', label: '2da Evaluación Parcial' },
  { value: '3ra Evaluación Parcial', label: '3ra Evaluación Parcial' },
  { value: 'Evaluación Final / Ordinaria', label: 'Evaluación Final / Ordinaria' },
]

const EMPTY_SUBJECTS = ['', '', '', '', '', '']

const instituteName = ref('Instituto Tecnológico Superior de Monclova')
const career = ref('')
const semester = ref('')
const monthLabel = ref('')
const tutorName = ref('')
const groupName = ref('')
const classroom = ref('')
const partialEvaluation = ref('1ra Evaluación Parcial')
const subjects = ref<string[]>([...EMPTY_SUBJECTS])
const students = ref<Anexo14StudentRow[]>([])
const individualSessionsInput = ref('0')
const groupSessionsInput = ref('0')
const observations = ref('')
const reportDate = ref(new Date().toISOString().slice(0, 10))
const tutorSignatureConfirmed = ref(false)
const signatureMode = ref<PlanTrabajoSignatureMode>('name_confirmation')
const signatureDataUrl = ref<string | undefined>(undefined)
const coordinatorName = ref('')

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const isReviewer = computed(() => currentUser.value?.role === 'Reviewer')
const isSubmitted = computed(() => Boolean(task.value && isPersistedTask(task.value.id)
  && task.value.status !== 'Pending'))
const isReadOnly = computed(() =>
  isAdmin.value || isReviewer.value || isSubmitted.value,
)
const canVerify = computed(() =>
  isReviewer.value && isSubmitted.value && !task.value?.verifiedAt && !task.value?.coordinatorSignedAt && !task.value?.reviewedAt,
)
const canAuthorizeSign = computed(() =>
  isAdmin.value && isSubmitted.value && !task.value?.coordinatorSignedAt && !task.value?.reviewedAt,
)
const hasTutorDigitalSignature = computed(() =>
  Boolean(rosterSignature.value?.hasSignature || task.value?.hasTutorDigitalSignature),
)

const totalMarkedIncidences = computed(() =>
  students.value.reduce((acc, row) => {
    const rowCount = Object.values(row.incidencesBySubject).reduce(
      (sum, list) => sum + list.length,
      0,
    )
    return acc + rowCount
  }, 0),
)

function markDirty(): void {
  isDirty.value = true
}

function isIncidenceChecked(
  row: Anexo14StudentRow,
  subjectIdx: number,
  code: Anexo14IncidenceCode,
): boolean {
  return (row.incidencesBySubject[subjectIdx] ?? []).includes(code)
}

function toggleIncidence(
  row: Anexo14StudentRow,
  subjectIdx: number,
  code: Anexo14IncidenceCode,
): void {
  if (isReadOnly.value) return
  const current = row.incidencesBySubject[subjectIdx] ?? []
  if (current.includes(code)) {
    row.incidencesBySubject[subjectIdx] = current.filter((c) => c !== code)
  } else {
    row.incidencesBySubject[subjectIdx] = [...current, code].sort((a, b) => a - b)
  }
  markDirty()
}

function buildEmptyIncidences(count: number): Record<number, Anexo14IncidenceCode[]> {
  const map: Record<number, Anexo14IncidenceCode[]> = {}
  for (let i = 0; i < count; i++) map[i] = []
  return map
}

function addSubjectColumn(): void {
  if (isReadOnly.value || subjects.value.length >= 20) return
  const nextIdx = subjects.value.length
  subjects.value.push('')
  students.value.forEach(s => {
    s.incidencesBySubject[nextIdx] = []
  })
  markDirty()
}

function removeSubjectColumn(idx: number): void {
  if (isReadOnly.value || subjects.value.length <= 1) return
  subjects.value.splice(idx, 1)
  students.value.forEach(s => {
    const nextMap: Record<number, Anexo14IncidenceCode[]> = {}
    for (let i = 0; i < subjects.value.length; i++) {
      const sourceIdx = i < idx ? i : i + 1
      nextMap[i] = [...(s.incidencesBySubject[sourceIdx] ?? [])]
    }
    s.incidencesBySubject = nextMap
  })
  markDirty()
}

function addStudentRow(): void {
  if (isReadOnly.value) return
  students.value.push({
    listNumber: students.value.length + 1,
    controlNumber: '',
    studentName: '',
    incidencesBySubject: buildEmptyIncidences(subjects.value.length),
    observations: '',
  })
  markDirty()
}

function removeStudentRow(idx: number): void {
  if (isReadOnly.value || students.value.length <= 1) return
  students.value.splice(idx, 1)
  students.value.forEach((s, i) => {
    s.listNumber = i + 1
  })
  markDirty()
}

const careerOptions = computed(() =>
  !career.value || CAREER_OPTIONS.some((o) => o.value === career.value)
    ? CAREER_OPTIONS
    : [...CAREER_OPTIONS, { value: career.value, label: career.value }],
)

const rosterControlNumbers = computed(() =>
  new Set((task.value?.groupStudents ?? []).map((s) => s.controlNumber.trim().toUpperCase()).filter(Boolean)),
)

function isPrefilledStudent(row: Anexo14StudentRow): boolean {
  const ctrl = row.controlNumber.trim().toUpperCase()
  return ctrl.length > 0 && rosterControlNumbers.value.has(ctrl)
}

function hydrateForm(loadedTask: DeliverableTask, user: UserResponse | null): void {
  const pre = loadedTask.prefilledData ?? {}
  const saved = (loadedTask.formPayload ?? {}) as Partial<Anexo14Payload>

  instituteName.value = String(pre.plantel || saved.instituteName || 'Instituto Tecnológico Superior de Monclova')
  career.value = String(pre.carrera || saved.career || '')
  semester.value = String(pre.semestre || saved.semester || '')
  const month = loadedTask.reportingMonth
  const monthName = month
    ? new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' }).format(Date.UTC(2000, month - 1))
    : ''
  const expectedMonth = monthName
    ? monthName.charAt(0).toUpperCase() + monthName.slice(1)
    : ''
  monthLabel.value = expectedMonth || saved.monthLabel || ''
  tutorName.value = String(pre.docente_nombre || user?.name || saved.tutorName || 'Docente Tutor')
  groupName.value = String(pre.grupo || saved.groupName || '')
  classroom.value = saved.classroom || String(pre.aula ?? '')
  partialEvaluation.value = saved.partialEvaluation || '1ra Evaluación Parcial'

  const prefilledSubjects = (loadedTask.groupSubjects ?? []).map((s) => s.subjectName).filter(Boolean)
  subjects.value =
    Array.isArray(saved.subjects) && saved.subjects.length > 0
      ? [...saved.subjects]
      : prefilledSubjects.length > 0
        ? [...prefilledSubjects]
        : [...EMPTY_SUBJECTS]

  const subjectCount = subjects.value.length
  const rosterFallback: Anexo14StudentRow[] = (loadedTask.groupStudents ?? []).map((s, idx) => ({
    listNumber: idx + 1,
    controlNumber: s.controlNumber,
    studentName: s.fullName,
    incidencesBySubject: buildEmptyIncidences(subjectCount),
    observations: '',
  }))

  students.value =
    Array.isArray(saved.students) && saved.students.length > 0
      ? saved.students.map((s, idx) => {
          const incMap: Record<number, Anexo14IncidenceCode[]> = {}
          for (let i = 0; i < subjectCount; i++) {
            incMap[i] = [...(s.incidencesBySubject?.[i] ?? [])]
          }
          return {
            listNumber: idx + 1,
            controlNumber: s.controlNumber ?? '',
            studentName: s.studentName ?? '',
            incidencesBySubject: incMap,
            observations: s.observations ?? '',
          }
        })
      : rosterFallback

  individualSessionsInput.value = String(saved.individualSessions ?? 0)
  groupSessionsInput.value = String(saved.groupSessions ?? 0)
  observations.value = saved.observations ?? ''
  reportDate.value = saved.reportDate || new Date().toISOString().slice(0, 10)
  tutorSignatureConfirmed.value = Boolean(saved.tutorSignatureConfirmed)
  signatureMode.value = saved.signatureMode ?? 'name_confirmation'
  signatureDataUrl.value = saved.signatureDataUrl
  coordinatorName.value = saved.coordinatorName ?? ''
  isDirty.value = false
}

function buildPayload(): Anexo14Payload {
  return {
    instituteName: instituteName.value.trim(),
    career: career.value,
    semester: semester.value.trim(),
    monthLabel: monthLabel.value,
    tutorName: tutorName.value.trim(),
    groupName: groupName.value.trim(),
    classroom: classroom.value.trim(),
    partialEvaluation: partialEvaluation.value,
    subjects: subjects.value.map((s, i) => s.trim() || `Asignatura ${i + 1}`),
    students: students.value.map((s, idx) => ({
      listNumber: idx + 1,
      controlNumber: s.controlNumber.trim().toUpperCase(),
      studentName: s.studentName.trim(),
      incidencesBySubject: s.incidencesBySubject,
      observations: (s.observations ?? '').trim(),
    })),
    individualSessions: Number(individualSessionsInput.value),
    groupSessions: Number(groupSessionsInput.value),
    observations: observations.value.trim(),
    reportDate: reportDate.value,
    tutorSignatureConfirmed: tutorSignatureConfirmed.value,
    signatureMode: signatureMode.value,
    signatureDataUrl: signatureDataUrl.value,
    coordinatorName: coordinatorName.value.trim(),
  }
}

function validateForm(strictSubmit: boolean): string | null {
  const ind = Number(individualSessionsInput.value)
  const grp = Number(groupSessionsInput.value)
  if (!Number.isInteger(ind) || ind < 0 || !Number.isInteger(grp) || grp < 0) {
    return 'Las sesiones individuales y grupales deben ser números enteros mayores o iguales a 0.'
  }

  if (!strictSubmit) return null

  if (!instituteName.value.trim() || !career.value || !semester.value.trim() || !groupName.value.trim()) {
    return 'Completa los datos obligatorios del encabezado (Instituto, Carrera, Semestre y Grupo).'
  }
  const hasInvalidStudent = students.value.some((s) => !s.controlNumber.trim() || !s.studentName.trim())
  if (hasInvalidStudent) {
    return 'Todos los renglones de estudiantes deben incluir No. de Control y Nombre.'
  }
  if (!observations.value.trim()) {
    return 'Captura las Observaciones de la sesión y estrategias utilizadas.'
  }
  if (!hasTutorDigitalSignature.value) {
    return 'Debes cargar tu firma digital en "Asignación y listas" (/roster) antes de firmar y entregar el Anexo 14.'
  }
  if (!tutorSignatureConfirmed.value) {
    return 'Confirma la firma del tutor antes de entregar el Anexo 14.'
  }
  return null
}

async function loadAnexo14(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''

  try {
    currentUser.value = await me()
    const deliverableId = String(route.params.deliverableId ?? '')
    const [loaded, sig] = await Promise.all([
      complianceApi.getDeliverableForm(deliverableId),
      currentUser.value.role === 'User' || currentUser.value.role === 'Admin'
        ? tutorRosterApi.getOwnSignature().catch(() => null)
        : Promise.resolve(null),
    ])
    rosterSignature.value = sig
    task.value = loaded
    hydrateForm(loaded, currentUser.value)
    if (sig?.hasSignature && sig.dataUrl && !signatureDataUrl.value && currentUser.value.role === 'User') {
      signatureMode.value = 'image'
      signatureDataUrl.value = sig.dataUrl
    }
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

async function handleVerify(): Promise<void> {
  if (!canVerify.value || !task.value || isVerifying.value) return
  isVerifying.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    task.value = await complianceApi.verifyDeliverable(task.value.id)
    successMessage.value = 'Anexo 14 verificado con luz verde para autorización y firma de Coordinación.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isVerifying.value = false
  }
}

async function handleReview(): Promise<void> {
  if (!canAuthorizeSign.value || !task.value || isReviewing.value) return
  isReviewing.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    task.value = await complianceApi.authorizeSignDeliverable(task.value.id)
    successMessage.value = 'Anexo 14 autorizado y firmado por Coordinación.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isReviewing.value = false
  }
}

async function handleSave(submit: boolean): Promise<void> {
  if (!task.value || isSaving.value || isReadOnly.value) return

  const err = validateForm(submit)
  if (err) {
    errorMessage.value = err
    return
  }

  isSaving.value = true
  errorMessage.value = ''
  successMessage.value = ''

  try {
    const updated = await complianceApi.saveDeliverableForm(task.value.id, {
      formPayload: buildPayload() as unknown as Record<string, unknown>,
      submit,
    })
    task.value = updated
    isDirty.value = false
    successMessage.value = submit
      ? 'Anexo 14 — Seguimiento de la Trayectoria Académica entregado correctamente.'
      : 'Borrador del Anexo 14 guardado.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isSaving.value = false
  }
}

// Vista previa y exportación .docx / .xlsx
function openPreview(): void {
  if (!task.value) return
  previewError.value = ''
  isPreviewOpen.value = true
}

async function handleExport(format: 'docx' | 'xlsx' = 'docx'): Promise<void> {
  if (!task.value || isExporting.value) return

  if (isDirty.value && !window.confirm('Hay cambios sin guardar. ¿Deseas exportar la última versión guardada?')) {
    return
  }

  isExporting.value = true
  errorMessage.value = ''
  previewError.value = ''

  try {
    await complianceApi.downloadDeliverableTemplate(task.value, undefined, undefined, format)
    successMessage.value = format === 'xlsx'
      ? 'Anexo 14 exportado a Excel (.xlsx) con asignaturas dinámicas y firmas.'
      : 'Anexo 14 exportado a Word (.docx) con asignaturas dinámicas y firmas.'
  } catch (error) {
    const normalized = normalizeApiError(error)
    const msg =
      normalized.status === 404
        ? 'No se encontró el anexo para exportar.'
        : normalized.status === 503
          ? 'La plantilla de exportación no está disponible.'
          : normalized.message
    if (isPreviewOpen.value) {
      previewError.value = msg
    } else {
      errorMessage.value = msg
    }
  } finally {
    isExporting.value = false
  }
}

function goBack(): void {
  void router.push({ name: 'compliance-dashboard' })
}

useUnsavedChangesGuard(isDirty, 'Hay cambios sin guardar en el Anexo 14. ¿Deseas salir?')

onMounted(() => {
  void loadAnexo14()
})
</script>

<template>
  <UiBasePage
    fluid
    title="Anexo 14 — Formato de Seguimiento de la Trayectoria Académica"
    description="Programa Institucional de Tutoría · Plantilla oficial: Anexo 14.docx"
  >
    <template #actions>
      <div class="top-actions">
        <UiButton v-if="canVerify" variant="primary" :loading="isVerifying" @click="handleVerify">
          Dar luz verde
        </UiButton>
        <UiButton v-if="canAuthorizeSign" variant="primary" :loading="isReviewing" @click="handleReview">
          Autorizar y firmar
        </UiButton>
        <UiButton variant="secondary" @click="goBack">
          ← Volver a Cumplimiento
        </UiButton>
        <UiButton variant="secondary" :disabled="isLoading" @click="openPreview">
          Vista previa
        </UiButton>
        <UiButton variant="secondary" :loading="isExporting" :disabled="isLoading" @click="handleExport('docx')">
          Exportar .docx
        </UiButton>
        <UiButton variant="secondary" :loading="isExporting" :disabled="isLoading" @click="handleExport('xlsx')">
          Exportar .xlsx
        </UiButton>
        <UiButton
          v-if="!isReadOnly"
          variant="secondary"
          :loading="isSaving"
          :disabled="isLoading"
          @click="handleSave(false)"
        >
          Guardar borrador
        </UiButton>
        <UiButton
          v-if="!isReadOnly"
          variant="primary"
          :loading="isSaving"
          :disabled="isLoading || !hasTutorDigitalSignature"
          @click="handleSave(true)"
        >
          Guardar y entregar
        </UiButton>
      </div>
    </template>

    <DeliveryContextBanner v-if="task" :task="task" />

    <UiAlert
      v-if="successMessage"
      tone="success"
      title="Operación exitosa"
      dismissible
      @dismiss="successMessage = ''"
    >
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="errorMessage" tone="danger" title="Validación">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="isLoading" tone="info" title="Cargando Anexo 14..." />

    <template v-else-if="task">
      <!-- 1. Encabezado y Datos Generales -->
      <div class="anexo-block">
        <UiCard
          title="1. Encabezado y Datos Generales"
          description="Programa Institucional de Tutoría — Los campos institucionales y de asignación vienen prellenados y bloqueados; captura aula y evaluación parcial."
        >
          <div class="status-strip">
            <div class="status-meta">
              <DeliverableStatusBadge :status="task.status" />
              <UiBadge v-if="task.coordinatorSignedAt || task.reviewedAt" tone="success">Autorizado y firmado</UiBadge>
              <UiBadge v-else-if="task.verifiedAt" tone="info">Verificado (luz verde)</UiBadge>
              <UiBadge v-if="task.delayDays > 0" tone="danger">
                Con retraso: {{ formatDelayDuration(task.delayDays, task.delayLabel) }}
              </UiBadge>
              <UiBadge tone="info">Asignaturas: {{ subjects.length }}</UiBadge>
              <UiBadge tone="info">Estudiantes: {{ students.length }}</UiBadge>
              <UiBadge :tone="totalMarkedIncidences > 0 ? 'warning' : 'success'">
                Incidencias marcadas: {{ totalMarkedIncidences }}
              </UiBadge>
            </div>
            <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
          </div>

          <div class="header-grid">
            <UiField v-model="instituteName" label="Instituto Tecnológico *" :disabled="true" />
            <UiField v-model="career" label="Carrera *" as="select" :options="careerOptions" :disabled="true" />
            <UiField v-model="semester" label="Semestre *" placeholder="Ej. 1er Semestre" :disabled="true" />
            <UiField v-model="monthLabel" label="Mes *" as="select" :options="MONTH_OPTIONS.some((option) => option.value === monthLabel) || !monthLabel
              ? MONTH_OPTIONS : [...MONTH_OPTIONS, { value: monthLabel, label: monthLabel }]" :disabled="true" />
            <UiField v-model="tutorName" label="Tutor *" :disabled="true" />
            <UiField v-model="groupName" label="Grupo *" placeholder="Ej. 1°A" :disabled="true" />
            <UiField v-model="classroom" label="Aula *" placeholder="Ej. A-102" :disabled="isReadOnly" @update:model-value="markDirty" />
            <UiField
              v-model="partialEvaluation"
              label="Evaluación parcial (Nivel de desempeño) *"
              as="select"
              :options="EVALUATION_OPTIONS"
              :disabled="isReadOnly"
              @update:model-value="markDirty"
            />
          </div>
        </UiCard>
      </div>

      <!-- 2. Matriz de Estudiantes, Asignaturas Dinámicas e Incidencias (1-7) -->
      <div class="anexo-block">
        <UiCard
          :title="`2. Matriz de Estudiantes, Asignaturas (${subjects.length}) e Incidencias (1 a 7)`"
          description="Agrega o quita asignaturas dinámicamente (4, 6, 8, 10...) y marca los códigos de incidencia (1 a 7) más observaciones individuales por estudiante."
        >
          <div class="legend-bar" aria-label="Catálogo de incidencias">
            <span v-for="inc in INCIDENCE_CATALOG" :key="inc.code" class="legend-chip">
              {{ inc.label }}
            </span>
          </div>

          <div class="subjects-toolbar">
            <div class="subjects-grid">
              <div v-for="(_, idx) in subjects" :key="`subj-${idx}`" class="subject-input-item">
                <UiField
                  v-model="subjects[idx]"
                  :label="`Asignatura ${idx + 1}`"
                  :disabled="isReadOnly"
                  @update:model-value="markDirty"
                />
                <button
                  v-if="!isReadOnly && subjects.length > 1"
                  type="button"
                  class="remove-subj-btn"
                  :title="`Quitar asignatura ${idx + 1}`"
                  @click="removeSubjectColumn(idx)"
                >
                  ✕
                </button>
              </div>
            </div>
            <div v-if="!isReadOnly" class="subjects-actions">
              <UiButton variant="secondary" class="btn-sm" :disabled="subjects.length >= 20" @click="addSubjectColumn">
                + Agregar asignatura
              </UiButton>
            </div>
          </div>

          <div class="matrix-wrap">
            <table class="matrix-table" aria-label="Matriz de seguimiento de trayectoria académica">
              <thead>
                <tr>
                  <th scope="col" class="col-num">#</th>
                  <th scope="col" class="col-ctrl">No. de Control</th>
                  <th scope="col" class="col-name">Nombre del estudiante</th>
                  <th v-for="(subj, sIdx) in subjects" :key="`th-${sIdx}`" scope="col" class="col-subj">
                    <span class="subj-head-idx">Asig. {{ sIdx + 1 }}</span>
                    <span class="subj-head-name">{{ subj || `Asignatura ${sIdx + 1}` }}</span>
                  </th>
                  <th scope="col" class="col-obs">Observaciones individuales</th>
                  <th v-if="!isReadOnly" scope="col" class="col-del">Quitar</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(row, rIdx) in students" :key="`row-${rIdx}`">
                  <td class="col-num">{{ row.listNumber }}</td>
                  <td class="col-ctrl">
                    <input
                      v-model="row.controlNumber"
                      type="text"
                      class="cell-input mono"
                      placeholder="I12345678"
                      :disabled="isReadOnly || isPrefilledStudent(row)"
                      :aria-label="`No. de control fila ${row.listNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td class="col-name">
                    <input
                      v-model="row.studentName"
                      type="text"
                      class="cell-input"
                      placeholder="Apellido Paterno Apellido Materno Nombre(s)"
                      :disabled="isReadOnly || isPrefilledStudent(row)"
                      :aria-label="`Nombre fila ${row.listNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td v-for="(_, sIdx) in subjects" :key="`cell-${rIdx}-${sIdx}`" class="col-subj">
                    <div class="inc-pills">
                      <button
                        v-for="inc in INCIDENCE_CATALOG"
                        :key="inc.code"
                        type="button"
                        class="inc-btn"
                        :class="{ active: isIncidenceChecked(row, sIdx, inc.code) }"
                        :title="inc.label"
                        :aria-pressed="isIncidenceChecked(row, sIdx, inc.code)"
                        :disabled="isReadOnly"
                        @click="toggleIncidence(row, sIdx, inc.code)"
                      >
                        {{ inc.short }}
                      </button>
                    </div>
                  </td>
                  <td class="col-obs">
                    <input
                      v-model="row.observations"
                      type="text"
                      class="cell-input"
                      placeholder="Observación individual..."
                      :disabled="isReadOnly"
                      :aria-label="`Observaciones individuales fila ${row.listNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td v-if="!isReadOnly" class="col-del">
                    <button
                      type="button"
                      class="remove-row-btn"
                      :disabled="students.length <= 1"
                      @click="removeStudentRow(rIdx)"
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <div v-if="!isReadOnly" class="matrix-footer">
            <UiButton variant="secondary" class="btn-sm" @click="addStudentRow">
              + Agregar estudiante
            </UiButton>
          </div>
        </UiCard>
      </div>

      <!-- 3. Sesiones, Observaciones y Firmas -->
      <div class="anexo-block">
        <UiCard
          title="3. Sesiones de Tutoría, Observaciones y Firmas"
          description="Registra el número de sesiones realizadas, estrategia utilizada y validación de firmas."
        >
          <div class="sessions-grid">
            <UiField
              v-model="individualSessionsInput"
              label="Sesiones individuales de tutoría *"
              type="number"
              min="0"
              :disabled="isReadOnly"
              @update:model-value="markDirty"
            />
            <UiField
              v-model="groupSessionsInput"
              label="Sesiones grupales de tutoría *"
              type="number"
              min="0"
              :disabled="isReadOnly"
              @update:model-value="markDirty"
            />
            <UiField
              v-model="reportDate"
              label="Fecha *"
              type="date"
              :disabled="isReadOnly"
              @update:model-value="markDirty"
            />
          </div>

          <div class="form-field-textarea">
            <label for="anexo14-observations" class="textarea-label">
              Observaciones (descripción de la sesión, eventos que dificultan el alcance de la competencia y estrategia utilizada) *
            </label>
            <textarea
              id="anexo14-observations"
              v-model="observations"
              rows="4"
              class="custom-textarea"
              :disabled="isReadOnly"
              placeholder="Anota cada evento que dificulte el alcance de la competencia y qué estrategia se utilizó para lograrlo..."
              @input="markDirty"
            />
          </div>

          <div class="signatures-grid">
            <div class="sign-box">
              <span class="sign-heading">Firma electrónica del Tutor (desde Asignación y listas)</span>

              <UiAlert
                v-if="!hasTutorDigitalSignature && !isReadOnly"
                tone="warning"
                title="Firma digital pendiente de cargar"
              >
                <UiText>
                  Para firmar y entregar el Anexo 14 debes subir primero tu firma digital en el módulo de
                  <strong>Asignación y listas</strong>.
                </UiText>
                <div class="mt-8">
                  <UiButton variant="primary" class="btn-sm" @click="router.push('/roster')">
                    Ir a Asignación y listas (/roster)
                  </UiButton>
                </div>
              </UiAlert>

              <template v-else>
                <UiBadge tone="success">Firma digital institucional registrada</UiBadge>
                <img
                  v-if="rosterSignature?.dataUrl || signatureDataUrl"
                  :src="rosterSignature?.dataUrl || signatureDataUrl"
                  alt="Firma digital del tutor"
                  class="signature-img"
                />
              </template>

              <label class="confirm-checkbox">
                <input
                  v-model="tutorSignatureConfirmed"
                  type="checkbox"
                  :disabled="isReadOnly || !hasTutorDigitalSignature"
                  @change="markDirty"
                />
                <span>Confirmo y firmo electrónicamente como Tutor: <strong>{{ tutorName }}</strong></span>
              </label>
            </div>

            <div class="sign-box">
              <span class="sign-heading">Autorización y Firma de Coordinación de Tutorías</span>
              <UiField
                v-model="coordinatorName"
                label="Nombre de la Coordinadora de Tutoría"
                :disabled="!isReadOnly"
                @update:model-value="markDirty"
              />
              <div class="status-meta">
                <UiBadge v-if="task.coordinatorSignedAt || task.reviewedAt" tone="success">
                  Autorizado y firmado por Coordinación
                </UiBadge>
                <UiBadge v-else-if="task.verifiedAt" tone="info">
                  Verificado por Revisor(a) · Listo para firma
                </UiBadge>
                <UiBadge v-else tone="warning">
                  Pendiente de autorización/firma
                </UiBadge>
              </div>
              <span class="hint-text">
                La firma digital de Coordinación se incrusta automáticamente al exportar en Word (.docx) y Excel (.xlsx) una vez autorizado.
              </span>
            </div>
          </div>
        </UiCard>
      </div>
    </template>

    <!-- Diálogo de Vista Previa (DOCX / PDF) -->
    <UiDialog v-model="isPreviewOpen" title="Vista previa: Anexo 14 — Trayectoria Académica" class="compliance-preview-dialog">
      <div class="dialog-body">
        <UiAlert v-if="previewError" tone="danger" title="No se pudo descargar">
          <UiText>{{ previewError }}</UiText>
        </UiAlert>
        <UiAlert v-if="isDirty" tone="warning" title="Cambios sin guardar">
          <UiText>La vista previa muestra la captura actual. La exportación usa la última versión guardada.</UiText>
        </UiAlert>
        <DeliverablePreviewPane v-if="task" :task="task">
          <div class="docx-preview" tabindex="0" role="region" aria-label="Contenido del documento">
            <div class="docx-header">
              <h3>ANEXO 14 · FORMATO DE SEGUIMIENTO DE LA TRAYECTORIA ACADÉMICA</h3>
              <p>{{ instituteName }} · {{ career }} · {{ semester }} · Grupo {{ groupName }} (Aula {{ classroom }})</p>
              <p>Mes: {{ monthLabel }} · {{ partialEvaluation }} · Tutor: {{ tutorName }}</p>
            </div>
            <table class="docx-table">
              <thead>
                <tr>
                  <th>#</th>
                  <th>No. Control</th>
                  <th>Estudiante</th>
                  <th v-for="(s, idx) in subjects" :key="`p-${idx}`">{{ s || `Asignatura ${idx + 1}` }}</th>
                  <th>Observaciones individuales</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="row in students" :key="row.listNumber">
                  <td>{{ row.listNumber }}</td>
                  <td>{{ row.controlNumber }}</td>
                  <td>{{ row.studentName }}</td>
                  <td v-for="(_, sIdx) in subjects" :key="`pc-${row.listNumber}-${sIdx}`">
                    {{ (row.incidencesBySubject[sIdx] ?? []).join(', ') || '—' }}
                  </td>
                  <td>{{ row.observations || '—' }}</td>
                </tr>
              </tbody>
            </table>
            <p><strong>Sesiones Individuales:</strong> {{ individualSessionsInput }} · <strong>Sesiones Grupales:</strong> {{ groupSessionsInput }} · <strong>Fecha:</strong> {{ reportDate }}</p>
            <p><strong>Observaciones:</strong> {{ observations || '—' }}</p>
            <div class="docx-signs">
              <div><strong>Firma del tutor:</strong> {{ tutorName }}</div>
              <div><strong>Coordinador de Tutoría:</strong> {{ coordinatorName }}</div>
            </div>
          </div>
        </DeliverablePreviewPane>
        <div class="dialog-actions">
          <UiButton variant="secondary" @click="isPreviewOpen = false">Cerrar</UiButton>
          <UiButton variant="secondary" :loading="isExporting" @click="handleExport('xlsx')">Exportar .xlsx</UiButton>
          <UiButton variant="primary" :loading="isExporting" @click="handleExport('docx')">Exportar .docx</UiButton>
        </div>
      </div>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.anexo-block {
  margin-bottom: 1.25rem;
}

.anexo-block:last-child {
  margin-bottom: 0;
}

.top-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.status-strip {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-bottom: 1rem;
}

.status-meta {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.header-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 0.875rem;
}

.legend-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
  margin-bottom: 1rem;
}

.legend-chip {
  font-size: 0.74rem;
  font-weight: 500;
  padding: 0.2rem 0.55rem;
  border-radius: 999px;
  background-color: var(--color-primary-subtle, #ebf3ff);
  color: var(--color-primary, #1b396a);
  border: 1px solid var(--color-border-medium, #cbd5e1);
}

.subjects-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 0.75rem;
  margin-bottom: 1rem;
}

.matrix-wrap {
  overflow-x: auto;
}

.matrix-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.8rem;
}

.matrix-table th,
.matrix-table td {
  border: 1px solid var(--color-border, #e2e8f0);
  padding: 0.4rem;
  text-align: left;
  vertical-align: middle;
}

.matrix-table th {
  background-color: var(--color-bg-light, #f8fafc);
  color: var(--color-primary, #1b396a);
}

.col-num { width: 36px; text-align: center; font-weight: 600; }
.col-ctrl { min-width: 120px; }
.col-name { min-width: 200px; }
.col-subj { min-width: 152px; }
.col-del { width: 52px; text-align: center; }

.subj-head-idx {
  display: block;
  font-size: 0.7rem;
  text-transform: uppercase;
  color: var(--color-text-secondary, #64748b);
}

.subj-head-name {
  font-size: 0.76rem;
  font-weight: 600;
}

.cell-input {
  width: 100%;
  padding: 0.3rem 0.45rem;
  font-size: 0.8rem;
  border: 1px solid var(--input-border, #cbd5e1);
  border-radius: 4px;
  background-color: var(--input-bg, #ffffff);
  color: var(--color-text-primary, #0f172a);
}

.cell-input.mono {
  font-family: monospace;
}

.inc-pills {
  display: flex;
  flex-wrap: wrap;
  gap: 0.2rem;
}

.inc-btn {
  width: 24px;
  height: 24px;
  padding: 0;
  border-radius: 4px;
  border: 1px solid var(--color-border-medium, #cbd5e1);
  background-color: var(--color-surface-white, #ffffff);
  color: var(--color-text-secondary, #475569);
  font-size: 0.72rem;
  font-weight: 700;
  cursor: pointer;
}

.inc-btn.active {
  background-color: var(--color-primary, #1b396a);
  border-color: var(--color-primary, #1b396a);
  color: #ffffff;
}

.remove-row-btn {
  border: 0;
  background: transparent;
  color: var(--color-danger-strong, #dc2626);
  font-weight: 700;
  cursor: pointer;
}

.matrix-footer {
  margin-top: 0.75rem;
}

.sessions-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 1rem;
  margin-bottom: 1rem;
}

.form-field-textarea {
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
  margin-bottom: 1rem;
}

.textarea-label {
  font-size: 0.875rem;
  font-weight: 500;
}

.custom-textarea {
  width: 100%;
  padding: 0.625rem 0.75rem;
  font-family: inherit;
  font-size: 0.875rem;
  background-color: var(--input-bg, #ffffff);
  color: var(--color-text-primary, #0f172a);
  border: 1px solid var(--input-border, #cbd5e1);
  border-radius: 6px;
  resize: vertical;
}

.signatures-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
  gap: 1rem;
}

.sign-box {
  display: flex;
  flex-direction: column;
  gap: 0.625rem;
  padding: 0.875rem;
  background-color: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
}

.sign-heading {
  font-size: 0.82rem;
  font-weight: 700;
  color: var(--color-primary, #1b396a);
}

.canvas-wrap {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.signature-canvas {
  border: 1px dashed var(--color-border-medium, #94a3b8);
  border-radius: 6px;
  background-color: #ffffff;
  touch-action: none;
  max-width: 100%;
}

.signature-img {
  max-height: 70px;
  max-width: 220px;
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 4px;
  background-color: #ffffff;
  padding: 0.25rem;
}

.confirm-checkbox {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.84rem;
  cursor: pointer;
}

.hint-text {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}


.dialog-body {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}


.docx-preview {
  padding: 1rem;
  background-color: #ffffff;
  color: #0f172a;
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
  max-height: min(30rem, 62dvh);
  overflow: auto;
  font-size: 0.78rem;
}

.docx-header {
  text-align: center;
  margin-bottom: 0.75rem;
}

.docx-header h3 {
  margin: 0;
  color: #1b396a;
  font-size: 0.92rem;
}

.docx-header p {
  margin: 0.2rem 0 0;
}

.docx-table {
  width: 100%;
  border-collapse: collapse;
  margin-bottom: 0.75rem;
  font-size: 0.72rem;
}

.docx-table th,
.docx-table td {
  border: 1px solid #cbd5e1;
  padding: 0.3rem;
}

.docx-table th {
  background-color: #f1f5f9;
}

.docx-signs {
  display: flex;
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 1rem;
  margin-top: 1rem;
  padding-top: 0.75rem;
  border-top: 1px solid #cbd5e1;
}

.dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
}

.btn-sm {
  padding: 0.3rem 0.7rem;
  font-size: 0.8125rem;
}

.subjects-toolbar {
  display: flex;
  flex-direction: column;
  gap: 0.65rem;
  margin-bottom: 1rem;
}

.subject-input-item {
  position: relative;
  display: flex;
  align-items: flex-end;
  gap: 0.35rem;
}

.subject-input-item > :first-child {
  flex: 1 1 auto;
  min-width: 0;
}

.remove-subj-btn {
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
  color: var(--color-danger-strong, #dc2626);
  border-radius: 6px;
  height: 36px;
  width: 32px;
  cursor: pointer;
  flex-shrink: 0;
}

.subjects-actions {
  display: flex;
  justify-content: flex-start;
}

.col-obs {
  min-width: 190px;
}

.mt-8 {
  margin-top: 0.5rem;
}
</style>
