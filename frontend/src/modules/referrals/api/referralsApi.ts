import { http } from '../../../shared/api/http'
import { shouldFallbackToLocal } from '../../../shared/api/apiFallback'
import { getCurrentAcademicPeriod } from '../../../shared/utils/academicPeriod'
import {
  DEMO_COORDINATORS,
  getSeedDatasetForPeriod,
  getSeedTutorsForPeriod,
  isDemoSeedEnabled,
} from '../../../shared/mocks/realisticSeed'
import type {
  CreateReferralRequest,
  Referral,
  ReferralFilters,
  ReferralReason,
  ReferralStatus,
  StudentPreview,
  SupportArea,
  TeacherDirectoryItem,
  UpdateReferralRequest,
  UpdateReferralStatusRequest,
} from '../types/referrals'

const MOCK_STORAGE_KEY = 'tecnm_referrals_mock_v5'

export const MATRICULA_REGEX = /^[A-Z]\d{8}$/

export function isValidTecNmMatricula(value: string): boolean {
  return MATRICULA_REGEX.test(value.trim().toUpperCase())
}

export function resolveTutorClave(username?: string): string {
  if (!username) return ''
  if (username === 'usuario') return 'D0001'
  if (username === 'usuario2') return 'D0002'
  return username
}

function normalizeText(text: string): string {
  return text
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .trim()
}

const ACTIVE_PERIOD_ID = getCurrentAcademicPeriod().id

function buildSeededMockReferrals(periodoId: number): Referral[] {
  if (!isDemoSeedEnabled()) return []
  const dataset = getSeedDatasetForPeriod(periodoId)
  const areas: SupportArea[] = ['Psychology', 'Academic', 'Tutoring', 'SocialWork', 'Nursing', 'Performance']
  const reasons: ReferralReason[] = ['Academic', 'Emotional', 'Personal', 'Socioeconomic', 'Health', 'Discipline']
  const statuses: ReferralStatus[] = ['Sent', 'Received', 'Read', 'Attended', 'Sent', 'Attended']

  const list: Referral[] = []
  // Crear canalizaciones realistas vinculadas a los 20 tutores (dejando D0001/D0002 con casos reales de su carrera)
  dataset.tutors.slice(2, 16).forEach((tutor, idx) => {
    const student =
      dataset.students.find(
        (st) => st.careerCode === tutor.careerCode && st.semestreBase === tutor.assignedSemester,
      ) ?? dataset.students[idx]
    if (!student) return
    const area = areas[idx % areas.length]
    const reason = reasons[idx % reasons.length]
    const status = statuses[idx % statuses.length]
    list.push({
      id: `ref-seed-${periodoId}-${idx + 1}`,
      periodoId,
      matricula: student.matricula,
      studentName: student.fullName,
      studentCareer: student.careerName,
      studentSemester: student.semestreBase,
      tutorClave: tutor.clave,
      tutorName: tutor.fullName,
      detectionSource: idx % 2 === 0 ? 'Tutor' : 'Docente',
      detectedByTeacherName: idx % 2 === 0 ? undefined : tutor.fullName,
      supportArea: area,
      referralReason: reason,
      observations:
        student.retakingSubjects.length > 0
          ? `Seguimiento prioritario: estudiante recursando ${student.retakingSubjects[0].subjectName}.`
          : `Canalización preventiva detectada en ${tutor.careerName} (${tutor.semesterLabel}).`,
      coordinatorNotes:
        status === 'Attended'
          ? 'Atención registrada por Coordinación Institucional de Tutorías.'
          : undefined,
      status,
      createdAt: new Date(Date.now() - (idx + 2) * 86_400_000).toISOString(),
      updatedAt: status === 'Attended' ? new Date(Date.now() - (idx + 1) * 86_400_000).toISOString() : undefined,
    })
  })
  return list
}

function loadMockReferrals(periodoId = ACTIVE_PERIOD_ID): Referral[] {
  if (!isDemoSeedEnabled()) return []
  try {
    const raw = localStorage.getItem(MOCK_STORAGE_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as Referral[]
      if (Array.isArray(parsed) && parsed.some((r) => r.periodoId === periodoId)) {
        return parsed
      }
      if (Array.isArray(parsed)) {
        const merged = [...buildSeededMockReferrals(periodoId), ...parsed]
        saveMockReferrals(merged)
        return merged
      }
    }
  } catch {
    // Ignorar errores de acceso a localStorage
  }
  const initial = buildSeededMockReferrals(periodoId)
  saveMockReferrals(initial)
  return initial
}

function saveMockReferrals(items: Referral[]): void {
  try {
    localStorage.setItem(MOCK_STORAGE_KEY, JSON.stringify(items))
  } catch {
    // Ignorar errores de cuota
  }
}

export const referralsApi = {
  async lookupStudentByMatricula(matricula: string): Promise<StudentPreview | null> {
    const clean = matricula.trim().toUpperCase()
    if (!isValidTecNmMatricula(clean)) return null

    try {
      const { data } = await http.get<StudentPreview>(`/students/${clean}`)
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      if (!isDemoSeedEnabled()) return null
      const dataset = getSeedDatasetForPeriod(ACTIVE_PERIOD_ID)
      const matched = dataset.students.find((s) => s.matricula === clean)
      if (matched) {
        return {
          matricula: matched.matricula,
          fullName: matched.fullName,
          career: matched.careerName,
          semester: matched.semestreBase,
        }
      }
      const enabled = dataset.enabledSemesters
      const fallbackSem = enabled[Number(clean.slice(-1)) % enabled.length] ?? enabled[0]
      return {
        matricula: clean,
        fullName: `Alumno Registrado (${clean})`,
        career: 'Ingeniería Industrial',
        semester: fallbackSem,
      }
    }
  },

  async searchTeachers(query: string): Promise<TeacherDirectoryItem[]> {
    const clean = normalizeText(query)
    try {
      const { data } = await http.get<TeacherDirectoryItem[]>(`/teachers?q=${encodeURIComponent(query)}`)
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      if (!isDemoSeedEnabled()) return []
      const directory: TeacherDirectoryItem[] = [
        ...getSeedTutorsForPeriod(ACTIVE_PERIOD_ID).map((t) => ({
          clave: t.clave,
          fullName: t.fullName,
          department: `${t.department} · ${t.careerName} (${t.semesterLabel})`,
        })),
        ...DEMO_COORDINATORS.map((c) => ({
          clave: c.clave,
          fullName: c.fullName,
          department: c.roleTitle,
        })),
      ]
      if (!clean) return directory.slice(0, 10)

      const startsWithFirstName: TeacherDirectoryItem[] = []
      const startsWithWord: TeacherDirectoryItem[] = []
      const containsAnywhere: TeacherDirectoryItem[] = []

      for (const teacher of directory) {
        const normName = normalizeText(teacher.fullName)
        const words = normName.split(/\s+/)
        if (normName.startsWith(clean)) {
          startsWithFirstName.push(teacher)
        } else if (words.some((w) => w.startsWith(clean))) {
          startsWithWord.push(teacher)
        } else if (normName.includes(clean) || teacher.clave.toLowerCase().includes(clean)) {
          containsAnywhere.push(teacher)
        }
      }

      return [...startsWithFirstName, ...startsWithWord, ...containsAnywhere].slice(0, 10)
    }
  },

  async getReferrals(
    filters?: Partial<ReferralFilters> & { tutorClave?: string },
  ): Promise<Referral[]> {
    try {
      const params = new URLSearchParams()
      if (filters?.periodoId) params.append('periodoId', String(filters.periodoId))
      if (filters?.supportArea) params.append('supportArea', filters.supportArea)
      if (filters?.referralReason) params.append('referralReason', filters.referralReason)
      if (filters?.status) params.append('status', filters.status)
      if (filters?.tutorClave) params.append('tutorClave', filters.tutorClave)

      const { data } = await http.get<Referral[]>(`/referrals?${params.toString()}`)
      return data.filter((r) => !r.isDeleted)
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      let mock = loadMockReferrals(filters?.periodoId ?? ACTIVE_PERIOD_ID).filter((r) => !r.isDeleted)
      if (filters?.periodoId) {
        mock = mock.filter((r) => r.periodoId === filters.periodoId)
      }
      if (filters?.tutorClave) {
        const normalized = resolveTutorClave(filters.tutorClave)
        mock = mock.filter((r) => r.tutorClave === normalized)
      }
      return mock
    }
  },

  async createReferral(
    payload: CreateReferralRequest,
    currentUser?: { username: string; name: string },
  ): Promise<Referral> {
    try {
      const { data } = await http.post<Referral>('/referrals', payload)
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const cleanMatricula = payload.matricula.trim().toUpperCase()
      const seedStudent = isDemoSeedEnabled()
        ? getSeedDatasetForPeriod(payload.periodoId).students.find((s) => s.matricula === cleanMatricula)
        : undefined
      const tutorClave = resolveTutorClave(currentUser?.username) || 'D0001'
      const created: Referral = {
        id: `ref-${Date.now()}`,
        periodoId: payload.periodoId,
        matricula: cleanMatricula,
        studentName: payload.studentName || seedStudent?.fullName || `Alumno Registrado (${cleanMatricula})`,
        studentCareer: payload.studentCareer || seedStudent?.careerName || 'Ingeniería Industrial',
        studentSemester: payload.studentSemester ?? seedStudent?.semestreBase ?? 1,
        tutorClave,
        tutorName: currentUser?.name || 'Docente Tutor',
        detectionSource: payload.detectionSource,
        detectedByTeacherName:
          payload.detectionSource === 'Docente' ? payload.detectedByTeacherName : undefined,
        supportArea: payload.supportArea,
        referralReason: payload.referralReason,
        observations: payload.observations,
        status: 'Sent',
        isDeleted: false,
        createdAt: new Date().toISOString(),
      }
      const existing = loadMockReferrals()
      existing.unshift(created)
      saveMockReferrals(existing)
      return created
    }
  },

  async updateReferral(referralId: string, payload: UpdateReferralRequest): Promise<Referral | null> {
    try {
      const { data } = await http.put<Referral>(`/referrals/${referralId}`, payload)
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const existing = loadMockReferrals()
      const idx = existing.findIndex((r) => r.id === referralId)
      if (idx === -1) return null
      const cleanMatricula = payload.matricula.trim().toUpperCase()
      const seedStudent = isDemoSeedEnabled()
        ? getSeedDatasetForPeriod(existing[idx].periodoId).students.find((s) => s.matricula === cleanMatricula)
        : undefined
      const updated: Referral = {
        ...existing[idx],
        matricula: cleanMatricula,
        studentName: payload.studentName || seedStudent?.fullName || existing[idx].studentName,
        studentCareer: payload.studentCareer,
        studentSemester: payload.studentSemester ?? seedStudent?.semestreBase ?? existing[idx].studentSemester,
        detectionSource: payload.detectionSource,
        detectedByTeacherName:
          payload.detectionSource === 'Docente' ? payload.detectedByTeacherName : undefined,
        supportArea: payload.supportArea,
        referralReason: payload.referralReason,
        observations: payload.observations,
        updatedAt: new Date().toISOString(),
      }
      existing[idx] = updated
      saveMockReferrals(existing)
      return updated
    }
  },

  async cancelReferral(referralId: string): Promise<void> {
    try {
      await http.delete(`/referrals/${referralId}`)
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      // Soft-delete (nunca borrado físico)
      const existing = loadMockReferrals()
      const idx = existing.findIndex((r) => r.id === referralId)
      if (idx !== -1) {
        existing[idx] = {
          ...existing[idx],
          isDeleted: true,
          updatedAt: new Date().toISOString(),
        }
        saveMockReferrals(existing)
      }
    }
  },

  async updateReferralStatus(
    referralId: string,
    payload: UpdateReferralStatusRequest,
  ): Promise<void> {
    try {
      await http.patch(`/referrals/${referralId}/status`, payload)
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const existing = loadMockReferrals()
      const idx = existing.findIndex((r) => r.id === referralId)
      if (idx !== -1) {
        existing[idx] = {
          ...existing[idx],
          status: payload.status,
          coordinatorNotes: payload.coordinatorNotes ?? existing[idx].coordinatorNotes,
          updatedAt: new Date().toISOString(),
        }
        saveMockReferrals(existing)
      }
    }
  },
}
