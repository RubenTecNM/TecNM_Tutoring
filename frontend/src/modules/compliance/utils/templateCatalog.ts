import {
  resolveAcademicPeriodById,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import type { FormatKey } from '../types/compliance'

export interface OfficialTemplateMeta {
  formatKey: FormatKey
  title: string
  templateFileName: string
  extension: 'docx' | 'xlsx'
  hasTabs: boolean
  tabsCount: number
  deliveries: EntregaNumero[]
  opcional?: boolean
  description: string
}

export const OFFICIAL_FORMAT_TEMPLATES: OfficialTemplateMeta[] = [
  {
    formatKey: 'PlanTrabajo',
    title: 'Plan de trabajo del tutor',
    templateFileName: 'FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx',
    extension: 'docx',
    hasTabs: false,
    tabsCount: 1,
    deliveries: [1],
    description: '16 sesiones semanales, actividades mensuales normativas y firma del tutor (Entrega 1).',
  },
  {
    formatKey: 'DiagnosticoInicial',
    title: 'Informe del Diagnóstico',
    templateFileName: 'DIAGNOSTICO-INICIAL TUTORIAS - FJ-26.xlsx',
    extension: 'xlsx',
    hasTabs: false,
    tabsCount: 1,
    deliveries: [1],
    description: 'Diagnóstico inicial del grupo tutorado en 4 preguntas estructuradas (Entrega 1).',
  },
  {
    formatKey: 'Anexo14',
    title: 'Anexo 14 — Trayectoria Académica',
    templateFileName: 'Anexo 14.docx',
    extension: 'docx',
    hasTabs: false,
    tabsCount: 1,
    deliveries: [1, 2, 3],
    description: 'Matriz de estudiantes, 6 asignaturas e incidencias 1–7 (Entregas 1, 2 y 3).',
  },
  {
    formatKey: 'Anexo15',
    title: 'Anexo 15 — Desempeño Académico',
    templateFileName: 'Anexo 15.docx',
    extension: 'docx',
    hasTabs: false,
    tabsCount: 1,
    deliveries: [1, 2, 3],
    opcional: true,
    description: 'Opcional: solo se entrega a estudiantes que no conocen sus evaluaciones; no bloquea avance.',
  },
  {
    formatKey: 'Anexo19AMensual',
    title: 'Anexo 19-A — Reporte Mensual del Tutor',
    templateFileName: 'Anexo 19-A.docx',
    extension: 'docx',
    hasTabs: false,
    tabsCount: 1,
    deliveries: [1, 2, 3],
    description: 'Atención grupal/individual, canalizaciones y áreas de apoyo (Entregas 1, 2 y 3).',
  },
  {
    formatKey: 'SeguimientoMensual',
    title: 'Seguimiento Mensual del Tutor (6 hojas)',
    templateFileName: 'Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx',
    extension: 'xlsx',
    hasTabs: true,
    tabsCount: 6,
    deliveries: [1, 2, 3],
    description: 'Libro bimestral: Lista de asistencia (E1–E3), Índice de reprobación (E2–E3) y anexos.',
  },
  {
    formatKey: 'SeguimientoFinal',
    title: 'Seguimiento Final del Tutor (4 hojas)',
    templateFileName: 'Anexos Seguimiento de Tutorías-FINAL- FJ-26.xlsx',
    extension: 'xlsx',
    hasTabs: true,
    tabsCount: 4,
    deliveries: [4],
    description: 'Entrega 4 (Informe final): Características de grupo, Índice de reprobación, Anexo 19 Semestral e Informe final.',
  },
]

export function getOfficialTemplateMeta(formatKey: FormatKey): OfficialTemplateMeta {
  return (
    OFFICIAL_FORMAT_TEMPLATES.find((t) => t.formatKey === formatKey) ??
    OFFICIAL_FORMAT_TEMPLATES[0]
  )
}

export function getOfficialTemplateUrl(formatKey: FormatKey): string {
  const meta = getOfficialTemplateMeta(formatKey)
  return `/templates/${encodeURIComponent(meta.templateFileName)}`
}

function sanitizeFileSegment(raw: string): string {
  return raw
    .replace(/[<>:"/\\|?*]+/g, '')
    .replace(/\s+/g, ' ')
    .trim()
}

export function buildOfficialDownloadFileName(
  formatKey: FormatKey,
  periodoId: number,
  docenteClave?: string,
  tabKey?: string,
  entregaNumero?: EntregaNumero,
): string {
  const meta = getOfficialTemplateMeta(formatKey)
  const period = resolveAcademicPeriodById(periodoId)
  const termRange = period.term === 1 ? 'Febrero-Junio' : 'Agosto-Diciembre'
  const cleanTitle = sanitizeFileSegment(meta.title.replace(/\s*\(\d+\s*hojas\)$/i, ''))
  const deliverySegment = entregaNumero ? `Entrega${entregaNumero}` : undefined
  const parts = [cleanTitle, termRange, String(period.year), docenteClave, deliverySegment, tabKey]
    .filter((p): p is string => Boolean(p && p.trim()))
    .map((p) => sanitizeFileSegment(p))
  return `${parts.join('_')}.${meta.extension}`
}
