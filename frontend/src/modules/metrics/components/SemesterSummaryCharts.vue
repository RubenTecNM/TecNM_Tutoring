<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiBadge, UiCard, UiField, UiText } from '../../../shared/components'
import type { CoordinatorWorkbook } from '../types/metrics'

const props = defineProps<{ workbook: CoordinatorWorkbook }>()
const rates = [
  { value: 'failureRate', label: 'Reprobación' },
  { value: 'lagRate', label: 'Rezago' },
  { value: 'dropoutRate', label: 'Deserción' },
  { value: 'terminalEfficiency', label: 'Eficiencia terminal' },
]
const areas = [
  { key: 'sp', label: 'SP' },
  { key: 'ss', label: 'SS' },
  { key: 'ad', label: 'AD' },
  { key: 'bm', label: 'BM' },
  { key: 'bt', label: 'BT' },
  { key: 'ba', label: 'BA' },
  { key: 'aa', label: 'AA' },
  { key: 'apaa', label: 'APAA' },
  { key: 'asCount', label: 'AS' },
]

const selectedProgram = ref('')
const selectedRate = ref('failureRate')
const number = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 2 })

function isRow(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
}

function text(value: unknown): string {
  return typeof value === 'string' ? value.trim() : ''
}

function readNumber(value: unknown): number | null {
  if (typeof value !== 'number' && (typeof value !== 'string' || !value.trim())) return null
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed >= 0 ? parsed : null
}

const rows = computed(() => {
  const payloadRows = props.workbook.tabs.find(tab => tab.tabKey === 'hoja1')?.tabPayload.rows
  if (!Array.isArray(payloadRows)) return []

  return payloadRows.filter(isRow).flatMap((fields, index) => {
    const program = text(fields.programName)
    return program ? [{ index, program, semester: text(fields.semester), fields }] : []
  })
})

const programs = computed(() => [
  { value: '', label: 'Todos los programas' },
  ...[...new Set(rows.value.map(row => row.program))].sort((a, b) => a.localeCompare(b, 'es-MX'))
    .map(program => ({ value: program, label: program })),
])

watch(programs, options => {
  if (!options.some(option => option.value === selectedProgram.value)) selectedProgram.value = ''
})
watch(() => props.workbook.periodoId, () => { selectedProgram.value = '' })

const selectedRows = computed(() => selectedProgram.value
  ? rows.value.filter(row => row.program === selectedProgram.value)
  : rows.value,
)

const rateLabel = computed(() => rates.find(rate => rate.value === selectedRate.value)?.label)
const rateBars = computed(() => selectedRows.value.map(row => {
  const raw = readNumber(row.fields[selectedRate.value])
  const percentage = raw !== null && raw <= 100 ? raw : null
  return { ...row, percentage }
}))

function sumCounts(key: string): number | null {
  const counts = selectedRows.value.map(row => readNumber(row.fields[key]))
    .filter((value): value is number => value !== null && Number.isSafeInteger(value))
  return counts.length ? counts.reduce((total, value) => total + value, 0) : null
}

const areaBars = computed(() => areas.map(area => ({ ...area, count: sumCounts(area.key) })))
const hasAreaCounts = computed(() => areaBars.value.some(area => area.count !== null))
const largestArea = computed(() => Math.max(1, ...areaBars.value.map(area => area.count ?? 0)))
const referredCount = computed(() => sumCounts('referredCount'))
</script>

<template>
  <UiCard title="Concentrado semestral por programa" description="Datos guardados de la hoja 1 del Reporte Semestral.">
    <div class="semester-summary">
      <div class="summary-status">
        <UiBadge :tone="workbook.status === 'Finalized' ? 'success' : 'info'">
          {{ workbook.status === 'Finalized' ? 'Cerrado oficialmente' : 'Borrador' }}
        </UiBadge>
      </div>

      <UiText v-if="!rows.length">Aún no hay programas guardados en el concentrado de este periodo.</UiText>
      <template v-else>
        <div class="summary-filters">
          <UiField v-model="selectedProgram" as="select" label="Programa educativo" :options="programs" />
          <UiField v-model="selectedRate" as="select" label="Indicador semestral" :options="rates" />
        </div>

        <div class="summary-charts">
          <section class="summary-section">
            <h3>{{ rateLabel }} por programa y semestre</h3>
            <ul class="semester-rates">
              <li v-for="point in rateBars" :key="point.index">
                <div class="bar-label">
                  <span>{{ point.program }}<small v-if="point.semester"> · {{ point.semester }}</small></span>
                  <strong>{{ point.percentage === null ? 'Sin captura' : `${number.format(point.percentage)} %` }}</strong>
                </div>
                <div v-if="point.percentage !== null" class="bar-track" aria-hidden="true">
                  <div
                    class="bar-fill"
                    :class="{ 'above-threshold': selectedRate === 'failureRate' && point.percentage > 30 }"
                    :style="{ width: `${point.percentage}%` }"
                  />
                </div>
              </li>
            </ul>
          </section>

          <section class="summary-section">
            <h3>Canalizaciones por área</h3>
            <UiText>
              Total declarado <strong>{{ referredCount === null ? 'Sin captura' : number.format(referredCount) }}</strong>
            </UiText>
            <UiText v-if="!hasAreaCounts">Aún no hay conteos guardados por área.</UiText>
            <ul v-else class="semester-areas">
              <li v-for="area in areaBars" :key="area.key">
                <div class="bar-label">
                  <span>{{ area.label }}</span>
                  <strong>{{ area.count === null ? 'Sin captura' : number.format(area.count) }}</strong>
                </div>
                <div v-if="area.count !== null" class="bar-track" aria-hidden="true">
                  <div class="bar-fill" :style="{ width: `${area.count * 100 / largestArea}%` }" />
                </div>
              </li>
            </ul>
          </section>
        </div>
      </template>
    </div>
  </UiCard>
</template>

<style scoped>
.semester-summary,
.summary-section {
  display: grid;
  gap: 0.8rem;
}

.summary-status {
  display: flex;
}

.summary-filters,
.summary-charts {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 19rem), 1fr));
  gap: 1rem;
}

.summary-section {
  align-content: start;
  min-width: 0;
  padding: 1rem;
  border: 1px solid var(--color-border);
  border-radius: 10px;
}

.summary-section h3,
.semester-summary p {
  margin: 0;
}

.semester-rates,
.semester-areas {
  display: grid;
  gap: 0.85rem;
  padding: 0;
  margin: 0;
  list-style: none;
}

.bar-label {
  display: flex;
  justify-content: space-between;
  gap: 0.6rem;
  align-items: baseline;
  margin-bottom: 0.25rem;
}

.bar-label strong {
  flex-shrink: 0;
}

.bar-label small {
  color: var(--color-text-secondary);
}

.bar-track {
  height: 0.5rem;
  border-radius: 8px;
  background: var(--color-border);
  overflow: hidden;
}

.bar-fill {
  height: 100%;
  min-width: 2px;
  background: var(--color-primary);
}

.bar-fill.above-threshold {
  background: var(--color-danger);
}
</style>
