<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiBadge, UiButton, UiText, UiToggle } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi, type AssignableFormatKey } from '../api/complianceApi'
import {
  formatDelayDuration,
  type DeliverableTask,
  type DeliveryScheduleDocument,
  type DocenteComplianceSummary,
  type FormatKey,
} from '../types/compliance'

interface CatalogRow {
  rowKey: string
  entregaNumero: number
  reportingMonth: number
  formatKey: FormatKey
  title: string
  optional: boolean
  dueDate: string | null
  graceDeadlineDate: string | null
  tabKey?: string
  task: DeliverableTask | null
  totalDelayDays: number
  graceDelayDays: number
  delayLabel: string | null
  stateLabel: 'Pendiente a asignar' | 'Asignado' | 'Elaborado' | 'Con retraso'
  stateTone: 'info' | 'warning' | 'success' | 'danger'
}

const props = defineProps<{
  summary: DocenteComplianceSummary
  periodoId: number
  periodLabel?: string
  initialReport?: number | null
  canAssign: boolean
  busyPreview: boolean
  busyExport: boolean
}>()

const emit = defineEmits<{
  open: [task: DeliverableTask, tabKey?: string]
  preview: [task: DeliverableTask, tabKey?: string]
  export: [task: DeliverableTask, tabKey?: string]
  changed: []
}>()

const selectedReport = ref<string>(props.initialReport && props.initialReport >= 1 && props.initialReport <= 4 ? String(props.initialReport) : '1')
const tasks = ref<DeliverableTask[]>([])
const scheduleItems = ref<DeliveryScheduleDocument[]>([])
const isInitialLoading = ref(false)
const isBulkAssigning = ref(false)
const loadingRowKey = ref<string | null>(null)
const errorMessage = ref('')
const successMessage = ref('')

const monthFormatter = new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' })
const dateFormatter = new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC' })

function monthLabel(month: number): string {
  const raw = monthFormatter.format(Date.UTC(2000, month - 1, 1))
  return raw.charAt(0).toUpperCase() + raw.slice(1)
}

const shortDayMonthFormatter = new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: '2-digit', timeZone: 'UTC' })

function formatShortDayMonth(iso?: string | null): string {
  if (!iso) return ''
  const parts = iso.split('-').map(Number)
  if (parts.length !== 3 || parts.some(Number.isNaN)) return iso
  return shortDayMonthFormatter.format(Date.UTC(parts[0]!, parts[1]! - 1, parts[2]!))
}

function isProtectedFromUnassign(row: CatalogRow): boolean {
  if (!row.task) return false
  return row.task.status !== 'Pending'
    || Boolean(row.task.hasCapture)
    || Boolean(row.task.verifiedAt)
    || Boolean(row.task.reviewedAt)
    || Boolean(row.task.coordinatorSignedAt)
}

function formatDate(iso?: string | null): string {
  if (!iso) return 'Sin fecha'
  const parts = iso.split('-').map(Number)
  if (parts.length !== 3 || parts.some(Number.isNaN)) return iso
  return dateFormatter.format(Date.UTC(parts[0]!, parts[1]! - 1, parts[2]!))
}

function addDaysIso(iso: string, days: number): string {
  const parts = iso.split('-').map(Number)
  const dt = new Date(Date.UTC(parts[0]!, parts[1]! - 1, parts[2]! + days))
  return dt.toISOString().slice(0, 10)
}

function daysBetweenIso(fromIso: string, toIso: string): number {
  const a = Date.parse(`${fromIso}T00:00:00Z`)
  const b = Date.parse(`${toIso}T00:00:00Z`)
  return Math.floor((b - a) / 86_400_000)
}

const todayIso = computed(() => {
  const now = new Date()
  const y = now.getFullYear()
  const m = String(now.getMonth() + 1).padStart(2, '0')
  const d = String(now.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
})

// Agrupa el catálogo del periodo en formatos únicos por Informe (1 a 4)
const groupedCatalog = computed(() => {
  const byReport = new Map<number, {
    entregaNumero: number
    month: number
    formats: {
      formatKey: FormatKey
      title: string
      optional: boolean
      dueDate: string | null
      tabKey?: string
    }[]
  }>()

  for (const doc of scheduleItems.value) {
    if (doc.entregaNumero < 1 || doc.entregaNumero > 4) continue
    let bucket = byReport.get(doc.entregaNumero)
    if (!bucket) {
      bucket = { entregaNumero: doc.entregaNumero, month: doc.fixedMonth, formats: [] }
      byReport.set(doc.entregaNumero, bucket)
    }
    const existing = bucket.formats.find(f => f.formatKey === doc.formatKey)
    if (!existing) {
      bucket.formats.push({
        formatKey: doc.formatKey,
        title: doc.formatKey === 'SeguimientoMensual'
          ? 'Seguimiento Mensual (Asistencia / Reprobación)'
          : doc.formatKey === 'SeguimientoFinal'
            ? 'Seguimiento Final (4 hojas)'
            : doc.title,
        optional: doc.opcional,
        dueDate: doc.dueDate ?? null,
        tabKey: doc.tabKey ?? undefined,
      })
    } else {
      existing.optional = existing.optional && doc.opcional
      if (doc.dueDate && (!existing.dueDate || doc.dueDate > existing.dueDate)) {
        existing.dueDate = doc.dueDate
      }
    }
  }

  return Array.from(byReport.values()).sort((a, b) => a.entregaNumero - b.entregaNumero)
})

const reportOptions = computed(() => {
  const opts = groupedCatalog.value.map(r => ({
    value: String(r.entregaNumero),
    label: `Informe ${r.entregaNumero} · ${monthLabel(r.month)}`,
  }))
  if (opts.length > 0) {
    opts.push({ value: 'all', label: 'Todos los informes (1 a 4)' })
  }
  return opts
})

const visibleRows = computed<CatalogRow[]>(() => {
  const reportsToShow = selectedReport.value === 'all'
    ? groupedCatalog.value
    : groupedCatalog.value.filter(r => String(r.entregaNumero) === selectedReport.value)

  const rows: CatalogRow[] = []
  for (const rep of reportsToShow) {
    for (const fmt of rep.formats) {
      const matched = tasks.value.find(t =>
        t.formatKey === fmt.formatKey
        && (t.deliveryReport?.number === rep.entregaNumero
          || t.reportingMonth === rep.month
          || fmt.formatKey === 'PlanTrabajo'
          || fmt.formatKey === 'DiagnosticoInicial'
          || fmt.formatKey === 'SeguimientoFinal'),
      ) ?? null

      const dueDate = matched?.dueDate ?? fmt.dueDate
      const graceDate = matched?.graceDeadlineDate ?? (dueDate ? addDaysIso(dueDate, 5) : null)

      let graceDelay = matched?.delayDays ?? 0
      let totalDelay = matched?.totalDelayDays ?? 0
      if (matched && dueDate) {
        if (matched.status === 'Pending') {
          totalDelay = Math.max(0, daysBetweenIso(dueDate, todayIso.value))
          graceDelay = graceDate ? Math.max(0, daysBetweenIso(graceDate, todayIso.value)) : 0
        }
      }

      let stateLabel: CatalogRow['stateLabel'] = 'Pendiente a asignar'
      let stateTone: CatalogRow['stateTone'] = 'info'
      if (matched) {
        if (graceDelay > 0 || matched.status === 'Late') {
          stateLabel = 'Con retraso'
          stateTone = 'danger'
        } else if (matched.status === 'OnTime' || matched.hasCapture) {
          stateLabel = 'Elaborado'
          stateTone = 'success'
        } else {
          stateLabel = 'Asignado'
          stateTone = 'warning'
        }
      }

      rows.push({
        rowKey: `${rep.entregaNumero}:${fmt.formatKey}`,
        entregaNumero: rep.entregaNumero,
        reportingMonth: rep.month,
        formatKey: fmt.formatKey,
        title: fmt.title,
        optional: fmt.optional,
        dueDate,
        graceDeadlineDate: graceDate,
        tabKey: fmt.tabKey,
        task: matched,
        totalDelayDays: totalDelay,
        graceDelayDays: graceDelay,
        delayLabel: graceDelay > 0 ? formatDelayDuration(graceDelay, matched?.delayLabel) : null,
        stateLabel,
        stateTone,
      })
    }
  }
  return rows
})

const unassignedInSelectedReport = computed(() =>
  selectedReport.value === 'all'
    ? 0
    : visibleRows.value.filter(r => !r.task).length,
)

const liveSummary = computed(() => {
  let pendingRequired = 0
  let pendingOptional = 0
  let totalDelayDays = 0
  for (const t of tasks.value) {
    if (t.status === 'Pending') {
      if (t.deliveryReport?.optional || t.formatKey === 'Anexo15') pendingOptional++
      else pendingRequired++
    }
    totalDelayDays += t.delayDays || 0
  }
  return {
    pendingRequired,
    pendingOptional,
    totalDelayDays,
  }
})

async function loadAll(showSpinner: boolean): Promise<void> {
  if (showSpinner) isInitialLoading.value = true
  errorMessage.value = ''
  try {
    const [delivRes, scheduleRes] = await Promise.all([
      complianceApi.getDeliverables(props.summary.docenteClave, props.periodoId, 1, 100),
      complianceApi.getDeliverySchedule(props.periodoId),
    ])
    tasks.value = delivRes.data
    scheduleItems.value = scheduleRes.items
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    if (showSpinner) isInitialLoading.value = false
  }
}

async function handleToggleAssign(row: CatalogRow, nextAssigned: boolean): Promise<void> {
  if (!props.canAssign || loadingRowKey.value || isBulkAssigning.value) return
  if (!nextAssigned && isProtectedFromUnassign(row)) {
    errorMessage.value = `No se puede desasignar "${row.title}" porque ya cuenta con avance, envío o firma registrada.`
    return
  }
  loadingRowKey.value = row.rowKey
  errorMessage.value = ''
  successMessage.value = ''
  try {
    if (nextAssigned) {
      await complianceApi.assignDeliverable(
        row.formatKey as AssignableFormatKey,
        props.summary.docenteClave,
        props.periodoId,
        row.reportingMonth,
      )
      successMessage.value = `${row.title} asignado al tutor.`
    } else if (row.task) {
      await complianceApi.unassignDeliverable(row.task.id)
      successMessage.value = `${row.title} cambiado a pendiente a asignar.`
    }
    await loadAll(false)
    emit('changed')
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    loadingRowKey.value = null
  }
}

async function handleAssignAllReport(): Promise<void> {
  if (!props.canAssign || isBulkAssigning.value || selectedReport.value === 'all') return
  const reportNumber = Number(selectedReport.value)
  if (!reportNumber || reportNumber < 1 || reportNumber > 4) return

  isBulkAssigning.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const res = await complianceApi.assignReportDeliverables(
      props.summary.docenteClave,
      props.periodoId,
      reportNumber,
    )
    successMessage.value = res.assignedCount > 0
      ? `Se asignaron ${res.assignedCount} formato(s) del Informe ${reportNumber}.`
      : `Todos los formatos del Informe ${reportNumber} ya estaban asignados.`
    await loadAll(false)
    emit('changed')
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isBulkAssigning.value = false
  }
}

watch(
  () => [props.summary.docenteClave, props.periodoId] as const,
  () => {
    selectedReport.value = props.initialReport && props.initialReport >= 1 && props.initialReport <= 4
      ? String(props.initialReport)
      : '1'
    void loadAll(true)
  },
  { immediate: true },
)
</script>

<template>
  <div class="td-root">
    <!-- Resumen superior reactivo -->
    <div class="td-summary-bar">
      <div><strong>Clave:</strong> {{ summary.docenteClave }}</div>
      <div v-if="periodLabel"><strong>Periodo:</strong> {{ periodLabel }}</div>
      <div><strong>Pendientes obligatorios:</strong> {{ liveSummary.pendingRequired }}</div>
      <div><strong>Pendientes opcionales:</strong> {{ liveSummary.pendingOptional }}</div>
      <div><strong>Días de retraso acumulados (tras tolerancia):</strong> {{ liveSummary.totalDelayDays }} días</div>
    </div>

    <UiAlert v-if="errorMessage" tone="danger" title="Aviso">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <UiAlert v-if="successMessage" tone="success" title="Actualizado">
      <UiText>{{ successMessage }}</UiText>
    </UiAlert>

    <!-- Selector unificado Informe 1-4 + acción masiva -->
    <div class="td-toolbar">
      <label class="td-select-field">
        <span>Informe / Mes del periodo</span>
        <select v-model="selectedReport" :disabled="isInitialLoading">
          <option v-for="opt in reportOptions" :key="opt.value" :value="opt.value">
            {{ opt.label }}
          </option>
        </select>
      </label>

      <UiButton
        v-if="canAssign && selectedReport !== 'all'"
        variant="primary"
        class="btn-sm"
        :loading="isBulkAssigning"
        :disabled="isBulkAssigning || Boolean(loadingRowKey) || unassignedInSelectedReport === 0"
        @click="handleAssignAllReport"
      >
        {{ unassignedInSelectedReport > 0
          ? `Asignar todos del Informe ${selectedReport} (${unassignedInSelectedReport})`
          : `Informe ${selectedReport} completo` }}
      </UiButton>
    </div>

    <UiAlert v-if="isInitialLoading && visibleRows.length === 0" tone="info" title="Consultando formatos del docente..." />

    <!-- Tabla permanente (nunca desaparece al alternar switches o cambiar informe) -->
    <div v-else class="td-table-wrap">
      <table class="td-table">
        <thead>
          <tr>
            <th class="col-fmt">Formato</th>
            <th class="col-state">Estado</th>
            <th class="col-delay">Plazo / Retraso</th>
            <th class="col-actions">Acciones</th>
            <th v-if="canAssign" class="col-assign">Asignar</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in visibleRows" :key="row.rowKey">
            <td>
              <div class="fmt-cell">
                <strong>{{ row.title }}</strong>
                <div class="fmt-badges">
                  <UiBadge v-if="selectedReport === 'all'" tone="info">Informe {{ row.entregaNumero }}</UiBadge>
                  <UiBadge v-if="row.optional" tone="warning">Opcional</UiBadge>
                </div>
              </div>
            </td>
            <td>
              <div class="state-cell">
                <UiBadge :tone="row.stateTone">{{ row.stateLabel }}</UiBadge>
                <UiBadge v-if="row.task?.coordinatorSignedAt || row.task?.reviewedAt" tone="success">Firmado</UiBadge>
                <UiBadge v-else-if="row.task?.verifiedAt" tone="info">Luz verde</UiBadge>
              </div>
            </td>
            <td>
              <div class="delay-cell">
                <span>
                  <strong>Plazo:</strong>
                  <template v-if="row.dueDate && row.totalDelayDays === 0">
                    Vigente · vence {{ formatShortDayMonth(row.dueDate) }}
                  </template>
                  <template v-else-if="row.dueDate && row.totalDelayDays > 0 && row.graceDelayDays === 0">
                    <span class="text-warning">
                      En tolerancia · quedan {{ Math.max(0, 5 - row.totalDelayDays) }} de 5 días
                    </span>
                  </template>
                  <template v-else>
                    Límite {{ formatDate(row.dueDate) }}
                  </template>
                </span>
                <span>
                  <strong>Retraso con tolerancia (+5d):</strong>
                  <span v-if="row.graceDelayDays > 0" class="text-danger">{{ row.delayLabel }}</span>
                  <span v-else class="text-muted">No aplica (0 días)</span>
                </span>
                <span>
                  <strong>Retraso total (vs límite):</strong>
                  {{ row.totalDelayDays > 0 ? `${row.totalDelayDays} días` : '—' }}
                </span>
              </div>
            </td>
            <td>
              <div class="actions-row">
                <UiButton
                  variant="secondary"
                  class="btn-xs"
                  :disabled="!row.task || busyPreview"
                  @click="row.task && emit('preview', row.task, row.tabKey)"
                >
                  Vista previa
                </UiButton>
                <UiButton
                  variant="secondary"
                  class="btn-xs"
                  :disabled="!row.task"
                  @click="row.task && emit('open', row.task, row.tabKey)"
                >
                  Ver formato
                </UiButton>
                <UiButton
                  variant="secondary"
                  class="btn-xs"
                  :disabled="!row.task || busyExport"
                  @click="row.task && emit('export', row.task, row.tabKey)"
                >
                  Descargar
                </UiButton>
              </div>
            </td>
            <td v-if="canAssign">
              <div class="assign-cell">
                <UiToggle
                  :model-value="Boolean(row.task)"
                  type="switch"
                  :label="loadingRowKey === row.rowKey ? '...' : row.task ? 'Asignado' : 'Sin asignar'"
                  :disabled="loadingRowKey === row.rowKey || isBulkAssigning || isProtectedFromUnassign(row)"
                  @update:model-value="val => handleToggleAssign(row, val)"
                />
                <small v-if="isProtectedFromUnassign(row)" class="protected-hint">
                  Protegido (con avance/firma)
                </small>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
.td-root {
  display: flex;
  flex-direction: column;
  gap: 0.85rem;
  width: 100%;
  min-width: 0;
  overflow-x: hidden;
}
.td-summary-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 0.65rem 1.25rem;
  padding: 0.7rem 0.9rem;
  border-radius: 8px;
  background: var(--color-bg-light, #f8fafc);
  border: 1px solid var(--color-border);
  font-size: 0.85rem;
}
.td-toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  justify-content: space-between;
  gap: 0.75rem;
  width: 100%;
  min-width: 0;
}
.td-select-field {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  flex: 1 1 240px;
  max-width: 360px;
  min-width: 0;
  font-size: 0.84rem;
  font-weight: 600;
}
.td-select-field select {
  width: 100%;
  padding: 0.45rem 0.65rem;
  border-radius: 6px;
  border: 1px solid var(--input-border, var(--color-border));
  background: var(--input-bg, var(--color-surface-white));
  color: var(--color-text-primary);
}
.td-table-wrap {
  width: 100%;
  max-width: 100%;
  min-width: 0;
  overflow-x: hidden;
}
.td-table {
  width: 100%;
  max-width: 100%;
  table-layout: fixed;
  border-collapse: collapse;
  font-size: 0.83rem;
  white-space: normal;
}
.td-table th,
.td-table td {
  text-align: left;
  padding: 0.55rem 0.45rem;
  border-bottom: 1px solid var(--color-border);
  vertical-align: middle;
  white-space: normal;
  overflow-wrap: anywhere;
  min-width: 0;
}
.td-table th {
  font-size: 0.76rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.03em;
  color: var(--color-text-secondary);
  background: var(--color-bg-light);
}
.col-fmt { width: 21%; }
.col-state { width: 13%; }
.col-delay { width: 24%; }
.col-actions { width: 30%; }
.col-assign { width: 12%; }
.fmt-cell,
.state-cell,
.delay-cell {
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
  min-width: 0;
}
.fmt-badges {
  display: flex;
  flex-wrap: wrap;
  gap: 0.3rem;
}
.delay-cell {
  font-size: 0.78rem;
  line-height: 1.3;
}
.text-danger { color: var(--color-danger-strong, #dc2626); font-weight: 600; }
.text-warning { color: var(--color-warning-strong, #d97706); font-weight: 600; }
.text-muted { color: var(--color-text-secondary, #64748b); }
.actions-row {
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
  gap: 0.3rem;
  white-space: nowrap;
}
.btn-xs {
  padding: 0.24rem 0.48rem;
  min-height: 30px;
  font-size: 0.75rem;
  white-space: nowrap;
}
.btn-sm {
  padding: 0.35rem 0.75rem;
  font-size: 0.82rem;
}
.assign-cell {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.2rem;
}
.protected-hint {
  font-size: 0.7rem;
  color: var(--color-text-secondary, #64748b);
  line-height: 1.2;
}
</style>
