<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { academicMonthLabel, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { UiAlert, UiBadge, UiCard, UiText } from '../../../shared/components'
import { metricsApi } from '../api/metricsApi'
import MonthlyComparisonChart from './MonthlyComparisonChart.vue'
import type { FailureChartSource, MetricsFilters, MonthlyAnalyticsPoint, ReportsAnalytics } from '../types/metrics'

const props = defineProps<{ filters: MetricsFilters; refreshVersion: number; period?: AcademicPeriod; isAdmin: boolean }>()
const analytics = ref<ReportsAnalytics>()
const isLoading = ref(true)
const errorMessage = ref('')
const focusedMonth = ref<number>()

const sourceLabels: Record<FailureChartSource, string> = {
  Metrics: 'Métricas',
  MonthlyFollowUp: 'Seguimiento Mensual',
  FinalFollowUp: 'Seguimiento Final',
}
const areaColors: Record<string, string> = {
  SP: 'var(--color-purple, #8b5cf6)',
  SS: 'var(--color-warning-strong, #d97706)',
  AA: 'var(--color-info, #3b82f6)',
  APAA: 'var(--color-success-strong, #15803d)',
  AS: 'var(--color-primary, #1b396a)',
  AD: 'var(--color-accent, #c5a059)',
  BM: '#0f766e',
  BT: '#4f46e5',
  BA: '#64748b',
}

const threshold = 30
const chartWidth = 560
const chartHeight = 242
const plot = { top: 25, right: 18, bottom: 196, left: 46 }
const ticks = [0, 25, 50, 75, 100]
const numbers = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 1 })

function scaleY(pct: number): number {
  return plot.bottom - (pct / 100) * (plot.bottom - plot.top)
}

const months = computed<MonthlyAnalyticsPoint[]>(() => {
  if (!analytics.value) return []

  const failures = new Map(analytics.value.monthlySeries.map(item => [item.month, item]))
  const referrals = new Map(analytics.value.monthlyReferrals.map(item => [item.month, item]))
  const recorded = [...new Set([...failures.keys(), ...referrals.keys()])].sort((a, b) => a - b)
  const schedule = props.period?.reportMonths.map(date => Number(date.slice(5, 7))) ?? []
  const requested = props.filters.month ?? (props.filters.entregaNumero ? schedule[props.filters.entregaNumero - 1] : undefined)
  const first = recorded[0]
  const last = recorded.at(-1)
  const historical = !schedule.length && first !== undefined && last !== undefined
    ? Array.from({ length: last - first + 1 }, (_, index) => first + index)
    : recorded
  const visible = requested
    ? [requested]
    : [...new Set([...schedule.slice(0, props.isAdmin ? 5 : 4), ...historical])]

  return visible.map(month => ({
    month,
    reportNumber: schedule.includes(month) ? schedule.indexOf(month) + 1 : undefined,
    failure: failures.get(month),
    referral: referrals.get(month),
  }))
})

function mean(values: number[]): string {
  return values.length ? `${numbers.format(values.reduce((sum, value) => sum + value, 0) / values.length)}%` : '—'
}

const integratedReports = computed(() =>
  months.value.filter(point => point.reportNumber && (point.failure || point.referral?.count)).length,
)
const meanFailure = computed(() => mean(months.value.flatMap(point => point.failure ? [point.failure.failurePercentage] : [])))
const meanReferral = computed(() => mean(months.value.flatMap(point => point.referral?.percentage == null ? [] : [point.referral.percentage])))

const failureBars = computed(() => {
  const series = months.value
  const slot = (chartWidth - plot.left - plot.right) / Math.max(series.length, 1)
  const width = Math.min(44, slot * 0.56)
  return series.map((point, index) => {
    const center = plot.left + slot * (index + 0.5)
    const height = Math.max(2, plot.bottom - scaleY(point.failure?.failurePercentage ?? 0))
    return { ...point, center, width, height, x: center - width / 2, y: plot.bottom - height }
  })
})

const selectedFailure = computed(() =>
  failureBars.value.find(point => point.month === focusedMonth.value)
  ?? failureBars.value.reduce<(typeof failureBars.value)[number] | undefined>((highest, point) =>
    point.failure && (!highest?.failure || point.failure.failurePercentage > highest.failure.failurePercentage)
      ? point : highest, undefined),
)

watch(
  () => [
    props.filters.periodoId, props.filters.entregaNumero, props.filters.month,
    props.filters.riskLevel, props.filters.search, props.refreshVersion,
  ],
  async (_, __, onCleanup) => {
    const request = new AbortController()
    onCleanup(() => request.abort())
    isLoading.value = true
    errorMessage.value = ''
    analytics.value = undefined
    focusedMonth.value = undefined
    try {
      const result = await metricsApi.getReportsAnalytics({ ...props.filters }, request.signal)
      if (!request.signal.aborted) analytics.value = result
    } catch (error) {
      if (!request.signal.aborted) errorMessage.value = normalizeApiError(error).message
    } finally {
      if (!request.signal.aborted) isLoading.value = false
    }
  },
  { immediate: true },
)
</script>

<template>
  <section aria-label="Gráficas de Métricas" :aria-busy="isLoading">
    <UiAlert v-if="isLoading" title="Cargando gráficas…" tone="info" />
    <UiAlert v-else-if="errorMessage" title="Gráficas no disponibles" tone="danger">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <UiCard v-else-if="analytics"
      :title="isAdmin ? 'Visualización Analítica Institucional de los Informes' : 'Visualización Analítica de Tutoría'"
      :description="period?.label">
      <dl class="charts-summary">
        <div><dt>Informes integrados</dt><dd>{{ integratedReports }}</dd></div>
        <div><dt>Reprobación media</dt><dd>{{ meanFailure }}</dd></div>
        <div><dt>Canalización media</dt><dd>{{ meanReferral }}</dd></div>
        <div><dt>Canalizaciones registradas</dt><dd>{{ numbers.format(analytics.totalReferrals) }}</dd></div>
      </dl>
      <div class="metrics-charts">
        <UiCard title="Índice de reprobación mensual (%)">
          <template #header><UiBadge tone="danger">Umbral 30%</UiBadge></template>
          <UiText v-if="!failureBars.length" class="chart-empty">
            No hay reportes de reprobación para los filtros seleccionados.
          </UiText>
          <template v-else>
            <div class="failure-chart-scroll">
              <svg :viewBox="`0 0 ${chartWidth} ${chartHeight}`" class="failure-chart" aria-label="Reprobación mensual en porcentaje">
                <g v-for="tick in ticks" :key="tick" aria-hidden="true">
                  <line :x1="plot.left" :x2="chartWidth - plot.right" :y1="scaleY(tick)" :y2="scaleY(tick)" class="grid-line" />
                  <text :x="plot.left - 8" :y="scaleY(tick) + 4" text-anchor="end" class="axis-text">{{ tick }}%</text>
                </g>
                <g
                  v-for="bar in failureBars"
                  :key="bar.month"
                  class="failure-point"
                  tabindex="0"
                  :aria-label="`${academicMonthLabel(bar.month)}: ${bar.failure ? `${numbers.format(bar.failure.failurePercentage)}% de reprobación` : 'sin captura de reprobación'}`"
                  @mouseenter="focusedMonth = bar.month"
                  @mouseleave="focusedMonth = undefined"
                  @focus="focusedMonth = bar.month"
                  @blur="focusedMonth = undefined"
                >
                  <rect
                    v-if="bar.failure"
                    :x="bar.x" :y="bar.y" :width="bar.width" :height="bar.height" rx="4"
                    :class="{ critical: bar.failure.failurePercentage >= 45,
                      'above-threshold': bar.failure.failurePercentage >= threshold && bar.failure.failurePercentage < 45 }"
                  />
                  <text :x="bar.center" :y="bar.y - 6" text-anchor="middle" class="bar-label">
                    {{ bar.failure ? `${numbers.format(bar.failure.failurePercentage)}%` : '—' }}
                  </text>
                  <text :x="bar.center" :y="chartHeight - 25" text-anchor="middle" class="axis-text">
                    {{ academicMonthLabel(bar.month).slice(0, 3) }}
                  </text>
                  <text v-if="bar.reportNumber" :x="bar.center" :y="chartHeight - 9" text-anchor="middle" class="axis-text">
                    R{{ bar.reportNumber }}
                  </text>
                </g>
                <line :x1="plot.left" :x2="chartWidth - plot.right" :y1="scaleY(threshold)" :y2="scaleY(threshold)" class="threshold-line" />
              </svg>
            </div>
            <div v-if="selectedFailure" class="chart-readout">
              <strong>{{ academicMonthLabel(selectedFailure.month) }}</strong>
              <template v-if="selectedFailure.failure">
                <span>Reprobación <strong>{{ numbers.format(selectedFailure.failure.failurePercentage) }}%</strong>
                  ({{ numbers.format(selectedFailure.failure.failedStudents) }}/{{ numbers.format(selectedFailure.failure.totalStudents) }} inscritos)</span>
                <span>{{ selectedFailure.failure.sources.map(source => sourceLabels[source]).join(' · ') }}</span>
              </template>
              <span v-else>Sin captura de reprobación</span>
            </div>
          </template>
        </UiCard>

        <UiCard title="Canalizaciones por área (%)">
          <template #header><UiBadge tone="info">{{ numbers.format(analytics.totalReferrals) }} casos</UiBadge></template>
          <UiText v-if="!analytics.referralAreas.length" class="chart-empty">
            No hay canalizaciones registradas para esta selección.
          </UiText>
          <ul v-else class="referral-areas">
            <li v-for="area in analytics.referralAreas" :key="area.areaCode">
              <div class="area-label">
                <span class="area-name">
                  <span class="area-code-pill">{{ area.areaCode }}</span>
                  {{ area.areaLabel }}
                </span>
                <span><strong>{{ numbers.format(area.percentage) }}%</strong> ({{ numbers.format(area.count) }})</span>
              </div>
              <div class="area-track" aria-hidden="true">
                <div
                  class="area-fill"
                  :style="{
                    width: `${Math.max(area.count > 0 ? 3 : 0, Math.min(100, area.percentage))}%`,
                    backgroundColor: areaColors[area.areaCode] ?? 'var(--color-primary)',
                  }"
                />
              </div>
            </li>
          </ul>
        </UiCard>

        <MonthlyComparisonChart
          class="monthly-comparison"
          :points="months"
        />
      </div>
    </UiCard>
  </section>
</template>

<style scoped>
.metrics-charts {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 1rem;
}

.charts-summary {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 10rem), 1fr));
  gap: 0.75rem;
  margin: 0 0 1rem;
}

.charts-summary div {
  padding: 0.65rem 0.8rem;
  background: var(--color-bg-light);
  border: 1px solid var(--color-border);
  border-radius: 7px;
}

.charts-summary dt { color: var(--color-text-secondary); font-size: 0.8rem; }
.charts-summary dd { margin: 0.25rem 0 0; font-weight: 700; }

@media (max-width: 850px) {
  .metrics-charts {
    grid-template-columns: minmax(0, 1fr);
  }
}

.monthly-comparison {
  grid-column: 1 / -1;
}

.chart-empty,
.failure-chart-scroll,
.referral-areas {
  margin-top: 0.9rem;
}

.failure-chart-scroll {
  overflow-x: auto;
}

.failure-chart {
  display: block;
  width: 100%;
  min-width: 26rem;
}

.grid-line {
  stroke: var(--color-border);
}

.axis-text,
.bar-label {
  fill: var(--color-text-primary);
  font-size: 11px;
}

.bar-label {
  font-weight: 600;
}

.failure-point rect {
  fill: var(--color-primary);
}

.failure-point rect.above-threshold {
  fill: var(--color-warning-strong);
}

.failure-point rect.critical {
  fill: var(--color-danger-strong);
}

.failure-point:focus-visible rect {
  stroke: var(--color-text-primary);
  stroke-width: 2;
}

.threshold-line {
  stroke: var(--color-danger-strong);
  stroke-dasharray: 5 4;
  pointer-events: none;
}

.chart-readout,
.area-label {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  gap: 0.5rem;
  align-items: center;
}

.chart-readout {
  padding: 0.65rem 0.8rem;
  border-radius: 7px;
  background: var(--color-bg-light);
  font-size: 0.8rem;
}

.referral-areas {
  display: grid;
  list-style: none;
  padding: 0;
  gap: 0.85rem;
}

.area-track {
  height: 0.45rem;
  overflow: hidden;
  margin-top: 0.4rem;
  border-radius: 999px;
  background: var(--color-border);
}

.area-name {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.85rem;
}

.area-code-pill {
  display: inline-flex;
  justify-content: center;
  min-width: 46px;
  padding: 0.1rem 0.4rem;
  border-radius: 999px;
  background: var(--color-primary-subtle, #ebf3ff);
  color: var(--color-primary, #1b396a);
  font-size: 0.72rem;
  font-weight: 700;
}

.area-fill {
  height: 100%;
  border-radius: inherit;
  background: var(--color-primary);
}
</style>
