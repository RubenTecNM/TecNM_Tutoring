<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { isAxiosError } from 'axios'
import { RouterLink } from 'vue-router'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { useUnsavedChangesGuard } from '../../../shared/composables/useUnsavedChangesGuard'
import { complianceApi } from '../api/complianceApi'
import type { DeliverySchedule, DeliveryScheduleDocument } from '../types/compliance'

const props = defineProps<{ periodoId: number; canEdit: boolean }>()

const REPORT_TITLES: Record<number, string> = {
  1: 'Primer informe (Arranque)',
  2: 'Segundo informe (Seguimiento)',
  3: 'Tercer informe (Seguimiento)',
  4: 'Cuarto informe (Informe final de tutores)',
  5: 'Quinto informe (Informe final coordinación)',
}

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
  return [1, 2, 3, 4, 5].map(number => {
    const docs = items
      .filter(doc => doc.entregaNumero === number)
      .sort((a, b) => a.orderInDelivery - b.orderInDelivery)
    return {
      number,
      title: REPORT_TITLES[number] ?? `Informe ${number}`,
      coordinatorOnly: number === 5,
      docs,
    }
  }).filter(group => group.docs.length > 0)
})

useUnsavedChangesGuard(isDirty)

function capitalize(text: string): string {
  return text ? text.charAt(0).toUpperCase() + text.slice(1) : text
}

function formatMonth(doc: DeliveryScheduleDocument): string {
  return capitalize(monthFormatter.format(Date.UTC(doc.dueYear, doc.fixedMonth - 1, 1)))
}

function parseDraftDay(raw: string): number | null | 'invalid' {
  const clean = raw.trim()
  if (!clean) return null
  const num = Number(clean)
  if (!Number.isInteger(num)) return 'invalid'
  return num
}

function isDayInvalid(doc: DeliveryScheduleDocument): boolean {
  const parsed = parseDraftDay(draftDay(doc))
  if (parsed === 'invalid') return true
  if (parsed === null) return false
  return parsed < 1 || parsed > doc.maxDay
}

function previewDueDate(doc: DeliveryScheduleDocument): string {
  if (!props.canEdit) {
    return doc.dueDate ? dateFormatter.format(new Date(doc.dueDate)) : 'Día pendiente de asignar'
  }
  const parsed = parseDraftDay(draftDay(doc))
  if (parsed === 'invalid' || (parsed !== null && (parsed < 1 || parsed > doc.maxDay))) {
    return `Día fuera de rango (1–${doc.maxDay})`
  }
  if (parsed === null) return 'Día pendiente de asignar'
  return dateFormatter.format(new Date(Date.UTC(doc.dueYear, doc.fixedMonth - 1, parsed)))
}

const hasInvalidDraft = computed(() =>
  (schedule.value?.items ?? []).some(doc => isDayInvalid(doc)),
)

function hydrate(data: DeliverySchedule): void {
  schedule.value = data
  draft.value = Object.fromEntries(data.items.map(doc => [documentKey(doc), storedDay(doc)]))
}

async function loadSchedule(): Promise<void> {
  if (!props.periodoId) return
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

  const items = changed.value.map(doc => {
    const parsed = parseDraftDay(draftDay(doc))
    return {
      doc,
      entregaNumero: doc.entregaNumero,
      itemKey: doc.itemKey,
      assignedDueDay: parsed === 'invalid' ? -1 : parsed,
    }
  })

  const invalid = items.find(({ assignedDueDay: day, doc }) =>
    day !== null && (!Number.isInteger(day) || day < 1 || day > doc.maxDay),
  )
  if (invalid) {
    errorMessage.value = `${invalid.doc.title} (${formatMonth(invalid.doc)}): captura un día entero entre 1 y ${invalid.doc.maxDay}.`
    return
  }

  isSaving.value = true
  try {
    const payload = items.map(({ entregaNumero, itemKey, assignedDueDay }) => ({
      entregaNumero,
      itemKey,
      assignedDueDay,
    }))
    hydrate(await complianceApi.saveDeliverySchedule(props.periodoId, schedule.value.version, payload))
    successMessage.value = `Días de entrega guardados para ${schedule.value.periodLabel}.`
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
    hasConflict.value = isAxiosError(error) && error.response?.status === 409
  } finally {
    isSaving.value = false
  }
}

watch(() => props.periodoId, () => {
  void loadSchedule()
})

onMounted(loadSchedule)
</script>

<template>
  <UiCard
    :title="canEdit ? 'Calendario de 5 Informes y Días de Entrega por Documento' : 'Calendario de Entregas del Periodo'"
    :description="schedule?.periodLabel
      ? `Mes fijo por informe para ${schedule.periodLabel}. ${canEdit ? 'Solo Coordinación asigna o edita el día exacto de cada documento.' : 'Fechas límite asignadas por Coordinación (solo lectura).'}`
      : undefined"
    :aria-busy="isLoading"
  >
    <div v-if="schedule && !isLoading && canEdit" class="schedule-toolbar">
      <div class="schedule-toolbar-info">
        <UiBadge tone="info">Solo Coordinación</UiBadge>
        <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
      </div>
      <div class="schedule-toolbar-actions">
        <UiButton
          variant="secondary"
          class="btn-sm"
          :disabled="!isDirty || isSaving"
          @click="hydrate(schedule)"
        >
          Descartar cambios
        </UiButton>
        <UiButton
          variant="primary"
          class="btn-sm"
          :disabled="!isDirty || hasConflict || hasInvalidDraft || isSaving"
          :loading="isSaving"
          @click="saveSchedule"
        >
          Guardar días de entrega
        </UiButton>
      </div>
    </div>

    <UiAlert
      v-if="successMessage"
      title="Calendario actualizado"
      tone="success"
      dismissible
      @dismiss="successMessage = ''"
    >
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="errorMessage" title="Validación de fechas" tone="danger">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="isLoading" title="Cargando calendario de informes…" tone="info" />
    <UiButton
      v-if="hasConflict || (!isLoading && !schedule)"
      variant="secondary"
      class="btn-sm"
      @click="loadSchedule"
    >
      Recargar calendario
    </UiButton>

    <div v-if="schedule && !isLoading" class="reports-schedule-grid">
      <section
        v-for="group in groups"
        :key="group.number"
        class="report-schedule-block"
        :class="{ 'is-coordinator-only': group.coordinatorOnly }"
      >
        <header class="report-block-head">
          <div class="report-block-title">
            <UiBadge :tone="group.coordinatorOnly ? 'purple' : 'info'">
              Informe {{ group.number }}
            </UiBadge>
            <h3>{{ group.title }}</h3>
            <UiBadge v-if="group.coordinatorOnly" tone="purple">Solo coordinación</UiBadge>
          </div>
          <div class="report-block-month">
            <span class="fixed-month-pill">
              Mes fijo: <strong>{{ formatMonth(group.docs[0]!) }}</strong>
              (1–{{ group.docs[0]!.maxDay }})
            </span>
            <RouterLink
              v-if="group.coordinatorOnly && canEdit"
              class="coordinator-report-link"
              :to="{ name: 'metrics-reporte-semestral', params: { periodoId } }"
            >
              Abrir Informe Coordinación →
            </RouterLink>
          </div>
        </header>

        <div class="schedule-table-wrap">
          <table class="schedule-table">
            <thead>
              <tr>
                <th scope="col" class="col-order">#</th>
                <th scope="col">Documento</th>
                <th scope="col">Mes fijo</th>
                <th v-if="canEdit" scope="col">Día asignado</th>
                <th scope="col">Fecha límite resultante</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="doc in group.docs" :key="documentKey(doc)">
                <td class="col-order">{{ doc.orderInDelivery }}</td>
                <td class="col-doc">
                  <span>{{ doc.title }}</span>
                  <UiBadge v-if="doc.opcional" tone="warning">Opcional</UiBadge>
                </td>
                <td class="col-month">{{ formatMonth(doc) }}</td>
                <td v-if="canEdit" class="col-day">
                  <input
                    v-model="draft[documentKey(doc)]"
                    type="text"
                    inputmode="numeric"
                    class="day-input"
                    :class="{ invalid: isDayInvalid(doc) }"
                    :aria-label="`Día de entrega para ${doc.title} en ${formatMonth(doc)}`"
                    :placeholder="`1–${doc.maxDay}`"
                    :disabled="isSaving"
                  />
                </td>
                <td class="col-result" :class="{ 'text-invalid': canEdit && isDayInvalid(doc) }">
                  {{ previewDueDate(doc) }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    </div>
  </UiCard>
</template>

<style scoped>
.schedule-toolbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-bottom: 1rem;
}

.schedule-toolbar-info,
.schedule-toolbar-actions {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.reports-schedule-grid {
  display: flex;
  flex-direction: column;
  gap: 1rem;
  margin-top: 0.75rem;
}

.report-schedule-block {
  border: 1px solid var(--color-border, #e2e8f0);
  border-left: 4px solid var(--color-primary, #1b396a);
  border-radius: 10px;
  background-color: var(--color-bg-light, #f8fafc);
  overflow: hidden;
}

.report-schedule-block.is-coordinator-only {
  border-left-color: var(--color-purple, #8b5cf6);
}

.report-block-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem 1rem;
  padding: 0.75rem 1rem;
  border-bottom: 1px solid var(--color-border, #e2e8f0);
  background-color: var(--color-surface-white, #ffffff);
}

.report-block-title {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.report-block-title h3 {
  margin: 0;
  font-size: 0.94rem;
  font-weight: 700;
  color: var(--color-text-primary, #1e293b);
}

.report-block-month {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.65rem;
}

.fixed-month-pill {
  font-size: 0.8rem;
  color: var(--color-text-secondary, #475569);
  font-variant-numeric: tabular-nums;
}

.coordinator-report-link {
  font-size: 0.8rem;
  font-weight: 600;
  color: var(--color-primary, #1b396a);
  text-decoration: none;
  padding: 0.25rem 0.6rem;
  border: 1px solid var(--color-border-medium, #cbd5e1);
  border-radius: 6px;
  background-color: var(--color-bg-light, #f8fafc);
}

.coordinator-report-link:hover {
  background-color: var(--color-primary-subtle, #ebf3ff);
}

.schedule-table-wrap {
  overflow-x: auto;
}

.schedule-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.84rem;
  background-color: var(--color-surface-white, #ffffff);
}

.schedule-table th,
.schedule-table td {
  padding: 0.55rem 0.75rem;
  border-bottom: 1px solid var(--color-border-light, #f1f5f9);
  text-align: left;
  vertical-align: middle;
}

.schedule-table tbody tr:last-child td {
  border-bottom: 0;
}

.col-order {
  width: 44px;
  font-weight: 700;
  color: var(--color-primary, #1b396a);
  font-variant-numeric: tabular-nums;
}

.col-doc {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.4rem;
  font-weight: 500;
  color: var(--color-text-primary, #1e293b);
}

.col-month {
  white-space: nowrap;
  color: var(--color-text-secondary, #475569);
}

.col-day {
  width: 112px;
}

.day-input {
  width: 84px;
  min-width: 72px;
  min-height: 36px;
  padding: 0.35rem 0.5rem;
  text-align: center;
  font-variant-numeric: tabular-nums;
  border: 1px solid var(--input-border, #cbd5e1);
  border-radius: 6px;
  background-color: var(--input-bg, #ffffff);
  color: var(--color-text-primary, #1e293b);
}

.day-input.invalid {
  border-color: var(--color-danger-strong, #dc2626);
  background-color: var(--color-danger-bg, #fef2f2);
}

.col-result {
  white-space: nowrap;
  font-size: 0.82rem;
  color: var(--color-text-primary, #1e293b);
  font-variant-numeric: tabular-nums;
}

.text-invalid {
  color: var(--color-danger-strong, #dc2626);
  font-weight: 600;
}

.btn-sm {
  padding: 0.3rem 0.7rem;
  font-size: 0.8125rem;
}
</style>
