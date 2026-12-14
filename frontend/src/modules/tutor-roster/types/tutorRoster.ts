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
  userId: string
  assignmentId: string | null
  periodId: number
  teacherKey: string
  email: string
  fullName: string
  userRole: string
  careerId: number | null
  careerName: string
  semester: number | null
  group: string
  shift: string | null
  studentCount: number
  hasGroupAssigned: boolean
  updatedAt: string | null
}

export interface PendingUserRosterItem {
  userId: string
  email: string
  fullName: string
  role: string
  createdAt: string
}

export interface PendingUserRejectionItem {
  id: string
  userId: string
  email: string
  fullName: string
  reason: string
  rejectedAt: string
  rejectedBy: string
}

export interface PeriodResetStatus {
  periodConcludedOrFinalized: boolean
  coordinatorFinalized: boolean
  finalizedAt: string | null
  allReportsSubmitted: boolean
  completedDeliveries: number
  totalExpectedDeliveries: number
  activeAssignmentsCount: number
  canReset: boolean
  message: string
}

export interface PeriodResetResult {
  periodId: number
  unlinkedAssignmentsCount: number
  authorizedTutorsCount: number
  message: string
}

export interface UserSignatureResponse {
  hasSignature: boolean
  contentType: string | null
  updatedAt: string | null
  dataUrl: string | null
}

export interface CoordinatorTutorRosterResponse {
  periodId: number
  periodLabel: string
  semesterParity: 'odd' | 'even'
  allowedSemesters: number[]
  editWindow: RosterEditWindow
  tutors: TutorRosterItem[]
  reviewers: PendingUserRosterItem[]
  pendingUsers: PendingUserRosterItem[]
  rejectionHistory: PendingUserRejectionItem[]
  careers: TutorRosterCareerOption[]
  resetStatus: PeriodResetStatus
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
  firstNames: string
  paternalLastName: string
  maternalLastName: string
  fullName: string
  sex: string | null
  isRepeatingSemester: boolean
}

export interface GroupSubjectRow {
  id: string
  subjectOrder: number
  subjectCode: string
  subjectName: string
  teacherName: string
}

export interface UpsertGroupSubjectRequest {
  id?: string | null
  periodId: number
  subjectCode: string
  subjectName: string
  teacherName: string
}

export interface SubjectCopySource {
  assignmentId: string
  periodId: number
  periodLabel: string
  careerName: string
  semester: number
  group: string
  subjectCount: number
}

export interface CopyGroupSubjectsRequest {
  targetPeriodId: number
  sourceAssignmentId: string
}

export interface CopyGroupSubjectsResponse {
  copiedCount: number
  skippedDuplicatesCount: number
  skippedByLimitCount: number
  totalSubjects: number
  message: string
  subjects: GroupSubjectRow[]
}

export interface TutorOwnRosterResponse {
  periodId: number
  periodLabel: string
  semesterParity: 'odd' | 'even'
  allowedSemesters: number[]
  editWindow: RosterEditWindow
  assignment: TutorRosterItem | null
  students: GroupStudentRow[]
  subjects: GroupSubjectRow[]
  maxSubjects: number
  subjectCopySources: SubjectCopySource[]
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
  matricula: string
  firstNames: string
  paternalLastName: string
  maternalLastName: string
  sex?: string | null
  isRepeatingSemester: boolean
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
