import type { AcademicPeriod } from '../../shared/api/academicPeriods'
import type { PlanTrabajoSession } from './types/compliance'

const DEFAULT_DATES_ENE_JUN_2026 = [
  'Del 2-6 de febrero 2026',
  'Del 9-13 de febrero 2026',
  'Del 16-20 de febrero 2026',
  'Del 23-27 de febrero 2026',
  'Del 2-6 de marzo 2026',
  'Del 9-13 de marzo 2026',
  'Del 16-20 de marzo 2026',
  'Del 23-27 de marzo 2026',
  'Del 13-17 de abril 2026',
  'Del 20-24 de abril 2026',
  'Del 27 abril - 1 mayo 2026',
  'Del 4-8 de mayo 2026',
  'Del 11-15 de mayo 2026',
  'Del 18-22 de mayo 2026',
  'Del 25-29 de mayo 2026',
  'Del 1-5 de junio 2026',
]

const DEFAULT_DATES_AGO_DIC_2026 = [
  'Del 17-21 de agosto 2026',
  'Del 24-28 de agosto 2026',
  'Del 31 agosto - 4 septiembre 2026',
  'Del 7-11 de septiembre 2026',
  'Del 14-18 de septiembre 2026',
  'Del 21-25 de septiembre 2026',
  'Del 28 septiembre - 2 octubre 2026',
  'Del 5-9 de octubre 2026',
  'Del 12-16 de octubre 2026',
  'Del 19-23 de octubre 2026',
  'Del 26-30 de octubre 2026',
  'Del 2-6 de noviembre 2026',
  'Del 9-13 de noviembre 2026',
  'Del 16-20 de noviembre 2026',
  'Del 23-27 de noviembre 2026',
  'Del 30 noviembre - 4 diciembre 2026',
]

const monthFormat = new Intl.DateTimeFormat('es-MX', { month: 'long', timeZone: 'UTC' })
const daysPerWeek = 7
const sessionCount = 16

function scheduledTerm(period: AcademicPeriod | undefined, periodId: number, periodLabel: string) {
  const firstReport = period?.reportMonths[0]
  if (firstReport) {
    const year = Number(firstReport.slice(0, 4))
    const month = Number(firstReport.slice(5, 7))
    if (year >= 2000 && (month === 2 || month === 9)) return { year, autumn: month === 9 }
  }

  const labelYear = (period?.label ?? periodLabel).match(/\b(20\d{2})\b/)
  const termMonth = (period?.label ?? periodLabel).trim().match(/^(ene|feb|jul|ago|sep)/i)
  if (labelYear && termMonth) {
    return { year: Number(labelYear[1]), autumn: /^(jul|ago|sep)/i.test(termMonth[0]) }
  }

  const year = Math.trunc(periodId / 10)
  const term = periodId % 10
  return year >= 2000 && year <= 2099 && (term === 1 || term === 2) ? { year, autumn: term === 2 } : undefined
}

function suggestedDates(year: number, autumn: boolean): string[] {
  if (year === 2026) return autumn ? DEFAULT_DATES_AGO_DIC_2026 : DEFAULT_DATES_ENE_JUN_2026

  const month = autumn ? 7 : 1
  const day = autumn ? 15 : 1
  const anchor = new Date(Date.UTC(year, month, day))
  const firstMonday = day + ((8 - anchor.getUTCDay()) % daysPerWeek)
  return Array.from({ length: sessionCount }, (_, index) => {
    const startDay = firstMonday + daysPerWeek * index
    const start = new Date(Date.UTC(year, month, startDay))
    const end = new Date(Date.UTC(year, month, startDay + 4))
    const startMonth = monthFormat.format(start)
    const endMonth = monthFormat.format(end)

    return startMonth === endMonth
      ? `Del ${start.getUTCDate()}-${end.getUTCDate()} de ${endMonth} ${year}`
      : `Del ${start.getUTCDate()} ${startMonth} - ${end.getUTCDate()} ${endMonth} ${year}`
  })
}

export function buildDefaultSessions(periodId = 0, periodLabel = '', period?: AcademicPeriod): PlanTrabajoSession[] {
  const term = scheduledTerm(period, periodId, periodLabel)
  const dates = term ? suggestedDates(term.year, term.autumn) : []
  return Array.from({ length: sessionCount }, (_, index) => ({
    sessionNumber: index + 1,
    dateRange: dates[index] ?? `Semana ${index + 1}`,
    title: '',
    objective: '',
    strategicActivities: '',
  }))
}
