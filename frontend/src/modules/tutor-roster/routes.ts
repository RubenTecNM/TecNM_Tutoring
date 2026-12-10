import type { RouteRecordRaw } from 'vue-router'

export const tutorRosterRoutes: RouteRecordRaw[] = [
  {
    path: 'roster',
    name: 'tutor-roster',
    component: () => import('./views/TutorRosterView.vue'),
    meta: { requiresAuth: true, roles: ['Admin', 'User'], title: 'Asignación y listas' },
  },
]
