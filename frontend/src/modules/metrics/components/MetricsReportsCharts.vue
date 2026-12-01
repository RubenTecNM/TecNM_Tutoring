<script setup lang="ts">
import { computed, ref } from 'vue'
import { UiAlert, UiBadge, UiCard } from '../../../shared/components'
import type { MonthlyComparisonPoint, ReportsMetricsAnalytics } from '../types/metrics'

const props = defineProps<{
  analytics: ReportsMetricsAnalytics | null
  loading?: boolean
}>()

const hoveredFailureMonth = ref<number | null>(null)
const hoveredComparisonMonth = ref<number | null>(null)

const series = computed(() => props.analytics?.monthlySeries ?? [])
const areas = computed(() => props.analytics?.referralAreas ?? [])

// Geometría SVG para gráfica 1 (Reprobación mensual)
const FAIL_W = 560
const FAIL_H = 240
const FAIL_PAD = { top: 24, right: 20, bottom: 44, left: 42 }
const FAIL_INNER_W = FAIL_W - FAIL_PAD.left - FAIL_PAD.right
const FAIL_INNER_H = FAIL_H - FAIL_PAD.top - FAIL_PAD.bottom

// Geometría SVG para gráfica 3 (Comparación mensual Reprobación vs. Canalización)
const COMP_W = 760
const COMP_H = 260
const COMP_PAD = { top: 24, right: 24, bottom: 46, left: 44 }
const COMP_INNER_W = COMP_W - COMP_PAD.left - COMP_PAD.right
const COMP_INNER_H = COMP_H - COMP_PAD.top - COMP_PAD.bottom

const Y_TICKS = [0, 25, 50, 75, 100]

function scaleY(pct: number, innerH: number, top: number): number {
  const clamped = Math.max(0, Math.min(100, pct))
  return top + innerH - (clamped / 100) * innerH
}

function failureBarColor(pct: number): string {
  if (pct >= 45) return 'var(--color-danger-strong, #dc2626)'
  if (pct >= 30) return 'var(--color-warning-strong, #d97706)'
  return 'var(--color-primary, #1b396a)'
}

const failureBars = computed(() => {
  const list = series.value
  if (list.length === 0) return []
  const slotW = FAIL_INNER_W / list.length
  const barW = Math.min(44, Math.max(20, slotW * 0.56))

  return list.map((pt, idx) => {
    const cx = FAIL_PAD.left + slotW * idx + slotW / 2
    const y = scaleY(pt.failurePercentage, FAIL_INNER_H, FAIL_PAD.top)
    const h = FAIL_PAD.top + FAIL_INNER_H - y
    return {
      ...pt,
      x: cx - barW / 2,
      cx,
      y,
      w: barW,
      h: Math.max(2, h),
      color: failureBarColor(pt.failurePercentage),
    }
  })
})

const comparisonGroups = computed(() => {
  const list = series.value
  if (list.length === 0) return []
  const slotW = COMP_INNER_W / list.length
  const barW = Math.min(30, Math.max(14, slotW * 0.28))
  const gap = 6

  return list.map((pt, idx) => {
    const cx = COMP_PAD.left + slotW * idx + slotW / 2
    const failY = scaleY(pt.failurePercentage, COMP_INNER_H, COMP_PAD.top)
    const refY = scaleY(pt.referralPercentage, COMP_INNER_H, COMP_PAD.top)
    const base = COMP_PAD.top + COMP_INNER_H
    return {
      ...pt,
      cx,
      failX: cx - barW - gap / 2,
      failY,
      failH: Math.max(2, base - failY),
      refX: cx + gap / 2,
      refY,
      refH: Math.max(2, base - refY),
      barW,
      delta: Number((pt.failurePercentage - pt.referralPercentage).toFixed(1)),
    }
  })
})

const failureTrendPath = computed(() =>
  comparisonGroups.value
    .map((g, i) => `${i === 0 ? 'M' : 'L'} ${g.failX + g.barW / 2} ${g.failY}`)
    .join(' '),
)

const referralTrendPath = computed(() =>
  comparisonGroups.value
    .map((g, i) => `${i === 0 ? 'M' : 'L'} ${g.refX + g.barW / 2} ${g.refY}`)
    .join(' '),
)

const activeFailurePoint = computed<MonthlyComparisonPoint | null>(() => {
  if (series.value.length === 0) return null
  if (hoveredFailureMonth.value !== null) {
    return series.value.find((s) => s.month === hoveredFailureMonth.value) ?? series.value[0]
  }
  return series.value.reduce((max, curr) =>
    curr.failurePercentage > max.failurePercentage ? curr : max,
  )
})

const activeComparisonPoint = computed<MonthlyComparisonPoint | null>(() => {
  if (series.value.length === 0) return null
  if (hoveredComparisonMonth.value !== null) {
    return series.value.find((s) => s.month === hoveredComparisonMonth.value) ?? series.value[0]
  }
  return series.value[series.value.length - 1]
})

const AREA_COLORS = [
  'var(--color-primary, #1b396a)',
  'var(--color-info, #3b82f6)',
  'var(--color-purple, #8b5cf6)',
  'var(--color-accent, #c5a059)',
  'var(--color-success-strong, #15803d)',
  'var(--color-warning-strong, #d97706)',
  '#0f766e',
  '#4f46e5',
  '#64748b',
]
</script>

<template>
  <section class="charts-section" aria-label="Gráficas de los 4 informes de tutoría">
    <UiCard
      :title="
        analytics?.scope?.mode === 'tutor'
          ? 'Visualización Analítica de tu Grupo Tutorado'
          : 'Visualización Analítica Institucional de los Informes'
      "
      :description="
        analytics
          ? analytics.scope?.mode === 'tutor'
            ? `Indicadores exclusivos de ${analytics.scope.careerName ?? 'tu grupo'} (${analytics.scope.semesterLabel ?? ''} ${analytics.scope.groupName ?? ''}) · ${analytics.periodLabel}.`
            : `Indicadores consolidados globales para ${analytics.periodLabel} · Alimentados por los informes del periodo.`
          : 'Cargando métricas consolidadas...'
      "
      :aria-busy="loading"
    >
      <UiAlert v-if="loading && !analytics" tone="info" title="Generando gráficas desde los 4 informes..." />

      <template v-else-if="analytics">
        <div class="charts-summary-strip">
          <div class="summary-chip">
            <span class="chip-label">Informes integrados</span>
            <strong>{{ analytics.contributingReportsCount }}</strong>
          </div>
          <div class="summary-chip">
            <span class="chip-label">Reprobación media</span>
            <strong :class="{ 'text-alert': analytics.averageFailurePercentage >= 30 }">
              {{ analytics.averageFailurePercentage }}%
            </strong>
          </div>
          <div class="summary-chip">
            <span class="chip-label">Canalización media</span>
            <strong>{{ analytics.averageReferralPercentage }}%</strong>
          </div>
          <div class="summary-chip">
            <span class="chip-label">Canalizaciones registradas</span>
            <strong>{{ analytics.totalReferrals }}</strong>
          </div>
        </div>

        <div class="charts-grid-top">
          <!-- Gráfica 1: Índice de reprobación mensual (%) -->
          <div class="chart-panel">
            <div class="chart-header">
              <div>
                <h3 class="chart-title">1. Índice de reprobación mensual (%)</h3>
                <p class="chart-sub">Evolución mensual (0–100%). Línea punteada indica umbral de alerta (30%).</p>
              </div>
              <UiBadge tone="danger">Umbral 30%</UiBadge>
            </div>

            <div v-if="failureBars.length === 0" class="chart-empty">
              Sin meses disponibles para el filtro actual.
            </div>
            <template v-else>
              <svg
                :viewBox="`0 0 ${FAIL_W} ${FAIL_H}`"
                class="chart-svg"
                role="img"
                aria-label="Gráfica de barras del índice de reprobación mensual en porcentaje"
              >
                <!-- Rejilla horizontal -->
                <g v-for="tick in Y_TICKS" :key="`ft-${tick}`">
                  <line
                    :x1="FAIL_PAD.left"
                    :x2="FAIL_W - FAIL_PAD.right"
                    :y1="scaleY(tick, FAIL_INNER_H, FAIL_PAD.top)"
                    :y2="scaleY(tick, FAIL_INNER_H, FAIL_PAD.top)"
                    class="grid-line"
                  />
                  <text
                    :x="FAIL_PAD.left - 8"
                    :y="scaleY(tick, FAIL_INNER_H, FAIL_PAD.top) + 4"
                    text-anchor="end"
                    class="axis-text"
                  >
                    {{ tick }}%
                  </text>
                </g>

                <!-- Línea de umbral 30% -->
                <line
                  :x1="FAIL_PAD.left"
                  :x2="FAIL_W - FAIL_PAD.right"
                  :y1="scaleY(30, FAIL_INNER_H, FAIL_PAD.top)"
                  :y2="scaleY(30, FAIL_INNER_H, FAIL_PAD.top)"
                  class="threshold-line"
                />

                <!-- Barras mensuales -->
                <g
                  v-for="bar in failureBars"
                  :key="`fb-${bar.month}`"
                  class="bar-group"
                  tabindex="0"
                  :aria-label="`${bar.monthLabel}: ${bar.failurePercentage}% de reprobación`"
                  @mouseenter="hoveredFailureMonth = bar.month"
                  @focus="hoveredFailureMonth = bar.month"
                  @mouseleave="hoveredFailureMonth = null"
                >
                  <rect
                    :x="bar.x"
                    :y="bar.y"
                    :width="bar.w"
                    :height="bar.h"
                    rx="5"
                    :fill="bar.color"
                    :class="{ 'bar-active': hoveredFailureMonth === bar.month }"
                  />
                  <text :x="bar.cx" :y="bar.y - 6" text-anchor="middle" class="value-text">
                    {{ bar.failurePercentage }}%
                  </text>
                  <text
                    :x="bar.cx"
                    :y="FAIL_H - 22"
                    text-anchor="middle"
                    class="axis-month-text"
                  >
                    {{ bar.shortLabel }}
                  </text>
                  <text :x="bar.cx" :y="FAIL_H - 8" text-anchor="middle" class="axis-report-text">
                    R{{ bar.entregaNumero }}
                  </text>
                </g>
              </svg>

              <div v-if="activeFailurePoint" class="chart-readout">
                <span>
                  <strong>{{ activeFailurePoint.monthLabel }}</strong>
                  ({{ activeFailurePoint.reportLabel }})
                </span>
                <span>
                  Reprobación: <strong>{{ activeFailurePoint.failurePercentage }}%</strong>
                  ({{ activeFailurePoint.failedStudents }}/{{ activeFailurePoint.totalStudents }} alumnos)
                </span>
              </div>
            </template>
          </div>

          <!-- Gráfica 2: Índices de canalizaciones por área (%) -->
          <div class="chart-panel">
            <div class="chart-header">
              <div>
                <h3 class="chart-title">2. Índices de canalizaciones por área (%)</h3>
                <p class="chart-sub">Distribución porcentual de estudiantes canalizados por servicio institucional.</p>
              </div>
              <UiBadge tone="info">{{ analytics.totalReferrals }} casos</UiBadge>
            </div>

            <div v-if="analytics.totalReferrals === 0" class="chart-empty">
              Aún no hay canalizaciones registradas en este grupo para el filtro seleccionado.
            </div>
            <div v-else class="area-bars-list" role="list" aria-label="Porcentaje de canalizaciones por área">
              <div
                v-for="(area, idx) in areas"
                :key="area.areaCode"
                role="listitem"
                class="area-bar-row"
              >
                <div class="area-bar-head">
                  <span class="area-code-pill">{{ area.areaCode }}</span>
                  <span class="area-name">{{ area.areaLabel }}</span>
                  <span class="area-values">
                    <strong>{{ area.percentage }}%</strong>
                    <span class="area-count">({{ area.count }})</span>
                  </span>
                </div>
                <div class="area-track" aria-hidden="true">
                  <div
                    class="area-fill"
                    :style="{
                      width: `${Math.max(area.count > 0 ? 3 : 0, Math.min(100, area.percentage))}%`,
                      backgroundColor: AREA_COLORS[idx % AREA_COLORS.length],
                    }"
                  />
                </div>
              </div>
            </div>
          </div>
        </div>

        <!-- Gráfica 3: Comparación mensual Reprobación vs. Canalización -->
        <div class="chart-panel chart-panel-wide">
          <div class="chart-header">
            <div>
              <h3 class="chart-title">3. Comparación mensual: Reprobación vs. Canalización (%)</h3>
              <p class="chart-sub">
                Contraste directo por mes entre el índice de reprobación y la cobertura de canalización reportada en los 4 informes.
              </p>
            </div>
            <div class="chart-legend" aria-label="Leyenda de series">
              <span class="legend-item">
                <span class="legend-swatch swatch-failure" aria-hidden="true" />
                Reprobación (%)
              </span>
              <span class="legend-item">
                <span class="legend-swatch swatch-referral" aria-hidden="true" />
                Canalización (%)
              </span>
            </div>
          </div>

          <div v-if="comparisonGroups.length === 0" class="chart-empty">
            Sin datos mensuales para el criterio seleccionado.
          </div>
          <template v-else>
            <svg
              :viewBox="`0 0 ${COMP_W} ${COMP_H}`"
              class="chart-svg chart-svg-wide"
              role="img"
              aria-label="Gráfica comparativa mensual de índice de reprobación frente a índice de canalización"
            >
              <defs>
                <pattern
                  id="referral-stripe"
                  width="6"
                  height="6"
                  patternUnits="userSpaceOnUse"
                  patternTransform="rotate(45)"
                >
                  <rect width="6" height="6" fill="var(--color-info, #3b82f6)" />
                  <line x1="0" y1="0" x2="0" y2="6" stroke="rgba(255,255,255,0.35)" stroke-width="2" />
                </pattern>
              </defs>

              <!-- Rejilla -->
              <g v-for="tick in Y_TICKS" :key="`ct-${tick}`">
                <line
                  :x1="COMP_PAD.left"
                  :x2="COMP_W - COMP_PAD.right"
                  :y1="scaleY(tick, COMP_INNER_H, COMP_PAD.top)"
                  :y2="scaleY(tick, COMP_INNER_H, COMP_PAD.top)"
                  class="grid-line"
                />
                <text
                  :x="COMP_PAD.left - 8"
                  :y="scaleY(tick, COMP_INNER_H, COMP_PAD.top) + 4"
                  text-anchor="end"
                  class="axis-text"
                >
                  {{ tick }}%
                </text>
              </g>

              <!-- Línea referencia 30% -->
              <line
                :x1="COMP_PAD.left"
                :x2="COMP_W - COMP_PAD.right"
                :y1="scaleY(30, COMP_INNER_H, COMP_PAD.top)"
                :y2="scaleY(30, COMP_INNER_H, COMP_PAD.top)"
                class="threshold-line"
              />

              <!-- Barras agrupadas -->
              <g
                v-for="g in comparisonGroups"
                :key="`cg-${g.month}`"
                class="bar-group"
                tabindex="0"
                :aria-label="`${g.monthLabel}: Reprobación ${g.failurePercentage}%, Canalización ${g.referralPercentage}%`"
                @mouseenter="hoveredComparisonMonth = g.month"
                @focus="hoveredComparisonMonth = g.month"
                @mouseleave="hoveredComparisonMonth = null"
              >
                <rect
                  :x="g.failX"
                  :y="g.failY"
                  :width="g.barW"
                  :height="g.failH"
                  rx="4"
                  fill="var(--color-danger-strong, #dc2626)"
                  :class="{ 'bar-active': hoveredComparisonMonth === g.month }"
                />
                <rect
                  :x="g.refX"
                  :y="g.refY"
                  :width="g.barW"
                  :height="g.refH"
                  rx="4"
                  fill="url(#referral-stripe)"
                  stroke="var(--color-primary, #1b396a)"
                  stroke-width="1"
                  :class="{ 'bar-active': hoveredComparisonMonth === g.month }"
                />
                <text :x="g.failX + g.barW / 2" :y="g.failY - 5" text-anchor="middle" class="value-text">
                  {{ g.failurePercentage }}%
                </text>
                <text :x="g.refX + g.barW / 2" :y="g.refY - 5" text-anchor="middle" class="value-text-ref">
                  {{ g.referralPercentage }}%
                </text>
                <text :x="g.cx" :y="COMP_H - 22" text-anchor="middle" class="axis-month-text">
                  {{ g.monthLabel }}
                </text>
                <text :x="g.cx" :y="COMP_H - 8" text-anchor="middle" class="axis-report-text">
                  Reporte {{ g.entregaNumero }}
                </text>
              </g>

              <!-- Líneas de tendencia sutiles -->
              <path
                v-if="comparisonGroups.length > 1"
                :d="failureTrendPath"
                fill="none"
                stroke="var(--color-danger-strong, #dc2626)"
                stroke-width="1.5"
                stroke-dasharray="3 3"
                opacity="0.55"
              />
              <path
                v-if="comparisonGroups.length > 1"
                :d="referralTrendPath"
                fill="none"
                stroke="var(--color-primary, #1b396a)"
                stroke-width="1.5"
                opacity="0.55"
              />
            </svg>

            <div v-if="activeComparisonPoint" class="chart-readout">
              <span>
                <strong>{{ activeComparisonPoint.monthLabel }}</strong> · {{ activeComparisonPoint.reportLabel }}
              </span>
              <span>
                Reprobación: <strong>{{ activeComparisonPoint.failurePercentage }}%</strong>
                · Canalización: <strong>{{ activeComparisonPoint.referralPercentage }}%</strong>
                · Brecha:
                <strong>
                  {{
                    Number(
                      (
                        activeComparisonPoint.failurePercentage -
                        activeComparisonPoint.referralPercentage
                      ).toFixed(1),
                    )
                  }} pts
                </strong>
              </span>
            </div>
          </template>
        </div>
      </template>
    </UiCard>
  </section>
</template>

<style scoped>
.charts-summary-strip {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
  gap: 0.75rem;
  margin-bottom: 1.25rem;
}

.summary-chip {
  padding: 0.65rem 0.85rem;
  border-radius: 8px;
  border: 1px solid var(--color-border, #e2e8f0);
  background-color: var(--color-bg-light, #f8fafc);
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  font-variant-numeric: tabular-nums;
}

.chip-label {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}

.summary-chip strong {
  font-size: 1.15rem;
  color: var(--color-text-primary, #1e293b);
}

.summary-chip strong.text-alert {
  color: var(--color-danger-strong, #dc2626);
}

.charts-grid-top {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 1.25rem;
  margin-bottom: 1.25rem;
}

.chart-panel {
  padding: 1rem 1.125rem;
  border-radius: 10px;
  border: 1px solid var(--color-border, #e2e8f0);
  background-color: var(--color-surface-white, #ffffff);
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}

.chart-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.chart-title {
  margin: 0;
  font-size: 0.95rem;
  font-weight: 700;
  color: var(--color-text-primary, #1e293b);
}

.chart-sub {
  margin: 0.15rem 0 0;
  font-size: 0.78rem;
  color: var(--color-text-secondary, #64748b);
}

.chart-svg {
  width: 100%;
  height: auto;
  display: block;
  overflow: visible;
}

.grid-line {
  stroke: var(--color-border, #e2e8f0);
  stroke-width: 1;
}

.threshold-line {
  stroke: var(--color-danger-strong, #dc2626);
  stroke-width: 1.4;
  stroke-dasharray: 5 4;
}

.axis-text {
  font-size: 11px;
  fill: var(--color-text-secondary, #64748b);
  font-variant-numeric: tabular-nums;
}

.axis-month-text {
  font-size: 11.5px;
  font-weight: 600;
  fill: var(--color-text-primary, #1e293b);
}

.axis-report-text {
  font-size: 10px;
  fill: var(--color-text-secondary, #64748b);
}

.value-text {
  font-size: 10.5px;
  font-weight: 700;
  fill: var(--color-text-primary, #1e293b);
  font-variant-numeric: tabular-nums;
}

.value-text-ref {
  font-size: 10.5px;
  font-weight: 700;
  fill: var(--color-primary, #1b396a);
  font-variant-numeric: tabular-nums;
}

.bar-group {
  cursor: pointer;
  outline: none;
}

.bar-active {
  filter: brightness(1.08);
  stroke: var(--color-text-primary, #1e293b);
  stroke-width: 1.5;
}

.chart-readout {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
  padding: 0.55rem 0.75rem;
  border-radius: 6px;
  background-color: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border-light, #f1f5f9);
  font-size: 0.8rem;
  color: var(--color-text-primary, #1e293b);
  font-variant-numeric: tabular-nums;
}

.chart-empty {
  padding: 1.25rem;
  text-align: center;
  font-size: 0.84rem;
  color: var(--color-text-secondary, #64748b);
  border: 1px dashed var(--color-border, #e2e8f0);
  border-radius: 8px;
}

.area-bars-list {
  display: flex;
  flex-direction: column;
  gap: 0.55rem;
}

.area-bar-row {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
}

.area-bar-head {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  font-size: 0.8rem;
}

.area-code-pill {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 46px;
  padding: 0.1rem 0.4rem;
  border-radius: 5px;
  background-color: var(--color-primary-subtle, #ebf3ff);
  color: var(--color-primary, #1b396a);
  font-weight: 700;
  font-size: 0.72rem;
}

.area-name {
  flex: 1;
  color: var(--color-text-primary, #1e293b);
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.area-values {
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  color: var(--color-text-primary, #1e293b);
}

.area-count {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
  margin-left: 0.2rem;
}

.area-track {
  width: 100%;
  height: 8px;
  border-radius: 999px;
  background-color: var(--color-gray-200, #e2e8f0);
  overflow: hidden;
}

.area-fill {
  height: 100%;
  border-radius: 999px;
  transition: width 220ms ease;
}

.chart-legend {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.85rem;
  font-size: 0.8rem;
  color: var(--color-text-primary, #1e293b);
}

.legend-item {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  font-weight: 500;
}

.legend-swatch {
  width: 14px;
  height: 14px;
  border-radius: 3px;
  display: inline-block;
}

.swatch-failure {
  background-color: var(--color-danger-strong, #dc2626);
}

.swatch-referral {
  background: repeating-linear-gradient(
    45deg,
    var(--color-info, #3b82f6),
    var(--color-info, #3b82f6) 3px,
    rgba(255, 255, 255, 0.45) 3px,
    rgba(255, 255, 255, 0.45) 5px
  );
  border: 1px solid var(--color-primary, #1b396a);
}

@media (max-width: 960px) {
  .charts-grid-top {
    grid-template-columns: 1fr;
  }
}
</style>
