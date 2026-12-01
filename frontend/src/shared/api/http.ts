import axios from 'axios'

import router from '../../app/router'
import { clearAuthSession } from '../../modules/auth/composables/useAuthSession'
import { clearSessionMarker } from '../utils/sessionCookie'

const baseURL =
  import.meta.env.VITE_API_BASE_URL?.replace(/\/$/, '') || '/api'

export const http = axios.create({
  baseURL,
  withCredentials: true,
  timeout: 15000,
  headers: {
    Accept: 'application/json',
    'X-Requested-With': 'XMLHttpRequest',
  },
})

http.interceptors.response.use(
  (response) => response,
  async (error) => {
    const isUnauthorized = error.response?.status === 401
    const isLoginRequest = error.config?.url
      ?.replace(/\?.*$/, '')
      .endsWith('/auth/login')

    if (isUnauthorized && !isLoginRequest) {
      clearAuthSession()
      clearSessionMarker()

      if (router.currentRoute.value.name !== 'login') {
        await router.replace({ name: 'login' })
      }
    }

    return Promise.reject(error)
  },
)
