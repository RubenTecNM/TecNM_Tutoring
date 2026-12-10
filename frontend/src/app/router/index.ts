import { createRouter, createWebHistory } from 'vue-router'

import { authRoutes, authenticatedAuthRoutes, clearAuthSession } from '../../modules/auth'
import { me } from '../../modules/auth/api/authApi'
import { complianceRoutes } from '../../modules/compliance'
import { metricsRoutes } from '../../modules/metrics'
import { referralsRoutes } from '../../modules/referrals'
import { tutorRosterRoutes } from '../../modules/tutor-roster'
import {
  clearSessionMarker,
  hasActiveSession,
} from '../../shared/utils/sessionCookie'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    ...authRoutes,
    {
      path: '/',
      component: () => import('../layouts/MainLayout.vue'),
      meta: { requiresAuth: true },
      children: [
        {
          path: '',
          redirect: { name: 'compliance-dashboard' },
        },
        ...authenticatedAuthRoutes,
        {
          path: 'access-denied',
          name: 'access-denied',
          component: () => import('../../modules/auth/views/AccessDeniedView.vue'),
          meta: { requiresAuth: true, title: 'Acceso denegado' },
        },
        ...complianceRoutes,
        ...tutorRosterRoutes,
        ...referralsRoutes,
        ...metricsRoutes,
      ],
    },
    {
      path: '/:pathMatch(.*)*',
      redirect: '/',
    },
  ],
  scrollBehavior(to, _from, savedPosition) {
    return savedPosition ?? (to.hash ? { el: to.hash, top: 24 } : { top: 0 })
  },
})

router.beforeEach(async (to) => {
  if (!to.meta.requiresAuth) return true

  if (!hasActiveSession()) {
    clearAuthSession()
    clearSessionMarker()
    return {
      name: 'login',
      query: { redirect: to.fullPath },
    }
  }

  try {
    const user = await me()

    if (user.role === 'Pending') {
      return to.name === 'pending-role' ? true : { name: 'pending-role' }
    }

    if (to.meta.pendingOnly) {
      return { name: 'compliance-dashboard' }
    }

    const allowedRoles = Array.isArray(to.meta.roles) ? (to.meta.roles as string[]) : null
    if (allowedRoles && allowedRoles.length > 0 && !allowedRoles.includes(user.role)) {
      return { name: 'access-denied' }
    }
  } catch {
    clearAuthSession()
    clearSessionMarker()
    return {
      name: 'login',
      query: { redirect: to.fullPath },
    }
  }

  return true
})

export default router
