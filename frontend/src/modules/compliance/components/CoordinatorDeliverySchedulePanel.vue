<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { isAxiosError } from 'axios'
import { RouterLink } from 'vue-router'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { useUnsavedChangesGuard } from '../../../shared/composables/useUnsavedChangesGuard'
import { complianceApi } from '../api/complianceApi'
import type { DeliverySchedule, DeliveryScheduleDocument } from '../types/compliance'

const props = defineProps<{ periodoId: number; canEdit: boolean }>()

const schedule = ref<DeliverySchedule>()
const draft = ref<Record<string, string>>({})
const isLoading = ref(true)
const isSaving = ref(false)
const hasConflict = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
const monthFormatter = new Intl.DateTimeFormat('es-MX', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const dateFormatter = new Intl.DateTimeFormat('es-MX', { dateStyle: 'long', timeZone: 'UTC' })

const documentKey = (doc: DeliveryScheduleDocument) => `${doc.entregaNumero}:${doc.itemKey}`
const storedDay = (doc: DeliveryScheduleDocument) => doc.assignedDueDay?.toString() ?? ''
const draftDay = (doc: DeliveryScheduleDocument) => draft.value[documentKey(doc)] ?? ''
const changed = computed(() => schedule.value?.items.filter(doc => draftDay(doc) !== storedDay(doc)) ?? [])
const isDirty = computed(() => changed.value.length > 0)
const groups = computed(() => {
  const items = schedule.value?.items ?? []
  return [1, 2, 3, 4, 5].map(number => ({
    number,
    docs: items.filter(doc => doc.entregaNumero === number),
  })).filter(group => group.docs.length > 0)
})

useUnsavedChangesGuard(isDirty)

function formatMonth(doc: DeliveryScheduleDocument): string {
  return monthFormatter.format(Date.UTC(doc.dueYear, doc.fixedMonth - 1, 1))
}

function formatDate(doc: DeliveryScheduleDocument): string {
  return doc.dueDate
    ? dateFormatter.format(new Date(doc.dueDate))
    : 'Día pendiente de asignar'
}

function hydrate(data: DeliverySchedule): void {
  schedule.value = data
  draft.value = Object.fromEntries(data.items.map(doc => [documentKey(doc), storedDay(doc)]))
}

async function loadSchedule(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    hydrate(await complianceApi.getDeliverySchedule(props.periodoId))
    hasConflict.value = false
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

async function saveSchedule(): Promise<void> {
  if (!props.canEdit || !schedule.value || isSaving.value || !isDirty.value) return
  errorMessage.value = ''
  successMessage.value = ''
  const items = changed.value.map(doc => ({
    entregaNumero: doc.entregaNumero,
    itemKey: doc.itemKey,
    assignedDueDay: draftDay(doc) === '' ? null : Number(draftDay(doc)),
  }))
  if (items.some(({ assignedDueDay: day }, i) => day !== null
    && (!Number.isInteger(day) || day < 1 || day > changed.value[i]!.maxDay))) {
    errorMessage.value = 'Cada día debe estar dentro del mes indicado.'
    return
  }

  isSaving.value = true
  try {
    hydrate(await complianceApi.saveDeliverySchedule(props.periodoId, schedule.value.version, items))
    successMessage.value = 'Se guardaron las fechas de entrega.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
    hasConflict.value = isAxiosError(error) && error.response?.status === 409
  } finally {
    isSaving.value = false
  }
}

onMounted(loadSchedule)
</script>

<template>
  <UiCard
    title="Calendario de entregas"
    :description="schedule?.periodLabel"
    :aria-busy="isLoading"
  >
    <UiAlert v-if="errorMessage" title="Calendario" tone="danger">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="successMessage" title="Calendario actualizado" tone="success">
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="isLoading" title="Cargando calendario…" tone="info" />
    <UiButton v-if="hasConflict || (!isLoading && !schedule)" variant="secondary" @click="loadSchedule">
      Recargar calendario
    </UiButton>

    <template v-if="schedule && !isLoading">
      <div v-if="canEdit" class="schedule-toolbar">
        <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
        <div class="schedule-actions">
          <UiButton
            variant="secondary"
            :disabled="!isDirty || isSaving"
            @click="hydrate(schedule)"
          >
            Descartar cambios
          </UiButton>
          <UiButton
            variant="primary"
            :disabled="!isDirty || hasConflict || isSaving"
            :loading="isSaving"
            @click="saveSchedule"
          >
            Guardar fechas
          </UiButton>
        </div>
      </div>

      <details v-for="group in groups" :key="group.number" class="report-schedule-block">
        <summary>
          <strong>{{ group.number === 5 ? 'Informe final de coordinación' : `Informe ${group.number}` }}</strong>
          <span>{{ formatMonth(group.docs[0]!) }}</span>
        </summary>
        <RouterLink
          v-if="group.number === 5"
          :to="{ name: 'metrics-reporte-semestral', params: { periodoId } }"
        >
          Abrir informe de coordinación
        </RouterLink>
        <div class="schedule-table-wrap">
          <table class="schedule-table">
            <thead>
              <tr>
                <th scope="col">Documento</th>
                <th v-if="canEdit" scope="col">Día asignado</th>
                <th scope="col">Fecha límite</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="doc in group.docs" :key="documentKey(doc)">
                <td>
                  {{ doc.title }}
                  <UiBadge v-if="doc.opcional" tone="warning">Opcional</UiBadge>
                </td>
                <td v-if="canEdit">
                  <input
                    v-model="draft[documentKey(doc)]"
                    type="text"
                    inputmode="numeric"
                    class="day-input"
                    :aria-label="`Día de entrega de ${doc.title}`"
                    :placeholder="`1–${doc.maxDay}`"
                    :disabled="isSaving"
                  />
                </td>
                <td>{{ formatDate(doc) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </details>
    </template>
  </UiCard>
</template>

<style scoped>
.schedule-toolbar, .schedule-actions, summary {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.75rem;
}

.schedule-toolbar, summary {
  justify-content: space-between;
}

.schedule-actions {
  margin-inline-start: auto;
}

.report-schedule-block {
  margin-block: 0.75rem;
  border: 1px solid var(--color-border, #d5dde6);
  border-radius: 0.5rem;
  padding: 0.75rem;
}

summary {
  cursor: pointer;
}

.report-schedule-block[open] summary {
  margin-bottom: 0.75rem;
}

.schedule-table-wrap {
  overflow-x: auto;
}

.schedule-table {
  width: 100%;
  border-collapse: collapse;
  text-align: left;
}

.schedule-table th, .schedule-table td {
  padding: 0.5rem;
  border-bottom: 1px solid var(--color-border, #d5dde6);
}

.day-input {
  width: 5rem;
  padding: 0.35rem;
}
</style>
