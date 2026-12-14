import { http } from '../../../shared/api/http'
import type {
  CoordinatorTutorRosterResponse,
  GroupStudentRow,
  GroupSubjectRow,
  PendingUserRejectionItem,
  PeriodResetResult,
  RosterImportResponse,
  TutorOwnRosterResponse,
  TutorRosterItem,
  UpdateTutorGroupRequest,
  UpsertCoordinatorTutorRequest,
  UpsertGroupStudentRequest,
  UpsertGroupSubjectRequest,
  CopyGroupSubjectsRequest,
  CopyGroupSubjectsResponse,
  UserSignatureResponse,
} from '../types/tutorRoster'

function triggerBlobDownload(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(url)
}

export const tutorRosterApi = {
  // ── Coordinación (Admin) ───────────────────────────────────────────────────
  async getCoordinatorRoster(periodId: number): Promise<CoordinatorTutorRosterResponse> {
    const { data } = await http.get<CoordinatorTutorRosterResponse>('/tutor-roster/tutors', {
      params: { periodoId: periodId },
    })
    return data
  },

  async importTutorsExcel(periodId: number, file: File): Promise<RosterImportResponse> {
    const formData = new FormData()
    formData.append('file', file)
    const { data } = await http.post<RosterImportResponse>('/tutor-roster/tutors/import', formData, {
      params: { periodoId: periodId },
      headers: { 'Content-Type': 'multipart/form-data' },
    })
    return data
  },

  async upsertTutor(payload: UpsertCoordinatorTutorRequest): Promise<TutorRosterItem> {
    const { data } = await http.put<TutorRosterItem>('/tutor-roster/tutors', payload)
    return data
  },

  async releaseTutorGroup(assignmentId: string): Promise<void> {
    await http.post(`/tutor-roster/tutors/${assignmentId}/release-group`)
  },

  async removeTutor(assignmentId: string): Promise<void> {
    await http.delete(`/tutor-roster/tutors/${assignmentId}`)
  },

  async authorizePendingUser(userId: string, periodId: number, role: 'User' | 'Reviewer' = 'User'): Promise<TutorRosterItem> {
    const { data } = await http.post<TutorRosterItem>(`/tutor-roster/pending/${userId}/authorize`, null, {
      params: { periodoId: periodId, role },
    })
    return data
  },

  async getOwnSignature(): Promise<UserSignatureResponse> {
    const { data } = await http.get<UserSignatureResponse>('/tutor-roster/signature')
    return data
  },

  async uploadOwnSignature(file: File): Promise<UserSignatureResponse> {
    const formData = new FormData()
    formData.append('file', file)
    const { data } = await http.put<UserSignatureResponse>('/tutor-roster/signature', formData, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
    return data
  },

  async deleteOwnSignature(): Promise<void> {
    await http.delete('/tutor-roster/signature')
  },

  async rejectPendingUser(userId: string, reason?: string): Promise<PendingUserRejectionItem> {
    const { data } = await http.post<PendingUserRejectionItem>(`/tutor-roster/pending/${userId}/reject`, {
      reason: reason?.trim() || null,
    })
    return data
  },

  async removePendingUser(userId: string): Promise<void> {
    await http.delete(`/tutor-roster/pending/${userId}`)
  },

  async resetPeriodAssignments(periodId: number): Promise<PeriodResetResult> {
    const { data } = await http.post<PeriodResetResult>(`/tutor-roster/periods/${periodId}/reset`)
    return data
  },

  async downloadTutorsTemplate(): Promise<void> {
    const { data } = await http.get<Blob>('/tutor-roster/templates/tutors', { responseType: 'blob' })
    triggerBlobDownload(data, 'Asignacion_de_tutores.xlsx')
  },

  // ── Tutor (User) ───────────────────────────────────────────────────────────
  async getTutorOwnRoster(periodId: number): Promise<TutorOwnRosterResponse> {
    const { data } = await http.get<TutorOwnRosterResponse>('/tutor-roster/students', {
      params: { periodoId: periodId },
    })
    return data
  },

  async updateOwnGroup(payload: UpdateTutorGroupRequest): Promise<TutorRosterItem> {
    const { data } = await http.put<TutorRosterItem>('/tutor-roster/students/group', payload)
    return data
  },

  async importStudentsExcel(periodId: number, file: File): Promise<RosterImportResponse> {
    const formData = new FormData()
    formData.append('file', file)
    const { data } = await http.post<RosterImportResponse>('/tutor-roster/students/import', formData, {
      params: { periodoId: periodId },
      headers: { 'Content-Type': 'multipart/form-data' },
    })
    return data
  },

  async upsertStudent(payload: UpsertGroupStudentRequest): Promise<GroupStudentRow> {
    const { data } = await http.put<GroupStudentRow>('/tutor-roster/students', payload)
    return data
  },

  async removeStudent(studentId: string): Promise<void> {
    await http.delete(`/tutor-roster/students/${studentId}`)
  },

  async upsertSubject(payload: UpsertGroupSubjectRequest): Promise<GroupSubjectRow> {
    const { data } = await http.put<GroupSubjectRow>('/tutor-roster/subjects', payload)
    return data
  },

  async copySubjects(payload: CopyGroupSubjectsRequest): Promise<CopyGroupSubjectsResponse> {
    const { data } = await http.post<CopyGroupSubjectsResponse>('/tutor-roster/subjects/copy', payload)
    return data
  },

  async removeSubject(subjectId: string): Promise<void> {
    await http.delete(`/tutor-roster/subjects/${subjectId}`)
  },

  async downloadStudentsTemplate(): Promise<void> {
    const { data } = await http.get<Blob>('/tutor-roster/templates/students', { responseType: 'blob' })
    triggerBlobDownload(data, 'Lista_de_alumnos_del_tutor.xlsx')
  },
}
