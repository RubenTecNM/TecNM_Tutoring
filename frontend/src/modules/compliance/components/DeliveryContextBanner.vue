<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiCallout } from '../../../shared/components'
import { complianceApi } from '../api/complianceApi'
import type { DeliverableTask, DeliverySchedule } from '../types/compliance'

const props = defineProps<{ task: DeliverableTask }>()
const schedule = ref<DeliverySchedule>()
const unavailable = ref(false)
const formatter = new Intl.DateTimeFormat('es-MX', { dateStyle: 'long', timeZone: 'UTC' })

const documents = computed(() => schedule.value?.items.filter(item =>
  item.entregaNumero < 5
  && item.formatKey === props.task.formatKey
  && item.fixedMonth === props.task.reportingMonth,
) ?? [])

watch(() => props.task.periodoId, async (period, _, onCleanup) => {
  let active = true
  onCleanup(() => { active = false })
  schedule.value = undefined
  unavailable.value = false
  try {
    const result = await complianceApi.getDeliverySchedule(period)
    if (active) schedule.value = result
  } catch {
    if (active) unavailable.value = true
  }
}, { immediate: true })
</script>

<template>
  <UiAlert v-if="task.blockingReport" title="Informe bloqueado" tone="warning" class="delivery-context">
    <p>Completa el informe {{ task.blockingReport.number }} antes de continuar.</p>
    <ul>
      <li v-for="format in task.blockingReport.pending" :key="format.title">
        {{ format.title }} · {{ format.isAssigned ? 'Pendiente de envío' : 'Pendiente de asignación' }}
      </li>
    </ul>
  </UiAlert>
  <UiCallout v-if="documents.length" class="delivery-context">
    <p><strong>Fechas de entrega · {{ schedule?.periodLabel }}</strong></p>
    <ul>
      <li v-for="doc in documents" :key="doc.itemKey">
        {{ doc.title }} · {{ doc.dueDate ? formatter.format(new Date(doc.dueDate)) : 'Día pendiente de asignar' }}
        <UiBadge v-if="doc.opcional" tone="warning">Opcional</UiBadge>
      </li>
    </ul>
  </UiCallout>
  <p v-else-if="unavailable" class="delivery-context">Calendario de entregas no disponible.</p>
</template>

<style scoped>
.delivery-context {
  margin-bottom: 1rem;
}
</style>
