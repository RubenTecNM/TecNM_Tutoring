<script setup lang="ts">
import { ref, watch } from 'vue'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { UiAlert, UiButton, UiDialog, UiText } from '../../../shared/components'
import WorkbookPreviewPane from '../../../shared/components/WorkbookPreviewPane.vue'
import { metricsApi } from '../api/metricsApi'
import type { CoordinatorSheetKey, CoordinatorWorkbook } from '../types/metrics'

const props = defineProps<{
  workbook: CoordinatorWorkbook
  tabKey: CoordinatorSheetKey
  label: string
  hasUnsavedChanges?: boolean
}>()
const open = defineModel<boolean>({ required: true })
const isExporting = ref(false)
const exportError = ref('')

watch(open, () => { exportError.value = '' })

async function exportSheet(): Promise<void> {
  if (isExporting.value) return
  isExporting.value = true
  exportError.value = ''
  try {
    await metricsApi.exportWorkbook(props.workbook.id, props.tabKey)
  } catch (error) {
    exportError.value = normalizeApiError(error).message
  } finally {
    isExporting.value = false
  }
}
</script>

<template>
  <UiDialog v-model="open" :title="`Vista previa: ${label}`" class="coordinator-preview">
    <UiAlert v-if="hasUnsavedChanges" tone="warning" title="Cambios sin guardar">
      <UiText>La vista y la descarga muestran la última versión guardada.</UiText>
    </UiAlert>
    <UiAlert v-if="exportError" tone="danger" title="No se pudo descargar">
      <UiText>{{ exportError }}</UiText>
    </UiAlert>
    <WorkbookPreviewPane
      :source-key="`${workbook.id}/${tabKey}`"
      :load-sheets="signal => metricsApi.previewWorkbookSheets(workbook.id, tabKey, signal)"
    >
      <template #actions>
        <UiButton variant="primary" :loading="isExporting" @click="exportSheet">Exportar .xlsx</UiButton>
      </template>
    </WorkbookPreviewPane>
    <div class="close-actions">
      <UiButton variant="secondary" @click="open = false">Cerrar</UiButton>
    </div>
  </UiDialog>
</template>

<style scoped>
.coordinator-preview {
  box-sizing: border-box;
  width: min(1100px, calc(100% - 32px));
  max-height: calc(100dvh - 32px);
  padding: clamp(0.75rem, 2vw, 1.5rem);
  overflow: auto;
}

@media (max-width: 600px) {
  .coordinator-preview {
    --preview-content-height: clamp(9rem, calc(100dvh - 21rem), 30rem);
  }
}

.close-actions {
  display: flex;
  justify-content: flex-end;
  margin-top: 1rem;
}
</style>
