<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { backupsApi, type BackupOverview } from '../api/backupsApi'

const overview = ref<BackupOverview | null>(null)
const isLoading = ref(false)
const isRunningManual = ref(false)
const downloadingFile = ref('')
const errorMessage = ref('')
const successMessage = ref('')

const dateTimeFormatter = new Intl.DateTimeFormat('es-MX', {
  dateStyle: 'medium',
  timeStyle: 'short',
})

function formatDateTime(iso?: string | null): string {
  if (!iso) return '—'
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? iso : dateTimeFormatter.format(d)
}

async function loadOverview(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    overview.value = await backupsApi.getOverview()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isLoading.value = false
  }
}

async function handleRunBackup(): Promise<void> {
  if (isRunningManual.value) return
  if (!window.confirm('¿Deseas generar ahora un respaldo completo y verificado de la base de datos?')) {
    return
  }

  isRunningManual.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const result = await backupsApi.runManualBackup()
    successMessage.value = result.message
    await loadOverview()
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    isRunningManual.value = false
  }
}

async function handleDownload(fileName: string): Promise<void> {
  if (downloadingFile.value) return
  downloadingFile.value = fileName
  errorMessage.value = ''
  try {
    await backupsApi.downloadBackup(fileName)
  } catch (err) {
    errorMessage.value = normalizeApiError(err).message
  } finally {
    downloadingFile.value = ''
  }
}

onMounted(() => {
  void loadOverview()
})
</script>

<template>
  <UiCard>
    <div class="backup-head">
      <div class="backup-head-text">
        <h3 class="backup-title">Respaldos de Base de Datos</h3>
        <p class="backup-subtitle">
          Respaldo automático diario programado a las <strong>11:59 p.m. (23:59)</strong> y generación manual bajo demanda verificada con <code>pg_restore</code>.
        </p>
      </div>
      <div class="backup-head-actions">
        <UiButton
          variant="secondary"
          class="btn-sm"
          :disabled="isLoading || isRunningManual"
          @click="loadOverview"
        >
          Actualizar
        </UiButton>
        <UiButton
          variant="primary"
          class="btn-sm"
          :loading="isRunningManual"
          :disabled="isRunningManual || overview?.isRunning"
          @click="handleRunBackup"
        >
          {{ isRunningManual ? 'Generando respaldo...' : 'Generar respaldo ahora' }}
        </UiButton>
      </div>
    </div>

    <div v-if="overview" class="backup-status-row">
      <UiBadge tone="info">
        Programado: {{ overview.scheduleLabel }} ({{ overview.timeZoneId }})
      </UiBadge>
      <UiBadge tone="info">
        Próxima ejecución: {{ formatDateTime(overview.nextScheduledRunAt) }}
      </UiBadge>
      <UiBadge :tone="overview.lastSuccessfulBackup ? 'success' : 'warning'">
        Último respaldo:
        {{ overview.lastSuccessfulBackup
          ? `${formatDateTime(overview.lastSuccessfulBackup.createdAt)} · ${overview.lastSuccessfulBackup.sizeLabel}`
          : 'Sin respaldos aún' }}
      </UiBadge>
      <UiBadge tone="info">
        Retención: {{ overview.retentionDays }} días
      </UiBadge>
    </div>

    <UiAlert v-if="errorMessage" tone="danger" class="backup-alert" role="alert">
      {{ errorMessage }}
    </UiAlert>
    <UiAlert v-if="successMessage" tone="success" class="backup-alert" role="status">
      {{ successMessage }}
    </UiAlert>

    <div v-if="isLoading && !overview" class="backup-empty">
      <UiText variant="body">Consultando historial de respaldos...</UiText>
    </div>
    <div v-else-if="!overview || overview.backups.length === 0" class="backup-empty">
      <UiText variant="body">
        Aún no hay archivos de respaldo registrados. Puedes generar uno manualmente ahora o esperar la ejecución automática de las 11:59 p.m.
      </UiText>
    </div>
    <div v-else class="backup-table-wrap">
      <table class="backup-table">
        <thead>
          <tr>
            <th class="bk-col-file">Archivo</th>
            <th class="bk-col-date">Fecha y hora</th>
            <th class="bk-col-type">Tipo</th>
            <th class="bk-col-size">Tamaño</th>
            <th class="bk-col-actor">Generado por</th>
            <th class="bk-col-action">Acción</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="item in overview.backups" :key="item.fileName">
            <td><code>{{ item.fileName }}</code></td>
            <td>{{ formatDateTime(item.createdAt) }}</td>
            <td>
              <UiBadge :tone="item.triggerType === 'Automático' ? 'info' : 'success'">
                {{ item.triggerType }}
              </UiBadge>
            </td>
            <td>{{ item.sizeLabel }}</td>
            <td>{{ item.createdBy }}</td>
            <td>
              <div class="backup-row-actions">
                <button
                  type="button"
                  class="backup-link-btn"
                  :disabled="downloadingFile === item.fileName"
                  @click="handleDownload(item.fileName)"
                >
                  {{ downloadingFile === item.fileName ? 'Descargando...' : 'Descargar .dump' }}
                </button>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </UiCard>
</template>

<style scoped>
.backup-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.75rem;
  margin-bottom: 0.85rem;
  width: 100%;
  min-width: 0;
}
.backup-head-text {
  flex: 1 1 260px;
  min-width: 0;
}
.backup-title {
  margin: 0 0 0.3rem;
  font-size: 1.05rem;
}
.backup-subtitle {
  margin: 0;
  font-size: 0.85rem;
  color: var(--color-text-secondary, #64748b);
  overflow-wrap: anywhere;
}
.backup-head-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
  min-width: 0;
  max-width: 100%;
}
.backup-status-row {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-bottom: 0.85rem;
  min-width: 0;
  max-width: 100%;
}
.backup-alert {
  margin-bottom: 0.85rem;
}
.backup-empty {
  padding: 0.75rem 0;
  color: var(--color-text-muted);
}
.backup-table-wrap {
  width: 100%;
  max-width: 100%;
  min-width: 0;
  overflow-x: hidden;
  margin: 0.5rem 0 0;
}
.backup-table {
  width: 100%;
  max-width: 100%;
  table-layout: fixed;
  border-collapse: collapse;
  font-size: 0.85rem;
  white-space: normal;
}
.backup-table th,
.backup-table td {
  text-align: left;
  padding: 0.52rem 0.45rem;
  border-bottom: 1px solid var(--color-border);
  vertical-align: middle;
  white-space: normal;
  overflow-wrap: anywhere;
  min-width: 0;
}
.backup-table th {
  font-weight: 600;
  font-size: 0.81rem;
}
.backup-table code {
  overflow-wrap: anywhere;
  word-break: break-word;
  font-size: 0.8rem;
}
.bk-col-file { width: 28%; }
.bk-col-date { width: 18%; }
.bk-col-type { width: 12%; }
.bk-col-size { width: 10%; }
.bk-col-actor { width: 18%; }
.bk-col-action { width: 14%; }
.backup-row-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
}
.backup-link-btn {
  background: none;
  border: none;
  padding: 0;
  color: var(--color-accent, #1b396a);
  cursor: pointer;
  font-weight: 600;
  font-size: 0.82rem;
}
.backup-link-btn:disabled {
  opacity: 0.6;
  cursor: wait;
}
.btn-sm {
  padding: 0.28rem 0.65rem;
  font-size: 0.8rem;
}
</style>
