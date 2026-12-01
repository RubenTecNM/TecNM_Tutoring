<script setup lang="ts">
import { computed } from 'vue'
import { UiAlert, UiBadge, UiText } from '../../../shared/components'
import type { DeliverableTask } from '../types/compliance'
import { resolveTaskDeliveryContext } from '../utils/deliverySchedule'

const props = defineProps<{
  task: DeliverableTask
  lockReason?: string
}>()

const ctx = computed(() => resolveTaskDeliveryContext(props.task))
</script>

<template>
  <section class="delivery-context-stack" aria-label="Contexto de entrega y periodo">
    <div class="delivery-context-bar" :class="{ 'is-optional': ctx.opcional }">
      <div class="context-main">
        <div class="context-badges">
          <UiBadge tone="info">Entrega {{ ctx.entregaNumero }}</UiBadge>
          <UiBadge :tone="ctx.entregaNumero === 4 ? 'purple' : 'success'">
            {{ ctx.reportLabel }}
          </UiBadge>
          <UiBadge v-if="ctx.opcional" tone="warning">Opcional</UiBadge>
        </div>
        <div class="context-meta">
          <span><strong>Periodo:</strong> {{ ctx.periodLabel }}</span>
          <span><strong>Mes fijo:</strong> {{ ctx.fixedMonthLabel }} {{ ctx.dueYear }}</span>
          <span><strong>Fecha límite (coordinación):</strong> {{ ctx.dueDateLabel }}</span>
        </div>
        <p v-if="ctx.finalReportNote" class="context-note">
          {{ ctx.finalReportNote }}
        </p>
      </div>
    </div>

    <UiAlert v-if="ctx.opcional && ctx.optionalNote" tone="info" title="Formato opcional (Anexo 15)">
      <UiText>{{ ctx.optionalNote }}</UiText>
    </UiAlert>

    <UiAlert v-if="lockReason" tone="warning" title="Entrega bloqueada por secuencia">
      <UiText>{{ lockReason }}</UiText>
    </UiAlert>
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
  gap: 0.4rem;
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

.context-note {
  margin: 0;
  font-size: 0.8rem;
  color: var(--color-text-secondary, #475569);
}
</style>
