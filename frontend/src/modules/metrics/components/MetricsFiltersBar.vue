<script setup lang="ts">
import { computed } from 'vue'
import { UiButton, UiCard, UiField } from '../../../shared/components'
import {
  getAvailableAcademicPeriods,
  getCurrentAcademicPeriod,
  getEntregaOptionsForPeriodo,
  getMonthOptionsForPeriodo,
  getMonthsForEntrega,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import type { MetricsFilters, RiskLevel } from '../types/metrics'

const props = withDefaults(
  defineProps<{
    modelValue: MetricsFilters
    availablePeriodos?: { id: number; label: string }[]
    isAdmin?: boolean
  }>(),
  {
    availablePeriodos: () => getAvailableAcademicPeriods(),
    isAdmin: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [filters: MetricsFilters]
}>()

const periodoOptions = computed(() =>
  props.availablePeriodos.map((p) => ({ value: String(p.id), label: p.label })),
)

const entregaOptions = computed(() =>
  getEntregaOptionsForPeriodo(props.modelValue.periodoId, {
    includeCoordinatorOnly: props.isAdmin,
  }),
)

const monthOptions = computed(() =>
  getMonthOptionsForPeriodo(props.modelValue.periodoId, props.modelValue.entregaNumero),
)

const riskOptions: { value: RiskLevel | ''; label: string }[] = [
  { value: '', label: 'Todos los riesgos' },
  { value: 'Critical', label: 'Crítico (>= 45%)' },
  { value: 'High', label: 'Alto (30% - 44%)' },
  { value: 'Medium', label: 'Medio (15% - 29%)' },
  { value: 'Low', label: 'Bajo (< 15%)' },
]

const hasActiveFilters = computed(() =>
  Boolean(
    props.modelValue.entregaNumero ||
      props.modelValue.month ||
      props.modelValue.riskLevel ||
      props.modelValue.search?.trim(),
  ),
)

function update(patch: Partial<MetricsFilters>) {
  emit('update:modelValue', { ...props.modelValue, ...patch })
}

function onPeriodoChange(val: string) {
  const newPeriodoId = Number(val) || getCurrentAcademicPeriod().id
  const validMonths = getMonthsForEntrega(newPeriodoId, props.modelValue.entregaNumero)
  const keepMonth =
    props.modelValue.month !== undefined && validMonths.includes(props.modelValue.month)
  update({
    periodoId: newPeriodoId,
    month: keepMonth ? props.modelValue.month : undefined,
  })
}

function onEntregaChange(val: string) {
  const nextEntrega = val ? (Number(val) as EntregaNumero) : undefined
  const validMonths = getMonthsForEntrega(props.modelValue.periodoId, nextEntrega)
  const keepMonth =
    props.modelValue.month !== undefined && validMonths.includes(props.modelValue.month)
  update({
    entregaNumero: nextEntrega,
    month: keepMonth ? props.modelValue.month : undefined,
  })
}

function clearFilters() {
  emit('update:modelValue', {
    periodoId: props.modelValue.periodoId,
    entregaNumero: undefined,
    month: undefined,
    riskLevel: undefined,
    search: undefined,
  })
}
</script>

<template>
  <UiCard
    title="Filtros de Métricas, Gráficas y Reprobación"
    :description="
      isAdmin
        ? 'Filtrar por periodo semestral, informe, mes, nivel de riesgo o materia/docente'
        : 'Filtrar las métricas de tu grupo tutorado por periodo, informe, mes, riesgo o materia'
    "
  >
    <div class="filters-grid">
      <UiField
        :model-value="String(modelValue.periodoId)"
        label="Periodo semestral"
        as="select"
        :options="periodoOptions"
        @update:model-value="onPeriodoChange"
      />
      <UiField
        :model-value="modelValue.entregaNumero !== undefined ? String(modelValue.entregaNumero) : ''"
        label="Entrega / Reporte"
        as="select"
        :options="entregaOptions"
        @update:model-value="onEntregaChange"
      />
      <UiField
        :model-value="modelValue.month !== undefined ? String(modelValue.month) : ''"
        label="Mes evaluado"
        as="select"
        :options="monthOptions"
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
        :label="isAdmin ? 'Buscar materia, grupo o docente' : 'Buscar materia o grupo'"
        :placeholder="isAdmin ? 'Ej. Cálculo, ACF-0901, 1A...' : 'Ej. Cálculo, ACF-0901...'"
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
  grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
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
