import { computed, type Ref } from 'vue'
import { onBeforeRouteUpdate, useRoute, useRouter } from 'vue-router'

export function useWorkbookTabRoute<T extends string>(
  tabs: readonly { tabKey: T }[],
  initialTab: T,
  isDirty: Ref<boolean>,
  isSaving: Ref<boolean>,
) {
  const route = useRoute()
  const router = useRouter()
  const resolveTab = (value: unknown): T => tabs.find(tab => tab.tabKey === value)?.tabKey ?? initialTab
  const activeTabKey = computed(() => resolveTab(route.query.tabKey))

  onBeforeRouteUpdate((to, from) => {
    const changesWorkbook = to.params.deliverableId !== from.params.deliverableId
    if (!changesWorkbook && resolveTab(to.query.tabKey) === activeTabKey.value) return
    if (isSaving.value) return false
    if (isDirty.value) {
      return window.confirm('Hay cambios sin guardar en la pestaña actual. ¿Deseas descartarlos?')
    }
  })

  function selectTab(tabKey: T): void {
    if (tabKey !== activeTabKey.value) {
      void router.replace({ query: { ...route.query, tabKey } })
    }
  }

  return { activeTabKey, selectTab }
}
