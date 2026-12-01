import { http } from '../../../shared/api/http'
import { shouldFallbackToLocal } from '../../../shared/api/apiFallback'
import { getCachedAuthUser } from '../../auth/composables/useAuthSession'
import {
  getPeriodLabel,
  getReportWindowForEntrega,
  type EntregaNumero,
} from '../../../shared/utils/academicPeriod'
import {
  getSeedTutorsForPeriod,
  getTutorRosterContext,
  isDemoSeedEnabled,
  type DemoTutor,
} from '../../../shared/mocks/realisticSeed'
import {
  buildDeliveryContext,
  buildDocumentDueDayList,
  DELIVERY_ITEM_BLUEPRINTS,
  getTaskLockState,
  resolveBlueprintByItemKey,
  saveDueDayMapForPeriod,
} from '../utils/deliverySchedule'
import {
  getOfficialTemplateMeta,
  getOfficialTemplateUrl,
  OFFICIAL_FORMAT_TEMPLATES,
} from '../utils/templateCatalog'
import { fillOfficialTemplate } from '../utils/templateFiller'
import type {
  ComplianceFilters,
  DeliverableStatus,
  DeliverableTask,
  DeliveryContextMetadata,
  DocenteComplianceSummary,
  DocumentDueDayConfig,
  FormatComplianceOverview,
  FormatKey,
  FormatTutorEntry,
  PaginatedResponse,
  PreviewFormat,
  SaveDocumentDueDayItem,
  TemplatePreviewResult,
} from '../types/compliance'

export const MOCK_COMPLIANCE_TASKS_KEY = 'tecnm_compliance_tasks_v4'

const REFERRAL_AREAS_CYCLE = [
  'Psicología',
  'Académico',
  'Tutorías',
  'Trabajo Social',
  'Enfermería',
  'Beca Manutención',
  'Beca Transporte',
  'Beca Alimenticia',
  'Actividades Deportivas',
]

export function resolveDocenteClave(username?: string): string {
  if (!username) return 'D0001'
  if (username === 'usuario') return 'D0001'
  if (username === 'usuario2') return 'D0002'
  return username
}

function forbiddenError(message: string) {
  return {
    response: {
      status: 403,
      data: { code: 'FORBIDDEN', message },
    },
  }
}

function getCurrentAuthScope(): { isAdmin: boolean; tutorClave?: string } {
  const user = getCachedAuthUser()
  if (!user) return { isAdmin: false }
  if (user.role === 'Admin') return { isAdmin: true }
  return { isAdmin: false, tutorClave: resolveDocenteClave(user.username) }
}

function assertAdminSession(actionLabel: string): void {
  const user = getCachedAuthUser()
  if (user && user.role !== 'Admin') {
    throw forbiddenError(`Solo Coordinación puede ${actionLabel}.`)
  }
}

function assertTaskAccess(task: DeliverableTask): void {
  const scope = getCurrentAuthScope()
  if (scope.isAdmin) return
  if (task.entregaNumero === 5) {
    throw forbiddenError('El quinto informe es exclusivo de Coordinación.')
  }
  if (scope.tutorClave && task.docenteClave !== scope.tutorClave) {
    throw forbiddenError('Solo puedes consultar o editar entregables de tu propio grupo tutorado.')
  }
}

function buildSeededPayloadForTask(
  tutor: DemoTutor,
  tutorIdx: number,
  periodoId: number,
  entregaNumero: EntregaNumero,
  formatKey: FormatKey,
  itemKey: string,
  deliveryContext: DeliveryContextMetadata,
  shouldSeedContent: boolean,
): { formPayload: Record<string, unknown>; status: DeliverableStatus; delayDays: number; updatedAt?: string } {
  const roster = getTutorRosterContext(periodoId, tutor.clave)
  const subjects = roster?.subjects ?? []
  const combined = roster?.combinedRoster ?? []
  const dropouts = roster?.dropouts ?? []
  const regularCount = roster?.regularStudents.length ?? 25
  const retakerCount = roster?.retakerStudents.length ?? 0

  if (!shouldSeedContent) {
    return {
      formPayload:
        formatKey === 'SeguimientoMensual' || formatKey === 'SeguimientoFinal'
          ? { tabs: {}, observations: '', deliveryContext }
          : { checklist: [], observations: '', deliveryContext },
      status: 'Pending',
      delayDays: 0,
    }
  }

  const nowIso = new Date(Date.now() - ((tutorIdx + 1) * 3 + entregaNumero) * 3600_000).toISOString()
  const status: DeliverableStatus = (tutorIdx + entregaNumero) % 7 === 0 ? 'Late' : 'OnTime'
  const delayDays = status === 'Late' ? 1 + (tutorIdx % 3) : 0
  const periodLabel = getPeriodLabel(periodoId)

  if (formatKey === 'PlanTrabajo') {
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        semesterLabel: periodLabel,
        groupSemester: `${tutor.groupName} (${tutor.semesterLabel})`,
        career: tutor.careerName,
        shift: tutor.shift === 'Nocturno' ? 'Vespertino' : 'Matutino',
        generalObjective: `Acompañar la trayectoria académica de ${tutor.careerName} (${tutor.semesterLabel}) reduciendo reprobación y deserción.`,
        sessions: Array.from({ length: 16 }, (_, sIdx) => ({
          sessionNumber: sIdx + 1,
          dateRange: `Semana ${sIdx + 1}`,
          title: `Sesión tutorial ${sIdx + 1}`,
          objective: 'Seguimiento académico y canalización preventiva.',
          strategicActivities: 'Revisión de avances por asignatura y atención individual.',
        })),
        monthlyActivitiesConfirmed: true,
        monthlyActivitiesNotes: `Grupo con ${regularCount} alumnos regulares y ${retakerCount} recursadores en seguimiento.`,
        tutorName: tutor.fullName,
        tutorSignatureConfirmed: true,
        signatureMode: 'name_confirmation',
        deliveryContext,
      },
    }
  }

  if (formatKey === 'DiagnosticoInicial') {
    const failedCount = Math.max(2, Math.round(regularCount * (0.16 + (tutorIdx % 4) * 0.04)))
    const droppedCount = dropouts.length
    const approvedCount = Math.max(0, regularCount - failedCount - droppedCount)
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        sheetKey: 'informe_del_diagnostico',
        excelSheetName: 'Informe del Diagnóstico ',
        tutorName: tutor.fullName,
        reportDate: nowIso.slice(0, 10),
        groupName: tutor.groupName,
        shift: tutor.shift === 'Nocturno' ? 'Vespertino' : 'Matutino',
        periodLabel,
        totalReceivedStudents: regularCount + droppedCount,
        droppedOutCount: droppedCount,
        dropoutReasons: dropouts.map((d) => `${d.fullName}: ${d.reasonLabel}`).join('; '),
        approvedCount,
        failedCount,
        groupCharacteristics: `Cohorte de ${tutor.careerName} (${tutor.semesterLabel}). Incluye ${retakerCount} estudiantes recursadores en materias clave.`,
        deliveryContext,
      },
    }
  }

  if (formatKey === 'Anexo14') {
    const subjectNames = Array.from({ length: 6 }, (_, i) => subjects[i]?.name ?? `Asignatura ${i + 1}`)
    const sampleRows = combined.slice(0, Math.min(18, combined.length)).map((st, idx) => ({
      listNumber: idx + 1,
      controlNumber: st.matricula,
      studentName: st.displayName,
      incidencesBySubject: {
        0: st.isRetaker || idx % 4 === 0 ? [1, 4] : [],
        1: idx % 5 === 0 ? [2] : [],
        2: st.isRetaker ? [1] : [],
        3: [],
        4: idx % 7 === 0 ? [5] : [],
        5: [],
      },
    }))
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        instituteName: 'Instituto Tecnológico Superior de Monclova',
        career: tutor.careerName,
        semester: tutor.semesterLabel,
        monthLabel: deliveryContext.bimesterLabel,
        tutorName: tutor.fullName,
        groupName: tutor.groupName,
        classroom: tutor.classroom,
        partialEvaluation: `${entregaNumero}ra Evaluación Parcial`,
        subjects: subjectNames,
        students: sampleRows,
        individualSessions: 4 + (tutorIdx % 5),
        groupSessions: 4,
        observations: `Seguimiento bimestral (${deliveryContext.bimesterLabel}). Atención prioritaria a ${retakerCount} recursadores.`,
        reportDate: nowIso.slice(0, 10),
        tutorSignatureConfirmed: true,
        signatureMode: 'name_confirmation',
        coordinatorName: 'Lic. María Fernanda López Garza',
        deliveryContext,
      },
    }
  }

  if (formatKey === 'Anexo15') {
    const targetStudent = combined.find((s) => s.isRetaker) ?? combined[0]
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        semester: tutor.semesterLabel,
        studentControlNumber: targetStudent?.matricula ?? '',
        studentName: targetStudent?.displayName ?? '',
        passingGrade: 70,
        opcional: true,
        subjects: Array.from({ length: 7 }, (_, i) => ({
          rowNumber: i + 1,
          subjectName: subjects[i]?.name ?? '',
          topics: [
            subjects[i]?.isHighFailure ? '62' : '84',
            subjects[i]?.isHighFailure ? '58' : '80',
            subjects[i] ? '76' : '',
            '',
            '',
            '',
            '',
            '',
          ],
          observations: subjects[i]?.isHighFailure ? 'Requiere asesoría académica y seguimiento.' : '',
        })),
        deliveryContext,
      },
    }
  }

  if (formatKey === 'Anexo19AMensual') {
    const rows = Array.from({ length: 25 }, (_, idx) => {
      const st = combined[idx]
      const referred = st && (st.isRetaker || (idx + tutorIdx + entregaNumero) % 6 === 0) ? '1' : '0'
      const area =
        referred === '1'
          ? REFERRAL_AREAS_CYCLE[(tutorIdx + idx + entregaNumero) % REFERRAL_AREAS_CYCLE.length]
          : ''
      return {
        listNumber: idx + 1,
        studentName: st?.displayName ?? '',
        groupTutoringCount: st ? '2' : '',
        individualTutoringCount: st && (st.isRetaker || idx % 3 === 0) ? '1' : st ? '0' : '',
        referredCount: st ? referred : '',
        referredArea: area,
      }
    })
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        instituteName: 'Instituto Tecnológico Superior de Monclova',
        tutorName: tutor.fullName,
        reportDate: nowIso.slice(0, 10),
        educationalProgram: tutor.careerName,
        groupName: tutor.groupName,
        scheduleHour: tutor.shift === 'Nocturno' ? '18:00 - 19:00' : '10:00 - 11:00',
        students: rows,
        observations: `Reporte ${deliveryContext.reportLabel} (${deliveryContext.bimesterLabel}) — ${tutor.careerName}.`,
        deliveryDate: nowIso.slice(0, 10),
        tutorSignatureConfirmed: true,
        signatureMode: 'name_confirmation',
        coordinatorName: 'Lic. María Fernanda López Garza',
        departmentHeadName: 'M.C. Jefe de Departamento Académico',
        deliveryContext,
      },
    }
  }

  if (formatKey === 'SeguimientoMensual') {
    const attendanceRows = combined.slice(0, Math.min(25, combined.length)).map((st, idx) => ({
      listNumber: idx + 1,
      matricula: st.matricula,
      studentName: st.displayName,
      s1: true,
      s2: idx % 7 !== 0,
      s3: idx % 5 !== 0,
      s4: !st.isRetaker || idx % 2 === 0,
    }))

    const reprobRows = subjects.slice(0, 5).map((sub, sIdx) => {
      const enrolled = regularCount + (sub.isHighFailure ? Math.min(retakerCount, 6) : 0)
      const failRate = sub.isHighFailure
        ? 0.28 + ((tutorIdx + entregaNumero + sIdx) % 4) * 0.05
        : 0.1 + ((tutorIdx + sIdx) % 3) * 0.04
      const failed = Math.min(enrolled, Math.max(1, Math.round(enrolled * failRate)))
      return {
        claveMateria: sub.code,
        subjectName: sub.name,
        enrolled: String(enrolled),
        failed: String(failed),
        failedUnits: sub.isHighFailure ? 'I, II' : 'I',
        preventiveAction: sub.isHighFailure
          ? 'Asesoría académica y seguimiento a recursadores.'
          : 'Refuerzo en sesión grupal.',
      }
    })

    const activeTab = itemKey === 'IndiceReprobacion' ? 'seguimiento_ind_reprob' : 'lista_asistencia'
    return {
      status,
      delayDays,
      updatedAt: nowIso,
      formPayload: {
        observations: `Seguimiento bimestral ${deliveryContext.bimesterLabel}.`,
        deliveryContext,
        tabs: {
          lista_asistencia: {
            sheetKey: 'lista_asistencia',
            excelSheetName: 'LISTA DE ASISTENCIA',
            rows: attendanceRows,
            deliveryContext,
          },
          seguimiento_ind_reprob: {
            sheetKey: 'seguimiento_ind_reprob',
            excelSheetName: 'SEGUIMIENTO IND. REPROB.',
            rows: reprobRows,
            deliveryContext,
          },
          anexo_19a_mensual_tutor: {
            sheetKey: 'anexo_19a_mensual_tutor',
            excelSheetName: 'Anexo 19A Mensual del tutor',
            rows: combined.slice(0, 12).map((st, idx) => ({
              listNumber: idx + 1,
              studentName: st.displayName,
              referredCount: st.isRetaker || idx % 4 === 0 ? '1' : '0',
              referredArea:
                st.isRetaker || idx % 4 === 0
                  ? REFERRAL_AREAS_CYCLE[(tutorIdx + idx) % REFERRAL_AREAS_CYCLE.length]
                  : '',
            })),
            deliveryContext,
          },
          [activeTab]:
            activeTab === 'seguimiento_ind_reprob'
              ? {
                  sheetKey: 'seguimiento_ind_reprob',
                  excelSheetName: 'SEGUIMIENTO IND. REPROB.',
                  rows: reprobRows,
                  deliveryContext,
                }
              : {
                  sheetKey: 'lista_asistencia',
                  excelSheetName: 'LISTA DE ASISTENCIA',
                  rows: attendanceRows,
                  deliveryContext,
                },
        },
      },
    }
  }

  // SeguimientoFinal (Cuarta entrega)
  const finalFailed = Math.max(2, Math.round(regularCount * (0.18 + (tutorIdx % 4) * 0.04)))
  const finalApproved = Math.max(0, regularCount - finalFailed)
  return {
    status,
    delayDays,
    updatedAt: nowIso,
    formPayload: {
      observations: `Cierre semestral ${periodLabel} — ${tutor.careerName}.`,
      deliveryContext,
      tabs: {
        caracteristicas_gpo: {
          sheetKey: 'caracteristicas_gpo',
          excelSheetName: 'CARACTERISTICAS DEL GPO.',
          groupDescription: `Grupo ${tutor.groupName} de ${tutor.careerName} (${regularCount} activos, ${retakerCount} recursadores).`,
          strengths: 'Participación activa en sesiones grupales y asesorías técnicas.',
          opportunityAreas: 'Reforzar hábitos de estudio en asignaturas de ciencias básicas.',
          recommendations: 'Mantener seguimiento temprano en las primeras 2 unidades.',
          deliveryContext,
        },
        resultados_indice_reprob: {
          sheetKey: 'resultados_indice_reprob',
          excelSheetName: 'RESULTADOS DE INDICE DE REPROB.',
          rows: subjects.slice(0, 5).map((sub, sIdx) => {
            const base = sub.isHighFailure ? 31 + ((tutorIdx + sIdx) % 12) : 12 + ((tutorIdx + sIdx) % 9)
            return {
              subjectName: sub.name,
              teacherName: tutor.fullName,
              units: [String(base), String(Math.max(5, base - 3)), String(Math.max(4, base - 6)), '', '', '', '', ''],
            }
          }),
          comments: `Incluye seguimiento de ${retakerCount} recursadores integrados en materias del semestre.`,
          deliveryContext,
        },
        anexo_19_reporte_semestral: {
          sheetKey: 'anexo_19_reporte_semestral',
          excelSheetName: 'Anexo 19 Reporte Semestral',
          rows: combined.slice(0, 15).map((st, idx) => ({
            listNumber: idx + 1,
            studentName: st.displayName,
            groupCount: '8',
            individualCount: st.isRetaker || idx % 3 === 0 ? '3' : '1',
            referredCount: st.isRetaker || idx % 4 === 0 ? '1' : '0',
            referredArea:
              st.isRetaker || idx % 4 === 0
                ? REFERRAL_AREAS_CYCLE[(tutorIdx + idx + 2) % REFERRAL_AREAS_CYCLE.length]
                : '',
          })),
          observations: `Resumen semestral de canalizaciones (${tutor.careerName}).`,
          deliveryContext,
        },
        informe_final_tutores: {
          sheetKey: 'informe_final_tutores',
          excelSheetName: 'informe final de tutores',
          activitiesPerformed: 'Sesiones semanales, canalizaciones a áreas de apoyo y seguimiento a recursadores.',
          droppedOutCount: String(dropouts.length),
          dropoutReasons: dropouts.map((d) => `${d.fullName}: ${d.reasonLabel}`).join('; '),
          totalStudents: String(regularCount + dropouts.length),
          approvedCount: String(finalApproved),
          failedCount: String(finalFailed),
          goalsMetSummary: 'Se cumplió con la cobertura tutorial del grupo asignado.',
          tutorialFeedback: 'Ampliar horarios de asesoría en materias con mayor índice de reprobación.',
          deliveryContext,
        },
      },
    },
  }
}

function shouldPrecompleteTask(
  tutor: DemoTutor,
  tutorIdx: number,
  entregaNumero: EntregaNumero,
  itemKey: string,
  opcional: boolean,
): boolean {
  // D0001 (usuario demo): 4 de 5 obligatorios de E1 enviados + Anexo15 opcional pendiente + ListaAsistencia pendiente
  // Permite probar el candado E1 -> E2 y el desbloqueo sin llenar Anexo 15.
  if (tutor.clave === 'D0001') {
    if (entregaNumero === 1) {
      return !opcional && itemKey !== 'ListaAsistencia'
    }
    return false
  }
  // D0002 (usuario2 demo): E1 completa (E2 desbloqueada), E2 en proceso (Anexo14 y Anexo19A enviados)
  if (tutor.clave === 'D0002') {
    if (entregaNumero === 1) return !opcional
    if (entregaNumero === 2) return itemKey === 'Anexo14' || itemKey === 'Anexo19AMensual'
    return false
  }
  // D0003..D0016 (14 tutores): 4 entregas completas (incluye Anexo15 en algunos tutores para probar opcionalidad)
  if (tutorIdx <= 15) {
    if (opcional) return tutorIdx % 3 === 0 && entregaNumero <= 2
    return true
  }
  // D0017..D0020: entregas 1 y 2 completas, entrega 3 en curso
  if (entregaNumero <= 2) return !opcional
  if (entregaNumero === 3) return !opcional && itemKey !== 'ListaAsistencia'
  return false
}

function buildDefaultTasks(periodoId: number): DeliverableTask[] {
  if (!isDemoSeedEnabled()) return []

  const tutors = getSeedTutorsForPeriod(periodoId)
  const all: DeliverableTask[] = []

  tutors.forEach((tutor, tutorIdx) => {
    const roster = getTutorRosterContext(periodoId, tutor.clave)

    DELIVERY_ITEM_BLUEPRINTS.forEach((bp) => {
      const reportWindow = getReportWindowForEntrega(periodoId, bp.entregaNumero)
      const deliveryContext = buildDeliveryContext(
        periodoId,
        bp.entregaNumero,
        bp.opcional,
        bp.itemKey,
      )
      const seedCompleted = shouldPrecompleteTask(
        tutor,
        tutorIdx,
        bp.entregaNumero,
        bp.itemKey,
        bp.opcional,
      )
      const seeded = buildSeededPayloadForTask(
        tutor,
        tutorIdx,
        periodoId,
        bp.entregaNumero,
        bp.formatKey,
        bp.itemKey,
        deliveryContext,
        seedCompleted,
      )

      all.push({
        id: `${tutor.clave}-E${bp.entregaNumero}-${bp.itemKey}-${periodoId}`,
        docenteClave: tutor.clave,
        periodoId,
        entregaNumero: bp.entregaNumero,
        itemKey: bp.itemKey,
        orderInDelivery: bp.orderInDelivery,
        formatKey: bp.formatKey,
        title: bp.title,
        opcional: bp.opcional,
        optionalNote: bp.optionalNote,
        hasTabs: bp.hasTabs,
        tabs: bp.tabs,
        activeTabKey: bp.defaultTabKey ?? bp.tabs?.[0]?.tabKey,
        defaultTabKey: bp.defaultTabKey,
        reportingMonth: reportWindow.defaultMonth,
        reportLabel: reportWindow.reportLabel,
        bimesterLabel: reportWindow.bimesterLabel,
        elaborationWindowLabel: reportWindow.elaborationWindowLabel,
        finalReportNote: reportWindow.finalReportNote,
        deliveryContext,
        status: seeded.status,
        delayDays: seeded.delayDays,
        updatedAt: seeded.updatedAt,
        requiresPhotoEvidence: bp.requiresPhotoEvidence,
        photoEvidenceUrls: [],
        prefilledData: {
          docente_clave: tutor.clave,
          docente_nombre: tutor.fullName,
          periodo_id: periodoId,
          entrega_numero: bp.entregaNumero,
          reporte_label: reportWindow.reportLabel,
          bimestre_label: reportWindow.bimesterLabel,
          ventana_elaboracion: reportWindow.elaborationWindowLabel,
          carrera: tutor.careerName,
          carrera_codigo: tutor.careerCode,
          semestre: tutor.semesterLabel,
          semestre_numero: tutor.assignedSemester,
          grupo: tutor.groupName,
          turno: tutor.shift,
          aula: tutor.classroom,
          total_alumnos: roster?.regularStudents.length ?? 0,
          recursadores_count: roster?.retakerStudents.length ?? 0,
          bajas_count: roster?.dropouts.length ?? 0,
          plantel: 'TecNM Campus Monclova',
        },
        formPayload: seeded.formPayload,
      })
    })
  })

  return all
}

function loadMockStore(): Record<string, DeliverableTask[]> {
  try {
    const raw = localStorage.getItem(MOCK_COMPLIANCE_TASKS_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as Record<string, DeliverableTask[]>
      if (parsed && typeof parsed === 'object') return parsed
    }
  } catch {
    // Ignorar errores de acceso a localStorage
  }
  return {}
}

function saveMockStore(store: Record<string, DeliverableTask[]>): void {
  try {
    localStorage.setItem(MOCK_COMPLIANCE_TASKS_KEY, JSON.stringify(store))
  } catch {
    // Ignorar errores de cuota
  }
}

function hydrateTaskMetadata(task: DeliverableTask): DeliverableTask {
  const entregaNumero: EntregaNumero = task.entregaNumero ?? 1
  const win = getReportWindowForEntrega(task.periodoId, entregaNumero)
  const deliveryContext = buildDeliveryContext(
    task.periodoId,
    entregaNumero,
    task.opcional,
    task.itemKey,
  )
  return {
    ...task,
    entregaNumero,
    reportingMonth: win.fixedMonth,
    fixedMonth: win.fixedMonth,
    fixedMonthLabel: win.fixedMonthLabel,
    dueYear: win.dueYear,
    assignedDueDay: deliveryContext.assignedDueDay,
    dueDateIso: deliveryContext.dueDateIso,
    dueDateLabel: deliveryContext.dueDateLabel,
    reportLabel: win.reportLabel,
    bimesterLabel: win.bimesterLabel,
    elaborationWindowLabel: win.elaborationWindowLabel,
    finalReportNote: win.finalReportNote,
    deliveryContext,
  }
}

function getMockTasksForPeriod(periodoId: number): DeliverableTask[] {
  if (!isDemoSeedEnabled()) return []
  const store = loadMockStore()
  const key = String(periodoId)
  // Si existía un store previo con menos de 20 tutores, regenerar con los 20 tutores del seed
  const existing = store[key]
  const uniqueTutors = existing ? new Set(existing.map((t) => t.docenteClave)).size : 0
  if (!existing || existing.length === 0 || uniqueTutors < 20) {
    store[key] = buildDefaultTasks(periodoId)
    saveMockStore(store)
  }
  return store[key].map(hydrateTaskMetadata)
}

export const complianceApi = {
  async getDeliverables(
    docenteClave: string,
    periodoId: number,
    page = 1,
    limit = 40,
    filters?: Pick<ComplianceFilters, 'entregaNumero' | 'month' | 'formatKey' | 'status'>,
  ): Promise<PaginatedResponse<DeliverableTask>> {
    const scope = getCurrentAuthScope()
    const normalizedClave =
      !scope.isAdmin && scope.tutorClave
        ? scope.tutorClave
        : resolveDocenteClave(docenteClave)
    const safeFilters =
      !scope.isAdmin && filters?.entregaNumero === 5
        ? { ...filters, entregaNumero: undefined }
        : filters
    try {
      const { data } = await http.get<PaginatedResponse<DeliverableTask>>(
        `/compliance/${normalizedClave}/${periodoId}`,
        { params: { page, limit, ...safeFilters } },
      )
      return {
        ...data,
        data: data.data.map(hydrateTaskMetadata),
      }
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)
      let items = periodItems.filter((d) => d.docenteClave === normalizedClave)
      if (items.length === 0 && periodItems.length > 0 && scope.isAdmin) {
        items = periodItems.filter((d) => d.docenteClave === 'D0001')
      }
      if (safeFilters?.entregaNumero) {
        items = items.filter((i) => i.entregaNumero === safeFilters.entregaNumero)
      }
      if (safeFilters?.month) {
        items = items.filter((i) => {
          const win = getReportWindowForEntrega(periodoId, i.entregaNumero)
          return i.reportingMonth === safeFilters.month || win.months.includes(safeFilters.month!)
        })
      }
      if (safeFilters?.formatKey) items = items.filter((i) => i.formatKey === safeFilters.formatKey)
      if (safeFilters?.status) items = items.filter((i) => i.status === safeFilters.status)

      items.sort(
        (a, b) => a.entregaNumero - b.entregaNumero || a.orderInDelivery - b.orderInDelivery,
      )

      const total = items.length
      const start = (page - 1) * limit
      return {
        data: items.slice(start, start + limit),
        page,
        limit,
        total,
      }
    }
  },

  async getDocenteSummaries(
    filters: ComplianceFilters,
    page = 1,
    limit = 20,
  ): Promise<PaginatedResponse<DocenteComplianceSummary>> {
    assertAdminSession('consultar el concentrado global de tutores')
    try {
      const { data } = await http.get<PaginatedResponse<DocenteComplianceSummary>>(
        '/compliance/summary',
        { params: { ...filters, page, limit } },
      )
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      if (!isDemoSeedEnabled()) {
        return { data: [], page, limit, total: 0 }
      }
      const periodItems = getMockTasksForPeriod(filters.periodoId)
      const tutors = getSeedTutorsForPeriod(filters.periodoId)

      let summaries: DocenteComplianceSummary[] = tutors.map((doc) => {
        let docItems = periodItems.filter((d) => d.docenteClave === doc.clave)
        if (filters.entregaNumero) {
          docItems = docItems.filter((i) => i.entregaNumero === filters.entregaNumero)
        }
        if (filters.month) {
          docItems = docItems.filter((i) => {
            const win = getReportWindowForEntrega(filters.periodoId, i.entregaNumero)
            return i.reportingMonth === filters.month || win.months.includes(filters.month!)
          })
        }
        if (filters.formatKey) docItems = docItems.filter((i) => i.formatKey === filters.formatKey)
        if (filters.status) docItems = docItems.filter((i) => i.status === filters.status)

        const mandatoryItems = docItems.filter((d) => !d.opcional)
        const onTime = docItems.filter((d) => d.status === 'OnTime').length
        const late = docItems.filter((d) => d.status === 'Late').length
        const pending = mandatoryItems.filter((d) => d.status === 'Pending').length
        const totalDelayDays = docItems.reduce((acc, curr) => acc + curr.delayDays, 0)

        return {
          docenteClave: doc.clave,
          docenteName: `${doc.fullName} · ${doc.careerName} (${doc.semesterLabel})`,
          totalDeliverables: docItems.length,
          mandatoryDeliverables: mandatoryItems.length,
          onTime,
          late,
          pending,
          totalDelayDays,
        }
      })

      if (filters.search?.trim()) {
        const norm = (v: string) =>
          v.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
        const q = norm(filters.search.trim())
        summaries = summaries.filter(
          (s) => norm(s.docenteClave).includes(q) || norm(s.docenteName).includes(q),
        )
      }

      const total = summaries.length
      const start = (page - 1) * limit
      return {
        data: summaries.slice(start, start + limit),
        page,
        limit,
        total,
      }
    }
  },

  async getDeliverableForm(deliverableId: string, tabKey?: string): Promise<DeliverableTask> {
    try {
      const { data } = await http.get<DeliverableTask>(`/compliance/tasks/${deliverableId}`, {
        params: { tabKey },
      })
      return hydrateTaskMetadata(data)
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const found = store[key].find((t) => t.id === deliverableId)
        if (found) {
          const hydrated = hydrateTaskMetadata(found)
          assertTaskAccess(hydrated)
          return {
            ...hydrated,
            activeTabKey:
              tabKey ?? hydrated.defaultTabKey ?? hydrated.activeTabKey ?? hydrated.tabs?.[0]?.tabKey,
          }
        }
      }
      throw new Error(`Tarea no encontrada: ${deliverableId}`)
    }
  },

  async saveDeliverableForm(
    deliverableId: string,
    payload: {
      tabKey?: string
      formPayload: Record<string, unknown>
      photoEvidenceFiles?: File[]
      submit?: boolean
      deliveryContext?: DeliveryContextMetadata
    },
  ): Promise<DeliverableTask> {
    try {
      const hasFiles = Boolean(payload.photoEvidenceFiles && payload.photoEvidenceFiles.length > 0)
      const enrichedPayload: Record<string, unknown> = payload.deliveryContext
        ? { ...payload.formPayload, deliveryContext: payload.deliveryContext }
        : payload.formPayload

      if (hasFiles) {
        const formData = new FormData()
        formData.append('formPayload', JSON.stringify(enrichedPayload))
        if (payload.tabKey) formData.append('tabKey', payload.tabKey)
        if (payload.deliveryContext) {
          formData.append('deliveryContext', JSON.stringify(payload.deliveryContext))
        }
        formData.append('submit', String(Boolean(payload.submit)))
        payload.photoEvidenceFiles!.forEach((file) => formData.append('photoEvidenceFiles', file))
        const { data } = await http.post<DeliverableTask>(
          `/compliance/tasks/${deliverableId}/form`,
          formData,
        )
        return hydrateTaskMetadata(data)
      }

      const { data } = await http.put<DeliverableTask>(
        `/compliance/tasks/${deliverableId}/form`,
        {
          tabKey: payload.tabKey,
          formPayload: enrichedPayload,
          deliveryContext: payload.deliveryContext,
          submit: Boolean(payload.submit),
        },
      )
      return hydrateTaskMetadata(data)
    } catch (error: unknown) {
      if (!shouldFallbackToLocal(error)) {
        throw error
      }
      const store = loadMockStore()
      for (const key of Object.keys(store)) {
        const item = store[key].find((t) => t.id === deliverableId)
        if (item) {
          const hydratedItem = hydrateTaskMetadata(item)
          assertTaskAccess(hydratedItem)
          const tutorTasks = store[key]
            .filter((t) => t.docenteClave === item.docenteClave)
            .map(hydrateTaskMetadata)
          const lockState = getTaskLockState(hydratedItem, tutorTasks)
          if (lockState.locked) {
            throw {
              response: {
                status: 409,
                data: {
                  code: 'DELIVERY_LOCKED',
                  message: lockState.reason,
                },
              },
            }
          }

          const resolvedContext =
            payload.deliveryContext ??
            buildDeliveryContext(
              item.periodoId,
              item.entregaNumero ?? 1,
              item.opcional,
              item.itemKey,
            )
          const enrichedFormPayload = {
            ...payload.formPayload,
            deliveryContext: resolvedContext,
          }

          if (payload.tabKey && item.hasTabs) {
            const currentTabs =
              (item.formPayload.tabs as Record<string, unknown> | undefined) ?? {}
            item.formPayload = {
              ...item.formPayload,
              deliveryContext: resolvedContext,
              tabs: {
                ...currentTabs,
                [payload.tabKey]: enrichedFormPayload,
              },
            }
            item.activeTabKey = payload.tabKey
          } else {
            item.formPayload = {
              ...item.formPayload,
              ...enrichedFormPayload,
            }
          }

          if (item.requiresPhotoEvidence && payload.photoEvidenceFiles?.length) {
            const newRefs = payload.photoEvidenceFiles.map(
              (f) => `local-evidence://${encodeURIComponent(f.name)}`,
            )
            item.photoEvidenceUrls = [...(item.photoEvidenceUrls ?? []), ...newRefs]
          }

          if (payload.submit) {
            item.status = 'OnTime'
            item.delayDays = 0
          }
          item.deliveryContext = resolvedContext
          item.updatedAt = new Date().toISOString()
          saveMockStore(store)
          return hydrateTaskMetadata({ ...item })
        }
      }
      throw new Error(`No se pudo guardar la tarea: ${deliverableId}`)
    }
  },

  async previewDeliverableTemplate(
    deliverableId: string,
    tabKey?: string,
    format: PreviewFormat = 'pdf',
  ): Promise<TemplatePreviewResult> {
    try {
      const { data } = await http.get<TemplatePreviewResult>(
        `/compliance/tasks/${deliverableId}/preview`,
        { params: { tabKey, format } },
      )
      return data
    } catch {
      return {
        deliverableId,
        tabKey,
        previewFormat: format,
        previewUrlOrContent: '',
        fileName: `${deliverableId}${tabKey ? `_${tabKey}` : ''}.${format}`,
      }
    }
  },

  async exportDeliverableTemplate(
    deliverableId: string,
    tabKey?: string,
    formatKey?: FormatKey,
    taskSnapshot?: DeliverableTask,
  ): Promise<Blob> {
    try {
      const { data } = await http.get<Blob>(`/compliance/tasks/${deliverableId}/export`, {
        params: { tabKey },
        responseType: 'blob',
      })
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const task = taskSnapshot ?? findTaskInMockStore(deliverableId)
      const resolvedFormatKey =
        task?.formatKey ?? formatKey ?? resolveFormatKeyFromId(deliverableId)
      if (!resolvedFormatKey) throw error

      const templateRes = await fetch(getOfficialTemplateUrl(resolvedFormatKey))
      if (!templateRes.ok) throw error
      const rawTemplate = await templateRes.blob()
      if (!task) return rawTemplate
      return await fillOfficialTemplate(rawTemplate, task)
    }
  },

  async getFormatsOverview(
    periodoId: number,
    entregaNumero?: EntregaNumero,
  ): Promise<FormatComplianceOverview[]> {
    assertAdminSession('consultar el resumen institucional de formatos')
    try {
      const { data } = await http.get<FormatComplianceOverview[]>('/compliance/formats/overview', {
        params: { periodoId, entregaNumero },
      })
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      const periodItems = getMockTasksForPeriod(periodoId)
      const totalTutors = isDemoSeedEnabled() ? getSeedTutorsForPeriod(periodoId).length : 0

      return OFFICIAL_FORMAT_TEMPLATES.filter((meta) =>
        entregaNumero ? meta.deliveries.includes(entregaNumero) : true,
      ).map((meta) => {
        const formatTasks = periodItems.filter(
          (t) =>
            t.formatKey === meta.formatKey &&
            (entregaNumero ? t.entregaNumero === entregaNumero : true),
        )
        const updatedTutors = new Set(
          formatTasks.filter((t) => hasTaskUpdates(t)).map((t) => t.docenteClave),
        )
        const deliveredCount = formatTasks.filter(
          (t) => t.status === 'OnTime' || t.status === 'Late',
        ).length
        const latestUpdateAt = formatTasks
          .filter((t) => hasTaskUpdates(t))
          .map((t) => t.updatedAt)
          .filter((d): d is string => Boolean(d))
          .sort()
          .pop()

        return {
          ...meta,
          totalTutors,
          updatedCount: updatedTutors.size,
          deliveredCount,
          pendingCount: formatTasks.filter((t) => t.status === 'Pending').length,
          latestUpdateAt,
        }
      })
    }
  },

  async getFormatTutorEntries(
    formatKey: FormatKey,
    periodoId: number,
    entregaNumero?: EntregaNumero,
  ): Promise<FormatTutorEntry[]> {
    assertAdminSession('consultar las entregas de todos los tutores')
    try {
      const { data } = await http.get<FormatTutorEntry[]>(
        `/compliance/formats/${formatKey}/tutors`,
        { params: { periodoId, entregaNumero } },
      )
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      if (!isDemoSeedEnabled()) return []
      const periodItems = getMockTasksForPeriod(periodoId)
      const tutors = getSeedTutorsForPeriod(periodoId)
      const matchingTasks = periodItems.filter(
        (t) =>
          t.formatKey === formatKey &&
          (entregaNumero ? t.entregaNumero === entregaNumero : true),
      )

      const entries: FormatTutorEntry[] = []
      for (const doc of tutors) {
        const docTasks = matchingTasks.filter((t) => t.docenteClave === doc.clave)
        for (const task of docTasks) {
          const updated = hasTaskUpdates(task)
          entries.push({
            docenteClave: doc.clave,
            docenteName: `${doc.fullName} · ${doc.careerName} (${doc.semesterLabel})`,
            task,
            hasUpdates: updated,
            updatedAt: task.updatedAt,
            updatedSummary: describeTaskUpdate(task, updated),
          })
        }
      }
      return entries
    }
  },

  async getDocumentDueDays(periodoId: number): Promise<DocumentDueDayConfig[]> {
    try {
      const { data } = await http.get<DocumentDueDayConfig[]>(`/compliance/schedule/${periodoId}`)
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      return buildDocumentDueDayList(periodoId)
    }
  },

  async saveDocumentDueDays(
    periodoId: number,
    items: SaveDocumentDueDayItem[],
    role?: string,
  ): Promise<DocumentDueDayConfig[]> {
    if (role !== 'Admin') {
      throw {
        response: {
          status: 403,
          data: {
            code: 'FORBIDDEN',
            message: 'Solo el coordinador puede asignar o modificar los días de entrega.',
          },
        },
      }
    }
    try {
      const { data } = await http.put<DocumentDueDayConfig[]>(`/compliance/schedule/${periodoId}`, {
        items,
      })
      return data
    } catch (error) {
      if (!shouldFallbackToLocal(error)) throw error
      return saveDueDayMapForPeriod(periodoId, items)
    }
  },

  async getDeliverableLockReason(task: DeliverableTask, role?: string): Promise<string> {
    if (role === 'Admin' || (task.entregaNumero ?? 1) <= 1) return ''
    try {
      const res = await this.getDeliverables(task.docenteClave, task.periodoId, 1, 50)
      return getTaskLockState(task, res.data).reason
    } catch {
      return ''
    }
  },
}

function findTaskInMockStore(deliverableId: string): DeliverableTask | undefined {
  const store = loadMockStore()
  for (const key of Object.keys(store)) {
    const found = store[key].find((t) => t.id === deliverableId)
    if (found) return hydrateTaskMetadata(found)
  }
  return undefined
}

function resolveFormatKeyFromId(deliverableId: string): FormatKey | undefined {
  const direct = OFFICIAL_FORMAT_TEMPLATES.find((m) =>
    deliverableId.includes(`-${m.formatKey}-`),
  )?.formatKey
  if (direct) return direct

  const match = deliverableId.match(/-E[1-4]-([^-]+)-/)
  if (match?.[1]) {
    return resolveBlueprintByItemKey(match[1])?.formatKey
  }
  return undefined
}

function hasTaskUpdates(task: DeliverableTask): boolean {
  if (task.updatedAt || task.status !== 'Pending') return true
  if (task.photoEvidenceUrls && task.photoEvidenceUrls.length > 0) return true
  if (task.hasTabs && task.formPayload?.tabs && typeof task.formPayload.tabs === 'object') {
    const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
    return Object.values(tabs).some((tab) => tab && Object.keys(tab).length > 2)
  }
  const keys = Object.keys(task.formPayload ?? {}).filter(
    (k) => k !== 'checklist' && k !== 'observations' && k !== 'deliveryContext',
  )
  const obs = String(task.formPayload?.observations ?? '').trim()
  return keys.length > 0 || obs.length > 0
}

function describeTaskUpdate(task: DeliverableTask, hasUpdates: boolean): string {
  const entregaPrefix = `Entrega ${task.entregaNumero} (${task.bimesterLabel ?? ''})`
  if (!hasUpdates) {
    return task.opcional
      ? `${entregaPrefix} · Opcional sin captura`
      : `${entregaPrefix} · Sin modificaciones registradas`
  }
  const meta = getOfficialTemplateMeta(task.formatKey)
  if (task.hasTabs && task.formPayload?.tabs && typeof task.formPayload.tabs === 'object') {
    const tabs = task.formPayload.tabs as Record<string, Record<string, unknown>>
    const savedTabs = Object.values(tabs).filter((t) => t && Object.keys(t).length > 2).length
    return task.status === 'Pending'
      ? `${entregaPrefix} · Borrador (${savedTabs}/${meta.tabsCount} hojas)`
      : `${entregaPrefix} · Entregado (${savedTabs}/${meta.tabsCount} hojas)`
  }
  return task.status === 'Pending'
    ? `${entregaPrefix} · Borrador con modificaciones`
    : `${entregaPrefix} · Documento entregado`
}
