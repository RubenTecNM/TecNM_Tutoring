<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import { UiCard, UiText } from '../../../shared/components'
import { academicMonthLabel } from '../../../shared/api/academicPeriods'
import type { MonthlyAnalyticsPoint } from '../types/metrics'

const props = defineProps<{ points: MonthlyAnalyticsPoint[] }>()
const stripeId = useId()
const focusedMonth = ref<number>()
const numbers = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 1 })
const width = 760
const height = 266
const plot = { left: 44, right: 736, top: 24, bottom: 214 }
const ticks = [0, 25, 50, 75, 100]

function scaleY(percentage: number): number {
  return plot.bottom - Math.min(percentage, 100) * (plot.bottom - plot.top) / 100
}

function percent(value: number | null | undefined): string {
  return value == null ? '—' : `${numbers.format(value)}%`
}

const groups = computed(() => {
  const slot = (plot.right - plot.left) / Math.max(1, props.points.length)
  const barWidth = Math.min(30, slot * 0.3)
  return props.points.map((point, index) => {
    const center = plot.left + slot * (index + 0.5)
    return {
      ...point,
      center,
      slot,
      failureX: center - barWidth / 2 - 3,
      referralX: center + barWidth / 2 + 3,
      barWidth,
    }
  })
})

function trend(series: 'failure' | 'referral'): string {
  let connected = false
  return groups.value.map(group => {
    const percentage = series === 'failure' ? group.failure?.failurePercentage : group.referral?.percentage
    if (percentage == null) {
      connected = false
      return ''
    }
    const x = series === 'failure' ? group.failureX : group.referralX
    const command = connected ? 'L' : 'M'
    connected = true
    return `${command} ${x} ${scaleY(percentage)}`
  }).join(' ')
}

const active = computed(() => groups.value.find(point => point.month === focusedMonth.value)
  ?? groups.value.filter(point => point.failure || point.referral).at(-1)
  ?? groups.value.at(-1))
const gap = computed(() => {
  const failure = active.value?.failure?.failurePercentage
  const referral = active.value?.referral?.percentage
  return failure == null || referral == null ? null : failure - referral
})
</script>

<template>
  <UiCard title="Comparación mensual: Reprobación vs. Canalización (%)">
    <template #header>
      <div class="series-legend" aria-label="Series">
        <span><i class="failure-key" aria-hidden="true" /> Reprobación (%)</span>
        <span><i class="referral-key" aria-hidden="true" /> Canalización (%)</span>
      </div>
    </template>
    <UiText class="chart-description">
      La canalización se expresa en casos por cada 100 inscritos registrados en el mes.
    </UiText>
    <UiText v-if="!groups.length">Sin datos mensuales para la selección actual.</UiText>
    <template v-else>
      <div class="comparison-scroll" tabindex="0" role="region" aria-label="Comparación mensual">
        <svg :viewBox="`0 0 ${width} ${height}`" class="comparison-chart" aria-label="Porcentajes mensuales en una escala común">
          <defs>
            <pattern :id="stripeId" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
              <rect width="6" height="6" class="stripe-base" />
              <path d="M 0 0 V 6" stroke="#fff" stroke-opacity=".55" stroke-width="2" />
            </pattern>
          </defs>
          <g v-for="tick in ticks" :key="tick" aria-hidden="true">
            <line :x1="plot.left" :x2="plot.right" :y1="scaleY(tick)" :y2="scaleY(tick)" class="grid-line" />
            <text :x="plot.left - 8" :y="scaleY(tick) + 4" text-anchor="end" class="axis-label">{{ tick }}%</text>
          </g>
          <line :x1="plot.left" :x2="plot.right" :y1="scaleY(30)" :y2="scaleY(30)" class="threshold-line" />
          <g v-for="point in groups" :key="point.month" class="comparison-month"
            role="button" tabindex="0"
            :aria-label="`${academicMonthLabel(point.month)}. Reprobación: ${point.failure ? percent(point.failure.failurePercentage) : 'sin captura'}. Canalización: ${point.referral?.percentage == null ? 'sin base de inscritos' : percent(point.referral.percentage)}.`"
            @focusin="focusedMonth = point.month" @mouseenter="focusedMonth = point.month" @click="focusedMonth = point.month"
            @keydown.enter.space.prevent="focusedMonth = point.month"
          >
            <rect :x="point.center - point.slot / 2" :y="plot.top" :width="point.slot"
              :height="height - plot.top" fill="transparent" />
            <rect v-if="point.failure" :x="point.failureX - point.barWidth / 2"
              :y="Math.min(plot.bottom - 2, scaleY(point.failure.failurePercentage))"
              :width="point.barWidth" :height="Math.max(2, plot.bottom - scaleY(point.failure.failurePercentage))"
              rx="3" class="failure-bar" />
            <rect v-if="point.referral?.percentage != null" :x="point.referralX - point.barWidth / 2"
              :y="Math.min(plot.bottom - 2, scaleY(point.referral.percentage))"
              :width="point.barWidth" :height="Math.max(2, plot.bottom - scaleY(point.referral.percentage))"
              :fill="`url(#${stripeId})`" rx="3" class="referral-bar" />
            <text :x="point.center" y="238" text-anchor="middle" class="month-label">{{ academicMonthLabel(point.month) }}</text>
            <text v-if="point.reportNumber" :x="point.center" y="253" text-anchor="middle" class="axis-label">
              Reporte {{ point.reportNumber }}
            </text>
          </g>
          <path :d="trend('failure')" class="failure-trend" />
          <path :d="trend('referral')" class="referral-trend" />
          <g v-for="point in groups" :key="`labels-${point.month}`" class="value-labels" aria-hidden="true">
            <text :x="point.failureX" :y="scaleY(point.failure?.failurePercentage ?? 0) - 5"
              text-anchor="middle" class="value-label">{{ percent(point.failure?.failurePercentage) }}</text>
            <text :x="point.referralX" :y="scaleY(point.referral?.percentage ?? 0) - 5"
              text-anchor="middle" class="value-label referral-value">{{ percent(point.referral?.percentage) }}</text>
          </g>
        </svg>
      </div>
      <div v-if="active" class="comparison-detail">
        <span><strong>{{ academicMonthLabel(active.month) }}</strong>
          <template v-if="active.reportNumber"> · {{ active.reportNumber === 5 ? 'Informe final de Coordinación' : `Informe ${active.reportNumber}` }}</template>
        </span>
        <span>
          Reprobación <strong>{{ active.failure ? percent(active.failure.failurePercentage) : 'Sin captura' }}</strong>
          · Canalización <strong>{{ active.referral?.percentage != null ? percent(active.referral.percentage) : 'Sin base de inscritos' }}</strong>
          <template v-if="active.referral"> ({{ numbers.format(active.referral.count) }} casos)</template>
          <template v-if="gap !== null"> · Brecha <strong>{{ numbers.format(gap) }} pts</strong></template>
        </span>
      </div>
    </template>
  </UiCard>
</template>

<style scoped>
.series-legend,
.comparison-detail {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem 0.85rem;
  align-items: center;
}
.series-legend span { display: inline-flex; align-items: center; gap: 0.35rem; font-size: 0.8rem; }
.series-legend i { width: 0.8rem; height: 0.8rem; border-radius: 3px; }
.failure-key { background: var(--color-danger-strong); }
.referral-key {
  background: repeating-linear-gradient(135deg, var(--color-info) 0 3px, #b5d2ff 3px 4px);
  border: 1px solid var(--color-primary);
}
.chart-description { color: var(--color-text-secondary); font-size: 0.82rem; margin: 0 0 0.5rem; }
.comparison-scroll { overflow-x: auto; }
.comparison-chart { display: block; width: 100%; min-width: 38rem; }
.grid-line { stroke: var(--color-border); }
.threshold-line, .failure-trend { stroke: var(--color-danger-strong); stroke-dasharray: 4 3; }
.failure-trend, .referral-trend { fill: none; opacity: .6; stroke-width: 1.4; pointer-events: none; }
.referral-trend { stroke: var(--color-text-secondary); }
.failure-bar { fill: var(--color-danger-strong); }
.stripe-base { fill: var(--color-info); }
.referral-bar { stroke: var(--color-primary); }
.axis-label, .month-label, .value-label { fill: var(--color-text-primary); font-size: 10px; }
.axis-label { fill: var(--color-text-secondary); }
.month-label, .value-label { font-weight: 650; }
.value-labels { pointer-events: none; }
.value-label { paint-order: stroke; stroke: var(--color-surface-white); stroke-width: 3px; stroke-linejoin: round; }
.referral-value { fill: var(--color-text-primary); }
.comparison-month:focus-visible :is(.failure-bar, .referral-bar) { stroke: var(--color-text-primary); stroke-width: 2; }
.comparison-detail {
  justify-content: space-between;
  padding: 0.65rem 0.8rem;
  border-radius: 7px;
  background: var(--color-bg-light);
  font-size: 0.8rem;
}
</style>
