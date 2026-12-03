<script setup lang="ts">
import { computed } from 'vue'
import { reportMonthOptions, type AcademicPeriod } from '../../../shared/api/academicPeriods'
import { UiCard, UiField } from '../../../shared/components'
import type { ComplianceFilters, DeliverableStatus, FormatKey } from '../types/compliance'

const props = withDefaults(
  defineProps<{
    modelValue: ComplianceFilters
    availablePeriodos: AcademicPeriod[]
    showTeacherSearch?: boolean
    showReportFilter?: boolean
  }>(),
  {
    showTeacherSearch: false,
    showReportFilter: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [filters: ComplianceFilters]
}>()

const periodoOptions = computed(() =>
  props.availablePeriodos.map((p) => ({ value: String(p.id), label: p.label })),
)

const monthOptions = computed(() => [
  { value: '', label: 'Todos los meses' },
  ...reportMonthOptions(props.availablePeriodos.find(period => period.id === props.modelValue.periodoId)),
])

const reportOptions = [
  { value: '', label: 'Todos los informes' },
  ...[1, 2, 3, 4].map(number => ({ value: String(number), label: `Informe ${number}` })),
]

const statusOptions = [
  { value: '', label: 'Todos los estados' },
  { value: 'OnTime', label: 'En tiempo' },
  { value: 'Late', label: 'Con retraso' },
  { value: 'Pending', label: 'Pendiente' },
]

const formatOptions: { value: FormatKey | ''; label: string }[] = [
  { value: '', label: 'Todos los formatos' },
  { value: 'PlanTrabajo', label: 'Plan de trabajo del tutor' },
  { value: 'DiagnosticoInicial', label: 'Informe del Diagnóstico' },
  { value: 'Anexo14', label: 'Anexo 14 — Trayectoria Académica' },
  { value: 'Anexo15', label: 'Anexo 15 — Desempeño Académico' },
  { value: 'Anexo19AMensual', label: 'Anexo 19-A — Reporte Mensual' },
  { value: 'SeguimientoMensual', label: 'Seguimiento Mensual (6 hojas)' },
  { value: 'SeguimientoFinal', label: 'Seguimiento Final (4 hojas)' },
]

function onPeriodoChange(val: string) {
  const periodId = Number(val)
  if (!props.availablePeriodos.some(period => period.id === periodId)) return

  emit('update:modelValue', {
    ...props.modelValue,
    periodoId: periodId,
    entregaNumero: undefined,
    month: undefined,
  })
}

function onReportChange(val: string) {
  emit('update:modelValue', {
    ...props.modelValue,
    entregaNumero: val ? Number(val) : undefined,
    month: undefined,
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
  <UiCard title="Filtros de Búsqueda">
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
        v-if="showReportFilter"
        :model-value="modelValue.entregaNumero !== undefined ? String(modelValue.entregaNumero) : ''"
        label="Informe"
        as="select"
        :options="reportOptions"
        @update:model-value="onReportChange"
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
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 1rem;
}
</style>
