import { computed, onBeforeUnmount, onMounted, ref } from 'vue'

export type AcademicTerm = 1 | 2
export type AcademicPeriodStatus = 'finished' | 'active' | 'upcoming'
export type EntregaNumero = 1 | 2 | 3 | 4 | 5
export type TutorEntregaNumero = 1 | 2 | 3 | 4
export type SemesterParity = 'odd' | 'even'

export interface AcademicReportWindow {
  entregaNumero: EntregaNumero
  deliveryLabel: string
  reportLabel: string
  /** Mes fijo del informe (1..12) */
  fixedMonth: number
  fixedMonthLabel: string
  /** Año calendario correspondiente al mes fijo (ej. Enero del 5to informe de P2 es year + 1) */
  dueYear: number
  /** Último día válido del mes fijo (28, 29, 30 o 31) */
  maxDay: number
  /** Etiqueta visible de mes/periodo del informe (ej. "Febrero 2026", "Enero 2027") */
  bimesterLabel: string
  elaborationWindowLabel: string
  finalReportNote?: string
  /** True solo para el 5to informe (Informe final coordinación, no asignado a tutores) */
  coordinatorOnly?: boolean
  months: number[]
  defaultMonth: number
  startDate: Date
  endDate: Date
}

export type AcademicReportWindowOverride = Partial<
  Pick<
    AcademicReportWindow,
    | 'deliveryLabel'
    | 'reportLabel'
    | 'bimesterLabel'
    | 'elaborationWindowLabel'
    | 'finalReportNote'
    | 'months'
    | 'defaultMonth'
  >
> & {
  startDate?: Date | string
  endDate?: Date | string
}

export interface AcademicPeriodOverride {
  label?: string
  shortLabel?: string
  adminLabel?: string
  adminShortLabel?: string
  code?: string
  startDate?: Date | string
  endDate?: Date | string
  studentStartDate?: Date | string
  studentEndDate?: Date | string
  reportingMonths?: number[]
  studentMonths?: number[]
  defaultMonth?: number
  enabledSemesters?: number[]
  disabledSemesters?: number[]
  reports?: Partial<Record<EntregaNumero, AcademicReportWindowOverride>>
}

export interface AcademicPeriodInfo {
  /** Entero determinista YYYYT (ej. 20261 = Feb-Jun / Ene-Jun 2026, 20262 = Ago-Dic / Jul-Dic 2026) */
  id: number
  year: number
  term: AcademicTerm
  /** Etiqueta escolar visible del alumno (Febrero - Junio / Agosto - Diciembre) */
  label: string
  shortLabel: string
  /** Etiqueta administrativa / laboral (Enero - Junio / Julio - Diciembre) */
  adminLabel: string
  adminShortLabel: string
  /** Mes de inscripción/reinscripción y preparación docente/tutorial (1 = Enero, 7 = Julio) */
  preparationMonth: number
  preparationNote: string
  code: string
  /** Ventana administrativa/laboral completa */
  startDate: Date
  endDate: Date
  /** Ventana escolar efectiva del alumno */
  studentStartDate: Date
  studentEndDate: Date
  /** Meses fijos de reporte del periodo (Feb–Jun en P1; Sep–Dic + Ene en P2) */
  reportingMonths: number[]
  /** Meses escolares efectivos del alumno */
  studentMonths: number[]
  defaultMonth: number
  /** Paridad de semestres habilitados: pares (2,4,6,8) en Feb-Jun; impares (1,3,5,7,9) en Ago-Dic */
  semesterParity: SemesterParity
  semesterParityLabel: string
  enabledSemesters: number[]
  disabledSemesters: number[]
  /** Ventanas parametrizadas de los 5 informes del periodo (4 de tutor + 5to solo coordinación) */
  reports: AcademicReportWindow[]
}

const MONTH_LABELS: Record<number, string> = {
  1: 'Enero',
  2: 'Febrero',
  3: 'Marzo',
  4: 'Abril',
  5: 'Mayo',
  6: 'Junio',
  7: 'Julio',
  8: 'Agosto',
  9: 'Septiembre',
  10: 'Octubre',
  11: 'Noviembre',
  12: 'Diciembre',
}

const SHORT_MONTH_LABELS: Record<number, string> = {
  1: 'Ene',
  2: 'Feb',
  3: 'Mar',
  4: 'Abr',
  5: 'May',
  6: 'Jun',
  7: 'Jul',
  8: 'Ago',
  9: 'Sep',
  10: 'Oct',
  11: 'Nov',
  12: 'Dic',
}

const ODD_SEMESTERS = [1, 3, 5, 7, 9]
const EVEN_SEMESTERS = [2, 4, 6, 8]

const PERIOD_OVERRIDES_STORAGE_KEY = 'tecnm_academic_period_overrides_v1'
let runtimePeriodOverrides: Record<number, AcademicPeriodOverride> = {}

export function getDaysInMonth(year: number, month1Based: number): number {
  return new Date(year, month1Based, 0).getDate()
}

function loadStoredOverrides(): Record<number, AcademicPeriodOverride> {
  if (typeof window === 'undefined' || !window.localStorage) return {}
  try {
    const raw = window.localStorage.getItem(PERIOD_OVERRIDES_STORAGE_KEY)
    if (!raw) return {}
    const parsed = JSON.parse(raw) as Record<string, AcademicPeriodOverride>
    if (!parsed || typeof parsed !== 'object') return {}
    const normalized: Record<number, AcademicPeriodOverride> = {}
    for (const [key, val] of Object.entries(parsed)) {
      const id = Number(key)
      if (Number.isInteger(id) && val && typeof val === 'object') {
        normalized[id] = val
      }
    }
    return normalized
  } catch {
    return {}
  }
}

function toDateValue(input: Date | string | undefined, fallback: Date): Date {
  if (!input) return fallback
  if (input instanceof Date) return Number.isNaN(input.getTime()) ? fallback : input
  const parsed = new Date(input)
  return Number.isNaN(parsed.getTime()) ? fallback : parsed
}

function endOfMonthDate(year: number, month1Based: number): Date {
  return new Date(year, month1Based, 0, 23, 59, 59, 999)
}

function startOfMonthDate(year: number, month1Based: number): Date {
  return new Date(year, month1Based - 1, 1, 0, 0, 0, 0)
}

export function configureAcademicPeriodOverrides(
  overrides: Record<number, AcademicPeriodOverride>,
  persist = false,
): void {
  runtimePeriodOverrides = { ...runtimePeriodOverrides, ...overrides }
  if (persist && typeof window !== 'undefined' && window.localStorage) {
    try {
      window.localStorage.setItem(
        PERIOD_OVERRIDES_STORAGE_KEY,
        JSON.stringify(runtimePeriodOverrides),
      )
    } catch {
      // Ignorar errores de cuota
    }
  }
}

export function clearAcademicPeriodOverrides(persist = false): void {
  runtimePeriodOverrides = {}
  if (persist && typeof window !== 'undefined' && window.localStorage) {
    try {
      window.localStorage.removeItem(PERIOD_OVERRIDES_STORAGE_KEY)
    } catch {
      // Ignorar errores de almacenamiento
    }
  }
}

export function getAcademicPeriodOverride(periodoId: number): AcademicPeriodOverride | undefined {
  const stored = loadStoredOverrides()
  const fromStorage = stored[periodoId]
  const fromRuntime = runtimePeriodOverrides[periodoId]
  if (!fromStorage && !fromRuntime) return undefined
  return {
    ...fromStorage,
    ...fromRuntime,
    reports: {
      ...(fromStorage?.reports ?? {}),
      ...(fromRuntime?.reports ?? {}),
    },
  }
}

export function encodePeriodoId(year: number, term: AcademicTerm): number {
  return year * 10 + term
}

function makeFixedMonthReport(
  entregaNumero: EntregaNumero,
  deliveryLabel: string,
  reportLabel: string,
  dueYear: number,
  fixedMonth: number,
  options?: { finalReportNote?: string; coordinatorOnly?: boolean },
): AcademicReportWindow {
  const fixedMonthLabel = MONTH_LABELS[fixedMonth] ?? `Mes ${fixedMonth}`
  const maxDay = getDaysInMonth(dueYear, fixedMonth)
  return {
    entregaNumero,
    deliveryLabel,
    reportLabel,
    fixedMonth,
    fixedMonthLabel,
    dueYear,
    maxDay,
    bimesterLabel: `${fixedMonthLabel} ${dueYear}`,
    elaborationWindowLabel: `Mes fijo de entrega: ${fixedMonthLabel} ${dueYear} (día asignado por coordinación, 1–${maxDay})`,
    finalReportNote: options?.finalReportNote,
    coordinatorOnly: Boolean(options?.coordinatorOnly),
    months: [fixedMonth],
    defaultMonth: fixedMonth,
    startDate: startOfMonthDate(dueYear, fixedMonth),
    endDate: endOfMonthDate(dueYear, fixedMonth),
  }
}

/**
 * Calendario oficial de 5 informes con mes fijo por periodo:
 * - P1 (Feb–Jun / Ene–Jun): Febrero (1°), Marzo (2°), Abril (3°), Mayo (4° Final tutor), Junio (5° Solo coordinación)
 * - P2 (Ago–Dic / Jul–Dic): Septiembre (1°), Octubre (2°), Noviembre (3°), Diciembre (4° Final tutor), Enero año+1 (5° Solo coordinación)
 */
function buildDefaultReportWindows(year: number, term: AcademicTerm): AcademicReportWindow[] {
  if (term === 1) {
    return [
      makeFixedMonthReport(1, 'Primera entrega', 'Primer informe', year, 2),
      makeFixedMonthReport(2, 'Segunda entrega', 'Segundo informe', year, 3),
      makeFixedMonthReport(3, 'Tercera entrega', 'Tercer informe', year, 4),
      makeFixedMonthReport(4, 'Cuarta entrega', 'Cuarto informe — Informe final', year, 5, {
        finalReportNote: `Cierre tutorial de tutores en Mayo ${year}.`,
      }),
      makeFixedMonthReport(5, 'Quinto informe', 'Informe final coordinación', year, 6, {
        coordinatorOnly: true,
        finalReportNote: `Exclusivo de Coordinación en Junio ${year} (no se asigna como entrega de tutor).`,
      }),
    ]
  }

  return [
    makeFixedMonthReport(1, 'Primera entrega', 'Primer informe', year, 9),
    makeFixedMonthReport(2, 'Segunda entrega', 'Segundo informe', year, 10),
    makeFixedMonthReport(3, 'Tercera entrega', 'Tercer informe', year, 11),
    makeFixedMonthReport(4, 'Cuarta entrega', 'Cuarto informe — Informe final', year, 12, {
      finalReportNote: `Cierre tutorial de tutores en Diciembre ${year}.`,
    }),
    makeFixedMonthReport(5, 'Quinto informe', 'Informe final coordinación', year + 1, 1, {
      coordinatorOnly: true,
      finalReportNote: `Exclusivo de Coordinación en Enero ${year + 1} (no se asigna como entrega de tutor).`,
    }),
  ]
}

function mergeReportWindows(
  defaults: AcademicReportWindow[],
  overrides?: Partial<Record<EntregaNumero, AcademicReportWindowOverride>>,
): AcademicReportWindow[] {
  if (!overrides) return defaults
  return defaults.map((base) => {
    const patch = overrides[base.entregaNumero]
    if (!patch) return base
    return {
      ...base,
      deliveryLabel: patch.deliveryLabel ?? base.deliveryLabel,
      reportLabel: patch.reportLabel ?? base.reportLabel,
      bimesterLabel: patch.bimesterLabel ?? base.bimesterLabel,
      elaborationWindowLabel: patch.elaborationWindowLabel ?? base.elaborationWindowLabel,
      finalReportNote: patch.finalReportNote ?? base.finalReportNote,
      months: patch.months?.length ? [...patch.months] : base.months,
      defaultMonth: patch.defaultMonth ?? base.defaultMonth,
      startDate: toDateValue(patch.startDate, base.startDate),
      endDate: toDateValue(patch.endDate, base.endDate),
    }
  })
}

export function buildAcademicPeriod(
  year: number,
  term: AcademicTerm,
  explicitOverride?: AcademicPeriodOverride,
): AcademicPeriodInfo {
  const id = encodePeriodoId(year, term)
  const shortYear = String(year).slice(-2)
  const override = explicitOverride ?? getAcademicPeriodOverride(id)

  const base: AcademicPeriodInfo =
    term === 1
      ? {
          id,
          year,
          term: 1,
          label: `Febrero - Junio ${year}`,
          shortLabel: `Feb - Jun ${year}`,
          adminLabel: `Enero - Junio ${year}`,
          adminShortLabel: `Ene - Jun ${year}`,
          preparationMonth: 1,
          preparationNote: `Enero ${year}: inscripción/reinscripción y preparación docente/tutorial.`,
          code: `FJ${shortYear}`,
          startDate: startOfMonthDate(year, 1),
          endDate: endOfMonthDate(year, 6),
          studentStartDate: startOfMonthDate(year, 2),
          studentEndDate: endOfMonthDate(year, 6),
          reportingMonths: [2, 3, 4, 5, 6],
          studentMonths: [2, 3, 4, 5, 6],
          defaultMonth: 5,
          semesterParity: 'even',
          semesterParityLabel: 'Semestres pares (2°, 4°, 6°, 8°)',
          enabledSemesters: [...EVEN_SEMESTERS],
          disabledSemesters: [...ODD_SEMESTERS],
          reports: buildDefaultReportWindows(year, 1),
        }
      : {
          id,
          year,
          term: 2,
          label: `Agosto - Diciembre ${year}`,
          shortLabel: `Ago - Dic ${year}`,
          adminLabel: `Julio - Diciembre ${year}`,
          adminShortLabel: `Jul - Dic ${year}`,
          preparationMonth: 7,
          preparationNote: `Julio ${year}: inscripción/reinscripción y preparación docente/tutorial.`,
          code: `AD${shortYear}`,
          startDate: startOfMonthDate(year, 7),
          endDate: endOfMonthDate(year, 12),
          studentStartDate: startOfMonthDate(year, 8),
          studentEndDate: endOfMonthDate(year, 12),
          reportingMonths: [9, 10, 11, 12, 1],
          studentMonths: [8, 9, 10, 11, 12],
          defaultMonth: 12,
          semesterParity: 'odd',
          semesterParityLabel: 'Semestres impares (1°, 3°, 5°, 7°, 9°)',
          enabledSemesters: [...ODD_SEMESTERS],
          disabledSemesters: [...EVEN_SEMESTERS],
          reports: buildDefaultReportWindows(year, 2),
        }

  if (!override) return base

  return {
    ...base,
    label: override.label ?? base.label,
    shortLabel: override.shortLabel ?? base.shortLabel,
    adminLabel: override.adminLabel ?? base.adminLabel,
    adminShortLabel: override.adminShortLabel ?? base.adminShortLabel,
    code: override.code ?? base.code,
    startDate: toDateValue(override.startDate, base.startDate),
    endDate: toDateValue(override.endDate, base.endDate),
    studentStartDate: toDateValue(override.studentStartDate, base.studentStartDate),
    studentEndDate: toDateValue(override.studentEndDate, base.studentEndDate),
    reportingMonths: override.reportingMonths?.length
      ? [...override.reportingMonths]
      : base.reportingMonths,
    studentMonths: override.studentMonths?.length ? [...override.studentMonths] : base.studentMonths,
    defaultMonth: override.defaultMonth ?? base.defaultMonth,
    enabledSemesters: override.enabledSemesters?.length
      ? [...override.enabledSemesters]
      : base.enabledSemesters,
    disabledSemesters: override.disabledSemesters?.length
      ? [...override.disabledSemesters]
      : base.disabledSemesters,
    reports: mergeReportWindows(base.reports, override.reports),
  }
}

export function getCurrentAcademicPeriod(now: Date = new Date()): AcademicPeriodInfo {
  const year = now.getFullYear()
  const month = now.getMonth() + 1
  const term: AcademicTerm = month <= 6 ? 1 : 2
  return buildAcademicPeriod(year, term)
}

export function getNextAcademicPeriod(
  period: Pick<AcademicPeriodInfo, 'year' | 'term'>,
): AcademicPeriodInfo {
  return period.term === 1
    ? buildAcademicPeriod(period.year, 2)
    : buildAcademicPeriod(period.year + 1, 1)
}

export function getPreviousAcademicPeriod(
  period: Pick<AcademicPeriodInfo, 'year' | 'term'>,
): AcademicPeriodInfo {
  return period.term === 2
    ? buildAcademicPeriod(period.year, 1)
    : buildAcademicPeriod(period.year - 1, 2)
}

export function resolveAcademicPeriodById(
  periodoId: number | string | undefined | null,
  now: Date = new Date(),
  override?: AcademicPeriodOverride,
): AcademicPeriodInfo {
  const num = Number(periodoId)
  if (!Number.isInteger(num) || num <= 0) {
    return getCurrentAcademicPeriod(now)
  }
  if (num === 1) return buildAcademicPeriod(now.getFullYear(), 1, override)
  if (num === 2) return buildAcademicPeriod(now.getFullYear(), 2, override)
  if (num >= 20001) {
    const year = Math.floor(num / 10)
    const term: AcademicTerm = num % 10 === 2 ? 2 : 1
    return buildAcademicPeriod(year, term, override)
  }
  return getCurrentAcademicPeriod(now)
}

export function getEnabledSemestersForPeriodo(
  periodoId: number | string | undefined | null,
): number[] {
  return resolveAcademicPeriodById(periodoId).enabledSemesters
}

export function getDisabledSemestersForPeriodo(
  periodoId: number | string | undefined | null,
): number[] {
  return resolveAcademicPeriodById(periodoId).disabledSemesters
}

export function isSemesterEnabledForPeriodo(
  periodoId: number | string | undefined | null,
  semester: number,
): boolean {
  return getEnabledSemestersForPeriodo(periodoId).includes(semester)
}

export function formatSemesterLabel(semester: number): string {
  const ordinals: Record<number, string> = {
    1: '1er Semestre',
    2: '2do Semestre',
    3: '3er Semestre',
    4: '4to Semestre',
    5: '5to Semestre',
    6: '6to Semestre',
    7: '7mo Semestre',
    8: '8vo Semestre',
    9: '9no Semestre',
  }
  return ordinals[semester] ?? `${semester}° Semestre`
}

export function getSemesterOptionsForPeriodo(
  periodoId: number | string | undefined | null,
): { value: string; label: string; semester: number }[] {
  return getEnabledSemestersForPeriodo(periodoId).map((sem) => ({
    value: formatSemesterLabel(sem),
    label: formatSemesterLabel(sem),
    semester: sem,
  }))
}

export function resolveAcademicPeriodReports(
  periodoId: number | string | undefined | null,
  override?: AcademicPeriodOverride,
  options?: { includeCoordinatorOnly?: boolean },
): AcademicReportWindow[] {
  const reports = resolveAcademicPeriodById(periodoId, new Date(), override).reports
  if (options?.includeCoordinatorOnly === false) {
    return reports.filter((r) => !r.coordinatorOnly)
  }
  return reports
}

export function getReportWindowForEntrega(
  periodoId: number | string | undefined | null,
  entregaNumero: EntregaNumero,
  override?: AcademicPeriodOverride,
): AcademicReportWindow {
  const reports = resolveAcademicPeriodReports(periodoId, override, { includeCoordinatorOnly: true })
  return reports.find((r) => r.entregaNumero === entregaNumero) ?? reports[0]
}

export function getActiveReportWindow(
  periodoId?: number | string | null,
  now: Date = new Date(),
): AcademicReportWindow {
  const period = periodoId ? resolveAcademicPeriodById(periodoId, now) : getCurrentAcademicPeriod(now)
  const month = now.getMonth() + 1
  const match = period.reports.find((r) => r.fixedMonth === month)
  return match ?? period.reports[0]
}

export function getEntregaOptionsForPeriodo(
  periodoId: number | string | undefined | null,
  options?: { includeCoordinatorOnly?: boolean },
): { value: string; label: string }[] {
  const reports = resolveAcademicPeriodReports(periodoId, undefined, {
    includeCoordinatorOnly: options?.includeCoordinatorOnly ?? true,
  })
  return [
    { value: '', label: 'Todos los informes' },
    ...reports.map((r) => ({
      value: String(r.entregaNumero),
      label: `${r.deliveryLabel} · ${r.reportLabel} (${r.bimesterLabel})`,
    })),
  ]
}

export function getMonthsForEntrega(
  periodoId: number | string | undefined | null,
  entregaNumero?: EntregaNumero,
): number[] {
  const period = resolveAcademicPeriodById(periodoId)
  if (!entregaNumero) return period.reportingMonths
  const win = period.reports.find((r) => r.entregaNumero === entregaNumero)
  return win ? win.months : period.reportingMonths
}

export function isSecondTerm(periodoId: number | string | undefined | null): boolean {
  return resolveAcademicPeriodById(periodoId).term === 2
}

export function getPeriodLabel(periodoId: number | string | undefined | null): string {
  return resolveAcademicPeriodById(periodoId).label
}

export function getPeriodStatus(
  period: Pick<AcademicPeriodInfo, 'startDate' | 'endDate'>,
  now: Date = new Date(),
): { status: AcademicPeriodStatus; daysRemaining: number } {
  const nowMs = now.getTime()
  if (nowMs > period.endDate.getTime()) {
    return { status: 'finished', daysRemaining: 0 }
  }
  if (nowMs < period.startDate.getTime()) {
    const daysUntilStart = Math.max(
      1,
      Math.ceil((period.startDate.getTime() - nowMs) / (1000 * 60 * 60 * 24)),
    )
    return { status: 'upcoming', daysRemaining: daysUntilStart }
  }
  const daysRemaining = Math.max(
    0,
    Math.ceil((period.endDate.getTime() - nowMs) / (1000 * 60 * 60 * 24)),
  )
  return { status: 'active', daysRemaining }
}

export function getAvailableAcademicPeriods(
  now: Date = new Date(),
): { id: number; label: string; status: AcademicPeriodStatus }[] {
  const current = getCurrentAcademicPeriod(now)
  const previous = getPreviousAcademicPeriod(current)
  const next = getNextAcademicPeriod(current)

  return [
    {
      id: previous.id,
      label: `${previous.shortLabel} · ${previous.semesterParity === 'odd' ? 'Impares' : 'Pares'} (Finalizado)`,
      status: 'finished',
    },
    {
      id: current.id,
      label: `${current.shortLabel} · ${current.semesterParity === 'odd' ? 'Impares' : 'Pares'} (En curso)`,
      status: 'active',
    },
    {
      id: next.id,
      label: `${next.shortLabel} · ${next.semesterParity === 'odd' ? 'Impares' : 'Pares'} (Próximo)`,
      status: 'upcoming',
    },
  ]
}

export function getMonthOptionsForPeriodo(
  periodoId: number | string | undefined | null,
  entregaNumero?: EntregaNumero,
): { value: string; label: string }[] {
  const period = resolveAcademicPeriodById(periodoId)
  const months = getMonthsForEntrega(periodoId, entregaNumero)
  return [
    { value: '', label: 'Todos los meses' },
    ...months.map((m) => ({
      value: String(m),
      label:
        m === 1 && period.term === 2
          ? `${MONTH_LABELS[m]} ${period.year + 1} (5° informe coordinación)`
          : (MONTH_LABELS[m] ?? `Mes ${m}`),
    })),
  ]
}

export function getDefaultMonthLabelForPeriodo(
  periodoId: number | string | undefined | null,
  fallbackNow: Date = new Date(),
): string {
  const period = resolveAcademicPeriodById(periodoId, fallbackNow)
  const currentMonth = fallbackNow.getMonth() + 1
  if (period.reportingMonths.includes(currentMonth)) {
    return MONTH_LABELS[currentMonth]
  }
  return MONTH_LABELS[period.defaultMonth] ?? 'Mayo'
}

export function getMonthName(month: number): string {
  return MONTH_LABELS[month] ?? `Mes ${month}`
}

export function getShortMonthName(month: number): string {
  return SHORT_MONTH_LABELS[month] ?? `M${month}`
}

export function useAcademicPeriod() {
  const clock = ref(new Date())
  let timerId: number | undefined

  function syncClock(): void {
    clock.value = new Date()
  }

  onMounted(() => {
    timerId = window.setInterval(syncClock, 60_000)
    document.addEventListener('visibilitychange', syncClock)
  })

  onBeforeUnmount(() => {
    if (timerId !== undefined) window.clearInterval(timerId)
    document.removeEventListener('visibilitychange', syncClock)
  })

  const currentPeriod = computed(() => getCurrentAcademicPeriod(clock.value))
  const currentReport = computed(() => getActiveReportWindow(currentPeriod.value.id, clock.value))
  const nextPeriod = computed(() => getNextAcademicPeriod(currentPeriod.value))
  const currentStatus = computed(() => getPeriodStatus(currentPeriod.value, clock.value))
  const isClosingSoon = computed(
    () => currentStatus.value.status === 'active' && currentStatus.value.daysRemaining <= 15,
  )

  return {
    currentPeriod,
    currentReport,
    nextPeriod,
    currentStatus,
    isClosingSoon,
  }
}
