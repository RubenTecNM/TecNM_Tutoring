import type { RouteRecordRaw } from 'vue-router'

export const authRoutes: RouteRecordRaw[] = [
  {
    path: '/login',
    name: 'login',
    component: () => import('./views/LoginView.vue'),
  },
  {
    path: '/pending-role',
    name: 'pending-role',
    component: () => import('./views/PendingRoleView.vue'),
    meta: { requiresAuth: true, pendingOnly: true, title: 'Rol pendiente' },
  },
]

export const authenticatedAuthRoutes: RouteRecordRaw[] = [
  {
    path: '',
    name: 'session',
    component: () => import('./views/SessionView.vue'),
    meta: { requiresAuth: true },
  },
]
