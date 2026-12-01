<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiMetric,
  UiTable,
  UiText,
} from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import {
  getCurrentAcademicPeriod,
  getMonthName,
  isSecondTerm,
  resolveAcademicPeriodById,
} from '../../../shared/utils/academicPeriod'
import { isDemoSeedEnabled, resetDemoSeed } from '../../../shared/mocks/realisticSeed'
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { metricsApi } from '../api/metricsApi'
import {
  FailureRiskBadge,
  MetricsFiltersBar,
  MetricsReportsCharts,
  ReadinessThresholdBanner,
  UnitFailureTrackingPanel,
} from '../components'
import type {
  CoordinatorWorkbook,
  FailureReportItem,
  FinalReportReadiness,
  MetricsFilters,
  ReportsMetricsAnalytics,
} from '../types/metrics'

const currentUser = ref<UserResponse | null>(null)
const isAdmin = computed(() => currentUser.value?.role === 'Admin')

const isLoading = ref(true)
const errorMessage = ref('')
const successMessage = ref('')

const activePeriod = getCurrentAcademicPeriod()

// Filtros y paginación de reportes de reprobación
const filters = ref<MetricsFilters>({
  periodoId: activePeriod.id,
  entregaNumero: undefined,
  month: undefined,
  riskLevel: undefined,
  search: undefined,
})

const page = ref(1)
const limit = ref(10)
const totalItems = ref(0)
const totalPages = computed(() => Math.max(1, Math.ceil(totalItems.value / limit.value)))

const failureReports = ref<FailureReportItem[]>([])
const reportsAnalytics = ref<ReportsMetricsAnalytics | null>(null)
const readiness = ref<FinalReportReadiness>({
  periodoId: activePeriod.id,
  totalTutors: 0,
  completedDeliveries: 0,
  totalExpectedDeliveries: 0,
  compliancePercentage: 0,
  requiredThresholdPercentage: 90,
  canGenerateFinalReport: false,
})

// Estado del Reporte Semestral Final (Admin)
const finalReportWorkbook = ref<CoordinatorWorkbook | null>(null)
const isFinalizing = ref(false)

// Modal de captura de reprobación (Tutor)
const isCreateFailureOpen = ref(false)
const isCreatingFailure = ref(false)
const failureFormError = ref('')
const newFailure = ref({
  claveMateria: '',
  subjectName: '',
  grupo: '',
  reportingMonth: '3',
  totalStudents: '30',
  failedStudents: '0',
  failedUnits: '',
  preventiveActions: '',
})

const failureColumns: { key: keyof FailureReportItem & string; label: string }[] = [
  { key: 'claveMateria', label: 'Materia / Grupo' },
  { key: 'docenteName', label: 'Docente' },
  { key: 'reportingMonth', label: 'Mes' },
  { key: 'failedStudents', label: 'Reprobados' },
  { key: 'failurePercentage', label: '% Reprobación' },
  { key: 'riskLevel', label: 'Riesgo' },
]

const kpis = computed(() => {
  const list = failureReports.value
  const total = totalItems.value
  const interventionCount = list.filter((r) => r.requiresIntervention).length
  const criticalCount = list.filter((r) => r.riskLevel === 'Critical').length
  const avgFailure =
    list.length > 0
      ? Number((list.reduce((acc, r) => acc + r.failurePercentage, 0) / list.length).toFixed(1))
      : 0
  return { total, interventionCount, criticalCount, avgFailure }
})

const isFinalReportFinalized = computed(
  () => finalReportWorkbook.value?.status === 'Finalized',
)

async function loadFinalReportStatus(): Promise<void> {
  if (!isAdmin.value) return
  try {
    finalReportWorkbook.value = await metricsApi.getCoordinatorWorkbook(
      'ReporteSemestralCoordinador',
      filters.value.periodoId,
    )
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  }
}

async function loadData(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''

  try {
    if (!currentUser.value) {
      currentUser.value = await me()
    }

    const [failuresRes, readinessRes, analyticsRes] = await Promise.all([
      metricsApi.getFailureReports(filters.value, page.value, limit.value),
      metricsApi.getReadiness(filters.value.periodoId),
      metricsApi.getReportsAnalytics({
        periodoId: filters.value.periodoId,
        entregaNumero: filters.value.entregaNumero,
        month: filters.value.month,
      }),
    ])

    failureReports.value = failuresRes.data
    totalItems.value = failuresRes.total
    readiness.value = readinessRes
    reportsAnalytics.value = analyticsRes

    if (isAdmin.value) {
      await loadFinalReportStatus()
    }
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isLoading.value = false
  }
}

const isInitialized = ref(false)

watch(
  filters,
  () => {
    if (!isInitialized.value) return
    page.value = 1
    void loadData()
  },
  { deep: true },
)

function goToPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > totalPages.value || nextPage === page.value) return
  page.value = nextPage
  void loadData()
}

async function handleFinalizeFinalReport(): Promise<void> {
  if (!isAdmin.value || isFinalizing.value) return
  isFinalizing.value = true
  errorMessage.value = ''

  try {
    finalReportWorkbook.value = await metricsApi.finalizeFinalReport(filters.value.periodoId)
    successMessage.value = 'Reporte Semestral Final cerrado oficialmente.'
  } catch (error) {
    errorMessage.value = normalizeApiError(error).message
  } finally {
    isFinalizing.value = false
  }
}

async function handleCreateFailure(): Promise<void> {
  if (isCreatingFailure.value) return

  const total = Number(newFailure.value.totalStudents)
  const failed = Number(newFailure.value.failedStudents)
  const monthNum = Number(newFailure.value.reportingMonth)

  if (!newFailure.value.claveMateria.trim() || !newFailure.value.grupo.trim()) {
    failureFormError.value = 'Captura la clave de materia y el grupo.'
    return
  }
  if (!Number.isInteger(monthNum) || monthNum < 1 || monthNum > 12) {
    failureFormError.value = 'El mes evaluado debe ser un entero entre 1 y 12.'
    return
  }
  if (!Number.isInteger(total) || total < 1 || !Number.isInteger(failed) || failed < 0 || failed > total) {
    failureFormError.value = 'Verifica los conteos: reprobados debe estar entre 0 y el total inscritos.'
    return
  }

  isCreatingFailure.value = true
  failureFormError.value = ''

  try {
    await metricsApi.createFailureReport(
      {
        periodoId: filters.value.periodoId,
        entregaNumero: filters.value.entregaNumero,
        claveMateria: newFailure.value.claveMateria,
        subjectName: newFailure.value.subjectName,
        grupo: newFailure.value.grupo,
        reportingMonth: Number(newFailure.value.reportingMonth) || 3,
        totalStudents: total,
        failedStudents: failed,
        failedUnits: newFailure.value.failedUnits,
        preventiveActions: newFailure.value.preventiveActions,
      },
      currentUser.value
        ? { username: currentUser.value.username, name: currentUser.value.name }
        : undefined,
    )
    isCreateFailureOpen.value = false
    newFailure.value = {
      claveMateria: '',
      subjectName: '',
      grupo: '',
      reportingMonth: isSecondTerm(filters.value.periodoId) ? '9' : '3',
      totalStudents: '30',
      failedStudents: '0',
      failedUnits: '',
      preventiveActions: '',
    }
    successMessage.value = 'Reporte mensual de reprobación registrado correctamente.'
    await loadData()
  } catch (error) {
    failureFormError.value = normalizeApiError(error).message
  } finally {
    isCreatingFailure.value = false
  }
}

const router = useRouter()
const demoSeedActive = computed(() => isDemoSeedEnabled())
const selectedPeriod = computed(() => resolveAcademicPeriodById(filters.value.periodoId))

function handleResetDemoData(): void {
  const confirmed = window.confirm(
    '¿Reiniciar los datos de prueba locales de métricas, cumplimiento y canalizaciones?',
  )
  if (!confirmed) return
  resetDemoSeed()
  successMessage.value = 'Datos de prueba reiniciados correctamente.'
  void loadData()
}

function openMatrizControlView(): void {
  void router.push({
    name: 'metrics-matriz-control',
    params: { periodoId: String(filters.value.periodoId) },
  })
}

function openReporteSemestralView(): void {
  void router.push({
    name: 'metrics-reporte-semestral',
    params: { periodoId: String(filters.value.periodoId) },
  })
}

onMounted(async () => {
  await loadData()
  isInitialized.value = true
})
</script>

<template>
  <UiBasePage
    fluid
    :title="isAdmin ? 'Métricas, Alertas y Reporte Semestral Final' : 'Métricas e Índices de Reprobación'"
    :description="
      isAdmin
        ? `Consolidación global · ${selectedPeriod.semesterParityLabel} · Escolar ${selectedPeriod.label} (Laboral ${selectedPeriod.adminLabel}) y cierre al 90%.`
        : `Índices de reprobación y alertas tempranas · ${selectedPeriod.semesterParityLabel} (${selectedPeriod.label}).`
    "
  >
    <template #actions>
      <div class="header-actions">
        <UiButton
          v-if="isAdmin && demoSeedActive"
          variant="secondary"
          class="btn-sm"
          @click="handleResetDemoData"
        >
          Reiniciar datos de prueba
        </UiButton>
        <UiButton v-if="!isAdmin" variant="primary" @click="isCreateFailureOpen = true">
          + Capturar Reprobación
        </UiButton>
      </div>
    </template>

    <UiAlert
      v-if="successMessage"
      tone="success"
      title="Operación exitosa"
      dismissible
      @dismiss="successMessage = ''"
    >
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>

    <UiAlert v-if="errorMessage" tone="danger" title="Aviso">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>

    <!-- Bloque 1: Umbral del 90% (solo Coordinación) / Alcance de grupo (Tutor) -->
    <div v-if="isAdmin" class="metrics-block">
      <ReadinessThresholdBanner
        :readiness="readiness"
        :is-admin="isAdmin"
        :is-finalizing="isFinalizing"
        :is-already-finalized="isFinalReportFinalized"
        @finalize="handleFinalizeFinalReport"
      />
    </div>
    <div v-else-if="reportsAnalytics?.scope?.mode === 'tutor'" class="metrics-block">
      <UiAlert
        tone="info"
        :title="`Métricas exclusivas de tu grupo tutorado (${reportsAnalytics.scope.tutorClave})`"
      >
        <UiText>
          Solo se muestran los indicadores, gráficas y alertas de
          <strong>{{ reportsAnalytics.scope.careerName || 'tu carrera asignada' }}</strong>
          <template v-if="reportsAnalytics.scope.semesterLabel">
            · {{ reportsAnalytics.scope.semesterLabel }} ({{ reportsAnalytics.scope.groupName }})
          </template>.
          Los concentrados globales y libros institucionales son exclusivos de Coordinación.
        </UiText>
      </UiAlert>
    </div>

    <!-- Bloque 2: Libros de Coordinación (solo Admin) -->
    <div v-if="isAdmin" class="metrics-block">
      <UiCard
        title="Libros Oficiales de Coordinación"
        description="Abre las vistas dedicadas por formato (mapeo exacto de hojas .xlsx, vista previa y exportación)."
      >
        <div class="workbook-switcher">
          <UiButton variant="primary" class="btn-sm" @click="openReporteSemestralView">
            Reporte Semestral del Coordinador (2 hojas) →
          </UiButton>
          <UiButton variant="secondary" class="btn-sm" @click="openMatrizControlView">
            Matriz de Control de Coordinación (4 hojas) →
          </UiButton>
        </div>
      </UiCard>
    </div>

    <!-- Bloque 3: Seguimiento de índices de reprobación por unidad (I a VIII, sin subir archivos) -->
    <div class="metrics-block">
      <UnitFailureTrackingPanel :periodo-id="filters.periodoId" />
    </div>

    <!-- Bloque 4: Filtros de Métricas y Gráficas -->
    <div class="metrics-block">
      <MetricsFiltersBar v-model="filters" :is-admin="isAdmin" />
    </div>

    <!-- Bloque 4B: Gráficas alimentadas por los 4 informes -->
    <div class="metrics-block">
      <MetricsReportsCharts :analytics="reportsAnalytics" :loading="isLoading" />
    </div>

    <!-- Bloque 5: Tarjetas KPI -->
    <div class="metrics-block">
      <div class="kpi-grid">
        <UiCard metric class="kpi-card primary">
          <UiMetric label="Reportes registrados" :value="kpis.total" description="Grupos evaluados en el periodo" />
        </UiCard>
        <UiCard metric class="kpi-card warning">
          <UiMetric label="Intervención urgente (>30%)" :value="kpis.interventionCount" description="Alertas tempranas activas" />
        </UiCard>
        <UiCard metric class="kpi-card danger">
          <UiMetric label="Riesgo crítico (>=45%)" :value="kpis.criticalCount" description="Materias prioritarias" />
        </UiCard>
        <UiCard metric class="kpi-card info">
          <UiMetric label="Promedio reprobación" :value="`${kpis.avgFailure}%`" description="Índice medio de la página actual" />
        </UiCard>
      </div>
    </div>

    <!-- Bloque 5: Tabla Paginada de Reprobación -->
    <div class="metrics-block">
      <UiCard
        title="Alertas de Reprobación por Materia y Grupo"
        description="Seguimiento mensual de índices de reprobación y acciones preventivas"
        :aria-busy="isLoading"
      >
        <UiAlert v-if="isLoading" tone="info" title="Cargando métricas de reprobación..." />
        <UiAlert v-else-if="failureReports.length === 0" tone="info" title="Sin registros">
          <UiText>No hay reportes de reprobación con los filtros seleccionados.</UiText>
        </UiAlert>
        <UiTable
          v-else
          label="Tabla de alertas de reprobación"
          :columns="failureColumns"
          :rows="failureReports"
        >
          <template #cell-claveMateria="{ row }">
            <div class="subject-cell">
              <strong>{{ row.subjectName || row.claveMateria }}</strong>
              <span class="sub-meta">{{ row.claveMateria }} · Grupo {{ row.grupo }}</span>
            </div>
          </template>

          <template #cell-docenteName="{ row }">
            <span>{{ row.docenteName || row.docenteClave }}</span>
          </template>

          <template #cell-reportingMonth="{ row }">
            <span>{{ getMonthName(row.reportingMonth) }}</span>
          </template>

          <template #cell-failedStudents="{ row }">
            <span>{{ row.failedStudents }} / {{ row.totalStudents }}</span>
          </template>

          <template #cell-failurePercentage="{ row }">
            <div class="pct-cell">
              <strong>{{ row.failurePercentage }}%</strong>
              <UiBadge v-if="row.requiresIntervention" tone="danger">Intervención</UiBadge>
            </div>
          </template>

          <template #cell-riskLevel="{ row }">
            <FailureRiskBadge :risk-level="row.riskLevel" />
          </template>
        </UiTable>

        <div v-if="!isLoading && totalItems > 0" class="pagination-bar">
          <span class="pagination-info">
            Página {{ page }} de {{ totalPages }} ({{ totalItems }} registros)
          </span>
          <div class="pagination-actions">
            <UiButton variant="secondary" class="btn-sm" :disabled="page <= 1" @click="goToPage(page - 1)">
              Anterior
            </UiButton>
            <UiButton variant="secondary" class="btn-sm" :disabled="page >= totalPages" @click="goToPage(page + 1)">
              Siguiente
            </UiButton>
          </div>
        </div>
      </UiCard>
    </div>

    <!-- Modal: Captura Mensual de Reprobación (Tutor) -->
    <UiDialog v-model="isCreateFailureOpen" title="Capturar Reporte de Reprobación" class="capture-dialog">
      <form class="dialog-body" @submit.prevent="handleCreateFailure">
        <UiAlert v-if="failureFormError" tone="danger" title="Validación">
          <UiText>{{ failureFormError }}</UiText>
        </UiAlert>

        <div class="form-row">
          <UiField v-model="newFailure.claveMateria" label="Clave de materia *" placeholder="Ej. ACF-0901" required />
          <UiField v-model="newFailure.subjectName" label="Nombre de materia" placeholder="Ej. Cálculo Diferencial" />
        </div>

        <div class="form-row">
          <UiField v-model="newFailure.grupo" label="Grupo *" placeholder="Ej. 1A" required />
          <UiField v-model="newFailure.reportingMonth" label="Mes evaluado (1-12) *" type="number" min="1" max="12" required />
        </div>

        <div class="form-row">
          <UiField v-model="newFailure.totalStudents" label="Total inscritos *" type="number" min="1" required />
          <UiField v-model="newFailure.failedStudents" label="Total reprobados *" type="number" min="0" required />
        </div>

        <UiField v-model="newFailure.failedUnits" label="Unidades reprobadas" placeholder="Ej. I, II, III" />
        <UiField v-model="newFailure.preventiveActions" label="Acciones preventivas" placeholder="Asesorías, canalización a tutorías..." />

        <div class="dialog-actions">
          <UiButton variant="secondary" :disabled="isCreatingFailure" @click="isCreateFailureOpen = false">
            Cancelar
          </UiButton>
          <UiButton variant="primary" type="submit" :loading="isCreatingFailure">
            Guardar reporte
          </UiButton>
        </div>
      </form>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.metrics-block {
  margin-bottom: 1.25rem;
}

.metrics-block:last-child {
  margin-bottom: 0;
}

.header-actions {
  display: flex;
  gap: 0.5rem;
}

.workbook-switcher {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-bottom: 0.75rem;
}

.kpi-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 1.25rem;
}

.kpi-card {
  border-top: 4px solid var(--color-border);
}

.kpi-card.primary { border-top-color: var(--color-primary, #1b396a); }
.kpi-card.warning { border-top-color: var(--color-warning, #f59e0b); }
.kpi-card.danger { border-top-color: var(--color-danger, #ef4444); }
.kpi-card.info { border-top-color: var(--color-info, #3b82f6); }

.subject-cell {
  display: flex;
  flex-direction: column;
}

.sub-meta {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}

.pct-cell {
  display: flex;
  align-items: center;
  gap: 0.4rem;
}

.pagination-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-top: 1rem;
  padding-top: 0.75rem;
  border-top: 1px solid var(--color-border, #e2e8f0);
}

.pagination-info {
  font-size: 0.8125rem;
  color: var(--color-text-secondary, #64748b);
}

.pagination-actions,
.format-switch,
.dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
}

.preview-toolbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
}

.capture-dialog { max-width: 580px; }
.preview-dialog { max-width: 760px; }

.dialog-body {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.form-row {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0.875rem;
}

.capture-dialog :deep(input[type='number']) {
  appearance: textfield;
  -moz-appearance: textfield;
  font-variant-numeric: tabular-nums;
}

.capture-dialog :deep(input[type='number']::-webkit-inner-spin-button),
.capture-dialog :deep(input[type='number']::-webkit-outer-spin-button) {
  -webkit-appearance: none;
  margin: 0;
}

@media (max-width: 640px) {
  .form-row {
    grid-template-columns: 1fr;
  }
}

.preview-frame {
  width: 100%;
  height: 440px;
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 6px;
}

.payload-preview {
  margin: 0;
  padding: 0.75rem;
  max-height: 300px;
  overflow: auto;
  font-size: 0.78rem;
  background-color: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 6px;
}

.btn-sm {
  padding: 0.3rem 0.7rem;
  font-size: 0.8125rem;
}
</style>
