import { isAxiosError } from 'axios'
import { http } from '../../../shared/api/http'
import type {
  CreateReferralRequest,
  Referral,
  ReferralFilters,
  StudentPreview,
  TeacherDirectoryItem,
  UpdateReferralRequest,
  UpdateReferralStatusRequest,
} from '../types/referrals'

export function isValidTecNmMatricula(value: string): boolean {
  return /^[A-Z]?[0-9]{8}$/.test(value.trim().toUpperCase())
}

export const referralsApi = {
  async lookupStudentByMatricula(matricula: string): Promise<StudentPreview | null> {
    const clean = matricula.trim().toUpperCase()
    if (!isValidTecNmMatricula(clean)) return null

    try {
      const { data } = await http.get<StudentPreview>(`/students/${clean}`)
      return data
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 404) return null
      throw error
    }
  },

  async searchTeachers(query: string): Promise<TeacherDirectoryItem[]> {
    const { data } = await http.get<TeacherDirectoryItem[]>('/teachers', { params: { q: query } })
    return data
  },

  async getReferrals(filters?: Partial<ReferralFilters>): Promise<Referral[]> {
    const { data } = await http.get<Referral[]>('/referrals', {
      params: {
        periodoId: filters?.periodoId,
        supportArea: filters?.supportArea,
        referralReason: filters?.referralReason,
        status: filters?.status,
      },
    })
    return data
  },

  async getUnreadCount(): Promise<number> {
    const { data } = await http.get<{ count: number }>('/referrals/unread-count')
    return data.count
  },

  async createReferral(payload: CreateReferralRequest): Promise<Referral> {
    const { data } = await http.post<Referral>('/referrals', payload)
    return data
  },

  async updateReferral(referralId: string, payload: UpdateReferralRequest): Promise<Referral> {
    const { data } = await http.put<Referral>(`/referrals/${referralId}`, payload)
    return data
  },

  async cancelReferral(referralId: string): Promise<void> {
    await http.delete(`/referrals/${referralId}`)
  },

  async updateReferralStatus(referralId: string, payload: UpdateReferralStatusRequest): Promise<Referral> {
    const { data } = await http.patch<Referral>(`/referrals/${referralId}/status`, payload)
    return data
  },
}
