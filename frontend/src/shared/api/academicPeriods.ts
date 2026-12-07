import { normalizeApiError } from './apiErrors'
import { http } from './http'

export interface AcademicPeriod {
  id: number
  label: string
  reportMonths: string[]
}

export interface AcademicPeriodOverview {
  id: number
  label: string
  schoolLabel: string
  laborLabel: string
  semesterParity: 'odd' | 'even'
  semesterParityLabel: string
  activeReportNumber: number
  activeReportLabel: string
  activeReportMonthLabel: string
  daysRemaining: number
  isClosingSoon: boolean
  nextPeriodLabel: string
}

let cachedPeriods: AcademicPeriod[] | null = null
let inflightPeriods: Promise<AcademicPeriod[]> | null = null

export async function getAcademicPeriods(forceRefresh = false): Promise<AcademicPeriod[]> {
  if (!forceRefresh && cachedPeriods) {
    return cachedPeriods
  }
  if (!inflightPeriods) {
    inflightPeriods = http
      .get<AcademicPeriod[]>('/academic-periods')
      .then(({ data }) => {
        cachedPeriods = data
        return data
      })
      .finally(() => {
        inflightPeriods = null
      })
  }
  return inflightPeriods
}

class AcademicPeriodSelectionError extends Error {}

export function academicPeriodErrorMessage(error: unknown): string {
  return error instanceof AcademicPeriodSelectionError ? error.message : normalizeApiError(error).message
}

export function selectAcademicPeriod(periods: AcademicPeriod[], requestedId?: number): AcademicPeriod {
  if (!periods.length) throw new AcademicPeriodSelectionError('No hay periodos escolares disponibles.')

  if (requestedId !== undefined) {
    const requested = periods.find(item => item.id === requestedId)
    if (!requested) {
      throw new AcademicPeriodSelectionError('El periodo escolar solicitado no está disponible.')
    }
    return requested
  }

  return periods[0]!
}

const monthFormatter = new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' })

export function academicMonthLabel(month: number): string {
  const name = monthFormatter.format(Date.UTC(2000, month - 1, 1))
  return name.charAt(0).toUpperCase() + name.slice(1)
}

export function reportMonthOptions(period?: AcademicPeriod, entregaNumero?: number): { value: string; label: string }[] {
  const months = period?.reportMonths ?? []
  if (entregaNumero && entregaNumero >= 1 && entregaNumero <= months.length) {
    const selected = months[entregaNumero - 1]!
    const month = Number(selected.slice(5, 7))
    return [{ value: String(month), label: academicMonthLabel(month) }]
  }
  return months.map(date => {
    const month = Number(date.slice(5, 7))
    return { value: String(month), label: academicMonthLabel(month) }
  })
}

export function isOddSemesterPeriod(period?: AcademicPeriod | null, fallbackLabel = ''): boolean {
  const firstMonth = period?.reportMonths?.[0]?.slice(5, 7)
  if (firstMonth) return firstMonth === '09'
  const text = (period?.label ?? fallbackLabel).trim()
  return /^(jul|ago|sep|oto)/i.test(text)
}

const REPORT_ORDINAL_LABELS = [
  'Primer informe',
  'Segundo informe',
  'Tercer informe',
  'Cuarto informe',
  'Quinto informe · Coordinación',
]

export function describeAcademicPeriod(
  period: AcademicPeriod,
  now: Date = new Date(),
): AcademicPeriodOverview {
  const odd = isOddSemesterPeriod(period)
  const rawYear = Number(period.reportMonths[0]?.slice(0, 4))
  const yearMatch = period.label.match(/\b(20\d{2})\b/)
  const year = Number.isFinite(rawYear) && rawYear >= 2000
    ? rawYear
    : yearMatch
      ? Number(yearMatch[1])
      : now.getFullYear()

  const schoolLabel = odd ? `Agosto ${year} - Enero ${year + 1}` : `Febrero - Junio ${year}`
  const laborLabel = odd ? `Julio ${year} - Enero ${year + 1}` : `Enero - Junio ${year}`
  const semesterParityLabel = odd
    ? 'Semestres impares (1°, 3°, 5°, 7°, 9°)'
    : 'Semestres pares (2°, 4°, 6°, 8°)'
  const nextPeriodLabel = odd ? `Febrero - Junio ${year + 1}` : `Agosto ${year} - Enero ${year + 1}`

  const parsedMonths = period.reportMonths
    .map((iso, idx) => {
      const y = Number(iso.slice(0, 4))
      const m = Number(iso.slice(5, 7))
      return { idx, year: y, month: m }
    })
    .filter(item => item.month >= 1 && item.month <= 12)

  const currentYear = now.getFullYear()
  const currentMonth = now.getMonth() + 1
  const exactIdx = parsedMonths.findIndex(
    item => item.year === currentYear && item.month === currentMonth,
  )

  let chosen = parsedMonths[0] ?? { idx: 0, year, month: odd ? 9 : 2 }
  if (exactIdx >= 0) {
    chosen = parsedMonths[exactIdx]!
  } else if (parsedMonths.length > 0) {
    const currentKey = currentYear * 12 + currentMonth
    const upcoming = parsedMonths.find(item => item.year * 12 + item.month > currentKey)
    chosen = upcoming ?? parsedMonths[parsedMonths.length - 1]!
  }

  const endOfActiveMonth = new Date(chosen.year, chosen.month, 0, 23, 59, 59, 999)
  const diffMs = endOfActiveMonth.getTime() - now.getTime()
  const daysRemaining = Math.max(0, Math.ceil(diffMs / 86_400_000))

  return {
    id: period.id,
    label: period.label,
    schoolLabel,
    laborLabel,
    semesterParity: odd ? 'odd' : 'even',
    semesterParityLabel,
    activeReportNumber: chosen.idx + 1,
    activeReportLabel: REPORT_ORDINAL_LABELS[chosen.idx] ?? `Informe ${chosen.idx + 1}`,
    activeReportMonthLabel: `${academicMonthLabel(chosen.month)} ${chosen.year}`,
    daysRemaining,
    isClosingSoon: daysRemaining <= 15,
    nextPeriodLabel,
  }
}

export interface AcademicPeriodDateRange {
  startIso: string
  endIso: string
  schoolLabel: string
}

export function getAcademicPeriodDateRange(period?: AcademicPeriod | null): AcademicPeriodDateRange | null {
  if (!period) return null
  const odd = isOddSemesterPeriod(period)
  const rawYear = Number(period.reportMonths[0]?.slice(0, 4))
  const yearMatch = period.label.match(/\b(20\d{2})\b/)
  const year = Number.isFinite(rawYear) && rawYear >= 2000
    ? rawYear
    : yearMatch
      ? Number(yearMatch[1])
      : new Date().getFullYear()

  if (odd) {
    return {
      startIso: `${year}-08-01`,
      endIso: `${year + 1}-01-31`,
      schoolLabel: `Agosto ${year} - Enero ${year + 1}`,
    }
  }
  return {
    startIso: `${year}-02-01`,
    endIso: `${year}-06-30`,
    schoolLabel: `Febrero - Junio ${year}`,
  }
}

export function validateDateInAcademicPeriod(
  isoDate: string | undefined,
  period?: AcademicPeriod | null,
): string | null {
  if (!isoDate?.trim() || !period) return null
  const range = getAcademicPeriodDateRange(period)
  if (!range) return null
  const clean = isoDate.trim().slice(0, 10)
  if (!/^\d{4}-\d{2}-\d{2}$/.test(clean)) {
    return 'Usa el formato de fecha AAAA-MM-DD.'
  }
  if (clean < range.startIso || clean > range.endIso) {
    return `La fecha debe estar dentro del periodo ${range.schoolLabel} (${range.startIso} a ${range.endIso}).`
  }
  return null
}
