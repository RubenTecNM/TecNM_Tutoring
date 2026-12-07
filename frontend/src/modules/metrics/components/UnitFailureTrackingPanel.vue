<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { metricsApi } from '../api/metricsApi'
import UnitFailureChart from './UnitFailureChart.vue'
import type { UnitFailureTrackingPayload } from '../types/metrics'

const UNIT_HEADERS = ['I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII'] as const

const props = defineProps<{
  periodoId: number
  readOnly: boolean
  teacherName: string
}>()

interface TrackingRow {
  id: string
  claveMateria: string
  subjectName: string
  grupo: string
  teacherName: string
  units: string[]
  persisted: boolean
  averageFailure: number | null
}

const commentsId = useId()
const rows = ref<TrackingRow[]>([])
const tracking = ref<UnitFailureTrackingPayload | null>(null)
const comments = ref('')
const isLoading = ref(false)
const isSaving = ref(false)
const isDirty = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
let loadSequence = 0
let nextRowId = 0

function parsePercent(value: string): number | null {
  return value.trim() ? Number(value) : null
}

function isHighFailure(value = ''): boolean {
  const percentage = parsePercent(value)
  return percentage !== null && percentage > 30 && percentage <= 100
}

function mean(values: (number | null)[]): number | null {
  const present = values.filter((value): value is number => value !== null
    && Number.isFinite(value) && value >= 0 && value <= 100)
  return present.length ? present.reduce((sum, value) => sum + value, 0) / present.length : null
}

function rowAverage(row: TrackingRow): number | null {
  return props.readOnly ? row.averageFailure : mean(row.units.map(parsePercent))
}

function displayAverage(value: number | null): string {
  return value === null ? '—' : `${Math.round(value * 10) / 10}%`
}

const finalAverage = computed(() => props.readOnly
  ? tracking.value?.averageFailure ?? null : mean(rows.value.map(rowAverage)))

function updateRowField(row: TrackingRow, key: 'claveMateria' | 'grupo', event: Event): void {
  row[key] = (event.target as HTMLInputElement).value
  isDirty.value = true
}

function updateUnit(row: TrackingRow, index: number, event: Event): void {
  row.units[index] = (event.target as HTMLInputElement).value
  isDirty.value = true
}

function addRow(): void {
  if (props.readOnly || !tracking.value || isSaving.value || rows.value.length >= 200) return

  rows.value.push({
    id: `draft-${++nextRowId}`,
    claveMateria: '',
    subjectName: '',
    grupo: '',
    teacherName: props.teacherName,
    units: Array.from({ length: 8 }, () => ''),
    persisted: false,
    averageFailure: null,
  })
  isDirty.value = true
}

function discardDraftRow(row: TrackingRow): void {
  if (row.persisted || isSaving.value) return
  rows.value = rows.value.filter((item) => item.id !== row.id)
}

function applyTracking(data: UnitFailureTrackingPayload): void {
  tracking.value = data
  rows.value = data.rows.map((row) => ({
    ...row,
    units: row.units.map((value) => value === null ? '' : String(value)),
    persisted: true,
  }))
  comments.value = data.comments
  isDirty.value = false
}

async function loadTracking(): Promise<void> {
  const sequence = ++loadSequence
  isLoading.value = true
  errorMessage.value = ''
  successMessage.value = ''
  tracking.value = null
  rows.value = []
  comments.value = ''
  isDirty.value = false
  try {
    const data = await metricsApi.getUnitFailureTracking(props.periodoId)
    if (sequence === loadSequence) applyTracking(data)
  } catch (error) {
    if (sequence === loadSequence) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (sequence === loadSequence) isLoading.value = false
  }
}

function reload(): void {
  if (isDirty.value && !window.confirm('Hay cambios sin guardar. ¿Deseas recargar la última captura?')) return
  void loadTracking()
}

function validate(): string | null {
  for (const [index, row] of rows.value.entries()) {
    if (!row.claveMateria.trim() || !row.grupo.trim()) {
      return `Completa la clave de materia y el grupo en la fila ${index + 1}.`
    }
    for (const [unit, input] of row.units.entries()) {
      const value = parsePercent(input)
      if (value !== null && (!Number.isFinite(value) || value < 0 || value > 100
        || Math.round(value * 100) / 100 !== value)) {
        return `Fila ${index + 1}, unidad ${UNIT_HEADERS[unit]}: ingresa un porcentaje de 0 a 100 con hasta dos decimales.`
      }
    }
  }
  return null
}

async function handleSave(): Promise<void> {
  if (props.readOnly || !tracking.value || isLoading.value || isSaving.value || !isDirty.value) return

  const invalid = validate()
  if (invalid) {
    errorMessage.value = invalid
    return
  }

  const sequence = loadSequence
  isSaving.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const data = await metricsApi.saveUnitFailureTracking({
      periodoId: props.periodoId,
      version: tracking.value.version,
      rows: rows.value.map((row) => ({
        claveMateria: row.claveMateria.trim(),
        grupo: row.grupo.trim(),
        units: row.units.map(parsePercent),
      })),
      comments: comments.value.trim(),
    })
    if (sequence === loadSequence) {
      applyTracking(data)
      successMessage.value = 'Seguimiento por unidad guardado.'
    }
  } catch (error) {
    if (sequence === loadSequence) errorMessage.value = normalizeApiError(error).message
  } finally {
    isSaving.value = false
  }
}

watch(() => props.periodoId, loadTracking, { immediate: true })
</script>

<template>
  <UiCard
    title="Seguimiento de reprobación por unidad"
    description="Porcentajes de las unidades I a VIII. Las unidades con más del 30% se resaltan."
    :aria-busy="isLoading"
  >
    <div class="tracking-body">
      <div class="toolbar">
        <div class="toolbar-meta">
          <UiBadge v-if="tracking" tone="info">{{ tracking.periodLabel }}</UiBadge>
          <UiBadge v-if="isDirty" tone="warning">Cambios sin guardar</UiBadge>
        </div>
        <div class="toolbar-actions">
          <UiButton
            variant="secondary"
            class="btn-sm"
            :disabled="isLoading || isSaving"
            @click="reload"
          >
            Actualizar
          </UiButton>
          <template v-if="!readOnly">
            <UiButton
              variant="secondary"
              class="btn-sm"
              :disabled="isLoading || isSaving || !tracking || rows.length >= 200"
              @click="addRow"
            >
              Agregar materia
            </UiButton>
            <UiButton
              variant="primary"
              class="btn-sm"
              :loading="isSaving"
              :disabled="isLoading || !tracking || !isDirty"
              @click="handleSave"
            >
              Guardar seguimiento
            </UiButton>
          </template>
        </div>
      </div>

      <UiAlert v-if="successMessage" tone="success" title="Guardado" dismissible @dismiss="successMessage = ''">
        <UiText>{{ successMessage }}</UiText>
      </UiAlert>
      <UiAlert v-if="errorMessage" tone="danger" title="Aviso">
        <UiText>{{ errorMessage }}</UiText>
      </UiAlert>
      <UiAlert v-if="isLoading" tone="info" title="Consultando seguimiento..." />
      <UiText v-else-if="tracking && !rows.length">Todavía no hay materias capturadas para este periodo.</UiText>

      <UnitFailureChart v-if="tracking?.rows.length" :rows="tracking.rows" :unit-labels="UNIT_HEADERS" />

      <div v-if="rows.length" class="table-wrap">
        <table class="data-table" aria-label="Seguimiento por unidad">
          <thead>
            <tr>
              <th scope="col" rowspan="2">Materia</th>
              <th scope="col" rowspan="2">Grupo</th>
              <th scope="col" rowspan="2">Docente</th>
              <th colspan="8" class="text-center">Unidades (% de reprobación)</th>
              <th scope="col" rowspan="2" class="col-num-cell">Promedio</th>
              <th v-if="!readOnly" scope="col" rowspan="2">Acciones</th>
            </tr>
            <tr>
              <th v-for="unit in UNIT_HEADERS" :key="unit" scope="col" class="col-num-cell">{{ unit }}</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(row, index) in rows" :key="row.id">
              <td>
                <template v-if="row.persisted">
                  <strong>{{ row.subjectName }}</strong>
                  <div>{{ row.claveMateria }}</div>
                </template>
                <input
                  v-else
                  :value="row.claveMateria"
                  :aria-label="`Clave de materia, fila ${index + 1}`"
                  maxlength="15"
                  class="cell-input min-name"
                  placeholder="Ej. ACF-0901"
                  :disabled="isSaving"
                  @input="updateRowField(row, 'claveMateria', $event)"
                />
              </td>
              <td>
                <span v-if="row.persisted">{{ row.grupo }}</span>
                <input
                  v-else
                  :value="row.grupo"
                  :aria-label="`Grupo, fila ${index + 1}`"
                  maxlength="16"
                  class="cell-input"
                  placeholder="Ej. 1A"
                  :disabled="isSaving"
                  @input="updateRowField(row, 'grupo', $event)"
                />
              </td>
              <td>{{ row.teacherName }}</td>
              <td
                v-for="(unit, unitIndex) in UNIT_HEADERS"
                :key="unit"
                class="col-num-cell"
                :class="{ failing: readOnly && isHighFailure(row.units[unitIndex]) }"
              >
                <span v-if="readOnly">{{ row.units[unitIndex] ? `${row.units[unitIndex]}%` : '—' }}</span>
                <input
                  v-else
                  :value="row.units[unitIndex]"
                  :aria-label="`Unidad ${unit}, fila ${index + 1}`"
                  type="number"
                  min="0"
                  max="100"
                  step="0.01"
                  class="num-input"
                  :class="{ failing: isHighFailure(row.units[unitIndex]) }"
                  :disabled="isSaving"
                  placeholder="—"
                  @input="updateUnit(row, unitIndex, $event)"
                />
              </td>
              <td class="col-num-cell">
                <strong :class="{ 'text-danger': (rowAverage(row) ?? 0) > 30 }">
                  {{ displayAverage(rowAverage(row)) }}
                </strong>
              </td>
              <td v-if="!readOnly">
                <UiButton
                  v-if="!row.persisted"
                  variant="secondary"
                  class="btn-sm"
                  :disabled="isSaving"
                  @click="discardDraftRow(row)"
                >
                  Quitar fila
                </UiButton>
              </td>
            </tr>
          </tbody>
          <tfoot>
            <tr class="totals-row">
              <td colspan="11" class="text-right"><strong>Promedio del periodo</strong></td>
              <td class="col-num-cell">
                <strong :class="{ 'text-danger': (finalAverage ?? 0) > 30 }">{{ displayAverage(finalAverage) }}</strong>
              </td>
              <td v-if="!readOnly" />
            </tr>
          </tfoot>
        </table>
      </div>

      <div v-if="tracking && !readOnly" class="comments-wrap">
        <label :for="commentsId" class="field-label">Comentarios del seguimiento por unidad</label>
        <textarea
          :id="commentsId"
          :value="comments"
          rows="2"
          maxlength="4000"
          class="textarea-input"
          :disabled="isSaving"
          @input="comments = ($event.target as HTMLTextAreaElement).value; isDirty = true"
        />
      </div>
      <div v-else-if="tracking?.teacherComments.length" class="comments-wrap">
        <strong>Comentarios de los docentes</strong>
        <UiText v-for="comment in tracking.teacherComments" :key="comment.docenteClave">
          <strong>{{ comment.teacherName }}</strong> {{ comment.text }}
        </UiText>
      </div>
    </div>
  </UiCard>
</template>

<style scoped>
.tracking-body { display: flex; flex-direction: column; gap: 0.875rem; }
.toolbar { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 0.75rem; }
.toolbar-meta, .toolbar-actions { display: flex; align-items: center; flex-wrap: wrap; gap: 0.5rem; }
.table-wrap { overflow-x: auto; }
.data-table { width: 100%; border-collapse: collapse; font-size: 0.8rem; }
.data-table th, .data-table td { border: 1px solid var(--color-border, #e2e8f0); padding: 0.35rem; vertical-align: middle; }
.data-table th { background-color: var(--color-bg-light, #f8fafc); color: var(--color-primary, #1b396a); white-space: nowrap; }
.totals-row td { background-color: var(--color-bg-light, #f8fafc); }
.text-center { text-align: center; }
.text-right { text-align: right; }
.col-num-cell { min-width: 80px; width: 80px; text-align: center; }
.min-name { min-width: 170px; }
.cell-input, .num-input, .textarea-input { width: 100%; padding: 0.35rem 0.45rem; font-size: 0.8rem; border: 1px solid var(--input-border, #cbd5e1); border-radius: 4px; background-color: var(--input-bg, #ffffff); color: var(--color-text-primary, #0f172a); font-family: inherit; }
.num-input { min-width: 64px; text-align: center; font-weight: 600; font-variant-numeric: tabular-nums; appearance: textfield; -moz-appearance: textfield; }
.num-input::-webkit-inner-spin-button, .num-input::-webkit-outer-spin-button { -webkit-appearance: none; margin: 0; }
.num-input.failing, td.failing { color: var(--color-danger-strong, #dc2626); background-color: var(--color-danger-bg, #fef2f2); border-color: var(--color-danger, #ef4444); }
.text-danger { color: var(--color-danger-strong, #dc2626); }
.comments-wrap { display: flex; flex-direction: column; gap: 0.35rem; }
.field-label { font-size: 0.82rem; font-weight: 600; color: var(--color-text-primary, #0f172a); }
.btn-sm { padding: 0.3rem 0.7rem; font-size: 0.8125rem; width: fit-content; }
</style>
