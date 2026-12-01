import { http } from '../../../shared/api/http'
import { shouldFallbackToLocal } from '../../../shared/api/apiFallback'
import { getCachedAuthUser } from '../../auth/composables/useAuthSession'
import {
  getCurrentAcademicPeriod,
  getMonthName,
  getMonthsForEntrega,
  getShortMonthName,
  isSecondTerm,
  resolveAcademicPeriodById,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import {
  getSeedTutorByClave,
  getSeedTutorsForPeriod,
  getTutorRosterContext,
  isDemoSeedEnabled,
} from '../../../shared/mocks/realisticSeed'
import { complianceApi, resolveDocenteClave } from '../../compliance/api/complianceApi'
import type { DeliverableTask, PreviewFormat } from '../../compliance/types/compliance'
import type { Referral } from '../../referrals/types/referrals'
import type {
  CoordinatorFormatKey,
  CoordinatorSheetKey,
  CoordinatorWorkbook,
  CreateFailureReportRequest,
  FailureReportItem,
  FinalReportReadiness,
  MetricsAccessScope,
  MetricsFilters,
  MonthlyComparisonPoint,
  PaginatedFailureReports,
  ReferralAreaMetric,
  ReportsMetricsAnalytics,
  RiskLevel,
  SaveCoordinatorTabPayload,
  UnitFailureTrackingPayload,
  UnitResultsImportResponse,
  WorkbookPreviewResult,
} from '../types/metrics'

const MOCK_FAILURES_KEY = 'tecnm_metrics_failures_v1'
const MOCK_WORKBOOKS_KEY = 'tecnm_metrics_workbooks_v1'
const MOCK_IMPORTS_KEY = 'tecnm_metrics_unit_imports_v1'
const MOCK_UNIT_TRACKING_KEY = 'tecnm_metrics_unit_tracking_v1'
const MOCK_COMPLIANCE_TASKS_KEY = 'tecnm_compliance_tasks_v4'
const MOCK_REFERRALS_KEY = 'tecnm_referrals_mock_v5'

const TECNM_REFERRAL_AREAS: { code: string; label: string }[] = [
  { code: 'SP', label: 'Servicios Psicológicos' },
  { code: 'SS', label: 'Servicio de Salud / Enfermería' },
  { code: 'AA', label: 'Asesoría Académica' },
  { code: 'APAA', label: 'Apoyo Académico / Tutorías' },
  { code: 'AS', label: 'Asistencia / Trabajo Social' },
  { code: 'AD', label: 'Actividades Deportivas' },
  { code: 'BM', label: 'Beca Manutención' },
  { code: 'BT', label: 'Beca Transporte' },
  { code: 'BA', label: 'Beca Alimenticia' },
]

function shouldRethrowBusinessError(error: unknown): boolean {
  return !shouldFallbackToLocal(error)
}

function forbiddenMetricsError(message: string) {
  return {
    response: {
      status: 403,
      data: { code: 'FORBIDDEN', message },
    },
  }
}

function resolveCurrentMetricsScope(periodoId: number): MetricsAccessScope {
  const user = getCachedAuthUser()
  if (!user || user.role === 'Admin') {
    return { mode: 'global' }
  }
  const tutorClave = resolveDocenteClave(user.username)
  const tutor = isDemoSeedEnabled() ? getSeedTutorByClave(periodoId, tutorClave) : undefined
  return {
    mode: 'tutor',
    tutorClave,
    tutorName: tutor?.fullName ?? user.name,
    careerName: tutor?.careerName,
    semesterLabel: tutor?.semesterLabel,
    groupName: tutor?.groupName,
  }
}

function assertCoordinatorAccess(actionLabel: string): void {
  const user = getCachedAuthUser()
  if (user && user.role !== 'Admin') {
    throw forbiddenMetricsError(`Solo Coordinación puede ${actionLabel}.`)
  }
}

function computeRiskLevel(percentage: number): RiskLevel {
  if (percentage >= 45) return 'Critical'
  if (percentage >= 30) return 'High'
  if (percentage >= 15) return 'Medium'
  return 'Low'
}

const DEFAULT_ACTIVE_PERIOD_ID = getCurrentAcademicPeriod().id

function loadJson<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key)
    if (raw) return JSON.parse(raw) as T
  } catch {
    // Ignorar error de almacenamiento local
  }
  return fallback
}

function saveJson(key: string, value: unknown): void {
  try {
    localStorage.setItem(key, JSON.stringify(value))
  } catch {
    // Ignorar cuota localStorage
  }
}

function buildSeedFailuresForPeriod(periodoId: number): FailureReportItem[] {
  if (!isDemoSeedEnabled()) return []
  const period = resolveAcademicPeriodById(periodoId)
  const tutors = getSeedTutorsForPeriod(periodoId)
  const items: FailureReportItem[] = []

  tutors.slice(0, 12).forEach((tutor, idx) => {
    const roster = getTutorRosterContext(periodoId, tutor.clave)
    const tough =
      roster?.subjects.find((s) => s.isHighFailure) ??
      roster?.subjects[0]
    if (!tough) return

    const total = (roster?.regularStudents.length ?? 28) + Math.min(roster?.retakerStudents.length ?? 0, 6)
    const pctBase = tough.isHighFailure ? 28 + (idx % 5) * 6 : 12 + (idx % 4) * 5
    const failed = Math.min(total, Math.max(1, Math.round((total * pctBase) / 100)))
    const percentage = total > 0 ? Number(((failed * 100) / total).toFixed(2)) : 0
    const reportingMonth = period.studentMonths[idx % period.studentMonths.length] ?? period.defaultMonth
    const entrega = getEntregaForMonth(periodoId, reportingMonth)
    const retakersCount = roster?.retakerStudents.length ?? 0

    items.push({
      id: `fail-${periodoId}-${tutor.clave}`,
      periodoId,
      entregaNumero: entrega,
      docenteClave: tutor.clave,
      docenteName: `${tutor.fullName} (${tutor.careerName})`,
      claveMateria: tough.code,
      subjectName: tough.name,
      grupo: tutor.groupName,
      reportingMonth,
      totalStudents: total,
      failedStudents: failed,
      failurePercentage: percentage,
      failedUnits: percentage >= 30 ? 'I, II, III' : 'I',
      riskLevel: computeRiskLevel(percentage),
      preventiveActions:
        retakersCount > 0
          ? `Asesorías de seguimiento en ${tutor.careerName} (${retakersCount} recursadores en cohorte).`
          : `Seguimiento grupal e individual en ${tutor.careerName}.`,
      requiresIntervention: percentage > 30,
      createdAt: new Date(Date.now() - (idx + 1) * 86_400_000).toISOString(),
    })
  })

  return items
}

function getMockFailures(periodoId?: number): FailureReportItem[] {
  if (!isDemoSeedEnabled()) return []
  const existing = loadJson<FailureReportItem[] | null>(MOCK_FAILURES_KEY, null)
  const targetPeriod = periodoId ?? DEFAULT_ACTIVE_PERIOD_ID
  if (existing && Array.isArray(existing)) {
    const hasForPeriod = existing.some((f) => f.periodoId === targetPeriod)
    if (hasForPeriod) return existing
    const generated = buildSeedFailuresForPeriod(targetPeriod)
    const merged = [...generated, ...existing]
    saveJson(MOCK_FAILURES_KEY, merged)
    return merged
  }
  const initial = buildSeedFailuresForPeriod(targetPeriod)
  saveJson(MOCK_FAILURES_KEY, initial)
  return initial
}

function computeMockReadiness(periodoId: number): FinalReportReadiness {
  const scope = resolveCurrentMetricsScope(periodoId)
  const complianceStore = loadJson<Record<string, DeliverableTask[]>>(
    MOCK_COMPLIANCE_TASKS_KEY,
    {},
  )
  let periodTasks = complianceStore[String(periodoId)] ?? []
  if (scope.mode === 'tutor' && scope.tutorClave) {
    periodTasks = periodTasks.filter((t) => t.docenteClave === scope.tutorClave)
  }
  const mandatoryTasks = periodTasks.filter((t) => !t.opcional && t.entregaNumero !== 5)

  if (mandatoryTasks.length > 0) {
    const totalExpected = mandatoryTasks.length
    const completed = mandatoryTasks.filter(
      (t) => t.status === 'OnTime' || t.status === 'Late',
    ).length
    const totalTutors = new Set(mandatoryTasks.map((t) => t.docenteClave)).size
    const percentage = totalExpected > 0 ? Number(((completed * 100) / totalExpected).toFixed(2)) : 0
    return {
      periodoId,
      totalTutors,
      completedDeliveries: completed,
      totalExpectedDeliveries: totalExpected,
      compliancePercentage: percentage,
      requiredThresholdPercentage: 90,
      canGenerateFinalReport: scope.mode === 'global' && percentage >= 90,
    }
  }

  if (scope.mode === 'tutor') {
    return {
      periodoId,
      totalTutors: 1,
      completedDeliveries: 0,
      totalExpectedDeliveries: 17,
      compliancePercentage: 0,
      requiredThresholdPercentage: 90,
      canGenerateFinalReport: false,
    }
  }

  const completed = isSecondTerm(periodoId) ? 6 : 9
  const totalExpected = 10
  const percentage = Number(((completed * 100) / totalExpected).toFixed(2))
  return {
    periodoId,
    totalTutors: 20,
    completedDeliveries: completed,
    totalExpectedDeliveries: totalExpected,
    compliancePercentage: percentage,
    requiredThresholdPercentage: 90,
    canGenerateFinalReport: percentage >= 90,
  }
}

function mapAreaTextToCode(raw: string | undefined | null): string | null {
  const norm = String(raw ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toUpperCase()
    .trim()
  if (!norm) return null
  if (norm === 'SP' || norm.includes('PSICOL') || norm === 'PSYCHOLOGY') return 'SP'
  if (norm === 'SS' || norm.includes('SALUD') || norm.includes('ENFERM') || norm === 'NURSING') return 'SS'
  if (norm === 'AD' || norm.includes('DEPORT')) return 'AD'
  if (norm === 'BM' || norm.includes('MANUT')) return 'BM'
  if (norm === 'BT' || norm.includes('TRANSP')) return 'BT'
  if (norm === 'BA' || norm.includes('ALIMENT')) return 'BA'
  if (norm === 'APAA' || norm.includes('TUTOR') || norm.includes('DESEMP') || norm === 'PERFORMANCE' || norm === 'TUTORING') return 'APAA'
  if (norm === 'AA' || norm.includes('ACADEM') || norm.includes('ASESOR') || norm === 'ACADEMIC') return 'AA'
  if (norm === 'AS' || norm.includes('SOCIAL') || norm.includes('ASIST') || norm === 'SOCIALWORK') return 'AS'
  return null
}

function getEntregaForMonth(periodoId: number, month: number): EntregaNumero {
  const period = resolveAcademicPeriodById(periodoId)
  const found = period.reports.find((r) => r.fixedMonth === month)
  return found ? found.entregaNumero : 4
}

function computeMockReportsAnalytics(
  filters: Pick<MetricsFilters, 'periodoId' | 'entregaNumero' | 'month'>,
): ReportsMetricsAnalytics {
  const period = resolveAcademicPeriodById(filters.periodoId)
  const scope = resolveCurrentMetricsScope(filters.periodoId)
  const isTutorScoped = scope.mode === 'tutor' && Boolean(scope.tutorClave)
  const effectiveEntrega =
    isTutorScoped && filters.entregaNumero === 5 ? undefined : filters.entregaNumero

  const complianceStore = loadJson<Record<string, DeliverableTask[]>>(MOCK_COMPLIANCE_TASKS_KEY, {})
  let periodTasks = complianceStore[String(filters.periodoId)] ?? []
  let failures = getMockFailures(filters.periodoId).filter((f) => f.periodoId === filters.periodoId)
  let referrals = loadJson<Referral[]>(MOCK_REFERRALS_KEY, []).filter(
    (r) => !r.isDeleted && r.periodoId === filters.periodoId,
  )

  // Aislamiento estricto por rol Tutor: únicamente datos de su grupo tutorado
  if (isTutorScoped && scope.tutorClave) {
    periodTasks = periodTasks.filter(
      (t) => t.docenteClave === scope.tutorClave && t.entregaNumero !== 5,
    )
    failures = failures.filter((f) => f.docenteClave === scope.tutorClave)
    referrals = referrals.filter((r) => r.tutorClave === scope.tutorClave)
  }

  const unitTrackingMap = loadJson<Record<string, UnitFailureTrackingPayload>>(
    MOCK_UNIT_TRACKING_KEY,
    {},
  )
  const trackingKey =
    isTutorScoped && scope.tutorClave
      ? `${filters.periodoId}:${scope.tutorClave}`
      : String(filters.periodoId)
  const unitTracking = unitTrackingMap[trackingKey]
  const workbooksMap = getMockWorkbooksMap()
  const semestralWb = isTutorScoped
    ? undefined
    : workbooksMap[`ReporteSemestralCoordinador-${filters.periodoId}`]

  // Acumuladores por mes dentro del semestre
  const monthBuckets = new Map<
    number,
    {
      failureSamples: number[]
      totalStudents: number
      failedStudents: number
      referredStudents: number
      sources: Set<string>
    }
  >()

  for (const m of period.reportingMonths) {
    monthBuckets.set(m, {
      failureSamples: [],
      totalStudents: 0,
      failedStudents: 0,
      referredStudents: 0,
      sources: new Set(),
    })
  }

  // Acumulador por área canalizada (códigos TecNM)
  const areaCounts: Record<string, number> = Object.fromEntries(
    TECNM_REFERRAL_AREAS.map((a) => [a.code, 0]),
  )

  const contributingDeliveries = new Set<EntregaNumero>()

  // 1) Insumos desde las 4 entregas de Compliance
  for (const task of periodTasks) {
    const entrega: EntregaNumero = task.entregaNumero ?? 1
    if (filters.entregaNumero && entrega !== filters.entregaNumero) continue
    const targetMonth = task.reportingMonth ?? period.defaultMonth
    const bucket = monthBuckets.get(targetMonth)

    // Anexo 19-A (Entregas 1, 2, 3)
    if (task.formatKey === 'Anexo19AMensual') {
      const students = Array.isArray(task.formPayload?.students)
        ? (task.formPayload.students as Record<string, unknown>[])
        : []
      let taskReferred = 0
      for (const s of students) {
        const count = Number(s.referredCount ?? 0)
        if (Number.isFinite(count) && count > 0) {
          taskReferred += count
          const code = mapAreaTextToCode(String(s.referredArea ?? ''))
          if (code) areaCounts[code] = (areaCounts[code] ?? 0) + count
        }
      }
      if (taskReferred > 0 && bucket) {
        bucket.referredStudents += taskReferred
        bucket.totalStudents += Math.max(students.filter((s) => String(s.studentName ?? '').trim()).length, 25)
        bucket.sources.add(`E${entrega}-Anexo19A`)
        contributingDeliveries.add(entrega)
      }
    }

    // Seguimiento Mensual (Índice de reprobación y Anexo 19-A en libro mensual)
    if (task.formatKey === 'SeguimientoMensual' && task.formPayload?.tabs) {
      const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
      const reprobTab = tabs.seguimiento_ind_reprob
      if (reprobTab && Array.isArray(reprobTab.rows) && bucket) {
        for (const r of reprobTab.rows as Record<string, unknown>[]) {
          const enrolled = Number(r.enrolled ?? 0)
          const failed = Number(r.failed ?? 0)
          if (enrolled > 0 && failed >= 0) {
            bucket.totalStudents += enrolled
            bucket.failedStudents += Math.min(failed, enrolled)
            bucket.failureSamples.push(Number(((Math.min(failed, enrolled) * 100) / enrolled).toFixed(1)))
            bucket.sources.add(`E${entrega}-IndReprob`)
            contributingDeliveries.add(entrega)
          }
        }
      }
      const tab19a = tabs.anexo_19a_mensual_tutor
      if (tab19a && Array.isArray(tab19a.rows) && bucket) {
        for (const r of tab19a.rows as Record<string, unknown>[]) {
          const count = Number(r.referredCount ?? 0)
          if (Number.isFinite(count) && count > 0) {
            bucket.referredStudents += count
            const code = mapAreaTextToCode(String(r.referredArea ?? ''))
            if (code) areaCounts[code] = (areaCounts[code] ?? 0) + count
            bucket.sources.add(`E${entrega}-Mensual19A`)
            contributingDeliveries.add(entrega)
          }
        }
      }
    }

    // Cuarta entrega (Seguimiento Final: resultados_indice_reprob + anexo_19_reporte_semestral + informe_final_tutores)
    if (task.formatKey === 'SeguimientoFinal' && task.formPayload?.tabs) {
      const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
      const finalReport = period.reports.find((r) => r.entregaNumero === 4)
      const finalMonth = finalReport?.fixedMonth ?? period.defaultMonth
      const finalBucket = monthBuckets.get(finalMonth)

      const reprobFinal = tabs.resultados_indice_reprob
      if (reprobFinal && Array.isArray(reprobFinal.rows) && finalBucket) {
        for (const r of reprobFinal.rows as Record<string, unknown>[]) {
          const units = Array.isArray(r.units) ? r.units : []
          const nums = units
            .map((u) => Number(String(u ?? '').trim()))
            .filter((n) => Number.isFinite(n) && n >= 0 && n <= 100)
          if (nums.length > 0) {
            const avg = nums.reduce((a, b) => a + b, 0) / nums.length
            finalBucket.failureSamples.push(Number(avg.toFixed(1)))
            finalBucket.sources.add('E4-ResultadosReprob')
            contributingDeliveries.add(4)
          }
        }
      }

      const informe = tabs.informe_final_tutores
      if (informe && finalBucket) {
        const total = Number(informe.totalStudents ?? 0)
        const failed = Number(informe.failedCount ?? 0)
        if (total > 0 && failed >= 0) {
          finalBucket.totalStudents += total
          finalBucket.failedStudents += Math.min(failed, total)
          finalBucket.failureSamples.push(Number(((Math.min(failed, total) * 100) / total).toFixed(1)))
          finalBucket.sources.add('E4-InformeFinal')
          contributingDeliveries.add(4)
        }
      }

      const tab19Final = tabs.anexo_19_reporte_semestral
      if (tab19Final && Array.isArray(tab19Final.rows) && finalBucket) {
        for (const r of tab19Final.rows as Record<string, unknown>[]) {
          const count = Number(r.referredCount ?? 0)
          if (Number.isFinite(count) && count > 0) {
            finalBucket.referredStudents += count
            const code = mapAreaTextToCode(String(r.referredArea ?? ''))
            if (code) areaCounts[code] = (areaCounts[code] ?? 0) + count
            finalBucket.sources.add('E4-Anexo19Final')
            contributingDeliveries.add(4)
          }
        }
      }
    }
  }

  // 2) Reportes de reprobación capturados en Metrics
  for (const item of failures) {
    const entrega = item.entregaNumero ?? getEntregaForMonth(filters.periodoId, item.reportingMonth)
    if (filters.entregaNumero && entrega !== filters.entregaNumero) continue
    const bucket = monthBuckets.get(item.reportingMonth)
    if (!bucket) continue
    bucket.totalStudents += item.totalStudents
    bucket.failedStudents += item.failedStudents
    bucket.failureSamples.push(item.failurePercentage)
    bucket.sources.add('Metrics-FailureReport')
    contributingDeliveries.add(entrega)
  }

  // 3) Seguimiento por unidad I–VIII (alimenta mes de cierre del reporte actual o final)
  if (unitTracking?.rows?.length) {
    const unitVals: number[] = []
    for (const row of unitTracking.rows) {
      for (const u of row.units) {
        const clean = String(u ?? '').trim()
        if (!clean) continue
        const n = Number(clean)
        if (Number.isFinite(n) && n >= 0 && n <= 100) unitVals.push(n)
      }
    }
    if (unitVals.length > 0 && (!filters.entregaNumero || filters.entregaNumero === 4)) {
      const avgUnit = Number((unitVals.reduce((a, b) => a + b, 0) / unitVals.length).toFixed(1))
      const closingMonth = period.reportingMonths[period.reportingMonths.length - 1]
      const closingBucket = monthBuckets.get(closingMonth)
      if (closingBucket) {
        closingBucket.failureSamples.push(avgUnit)
        closingBucket.sources.add('Metrics-Units')
      }
    }
  }

  // 4) Canalizaciones directas del módulo Referrals
  for (const refItem of referrals) {
    const createdDate = new Date(refItem.createdAt)
    const refMonth = Number.isNaN(createdDate.getTime())
      ? period.defaultMonth
      : createdDate.getMonth() + 1
    const mappedMonth = period.reportingMonths.includes(refMonth)
      ? refMonth
      : period.reportingMonths[0]
    const entrega = getEntregaForMonth(filters.periodoId, mappedMonth)
    if (filters.entregaNumero && entrega !== filters.entregaNumero) continue
    const bucket = monthBuckets.get(mappedMonth)
    if (bucket) {
      bucket.referredStudents += 1
      bucket.sources.add('Referrals')
    }
    const code = mapAreaTextToCode(refItem.supportArea)
    if (code) areaCounts[code] = (areaCounts[code] ?? 0) + 1
  }

  // 5) Reporte Semestral del Coordinador (hoja1) si ya capturó conteos por área
  if (semestralWb && (!filters.entregaNumero || filters.entregaNumero === 4)) {
    const hoja1 = semestralWb.tabs.find((t) => t.tabKey === 'hoja1')
    const rows = Array.isArray(hoja1?.tabPayload?.programRows)
      ? (hoja1!.tabPayload.programRows as Record<string, unknown>[])
      : []
    for (const r of rows) {
      for (const area of TECNM_REFERRAL_AREAS) {
        const v = Number(r[area.code.toLowerCase()] ?? r[area.code] ?? 0)
        if (Number.isFinite(v) && v > 0) {
          areaCounts[area.code] = (areaCounts[area.code] ?? 0) + v
        }
      }
    }
  }

  // Base de referencia institucional por mes de los 4 informes cuando aún no hay captura manual suficiente
  const baselineFailureByIdx = [18.4, 24.6, 31.2, 34.8, 28.5, 22.1]
  const baselineReferralByIdx = [11.2, 16.5, 22.8, 26.4, 21.0, 17.6]
  const baselineAreas: Record<string, number> = {
    SP: 24,
    AA: 28,
    APAA: 19,
    AS: 14,
    SS: 9,
    BM: 7,
    BT: 5,
    BA: 4,
    AD: 3,
  }

  const hasCapturedReferrals = Object.values(areaCounts).reduce((a, b) => a + b, 0) > 0
  if (!hasCapturedReferrals && !isTutorScoped && isDemoSeedEnabled()) {
    for (const [k, v] of Object.entries(baselineAreas)) {
      const factor = filters.month ? 0.25 : effectiveEntrega ? 0.35 : 1
      areaCounts[k] = Math.max(1, Math.round(v * factor))
    }
  }

  const allowedMonths = getMonthsForEntrega(filters.periodoId, effectiveEntrega)
  const visibleMonths = isTutorScoped
    ? period.reports.filter((r) => !r.coordinatorOnly).map((r) => r.fixedMonth)
    : period.reportingMonths

  const monthlySeries: MonthlyComparisonPoint[] = visibleMonths
    .map((m, idx) => {
      const entrega = getEntregaForMonth(filters.periodoId, m)
      const win = period.reports.find((r) => r.entregaNumero === entrega) ?? period.reports[0]
      const bucket = monthBuckets.get(m)!

      const computedFailure =
        bucket.failureSamples.length > 0
          ? Number(
              (
                bucket.failureSamples.reduce((a, b) => a + b, 0) / bucket.failureSamples.length
              ).toFixed(1),
            )
          : isTutorScoped || !isDemoSeedEnabled()
            ? 0
            : (baselineFailureByIdx[idx] ?? 20)

      const baseStudents =
        bucket.totalStudents > 0 ? bucket.totalStudents : isTutorScoped ? 0 : 120
      const computedReferral =
        bucket.referredStudents > 0 && baseStudents > 0
          ? Number(Math.min(100, (bucket.referredStudents * 100) / baseStudents).toFixed(1))
          : isTutorScoped || !isDemoSeedEnabled()
            ? 0
            : (baselineReferralByIdx[idx] ?? 15)

      return {
        month: m,
        monthLabel: getMonthName(m),
        shortLabel: getShortMonthName(m),
        entregaNumero: effectiveEntrega ?? entrega,
        reportLabel: win.reportLabel,
        failurePercentage: computedFailure,
        referralPercentage: computedReferral,
        totalStudents: baseStudents,
        failedStudents:
          bucket.failedStudents > 0
            ? bucket.failedStudents
            : Math.round((baseStudents * computedFailure) / 100),
        referredStudents:
          bucket.referredStudents > 0
            ? bucket.referredStudents
            : Math.round((baseStudents * computedReferral) / 100),
        sourcesCount: bucket.sources.size,
      }
    })
    .filter((pt) => allowedMonths.includes(pt.month))
    .filter((pt) => (filters.month ? pt.month === filters.month : true))

  const totalReferrals = Object.values(areaCounts).reduce((a, b) => a + b, 0)
  const referralAreas: ReferralAreaMetric[] = TECNM_REFERRAL_AREAS.map((area) => {
    const count = areaCounts[area.code] ?? 0
    const percentage =
      totalReferrals > 0 ? Number(((count * 100) / totalReferrals).toFixed(1)) : 0
    return {
      areaCode: area.code,
      areaLabel: area.label,
      count,
      percentage,
    }
  }).sort((a, b) => b.percentage - a.percentage || b.count - a.count)

  const nonZeroMonths = monthlySeries.filter((p) => p.sourcesCount > 0 || !isTutorScoped)
  const avgBase = nonZeroMonths.length > 0 ? nonZeroMonths : monthlySeries
  const avgFailure =
    avgBase.length > 0
      ? Number((avgBase.reduce((acc, p) => acc + p.failurePercentage, 0) / avgBase.length).toFixed(1))
      : 0
  const avgReferral =
    avgBase.length > 0
      ? Number((avgBase.reduce((acc, p) => acc + p.referralPercentage, 0) / avgBase.length).toFixed(1))
      : 0

  return {
    periodoId: filters.periodoId,
    periodLabel: period.label,
    entregaNumero: effectiveEntrega,
    month: filters.month,
    scope,
    contributingReportsCount: contributingDeliveries.size,
    monthlySeries,
    referralAreas,
    averageFailurePercentage: avgFailure,
    averageReferralPercentage: avgReferral,
    totalReferrals,
  }
}

function buildDefaultWorkbook(
  formatKey: CoordinatorFormatKey,
  periodoId: number,
): CoordinatorWorkbook {
  const readiness = computeMockReadiness(periodoId)

  if (formatKey === 'ReporteSemestralCoordinador') {
    return {
      id: `wb-reporte-semestral-${periodoId}`,
      periodoId,
      formatKey,
      title: 'Reporte Semestral del Coordinador Institucional de Tutoría',
      templateFileName: 'REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx',
      status: readiness.canGenerateFinalReport ? 'Ready' : 'Draft',
      compliancePercentage: readiness.compliancePercentage,
      rowVersion: 1,
      tabs: [
        {
          tabKey: 'hoja1',
          label: 'hoja1 — Concentrado General',
          excelSheetName: 'hoja1',
          isCompleted: false,
          rowVersion: 1,
          prefilledData: {
            plantel: 'TecNM Campus Monclova',
            periodo_id: periodoId,
            total_tutores: readiness.totalTutors,
            porcentaje_cumplimiento: `${readiness.compliancePercentage}%`,
          },
          tabPayload: {
            totalAttendedStudents: 0,
            totalReferrals: 0,
            summaryNotes: '',
          },
        },
        {
          tabKey: 'hoja2',
          label: 'hoja2 — Indicadores y Evidencias',
          excelSheetName: 'hoja2',
          isCompleted: false,
          rowVersion: 1,
          prefilledData: {
            periodo_id: periodoId,
            umbral_requerido: '90% (9 de 10 entregas)',
          },
          tabPayload: {
            highRiskSubjectsCount: 0,
            interventionActions: '',
            summaryNotes: '',
          },
        },
      ],
    }
  }

  return {
    id: `wb-matriz-control-${periodoId}`,
    periodoId,
    formatKey,
    title: 'Matriz de Control de Coordinación',
    templateFileName: 'tutores a-d 2026.xlsx',
    status: 'Draft',
    compliancePercentage: readiness.compliancePercentage,
    rowVersion: 1,
    tabs: [
      {
        tabKey: 'actividades',
        label: 'actividades',
        excelSheetName: 'actividades',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: 'actividades' },
        tabPayload: { completedActivities: 0, summaryNotes: '' },
      },
      {
        tabKey: 'asesores',
        label: 'asesores',
        excelSheetName: 'asesores',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: 'asesores' },
        tabPayload: { activeAdvisors: 0, summaryNotes: '' },
      },
      {
        tabKey: 'primero_y_tercero',
        label: '1º y 3º',
        excelSheetName: '1º y 3º',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: '1º y 3º' },
        tabPayload: { groupsMonitored: 0, summaryNotes: '' },
      },
      {
        tabKey: 'quinto_y_septimo',
        label: '5º y 7º',
        excelSheetName: '5º y 7º',
        isCompleted: false,
        rowVersion: 1,
        prefilledData: { periodo_id: periodoId, hoja_excel: '5º y 7º' },
        tabPayload: { groupsMonitored: 0, summaryNotes: '' },
      },
    ],
  }
}

function getMockWorkbooksMap(): Record<string, CoordinatorWorkbook> {
  return loadJson<Record<string, CoordinatorWorkbook>>(MOCK_WORKBOOKS_KEY, {})
}

export const metricsApi = {
  async getReadiness(periodoId: number): Promise<FinalReportReadiness> {
    try {
      const { data } = await http.get<FinalReportReadiness>('/metrics/readiness', {
        params: { periodoId },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      return computeMockReadiness(periodoId)
    }
  },

  async getReportsAnalytics(
    filters: Pick<MetricsFilters, 'periodoId' | 'entregaNumero' | 'month'>,
  ): Promise<ReportsMetricsAnalytics> {
    const scope = resolveCurrentMetricsScope(filters.periodoId)
    const safeFilters =
      scope.mode === 'tutor' && filters.entregaNumero === 5
        ? { ...filters, entregaNumero: undefined }
        : filters
    try {
      const { data } = await http.get<ReportsMetricsAnalytics>('/metrics/analytics/reports', {
        params: safeFilters,
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      if (isDemoSeedEnabled()) {
        const complianceStore = loadJson<Record<string, DeliverableTask[]>>(MOCK_COMPLIANCE_TASKS_KEY, {})
        if (!complianceStore[String(safeFilters.periodoId)]?.length) {
          if (scope.mode === 'tutor' && scope.tutorClave) {
            await complianceApi
              .getDeliverables(scope.tutorClave, safeFilters.periodoId, 1, 50)
              .catch(() => undefined)
          } else {
            await complianceApi
              .getDocenteSummaries({ periodoId: safeFilters.periodoId }, 1, 20)
              .catch(() => undefined)
          }
        }
      }
      return computeMockReportsAnalytics(safeFilters)
    }
  },

  async getFailureReports(
    filters: MetricsFilters,
    page = 1,
    limit = 10,
  ): Promise<PaginatedFailureReports> {
    const scope = resolveCurrentMetricsScope(filters.periodoId)
    const safeFilters: MetricsFilters =
      scope.mode === 'tutor' && filters.entregaNumero === 5
        ? { ...filters, entregaNumero: undefined }
        : filters
    try {
      const { data } = await http.get<PaginatedFailureReports>('/metrics/failures', {
        params: { ...safeFilters, page, limit },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      let items = getMockFailures(safeFilters.periodoId).filter(
        (f) => f.periodoId === safeFilters.periodoId,
      )
      if (scope.mode === 'tutor' && scope.tutorClave) {
        items = items.filter((f) => f.docenteClave === scope.tutorClave)
      }
      if (safeFilters.entregaNumero) {
        const months = getMonthsForEntrega(safeFilters.periodoId, safeFilters.entregaNumero)
        items = items.filter(
          (f) => f.entregaNumero === safeFilters.entregaNumero || months.includes(f.reportingMonth),
        )
      }
      if (safeFilters.month) items = items.filter((f) => f.reportingMonth === safeFilters.month)
      if (safeFilters.riskLevel) items = items.filter((f) => f.riskLevel === safeFilters.riskLevel)
      if (safeFilters.search?.trim()) {
        const normalizeText = (v: string) =>
          v.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
        const q = normalizeText(safeFilters.search.trim())
        items = items.filter(
          (f) =>
            normalizeText(f.claveMateria).includes(q) ||
            normalizeText(f.subjectName ?? '').includes(q) ||
            normalizeText(f.grupo).includes(q) ||
            (scope.mode === 'global' &&
              (normalizeText(f.docenteName ?? '').includes(q) ||
                normalizeText(f.docenteClave).includes(q))),
        )
      }
      const total = items.length
      const start = (page - 1) * limit
      return { data: items.slice(start, start + limit), page, limit, total }
    }
  },

  async createFailureReport(
    payload: CreateFailureReportRequest,
    currentUser?: { username: string; name: string },
  ): Promise<FailureReportItem> {
    try {
      const { data } = await http.post<FailureReportItem>('/metrics/failures', payload)
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const percentage =
        payload.totalStudents > 0
          ? Number(((payload.failedStudents * 100) / payload.totalStudents).toFixed(2))
          : 0
      const created: FailureReportItem = {
        id: `fail-${Date.now()}`,
        periodoId: payload.periodoId,
        docenteClave:
          currentUser?.username === 'usuario'
            ? 'D0001'
            : currentUser?.username === 'usuario2'
              ? 'D0002'
              : (currentUser?.username ?? 'D0001'),
        docenteName: currentUser?.name ?? 'Docente Tutor',
        claveMateria: payload.claveMateria.trim().toUpperCase(),
        subjectName: payload.subjectName?.trim() || payload.claveMateria.trim().toUpperCase(),
        grupo: payload.grupo.trim().toUpperCase(),
        reportingMonth: payload.reportingMonth,
        totalStudents: payload.totalStudents,
        failedStudents: payload.failedStudents,
        failurePercentage: percentage,
        failedUnits: payload.failedUnits?.trim() || undefined,
        riskLevel: computeRiskLevel(percentage),
        preventiveActions: payload.preventiveActions?.trim() || undefined,
        requiresIntervention: percentage > 30,
        createdAt: new Date().toISOString(),
      }
      const existing = getMockFailures()
      existing.unshift(created)
      saveJson(MOCK_FAILURES_KEY, existing)
      return created
    }
  },

  async importUnitResults(periodoId: number, file: File): Promise<UnitResultsImportResponse> {
    const formData = new FormData()
    formData.append('periodoId', String(periodoId))
    formData.append('file', file)

    try {
      const { data } = await http.post<UnitResultsImportResponse>(
        '/metrics/imports/unit-results',
        formData,
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const now = new Date().toISOString()
      const reportingMonth = isSecondTerm(periodoId) ? 11 : 5
      const importedSamples: FailureReportItem[] = [
        {
          id: `imp-unit-1-p${periodoId}`,
          periodoId,
          docenteClave: 'D0001',
          docenteName: 'Ing. Carlos Alberto Mendoza Gómez',
          claveMateria: 'ACF-0902',
          subjectName: 'Cálculo Integral (Insumo FINAL.xls)',
          grupo: '2A',
          reportingMonth,
          totalStudents: 34,
          failedStudents: 16,
          failurePercentage: 47.06,
          failedUnits: 'II, III, IV',
          riskLevel: 'Critical',
          preventiveActions: 'Contraste automático Resultados-por-unidad FINAL.xls — canalizar a asesoría.',
          requiresIntervention: true,
          createdAt: now,
        },
        {
          id: `imp-unit-2-p${periodoId}`,
          periodoId,
          docenteClave: 'D0002',
          docenteName: 'M.C. Laura Elena Sánchez Morales',
          claveMateria: 'AEF-1041',
          subjectName: 'Matemáticas Discretas (Insumo FINAL.xls)',
          grupo: '1B',
          reportingMonth,
          totalStudents: 32,
          failedStudents: 11,
          failurePercentage: 34.38,
          failedUnits: 'I, III',
          riskLevel: 'High',
          preventiveActions: 'Seguimiento grupal e individual por índice > 30%.',
          requiresIntervention: true,
          createdAt: now,
        },
      ]
      const existing = getMockFailures().filter(
        (item) => !importedSamples.some((sample) => sample.id === item.id),
      )
      saveJson(MOCK_FAILURES_KEY, [...importedSamples, ...existing])

      const result: UnitResultsImportResponse = {
        importId: `imp-${Date.now()}`,
        periodoId,
        fileName: file.name,
        importedRows: importedSamples.length,
        highRiskSubjects: importedSamples.filter((s) => s.requiresIntervention).length,
        importedAt: now,
      }
      const history = loadJson<UnitResultsImportResponse[]>(MOCK_IMPORTS_KEY, [])
      history.unshift(result)
      saveJson(MOCK_IMPORTS_KEY, history.slice(0, 10))
      return result
    }
  },

  getLatestUnitImport(periodoId: number): UnitResultsImportResponse | null {
    const history = loadJson<UnitResultsImportResponse[]>(MOCK_IMPORTS_KEY, [])
    return history.find((h) => h.periodoId === periodoId) ?? null
  },

  async getUnitFailureTracking(periodoId: number): Promise<UnitFailureTrackingPayload> {
    const scope = resolveCurrentMetricsScope(periodoId)
    try {
      const { data } = await http.get<UnitFailureTrackingPayload>('/metrics/unit-failure-tracking', {
        params: { periodoId },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = loadJson<Record<string, UnitFailureTrackingPayload>>(MOCK_UNIT_TRACKING_KEY, {})
      const key =
        scope.mode === 'tutor' && scope.tutorClave
          ? `${periodoId}:${scope.tutorClave}`
          : String(periodoId)
      if (!map[key]) {
        if (scope.mode === 'tutor' && scope.tutorClave) {
          const roster = isDemoSeedEnabled()
            ? getTutorRosterContext(periodoId, scope.tutorClave)
            : null
          const subs = roster?.subjects.slice(0, 5) ?? []
          map[key] = {
            periodoId,
            tutorClave: scope.tutorClave,
            rows: subs.map((sub, idx) => ({
              id: `ut-${scope.tutorClave}-${idx + 1}-p${periodoId}`,
              subjectName: `${sub.name} (${roster!.tutor.careerCode} ${roster!.tutor.groupName})`,
              teacherName: roster!.tutor.fullName,
              units: sub.isHighFailure
                ? [String(26 + idx * 3), String(32 + idx * 2), '', '', '', '', '', '']
                : [String(12 + idx * 2), String(14 + idx), '', '', '', '', '', ''],
            })),
            comments: '',
          }
        } else {
          const tutors = isDemoSeedEnabled() ? getSeedTutorsForPeriod(periodoId).slice(0, 6) : []
          map[key] = {
            periodoId,
            rows: tutors.map((t, idx) => {
              const roster = getTutorRosterContext(periodoId, t.clave)
              const sub = roster?.subjects.find((s) => s.isHighFailure) ?? roster?.subjects[0]
              const u1 = String(18 + (idx % 4) * 6)
              const u2 = String(24 + (idx % 5) * 5.5)
              const u3 = String(20 + (idx % 4) * 7)
              return {
                id: `ut-${idx + 1}-p${periodoId}`,
                subjectName: sub ? `${sub.name} (${t.careerCode} ${t.groupName})` : `Asignatura ${idx + 1}`,
                teacherName: t.fullName,
                units: [u1, u2, u3, '', '', '', '', ''],
              }
            }),
            comments: '',
          }
        }
        saveJson(MOCK_UNIT_TRACKING_KEY, map)
      }
      return map[key]
    }
  },

  async saveUnitFailureTracking(
    payload: UnitFailureTrackingPayload,
  ): Promise<UnitFailureTrackingPayload> {
    const scope = resolveCurrentMetricsScope(payload.periodoId)
    try {
      const { data } = await http.put<UnitFailureTrackingPayload>(
        '/metrics/unit-failure-tracking',
        payload,
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = loadJson<Record<string, UnitFailureTrackingPayload>>(MOCK_UNIT_TRACKING_KEY, {})
      const key =
        scope.mode === 'tutor' && scope.tutorClave
          ? `${payload.periodoId}:${scope.tutorClave}`
          : String(payload.periodoId)
      const saved: UnitFailureTrackingPayload = {
        ...payload,
        tutorClave: scope.mode === 'tutor' ? scope.tutorClave : undefined,
        updatedAt: new Date().toISOString(),
      }
      map[key] = saved
      saveJson(MOCK_UNIT_TRACKING_KEY, map)
      return saved
    }
  },

  async getCoordinatorWorkbook(
    formatKey: CoordinatorFormatKey,
    periodoId: number,
    tabKey?: CoordinatorSheetKey,
  ): Promise<CoordinatorWorkbook> {
    assertCoordinatorAccess('consultar los libros oficiales de coordinación')
    try {
      const { data } = await http.get<CoordinatorWorkbook>(`/metrics/workbooks/${formatKey}`, {
        params: { periodoId, tabKey },
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = getMockWorkbooksMap()
      const key = `${formatKey}-${periodoId}`
      if (!map[key]) {
        map[key] = buildDefaultWorkbook(formatKey, periodoId)
        saveJson(MOCK_WORKBOOKS_KEY, map)
      }
      const readiness = computeMockReadiness(periodoId)
      map[key].compliancePercentage = readiness.compliancePercentage
      return { ...map[key] }
    }
  },

  async saveCoordinatorTab(
    workbookId: string,
    payload: SaveCoordinatorTabPayload,
  ): Promise<CoordinatorWorkbook> {
    assertCoordinatorAccess('guardar cambios en los libros de coordinación')
    try {
      const { data } = await http.put<CoordinatorWorkbook>(
        `/metrics/workbooks/${workbookId}/tabs`,
        payload,
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const map = getMockWorkbooksMap()
      const entryKey = Object.keys(map).find((k) => map[k].id === workbookId)
      if (!entryKey) {
        throw new Error('Libro de coordinación no encontrado.')
      }
      const wb = map[entryKey]
      const tab = wb.tabs.find((t) => t.tabKey === payload.tabKey)
      if (tab) {
        tab.tabPayload = { ...tab.tabPayload, ...payload.tabPayload }
        tab.isCompleted = Boolean(payload.markCompleted ?? tab.isCompleted)
        tab.rowVersion += 1
      }
      wb.rowVersion += 1
      wb.updatedAt = new Date().toISOString()
      saveJson(MOCK_WORKBOOKS_KEY, map)
      return { ...wb }
    }
  },

  async finalizeFinalReport(periodoId: number): Promise<CoordinatorWorkbook> {
    assertCoordinatorAccess('finalizar el Reporte Semestral del Coordinador')
    try {
      const { data } = await http.post<CoordinatorWorkbook>('/metrics/final-report/finalize', {
        periodoId,
      })
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      const readiness = computeMockReadiness(periodoId)
      if (!readiness.canGenerateFinalReport) {
        throw {
          response: {
            status: 409,
            data: {
              code: 'THRESHOLD_NOT_MET',
              message: `Umbral insuficiente (${readiness.compliancePercentage}%). Se requiere al menos 90% (9 de 10 entregas).`,
            },
          },
        }
      }
      const map = getMockWorkbooksMap()
      const key = `ReporteSemestralCoordinador-${periodoId}`
      if (!map[key]) {
        map[key] = buildDefaultWorkbook('ReporteSemestralCoordinador', periodoId)
      }
      map[key].status = 'Finalized'
      map[key].finalizedAt = new Date().toISOString()
      map[key].rowVersion += 1
      saveJson(MOCK_WORKBOOKS_KEY, map)
      return { ...map[key] }
    }
  },

  async previewWorkbook(
    workbookId: string,
    tabKey?: CoordinatorSheetKey,
    format: PreviewFormat = 'pdf',
  ): Promise<WorkbookPreviewResult> {
    assertCoordinatorAccess('previsualizar libros de coordinación')
    try {
      const { data } = await http.get<WorkbookPreviewResult>(
        `/metrics/workbooks/${workbookId}/preview`,
        { params: { tabKey, format } },
      )
      return data
    } catch (error) {
      if (shouldRethrowBusinessError(error)) throw error
      return {
        workbookId,
        tabKey,
        previewFormat: format,
        previewUrlOrContent: '',
        fileName: `${workbookId}${tabKey ? `_${tabKey}` : ''}.${format}`,
      }
    }
  },

  async exportWorkbook(workbookId: string, tabKey?: CoordinatorSheetKey): Promise<Blob> {
    assertCoordinatorAccess('exportar libros de coordinación')
    const { data } = await http.get<Blob>(`/metrics/workbooks/${workbookId}/export`, {
      params: { tabKey },
      responseType: 'blob',
    })
    return data
  },
}
