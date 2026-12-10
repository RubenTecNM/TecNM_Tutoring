export interface RosterEditWindow {
  isEditable: boolean
  windowStart: string
  windowEnd: string
  message: string
}

export interface TutorRosterCareerOption {
  id: number
  name: string
}

export interface TutorRosterItem {
  assignmentId: string
  periodId: number
  teacherKey: string
  email: string
  fullName: string
  userRole: string
  careerId: number | null
  careerName: string
  semester: number
  group: string
  shift: string | null
  studentCount: number
  updatedAt: string | null
}

export interface CoordinatorTutorRosterResponse {
  periodId: number
  periodLabel: string
  editWindow: RosterEditWindow
  tutors: TutorRosterItem[]
  careers: TutorRosterCareerOption[]
}

export interface UpsertCoordinatorTutorRequest {
  assignmentId?: string | null
  periodId: number
  email: string
  fullName: string
  careerName: string
  semester: number
  group: string
  shift?: string | null
}

export interface GroupStudentRow {
  id: string
  listNumber: number
  matricula: string
  fullName: string
  sex: string | null
}

export interface TutorOwnRosterResponse {
  periodId: number
  periodLabel: string
  editWindow: RosterEditWindow
  assignment: TutorRosterItem | null
  students: GroupStudentRow[]
  careers: TutorRosterCareerOption[]
}

export interface UpdateTutorGroupRequest {
  periodId: number
  careerName: string
  semester: number
  group: string
  shift?: string | null
}

export interface UpsertGroupStudentRequest {
  id?: string | null
  periodId: number
  listNumber: number
  matricula: string
  fullName: string
  sex?: string | null
}

export interface RosterImportRowError {
  rowNumber: number
  message: string
}

export interface RosterImportResponse {
  createdCount: number
  updatedCount: number
  skippedCount: number
  errors: RosterImportRowError[]
}
