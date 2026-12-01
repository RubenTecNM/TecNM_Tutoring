<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import {
  resolveAcademicPeriodById,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import { complianceApi } from '../api/complianceApi'
import type { DocumentDueDayConfig, SaveDocumentDueDayItem } from '../types/compliance'
import {
  buildDocumentScheduleKey,
  formatDueDateLabel,
  validateAssignedDueDay,
} from '../utils/deliverySchedule'

const props = defineProps<{
  periodoId: number
  userRole?: string
}>()

const emit = defineEmits<{
  saved: []
  'open-final-coordinator': []
}>()

const isLoading = ref(true)
const isSaving = ref(false)
const isDirty = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
const items = ref<DocumentDueDayConfig[]>([])
const draftDays = ref<Record<string, string>>({})

const isCoordinator = computed(() => props.userRole === 'Admin')
const periodInfo = computed(() => resolveAcademicPeriodById(props.periodoId))

const groupedReports = computed(() => {
  return periodInfo.value.reports.map((win) => {
    const docs = items.value
      .filter((d) => d.entregaNumero === win.entregaNumero)
      .sort((a, b) => a.orderInDelivery - b.orderInDelivery)
    return {
      window: win,
      docs,
    }
  })
})

function keyOf(entregaNumero: EntregaNumero, itemKey: string): string {
  return buildDocumentScheduleKey(entregaNumero, itemKey)
}

function hydrateDrafts(list: DocumentDueDayConfig[]): void {
  const next: Record<string, string> = {}
  for (const doc of list) {
    next[keyOf(doc.entregaNumero, doc.itemKey)] =
      doc.assignedDueDay !== null ? String(doc.assignedDueDay) : ''
  }
  draftDays.value = next
  isDirty.value = false
}

async function loadSchedule(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    const data = await complianceApi.getDocumentDueDays(props.periodoId)
    items.value = data
    hydrateDrafts(data)
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

function onDayInput(doc: DocumentDueDayConfig, event: Event): void {
  const target = event.target as HTMLInputElement
  draftDays.value[keyOf(doc.entregaNumero, doc.itemKey)] = target.value
  isDirty.value = true
  successMessage.value = ''
}

function parseDraftDay(raw: string | undefined): number | null | 'invalid' {
  const clean = String(raw ?? '').trim()
  if (!clean) return null
  const num = Number(clean)
  if (!Number.isInteger(num)) return 'invalid'
  return num
}

function isDayInvalid(doc: DocumentDueDayConfig): boolean {
  const parsed = parseDraftDay(draftDays.value[keyOf(doc.entregaNumero, doc.itemKey)])
  if (parsed === 'invalid') return true
  if (parsed === null) return false
  return parsed < 1 || parsed > doc.maxDay
}

function previewDueDate(doc: DocumentDueDayConfig): string {
  const parsed = parseDraftDay(draftDays.value[keyOf(doc.entregaNumero, doc.itemKey)])
  if (parsed === 'invalid' || (parsed !== null && (parsed < 1 || parsed > doc.maxDay))) {
    return `Día fuera de rango (1–${doc.maxDay})`
  }
  return formatDueDateLabel(doc.dueYear, doc.fixedMonth, parsed)
}

async function handleSaveSchedule(): Promise<void> {
  if (!isCoordinator.value || isSaving.value) return
  errorMessage.value = ''
  successMessage.value = ''

  const payload: SaveDocumentDueDayItem[] = []
  for (const doc of items.value) {
    const raw = draftDays.value[keyOf(doc.entregaNumero, doc.itemKey)]
    const parsed = parseDraftDay(raw)
    if (parsed === 'invalid') {
      errorMessage.value = `${doc.title} (${doc.fixedMonthLabel} ${doc.dueYear}): captura un número entero entre 1 y ${doc.maxDay}.`
      return
    }
    const err = validateAssignedDueDay(
      parsed,
      doc.maxDay,
      `${doc.title} (${doc.fixedMonthLabel} ${doc.dueYear})`,
    )
    if (err) {
      errorMessage.value = err
      return
    }
    payload.push({
      entregaNumero: doc.entregaNumero,
      itemKey: doc.itemKey,
      assignedDueDay: parsed,
    })
  }

  isSaving.value = true
  try {
    const saved = await complianceApi.saveDocumentDueDays(props.periodoId, payload, props.userRole)
    items.value = saved
    hydrateDrafts(saved)
    successMessage.value = `Días de entrega guardados para ${periodInfo.value.label}.`
    emit('saved')
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isSaving.value = false
  }
}

watch(
  () => props.periodoId,
  () => {
    void loadSchedule()
  },
)

onMounted(() => {
  void loadSchedule()
})
</script>

<template>
  <UiCard
    v-if="isCoordinator"
    title="Calendario de 5 Informes y Días de Entrega por Documento"
    :description="`Mes fijo por informe para ${periodInfo.label}. Solo Coordinación asigna o edita el día exacto de cada documento.`"
    :aria-busy="isLoading"
  >
    <div class="schedule-toolbar">
      <div class="schedule-toolbar-info">
        <UiBadge tone="info">Solo Coordinación</UiBadge>
        <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
      </div>
      <div class="schedule-toolbar-actions">
        <UiButton
          variant="secondary"
          class="btn-sm"
          :disabled="isSaving || isLoading || !isDirty"
          @click="hydrateDrafts(items)"
        >
          Descartar cambios
        </UiButton>
        <UiButton
          variant="primary"
          class="btn-sm"
          :loading="isSaving"
          :disabled="isLoading || !isDirty"
          @click="handleSaveSchedule"
        >
          Guardar días de entrega
        </UiButton>
      </div>
    </div>

    <UiAlert
      v-if="successMessage"
      tone="success"
      title="Calendario actualizado"
      dismissible
      @dismiss="successMessage = ''"
    >
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="errorMessage" tone="danger" title="Validación de fechas">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="isLoading" tone="info" title="Cargando calendario de 5 informes..." />

    <div v-else class="reports-schedule-grid">
      <section
        v-for="group in groupedReports"
        :key="group.window.entregaNumero"
        class="report-schedule-block"
        :class="{ 'is-coordinator-only': group.window.coordinatorOnly }"
      >
        <header class="report-block-head">
          <div class="report-block-title">
            <UiBadge :tone="group.window.coordinatorOnly ? 'purple' : 'info'">
              Informe {{ group.window.entregaNumero }}
            </UiBadge>
            <h3>{{ group.window.reportLabel }}</h3>
            <UiBadge v-if="group.window.coordinatorOnly" tone="purple">
              Solo coordinación
            </UiBadge>
          </div>
          <div class="report-block-month">
            <span class="fixed-month-pill">
              Mes fijo: <strong>{{ group.window.fixedMonthLabel }} {{ group.window.dueYear }}</strong>
              (1–{{ group.window.maxDay }})
            </span>
            <UiButton
              v-if="group.window.coordinatorOnly"
              variant="secondary"
              class="btn-sm"
              @click="emit('open-final-coordinator')"
            >
              Abrir Informe Coordinación
            </UiButton>
          </div>
        </header>

        <div class="schedule-table-wrap">
          <table class="schedule-table">
            <thead>
              <tr>
                <th>#</th>
                <th>Documento</th>
                <th>Mes fijo</th>
                <th>Día asignado</th>
                <th>Fecha límite resultante</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="doc in group.docs" :key="keyOf(doc.entregaNumero, doc.itemKey)">
                <td class="col-order">{{ doc.orderInDelivery }}</td>
                <td class="col-doc">
                  <span>{{ doc.title }}</span>
                  <UiBadge v-if="doc.opcional" tone="warning">Opcional</UiBadge>
                </td>
                <td class="col-month">{{ doc.fixedMonthLabel }} {{ doc.dueYear }}</td>
                <td class="col-day">
                  <input
                    type="number"
                    class="day-input"
                    :class="{ invalid: isDayInvalid(doc) }"
                    :min="1"
                    :max="doc.maxDay"
                    step="1"
                    :placeholder="`1-${doc.maxDay}`"
                    :aria-label="`Día de entrega para ${doc.title} en ${doc.fixedMonthLabel} ${doc.dueYear}`"
                    :value="draftDays[keyOf(doc.entregaNumero, doc.itemKey)] ?? ''"
                    @input="onDayInput(doc, $event)"
                  />
                </td>
                <td class="col-result" :class="{ 'text-invalid': isDayInvalid(doc) }">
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
  gap: 0.5rem;
}

.fixed-month-pill {
  font-size: 0.8rem;
  color: var(--color-text-secondary, #475569);
  font-variant-numeric: tabular-nums;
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
  appearance: textfield;
  -moz-appearance: textfield;
}

.day-input::-webkit-inner-spin-button,
.day-input::-webkit-outer-spin-button {
  -webkit-appearance: none;
  margin: 0;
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
