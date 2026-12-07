<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiField, UiText } from '../../../shared/components'
import type { UnitFailureRow } from '../types/metrics'

const props = defineProps<{
  rows: UnitFailureRow[]
  unitLabels: readonly string[]
}>()

const selection = ref('')
const focusedUnit = ref<number>()
const formatter = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 2 })
const threshold = 30

function groupKey(row: UnitFailureRow): string {
  return JSON.stringify([row.claveMateria, row.grupo])
}

const choices = computed(() => {
  const byGroup = new Map(props.rows.map(row => {
    const subject = row.subjectName === row.claveMateria
      ? row.claveMateria
      : `${row.subjectName} (${row.claveMateria})`
    const value = groupKey(row)
    return [value, { value, label: `${subject} · Grupo ${row.grupo}` }]
  }))
  const groups = [...byGroup.values()].sort((left, right) => left.label.localeCompare(right.label, 'es-MX'))
  return [{ value: '', label: 'Todas las materias y grupos' }, ...groups]
})

watch(choices, options => {
  if (!options.some(option => option.value === selection.value)) selection.value = ''
})
watch(selection, () => { focusedUnit.value = undefined })

const selectedRows = computed(() => selection.value
  ? props.rows.filter(row => groupKey(row) === selection.value)
  : props.rows,
)

const bars = computed(() => props.unitLabels.map((label, unit) => {
  const values = selectedRows.value.map(row => row.units[unit]).filter(
    (value): value is number => typeof value === 'number' && Number.isFinite(value) && value >= 0 && value <= 100,
  )
  const percentage = values.length ? values.reduce((total, value) => total + value, 0) / values.length : null
  return { label, unit, percentage, count: values.length }
}))

const activeBar = computed(() => bars.value.find(bar => bar.unit === focusedUnit.value)
  ?? bars.value.find(bar => bar.count > 0) ?? bars.value[0])

function percentLabel(value: number | null): string {
  return value === null ? 'Sin captura' : `${formatter.format(value)} %`
}

function captureLabel(count: number): string {
  return count === 1 ? '1 captura con datos' : `${count} capturas con datos`
}
</script>

<template>
  <section class="unit-chart" aria-label="Gráfica de reprobación por unidad">
    <div class="chart-header">
      <h3>Gráfica por unidad</h3>
      <UiField v-model="selection" as="select" label="Materia y grupo" :options="choices" />
    </div>
    <UiText variant="caption">Promedio de los porcentajes guardados para cada unidad.</UiText>

    <div class="chart-scroll">
      <div class="chart">
        <div class="axis" aria-hidden="true">
          <span class="axis-top">100 %</span>
          <span class="axis-threshold">30 %</span>
          <span class="axis-bottom">0 %</span>
        </div>

        <div class="bars">
          <button
            v-for="bar in bars"
            :key="bar.unit"
            type="button"
            class="chart-unit"
            :aria-label="`Unidad ${bar.label}. ${percentLabel(bar.percentage)}. ${captureLabel(bar.count)}.`"
            :aria-pressed="activeBar?.unit === bar.unit"
            @focus="focusedUnit = bar.unit"
            @click="focusedUnit = bar.unit"
          >
            <span class="plot" aria-hidden="true">
              <span
                v-if="bar.percentage !== null"
                class="bar"
                :class="{ alert: bar.percentage > threshold }"
                :style="{ height: `${bar.percentage}%` }"
              />
            </span>
            <span class="unit-label">Unidad {{ bar.label }}</span>
            <strong class="unit-value">{{ bar.percentage === null ? '—' : percentLabel(bar.percentage) }}</strong>
          </button>
        </div>
      </div>
    </div>

    <div v-if="activeBar" class="chart-detail" aria-live="polite">
      <strong>Unidad {{ activeBar.label }}</strong>
      <span>{{ percentLabel(activeBar.percentage) }} · {{ captureLabel(activeBar.count) }}</span>
      <strong v-if="activeBar.percentage !== null && activeBar.percentage > threshold" class="chart-alert">
        Reprobación superior al 30 %
      </strong>
    </div>
    <UiText variant="caption">La línea marca el 30 %. — indica una unidad sin captura.</UiText>
  </section>
</template>

<style scoped>
.unit-chart {
  display: grid;
  gap: 0.5rem;
  padding: 1rem;
  border: 1px solid var(--color-border);
  border-radius: 10px;
}

.chart-header {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  justify-content: space-between;
  gap: 0.5rem 1rem;
}

.chart-header h3, .unit-chart p {
  margin: 0;
}

.chart-scroll {
  overflow-x: auto;
  padding: 0.65rem 0.2rem 0.25rem;
}

.chart {
  display: grid;
  grid-template-columns: 3rem minmax(0, 1fr);
  min-width: 30rem;
  --plot-height: 8rem;
}

.axis {
  position: relative;
  height: var(--plot-height);
  color: var(--color-text-secondary);
  font-size: 0.75rem;
}

.axis span {
  position: absolute;
  right: 0.4rem;
  transform: translateY(-50%);
  white-space: nowrap;
}

.axis-top { top: 0; }
.axis-threshold { top: 70%; }
.axis-bottom { top: 100%; }

.bars {
  display: grid;
  grid-template-columns: repeat(8, minmax(0, 1fr));
}

.chart-unit {
  display: grid;
  grid-template-rows: var(--plot-height) auto auto;
  justify-items: center;
  row-gap: 0.3rem;
  padding: 0 0 0.3rem;
  border: 0;
  border-radius: 4px;
  background: transparent;
  color: var(--color-text-primary);
  font: inherit;
  cursor: pointer;
}

.chart-unit[aria-pressed="true"] {
  background: var(--color-primary-tint);
}

.chart-unit:focus-visible {
  outline: 2px solid var(--color-primary);
  outline-offset: -2px;
}

.plot {
  position: relative;
  display: flex;
  width: 100%;
  align-items: flex-end;
  justify-content: center;
  border-block: 1px solid var(--color-border);
}

.plot::after {
  position: absolute;
  inset: 70% 0 auto;
  border-top: 1px dashed var(--color-warning);
  content: '';
}

.bar {
  display: block;
  width: min(48%, 2.8rem);
  min-height: 3px;
  border-radius: 4px 4px 0 0;
  background: var(--color-primary);
}

.bar.alert {
  background: var(--color-danger);
}

.unit-label { font-size: 0.75rem; }
.unit-value { font-size: 0.9rem; }

.chart-alert { color: var(--color-danger); }

.chart-detail {
  display: flex;
  flex-wrap: wrap;
  gap: 0.35rem 0.65rem;
}
</style>
