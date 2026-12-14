<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiTable, UiText } from '../../../shared/components'
import { formatDelayDuration, type DeliverableTask, type TutorDeliveryGroup } from '../types/compliance'
import DeliverableStatusBadge from './DeliverableStatusBadge.vue'
import ScheduledFormButton from './ScheduledFormButton.vue'

const props = defineProps<{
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
  { key: 'delayDays', label: 'Retraso (5 días tolerancia)' },
  { key: 'actions', label: 'Acciones' },
]

const monthFormatter = new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' })

function monthName(month: number): string {
  const raw = monthFormatter.format(Date.UTC(2000, month - 1, 1))
  return raw.charAt(0).toUpperCase() + raw.slice(1)
}

function groupKey(group: TutorDeliveryGroup): string {
  return group.number !== null ? String(group.number) : 'legacy'
}

function tabLabel(group: TutorDeliveryGroup): string {
  if (group.number === null) return 'Fuera del calendario'
  return group.reportingMonth
    ? `Informe ${group.number} - ${monthName(group.reportingMonth)}`
    : `Informe ${group.number}`
}

const activeTabKey = ref<string>('')

watch(
  () => props.groups,
  nextGroups => {
    if (!nextGroups.length) return
    if (!nextGroups.some(g => groupKey(g) === activeTabKey.value)) {
      activeTabKey.value = groupKey(nextGroups[0]!)
    }
  },
  { immediate: true },
)

const activeGroup = computed<TutorDeliveryGroup | null>(() => {
  if (!props.groups.length) return null
  return props.groups.find(g => groupKey(g) === activeTabKey.value) ?? props.groups[0] ?? null
})
</script>

<template>
  <UiCard
    title="Elaboración de informes"
    description="Selecciona una pestaña para capturar, consultar o exportar los formatos de cada informe del periodo."
    :aria-busy="loading"
  >
    <UiAlert v-if="loading && !groups.length" title="Consultando informes…" tone="info" />
    <UiAlert v-else-if="!groups.length" title="Sin tareas para los filtros seleccionados" tone="info" />

    <div v-else class="elaboration-tabs-shell">
      <div
        class="report-tabs-bar"
        role="tablist"
        aria-label="Pestañas de elaboración de informes"
      >
        <button
          v-for="group in groups"
          :key="groupKey(group)"
          type="button"
          role="tab"
          :id="`elaboration-tab-${groupKey(group)}`"
          :aria-selected="Boolean(activeGroup && groupKey(activeGroup) === groupKey(group))"
          :aria-controls="`elaboration-panel-${groupKey(group)}`"
          class="report-tab-btn"
          :class="{ active: activeGroup && groupKey(activeGroup) === groupKey(group) }"
          @click="activeTabKey = groupKey(group)"
        >
          <span>{{ tabLabel(group) }}</span>
        </button>
      </div>

      <div
        v-if="activeGroup"
        :id="`elaboration-panel-${groupKey(activeGroup)}`"
        role="tabpanel"
        :aria-labelledby="`elaboration-tab-${groupKey(activeGroup)}`"
        class="report-panel-block"
      >
        <div class="report-panel-head">
          <div class="report-panel-title">
            <h3>
              {{ activeGroup.number ? `Informe ${activeGroup.number}` : 'Tareas fuera del calendario' }}
              <span v-if="activeGroup.reportingMonth" class="report-panel-month">
                · {{ monthName(activeGroup.reportingMonth) }}
              </span>
            </h3>
            <template v-if="activeGroup.progress">
              <UiBadge v-if="!activeGroup.progress.pending.length" tone="success">Completo</UiBadge>
              <UiBadge v-else tone="info">Disponible</UiBadge>
            </template>
          </div>
          <span v-if="activeGroup.progress" class="report-panel-count">
            {{ activeGroup.progress.requiredCount - activeGroup.progress.pending.length }} de {{ activeGroup.progress.requiredCount }} formatos obligatorios enviados
          </span>
        </div>

        <div class="report-panel-body">
          <ul v-if="activeGroup.progress?.pending.length" class="pending-formats">
            <li v-for="format in activeGroup.progress.pending" :key="format.title">
              {{ format.title }} · {{ format.isAssigned ? 'Pendiente de envío' : 'Pendiente de asignación' }}
            </li>
          </ul>

          <UiText v-if="!activeGroup.tasks.length" class="empty-tasks-msg">
            No hay tareas asignadas en este informe que coincidan con los filtros activos.
          </UiText>

          <UiTable
            v-else
            class="elaboration-table"
            :columns="columns"
            :rows="activeGroup.tasks.map(task => ({ ...task, actions: '' }))"
            :label="activeGroup.number ? `Tareas del informe ${activeGroup.number}` : 'Tareas fuera del calendario'"
          >
            <template #cell-title="{ row }">
              <div class="task-title">
                <strong>{{ row.title }}</strong>
                <UiBadge v-if="row.formatKey === 'Anexo15'" tone="info">Opcional</UiBadge>
                <UiBadge v-if="row.tabs?.length" tone="purple">{{ row.tabs.length }} hojas</UiBadge>
              </div>
              <small v-if="row.reportingMonth && row.reportingMonth !== activeGroup.reportingMonth" class="task-meta">
                Mes de asignación: {{ monthName(row.reportingMonth) }}
              </small>
            </template>

            <template #cell-status="{ row }">
              <div class="status-stack">
                <DeliverableStatusBadge :status="row.status" />
                <UiBadge v-if="row.coordinatorSignedAt || row.reviewedAt" tone="success">Autorizado y firmado</UiBadge>
                <UiBadge v-else-if="row.verifiedAt" tone="info">Verificado (luz verde)</UiBadge>
              </div>
            </template>

            <template #cell-delayDays="{ row }">
              <div class="delay-stack">
                <UiBadge v-if="row.delayDays > 0" tone="danger">
                  Con retraso: {{ formatDelayDuration(row.delayDays, row.delayLabel) }}
                </UiBadge>
                <span v-else>Sin retraso</span>
                <small v-if="row.dueDate" class="task-meta">
                  Límite: {{ row.dueDate }} (+5 días naturales)
                </small>
              </div>
            </template>

            <template #cell-actions="{ row }">
              <div class="task-actions-cell">
                <ScheduledFormButton
                  :tabs="row.scheduledTabs"
                  :label="row.status === 'Pending' ? 'Capturar' : 'Consultar'"
                  @open="tabKey => emit('open', row, tabKey)"
                >
                  <template #actions>
                    <UiButton variant="secondary" class="btn-sm" :disabled="busyPreview" @click="emit('preview', row)">
                      Vista previa
                    </UiButton>
                    <UiButton variant="secondary" class="btn-sm" :disabled="busyExport" @click="emit('export', row)">
                      Exportar
                    </UiButton>
                  </template>
                </ScheduledFormButton>
              </div>
            </template>
          </UiTable>
        </div>
      </div>
    </div>
  </UiCard>
</template>

<style scoped>
.elaboration-tabs-shell {
  display: flex;
  flex-direction: column;
  gap: 0.9rem;
  min-width: 0;
}

.report-tabs-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  border-bottom: 1px solid var(--color-border, #e2e8f0);
  padding-bottom: 0.65rem;
}

.report-tab-btn {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  padding: 0.45rem 0.9rem;
  font-size: 0.85rem;
  font-weight: 600;
  color: var(--color-text-secondary, #475569);
  background-color: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 8px;
  cursor: pointer;
  transition: background-color 0.15s ease, border-color 0.15s ease, color 0.15s ease;
}

.report-tab-btn:hover {
  border-color: var(--color-primary, #1b396a);
  color: var(--color-text-primary, #1e293b);
}

.report-tab-btn.active {
  color: var(--color-white, #ffffff);
  background-color: var(--color-primary, #1b396a);
  border-color: var(--color-primary, #1b396a);
}

.report-panel-block {
  border: 1px solid var(--color-border, #e2e8f0);
  border-left: 4px solid var(--color-primary, #1b396a);
  border-radius: 10px;
  background-color: var(--color-bg-light, #f8fafc);
  overflow: hidden;
  min-width: 0;
}

.report-panel-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem 1rem;
  padding: 0.75rem 1rem;
  border-bottom: 1px solid var(--color-border, #e2e8f0);
  background-color: var(--color-surface-white, #ffffff);
}

.report-panel-title {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.report-panel-title h3 {
  margin: 0;
  font-size: 0.96rem;
  font-weight: 700;
}

.report-panel-month {
  font-weight: 500;
  color: var(--color-text-secondary, #64748b);
}

.report-panel-count {
  font-size: 0.82rem;
  color: var(--color-text-secondary, #64748b);
}

.report-panel-body {
  padding: 0.85rem 1rem 1rem;
  background-color: var(--color-surface-white, #ffffff);
  min-width: 0;
}

.pending-formats {
  margin: 0 0 0.85rem;
  padding-inline-start: 1.25rem;
  font-size: 0.84rem;
  color: var(--color-text-secondary, #64748b);
}

.empty-tasks-msg {
  margin: 0.25rem 0;
}

.task-title,
.status-stack {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.4rem;
}

.delay-stack {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.2rem;
}

.task-meta {
  display: block;
  color: var(--color-text-muted, #64748b);
  font-size: 0.78rem;
}

.task-actions-cell :deep(.form-buttons) {
  flex-wrap: nowrap;
  align-items: center;
}

.task-actions-cell :deep(.btn-sm) {
  padding: 0.3rem 0.65rem;
  min-height: 34px;
  font-size: 0.8rem;
  white-space: nowrap;
}

.elaboration-table :deep(table) {
  white-space: normal;
}

.elaboration-table :deep(th),
.elaboration-table :deep(td) {
  white-space: normal;
  vertical-align: middle;
}
</style>
