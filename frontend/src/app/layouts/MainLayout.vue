<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { RouterView } from 'vue-router'
import { LogoutButton } from '../../modules/auth'
import { me } from '../../modules/auth/api/authApi'
import type { UserResponse } from '../../modules/auth/types/auth'
import { useReferralNotifications } from '../../modules/referrals'
import {
  describeAcademicPeriod,
  getAcademicPeriods,
  selectAcademicPeriod,
  type AcademicPeriod,
} from '../../shared/api/academicPeriods'
import { UiHeader, UiShell, UiSidebar, UiToggle } from '../../shared/components'
import type { NavigationItem } from '../../shared/components/navigation'
import { useTheme } from '../../shared/composables/useTheme'
import { headerNavigation, mainLayoutConfig, sidebarNavigation } from './mainLayout.config'

const { dark } = useTheme()
const { unreadReferralsCount, refreshUnreadCount, clearUnreadCount } = useReferralNotifications()
const currentUser = ref<UserResponse | null>(null)
const activePeriod = ref<AcademicPeriod | null>(null)
const clockNow = ref(new Date())
let clockTimer: ReturnType<typeof setInterval> | null = null

const isAdmin = computed(() => currentUser.value?.role === 'Admin')
const periodOverview = computed(() =>
  activePeriod.value ? describeAcademicPeriod(activePeriod.value, clockNow.value) : null,
)

const roleDisplayLabel = computed(() => {
  if (!currentUser.value) return ''
  if (currentUser.value.role === 'Admin') return 'Rol: Coordinador(a) Trabajo Social'
  if (currentUser.value.role === 'Reviewer') return 'Rol: Revisor(a) Trabajo Social'
  return 'Rol: Tutor'
})

const userInitials = computed(() => {
  const name = currentUser.value?.name?.trim()
  if (!name) return 'U'
  const parts = name
    .split(/\s+/)
    .filter((p) => !/^(Ing\.|Lic\.|Dr\.|Dra\.|M\.C\.|M\.A\.)$/i.test(p))
  if (parts.length === 0) return name.slice(0, 2).toUpperCase()
  const first = parts[0]?.[0] ?? ''
  const last = parts.length > 1 ? parts[parts.length - 1]?.[0] ?? '' : ''
  return `${first}${last}`.toUpperCase()
})

function attachReferralBadge(items: NavigationItem[]): NavigationItem[] {
  return items.map((item) => {
    if ('to' in item && item.to === '/referrals') {
      return {
        ...item,
        badge: isAdmin.value ? unreadReferralsCount.value : 0,
        badgeTitle:
          unreadReferralsCount.value === 1
            ? '1 nuevo reporte de canalización'
            : `${unreadReferralsCount.value} nuevos reportes de canalización`,
      }
    }
    return item
  })
}

const resolvedHeaderNavigation = computed(() => attachReferralBadge(headerNavigation))
const resolvedSidebarNavigation = computed(() => attachReferralBadge(sidebarNavigation))

onMounted(async () => {
  clockTimer = setInterval(() => {
    clockNow.value = new Date()
  }, 60_000)

  try {
    const user = await me()
    currentUser.value = user
    const periodsPromise = getAcademicPeriods()
      .then((periods) => {
        activePeriod.value = selectAcademicPeriod(periods)
      })
      .catch(() => {
        activePeriod.value = null
      })

    if (user.role === 'Admin') {
      await Promise.all([refreshUnreadCount(), periodsPromise])
    } else {
      clearUnreadCount()
      await periodsPromise
    }
  } catch {
    currentUser.value = null
    activePeriod.value = null
    clearUnreadCount()
  }
})

onUnmounted(() => {
  if (clockTimer) {
    clearInterval(clockTimer)
    clockTimer = null
  }
})
</script>

<template>
  <UiShell :show-header="mainLayoutConfig.showHeader" :show-sidebar="mainLayoutConfig.showSidebar">
    <template #header>
      <UiHeader v-bind="mainLayoutConfig.header" :items="resolvedHeaderNavigation">
        <UiToggle v-model="dark" type="switch" label="Modo oscuro" class="theme" />
        <LogoutButton v-if="!mainLayoutConfig.showSidebar" />
      </UiHeader>
    </template>
    <template #sidebar>
      <UiSidebar v-bind="mainLayoutConfig.sidebar" :items="resolvedSidebarNavigation" note="Identidad institucional. Excelencia técnica. Solidez académica.">
        <UiToggle v-if="!mainLayoutConfig.showHeader" v-model="dark" type="switch" label="Modo oscuro" />
        <LogoutButton />
      </UiSidebar>
    </template>

    <div
      v-if="currentUser"
      class="session-topbar"
      :class="{ 'only-user': !periodOverview }"
      aria-label="Periodo escolar y usuario activo"
    >
      <div
        v-if="periodOverview"
        class="period-pill"
        :class="{ closing: periodOverview.isClosingSoon }"
      >
        <span class="period-current">
          Periodo: <strong>{{ periodOverview.label }}</strong> ({{ periodOverview.schoolLabel }})
          · {{ periodOverview.semesterParityLabel }}
        </span>
        <span class="period-meta">
          Laboral: {{ periodOverview.laborLabel }}
          · {{ periodOverview.activeReportLabel }} ({{ periodOverview.activeReportMonthLabel }})
          ·
          <template v-if="periodOverview.daysRemaining === 0">Último día del mes</template>
          <template v-else-if="periodOverview.daysRemaining === 1">Resta 1 día</template>
          <template v-else>Restan {{ periodOverview.daysRemaining }} días</template>
          · Próximo: {{ periodOverview.nextPeriodLabel }}
        </span>
      </div>

      <div class="session-user-card">
        <div class="session-user-info">
          <span class="session-user-name">{{ currentUser.name }}</span>
          <span class="session-user-role">{{ roleDisplayLabel }}</span>
        </div>
        <span class="session-user-avatar" aria-hidden="true">{{ userInitials }}</span>
      </div>
    </div>

    <RouterView />

    <template #footer>
      <span>Tecnológico Nacional de México</span>
      <span>Campus Monclova · Sistema de diseño institucional</span>
      <LogoutButton v-if="!mainLayoutConfig.showHeader && !mainLayoutConfig.showSidebar" />
    </template>
  </UiShell>
</template>

<style scoped>
.session-topbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-bottom: 1rem;
  width: 100%;
  min-width: 0;
  max-width: 100%;
}

.session-topbar.only-user {
  justify-content: flex-end;
}

.period-pill {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  padding: 0.5rem 0.875rem;
  background-color: var(--color-surface-white, #ffffff);
  border: 1px solid var(--color-border, #e2e8f0);
  border-left: 4px solid var(--color-primary, #1b396a);
  border-radius: 10px;
  box-shadow: var(--card-shadow);
  line-height: 1.35;
  min-width: 0;
  max-width: 100%;
  overflow-wrap: anywhere;
}

.period-pill.closing {
  border-left-color: var(--color-warning, #f59e0b);
}

.period-current {
  font-size: 0.85rem;
  color: var(--color-text-primary, #1e293b);
}

.period-meta {
  font-size: 0.75rem;
  color: var(--color-text-secondary, #64748b);
}

.session-user-card {
  display: inline-flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.5rem 0.875rem;
  background-color: var(--color-surface-white, #ffffff);
  border: 1px solid var(--color-border, #e2e8f0);
  border-radius: 10px;
  box-shadow: var(--card-shadow);
}

.session-user-info {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  line-height: 1.3;
}

.session-user-name {
  font-size: 0.875rem;
  font-weight: 600;
  color: var(--color-text-primary, #1e293b);
}

.session-user-role {
  font-size: 0.75rem;
  font-weight: 500;
  color: var(--color-text-secondary, #64748b);
}

.session-user-avatar {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 36px;
  height: 36px;
  border-radius: 999px;
  background-color: var(--color-primary, #1b396a);
  color: var(--color-white, #ffffff);
  font-size: 0.8125rem;
  font-weight: 700;
  letter-spacing: 0.02em;
  flex-shrink: 0;
}

@media (max-width: 640px) {
  .session-topbar {
    justify-content: stretch;
  }
  .period-pill,
  .session-user-card {
    width: 100%;
  }
  .session-user-card {
    justify-content: space-between;
  }
  .session-user-info {
    align-items: flex-start;
  }
}
</style>
