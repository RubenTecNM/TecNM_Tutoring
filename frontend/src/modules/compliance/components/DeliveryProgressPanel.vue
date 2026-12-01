<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi } from '../api/complianceApi'
import type { DeliveryReportProgress } from '../types/compliance'

const props = defineProps<{ periodoId: number }>()
const reports = ref<DeliveryReportProgress[]>([])
const isLoading = ref(true)
const errorMessage = ref('')

async function loadProgress(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    reports.value = await complianceApi.getDeliveryProgress(props.periodoId)
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

onMounted(loadProgress)
</script>

<template>
  <UiCard title="Avance de los informes" :aria-busy="isLoading">
    <UiAlert v-if="isLoading" title="Cargando avance…" tone="info" />
    <UiAlert v-else-if="errorMessage" title="Avance no disponible" tone="warning">
      <UiText>{{ errorMessage }}</UiText>
      <UiButton variant="secondary" @click="loadProgress">Volver a consultar</UiButton>
    </UiAlert>
    <div v-else class="reports-progress">
      <section v-for="report in reports" :key="report.number" class="report-progress">
        <h3>Informe {{ report.number }}</h3>
        <UiBadge v-if="report.blockingReport" tone="warning">Bloqueado</UiBadge>
        <UiBadge v-else-if="!report.pending.length" tone="success">Completo</UiBadge>
        <UiBadge v-else tone="info">Disponible</UiBadge>
        <p>{{ report.requiredCount - report.pending.length }} de {{ report.requiredCount }} formatos obligatorios enviados.</p>
        <p v-if="report.blockingReport">Completa el informe {{ report.blockingReport.number }} para avanzar.</p>
        <ul v-else-if="report.pending.length">
          <li v-for="format in report.pending" :key="format.title">
            {{ format.title }} · {{ format.isAssigned ? 'Pendiente de envío' : 'Pendiente de asignación' }}
          </li>
        </ul>
      </section>
    </div>
  </UiCard>
</template>

<style scoped>
.reports-progress {
  display: grid;
  gap: 0.75rem;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 14rem), 1fr));
}

.report-progress {
  border: 1px solid var(--color-border, #d5dde6);
  border-radius: 0.5rem;
  padding: 0.75rem;
}

.report-progress h3 {
  margin-block: 0 0.5rem;
}

.report-progress ul {
  padding-inline-start: 1.25em;
}
</style>
