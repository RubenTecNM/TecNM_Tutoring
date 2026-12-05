<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import {
  academicMonthLabel,
  academicPeriodErrorMessage,
  getAcademicPeriods,
  selectAcademicPeriod,
  type AcademicPeriod,
} from '../../../shared/api/academicPeriods'
import { useRoute, useRouter } from 'vue-router'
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
import { me } from '../../auth/api/authApi'
import type { UserResponse } from '../../auth/types/auth'
import { metricsApi } from '../api/metricsApi'
import CoordinatorWorkbookPreview from '../components/CoordinatorWorkbookPreview.vue'
import MetricsReportsCharts from '../components/MetricsReportsCharts.vue'
import SemesterSummaryCharts from '../components/SemesterSummaryCharts.vue'
import {
  FailureRiskBadge,
  MetricsFiltersBar,
  ReadinessThresholdBanner,
  UnitFailureTrackingPanel,
} from '../components'
import type {
  CoordinatorSheetKey,
  CoordinatorWorkbook,
  FailureReportItem,
  FailureReportSummary,
  FinalReportReadiness,
  MetricsFilters,
  UnitResultsImportResponse,
} from '../types/metrics'

const currentUser = ref<UserResponse | null>(null)
const isAdmin = computed(() => currentUser.value?.role === 'Admin')

const isLoading = ref(true)
const errorMessage = ref('')
const successMessage = ref('')

// Filtros y paginación de reportes de reprobación
const academicPeriods = ref<AcademicPeriod[]>([])
const filters = ref<MetricsFilters>({
  periodoId: 0,
  month: undefined,
  riskLevel: undefined,
  search: undefined,
})

const page = ref(1)
const limit = ref(10)
const totalItems = ref(0)
const totalPages = computed(() => Math.max(1, Math.ceil(totalItems.value / limit.value)))

const failureReports = ref<FailureReportItem[]>([])
const failureSummary = ref<FailureReportSummary>({ interventionCount: 0, criticalCount: 0, avgFailure: 0 })
let loadSequence = 0
let workbookSequence = 0
const analyticsRefresh = ref(0)
const readiness = ref<FinalReportReadiness | null>(null)
const readinessError = ref('')

// Libros de coordinación (Admin)
const activeWorkbook = ref<CoordinatorWorkbook | null>(null)
const isLoadingWorkbook = ref(false)
const isFinalizing = ref(false)

// Modal de importación de Resultados-por-unidad FINAL.xls (Admin)
const isImportModalOpen = ref(false)

// Modal de captura de reprobación (Tutor)
const isCreateFailureOpen = ref(false)
const isCreatingFailure = ref(false)
const failureFormError = ref('')
const newFailure = ref({
  claveMateria: '',
  grupo: '',
  reportingMonth: '',
  totalStudents: '',
  failedStudents: '0',
  failedUnits: '',
  preventiveActions: '',
})

// Modal de vista previa de libro de coordinación (PDF / XLSX)
const isPreviewOpen = ref(false)
const previewWorkbookTarget = ref<CoordinatorWorkbook | null>(null)
const previewTabKey = ref<CoordinatorSheetKey | undefined>(undefined)

const failureColumns: { key: keyof FailureReportItem & string; label: string }[] = [
  { key: 'claveMateria', label: 'Materia / Grupo' },
  { key: 'docenteName', label: 'Docente' },
  { key: 'reportingMonth', label: 'Mes' },
  { key: 'failedStudents', label: 'Reprobados' },
  { key: 'failurePercentage', label: '% Reprobación' },
  { key: 'riskLevel', label: 'Riesgo' },
]

const kpis = computed(() => ({ total: totalItems.value, ...failureSummary.value }))

const isFinalReportFinalized = computed(
  () =>
    activeWorkbook.value?.formatKey === 'ReporteSemestralCoordinador' &&
    activeWorkbook.value.status === 'Finalized',
)

function defaultReportingMonth(): string {
  const dates = academicPeriods.value.find(period => period.id === filters.value.periodoId)?.reportMonths
  const date = dates?.[0]
  return date ? String(Number(date.slice(5, 7))) : ''
}

async function loadWorkbook(): Promise<void> {
  const { periodoId } = filters.value
  if (!isAdmin.value || !periodoId) return
  const sequence = ++workbookSequence
  isLoadingWorkbook.value = true
  try {
    const workbook = await metricsApi.getCoordinatorWorkbook('ReporteSemestralCoordinador', periodoId)
    if (sequence === workbookSequence && periodoId === filters.value.periodoId) {
      activeWorkbook.value = workbook
    }
  } catch (error) {
    if (sequence === workbookSequence && periodoId === filters.value.periodoId) {
      errorMessage.value = normalizeApiError(error).message
    }
  } finally {
    if (sequence === workbookSequence) isLoadingWorkbook.value = false
  }
}

async function loadData(): Promise<void> {
  if (!filters.value.periodoId) return

  const sequence = ++loadSequence
  const query = { ...filters.value }
  const currentPage = page.value
  isLoading.value = true
  errorMessage.value = ''
  try {
    if (!currentUser.value) currentUser.value = await me()
    readinessError.value = ''
    const [failures, nextReadiness] = await Promise.all([
      metricsApi.getFailureReports(query, currentPage, limit.value),
      metricsApi.getReadiness(query.periodoId).catch((error) => {
        if (sequence === loadSequence) readinessError.value = normalizeApiError(error).message
        return null
      }),
    ])
    if (sequence !== loadSequence) return

    failureReports.value = failures.data
    totalItems.value = failures.total
    failureSummary.value = failures.summary
    readiness.value = nextReadiness
    if (isAdmin.value) await loadWorkbook()
  } catch (error) {
    if (sequence !== loadSequence) return

    failureReports.value = []
    totalItems.value = 0
    failureSummary.value = { interventionCount: 0, criticalCount: 0, avgFailure: 0 }
    errorMessage.value = normalizeApiError(error).message
  } finally {
    if (sequence === loadSequence) isLoading.value = false
  }
}

watch(
  filters,
  () => {
    if (readiness.value?.periodoId !== filters.value.periodoId) readiness.value = null
    if (activeWorkbook.value?.periodoId !== filters.value.periodoId) activeWorkbook.value = null
    page.value = 1
    if (!isCreateFailureOpen.value) newFailure.value.reportingMonth = defaultReportingMonth()
    void loadData()
  },
  { deep: true },
)

function goToPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > totalPages.value || nextPage === page.value) return
  page.value = nextPage
  void loadData()
}

function handleUnitImportSuccess(result: UnitResultsImportResponse): void {
  page.value = 1
  successMessage.value = `Insumo "${result.fileName}" procesado: ${result.importedRows} registros integrados (${result.highRiskSubjects} materias en riesgo alto).`
  void loadData()
}

async function handleFinalizeFinalReport(): Promise<void> {
  const { periodoId } = filters.value
  if (!periodoId || !isAdmin.value || isFinalizing.value) return
  isFinalizing.value = true
  errorMessage.value = ''

  try {
    const finalized = await metricsApi.finalizeFinalReport(periodoId)
    if (periodoId !== filters.value.periodoId) return
    workbookSequence++
    isLoadingWorkbook.value = false
    activeWorkbook.value = finalized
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
    await metricsApi.createFailureReport({
      periodoId: filters.value.periodoId,
      claveMateria: newFailure.value.claveMateria,
      grupo: newFailure.value.grupo,
      reportingMonth: monthNum,
      totalStudents: total,
      failedStudents: failed,
      failedUnits: newFailure.value.failedUnits,
      preventiveActions: newFailure.value.preventiveActions,
    })
    analyticsRefresh.value++
    isCreateFailureOpen.value = false
    newFailure.value = {
      claveMateria: '',
      grupo: '',
      reportingMonth: defaultReportingMonth(),
      totalStudents: '',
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

function handlePreviewWorkbook(workbook: CoordinatorWorkbook, tabKey: CoordinatorSheetKey): void {
  previewWorkbookTarget.value = workbook
  previewTabKey.value = tabKey
  isPreviewOpen.value = true
}

const router = useRouter()
const route = useRoute()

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
  try {
    academicPeriods.value = await getAcademicPeriods()
    const requestedId = Number(route.query.periodoId)
    const existingPeriod = academicPeriods.value.find(period => period.id === requestedId)
    filters.value.periodoId = (existingPeriod ?? selectAcademicPeriod(academicPeriods.value)).id
  } catch (error) {
    errorMessage.value = academicPeriodErrorMessage(error)
    isLoading.value = false
  }
})
</script>

<template>
  <UiBasePage
    fluid
    :title="isAdmin ? 'Métricas, Alertas y Reporte Semestral Final' : 'Métricas e Índices de Reprobación'"
    :description="
      isAdmin
        ? 'Consolidación de coordinación, seguimiento de índices de reprobación por unidad (I–VIII) y cierre al alcanzar el 90% de entregas obligatorias.'
        : 'Captura de índices de reprobación por unidad/materia y seguimiento de alertas tempranas directamente en el sistema.'
    "
  >
    <template #actions>
      <div class="header-actions">
        <UiButton v-if="currentUser && !isAdmin && filters.periodoId" variant="primary" @click="isCreateFailureOpen = true">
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

    <!-- Avance de entregas del periodo -->
    <div class="metrics-block">
      <ReadinessThresholdBanner
        v-if="readiness && readiness.periodoId === filters.periodoId"
        :readiness="readiness"
        :is-admin="isAdmin"
        :is-finalizing="isFinalizing"
        :is-already-finalized="isFinalReportFinalized"
        @finalize="handleFinalizeFinalReport"
      />
      <UiAlert v-else-if="readinessError" tone="warning" title="Avance semestral no disponible">
        <UiText>{{ readinessError }}</UiText>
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
      <UnitFailureTrackingPanel
        v-if="currentUser"
        :periodo-id="filters.periodoId"
        :read-only="isAdmin"
        :teacher-name="currentUser.name"
      />
    </div>

    <!-- Bloque 4: Filtros de Reprobación -->
    <div class="metrics-block">
      <MetricsFiltersBar v-model="filters" :available-periodos="academicPeriods" :is-admin="isAdmin" />
    </div>

    <MetricsReportsCharts
      v-if="currentUser"
      class="metrics-block"
      :filters="filters"
      :refresh-version="analyticsRefresh"
      :period="academicPeriods.find(period => period.id === filters.periodoId)"
      :is-admin="isAdmin"
    />

    <SemesterSummaryCharts
      v-if="isAdmin && activeWorkbook && activeWorkbook.periodoId === filters.periodoId"
      :workbook="activeWorkbook"
      class="metrics-block"
    />

    <!-- Bloque 4: Tarjetas KPI -->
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
          <UiMetric label="Promedio reprobación" :value="`${kpis.avgFailure}%`" description="Promedio de los reportes con los filtros seleccionados" />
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
            <span>{{ academicMonthLabel(row.reportingMonth) }}</span>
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
          <UiField
            v-model="newFailure.claveMateria"
            label="Clave de materia *"
            placeholder="Ej. ACF-0901 o ISC-1001"
            maxlength="15"
            required
          />
        </div>

        <div class="form-row">
          <UiField v-model="newFailure.grupo" label="Grupo *" placeholder="Ej. 1A" maxlength="16" required />
          <UiField v-model="newFailure.reportingMonth" label="Mes evaluado (1-12) *" type="number" min="1" max="12" required />
        </div>

        <div class="form-row">
          <UiField v-model="newFailure.totalStudents" label="Total inscritos *" type="number" min="1" required />
          <UiField v-model="newFailure.failedStudents" label="Total reprobados *" type="number" min="0" required />
        </div>

        <UiField v-model="newFailure.failedUnits" label="Unidades reprobadas" placeholder="Ej. I, II, III" maxlength="64" />
        <UiField v-model="newFailure.preventiveActions" label="Acciones preventivas" placeholder="Asesorías, canalización a tutorías..." maxlength="4000" />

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

    <CoordinatorWorkbookPreview
      v-if="previewWorkbookTarget && previewTabKey"
      v-model="isPreviewOpen"
      :workbook="previewWorkbookTarget"
      :tab-key="previewTabKey"
      :label="previewWorkbookTarget.tabs.find(tab => tab.tabKey === previewTabKey)?.label ?? previewWorkbookTarget.title"
    />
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
.dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
}


.capture-dialog { max-width: 580px; }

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



.btn-sm {
  padding: 0.3rem 0.7rem;
  font-size: 0.8125rem;
}
</style>
