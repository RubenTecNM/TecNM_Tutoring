<script setup lang="ts">
import DeliveryContextBanner from '../components/DeliveryContextBanner.vue'
import { computed, nextTick, onMounted, ref } from 'vue'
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
import { getAcademicPeriods, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { useUnsavedChangesGuard } from '../../../shared/composables/useUnsavedChangesGuard'
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { complianceApi, isPersistedTask } from '../api/complianceApi'
import { DeliverableStatusBadge } from '../components'
import { readWordSignature } from '../wordSignature'
import { buildDefaultSessions } from '../planWorkSchedule'
import type {
  DeliverableTask,
  PlanTrabajoPayload,
  PlanTrabajoSignatureMode,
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

// Firma en canvas opcional
const signatureCanvas = ref<HTMLCanvasElement | null>(null)
const isDrawing = ref(false)

const NORMATIVE_MONTHLY_ACTIVITIES = [
  'Tutorías individuales.',
  'Asistencia Obligatoria.',
  'Anexos 14, 15, 19-A y 19 según corresponda.',
  'Monitoreo de alumnos con faltas, reprobación, disciplina, etc.',
  'Diferentes actividades de acuerdo a las necesidades, sugerencias y propuestas del grupo tutorado y por la Coordinación de Tutorías.',
]

const CAREER_OPTIONS = [
  { value: 'Ingeniería en Sistemas Computacionales', label: 'Ingeniería en Sistemas Computacionales' },
  { value: 'Ingeniería Industrial', label: 'Ingeniería Industrial' },
  { value: 'Ingeniería Mecánica', label: 'Ingeniería Mecánica' },
  { value: 'Ingeniería Electrónica', label: 'Ingeniería Electrónica' },
  { value: 'Ingeniería en Gestión Empresarial', label: 'Ingeniería en Gestión Empresarial' },
  { value: 'Ingeniería en Energías Renovables', label: 'Ingeniería en Energías Renovables' },
  { value: 'Ingeniería Informática', label: 'Ingeniería Informática' },
]

const SHIFT_OPTIONS = [
  { value: 'Matutino', label: 'Matutino' },
  { value: 'Vespertino', label: 'Vespertino' },
]

const SIGNATURE_MODE_OPTIONS: { value: PlanTrabajoSignatureMode; label: string }[] = [
  { value: 'name_confirmation', label: 'Confirmación con nombre del tutor' },
  { value: 'canvas', label: 'Firma dibujada en pantalla (canvas)' },
  { value: 'image', label: 'Cargar imagen de firma (PNG/JPG)' },
]

const form = ref<PlanTrabajoPayload>({
  semesterLabel: '',
  groupSemester: '1°A (1er Semestre)',
  career: 'Ingeniería en Sistemas Computacionales',
  shift: 'Matutino',
  generalObjective: '',
  sessions: buildDefaultSessions(),
  monthlyActivitiesConfirmed: true,
  monthlyActivitiesNotes: '',
  tutorName: '',
  tutorSignatureConfirmed: false,
  signatureMode: 'name_confirmation',
  signatureDataUrl: undefined,
})

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const isSubmitted = computed(() =>
  Boolean(task.value && isPersistedTask(task.value.id) && task.value.status !== 'Pending'),
)
const isReadOnly = computed(() =>
  isAdmin.value || isSubmitted.value || Boolean(task.value?.blockingReport),
)
const canReview = computed(() => isAdmin.value && isSubmitted.value && !task.value?.reviewedAt)

const completedSessionsCount = computed(() =>
  form.value.sessions.filter(
    (s) => s.title.trim() && s.objective.trim() && s.strategicActivities.trim(),
  ).length,
)

function markDirty(): void {
  isDirty.value = true
}

function hydrateForm(loadedTask: DeliverableTask, user: UserResponse | null, period?: AcademicPeriod): void {
  const pre = loadedTask.prefilledData ?? {}
  const saved = (loadedTask.formPayload ?? {}) as Partial<PlanTrabajoPayload>
  const defaultPeriodLabel = String(period?.label ?? pre.periodo ?? `Periodo ${loadedTask.periodoId}`)

  const savedSessions = Array.isArray(saved.sessions) && saved.sessions.length === 16
    ? saved.sessions
    : buildDefaultSessions(loadedTask.periodoId, defaultPeriodLabel, period)

  form.value = {
    semesterLabel: saved.semesterLabel || defaultPeriodLabel,
    groupSemester: saved.groupSemester || String(pre.grupo ?? '1°A (1er Semestre)'),
    career: saved.career || String(pre.carrera ?? 'Ingeniería en Sistemas Computacionales'),
    shift: saved.shift === 'Vespertino' ? 'Vespertino' : 'Matutino',
    generalObjective: saved.generalObjective ?? '',
    sessions: savedSessions.map((s, idx) => ({
      sessionNumber: idx + 1,
      dateRange: s.dateRange ?? '',
      title: s.title ?? '',
      objective: s.objective ?? '',
      strategicActivities: s.strategicActivities ?? '',
    })),
    monthlyActivitiesConfirmed: saved.monthlyActivitiesConfirmed ?? true,
    monthlyActivitiesNotes: saved.monthlyActivitiesNotes ?? '',
    tutorName:
      saved.tutorName ||
      String(pre.docente_nombre ?? '') ||
      user?.name ||
      'Docente Tutor',
    tutorSignatureConfirmed: Boolean(saved.tutorSignatureConfirmed),
    signatureMode: saved.signatureMode ?? 'name_confirmation',
    signatureDataUrl: saved.signatureDataUrl,
  }
  isDirty.value = false
}

async function loadPlanTrabajo(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''

  try {
    currentUser.value = await me()
    const deliverableId = String(route.params.deliverableId ?? '')
    const loaded = await complianceApi.getDeliverableForm(deliverableId)
    task.value = loaded
    const periods = await getAcademicPeriods().catch(() => [])
    hydrateForm(loaded, currentUser.value, periods.find(period => period.id === loaded.periodoId))
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

function validateBeforeSubmit(): string | null {
  if (!form.value.semesterLabel.trim() || !form.value.groupSemester.trim() || !form.value.career) {
    return 'Completa Periodo, Grupo/Semestre y Carrera en el encabezado.'
  }
  if (!form.value.generalObjective.trim()) {
    return 'Captura el Objetivo General del Curso.'
  }
  if (completedSessionsCount.value < 16) {
    return `Completa las 16 sesiones semanales (llevas ${completedSessionsCount.value} de 16 con título, objetivo y actividades).`
  }
  if (!form.value.monthlyActivitiesConfirmed) {
    return 'Confirma las actividades mensuales normativas.'
  }
  if (!form.value.tutorSignatureConfirmed) {
    return 'Confirma la firma del tutor en la sección TUTOR antes de entregar.'
  }
  return null
}

async function handleSave(submit: boolean): Promise<void> {
  if (!task.value || isSaving.value || isReadOnly.value) return

  if (submit) {
    const err = validateBeforeSubmit()
    if (err) {
      errorMessage.value = err
      return
    }
  }

  isSaving.value = true
  errorMessage.value = ''
  successMessage.value = ''

  try {
    const updated = await complianceApi.saveDeliverableForm(task.value.id, {
      formPayload: { ...form.value },
      submit,
    })
    task.value = updated
    isDirty.value = false
    successMessage.value = submit
      ? 'Plan de Trabajo de Tutorías entregado correctamente.'
      : 'Borrador del Plan de Trabajo guardado.'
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
    successMessage.value = 'Plan de Trabajo marcado como revisado.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isReviewing.value = false
  }
}

// Firma en canvas HTML5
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
  form.value.signatureDataUrl = signatureCanvas.value.toDataURL('image/png')
  markDirty()
}

function clearCanvas(): void {
  const canvas = signatureCanvas.value
  if (canvas) {
    const ctx = canvas.getContext('2d')
    ctx?.clearRect(0, 0, canvas.width, canvas.height)
  }
  form.value.signatureDataUrl = undefined
  markDirty()
}

async function handleSignatureImageUpload(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return

  input.value = ''
  try {
    form.value.signatureDataUrl = await readWordSignature(file)
    markDirty()
  } catch (error) {
    errorMessage.value = error instanceof Error ? error.message : 'No se pudo leer la firma.'
  }
}
async function onSignatureModeChange(mode: string): Promise<void> {
  form.value.signatureMode = mode as PlanTrabajoSignatureMode
  markDirty()
  if (mode === 'canvas') {
    await nextTick()
  }
}

// Vista previa y exportación
function openPreview(): void {
  if (!task.value) return
  previewError.value = ''
  isPreviewOpen.value = true
}

async function handleExport(): Promise<void> {
  if (!task.value || isExporting.value) return

  if (!isReadOnly.value && isDirty.value) {
    await handleSave(false)
    if (isDirty.value) return
  }

  isExporting.value = true
  errorMessage.value = ''
  previewError.value = ''

  try {
    await complianceApi.downloadDeliverableTemplate(task.value)
    successMessage.value = 'Plan de Trabajo exportado desde la plantilla oficial.'
  } catch (error) {
    const normalized = normalizeApiError(error)
    const msg =
      normalized.status === 404
        ? 'No se encontró el Plan de Trabajo para exportar.'
        : normalized.status === 503
          ? 'La plantilla de Word no está disponible.'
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

useUnsavedChangesGuard(isDirty, 'Hay cambios sin guardar en el Plan de Trabajo. ¿Deseas salir?')

onMounted(() => {
  void loadPlanTrabajo()
})
</script>

<template>
  <UiBasePage
    fluid
    title="Plan de Trabajo de Tutorías"
    description="Instituto Tecnológico Superior de Monclova · Programa Institucional de Tutorías (FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx)"
  >
    <template #actions>
      <div class="top-actions">
        <UiButton variant="secondary" @click="goBack">
          ← Volver a Cumplimiento
        </UiButton>
        <UiButton variant="secondary" :disabled="isLoading" @click="openPreview">
          Vista previa
        </UiButton>
        <UiButton variant="secondary" :loading="isExporting" :disabled="isLoading" @click="handleExport">
          Exportar .docx
        </UiButton>
        <UiButton v-if="canReview" variant="primary" :loading="isReviewing" @click="handleReview">
          Marcar como revisado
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
          :disabled="isLoading"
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

    <UiAlert v-if="errorMessage" tone="danger" title="Aviso">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="isLoading" tone="info" title="Cargando Plan de Trabajo..." />

    <template v-else-if="task">
      <!-- 1. Encabezado y Datos Generales -->
      <div class="plan-block">
        <UiCard
          title="1. Encabezado y Datos Generales"
          description="Datos pre-rellenados desde PostgreSQL; edita los campos aplicables al grupo tutorado."
        >
          <div class="status-strip">
            <div class="status-meta">
              <DeliverableStatusBadge :status="task.status" />
              <UiBadge v-if="task.reviewedAt" tone="success">Revisado</UiBadge>
              <UiBadge tone="info">Sesiones completas: {{ completedSessionsCount }} / 16</UiBadge>
              <code class="meta-code">Clave tutor: {{ task.docenteClave }}</code>
            </div>
            <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
          </div>

          <div class="header-grid">
            <UiField
              v-model="form.semesterLabel"
              label="Periodo / duración del semestre *"
              placeholder="Ej. Enero - Junio 2026"
              :disabled="isReadOnly || Boolean(task?.prefilledData?.periodo)"
              @update:model-value="markDirty"
            />
            <UiField
              v-model="form.groupSemester"
              label="Grupo (indicando semestre) *"
              placeholder="Ej. 4°A (4to Semestre)"
              :disabled="isReadOnly || Boolean(task?.prefilledData?.grupo || task?.prefilledData?.semestre)"
              @update:model-value="markDirty"
            />
            <UiField
              v-model="form.career"
              label="Carrera *"
              as="select"
              :options="CAREER_OPTIONS.some((o) => o.value === form.career) || !form.career ? CAREER_OPTIONS : [...CAREER_OPTIONS, { value: form.career, label: form.career }]"
              :disabled="isReadOnly || Boolean(task?.prefilledData?.carrera)"
              @update:model-value="markDirty"
            />
            <UiField
              v-model="form.shift"
              label="Turno *"
              as="select"
              :options="SHIFT_OPTIONS"
              :disabled="isReadOnly || Boolean(task?.prefilledData?.turno)"
              @update:model-value="markDirty"
            />
          </div>

          <div class="form-field-textarea">
            <label for="general-objective" class="textarea-label">Objetivo General del Curso *</label>
            <textarea
              id="general-objective"
              v-model="form.generalObjective"
              rows="3"
              class="custom-textarea"
              :disabled="isReadOnly"
              placeholder="Describe el objetivo general del programa tutorial para el grupo durante el semestre..."
              @input="markDirty"
            />
          </div>
        </UiCard>
      </div>

      <!-- 2. Tabla de 16 Sesiones Semanales -->
      <div class="plan-block">
        <UiCard
          title="2. Calendarización de 16 Sesiones Semanales"
          description="Actividades que promuevan la integración del grupo y las establecidas por la Coordinación de Tutorías."
        >
          <div class="sessions-table-wrap">
            <table class="sessions-table" aria-label="Tabla de 16 sesiones semanales">
              <thead>
                <tr>
                  <th scope="col" class="col-session">Núm. y fecha de Sesión</th>
                  <th scope="col" class="col-title">Título de la sesión</th>
                  <th scope="col" class="col-objective">Objetivo de la Sesión</th>
                  <th scope="col" class="col-activities">Actividades estratégicas</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="session in form.sessions" :key="session.sessionNumber">
                  <td class="col-session">
                    <div class="session-num">Sesión {{ session.sessionNumber }}</div>
                    <input
                      v-model="session.dateRange"
                      type="text"
                      class="cell-input"
                      :disabled="isReadOnly"
                      :aria-label="`Fecha de sesión ${session.sessionNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td class="col-title">
                    <input
                      v-model="session.title"
                      type="text"
                      class="cell-input"
                      :disabled="isReadOnly"
                      placeholder="Título de la sesión..."
                      :aria-label="`Título de sesión ${session.sessionNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td class="col-objective">
                    <textarea
                      v-model="session.objective"
                      rows="2"
                      class="cell-textarea"
                      :disabled="isReadOnly"
                      placeholder="Objetivo esperado..."
                      :aria-label="`Objetivo de sesión ${session.sessionNumber}`"
                      @input="markDirty"
                    />
                  </td>
                  <td class="col-activities">
                    <textarea
                      v-model="session.strategicActivities"
                      rows="2"
                      class="cell-textarea"
                      :disabled="isReadOnly"
                      placeholder="Dinámicas, temas o actividades estratégicas..."
                      :aria-label="`Actividades de sesión ${session.sessionNumber}`"
                      @input="markDirty"
                    />
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </UiCard>
      </div>

      <!-- 3. Bloque de Actividades Mensuales Normativas -->
      <div class="plan-block">
        <UiCard
          title="3. Actividades Mensuales Normativas"
          description="Además de las actividades indicadas en el Plan Tutorial, se trabajará mensualmente:"
        >
          <ul class="normative-list">
            <li v-for="item in NORMATIVE_MONTHLY_ACTIVITIES" :key="item">
              {{ item }}
            </li>
          </ul>

          <label class="confirm-checkbox">
            <input
              v-model="form.monthlyActivitiesConfirmed"
              type="checkbox"
              :disabled="isReadOnly"
              @change="markDirty"
            />
            <span>Confirmo el compromiso de ejecutar estas actividades mensuales normativas con el grupo tutorado.</span>
          </label>

          <div class="form-field-textarea">
            <label for="monthly-notes" class="textarea-label">Notas o propuestas adicionales del grupo / Coordinación (opcional)</label>
            <textarea
              id="monthly-notes"
              v-model="form.monthlyActivitiesNotes"
              rows="2"
              class="custom-textarea"
              :disabled="isReadOnly"
              placeholder="Agrega acuerdos o actividades adicionales propuestas por el grupo o Coordinación..."
              @input="markDirty"
            />
          </div>
        </UiCard>
      </div>

      <!-- 4. Firma del Tutor -->
      <div class="plan-block">
        <UiCard
          title="4. Validación y Firma (TUTOR:)"
          description="Confirma el plan con el nombre del tutor autenticado o adjunta firma trazada / imagen."
        >
          <div class="signature-grid">
            <UiField
              v-model="form.tutorName"
              label="TUTOR (Nombre completo)"
              :disabled="true"
            />
            <UiField
              :model-value="form.signatureMode"
              label="Modalidad de firma"
              as="select"
              :options="SIGNATURE_MODE_OPTIONS"
              :disabled="isReadOnly"
              @update:model-value="onSignatureModeChange"
            />
          </div>

          <div v-if="form.signatureMode === 'canvas' && !isReadOnly" class="canvas-wrap">
            <span class="textarea-label">Dibuja tu firma dentro del recuadro:</span>
            <canvas
              ref="signatureCanvas"
              width="420"
              height="130"
              class="signature-canvas"
              @pointerdown="startDrawing"
              @pointermove="drawMove"
              @pointerup="endDrawing"
              @pointerleave="endDrawing"
            />
            <div>
              <UiButton variant="secondary" class="btn-sm" @click="clearCanvas">
                Limpiar firma
              </UiButton>
            </div>
          </div>

          <div v-if="form.signatureMode === 'image' && !isReadOnly" class="image-signature-wrap">
            <input
              type="file"
              accept="image/png,image/jpeg,image/webp"
              @change="handleSignatureImageUpload"
            />
            <span class="hint-text">PNG, JPG o WEBP · Máximo 2 MB.</span>
          </div>

          <div v-if="form.signatureDataUrl" class="signature-preview-box">
            <img :src="form.signatureDataUrl" alt="Firma del tutor" class="signature-img" />
          </div>

          <label class="confirm-checkbox">
            <input
              v-model="form.tutorSignatureConfirmed"
              type="checkbox"
              :disabled="isReadOnly"
              @change="markDirty"
            />
            <span>
              <strong>TUTOR: {{ form.tutorName }}</strong> — Valido y firmo el presente Plan de Trabajo de Tutorías.
            </span>
          </label>
        </UiCard>
      </div>
    </template>

    <!-- Diálogo de Vista Previa del Documento Oficial -->
    <UiDialog v-model="isPreviewOpen" title="Vista previa: Plan de Trabajo de Tutorías" class="compliance-preview-dialog">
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
              <h3>Instituto Tecnológico Superior de Monclova</h3>
              <p>Programa Institucional de Tutorías · Plan de Trabajo</p>
            </div>
            <div class="docx-meta">
              <div><strong>Periodo:</strong> {{ form.semesterLabel }}</div>
              <div><strong>Grupo:</strong> {{ form.groupSemester }}</div>
              <div><strong>Carrera:</strong> {{ form.career }}</div>
              <div><strong>Turno:</strong> {{ form.shift }}</div>
            </div>
            <p class="docx-obj"><strong>Objetivo General del Curso:</strong> {{ form.generalObjective || '—' }}</p>

            <table class="docx-table">
              <thead>
                <tr>
                  <th>Sesión y Fecha</th>
                  <th>Título</th>
                  <th>Objetivo</th>
                  <th>Actividades estratégicas</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="s in form.sessions" :key="s.sessionNumber">
                  <td><strong>{{ s.sessionNumber }}</strong> · {{ s.dateRange }}</td>
                  <td>{{ s.title || '—' }}</td>
                  <td>{{ s.objective || '—' }}</td>
                  <td>{{ s.strategicActivities || '—' }}</td>
                </tr>
              </tbody>
            </table>

            <div class="docx-monthly">
              <strong>Actividades mensuales:</strong>
              <ul>
                <li v-for="item in NORMATIVE_MONTHLY_ACTIVITIES" :key="item">{{ item }}</li>
              </ul>
            </div>

            <div class="docx-sign">
              <img v-if="form.signatureDataUrl" :src="form.signatureDataUrl" alt="Firma" class="signature-img" />
              <div class="sign-line">TUTOR: {{ form.tutorName }}</div>
            </div>
          </div>
        </DeliverablePreviewPane>
        <div class="dialog-actions">
          <UiButton variant="secondary" @click="isPreviewOpen = false">Cerrar</UiButton>
          <UiButton variant="primary" :loading="isExporting" @click="handleExport">Exportar .docx</UiButton>
        </div>
      </div>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.plan-block {
  margin-bottom: 1.25rem;
}

.plan-block:last-child {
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

.meta-code {
  font-family: monospace;
  font-size: 0.8rem;
  padding: 0.15rem 0.45rem;
  background-color: var(--color-gray-100, #f1f5f9);
  border-radius: 4px;
}

.header-grid,
.signature-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 1rem;
  margin-bottom: 1rem;
}

.form-field-textarea {
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
  margin-top: 0.5rem;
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

.sessions-table-wrap {
  overflow-x: auto;
}

.sessions-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.8125rem;
}

.sessions-table th,
.sessions-table td {
  border: 1px solid var(--color-border, #e2e8f0);
  padding: 0.5rem;
  vertical-align: top;
  text-align: left;
}

.sessions-table th {
  background-color: var(--color-bg-light, #f8fafc);
  font-weight: 600;
  color: var(--color-primary, #1b396a);
}

.col-session { min-width: 185px; }
.col-title { min-width: 180px; }
.col-objective { min-width: 220px; }
.col-activities { min-width: 240px; }

.session-num {
  font-weight: 700;
  color: var(--color-primary, #1b396a);
  margin-bottom: 0.25rem;
}

.cell-input,
.cell-textarea {
  width: 100%;
  padding: 0.375rem 0.5rem;
  font-family: inherit;
  font-size: 0.8125rem;
  color: var(--color-text-primary, #0f172a);
  background-color: var(--input-bg, #ffffff);
  border: 1px solid var(--input-border, #cbd5e1);
  border-radius: 4px;
}

.cell-textarea {
  resize: vertical;
}

.normative-list {
  margin: 0 0 1rem 1.25rem;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
  font-size: 0.875rem;
  color: var(--color-text-primary, #1e293b);
}

.confirm-checkbox {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.875rem;
  margin: 0.75rem 0;
  cursor: pointer;
}

.canvas-wrap,
.image-signature-wrap {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  margin-bottom: 0.75rem;
}

.signature-canvas {
  border: 1px dashed var(--color-border-medium, #94a3b8);
  border-radius: 6px;
  background-color: #ffffff;
  touch-action: none;
  max-width: 100%;
}

.signature-preview-box {
  padding: 0.5rem;
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 6px;
  background-color: #ffffff;
  width: fit-content;
  margin-bottom: 0.5rem;
}

.signature-img {
  max-height: 80px;
  max-width: 260px;
  display: block;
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
  padding: 1.25rem;
  background-color: #ffffff;
  color: #0f172a;
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
  max-height: min(30rem, 62dvh);
  overflow-y: auto;
  font-size: 0.8125rem;
}

.docx-header {
  text-align: center;
  margin-bottom: 0.875rem;
}

.docx-header h3 {
  margin: 0;
  color: #1b396a;
}

.docx-header p {
  margin: 0.25rem 0 0;
  font-weight: 600;
}

.docx-meta {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0.375rem 1rem;
  margin-bottom: 0.75rem;
}

.docx-obj {
  margin: 0 0 0.75rem;
}

.docx-table {
  width: 100%;
  border-collapse: collapse;
  margin-bottom: 0.875rem;
  font-size: 0.75rem;
}

.docx-table th,
.docx-table td {
  border: 1px solid #cbd5e1;
  padding: 0.35rem;
  text-align: left;
}

.docx-table th {
  background-color: #f1f5f9;
}

.docx-monthly ul {
  margin: 0.35rem 0 1rem 1.25rem;
}

.docx-sign {
  display: flex;
  flex-direction: column;
  align-items: center;
  margin-top: 1.25rem;
}

.sign-line {
  border-top: 1px solid #0f172a;
  padding-top: 0.35rem;
  min-width: 260px;
  text-align: center;
  font-weight: 600;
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
</style>
