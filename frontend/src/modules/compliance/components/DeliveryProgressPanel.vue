<script setup lang="ts">
import { UiAlert, UiBadge, UiButton, UiCard, UiTable, UiText } from '../../../shared/components'
import type { DeliverableTask, TutorDeliveryGroup } from '../types/compliance'
import DeliverableStatusBadge from './DeliverableStatusBadge.vue'
import ScheduledFormButton from './ScheduledFormButton.vue'

defineProps<{
  groups: TutorDeliveryGroup[]
  loading: boolean
  busyPreview: boolean
  busyExport: boolean
}>()
const emit = defineEmits<{
  open: [task: DeliverableTask, tabKey?: string]
  preview: [task: DeliverableTask]
  export: [task: DeliverableTask]
}>()

interface TutorTaskRow extends DeliverableTask {
  actions: string
}

const columns: { key: keyof TutorTaskRow; label: string }[] = [
  { key: 'title', label: 'Formato' },
  { key: 'status', label: 'Estado' },
  { key: 'delayDays', label: 'Días de retraso' },
  { key: 'actions', label: 'Acciones' },
]
const monthFormatter = new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' })

function monthName(month: number): string {
  return monthFormatter.format(Date.UTC(2000, month - 1, 1))
}
</script>

<template>
  <div class="reports-progress" :aria-busy="loading">
    <UiAlert v-if="loading" title="Consultando informes…" tone="info" />
    <UiAlert v-else-if="!groups.length" title="Sin tareas para los filtros seleccionados" tone="info" />
    <template v-else>
      <UiCard
        v-for="group in groups"
        :key="group.number ?? 'legacy'"
        :title="group.number ? `Informe ${group.number}` : 'Tareas fuera del calendario'"
        :description="group.reportingMonth ? monthName(group.reportingMonth) : undefined"
      >
        <template v-if="group.progress">
          <div class="report-status">
            <UiBadge v-if="group.progress.blockingReport" tone="warning">Bloqueado</UiBadge>
            <UiBadge v-else-if="!group.progress.pending.length" tone="success">Completo</UiBadge>
            <UiBadge v-else tone="info">Disponible</UiBadge>
            <span>{{ group.progress.requiredCount - group.progress.pending.length }} de {{ group.progress.requiredCount }} formatos obligatorios enviados</span>
          </div>
          <UiAlert v-if="group.progress.blockingReport" tone="warning" title="Informe bloqueado">
            <UiText>Completa el informe {{ group.progress.blockingReport.number }} para habilitar la captura.</UiText>
          </UiAlert>
          <ul v-else-if="group.progress.pending.length" class="pending-formats">
            <li v-for="format in group.progress.pending" :key="format.title">
              {{ format.title }} · {{ format.isAssigned ? 'Pendiente de envío' : 'Pendiente de asignación' }}
            </li>
          </ul>
        </template>

        <UiText v-if="!group.tasks.length">No hay tareas asignadas que coincidan con estos filtros.</UiText>
        <UiTable v-else :columns="columns" :rows="group.tasks.map(task => ({ ...task, actions: '' }))" :label="group.number ? `Tareas del informe ${group.number}` : 'Tareas fuera del calendario'">
          <template #cell-title="{ row }">
            <div class="task-title">
              <strong>{{ row.title }}</strong>
              <UiBadge v-if="row.formatKey === 'Anexo15'" tone="info">Opcional</UiBadge>
              <UiBadge v-if="row.tabs?.length" tone="purple">{{ row.tabs.length }} hojas</UiBadge>
            </div>
            <small v-if="row.reportingMonth && row.reportingMonth !== group.reportingMonth">
              Mes de asignación: {{ monthName(row.reportingMonth) }}
            </small>
          </template>
          <template #cell-status="{ row }">
            <DeliverableStatusBadge :status="row.status" />
            <UiBadge v-if="row.reviewedAt" tone="success">Revisado</UiBadge>
          </template>
          <template #cell-actions="{ row }">
            <div class="task-actions">
              <ScheduledFormButton
                :tabs="row.scheduledTabs"
                :label="row.status === 'Pending' && !group.progress?.blockingReport ? 'Capturar' : 'Consultar'"
                @open="tabKey => emit('open', row, tabKey)"
              />
              <UiButton variant="secondary" :disabled="busyPreview" @click="emit('preview', row)">Vista previa</UiButton>
              <UiButton variant="secondary" :disabled="busyExport" @click="emit('export', row)">Exportar</UiButton>
            </div>
          </template>
        </UiTable>
      </UiCard>
    </template>
  </div>
</template>

<style scoped>
.reports-progress {
  display: grid;
  gap: 1rem;
}

.report-status,
.task-title,
.task-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
}

.report-status {
  margin-bottom: 0.75rem;
}

.pending-formats {
  padding-inline-start: 1.25em;
}
</style>
