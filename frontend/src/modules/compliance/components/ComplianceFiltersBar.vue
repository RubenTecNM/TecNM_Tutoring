<script setup lang="ts">
import { computed } from 'vue'
import { UiCard, UiField } from '../../../shared/components'
import {
  getAvailableAcademicPeriods,
  getCurrentAcademicPeriod,
  getEntregaOptionsForPeriodo,
  getMonthOptionsForPeriodo,
  getMonthsForEntrega,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import type { ComplianceFilters, DeliverableStatus, FormatKey } from '../types/compliance'

const props = withDefaults(
  defineProps<{
    modelValue: ComplianceFilters
    availablePeriodos?: { id: number; label: string }[]
    showTeacherSearch?: boolean
  }>(),
  {
    availablePeriodos: () => getAvailableAcademicPeriods(),
    showTeacherSearch: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [filters: ComplianceFilters]
}>()

const periodoOptions = computed(() =>
  props.availablePeriodos.map((p) => ({ value: String(p.id), label: p.label })),
)

const entregaOptions = computed(() =>
  getEntregaOptionsForPeriodo(props.modelValue.periodoId, {
    includeCoordinatorOnly: props.showTeacherSearch,
  }),
)

const monthOptions = computed(() =>
  getMonthOptionsForPeriodo(props.modelValue.periodoId, props.modelValue.entregaNumero),
)

const statusOptions = [
  { value: '', label: 'Todos los estados' },
  { value: 'OnTime', label: 'En tiempo' },
  { value: 'Late', label: 'Con retraso' },
  { value: 'Pending', label: 'Pendiente' },
]

const formatOptions: { value: FormatKey | ''; label: string }[] = [
  { value: '', label: 'Todos los formatos' },
  { value: 'PlanTrabajo', label: 'Plan de Trabajo' },
  { value: 'DiagnosticoInicial', label: 'Informe Diagnóstico' },
  { value: 'Anexo14', label: 'Anexo 14 — Trayectoria Académica' },
  { value: 'Anexo15', label: 'Anexo 15 — Desempeño Académico (Opcional)' },
  { value: 'Anexo19AMensual', label: 'Anexo 19-A — Reporte Mensual' },
  { value: 'SeguimientoMensual', label: 'Seguimiento Mensual (Reprobación / Asistencia)' },
  { value: 'SeguimientoFinal', label: 'Seguimiento Final (4ta entrega)' },
]

function onPeriodoChange(val: string) {
  const newPeriodoId = Number(val) || getCurrentAcademicPeriod().id
  const validMonthsForNewPeriodo = getMonthsForEntrega(newPeriodoId, props.modelValue.entregaNumero)

  const isCurrentMonthValid =
    props.modelValue.month !== undefined && validMonthsForNewPeriodo.includes(props.modelValue.month)

  emit('update:modelValue', {
    ...props.modelValue,
    periodoId: newPeriodoId,
    month: isCurrentMonthValid ? props.modelValue.month : undefined,
  })
}

function onEntregaChange(val: string) {
  const nextEntrega = val ? (Number(val) as EntregaNumero) : undefined
  const validMonths = getMonthsForEntrega(props.modelValue.periodoId, nextEntrega)
  const isCurrentMonthValid =
    props.modelValue.month !== undefined && validMonths.includes(props.modelValue.month)

  emit('update:modelValue', {
    ...props.modelValue,
    entregaNumero: nextEntrega,
    month: isCurrentMonthValid ? props.modelValue.month : undefined,
  })
}

function onMonthChange(val: string) {
  emit('update:modelValue', {
    ...props.modelValue,
    month: val ? Number(val) : undefined,
  })
}

function onStatusChange(val: string) {
  emit('update:modelValue', {
    ...props.modelValue,
    status: (val as DeliverableStatus) || undefined,
  })
}

function onFormatKeyChange(val: string) {
  emit('update:modelValue', {
    ...props.modelValue,
    formatKey: (val as FormatKey) || undefined,
  })
}

function onSearchChange(val: string) {
  emit('update:modelValue', {
    ...props.modelValue,
    search: val || undefined,
  })
}
</script>

<template>
  <UiCard title="Filtros de Búsqueda" description="Filtrar por periodo semestral, entrega bimestral, mes, formato o estado">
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
        label="Mes de evaluación"
        as="select"
        :options="monthOptions"
        @update:model-value="onMonthChange"
      />

      <UiField
        :model-value="modelValue.status ?? ''"
        label="Estado de entrega"
        as="select"
        :options="statusOptions"
        @update:model-value="onStatusChange"
      />

      <UiField
        :model-value="modelValue.formatKey ?? ''"
        label="Formato / anexo"
        as="select"
        :options="formatOptions"
        @update:model-value="onFormatKeyChange"
      />

      <UiField
        v-if="showTeacherSearch"
        :model-value="modelValue.search ?? ''"
        label="Buscar docente"
        placeholder="Clave o nombre del docente..."
        @update:model-value="onSearchChange"
      />
    </div>
  </UiCard>
</template>

<style scoped>
.filters-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 1rem;
}
</style>
