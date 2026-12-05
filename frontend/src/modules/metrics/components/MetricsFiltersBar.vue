<script setup lang="ts">
import { computed } from 'vue'
import { reportMonthOptions, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { UiButton, UiCard, UiField } from '../../../shared/components'
import type { MetricsFilters, RiskLevel } from '../types/metrics'

const props = defineProps<{
  modelValue: MetricsFilters
  availablePeriodos: AcademicPeriod[]
  isAdmin: boolean
}>()

const emit = defineEmits<{
  'update:modelValue': [filters: MetricsFilters]
}>()

const periodoOptions = computed(() =>
  props.availablePeriodos.map((p) => ({ value: String(p.id), label: p.label })),
)

const period = computed(() => props.availablePeriodos.find(period => period.id === props.modelValue.periodoId))
const reportingMonths = computed(() => reportMonthOptions(period.value))
const reportOptions = computed(() => [
  { value: '', label: 'Todos los informes' },
  ...reportingMonths.value.slice(0, props.isAdmin ? 5 : 4).map((month, index) => ({
    value: String(index + 1),
    label: index === 4 ? `Informe 5 (Coordinación) · ${month.label}` : `Informe ${index + 1} · ${month.label}`,
  })),
])
const selectedReportMonth = computed(() => monthForReport(props.modelValue.entregaNumero))
const monthOptions = computed(() => selectedReportMonth.value
  ? [selectedReportMonth.value]
  : [{ value: '', label: 'Todos los meses' }, ...reportingMonths.value],
)

function monthForReport(report?: number) {
  return report === undefined ? undefined : reportingMonths.value[report - 1]
}

const riskOptions: { value: RiskLevel | ''; label: string }[] = [
  { value: '', label: 'Todos los riesgos' },
  { value: 'Critical', label: 'Crítico (>= 45%)' },
  { value: 'High', label: 'Alto (30% - 44%)' },
  { value: 'Medium', label: 'Medio (15% - 29%)' },
  { value: 'Low', label: 'Bajo (< 15%)' },
]

const hasActiveFilters = computed(() =>
  Boolean(
    props.modelValue.entregaNumero || props.modelValue.month || props.modelValue.riskLevel || props.modelValue.search?.trim(),
  ),
)

function update(patch: Partial<MetricsFilters>) {
  emit('update:modelValue', { ...props.modelValue, ...patch })
}

function onPeriodoChange(val: string) {
  const periodId = Number(val)
  if (props.availablePeriodos.some(period => period.id === periodId)) {
    update({ periodoId: periodId, entregaNumero: undefined, month: undefined })
  }
}

function onReportChange(val: string) {
  if (!reportOptions.value.some(option => option.value === val)) return

  const report = val ? Number(val) : undefined
  const currentMonth = props.modelValue.month
  const reportMonth = monthForReport(report)
  update({
    entregaNumero: report,
    month: reportMonth && Number(reportMonth.value) !== currentMonth ? undefined : currentMonth,
  })
}

function clearFilters() {
  emit('update:modelValue', {
    periodoId: props.modelValue.periodoId,
    month: undefined,
    riskLevel: undefined,
    search: undefined,
  })
}
</script>

<template>
  <UiCard title="Filtros de Métricas y Reprobación" description="Filtrar por periodo, informe, mes, nivel de riesgo o materia/docente">
    <div class="filters-grid">
      <UiField
        :model-value="String(modelValue.periodoId)"
        label="Periodo escolar"
        as="select"
        :options="periodoOptions"
        :disabled="!availablePeriodos.length"
        @update:model-value="onPeriodoChange"
      />
      <UiField
        :model-value="modelValue.entregaNumero?.toString() ?? ''"
        label="Número de informe"
        as="select"
        :options="reportOptions"
        :disabled="reportOptions.length <= 1"
        @update:model-value="onReportChange"
      />
      <UiField
        :model-value="selectedReportMonth?.value ?? modelValue.month?.toString() ?? ''"
        label="Mes evaluado"
        as="select"
        :options="monthOptions"
        :disabled="!!selectedReportMonth || monthOptions.length <= 1"
        @update:model-value="(val) => update({ month: val ? Number(val) : undefined })"
      />
      <UiField
        :model-value="modelValue.riskLevel ?? ''"
        label="Nivel de riesgo"
        as="select"
        :options="riskOptions"
        @update:model-value="(val) => update({ riskLevel: (val as RiskLevel) || undefined })"
      />
      <UiField
        :model-value="modelValue.search ?? ''"
        label="Buscar materia, grupo o docente"
        placeholder="Ej. Cálculo, ACF-0901, 1A..."
        @update:model-value="(val) => update({ search: val || undefined })"
      />
    </div>

    <div v-if="hasActiveFilters" class="filters-footer">
      <UiButton variant="secondary" class="btn-clear" @click="clearFilters">
        Limpiar filtros
      </UiButton>
    </div>
  </UiCard>
</template>

<style scoped>
.filters-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 1rem;
}

.filters-footer {
  display: flex;
  justify-content: flex-end;
  margin-top: 0.75rem;
}

.btn-clear {
  padding: 0.375rem 0.75rem;
  font-size: 0.8125rem;
}
</style>
