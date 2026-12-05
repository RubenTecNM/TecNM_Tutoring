<script setup lang="ts">
import { computed, ref } from 'vue'
import { UiButton, UiField } from '../../../shared/components'
import type { ScheduledWorkbookTab } from '../types/compliance'

const props = defineProps<{ label: string; tabs?: ScheduledWorkbookTab[] }>()
const emit = defineEmits<{ open: [tabKey?: string] }>()
const selection = ref('')
const options = computed(() => props.tabs?.map(tab => ({ value: tab.tabKey, label: tab.label })) ?? [])
const selectedTab = computed(() => options.value.find(option => option.value === selection.value) ?? options.value[0])
</script>

<template>
  <div class="form-action">
    <UiField
      v-if="options.length > 1"
      :model-value="selectedTab?.value"
      as="select"
      label="Hoja para abrir"
      :options="options"
      @update:model-value="selection = $event"
    />
    <small v-else-if="selectedTab">{{ selectedTab.label }}</small>
    <div class="form-buttons">
      <UiButton variant="primary" class="btn-sm" @click="emit('open', selectedTab?.value)">{{ label }}</UiButton>
      <slot name="actions" :tab-key="selectedTab?.value" />
    </div>
  </div>
</template>

<style scoped>
.form-action {
  display: grid;
  gap: 0.35rem;
  justify-items: start;
  min-width: 0;
}

.form-buttons {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
}
</style>
