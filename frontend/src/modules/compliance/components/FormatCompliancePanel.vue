<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiField, UiTable, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi } from '../api/complianceApi'
import DeliverableStatusBadge from './DeliverableStatusBadge.vue'
import type { FormatComplianceOverview, FormatKey, FormatTaskAction, FormatTutorEntry } from '../types/compliance'

const props = defineProps<{ periodoId: number; busy: boolean }>()
const emit = defineEmits<{ taskAction: [action: FormatTaskAction, taskId: string] }>()
interface TutorRow extends FormatTutorEntry {
  id: string
  status: 'OnTime' | 'Late' | 'Pending' | 'Unassigned'
  delayDays?: number
  actions?: string
}

const report = ref('1')
const formatKey = ref('')
const formats = ref<FormatComplianceOverview[]>([])
const tutors = ref<FormatTutorEntry[]>([])
const search = ref('')
const status = ref('')
const isLoadingFormats = ref(false)
const isLoadingTutors = ref(false)
const reviewingTask = ref('')
const errorMessage = ref('')
const successMessage = ref('')

const reportOptions = [1, 2, 3, 4].map(number => ({ value: String(number), label: `Informe ${number}` }))
const statusOptions = [
  { value: '', label: 'Todos' },
  { value: 'OnTime', label: 'A tiempo' },
  { value: 'Late', label: 'Con retraso' },
  { value: 'Pending', label: 'Pendiente' },
  { value: 'Unassigned', label: 'Sin asignar' },
]
const columns: { key: keyof TutorRow; label: string }[] = [
  { key: 'docenteName', label: 'Docente' },
  { key: 'status', label: 'Estado' },
  { key: 'delayDays', label: 'Días de retraso' },
  { key: 'actions', label: 'Acciones' },
]
const selectedFormat = computed(() => formats.value.find(format => format.formatKey === formatKey.value))
const formatOptions = computed(() => formats.value.map(format => ({
  value: format.formatKey,
  label: format.optional ? `${format.title} (opcional)` : format.title,
})))
const rows = computed<TutorRow[]>(() => {
  const query = search.value.trim().toLocaleLowerCase('es-MX')
  return tutors.value.map<TutorRow>(tutor => ({
    ...tutor,
    id: tutor.docenteClave,
    status: tutor.task?.status ?? 'Unassigned',
    delayDays: tutor.task?.delayDays,
  })).filter(row =>
    (!status.value || row.status === status.value)
    && (!query || `${row.docenteClave} ${row.docenteName}`.toLocaleLowerCase('es-MX').includes(query)),
  )
})

watch(report, async (selected, _, onCleanup) => {
  let active = true
  onCleanup(() => { active = false })
  isLoadingFormats.value = true
  formats.value = []
  formatKey.value = ''
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await complianceApi.getFormatsOverview(props.periodoId, Number(selected))
    if (active) {
      formats.value = result
      formatKey.value = result[0]?.formatKey ?? ''
    }
  } catch (error) {
    if (active) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (active) isLoadingFormats.value = false
  }
}, { immediate: true })

watch(formatKey, async (selected, _, onCleanup) => {
  let active = true
  onCleanup(() => { active = false })
  tutors.value = []
  isLoadingTutors.value = Boolean(selected)
  if (!selected) return

  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await complianceApi.getFormatTutors(props.periodoId, Number(report.value), selected as FormatKey)
    if (active) tutors.value = result
  } catch (error) {
    if (active) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (active) isLoadingTutors.value = false
  }
})

async function reviewTask(taskId: string): Promise<void> {
  if (reviewingTask.value) return
  reviewingTask.value = taskId
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const reviewed = await complianceApi.reviewDeliverable(taskId)
    const entry = tutors.value.find(row => row.task?.id === taskId)
    if (entry?.task) {
      entry.task.reviewedAt = reviewed.reviewedAt
      successMessage.value = 'Entrega marcada como revisada.'
    }
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    reviewingTask.value = ''
  }
}
</script>

<template>
  <UiCard title="Cumplimiento por formato" :aria-busy="isLoadingFormats || isLoadingTutors">
    <div class="format-filters">
      <UiField v-model="report" as="select" label="Informe" :options="reportOptions" />
      <UiField v-model="formatKey" as="select" label="Formato" :options="formatOptions" :disabled="isLoadingFormats" />
      <UiField v-model="status" as="select" label="Estado" :options="statusOptions" />
      <UiField v-model="search" label="Docente" placeholder="Clave o nombre" />
    </div>

    <UiAlert v-if="errorMessage" tone="danger" title="Cumplimiento por formato">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="successMessage" tone="success" title="Revisión">
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>
    <div v-if="selectedFormat" class="format-totals">
      <UiBadge tone="success">A tiempo: {{ selectedFormat.onTime }}</UiBadge>
      <UiBadge tone="danger">Con retraso: {{ selectedFormat.late }}</UiBadge>
      <UiBadge tone="warning">Pendientes: {{ selectedFormat.pending }}</UiBadge>
      <UiBadge tone="info">Sin asignar: {{ selectedFormat.unassigned }}</UiBadge>
      <span>{{ selectedFormat.totalTutors }} docentes</span>
    </div>
    <UiAlert v-if="isLoadingFormats || isLoadingTutors" tone="info" title="Consultando entregas…" />
    <UiText v-else-if="selectedFormat && !rows.length && !errorMessage">No se encontraron docentes con estos filtros.</UiText>
    <UiTable v-else-if="rows.length" :columns="columns" :rows="rows" label="Docentes por formato">
      <template #cell-docenteName="{ row }">
        <strong>{{ row.docenteName }}</strong>
        <div>{{ row.docenteClave }}</div>
      </template>
      <template #cell-status="{ row }">
        <UiBadge v-if="row.status === 'Unassigned'" tone="info">Sin asignar</UiBadge>
        <DeliverableStatusBadge v-else :status="row.status" />
        <UiBadge v-if="row.task?.reviewedAt" tone="success">Revisado</UiBadge>
      </template>
      <template #cell-delayDays="{ row }">{{ row.task ? row.task.delayDays : '—' }}</template>
      <template #cell-actions="{ row }">
        <div v-if="row.task" class="format-actions">
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'open', row.task.id)">Abrir formulario</UiButton>
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'preview', row.task.id)">Vista previa</UiButton>
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'export', row.task.id)">Exportar</UiButton>
          <UiButton
            v-if="row.task.status !== 'Pending' && !row.task.reviewedAt"
            variant="primary"
            :disabled="Boolean(reviewingTask)"
            :loading="reviewingTask === row.task.id"
            @click="reviewTask(row.task.id)"
          >
            Marcar como revisado
          </UiButton>
        </div>
      </template>
    </UiTable>
  </UiCard>
</template>

<style scoped>
.format-filters {
  display: grid;
  gap: 0.75rem;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 12rem), 1fr));
}

.format-totals,
.format-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
}

.format-totals {
  margin-block: 0.75rem;
}
</style>
