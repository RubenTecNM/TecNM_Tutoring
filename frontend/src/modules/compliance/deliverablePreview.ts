import { onBeforeUnmount, ref, watch, type Ref } from 'vue'
import type { TemplatePreviewResult } from './types/compliance'

export function useDeliverablePreview(isOpen: Ref<boolean>) {
  const previewResult = ref<TemplatePreviewResult | null>(null)
  let disposed = false

  function setPreviewResult(result: TemplatePreviewResult | null): void {
    if (previewResult.value?.previewUrlOrContent) {
      URL.revokeObjectURL(previewResult.value.previewUrlOrContent)
    }
    if (disposed || !isOpen.value) {
      if (result?.previewUrlOrContent) URL.revokeObjectURL(result.previewUrlOrContent)
      previewResult.value = null
      return
    }
    previewResult.value = result
  }

  watch(isOpen, (open) => {
    if (!open) setPreviewResult(null)
  })
  onBeforeUnmount(() => {
    disposed = true
    setPreviewResult(null)
  })

  return { previewResult, setPreviewResult }
}
