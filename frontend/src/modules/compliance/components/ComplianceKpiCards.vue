<script setup lang="ts">
import { computed } from 'vue'
import { UiCard, UiMetric } from '../../../shared/components'

const props = withDefaults(
  defineProps<{
    onTimeCount: number
    lateCount: number
    pendingCount: number
    optionalPendingCount?: number
    totalCount?: number
    totalDelayDays?: number
    requiredOnly?: boolean
  }>(),
  {
    optionalPendingCount: 0,
    totalCount: undefined,
    totalDelayDays: undefined,
  },
)

const computedTotal = computed(() =>
  props.totalCount !== undefined
    ? props.totalCount
    : props.onTimeCount + props.lateCount + props.pendingCount,
)

const pendingDescription = computed(() => {
  if (!props.requiredOnly) return 'Formatos asignados en espera de entrega'
  if (props.optionalPendingCount > 0) {
    return `Obligatorios en espera · +${props.optionalPendingCount} opcional${props.optionalPendingCount === 1 ? '' : 'es'} (Anexo 15)`
  }
  return 'Formatos obligatorios en espera (excluye Anexo 15)'
})

const totalDescription = computed(() => {
  if (props.requiredOnly && props.optionalPendingCount > 0) {
    return `Entregables requeridos · excluye ${props.optionalPendingCount} Anexo 15 pendiente${props.optionalPendingCount === 1 ? '' : 's'}`
  }
  return props.requiredOnly
    ? 'Entregables obligatorios y enviados del periodo'
    : 'Lista de formatos del periodo lectivo'
})
</script>

<template>
  <div class="kpi-grid">
    <UiCard metric class="kpi-card on-time">
      <UiMetric
        label="En tiempo"
        :value="onTimeCount"
        description="Formatos enviados sin retraso registrado"
      />
    </UiCard>

    <UiCard metric class="kpi-card late">
      <UiMetric
        label="Con retraso"
        :value="lateCount"
        :description="
          totalDelayDays !== undefined
            ? `${totalDelayDays} días de retraso acumulados`
            : 'Formatos enviados después de la fecha límite'
        "
      />
    </UiCard>

    <UiCard metric class="kpi-card pending">
      <UiMetric
        :label="requiredOnly ? 'Pendientes obligatorios' : 'Pendientes'"
        :value="pendingCount"
        :description="pendingDescription"
      />
    </UiCard>

    <UiCard v-if="computedTotal > 0 || optionalPendingCount > 0" metric class="kpi-card total">
      <UiMetric
        :label="requiredOnly ? 'Total requeridos' : 'Total entregables'"
        :value="computedTotal"
        :description="totalDescription"
      />
    </UiCard>
  </div>
</template>

<style scoped>
.kpi-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 1.25rem;
}

.kpi-card {
  border-top: 4px solid var(--color-border);
  transition: transform 0.15s ease, box-shadow 0.15s ease;
}

.kpi-card.on-time {
  border-top-color: var(--color-success, #22c55e);
}

.kpi-card.late {
  border-top-color: var(--color-danger, #ef4444);
}

.kpi-card.pending {
  border-top-color: var(--color-warning, #f59e0b);
}

.kpi-card.total {
  border-top-color: var(--color-primary, #1b396a);
}
</style>
