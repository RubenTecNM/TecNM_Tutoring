import {
  formatSemesterLabel,
  resolveAcademicPeriodById,
} from '../utils/academicPeriod'

export type CareerCode = 'IND' | 'MEC' | 'ELE' | 'IGE' | 'IER' | 'INF' | 'MCT' | 'MII'
export type CareerLevel = 'Licenciatura' | 'Posgrado'
export type CareerStatus = 'active' | 'planned'
export type DropoutReason =
  | 'baja_temporal'
  | 'baja_definitiva'
  | 'cambio_carrera'
  | 'desercion_academica'

export interface CareerSubject {
  code: string
  name: string
  semester: number
  isHighFailure?: boolean
}

export interface CareerDefinition {
  code: CareerCode
  name: string
  shortName: string
  level: CareerLevel
  status: CareerStatus
  matriculaPrefix: string
  curriculumBySemester: Partial<Record<number, CareerSubject[]>>
}

export interface DemoCoordinator {
  id: string
  clave: string
  roleTitle: 'Coordinador Matutino' | 'Coordinador Nocturno' | 'Coordinador General'
  fullName: string
  shift: 'Matutino' | 'Nocturno' | 'General'
  email: string
  globalVisibility: true
}

export interface DemoTutor {
  clave: string
  fullName: string
  department: string
  careerCode: CareerCode
  careerName: string
  assignedSemester: number
  semesterLabel: string
  groupName: string
  shift: 'Matutino' | 'Nocturno'
  classroom: string
}

export interface DemoRetakingEnrollment {
  careerCode: CareerCode
  targetSemester: number
  subjectCode: string
  subjectName: string
}

export interface DemoStudent {
  matricula: string
  fullName: string
  careerCode: CareerCode
  careerName: string
  semestreBase: number
  shift: 'Matutino' | 'Nocturno'
  status: 'active' | 'dropped'
  dropoutReason?: DropoutReason
  retakingSubjects: DemoRetakingEnrollment[]
}

export interface DemoDropoutRecord {
  matricula: string
  fullName: string
  careerCode: CareerCode
  careerName: string
  semester: number
  reason: DropoutReason
  reasonLabel: string
}

export interface RosterStudentEntry {
  matricula: string
  fullName: string
  semestreBase: number
  isRetaker: boolean
  retakingSubjectCode?: string
  retakingSubjectName?: string
  displayName: string
}

export interface TutorRosterContext {
  tutor: DemoTutor
  subjects: CareerSubject[]
  regularStudents: DemoStudent[]
  retakerStudents: RosterStudentEntry[]
  combinedRoster: RosterStudentEntry[]
  dropouts: DemoDropoutRecord[]
}

export interface PeriodDemoDataset {
  periodoId: number
  periodLabel: string
  adminLabel: string
  enabledSemesters: number[]
  disabledSemesters: number[]
  coordinators: DemoCoordinator[]
  careers: CareerDefinition[]
  tutors: DemoTutor[]
  students: DemoStudent[]
  dropouts: DemoDropoutRecord[]
}

// ============================================================================
// Interruptor y limpieza del modo de datos de prueba
// ============================================================================

export const DEMO_SEED_DISABLED_KEY = 'tecnm_demo_seed_disabled'

export const DEMO_SEED_STORAGE_KEYS = [
  'tecnm_compliance_tasks_v4',
  'tecnm_compliance_tasks_v3',
  'tecnm_compliance_due_days_v1',
  'tecnm_metrics_failures_v1',
  'tecnm_metrics_workbooks_v1',
  'tecnm_metrics_unit_imports_v1',
  'tecnm_metrics_unit_tracking_v1',
  'tecnm_referrals_mock_v5',
  'tecnm_academic_period_overrides_v1',
] as const

const datasetCache = new Map<number, PeriodDemoDataset>()

function readEnvDemoFlag(): boolean {
  try {
    const metaEnv = (import.meta as unknown as { env?: Record<string, string | undefined> }).env
    if (metaEnv?.VITE_ENABLE_DEMO_SEED === 'false') return false
  } catch {
    // Entornos Node sin import.meta.env
  }
  return true
}

export function isDemoSeedEnabled(): boolean {
  if (!readEnvDemoFlag()) return false
  if (typeof window !== 'undefined' && window.localStorage) {
    try {
      if (window.localStorage.getItem(DEMO_SEED_DISABLED_KEY) === 'true') {
        return false
      }
    } catch {
      // Ignorar restricciones de storage
    }
  }
  return true
}

export function setDemoSeedEnabled(enabled: boolean): void {
  datasetCache.clear()
  if (typeof window !== 'undefined' && window.localStorage) {
    try {
      if (enabled) {
        window.localStorage.removeItem(DEMO_SEED_DISABLED_KEY)
      } else {
        window.localStorage.setItem(DEMO_SEED_DISABLED_KEY, 'true')
      }
    } catch {
      // Ignorar restricciones de storage
    }
  }
}

/**
 * Purga por completo los datos de prueba en localStorage y memoria.
 * Usar al conectar el backend real o para regenerar un escenario limpio.
 */
export function resetDemoSeed(options?: { disableAfterReset?: boolean }): void {
  datasetCache.clear()
  if (typeof window !== 'undefined' && window.localStorage) {
    for (const key of DEMO_SEED_STORAGE_KEYS) {
      try {
        window.localStorage.removeItem(key)
      } catch {
        // Ignorar errores de storage
      }
    }
    if (options?.disableAfterReset) {
      setDemoSeedEnabled(false)
    }
  }
}

// ============================================================================
// 1. Coordinadores (3 — visibilidad global sin restricciones)
// ============================================================================

export const DEMO_COORDINATORS: DemoCoordinator[] = [
  {
    id: 'coord-mat',
    clave: 'C0001',
    roleTitle: 'Coordinador Matutino',
    fullName: 'Lic. María Fernanda López Garza',
    shift: 'Matutino',
    email: 'coord.matutino@monclova.tecnm.mx',
    globalVisibility: true,
  },
  {
    id: 'coord-noc',
    clave: 'C0002',
    roleTitle: 'Coordinador Nocturno',
    fullName: 'M.A. Héctor Javier Villarreal Flores',
    shift: 'Nocturno',
    email: 'coord.nocturno@monclova.tecnm.mx',
    globalVisibility: true,
  },
  {
    id: 'coord-gen',
    clave: 'C0003',
    roleTitle: 'Coordinador General',
    fullName: 'Dra. Alma Rosa Treviño Castellanos',
    shift: 'General',
    email: 'coord.general@monclova.tecnm.mx',
    globalVisibility: true,
  },
]

// ============================================================================
// 2. Carreras y retículas completas TecNM (semestres 1 a 9) + programas futuros
// ============================================================================

function s(code: string, name: string, semester: number, isHighFailure = false): CareerSubject {
  return { code, name, semester, isHighFailure }
}

export const CAREER_CATALOG: CareerDefinition[] = [
  {
    code: 'IND',
    name: 'Ingeniería Industrial',
    shortName: 'Industrial',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'I',
    curriculumBySemester: {
      1: [
        s('ACC-0906', 'Fundamentos de Investigación', 1),
        s('ACA-0907', 'Taller de Ética', 1),
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('INH-1029', 'Taller de Herramientas Intelectuales', 1),
        s('INC-1025', 'Química', 1, true),
        s('INN-1008', 'Dibujo Industrial', 1),
      ],
      2: [
        s('INC-1009', 'Electricidad y Electrónica Industrial', 2),
        s('INC-1024', 'Propiedad de los Materiales', 2),
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('AEF-1052', 'Probabilidad y Estadística', 2, true),
        s('INC-1005', 'Análisis de la Realidad Nacional', 2),
        s('ACD-0908', 'Desarrollo Sustentable', 2),
      ],
      3: [
        s('AEC-1047', 'Metrología y Normalización', 3),
        s('ACF-0903', 'Álgebra Lineal', 3, true),
        s('ACF-0904', 'Cálculo Vectorial', 3, true),
        s('INQ-1006', 'Economía', 3),
        s('AEF-1024', 'Estadística Inferencial I', 3, true),
        s('INJ-1011', 'Estudio del Trabajo I', 3),
      ],
      4: [
        s('INC-1023', 'Procesos de Fabricación', 4),
        s('INF-1013', 'Física', 4, true),
        s('AEC-1001', 'Algoritmos y Lenguajes de Programación', 4),
        s('INC-1018', 'Investigación de Operaciones I', 4, true),
        s('AEF-1025', 'Estadística Inferencial II', 4, true),
        s('INJ-1012', 'Estudio del Trabajo II', 4),
      ],
      5: [
        s('INC-1001', 'Administración de Operaciones I', 5),
        s('INC-1016', 'Higiene y Seguridad Industrial', 5),
        s('IND-1014', 'Gestión de Costos', 5),
        s('INC-1019', 'Investigación de Operaciones II', 5, true),
        s('INF-1007', 'Control Estadístico de la Calidad', 5, true),
        s('INC-1010', 'Ergonomía', 5),
      ],
      6: [
        s('INC-1002', 'Administración de Operaciones II', 6),
        s('INC-1003', 'Administración del Mantenimiento', 6),
        s('INJ-1028', 'Simulación', 6, true),
        s('INC-1017', 'Ingeniería Económica', 6, true),
        s('ACA-0909', 'Taller de Investigación I', 6),
        s('INC-1015', 'Ingeniería de Sistemas', 6),
      ],
      7: [
        s('INC-1021', 'Planeación Financiera', 7),
        s('INC-1020', 'Planeación y Diseño de Instalaciones', 7),
        s('INJ-1027', 'Sistemas de Manufactura', 7),
        s('INM-1022', 'Logística y Cadenas de Suministro', 7),
        s('ACA-0910', 'Taller de Investigación II', 7),
        s('INC-1013', 'Gestión de los Sistemas de Calidad', 7),
      ],
      8: [
        s('INC-1012', 'Formulación y Evaluación de Proyectos', 8, true),
        s('INC-1026', 'Relaciones Industriales', 8),
        s('IND-2301', 'Manufactura Esbelta y Six Sigma', 8),
        s('IND-2302', 'Automatización de Procesos Industriales', 8),
        s('IND-2303', 'Gestión de la Innovación Tecnológica', 8),
      ],
      9: [
        s('IND-2304', 'Seminario de Productividad y Calidad', 9),
        s('IND-2305', 'Dirección Estratégica de Operaciones', 9),
        s('RES-0901', 'Residencia Profesional', 9),
      ],
    },
  },
  {
    code: 'MEC',
    name: 'Ingeniería Mecánica',
    shortName: 'Mecánica',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'M',
    curriculumBySemester: {
      1: [
        s('MEC-1025', 'Química', 1, true),
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('ACA-0907', 'Taller de Ética', 1),
        s('MEF-1007', 'Dibujo Mecánico', 1),
        s('AEC-1047', 'Metrología y Normalización', 1),
        s('ACC-0906', 'Fundamentos de Investigación', 1),
      ],
      2: [
        s('AEF-1052', 'Probabilidad y Estadística', 2, true),
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('ACF-0903', 'Álgebra Lineal', 2, true),
        s('MEC-1015', 'Ingeniería de Materiales Metálicos', 2),
        s('MED-1001', 'Algoritmos y Programación', 2),
        s('ACD-0908', 'Desarrollo Sustentable', 2),
      ],
      3: [
        s('MEF-1011', 'Estática', 3, true),
        s('ACF-0904', 'Cálculo Vectorial', 3, true),
        s('MEC-1016', 'Ingeniería de Materiales No Metálicos', 3),
        s('MEC-1005', 'Calidad', 3),
        s('MEC-1006', 'Contabilidad y Costos', 3),
        s('MEF-1010', 'Electromagnetismo', 3, true),
      ],
      4: [
        s('MEF-1008', 'Dinámica', 4, true),
        s('ACF-0905', 'Ecuaciones Diferenciales', 4, true),
        s('MEJ-1022', 'Mecánica de Materiales I', 4, true),
        s('MEC-1024', 'Procesos de Manufactura', 4),
        s('MEF-1026', 'Sistemas Electrónicos', 4),
        s('MEC-1021', 'Métodos Numéricos', 4),
      ],
      5: [
        s('MEF-1020', 'Mecanismos', 5, true),
        s('MEJ-1023', 'Mecánica de Materiales II', 5, true),
        s('MEF-1027', 'Termodinámica', 5, true),
        s('MEF-1019', 'Mecánica de Fluidos', 5, true),
        s('MEF-1006', 'Circuitos y Máquinas Eléctricas', 5),
        s('ACA-0909', 'Taller de Investigación I', 5),
      ],
      6: [
        s('MEF-1009', 'Diseño Mecánico I', 6, true),
        s('MEF-1028', 'Transferencia de Calor', 6, true),
        s('MEF-1018', 'Máquinas de Fluidos Incompresibles', 6),
        s('MEJ-1029', 'Vibraciones Mecánicas', 6, true),
        s('MEF-1017', 'Instrumentación y Control', 6),
        s('ACA-0910', 'Taller de Investigación II', 6),
      ],
      7: [
        s('MEF-1010B', 'Diseño Mecánico II', 7, true),
        s('MEF-1019B', 'Máquinas de Fluidos Compresibles', 7),
        s('MEF-1025', 'Sistemas de Generación de Energía', 7),
        s('MEF-1004', 'Automatización Industrial', 7),
        s('MEC-1013', 'Gestión de Proyectos', 7),
        s('MEC-1014', 'Higiene y Seguridad Industrial', 7),
      ],
      8: [
        s('MEF-1024', 'Refrigeración y Aire Acondicionado', 8),
        s('MEC-1019', 'Mantenimiento Industrial', 8),
        s('MEC-2301', 'Manufactura Asistida por Computadora (CAD/CAM)', 8),
        s('MEC-2302', 'Análisis por Elemento Finito', 8, true),
        s('MEC-2303', 'Diseño de Herramentales', 8),
      ],
      9: [
        s('MEC-2304', 'Seminario de Diseño Mecánico Aplicado', 9),
        s('MEC-2305', 'Sistemas Hidráulicos y Neumáticos Avanzados', 9),
        s('RES-0902', 'Residencia Profesional', 9),
      ],
    },
  },
  {
    code: 'ELE',
    name: 'Ingeniería Electrónica',
    shortName: 'Electrónica',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'E',
    curriculumBySemester: {
      1: [
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('ELC-1018', 'Mecánica Clásica', 1, true),
        s('ELC-1023', 'Química', 1),
        s('ACA-0907', 'Taller de Ética', 1),
        s('ACC-0906', 'Fundamentos de Investigación', 1),
        s('ELC-1007', 'Comunicación Humana', 1),
      ],
      2: [
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('ACF-0903', 'Álgebra Lineal', 2, true),
        s('AEF-1052', 'Probabilidad y Estadística', 2),
        s('ACD-0908', 'Desarrollo Sustentable', 2),
        s('ELC-1017', 'Mediciones Eléctricas', 2),
        s('ELC-1028', 'Tópicos Selectos de Física', 2, true),
      ],
      3: [
        s('ACF-0904', 'Cálculo Vectorial', 3, true),
        s('ACF-0905', 'Ecuaciones Diferenciales', 3, true),
        s('ELF-1004', 'Circuitos Eléctricos I', 3, true),
        s('ELC-1016', 'Marco Legal de la Empresa', 3),
        s('ELC-1005', 'Análisis Numérico', 3),
        s('ELF-1011', 'Diseño Digital', 3, true),
      ],
      4: [
        s('ELF-1005', 'Circuitos Eléctricos II', 4, true),
        s('ELF-1009', 'Diodos y Transistores', 4, true),
        s('ELF-1027', 'Teoría Electromagnética', 4, true),
        s('ELF-1016', 'Máquinas Eléctricas', 4),
        s('ELF-1012', 'Diseño Digital con VHDL', 4),
        s('ELC-1008', 'Desarrollo Profesional', 4),
      ],
      5: [
        s('ELF-1006', 'Control I', 5, true),
        s('ELF-1010', 'Diseño con Transistores', 5, true),
        s('ELF-1014', 'Fundamentos Financieros', 5),
        s('ELF-1019', 'Microcontroladores', 5, true),
        s('ELF-1022', 'Programación Visual', 5),
        s('ACA-0909', 'Taller de Investigación I', 5),
      ],
      6: [
        s('ELF-1007', 'Control II', 6, true),
        s('ELF-1002', 'Amplificadores Operacionales', 6, true),
        s('ELF-1015', 'Instrumentación', 6),
        s('ELF-1021', 'Optoelectrónica', 6),
        s('ELF-1018', 'Introducción a las Telecomunicaciones', 6),
        s('ACA-0910', 'Taller de Investigación II', 6),
      ],
      7: [
        s('ELF-1008', 'Control Digital', 7, true),
        s('ELF-1009B', 'Controladores Lógicos Programables (PLC)', 7),
        s('ELF-1013', 'Electrónica de Potencia Aplicada', 7, true),
        s('ELF-1025', 'Sistemas Embebidos', 7),
        s('ELC-1001', 'Administración Gerencial', 7),
        s('ELE-2301', 'Redes Industriales', 7),
      ],
      8: [
        s('ELE-2302', 'Procesamiento Digital de Señales', 8, true),
        s('ELE-2303', 'Robótica Industrial', 8),
        s('ELE-2304', 'Internet de las Cosas (IoT) Industrial', 8),
        s('ELE-2305', 'Sistemas SCADA y Telemetría', 8),
        s('ELE-2306', 'Formulación de Proyectos Electrónicos', 8),
      ],
      9: [
        s('ELE-2307', 'Seminario de Automatización Avanzada', 9),
        s('ELE-2308', 'Compatibilidad Electromagnética', 9),
        s('RES-0903', 'Residencia Profesional', 9),
      ],
    },
  },
  {
    code: 'IGE',
    name: 'Ingeniería en Gestión Empresarial',
    shortName: 'Gestión Empresarial',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'G',
    curriculumBySemester: {
      1: [
        s('ACC-0906', 'Fundamentos de Investigación', 1),
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('GEC-0905', 'Desarrollo Humano', 1),
        s('GEC-0909', 'Fundamentos de Gestión Empresarial', 1),
        s('GEC-0908', 'Fundamentos de Física', 1, true),
        s('GEC-0910', 'Fundamentos de Química', 1),
      ],
      2: [
        s('AEB-1082', 'Software de Aplicación Ejecutivo', 2),
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('GED-0904', 'Contabilidad Orientada a los Negocios', 2, true),
        s('GEC-0906', 'Dinámica Social', 2),
        s('ACA-0907', 'Taller de Ética', 2),
        s('GEC-0915', 'Legislación Laboral', 2),
      ],
      3: [
        s('AEC-1078', 'Marco Legal de las Organizaciones', 3),
        s('AEF-1052', 'Probabilidad y Estadística Descriptiva', 3, true),
        s('GED-0903', 'Costos Empresariales', 3, true),
        s('GEC-0913', 'Habilidades Directivas I', 3),
        s('GEF-0907', 'Economía Empresarial', 3),
        s('ACF-0903', 'Álgebra Lineal', 3, true),
      ],
      4: [
        s('GED-0914', 'Ingeniería Económica', 4, true),
        s('AEF-1024', 'Estadística Inferencial I', 4, true),
        s('GED-0916', 'Instrumentos de Presupuestación Empresarial', 4),
        s('GEC-0914', 'Habilidades Directivas II', 4),
        s('GEF-0908', 'Entorno Macroeconómico', 4),
        s('GED-0917', 'Investigación de Operaciones', 4, true),
      ],
      5: [
        s('GEF-0911', 'Finanzas en las Organizaciones', 5, true),
        s('AEF-1025', 'Estadística Inferencial II', 5, true),
        s('GED-0912', 'Gestión de la Producción I', 5),
        s('GED-0911', 'Gestión del Capital Humano', 5),
        s('ACA-0909', 'Taller de Investigación I', 5),
        s('GED-0918', 'Mercadotecnia', 5),
      ],
      6: [
        s('GEF-0901', 'Administración de la Salud y Seguridad Ocupacional', 6),
        s('GEF-0909', 'El Emprendedor y la Innovación', 6),
        s('GED-0913', 'Gestión de la Producción II', 6),
        s('GED-0921', 'Sistemas de Información de Mercadotecnia', 6),
        s('ACA-0910', 'Taller de Investigación II', 6),
        s('GED-0907', 'Diseño Organizacional', 6),
      ],
      7: [
        s('GED-0902', 'Calidad Aplicada a la Gestión Empresarial', 7),
        s('GEF-0919', 'Plan de Negocios', 7),
        s('GED-0910', 'Gestión Estratégica', 7),
        s('ACD-0908', 'Desarrollo Sustentable', 7),
        s('GED-0919', 'Mercadotecnia Electrónica', 7),
        s('IGE-2301', 'Comercio Internacional y Aduanas', 7),
      ],
      8: [
        s('GED-0901', 'Cadena de Suministros', 8),
        s('IGE-2302', 'Auditoría Administrativa y Financiera', 8, true),
        s('IGE-2303', 'Inteligencia de Mercados', 8),
        s('IGE-2304', 'Consultoría Empresarial', 8),
        s('IGE-2305', 'Gestión Fiscal Corporativa', 8),
      ],
      9: [
        s('IGE-2306', 'Seminario de Dirección Empresarial', 9),
        s('IGE-2307', 'Evaluación de Riesgos Financieros', 9),
        s('RES-0904', 'Residencia Profesional', 9),
      ],
    },
  },
  {
    code: 'IER',
    name: 'Ingeniería en Energías Renovables',
    shortName: 'Energías Renovables',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'R',
    curriculumBySemester: {
      1: [
        s('ERC-1022', 'Química', 1, true),
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('ACC-0906', 'Fundamentos de Investigación', 1),
        s('ACA-0907', 'Taller de Ética', 1),
        s('ERC-1007', 'Dibujo Técnico', 1),
        s('ERC-1003', 'Biología', 1),
      ],
      2: [
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('ACF-0903', 'Álgebra Lineal', 2, true),
        s('AEF-1052', 'Probabilidad y Estadística', 2),
        s('ERF-1010', 'Estática y Dinámica', 2, true),
        s('ERC-1021', 'Programación', 2),
        s('ACD-0908', 'Desarrollo Sustentable', 2),
      ],
      3: [
        s('ACF-0904', 'Cálculo Vectorial', 3, true),
        s('ACF-0905', 'Ecuaciones Diferenciales', 3, true),
        s('ERF-1008', 'Electricidad y Magnetismo', 3, true),
        s('ERF-1027', 'Termodinámica', 3, true),
        s('ERC-1025', 'Tecnología e Ingeniería de Materiales', 3),
        s('ERC-1018', 'Metrología Mecánica y Eléctrica', 3),
      ],
      4: [
        s('ERF-1004', 'Circuitos Eléctricos I', 4, true),
        s('ERF-1016', 'Mecánica de Fluidos', 4, true),
        s('ERF-1028', 'Transferencia de Calor', 4, true),
        s('ERC-1002', 'Bioquímica', 4),
        s('ERC-1019', 'Óptica y Semiconductores', 4),
        s('ERC-1017', 'Métodos Numéricos', 4),
      ],
      5: [
        s('ERF-1005', 'Circuitos Eléctricos II', 5, true),
        s('ERF-1009', 'Electrónica Analógica y de Potencia', 5, true),
        s('ERF-1014', 'Máquinas Hidráulicas', 5),
        s('ERF-1013', 'Instrumentación y Control', 5),
        s('ERF-1024', 'Sistemas Térmicos', 5),
        s('ACA-0909', 'Taller de Investigación I', 5),
      ],
      6: [
        s('ERF-1015', 'Máquinas Eléctricas', 6, true),
        s('ERF-1023', 'Sistemas Solares Térmicos', 6),
        s('ERF-1022', 'Sistemas Solares Fotovoltaicos', 6, true),
        s('ERF-1006', 'Comportamiento Humano en las Organizaciones', 6),
        s('ERF-1012', 'Energía de la Biomasa', 6),
        s('ACA-0910', 'Taller de Investigación II', 6),
      ],
      7: [
        s('ERF-1011', 'Energía Eólica', 7, true),
        s('ERF-1020', 'Refrigeración y Aire Acondicionado Solar', 7),
        s('ERF-1001', 'Administración y Contabilidad', 7),
        s('ERF-1003', 'Bioclimática en Edificaciones', 7),
        s('ERF-1019', 'Microredes y Almacenamiento de Energía', 7),
        s('ERF-1014B', 'Ingeniería Económica Energética', 7),
      ],
      8: [
        s('IER-2301', 'Auditoría y Eficiencia Energética', 8),
        s('IER-2302', 'Formulación y Evaluación de Proyectos Energéticos', 8, true),
        s('IER-2303', 'Integración a la Red Eléctrica Nacional', 8),
        s('IER-2304', 'Hidrógeno Verde y Celdas de Combustible', 8),
        s('IER-2305', 'Marco Regulatorio Energético', 8),
      ],
      9: [
        s('IER-2306', 'Seminario de Transición Energética', 9),
        s('IER-2307', 'Gestión de Parques Solares y Eólicos', 9),
        s('RES-0905', 'Residencia Profesional', 9),
      ],
    },
  },
  {
    code: 'INF',
    name: 'Ingeniería Informática',
    shortName: 'Informática',
    level: 'Licenciatura',
    status: 'active',
    matriculaPrefix: 'F',
    curriculumBySemester: {
      1: [
        s('AEF-1032', 'Fundamentos de Programación', 1, true),
        s('IFC-1001', 'Administración para Informática', 1),
        s('ACA-0907', 'Taller de Ética', 1),
        s('ACF-0901', 'Cálculo Diferencial', 1, true),
        s('ACC-0906', 'Fundamentos de Investigación', 1),
        s('AEF-1041', 'Matemáticas Discretas', 1, true),
      ],
      2: [
        s('AED-1286', 'Programación Orientada a Objetos', 2, true),
        s('IFC-1007', 'Contabilidad Financiera', 2),
        s('ACF-0902', 'Cálculo Integral', 2, true),
        s('ACF-0903', 'Álgebra Lineal', 2, true),
        s('IFC-1012', 'Física para Informática', 2),
        s('AEF-1052', 'Probabilidad y Estadística', 2),
      ],
      3: [
        s('AED-1026', 'Estructura de Datos', 3, true),
        s('IFC-1008', 'Costos Empresariales', 3),
        s('IFC-1020', 'Sistemas Electrónicos para Informática', 3),
        s('IFC-1013', 'Fundamentos de Sistemas de Información', 3),
        s('IFD-1014', 'Fundamentos de Telecomunicaciones', 3),
        s('ACD-0908', 'Desarrollo Sustentable', 3),
      ],
      4: [
        s('IFF-1002', 'Administración de los Recursos y Función Informática', 4),
        s('AEF-1031', 'Fundamentos de Bases de Datos', 4, true),
        s('IFC-1004', 'Arquitectura de Computadoras', 4, true),
        s('IFC-1015', 'Ingeniería de Software', 4),
        s('IFC-1016', 'Investigación de Operaciones', 4, true),
        s('IFD-1021', 'Sistemas Operativos I', 4),
      ],
      5: [
        s('IFC-1005', 'Auditoría en Informática', 5),
        s('IFF-1024', 'Taller de Bases de Datos', 5, true),
        s('IFF-1019', 'Redes de Computadoras', 5, true),
        s('IFF-1003', 'Análisis y Modelado de Sistemas de Información', 5),
        s('IFD-1022', 'Sistemas Operativos II', 5),
        s('ACA-0909', 'Taller de Investigación I', 5),
      ],
      6: [
        s('IFC-1025', 'Taller de Legislación Informática', 6),
        s('IFF-1026', 'Tópicos de Bases de Datos', 6, true),
        s('IFF-1017', 'Interconectividad de Redes', 6, true),
        s('IFF-1010', 'Desarrollo de Aplicaciones Web', 6),
        s('IFF-1009', 'Desarrollo e Implementación de Sistemas de Información', 6),
        s('ACA-0910', 'Taller de Investigación II', 6),
      ],
      7: [
        s('IFC-1006', 'Calidad en los Sistemas de Información', 7),
        s('IFF-1011', 'Desarrollo de Aplicaciones para Dispositivos Móviles', 7),
        s('IFF-1001', 'Administración de Servidores', 7),
        s('IFF-1023', 'Seguridad Informática', 7, true),
        s('IFC-1011', 'Estrategias de Gestión de Servicios de TI', 7),
        s('INF-2301', 'Computación en la Nube', 7),
      ],
      8: [
        s('IFF-1014', 'Inteligencia de Negocios', 8),
        s('INF-2302', 'Ciencia de Datos Aplicada', 8, true),
        s('INF-2303', 'Arquitectura de Microservicios y DevOps', 8),
        s('INF-2304', 'Formulación de Proyectos de TI', 8),
        s('INF-2305', 'Ciberseguridad Defensiva', 8),
      ],
      9: [
        s('INF-2306', 'Seminario de Ingeniería de Software', 9),
        s('INF-2307', 'Gobierno de Tecnologías de Información', 9),
        s('RES-0906', 'Residencia Profesional', 9),
      ],
    },
  },
  // Programas preparados en catálogo (aún sin retícula completa; no rompen el sistema)
  {
    code: 'MCT',
    name: 'Ingeniería Mecatrónica',
    shortName: 'Mecatrónica',
    level: 'Licenciatura',
    status: 'planned',
    matriculaPrefix: 'C',
    curriculumBySemester: {},
  },
  {
    code: 'MII',
    name: 'Maestría en Ingeniería Industrial',
    shortName: 'Maestría Industrial',
    level: 'Posgrado',
    status: 'planned',
    matriculaPrefix: 'P',
    curriculumBySemester: {},
  },
]

export const ACTIVE_CAREERS = CAREER_CATALOG.filter((c) => c.status === 'active')

export function getCareerByCode(code: string): CareerDefinition | undefined {
  return CAREER_CATALOG.find((c) => c.code === code)
}

export function getCareerByName(name: string): CareerDefinition | undefined {
  const norm = name
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .trim()
  return CAREER_CATALOG.find(
    (c) =>
      c.name
        .normalize('NFD')
        .replace(/[\u0300-\u036f]/g, '')
        .toLowerCase() === norm,
  )
}

export function getSubjectsForCareerSemester(
  careerCode: CareerCode,
  semester: number,
): CareerSubject[] {
  const career = getCareerByCode(careerCode)
  return career?.curriculumBySemester[semester] ?? []
}

// ============================================================================
// 3. 20 Tutores — estrictamente 1 carrera y 1 semestre habilitado por tutor
// ============================================================================

interface TutorBaseBlueprint {
  clave: string
  fullName: string
  department: string
  careerCode: CareerCode
  oddSemester: number
  evenSemester: number
  shift: 'Matutino' | 'Nocturno'
  classroom: string
}

const TUTOR_BLUEPRINTS: TutorBaseBlueprint[] = [
  // D0001 (usuario demo) y D0002 (usuario2 demo)
  { clave: 'D0001', fullName: 'Ing. Carlos Alberto Mendoza Gómez', department: 'Ingeniería Industrial', careerCode: 'IND', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'A-101' },
  { clave: 'D0002', fullName: 'M.C. Laura Elena Sánchez Morales', department: 'Sistemas e Informática', careerCode: 'INF', oddSemester: 3, evenSemester: 4, shift: 'Matutino', classroom: 'L-204' },
  // Resto de los 20 tutores cubriendo las 6 carreras y todos los semestres habilitados
  { clave: 'D0003', fullName: 'Dr. Roberto García Villarreal', department: 'Metal-Mecánica', careerCode: 'MEC', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'B-102' },
  { clave: 'D0004', fullName: 'Ing. Patricia Guadalupe Garza Reyes', department: 'Eléctrica y Electrónica', careerCode: 'ELE', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'C-105' },
  { clave: 'D0005', fullName: 'Lic. Fernando Ortiz Domínguez', department: 'Ciencias Económico-Administrativas', careerCode: 'IGE', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'D-103' },
  { clave: 'D0006', fullName: 'M.A. Silvia Margarita Treviño Luna', department: 'Energías Renovables', careerCode: 'IER', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'E-101' },
  { clave: 'D0007', fullName: 'Ing. José Manuel Martínez López', department: 'Sistemas e Informática', careerCode: 'INF', oddSemester: 1, evenSemester: 2, shift: 'Matutino', classroom: 'L-101' },
  { clave: 'D0008', fullName: 'M.C. Juan Antonio Jiménez Pérez', department: 'Ingeniería Industrial', careerCode: 'IND', oddSemester: 3, evenSemester: 4, shift: 'Nocturno', classroom: 'A-203' },
  { clave: 'D0009', fullName: 'Ing. Julia Alejandra Morales Castro', department: 'Metal-Mecánica', careerCode: 'MEC', oddSemester: 3, evenSemester: 4, shift: 'Matutino', classroom: 'B-201' },
  { clave: 'D0010', fullName: 'Ing. Javier Eduardo Castillo Flores', department: 'Eléctrica y Electrónica', careerCode: 'ELE', oddSemester: 3, evenSemester: 4, shift: 'Nocturno', classroom: 'C-202' },
  { clave: 'D0011', fullName: 'M.A. Brenda Lizeth Navarro Ramos', department: 'Ciencias Económico-Administrativas', careerCode: 'IGE', oddSemester: 3, evenSemester: 4, shift: 'Nocturno', classroom: 'D-204' },
  { clave: 'D0012', fullName: 'Ing. Raúl Hernández Vela', department: 'Energías Renovables', careerCode: 'IER', oddSemester: 3, evenSemester: 4, shift: 'Matutino', classroom: 'E-202' },
  { clave: 'D0013', fullName: 'M.C. Alejandro Ruiz Lozano', department: 'Ingeniería Industrial', careerCode: 'IND', oddSemester: 5, evenSemester: 6, shift: 'Matutino', classroom: 'A-301' },
  { clave: 'D0014', fullName: 'Ing. Sonia Patricia Morales Peña', department: 'Metal-Mecánica', careerCode: 'MEC', oddSemester: 5, evenSemester: 6, shift: 'Nocturno', classroom: 'B-302' },
  { clave: 'D0015', fullName: 'Ing. Miguel Ángel Delgado Ramos', department: 'Eléctrica y Electrónica', careerCode: 'ELE', oddSemester: 5, evenSemester: 6, shift: 'Matutino', classroom: 'C-301' },
  { clave: 'D0016', fullName: 'Lic. María del Carmen Flores Navarro', department: 'Ciencias Económico-Administrativas', careerCode: 'IGE', oddSemester: 5, evenSemester: 6, shift: 'Matutino', classroom: 'D-301' },
  { clave: 'D0017', fullName: 'Dr. Eduardo Iván Salazar Fuentes', department: 'Energías Renovables', careerCode: 'IER', oddSemester: 7, evenSemester: 8, shift: 'Nocturno', classroom: 'E-304' },
  { clave: 'D0018', fullName: 'M.C. Claudia Verónica Cepeda Ríos', department: 'Sistemas e Informática', careerCode: 'INF', oddSemester: 7, evenSemester: 8, shift: 'Nocturno', classroom: 'L-305' },
  { clave: 'D0019', fullName: 'Ing. Gerardo Daniel Tijerina Peña', department: 'Ingeniería Industrial', careerCode: 'IND', oddSemester: 7, evenSemester: 8, shift: 'Nocturno', classroom: 'A-401' },
  { clave: 'D0020', fullName: 'Dra. Norma Leticia Valdés Cantú', department: 'Metal-Mecánica', careerCode: 'MEC', oddSemester: 9, evenSemester: 8, shift: 'Nocturno', classroom: 'B-402' },
]

export function getSeedTutorsForPeriod(periodoId: number): DemoTutor[] {
  const period = resolveAcademicPeriodById(periodoId)
  const isOdd = period.semesterParity === 'odd'

  return TUTOR_BLUEPRINTS.map((bp) => {
    const career = getCareerByCode(bp.careerCode)!
    const sem = isOdd ? bp.oddSemester : bp.evenSemester
    const shiftSuffix = bp.shift === 'Nocturno' ? 'N' : 'A'
    return {
      clave: bp.clave,
      fullName: bp.fullName,
      department: bp.department,
      careerCode: bp.careerCode,
      careerName: career.name,
      assignedSemester: sem,
      semesterLabel: formatSemesterLabel(sem),
      groupName: `${sem}°${shiftSuffix}`,
      shift: bp.shift,
      classroom: bp.classroom,
    }
  })
}

export function getSeedTutorByClave(periodoId: number, docenteClave: string): DemoTutor | undefined {
  return getSeedTutorsForPeriod(periodoId).find((t) => t.clave === docenteClave)
}

// ============================================================================
// 4. Generador determinista de matrícula (40 en 1°, reducción 1–5/sem, 5–10 final)
//    + bajas tipificadas + recursadores (~10 por carrera en materias previas)
// ============================================================================

const FIRST_NAMES = [
  'Ana Sofía', 'Luis Fernando', 'Jorge Eduardo', 'Mateo Alejandro', 'Mariana Lizeth',
  'Diego Alejandro', 'Valeria Guadalupe', 'Sofía Valentina', 'Carlos Emiliano', 'Andrea Michelle',
  'Jesús Adrián', 'Paola Berenice', 'Ángel Gabriel', 'Camila Fernanda', 'Sebastián Iván',
  'Ximena Alejandra', 'Héctor Mauricio', 'Daniela Estefanía', 'Rodrigo Gael', 'Fátima Araceli',
  'Alan Ricardo', 'Gabriela Denisse', 'Érik Oswaldo', 'Karla Patricia', 'César Armando',
  'Natalia Abigail', 'Marco Antonio', 'Renata Montserrat', 'José Luis', 'Lucía Carolina',
  'Omar Gerardo', 'Melissa Janeth', 'Brayan Alexis', 'Estrella Sarai', 'David Uriel',
  'Alejandra Yadira', 'Kevin Yahir', 'Perla Esmeralda', 'Raúl Antonio', 'Abril Carolina',
]

const LAST_NAMES_1 = [
  'Rodríguez', 'Torres', 'Morales', 'Garza', 'Cantú', 'Ramírez', 'Pérez', 'Herrera',
  'Martínez', 'Hernández', 'López', 'González', 'Sánchez', 'Flores', 'Villarreal',
  'Castillo', 'Ortiz', 'Salazar', 'Treviño', 'Ríos', 'Delgado', 'Navarro', 'Cepeda', 'Valdés',
]

const LAST_NAMES_2 = [
  'Fuentes', 'Aguilar', 'Dávila', 'Silva', 'Ortiz', 'Castillo', 'Ramos', 'Lozano',
  'Gómez', 'Reyes', 'Domínguez', 'Luna', 'Peña', 'Vela', 'Castro', 'Mendoza',
  'Chávez', 'Guerrero', 'Campos', 'Medina', 'Rojas', 'Escobar', 'Ibarra', 'Pacheco',
]

const DROPOUT_REASONS: DropoutReason[] = [
  'baja_temporal',
  'baja_definitiva',
  'cambio_carrera',
  'desercion_academica',
]

export const DROPOUT_REASON_LABELS: Record<DropoutReason, string> = {
  baja_temporal: 'Baja temporal',
  baja_definitiva: 'Baja definitiva',
  cambio_carrera: 'Cambio de carrera',
  desercion_academica: 'Deserción académica',
}

/**
 * Curva de retención determinista por carrera (semestres 1 a 9):
 * - Inicia exactamente en 40 en 1.er semestre.
 * - Reduce entre 1 y 5 alumnos por semestre consecutivo.
 * - Semestres finales (8° y 9°) conservan entre 5 y 10 alumnos (nunca 0).
 */
const CAREER_SEMESTER_COHORTS: Record<string, Record<number, number>> = {
  IND: { 1: 40, 2: 36, 3: 32, 4: 28, 5: 23, 6: 19, 7: 15, 8: 10, 9: 8 },
  MEC: { 1: 40, 2: 35, 3: 30, 4: 26, 5: 21, 6: 17, 7: 13, 8: 9, 9: 6 },
  ELE: { 1: 40, 2: 35, 3: 31, 4: 27, 5: 22, 6: 17, 7: 13, 8: 9, 9: 7 },
  IGE: { 1: 40, 2: 37, 3: 33, 4: 29, 5: 25, 6: 20, 7: 15, 8: 10, 9: 9 },
  IER: { 1: 40, 2: 36, 3: 31, 4: 26, 5: 21, 6: 16, 7: 12, 8: 8, 9: 5 },
  INF: { 1: 40, 2: 36, 3: 32, 4: 27, 5: 23, 6: 18, 7: 14, 8: 10, 9: 7 },
}

function buildStudentName(seedIndex: number): string {
  const first = FIRST_NAMES[seedIndex % FIRST_NAMES.length]
  const last1 = LAST_NAMES_1[Math.floor(seedIndex / 3) % LAST_NAMES_1.length]
  const last2 = LAST_NAMES_2[(Math.floor(seedIndex / 7) + seedIndex) % LAST_NAMES_2.length]
  return `${first} ${last1} ${last2}`
}

function buildMatricula(prefix: string, yearShort: number, careerIdx: number, sem: number, idx: number): string {
  const intakeYear = Math.max(18, yearShort - Math.floor((sem - 1) / 2))
  const yy = String(intakeYear).padStart(2, '0')
  const cc = String(careerIdx + 1).padStart(2, '0')
  const ss = String(sem)
  const nn = String(idx + 1).padStart(3, '0')
  return `${prefix}${yy}${cc}${ss}${nn}`
}

export function getSeedDatasetForPeriod(periodoId: number): PeriodDemoDataset {
  const cached = datasetCache.get(periodoId)
  if (cached) return cached

  const period = resolveAcademicPeriodById(periodoId)
  const tutors = getSeedTutorsForPeriod(periodoId)
  const yearShort = Number(String(period.year).slice(-2))
  const students: DemoStudent[] = []
  const dropouts: DemoDropoutRecord[] = []

  ACTIVE_CAREERS.forEach((career, careerIdx) => {
    const cohortCurve = CAREER_SEMESTER_COHORTS[career.code]
    const firstEnabledSem = period.enabledSemesters[0] // 1 en Ago-Dic, 2 en Feb-Jun
    const targetPrevSubjects = getSubjectsForCareerSemester(career.code, firstEnabledSem)
    const toughSubjects = targetPrevSubjects.filter((sub) => sub.isHighFailure)
    const fallbackRetakeSubjects =
      toughSubjects.length > 0 ? toughSubjects : targetPrevSubjects.slice(0, 2)

    for (const sem of period.enabledSemesters) {
      const activeCount = cohortCurve[sem] ?? 8
      const prevSem = Math.max(1, sem - 1)
      const prevCount = sem === 1 ? 42 : (cohortCurve[prevSem] ?? activeCount + 3)
      const droppedCount = Math.max(1, Math.min(5, prevCount - activeCount))

      for (let i = 0; i < activeCount; i++) {
        const seedIdx = careerIdx * 313 + sem * 47 + i
        const matricula = buildMatricula(career.matriculaPrefix, yearShort, careerIdx, sem, i)
        const fullName = buildStudentName(seedIdx)
        const shift: 'Matutino' | 'Nocturno' = sem >= 7 || i % 4 === 3 ? 'Nocturno' : 'Matutino'

        // Recursadores: ~10 alumnos por carrera desde 3.er semestre (o 4.° en periodo par)
        // recursan una materia reprobada de 1.er semestre (o 2.° en periodo par) junto al grupo base.
        const retakingSubjects: DemoRetakingEnrollment[] = []
        const isRetakerCohort =
          (period.semesterParity === 'odd' && sem === 3 && i < 10) ||
          (period.semesterParity === 'even' && sem === 4 && i < 10)
        if (isRetakerCohort && fallbackRetakeSubjects.length > 0) {
          const subject = fallbackRetakeSubjects[i % fallbackRetakeSubjects.length]
          retakingSubjects.push({
            careerCode: career.code,
            targetSemester: firstEnabledSem,
            subjectCode: subject.code,
            subjectName: subject.name,
          })
        }

        // 3 recursadores adicionales de 5°/6° en materias de 3°/4°
        const isMidRetaker =
          ((period.semesterParity === 'odd' && sem === 5) ||
            (period.semesterParity === 'even' && sem === 6)) &&
          i < 3
        if (isMidRetaker) {
          const midTargetSem = period.semesterParity === 'odd' ? 3 : 4
          const midSubs = getSubjectsForCareerSemester(career.code, midTargetSem)
          const midTough = midSubs.filter((sub) => sub.isHighFailure)
          const picked = (midTough.length > 0 ? midTough : midSubs)[i % Math.max(1, midTough.length || midSubs.length)]
          if (picked) {
            retakingSubjects.push({
              careerCode: career.code,
              targetSemester: midTargetSem,
              subjectCode: picked.code,
              subjectName: picked.name,
            })
          }
        }

        students.push({
          matricula,
          fullName,
          careerCode: career.code,
          careerName: career.name,
          semestreBase: sem,
          shift,
          status: 'active',
          retakingSubjects,
        })
      }

      // Bajas tipificadas para el semestre
      for (let d = 0; d < droppedCount; d++) {
        const dropSeed = careerIdx * 509 + sem * 71 + d + 100
        const matricula = buildMatricula(
          career.matriculaPrefix,
          yearShort,
          careerIdx,
          sem,
          activeCount + d + 50,
        )
        const fullName = buildStudentName(dropSeed)
        const reason = DROPOUT_REASONS[(careerIdx + sem + d) % DROPOUT_REASONS.length]
        dropouts.push({
          matricula,
          fullName,
          careerCode: career.code,
          careerName: career.name,
          semester: sem,
          reason,
          reasonLabel: DROPOUT_REASON_LABELS[reason],
        })
      }
    }
  })

  const dataset: PeriodDemoDataset = {
    periodoId: period.id,
    periodLabel: period.label,
    adminLabel: period.adminLabel,
    enabledSemesters: period.enabledSemesters,
    disabledSemesters: period.disabledSemesters,
    coordinators: DEMO_COORDINATORS,
    careers: CAREER_CATALOG,
    tutors,
    students,
    dropouts,
  }

  datasetCache.set(periodoId, dataset)
  return dataset
}

export function getTutorRosterContext(
  periodoId: number,
  docenteClave: string,
): TutorRosterContext | null {
  const dataset = getSeedDatasetForPeriod(periodoId)
  const tutor = dataset.tutors.find((t) => t.clave === docenteClave)
  if (!tutor) return null

  const subjects = getSubjectsForCareerSemester(tutor.careerCode, tutor.assignedSemester)
  const regularStudents = dataset.students.filter(
    (st) =>
      st.status === 'active' &&
      st.careerCode === tutor.careerCode &&
      st.semestreBase === tutor.assignedSemester,
  )

  const retakerStudents: RosterStudentEntry[] = []
  for (const st of dataset.students) {
    if (st.status !== 'active' || st.careerCode !== tutor.careerCode) continue
    const matchingRetake = st.retakingSubjects.find(
      (r) => r.careerCode === tutor.careerCode && r.targetSemester === tutor.assignedSemester,
    )
    if (matchingRetake) {
      retakerStudents.push({
        matricula: st.matricula,
        fullName: st.fullName,
        semestreBase: st.semestreBase,
        isRetaker: true,
        retakingSubjectCode: matchingRetake.subjectCode,
        retakingSubjectName: matchingRetake.subjectName,
        displayName: `${st.fullName} [Recursador ${st.semestreBase}° · ${matchingRetake.subjectName}]`,
      })
    }
  }

  const combinedRoster: RosterStudentEntry[] = [
    ...regularStudents.map((st) => ({
      matricula: st.matricula,
      fullName: st.fullName,
      semestreBase: st.semestreBase,
      isRetaker: false,
      displayName: st.fullName,
    })),
    ...retakerStudents,
  ]

  const dropouts = dataset.dropouts.filter(
    (d) => d.careerCode === tutor.careerCode && d.semester === tutor.assignedSemester,
  )

  return {
    tutor,
    subjects,
    regularStudents,
    retakerStudents,
    combinedRoster,
    dropouts,
  }
}

// Exponer utilidades de control en DevTools para limpieza rápida al conectar BD real
if (typeof window !== 'undefined') {
  const win = window as unknown as {
    __TECNM_DEMO__?: {
      isDemoSeedEnabled: typeof isDemoSeedEnabled
      setDemoSeedEnabled: typeof setDemoSeedEnabled
      resetDemoSeed: typeof resetDemoSeed
      getSeedDatasetForPeriod: typeof getSeedDatasetForPeriod
    }
  }
  win.__TECNM_DEMO__ = {
    isDemoSeedEnabled,
    setDemoSeedEnabled,
    resetDemoSeed,
    getSeedDatasetForPeriod,
  }
}
