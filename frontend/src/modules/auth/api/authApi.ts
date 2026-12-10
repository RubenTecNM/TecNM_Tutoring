import { http } from '../../../shared/api/http'
import { clearAuthSession, resolveAuthSession } from '../composables/useAuthSession'
import type { UserResponse } from '../types/auth'

export async function me(forceRefresh = false): Promise<UserResponse> {
  return resolveAuthSession(async () => {
    const { data } = await http.get<UserResponse>('/auth/me')
    return data
  }, forceRefresh)
}

export async function logout(): Promise<void> {
  try {
    await http.post('/auth/logout')
  } finally {
    clearAuthSession()
  }
}
