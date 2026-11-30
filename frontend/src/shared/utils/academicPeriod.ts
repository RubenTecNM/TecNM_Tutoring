import { computed, onBeforeUnmount, onMounted, ref } from 'vue'

export type AcademicTerm = 1 | 2
export type AcademicPeriodStatus = 'finished' | 'active' | 'upcoming'
export type EntregaNumero = 1 | 2 | 3 | 4

export interface AcademicReportWindow {
  entregaNumero: EntregaNumero
  deliveryLabel: string
  reportLabel: string
  bimesterLabel: string
  elaborationWindowLabel: string
  finalReportNote?: string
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
  code?: string
  startDate?: Date | string
  endDate?: Date | string
  reportingMonths?: number[]
  defaultMonth?: number
  reports?: Partial<Record<EntregaNumero, AcademicReportWindowOverride>>
}

export interface AcademicPeriodInfo {
  /** Entero determinista YYYYT (ej. 20261 = Ene-Jun 2026, 20262 = Jul-Dic 2026) */
  id: number
  year: number
  term: AcademicTerm
  label: string
  shortLabel: string
  code: string
  startDate: Date
  endDate: Date
  /** Meses hábiles de entrega dentro del periodo (1..12) */
  reportingMonths: number[]
  defaultMonth: number
  /** Ventanas parametrizadas de los 4 reportes/entregas del semestre */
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

const PERIOD_OVERRIDES_STORAGE_KEY = 'tecnm_academic_period_overrides_v1'
let runtimePeriodOverrides: Record<number, AcademicPeriodOverride> = {}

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

/**
 * Permite ajustar o sobreescribir etiquetas/fechas por periodo desde configuración o API
 * sin modificar el código fuente ni fijar un año de forma rígida.
 */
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

function buildDefaultReportWindows(year: number, term: AcademicTerm): AcademicReportWindow[] {
  if (term === 1) {
    return [
      {
        entregaNumero: 1,
        deliveryLabel: 'Primera entrega',
        reportLabel: 'Primer reporte',
        bimesterLabel: 'Enero – Febrero',
        elaborationWindowLabel: `Elaboración y entrega: Enero – Febrero ${year}`,
        months: [1, 2],
        defaultMonth: 2,
        startDate: startOfMonthDate(year, 1),
        endDate: endOfMonthDate(year, 2),
      },
      {
        entregaNumero: 2,
        deliveryLabel: 'Segunda entrega',
        reportLabel: 'Segundo reporte',
        bimesterLabel: 'Marzo – Abril',
        elaborationWindowLabel: `Elaboración y entrega: Marzo – Abril ${year}`,
        months: [3, 4],
        defaultMonth: 4,
        startDate: startOfMonthDate(year, 3),
        endDate: endOfMonthDate(year, 4),
      },
      {
        entregaNumero: 3,
        deliveryLabel: 'Tercera entrega',
        reportLabel: 'Tercer reporte',
        bimesterLabel: 'Mayo – Junio',
        elaborationWindowLabel: `Elaboración y entrega: Mayo – Junio ${year}`,
        finalReportNote: `En Junio ${year} se elabora también el cuarto reporte / informe final del periodo.`,
        months: [5, 6],
        defaultMonth: 6,
        startDate: startOfMonthDate(year, 5),
        endDate: endOfMonthDate(year, 6),
      },
      {
        entregaNumero: 4,
        deliveryLabel: 'Cuarta entrega',
        reportLabel: 'Cuarto reporte / Informe final',
        bimesterLabel: 'Junio (Cierre de periodo)',
        elaborationWindowLabel: `Elaboración y entrega: Junio ${year}`,
        finalReportNote: `Cierre del periodo Enero – Junio ${year} (elaborado en Junio).`,
        months: [6],
        defaultMonth: 6,
        startDate: startOfMonthDate(year, 6),
        endDate: endOfMonthDate(year, 6),
      },
    ]
  }

  return [
    {
      entregaNumero: 1,
      deliveryLabel: 'Primera entrega',
      reportLabel: 'Primer reporte',
      bimesterLabel: 'Julio – Agosto',
      elaborationWindowLabel: `Elaboración y entrega: Julio – Agosto ${year}`,
      months: [7, 8],
      defaultMonth: 8,
      startDate: startOfMonthDate(year, 7),
      endDate: endOfMonthDate(year, 8),
    },
    {
      entregaNumero: 2,
      deliveryLabel: 'Segunda entrega',
      reportLabel: 'Segundo reporte',
      bimesterLabel: 'Septiembre – Octubre',
      elaborationWindowLabel: `Elaboración y entrega: Septiembre – Octubre ${year}`,
      months: [9, 10],
      defaultMonth: 10,
      startDate: startOfMonthDate(year, 9),
      endDate: endOfMonthDate(year, 10),
    },
    {
      entregaNumero: 3,
      deliveryLabel: 'Tercera entrega',
      reportLabel: 'Tercer reporte',
      bimesterLabel: 'Noviembre – Diciembre',
      elaborationWindowLabel: `Elaboración y entrega: Noviembre – Diciembre ${year}`,
      finalReportNote: `En Diciembre ${year} se elabora también el cuarto reporte / informe final del periodo.`,
      months: [11, 12],
      defaultMonth: 12,
      startDate: startOfMonthDate(year, 11),
      endDate: endOfMonthDate(year, 12),
    },
    {
      entregaNumero: 4,
      deliveryLabel: 'Cuarta entrega',
      reportLabel: 'Cuarto reporte / Informe final',
      bimesterLabel: 'Diciembre (Cierre de periodo)',
      elaborationWindowLabel: `Elaboración y entrega: Diciembre ${year}`,
      finalReportNote: `Cierre del periodo Julio – Diciembre ${year} (elaborado en Diciembre).`,
      months: [12],
      defaultMonth: 12,
      startDate: startOfMonthDate(year, 12),
      endDate: endOfMonthDate(year, 12),
    },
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
          label: `Enero - Junio ${year}`,
          shortLabel: `Ene - Jun ${year}`,
          code: `EJ${shortYear}`,
          startDate: startOfMonthDate(year, 1),
          endDate: endOfMonthDate(year, 6),
          reportingMonths: [1, 2, 3, 4, 5, 6],
          defaultMonth: 6,
          reports: buildDefaultReportWindows(year, 1),
        }
      : {
          id,
          year,
          term: 2,
          label: `Julio - Diciembre ${year}`,
          shortLabel: `Jul - Dic ${year}`,
          code: `JD${shortYear}`,
          startDate: startOfMonthDate(year, 7),
          endDate: endOfMonthDate(year, 12),
          reportingMonths: [7, 8, 9, 10, 11, 12],
          defaultMonth: 12,
          reports: buildDefaultReportWindows(year, 2),
        }

  if (!override) return base

  return {
    ...base,
    label: override.label ?? base.label,
    shortLabel: override.shortLabel ?? base.shortLabel,
    code: override.code ?? base.code,
    startDate: toDateValue(override.startDate, base.startDate),
    endDate: toDateValue(override.endDate, base.endDate),
    reportingMonths: override.reportingMonths?.length
      ? [...override.reportingMonths]
      : base.reportingMonths,
    defaultMonth: override.defaultMonth ?? base.defaultMonth,
    reports: mergeReportWindows(base.reports, override.reports),
  }
}

/**
 * Detecta el periodo semestral vigente según la fecha actual del sistema:
 * - Enero a Junio (meses 1..6) -> Primer periodo (Enero - Junio <año>)
 * - Julio a Diciembre (meses 7..12) -> Segundo periodo (Julio - Diciembre <año>)
 */
export function getCurrentAcademicPeriod(now: Date = new Date()): AcademicPeriodInfo {
  const year = now.getFullYear()
  const month = now.getMonth() + 1
  const term: AcademicTerm = month <= 6 ? 1 : 2
  return buildAcademicPeriod(year, term)
}

/**
 * Calcula el periodo inmediato siguiente:
 * - Ene-Jun <año> -> Jul-Dic <año>
 * - Jul-Dic <año> -> Ene-Jun <año + 1>
 */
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

/**
 * Resuelve tanto IDs dinámicos (20261, 20262, 20271...) como IDs legados (1, 2).
 */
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

export function resolveAcademicPeriodReports(
  periodoId: number | string | undefined | null,
  override?: AcademicPeriodOverride,
): AcademicReportWindow[] {
  return resolveAcademicPeriodById(periodoId, new Date(), override).reports
}

export function getReportWindowForEntrega(
  periodoId: number | string | undefined | null,
  entregaNumero: EntregaNumero,
  override?: AcademicPeriodOverride,
): AcademicReportWindow {
  const reports = resolveAcademicPeriodReports(periodoId, override)
  return reports.find((r) => r.entregaNumero === entregaNumero) ?? reports[0]
}

export function getActiveReportWindow(
  periodoId?: number | string | null,
  now: Date = new Date(),
): AcademicReportWindow {
  const period = periodoId ? resolveAcademicPeriodById(periodoId, now) : getCurrentAcademicPeriod(now)
  const month = now.getMonth() + 1
  const match = period.reports.find((r) => r.entregaNumero <= 3 && r.months.includes(month))
  return match ?? period.reports[0]
}

export function getEntregaOptionsForPeriodo(
  periodoId: number | string | undefined | null,
): { value: string; label: string }[] {
  const reports = resolveAcademicPeriodReports(periodoId)
  return [
    { value: '', label: 'Todas las entregas / reportes' },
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

/**
 * Opciones para selectores de periodo: anterior (Finalizado), actual (En curso) y próximo.
 */
export function getAvailableAcademicPeriods(
  now: Date = new Date(),
): { id: number; label: string; status: AcademicPeriodStatus }[] {
  const current = getCurrentAcademicPeriod(now)
  const previous = getPreviousAcademicPeriod(current)
  const next = getNextAcademicPeriod(current)

  return [
    { id: previous.id, label: `${previous.shortLabel} (Finalizado)`, status: 'finished' },
    { id: current.id, label: `${current.shortLabel} (En curso)`, status: 'active' },
    { id: next.id, label: `${next.shortLabel} (Próximo)`, status: 'upcoming' },
  ]
}

export function getMonthOptionsForPeriodo(
  periodoId: number | string | undefined | null,
  entregaNumero?: EntregaNumero,
): { value: string; label: string }[] {
  const months = getMonthsForEntrega(periodoId, entregaNumero)
  return [
    { value: '', label: 'Todos los meses' },
    ...months.map((m) => ({
      value: String(m),
      label: MONTH_LABELS[m] ?? `Mes ${m}`,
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
  return MONTH_LABELS[period.defaultMonth] ?? 'Junio'
}

export function getMonthName(month: number): string {
  return MONTH_LABELS[month] ?? `Mes ${month}`
}

export function getShortMonthName(month: number): string {
  return SHORT_MONTH_LABELS[month] ?? `M${month}`
}

/**
 * Composable reactivo que vigila el cambio automático de periodo/año y reporte activo
 * al cruzar medianoche o al volver a enfocar la pestaña.
 */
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
