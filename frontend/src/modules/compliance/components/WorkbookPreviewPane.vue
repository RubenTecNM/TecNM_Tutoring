<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { UiAlert, UiButton, UiField, UiText } from '../../../shared/components'
import { normalizeApiError } from '../../../shared/api/apiErrors'
import { complianceApi } from '../api/complianceApi'
import type { WorksheetPreviewSheet } from '../types/compliance'

const props = defineProps<{ taskId: string; tabKey?: string }>()
const mode = ref<'pdf' | 'worksheets'>('pdf')
const isLoading = ref(false)
const errorMessage = ref('')
const pdfUrl = ref('')
const sheets = ref<WorksheetPreviewSheet[]>([])
const selectedSheet = ref('0')

const options = computed(() => sheets.value.map((sheet, index) => ({ value: String(index), label: sheet.name })))
const activeSheet = computed(() => sheets.value[Number(selectedSheet.value)])
const columnLabels = computed(() =>
  Array.from({ length: activeSheet.value?.columnCount ?? 0 }, (_, index) => columnLabel(index + 1)),
)
const sheetRows = computed(() => {
  const sheet = activeSheet.value
  if (!sheet) return []
  const rows = Array.from({ length: sheet.rowCount }, () => Array<string>(sheet.columnCount).fill(''))
  for (const cell of sheet.cells) {
    rows[cell.row - 1]![cell.column - 1] = cell.text
  }
  return rows
})

function columnLabel(column: number): string {
  let label = ''
  while (column > 0) {
    column--
    label = String.fromCharCode(65 + (column % 26)) + label
    column = Math.floor(column / 26)
  }
  return label
}

function releasePdf(): void {
  if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value)
  pdfUrl.value = ''
}

watch(() => [props.taskId, props.tabKey, mode.value] as const, async ([taskId, tabKey, view], _, onCleanup) => {
  const request = new AbortController()
  onCleanup(() => request.abort())
  releasePdf()
  sheets.value = []
  selectedSheet.value = '0'
  errorMessage.value = ''
  isLoading.value = true

  try {
    if (view === 'pdf') {
      const result = await complianceApi.previewDeliverableTemplate(taskId, tabKey, request.signal)
      if (request.signal.aborted) URL.revokeObjectURL(result.previewUrlOrContent)
      else pdfUrl.value = result.previewUrlOrContent
    } else {
      const result = await complianceApi.previewWorksheets(taskId, tabKey, request.signal)
      if (!request.signal.aborted) sheets.value = result
    }
  } catch (error) {
    if (!request.signal.aborted) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (!request.signal.aborted) isLoading.value = false
  }
}, { immediate: true })

onBeforeUnmount(releasePdf)
</script>

<template>
  <section class="workbook-preview" aria-label="Vista previa del libro" :aria-busy="isLoading">
    <div class="preview-options">
      <UiButton :variant="mode === 'pdf' ? 'primary' : 'secondary'" :aria-pressed="mode === 'pdf'" @click="mode = 'pdf'">
        Vista PDF
      </UiButton>
      <UiButton :variant="mode === 'worksheets' ? 'primary' : 'secondary'" :aria-pressed="mode === 'worksheets'" @click="mode = 'worksheets'">
        Vista de hojas
      </UiButton>
      <UiField v-if="sheets.length > 1" v-model="selectedSheet" as="select" label="Hoja del libro" :options="options" />
    </div>

    <UiAlert v-if="isLoading" tone="info" title="Generando vista previa…" />
    <UiAlert v-else-if="errorMessage" tone="danger" title="Vista previa no disponible">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <iframe v-else-if="pdfUrl" :src="pdfUrl" class="pdf-frame" title="Vista previa oficial del formato" />
    <template v-else-if="activeSheet">
      <UiText>{{ activeSheet.name }} · Vista tabular. El PDF muestra el diseño oficial.</UiText>
      <UiAlert v-if="activeSheet.truncated" tone="warning" title="La hoja tiene más celdas">
        <UiText>Descarga el libro oficial para consultar todas las celdas.</UiText>
      </UiAlert>
      <div v-if="sheetRows.length" class="worksheet-scroll" tabindex="0">
        <table class="worksheet" :aria-label="activeSheet.name">
          <thead>
            <tr><th scope="col">Fila</th><th v-for="column in columnLabels" :key="column" scope="col">{{ column }}</th></tr>
          </thead>
          <tbody>
            <tr v-for="(row, index) in sheetRows" :key="index">
              <th scope="row">{{ index + 1 }}</th>
              <td v-for="(value, column) in row" :key="column">{{ value }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <UiText v-else>La hoja está vacía.</UiText>
    </template>
    <UiAlert v-else tone="warning" title="Vista previa no disponible" />
  </section>
</template>

<style scoped>
.workbook-preview {
  display: grid;
  gap: 0.75rem;
}

.preview-options {
  display: flex;
  align-items: end;
  flex-wrap: wrap;
  gap: 0.5rem;
}

.pdf-frame {
  width: 100%;
  height: 460px;
  border: 1px solid var(--color-border);
  border-radius: 6px;
}

.worksheet-scroll {
  max-height: 460px;
  overflow: auto;
}

.worksheet {
  width: 100%;
  border-collapse: separate;
  border-spacing: 0;
}

.worksheet th,
.worksheet td {
  border-right: 1px solid var(--color-border);
  border-bottom: 1px solid var(--color-border);
  padding: 0.25rem 0.5rem;
  white-space: pre-wrap;
  vertical-align: top;
}

.worksheet td {
  min-width: 3.5rem;
  max-width: 22rem;
  overflow-wrap: anywhere;
}

.worksheet thead th {
  position: sticky;
  top: 0;
  background: var(--color-surface, #f0f4f8);
}

.worksheet tbody th {
  text-align: right;
}
</style>
