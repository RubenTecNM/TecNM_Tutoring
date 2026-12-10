<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { academicMonthLabel } from '../../../shared/api/academicPeriods'
import { UiAlert, UiBadge, UiText } from '../../../shared/components'
import { complianceApi } from '../api/complianceApi'
import type { DeliverableTask, DeliverySchedule } from '../types/compliance'

const props = defineProps<{ task: DeliverableTask }>()
const schedule = ref<DeliverySchedule>()
const unavailable = ref(false)
const dateFormatter = new Intl.DateTimeFormat('es-MX', { dateStyle: 'long', timeZone: 'UTC' })

const REPORT_LABELS: Record<number, string> = {
  1: 'Primer informe',
  2: 'Segundo informe',
  3: 'Tercer informe',
  4: 'Cuarto informe · Final',
}

const documents = computed(() =>
  schedule.value?.items.filter(item =>
    item.entregaNumero < 5
    && item.formatKey === props.task.formatKey
    && item.fixedMonth === props.task.reportingMonth,
  ) ?? [],
)

const primaryDoc = computed(() => documents.value[0])
const reportNumber = computed(() => props.task.deliveryReport?.number ?? primaryDoc.value?.entregaNumero)
const isOptional = computed(() =>
  Boolean(props.task.deliveryReport?.optional ?? primaryDoc.value?.opcional),
)
const fixedMonthLabel = computed(() => {
  const month = props.task.deliveryReport?.month ?? primaryDoc.value?.fixedMonth ?? props.task.reportingMonth
  const year = props.task.deliveryReport?.year ?? primaryDoc.value?.dueYear
  if (!month) return '—'
  return year ? `${academicMonthLabel(month)} ${year}` : academicMonthLabel(month)
})

const dueDateSummary = computed(() => {
  if (!documents.value.length) return 'Día pendiente de asignar'
  const assigned = documents.value
    .map(doc => (doc.dueDate ? dateFormatter.format(new Date(doc.dueDate)) : null))
    .filter((d): d is string => Boolean(d))
  if (!assigned.length) return 'Día pendiente de asignar'
  return [...new Set(assigned)].join(' · ')
})

watch(
  () => props.task.periodoId,
  async (period, _, onCleanup) => {
    let active = true
    onCleanup(() => {
      active = false
    })
    schedule.value = undefined
    unavailable.value = false
    if (!period) return
    try {
      const result = await complianceApi.getDeliverySchedule(period)
      if (active) schedule.value = result
    } catch {
      if (active) unavailable.value = true
    }
  },
  { immediate: true },
)
</script>

<template>
  <section class="delivery-context-stack" aria-label="Contexto de entrega y periodo">
    <div
      v-if="documents.length || reportNumber"
      class="delivery-context-bar"
      :class="{ 'is-optional': isOptional }"
    >
      <div class="context-main">
        <div class="context-badges">
          <UiBadge v-if="reportNumber" tone="info">Entrega {{ reportNumber }}</UiBadge>
          <UiBadge v-if="reportNumber" :tone="reportNumber === 4 ? 'purple' : 'success'">
            {{ REPORT_LABELS[reportNumber] ?? `Informe ${reportNumber}` }}
          </UiBadge>
          <UiBadge v-if="isOptional" tone="warning">Opcional</UiBadge>
        </div>
        <div class="context-meta">
          <span><strong>Periodo:</strong> {{ schedule?.periodLabel || `Periodo ${task.periodoId}` }}</span>
          <span><strong>Mes fijo:</strong> {{ fixedMonthLabel }}</span>
          <span><strong>Fecha límite (coordinación):</strong> {{ dueDateSummary }}</span>
        </div>
        <ul v-if="documents.length > 1" class="context-docs-list">
          <li v-for="doc in documents" :key="doc.itemKey">
            {{ doc.title }} · {{ doc.dueDate ? dateFormatter.format(new Date(doc.dueDate)) : 'Día pendiente de asignar' }}
          </li>
        </ul>
      </div>
    </div>

    <UiAlert v-if="isOptional" tone="info" title="Formato opcional (Anexo 15)">
      <UiText>Este formato es opcional y no bloquea el avance hacia la siguiente entrega.</UiText>
    </UiAlert>

    <UiAlert v-if="task.blockingReport" title="Entrega bloqueada por secuencia" tone="warning">
      <UiText>Completa el informe {{ task.blockingReport.number }} antes de enviar este entregable:</UiText>
      <ul class="blocking-list">
        <li v-for="format in task.blockingReport.pending" :key="format.title">
          {{ format.title }} · {{ format.isAssigned ? 'Pendiente de envío' : 'Pendiente de asignación' }}
        </li>
      </ul>
    </UiAlert>

    <p v-else-if="unavailable && !reportNumber" class="context-unavailable">
      Calendario de entregas no disponible.
    </p>
  </section>
</template>

<style scoped>
.delivery-context-stack {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  margin-bottom: 1.25rem;
}

.delivery-context-bar {
  padding: 0.875rem 1rem;
  border-radius: 10px;
  border: 1px solid var(--color-border, #e2e8f0);
  border-left: 4px solid var(--color-primary, #1b396a);
  background-color: var(--color-surface-white, #ffffff);
  box-shadow: var(--card-shadow);
}

.delivery-context-bar.is-optional {
  border-left-color: var(--color-warning, #f59e0b);
}

.context-main {
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
}

.context-badges {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.4rem;
}

.context-meta {
  display: flex;
  flex-wrap: wrap;
  gap: 0.35rem 1.25rem;
  font-size: 0.84rem;
  color: var(--color-text-primary, #1e293b);
}

.context-docs-list,
.blocking-list {
  margin: 0.25rem 0 0;
  padding-left: 1.2rem;
  font-size: 0.82rem;
  color: var(--color-text-secondary, #475569);
}

.context-unavailable {
  margin: 0;
  font-size: 0.82rem;
  color: var(--color-text-secondary, #475569);
}
</style>
