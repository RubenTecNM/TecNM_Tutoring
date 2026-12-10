import { http } from '../../../shared/api/http'
import type {
  CoordinatorTutorRosterResponse,
  GroupStudentRow,
  RosterImportResponse,
  TutorOwnRosterResponse,
  TutorRosterItem,
  UpdateTutorGroupRequest,
  UpsertCoordinatorTutorRequest,
  UpsertGroupStudentRequest,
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

  async removeTutor(assignmentId: string): Promise<void> {
    await http.delete(`/tutor-roster/tutors/${assignmentId}`)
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

  async downloadStudentsTemplate(): Promise<void> {
    const { data } = await http.get<Blob>('/tutor-roster/templates/students', { responseType: 'blob' })
    triggerBlobDownload(data, 'Lista_de_alumnos_del_tutor.xlsx')
  },
}
