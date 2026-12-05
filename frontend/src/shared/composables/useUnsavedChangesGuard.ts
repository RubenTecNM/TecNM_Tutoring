import { watch, type Ref } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'

export function useUnsavedChangesGuard(
  isDirty: Ref<boolean>,
  message = 'Hay cambios sin guardar en la pestaña actual. ¿Deseas salir?',
): void {
  function handleBeforeUnload(event: BeforeUnloadEvent): void {
    event.preventDefault()
    event.returnValue = ''
  }

  watch(isDirty, (dirty, _, onCleanup) => {
    if (!dirty || typeof window === 'undefined') return

    window.addEventListener('beforeunload', handleBeforeUnload)
    onCleanup(() => window.removeEventListener('beforeunload', handleBeforeUnload))
  }, { immediate: true, flush: 'sync' })

  onBeforeRouteLeave(() => !isDirty.value || window.confirm(message))
}
