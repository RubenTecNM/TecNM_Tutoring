<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UiAlert, UiField, UiText } from './index'
import { normalizeApiError } from '../api/apiErrors'
import type { WorksheetPreviewSheet } from '../types/worksheetPreview'

const props = defineProps<{
  sourceKey: string
  loadSheets: (signal: AbortSignal) => Promise<WorksheetPreviewSheet[]>
}>()
const showCoordinates = ref(false)
const isLoading = ref(false)
const errorMessage = ref('')
const sheets = ref<WorksheetPreviewSheet[]>([])
const selectedSheet = ref('0')

const options = computed(() => sheets.value.map((sheet, index) => ({ value: String(index), label: sheet.name })))
const activeSheet = computed(() => sheets.value[Number(selectedSheet.value)])
const columnLabels = computed(() =>
  Array.from({ length: activeSheet.value?.columnCount ?? 0 }, (_, index) => columnLabel(index + 1)),
)
interface VisibleCell {
  column: number
  text: string
  rowSpan: number
  columnSpan: number
}

const sheetRows = computed(() => {
  const sheet = activeSheet.value
  if (!sheet) return []

  const rows = Array.from({ length: sheet.rowCount }, () =>
    Array.from({ length: sheet.columnCount }, (_, index): VisibleCell | null =>
      ({ column: index + 1, text: '', rowSpan: 1, columnSpan: 1 })),
  )
  for (const cell of sheet.cells) {
    rows[cell.row - 1]![cell.column - 1]!.text = cell.text
  }
  for (const range of sheet.merges) {
    const anchor = rows[range.row - 1]![range.column - 1]!
    anchor.rowSpan = range.rowSpan
    anchor.columnSpan = range.columnSpan
    for (let row = range.row; row < range.row + range.rowSpan; row++) {
      const startColumn = row === range.row ? range.column + 1 : range.column
      for (let column = startColumn; column < range.column + range.columnSpan; column++) {
        rows[row - 1]![column - 1] = null
      }
    }
  }
  return rows.map(row => row.filter(cell => cell !== null))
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

watch(() => props.sourceKey, async (_, __, onCleanup) => {
  const request = new AbortController()
  onCleanup(() => request.abort())
  sheets.value = []
  selectedSheet.value = '0'
  errorMessage.value = ''
  isLoading.value = true

  try {
    const result = await props.loadSheets(request.signal)
    if (!request.signal.aborted) sheets.value = result
  } catch (error) {
    if (!request.signal.aborted) errorMessage.value = normalizeApiError(error).message
  } finally {
    if (!request.signal.aborted) isLoading.value = false
  }
}, { immediate: true })
</script>

<template>
  <section class="workbook-preview" aria-label="Vista previa del archivo">
    <div class="preview-options">
      <div class="preview-modes" role="group" aria-label="Tipo de vista previa">
        <button type="button" :aria-pressed="!showCoordinates" @click="showCoordinates = false">
          Vista PDF
        </button>
        <button type="button" :aria-pressed="showCoordinates" @click="showCoordinates = true">
          Vista XLSX
        </button>
      </div>
      <slot name="actions" />
      <UiField v-if="sheets.length > 1 && (showCoordinates || !$slots.document)" v-model="selectedSheet"
        as="select" label="Hoja del libro" :options="options" />
    </div>

    <slot v-if="!showCoordinates && $slots.document" name="document" />
    <UiAlert v-else-if="isLoading" tone="info" title="Generando vista previa…" />
    <UiAlert v-else-if="errorMessage" tone="danger" title="Vista previa no disponible">
      <UiText>{{ errorMessage }}</UiText>
    </UiAlert>
    <template v-else-if="activeSheet">
      <div v-if="showCoordinates" class="sheet-heading"><strong>{{ activeSheet.name }}</strong></div>
      <UiAlert v-if="activeSheet.truncated" tone="warning" title="La hoja tiene más celdas">
        <UiText>Descarga el libro oficial para consultar todas las celdas.</UiText>
      </UiAlert>
      <div class="worksheet-scroll" :class="{ 'worksheet-document': !showCoordinates }"
        tabindex="0" role="region" :aria-label="activeSheet.name">
        <header v-if="!showCoordinates" class="document-heading">
          <p>TECNOLÓGICO NACIONAL DE MÉXICO · CAMPUS MONCLOVA</p>
          <h3>{{ activeSheet.name }}</h3>
        </header>
        <table v-if="sheetRows.length" class="worksheet" :aria-label="activeSheet.name">
          <thead v-if="showCoordinates">
            <tr><th scope="col">Fila</th><th v-for="column in columnLabels" :key="column" scope="col">{{ column }}</th></tr>
          </thead>
          <tbody>
            <tr v-for="(row, index) in sheetRows" :key="index">
              <th v-if="showCoordinates" scope="row">{{ index + 1 }}</th>
              <td
                v-for="cell in row"
                :key="cell.column"
                :rowspan="cell.rowSpan"
                :colspan="cell.columnSpan"
                :class="{ merged: cell.rowSpan > 1 || cell.columnSpan > 1 }"
              >{{ cell.text }}</td>
            </tr>
          </tbody>
        </table>
        <UiText v-else>La hoja está vacía.</UiText>
      </div>
    </template>
    <UiAlert v-else tone="warning" title="Vista previa no disponible" />
  </section>
</template>

<style scoped>
.workbook-preview {
  display: grid;
  min-width: 0;
  gap: 0.75rem;
}

.preview-options {
  display: flex;
  align-items: center;
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 0.75rem;
}

.preview-modes {
  display: flex;
  flex-wrap: wrap;
  gap: 0.25rem;
  padding: 0.25rem;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  background: var(--color-bg-light);
}

.preview-modes button {
  padding: 0.45rem 0.9rem;
  border: 0;
  border-radius: 5px;
  color: var(--color-text-primary);
  background: transparent;
  font: inherit;
  cursor: pointer;
}

.preview-modes button[aria-pressed="true"] {
  color: var(--color-text-inverse);
  background: var(--color-primary);
}

.sheet-heading {
  padding: 0.6rem 0.85rem;
  border-radius: 7px;
  background: var(--color-primary-tint);
}

.worksheet-scroll {
  box-sizing: border-box;
  max-height: var(--preview-content-height, clamp(18rem, 62dvh, 52rem));
  overflow: auto;
  border: 1px solid var(--color-border-medium);
  border-radius: 8px;
  background: var(--color-surface-white);
}

.worksheet-document {
  padding: 1rem;
  background: #fff;
  color: #0f172a;
  font-size: 0.82rem;
}

.document-heading {
  margin-bottom: 0.75rem;
  padding-bottom: 0.5rem;
  border-bottom: 2px solid #1b396a;
  color: #1b396a;
}

.document-heading p,
.document-heading h3 {
  margin: 0;
}

.document-heading p {
  font-size: 0.82rem;
  font-weight: 700;
}

.worksheet {
  width: 100%;
  min-width: max-content;
  border-collapse: separate;
  border-spacing: 0;
}

.worksheet th,
.worksheet td {
  border-right: 1px solid var(--color-border);
  border-bottom: 1px solid var(--color-border);
  padding: 0.35rem 0.55rem;
  white-space: pre-wrap;
  vertical-align: top;
}

.worksheet td {
  min-width: 3.5rem;
  max-width: 22rem;
  overflow-wrap: anywhere;
}

.worksheet td.merged {
  background: var(--color-primary-tint);
}

.worksheet-document td {
  border-color: #cbd5e1;
}

.worksheet-document td.merged {
  background: #eef2f7;
}

.worksheet thead th,
.worksheet tbody th {
  position: sticky;
  background: var(--color-bg-light);
  color: var(--color-text-secondary);
}

.worksheet thead th {
  top: 0;
  z-index: 2;
}

.worksheet tbody th {
  left: 0;
  z-index: 1;
  text-align: right;
}

.worksheet thead th:first-child {
  left: 0;
  z-index: 3;
}
</style>
