<script setup lang="ts">
import WorkbookPreviewPane from '../../../shared/components/WorkbookPreviewPane.vue'
import { UiAlert, UiText } from '../../../shared/components'
import { complianceApi, isPersistedTask } from '../api/complianceApi'
import type { DeliverableTask } from '../types/compliance'

defineProps<{ task: DeliverableTask; tabKey?: string }>()
</script>

<template>
  <WorkbookPreviewPane
    v-if="isPersistedTask(task.id) && (task.hasTabs || task.formatKey === 'DiagnosticoInicial')"
    :source-key="`${task.id}/${tabKey ?? ''}`"
    :load-sheets="signal => complianceApi.previewWorksheets(task.id, tabKey, signal)"
  >
    <template v-if="$slots.default" #document><slot /></template>
    <template v-if="$slots.actions" #actions><slot name="actions" /></template>
  </WorkbookPreviewPane>
  <template v-else>
    <div v-if="$slots.actions" class="preview-actions"><slot name="actions" /></div>
    <slot v-if="$slots.default" />
    <UiAlert v-else title="Vista previa de demostración" tone="info">
      <UiText>Este registro de demostración no tiene un libro disponible.</UiText>
    </UiAlert>
  </template>
</template>

<style scoped>
.preview-actions {
  display: flex;
  justify-content: flex-end;
}
</style>
