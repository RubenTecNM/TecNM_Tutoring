<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { getAcademicPeriods, selectAcademicPeriod, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { UiAlert, UiBasePage, UiButton, UiCard, UiText } from '../../../shared/components'
import { tutorRosterApi } from '../api/tutorRosterApi'
import type {
  CoordinatorTutorRosterResponse,
  GroupStudentRow,
  RosterImportResponse,
  TutorOwnRosterResponse,
  TutorRosterItem,
} from '../types/tutorRoster'

const currentUser = ref<UserResponse | null>(null)
const periods = ref<AcademicPeriod[]>([])
const selectedPeriodId = ref<number>(0)

const isLoading = ref(false)
const isSubmitting = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
const importSummary = ref<RosterImportResponse | null>(null)

const coordinatorData = ref<CoordinatorTutorRosterResponse | null>(null)
const tutorData = ref<TutorOwnRosterResponse | null>(null)

const fileInputRef = ref<HTMLInputElement | null>(null)

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const activeWindow = computed(() =>
  isAdmin.value ? coordinatorData.value?.editWindow ?? null : tutorData.value?.editWindow ?? null,
)
const isEditable = computed(() => Boolean(activeWindow.value?.isEditable))
const careers = computed(() =>
  isAdmin.value ? coordinatorData.value?.careers ?? [] : tutorData.value?.careers ?? [],
)

// Formulario manual Coordinación (Admin)
const tutorForm = reactive({
  assignmentId: '' as string,
  email: '',
  fullName: '',
  careerName: '',
  semester: 1,
  group: '',
  shift: 'Matutino',
})

// Formulario de grupo del Tutor (User)
const groupForm = reactive({
  careerName: '',
  semester: 1,
  group: '',
  shift: 'Matutino',
})

// Formulario manual de Alumno (User)
const studentForm = reactive({
  id: '' as string,
  listNumber: 1,
  matricula: '',
  fullName: '',
  sex: '',
})

function resetTutorForm(): void {
  tutorForm.assignmentId = ''
  tutorForm.email = ''
  tutorForm.fullName = ''
  tutorForm.careerName = careers.value[0]?.name ?? ''
  tutorForm.semester = 1
  tutorForm.group = ''
  tutorForm.shift = 'Matutino'
}

function editTutorRow(item: TutorRosterItem): void {
  tutorForm.assignmentId = item.assignmentId
  tutorForm.email = item.email
  tutorForm.fullName = item.fullName
  tutorForm.careerName = item.careerName
  tutorForm.semester = item.semester
  tutorForm.group = item.group
  tutorForm.shift = item.shift ?? 'Matutino'
}

function resetStudentForm(): void {
  studentForm.id = ''
  const nextNumber = (tutorData.value?.students.length ?? 0) + 1
  studentForm.listNumber = nextNumber
  studentForm.matricula = ''
  studentForm.fullName = ''
  studentForm.sex = ''
}

function editStudentRow(row: GroupStudentRow): void {
  studentForm.id = row.id
  studentForm.listNumber = row.listNumber
  studentForm.matricula = row.matricula
  studentForm.fullName = row.fullName
  studentForm.sex = row.sex ?? ''
}

async function loadRoster(): Promise<void> {
  if (!selectedPeriodId.value || !currentUser.value) return
  isLoading.value = true
  errorMessage.value = ''
  try {
    if (isAdmin.value) {
      coordinatorData.value = await tutorRosterApi.getCoordinatorRoster(selectedPeriodId.value)
      if (!tutorForm.careerName && coordinatorData.value.careers.length > 0) {
        tutorForm.careerName = coordinatorData.value.careers[0]!.name
      }
    } else {
      tutorData.value = await tutorRosterApi.getTutorOwnRoster(selectedPeriodId.value)
      const a = tutorData.value.assignment
      groupForm.careerName = a?.careerName ?? tutorData.value.careers[0]?.name ?? ''
      groupForm.semester = a?.semester ?? 1
      groupForm.group = a?.group ?? ''
      groupForm.shift = a?.shift ?? 'Matutino'
      resetStudentForm()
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

async function handleSaveTutor(): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.upsertTutor({
      assignmentId: tutorForm.assignmentId || null,
      periodId: selectedPeriodId.value,
      email: tutorForm.email,
      fullName: tutorForm.fullName,
      careerName: tutorForm.careerName,
      semester: Number(tutorForm.semester),
      group: tutorForm.group,
      shift: tutorForm.shift,
    })
    successMessage.value = tutorForm.assignmentId
      ? 'Asignación de tutor actualizada correctamente.'
      : 'Tutor asignado y autorizado con rol User.'
    resetTutorForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleRemoveTutor(item: TutorRosterItem): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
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
    if (tutorForm.assignmentId === item.assignmentId) resetTutorForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleSaveGroup(): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.updateOwnGroup({
      periodId: selectedPeriodId.value,
      careerName: groupForm.careerName,
      semester: Number(groupForm.semester),
      group: groupForm.group,
      shift: groupForm.shift,
    })
    successMessage.value = 'Datos de tu grupo actualizados correctamente.'
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
}

async function handleSaveStudent(): Promise<void> {
  if (!isEditable.value || isSubmitting.value) return
  isSubmitting.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await tutorRosterApi.upsertStudent({
      id: studentForm.id || null,
      periodId: selectedPeriodId.value,
      listNumber: Number(studentForm.listNumber),
      matricula: studentForm.matricula,
      fullName: studentForm.fullName,
      sex: studentForm.sex || null,
    })
    successMessage.value = studentForm.id ? 'Alumno actualizado.' : 'Alumno agregado a tu lista.'
    resetStudentForm()
    await loadRoster()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isSubmitting.value = false
  }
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
</script>

<template>
  <UiBasePage
    :title="isAdmin ? 'Asignación de Tutores (Excel)' : 'Mi Grupo y Lista de Alumnos'"
    :description="
      isAdmin
        ? 'Carga la lista de tutores desde Excel para autorizar acceso al sistema y prellenar grupos. Edición habilitada solo el primer mes del periodo.'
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
            <UiButton variant="primary" :disabled="!isEditable || isSubmitting" @click="triggerFilePicker">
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
        <UiCard v-if="isEditable">
          <h3 class="section-title">
            {{ tutorForm.assignmentId ? 'Editar tutor asignado' : 'Agregar o actualizar tutor manualmente' }}
          </h3>
          <form class="roster-form" @submit.prevent="handleSaveTutor">
            <label>
              <span>Correo institucional *</span>
              <input v-model="tutorForm.email" type="email" required placeholder="nombre@monclova.tecnm.mx" />
            </label>
            <label>
              <span>Nombre completo *</span>
              <input v-model="tutorForm.fullName" type="text" required placeholder="Nombre del tutor" />
            </label>
            <label>
              <span>Carrera *</span>
              <input v-model="tutorForm.careerName" list="careers-datalist" type="text" required />
              <datalist id="careers-datalist">
                <option v-for="c in careers" :key="c.id" :value="c.name" />
              </datalist>
            </label>
            <label>
              <span>Turno</span>
              <select v-model="tutorForm.shift">
                <option value="Matutino">Matutino</option>
                <option value="Vespertino">Vespertino</option>
              </select>
            </label>
            <label>
              <span>Grupo *</span>
              <input v-model="tutorForm.group" type="text" required maxlength="16" placeholder="Ej. 1A" />
            </label>
            <label>
              <span>Semestre *</span>
              <input v-model.number="tutorForm.semester" type="number" min="1" max="12" required />
            </label>
            <div class="form-actions">
              <UiButton v-if="tutorForm.assignmentId" type="button" variant="secondary" @click="resetTutorForm">
                Cancelar
              </UiButton>
              <UiButton type="submit" variant="primary" :disabled="isSubmitting">
                {{ tutorForm.assignmentId ? 'Guardar cambios' : 'Autorizar y guardar' }}
              </UiButton>
            </div>
          </form>
        </UiCard>

        <UiCard>
          <h3 class="section-title">
            Tutores autorizados en {{ coordinatorData.periodLabel }} ({{ coordinatorData.tutors.length }})
          </h3>
          <div v-if="coordinatorData.tutors.length === 0" class="empty-state">
            <UiText variant="body">
              Aún no hay tutores registrados para este periodo. Descarga la plantilla Excel y carga la lista oficial.
            </UiText>
          </div>
          <div v-else class="table-wrap">
            <table class="roster-table">
              <thead>
                <tr>
                  <th>Clave</th>
                  <th>Correo institucional</th>
                  <th>Nombre del tutor</th>
                  <th>Carrera</th>
                  <th>Turno</th>
                  <th>Grupo</th>
                  <th>Sem.</th>
                  <th>Alumnos</th>
                  <th>Acceso</th>
                  <th v-if="isEditable">Acciones</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="item in coordinatorData.tutors" :key="item.assignmentId">
                  <td><code>{{ item.teacherKey }}</code></td>
                  <td>{{ item.email || '—' }}</td>
                  <td>{{ item.fullName }}</td>
                  <td>{{ item.careerName }}</td>
                  <td>{{ item.shift || '—' }}</td>
                  <td>{{ item.group }}</td>
                  <td>{{ item.semester }}°</td>
                  <td>{{ item.studentCount }}</td>
                  <td>
                    <span class="role-pill" :data-role="item.userRole">
                      {{ item.userRole === 'User' ? 'Autorizado' : item.userRole }}
                    </span>
                  </td>
                  <td v-if="isEditable" class="row-actions">
                    <button type="button" class="link-btn" @click="editTutorRow(item)">Editar</button>
                    <button type="button" class="link-btn danger" @click="handleRemoveTutor(item)">Quitar</button>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </UiCard>
      </template>

      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <!-- VISTA TUTOR (User)                                                  -->
      <!-- ═══════════════════════════════════════════════════════════════════ -->
      <template v-else-if="!isAdmin && tutorData">
        <UiCard>
          <h3 class="section-title">Datos de mi grupo ({{ tutorData.periodLabel }})</h3>
          <form class="roster-form" @submit.prevent="handleSaveGroup">
            <label>
              <span>Carrera *</span>
              <input v-model="groupForm.careerName" list="tutor-careers-list" type="text" required :disabled="!isEditable" />
              <datalist id="tutor-careers-list">
                <option v-for="c in careers" :key="c.id" :value="c.name" />
              </datalist>
            </label>
            <label>
              <span>Semestre *</span>
              <input v-model.number="groupForm.semester" type="number" min="1" max="12" required :disabled="!isEditable" />
            </label>
            <label>
              <span>Grupo *</span>
              <input v-model="groupForm.group" type="text" required maxlength="16" placeholder="Ej. 1A" :disabled="!isEditable" />
            </label>
            <label>
              <span>Turno</span>
              <select v-model="groupForm.shift" :disabled="!isEditable">
                <option value="Matutino">Matutino</option>
                <option value="Vespertino">Vespertino</option>
              </select>
            </label>
            <div v-if="isEditable" class="form-actions">
              <UiButton type="submit" variant="primary" :disabled="isSubmitting">
                Guardar datos del grupo
              </UiButton>
            </div>
          </form>
        </UiCard>

        <UiCard v-if="isEditable && tutorData.assignment">
          <h3 class="section-title">
            {{ studentForm.id ? 'Editar alumno' : 'Agregar alumno manualmente' }}
          </h3>
          <form class="roster-form" @submit.prevent="handleSaveStudent">
            <label>
              <span>No. lista *</span>
              <input v-model.number="studentForm.listNumber" type="number" min="1" required />
            </label>
            <label>
              <span>Matrícula *</span>
              <input v-model="studentForm.matricula" type="text" required maxlength="32" placeholder="Ej. I23050362" />
            </label>
            <label>
              <span>Nombre del alumno *</span>
              <input v-model="studentForm.fullName" type="text" required maxlength="160" />
            </label>
            <label>
              <span>Sexo (H/M)</span>
              <select v-model="studentForm.sex">
                <option value="">Sin especificar</option>
                <option value="H">H (Hombre)</option>
                <option value="M">M (Mujer)</option>
              </select>
            </label>
            <div class="form-actions">
              <UiButton v-if="studentForm.id" type="button" variant="secondary" @click="resetStudentForm">
                Cancelar
              </UiButton>
              <UiButton type="submit" variant="primary" :disabled="isSubmitting">
                {{ studentForm.id ? 'Guardar cambios' : 'Agregar alumno' }}
              </UiButton>
            </div>
          </form>
        </UiCard>

        <UiCard>
          <h3 class="section-title">
            Lista de alumnos para prellenado ({{ tutorData.students.length }})
          </h3>
          <div v-if="tutorData.students.length === 0" class="empty-state">
            <UiText variant="body">
              Aún no has cargado alumnos en este periodo. Sube tu archivo Excel o agrégalos manualmente para precargar tus formatos e informes.
            </UiText>
          </div>
          <div v-else class="table-wrap">
            <table class="roster-table">
              <thead>
                <tr>
                  <th>No.</th>
                  <th>Matrícula</th>
                  <th>Nombre del alumno</th>
                  <th>Sexo</th>
                  <th v-if="isEditable">Acciones</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="row in tutorData.students" :key="row.id">
                  <td>{{ row.listNumber }}</td>
                  <td><code>{{ row.matricula }}</code></td>
                  <td>{{ row.fullName }}</td>
                  <td>{{ row.sex || '—' }}</td>
                  <td v-if="isEditable" class="row-actions">
                    <button type="button" class="link-btn" @click="editStudentRow(row)">Editar</button>
                    <button type="button" class="link-btn danger" @click="handleRemoveStudent(row)">Eliminar</button>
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
.roster-stack { display: flex; flex-direction: column; gap: 1rem; }
.roster-toolbar { display: flex; flex-wrap: wrap; align-items: flex-end; justify-content: space-between; gap: 1rem; }
.toolbar-actions { display: flex; flex-wrap: wrap; gap: 0.75rem; }
.field-inline { display: flex; flex-direction: column; gap: 0.35rem; min-width: 220px; }
.field-inline span { font-size: 0.85rem; font-weight: 600; }
.field-inline select,
.roster-form input,
.roster-form select { padding: 0.5rem 0.75rem; border: 1px solid var(--color-border); border-radius: 6px; background: var(--color-surface, #fff); color: inherit; }
.mt-12 { margin-top: 0.75rem; }
.section-title { margin: 0 0 0.85rem; font-size: 1.05rem; }
.roster-form { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 0.85rem; align-items: end; }
.roster-form label { display: flex; flex-direction: column; gap: 0.3rem; font-size: 0.85rem; }
.form-actions { display: flex; gap: 0.5rem; justify-content: flex-end; align-items: center; }
.table-wrap { overflow-x: auto; }
.roster-table { width: 100%; border-collapse: collapse; font-size: 0.9rem; }
.roster-table th, .roster-table td { text-align: left; padding: 0.6rem 0.75rem; border-bottom: 1px solid var(--color-border); }
.roster-table th { font-weight: 600; white-space: nowrap; }
.row-actions { display: flex; gap: 0.75rem; }
.link-btn { background: none; border: none; padding: 0; color: var(--color-accent, #1b396a); cursor: pointer; font-weight: 600; }
.link-btn.danger { color: #b91c1c; }
.role-pill { display: inline-block; padding: 0.15rem 0.55rem; border-radius: 999px; font-size: 0.78rem; font-weight: 600; background: rgba(27, 57, 106, 0.12); }
.error-list { margin: 0.5rem 0 0; padding-left: 1.25rem; font-size: 0.88rem; }
.empty-state { padding: 1rem 0; color: var(--color-text-muted); }
.sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); }
</style>
