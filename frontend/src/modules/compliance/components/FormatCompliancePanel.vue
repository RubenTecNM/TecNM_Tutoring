<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiField, UiTable, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi, getFormatTabs } from '../api/complianceApi'
import DeliverableStatusBadge from './DeliverableStatusBadge.vue'
import { formatDelayDuration, type FormatComplianceOverview, type FormatKey, type FormatTaskAction, type FormatTutorEntry } from '../types/compliance'
import type { UserRole } from '../../auth/types/auth'

const props = defineProps<{ periodoId: number; busy: boolean; refreshVersion: number; userRole?: UserRole }>()
const emit = defineEmits<{ taskAction: [action: FormatTaskAction, taskId: string, tabKey?: string] }>()
interface TutorRow extends FormatTutorEntry {
  id: string
  status: 'OnTime' | 'Late' | 'Pending' | 'Unassigned'
  effectiveHasUpdates: boolean
  workbookSummary?: string
  delayDays?: number
  actions?: string
}

const PAGE_SIZE = 10
const report = ref('1')
const formatKey = ref('')
const selectedTab = ref('')
const formats = ref<FormatComplianceOverview[]>([])
const tutors = ref<FormatTutorEntry[]>([])
const search = ref('')
const status = ref('')
const updates = ref('')
const page = ref(1)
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
const updateOptions = [
  { value: '', label: 'Todas las capturas' },
  { value: 'updated', label: 'Con actualizaciones' },
  { value: 'unchanged', label: 'Sin cambios' },
]
const updateFormatter = new Intl.DateTimeFormat('es-MX', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Monterrey',
})
const columns: { key: keyof TutorRow; label: string }[] = [
  { key: 'docenteName', label: 'Docente' },
  { key: 'status', label: 'Estado' },
  { key: 'hasUpdates', label: 'Captura / Última actualización' },
  { key: 'delayDays', label: 'Días de retraso' },
  { key: 'actions', label: 'Acciones' },
]
const selectedFormat = computed(() => formats.value.find(format => format.formatKey === formatKey.value))
const tabOptions = computed(() => selectedFormat.value?.scheduledTabs?.map(tab => ({
  value: tab.tabKey,
  label: tab.label,
})) ?? [])
watch(tabOptions, options => {
  if (!options.some(option => option.value === selectedTab.value))
    selectedTab.value = options[0]?.value ?? ''
})
const formatOptions = computed(() => formats.value.map(format => ({
  value: format.formatKey,
  label: format.optional ? `${format.title} (opcional)` : format.title,
})))

function tutorHasUpdatesForSelection(tutor: FormatTutorEntry): boolean {
  if (!tutor.task) return false
  if (tutor.task.status === 'OnTime' || tutor.task.status === 'Late') return true
  if (selectedTab.value && Array.isArray(tutor.updatedTabKeys)) {
    return tutor.updatedTabKeys.includes(selectedTab.value)
  }
  return tutor.hasUpdates
}

const activeUpdatedCount = computed(() => {
  if (!selectedFormat.value) return 0
  if (!tutors.value.length && !isLoadingTutors.value) return selectedFormat.value.updatedCount
  if (!selectedTab.value) return selectedFormat.value.updatedCount
  return tutors.value.filter(tutorHasUpdatesForSelection).length
})

const activeUnchangedCount = computed(() => {
  if (!selectedFormat.value) return 0
  return Math.max(0, selectedFormat.value.totalTutors - activeUpdatedCount.value)
})

const activeLatestUpdateAt = computed<string | null>(() => {
  if (!selectedFormat.value) return null
  if (!selectedTab.value || !tutors.value.length) return selectedFormat.value.latestUpdateAt
  const dates = tutors.value
    .filter(tutorHasUpdatesForSelection)
    .map(tutor => tutor.task?.updatedAt)
    .filter((iso): iso is string => Boolean(iso))
    .sort()
  return dates.at(-1) ?? null
})

const rows = computed<TutorRow[]>(() => {
  const format = selectedFormat.value
  const workbookTabs = format ? getFormatTabs(format.formatKey) : []
  const query = search.value.trim().toLocaleLowerCase('es-MX')
  return tutors.value.map<TutorRow>(tutor => {
    const effectiveHasUpdates = tutorHasUpdatesForSelection(tutor)
    let workbookSummary: string | undefined
    if (tutor.task && workbookTabs.length && tutor.updatedTabKeys) {
      const savedTabs = workbookTabs.filter(tab => tutor.updatedTabKeys?.includes(tab.tabKey)).length
      const label = tutor.task.status === 'Pending' ? 'Borrador' : 'Entregado'
      workbookSummary = `${label} (${savedTabs}/${workbookTabs.length} hojas)`
    }
    const effectiveStatus: TutorRow['status'] = !tutor.task
      ? 'Unassigned'
      : tutor.task.status === 'Pending' && tutor.task.delayDays > 0
        ? 'Late'
        : tutor.task.status
    return {
      ...tutor,
      id: tutor.docenteClave,
      status: effectiveStatus,
      effectiveHasUpdates,
      workbookSummary,
      delayDays: tutor.task?.delayDays,
    }
  }).filter(row =>
    (!status.value || row.status === status.value)
    && (updates.value === ''
      || (updates.value === 'updated' ? row.effectiveHasUpdates : !row.effectiveHasUpdates))
    && (!query || `${row.docenteClave} ${row.docenteName}`.toLocaleLowerCase('es-MX').includes(query)),
  ).sort((a, b) =>
    a.docenteName.localeCompare(b.docenteName, 'es', { sensitivity: 'base' })
    || a.docenteClave.localeCompare(b.docenteClave, 'es', { sensitivity: 'base' }),
  )
})

const totalRows = computed(() => rows.value.length)
const totalPages = computed(() => Math.max(1, Math.ceil(totalRows.value / PAGE_SIZE)))
const paginatedRows = computed(() =>
  rows.value.slice((page.value - 1) * PAGE_SIZE, page.value * PAGE_SIZE),
)

watch([report, formatKey, selectedTab, status, updates, search], () => {
  page.value = 1
})

watch(totalPages, nextTotal => {
  if (page.value > nextTotal) page.value = nextTotal
})

function goToPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > totalPages.value || nextPage === page.value) return
  page.value = nextPage
}

const refresh = () => props.refreshVersion

watch([report, refresh], async ([selected], [previousReport], onCleanup) => {
  if (!props.periodoId) return
  let active = true
  onCleanup(() => { active = false })
  isLoadingFormats.value = true
  if (selected !== previousReport) {
    formats.value = []
    formatKey.value = ''
  }
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await complianceApi.getFormatsOverview(props.periodoId, Number(selected))
    if (active) {
      formats.value = result
      if (!result.some(format => format.formatKey === formatKey.value))
        formatKey.value = result[0]?.formatKey ?? ''
    }
  } catch (error) {
    if (active) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (active) isLoadingFormats.value = false
  }
}, { immediate: true })

watch([formatKey, refresh], async ([selected], _, onCleanup) => {
  let active = true
  onCleanup(() => { active = false })
  tutors.value = []
  isLoadingTutors.value = Boolean(selected && props.periodoId)
  if (!selected || !props.periodoId) return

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

const isAdminRole = computed(() => (props.userRole ?? 'Admin') === 'Admin')
const isReviewerRole = computed(() => props.userRole === 'Reviewer')
const verifyingTask = ref('')

async function verifyTask(taskId: string): Promise<void> {
  if (verifyingTask.value) return
  verifyingTask.value = taskId
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const verified = await complianceApi.verifyDeliverable(taskId)
    const entry = tutors.value.find(row => row.task?.id === taskId)
    if (entry?.task) {
      entry.task.verifiedAt = verified.verifiedAt
      entry.task.verifiedBy = verified.verifiedBy
      successMessage.value = 'Entrega verificada con luz verde para firma de Coordinación.'
    }
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    verifyingTask.value = ''
  }
}

async function reviewTask(taskId: string): Promise<void> {
  if (reviewingTask.value) return
  reviewingTask.value = taskId
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const reviewed = await complianceApi.authorizeSignDeliverable(taskId)
    const entry = tutors.value.find(row => row.task?.id === taskId)
    if (entry?.task) {
      entry.task.reviewedAt = reviewed.reviewedAt
      entry.task.coordinatorSignedAt = reviewed.coordinatorSignedAt
      entry.task.coordinatorSignedBy = reviewed.coordinatorSignedBy
      successMessage.value = 'Documento autorizado y firmado por Coordinación.'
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
      <UiField v-if="tabOptions.length" v-model="selectedTab" as="select" label="Hoja" :options="tabOptions" />
      <UiField v-model="status" as="select" label="Estado" :options="statusOptions" />
      <UiField v-model="updates" as="select" label="Captura" :options="updateOptions" />
      <UiField v-model="search" label="Docente" placeholder="Clave o nombre" />
    </div>

    <div v-if="formats.length" class="format-overview-strip" role="list" aria-label="Resumen de formatos del informe">
      <button
        v-for="item in formats"
        :key="item.formatKey"
        type="button"
        role="listitem"
        class="format-overview-card"
        :class="{ active: item.formatKey === formatKey }"
        @click="formatKey = item.formatKey"
      >
        <div class="format-overview-head">
          <strong>{{ item.title }}</strong>
          <UiBadge v-if="item.optional" tone="warning">Opcional</UiBadge>
        </div>
        <div class="format-overview-stats">
          <span>Actualizaciones: <strong>{{ item.updatedCount }}/{{ item.totalTutors }}</strong></span>
          <span>Entregados: <strong>{{ item.onTime + item.late }}</strong></span>
          <span>{{ item.optional ? 'Pend. opc.' : 'Pendientes' }}: <strong>{{ item.pending }}</strong></span>
        </div>
        <small class="format-overview-date">
          {{ item.latestUpdateAt ? `Última act.: ${updateFormatter.format(new Date(item.latestUpdateAt))}` : 'Sin cambios guardados' }}
        </small>
      </button>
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
      <UiBadge tone="warning">
        {{ selectedFormat.optional ? 'Pendientes opcionales' : 'Pendientes obligatorios' }}: {{ selectedFormat.pending }}
      </UiBadge>
      <UiBadge tone="info">Sin asignar: {{ selectedFormat.unassigned }}</UiBadge>
      <UiBadge
        tone="info"
        class="filter-chip-btn"
        role="button"
        tabindex="0"
        @click="updates = updates === 'updated' ? '' : 'updated'"
        @keydown.enter.prevent="updates = updates === 'updated' ? '' : 'updated'"
      >
        Con actualizaciones: {{ activeUpdatedCount }} de {{ selectedFormat.totalTutors }}
      </UiBadge>
      <UiBadge
        tone="purple"
        class="filter-chip-btn"
        role="button"
        tabindex="0"
        @click="updates = updates === 'unchanged' ? '' : 'unchanged'"
        @keydown.enter.prevent="updates = updates === 'unchanged' ? '' : 'unchanged'"
      >
        Sin cambios: {{ activeUnchangedCount }}
      </UiBadge>
      <span class="latest-update-label">
        {{ activeLatestUpdateAt
          ? `Última actualización: ${updateFormatter.format(new Date(activeLatestUpdateAt))}`
          : 'Última actualización: sin registros' }}
      </span>
    </div>
    <UiAlert v-if="isLoadingFormats || isLoadingTutors" tone="info" title="Consultando entregas…" />
    <UiText v-else-if="selectedFormat && !rows.length && !errorMessage">No se encontraron docentes con estos filtros.</UiText>
    <UiTable v-else-if="paginatedRows.length" :columns="columns" :rows="paginatedRows" label="Docentes por formato">
      <template #cell-docenteName="{ row }">
        <strong>{{ row.docenteName }}</strong>
        <div>{{ row.docenteClave }}</div>
      </template>
      <template #cell-hasUpdates="{ row }">
        <div v-if="row.task" class="format-capture">
          <UiBadge :tone="row.effectiveHasUpdates ? 'info' : 'warning'">
            {{ row.effectiveHasUpdates
              ? row.workbookSummary ?? (row.status === 'Pending' ? 'Con actualizaciones' : 'Entregado')
              : 'Sin cambios' }}
          </UiBadge>
          <span v-if="!row.effectiveHasUpdates && row.workbookSummary" class="workbook-summary">
            {{ row.workbookSummary }}
          </span>
          <time v-if="row.effectiveHasUpdates && row.task.updatedAt" :datetime="row.task.updatedAt">
            {{ updateFormatter.format(new Date(row.task.updatedAt)) }}
          </time>
        </div>
        <span v-else class="unchanged-unassigned">Sin cambios (sin asignar)</span>
      </template>
      <template #cell-status="{ row }">
        <UiBadge v-if="row.status === 'Unassigned'" tone="info">Sin asignar</UiBadge>
        <DeliverableStatusBadge v-else :status="row.status" />
        <UiBadge v-if="row.task?.coordinatorSignedAt || row.task?.reviewedAt" tone="success">Autorizado y firmado</UiBadge>
        <UiBadge v-else-if="row.task?.verifiedAt" tone="info">Verificado (luz verde)</UiBadge>
      </template>
      <template #cell-delayDays="{ row }">
        <template v-if="row.task">
          <UiBadge v-if="row.task.delayDays > 0" tone="danger">
            {{ formatDelayDuration(row.task.delayDays, row.task.delayLabel) }}
          </UiBadge>
          <span v-else>Sin retraso</span>
        </template>
        <span v-else>—</span>
      </template>
      <template #cell-actions="{ row }">
        <div v-if="row.task" class="format-actions">
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'open', row.task.id, selectedTab || undefined)">Abrir formulario</UiButton>
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'preview', row.task.id, selectedTab || undefined)">Vista previa</UiButton>
          <UiButton variant="secondary" :disabled="busy" @click="emit('taskAction', 'export', row.task.id, selectedTab || undefined)">Exportar</UiButton>
          <UiButton
            v-if="isReviewerRole && row.task.status !== 'Pending' && !row.task.verifiedAt && !row.task.coordinatorSignedAt && !row.task.reviewedAt"
            variant="primary"
            :disabled="Boolean(verifyingTask)"
            :loading="verifyingTask === row.task.id"
            @click="verifyTask(row.task.id)"
          >
            Dar luz verde
          </UiButton>
          <UiButton
            v-if="isAdminRole && row.task.status !== 'Pending' && !row.task.coordinatorSignedAt && !row.task.reviewedAt"
            variant="primary"
            :disabled="Boolean(reviewingTask)"
            :loading="reviewingTask === row.task.id"
            @click="reviewTask(row.task.id)"
          >
            Autorizar y firmar
          </UiButton>
        </div>
      </template>
    </UiTable>

    <div v-if="!isLoadingFormats && !isLoadingTutors && totalRows > 0" class="pagination-bar">
      <span class="pagination-info">
        Página {{ page }} de {{ totalPages }} ({{ totalRows }} docentes)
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
</template>

<style scoped>
.format-filters {
  display: grid;
  gap: 0.75rem;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 12rem), 1fr));
}

.format-overview-strip {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 14rem), 1fr));
  gap: 0.65rem;
  margin-top: 0.85rem;
}

.format-overview-card {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.35rem;
  padding: 0.65rem 0.8rem;
  text-align: left;
  background: var(--color-surface-white, #ffffff);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
  cursor: pointer;
  color: var(--color-text-primary);
  transition: border-color 0.15s ease, background-color 0.15s ease;
}

.format-overview-card.active {
  border-color: var(--color-primary, #1b396a);
  box-shadow: 0 0 0 1px var(--color-primary, #1b396a);
}

.format-overview-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.4rem;
  width: 100%;
  font-size: 0.85rem;
}

.format-overview-stats {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem 0.75rem;
  font-size: 0.78rem;
  color: var(--color-text-secondary);
}

.format-overview-date,
.unchanged-unassigned {
  font-size: 0.75rem;
  color: var(--color-text-secondary);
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

.filter-chip-btn {
  cursor: pointer;
}

.latest-update-label {
  font-size: 0.8125rem;
  color: var(--color-text-secondary);
}

.format-capture {
  display: grid;
  justify-items: start;
  gap: 0.25rem;
}

.format-capture time,
.workbook-summary {
  color: var(--color-text-secondary);
  font-size: 0.8rem;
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

.btn-sm {
  padding: 0.25rem 0.625rem;
  font-size: 0.8125rem;
}
</style>
