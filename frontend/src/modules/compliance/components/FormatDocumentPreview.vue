<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { academicMonthLabel } from '../../../shared/api/academicPeriods'
import { complianceApi, isPersistedTask } from '../api/complianceApi'
import type {
  Anexo14Payload, Anexo15Payload, Anexo19APayload, DeliverableTask, DeliverySchedule,
  DiagnosticoInicialPayload, PlanTrabajoPayload,
} from '../types/compliance'

const props = defineProps<{ task: DeliverableTask; periodLabel?: string }>()
const schedule = ref<DeliverySchedule>()
const dateTime = new Intl.DateTimeFormat('es-MX', { dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Monterrey' })
const dueDate = new Intl.DateTimeFormat('es-MX', { dateStyle: 'long', timeZone: 'UTC' })
const topics = ['I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII']
const templates: Partial<Record<DeliverableTask['formatKey'], string>> = {
  Anexo14: 'Anexo 14.docx',
  Anexo15: 'Anexo 15.docx',
  Anexo19AMensual: 'Anexo 19-A.docx',
  PlanTrabajo: 'FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx',
  DiagnosticoInicial: 'DIAGNOSTICO-INICIAL TUTORIAS - FJ-26.xlsx',
}
const prefilled = computed(() => props.task.prefilledData ?? {})
const payload = computed(() => props.task.formPayload ?? {})
const tutor = computed(() => payload.value.tutorName || prefilled.value.docente_nombre || props.task.docenteClave)
const delivery = computed(() => schedule.value?.items.find(item => item.formatKey === props.task.formatKey
  && item.fixedMonth === props.task.reportingMonth))

watch(() => [props.task.periodoId, isPersistedTask(props.task.id)] as const, async ([period, persisted], _, onCleanup) => {
  schedule.value = undefined
  if (!period || !persisted) return
  let active = true
  onCleanup(() => { active = false })
  try {
    const result = await complianceApi.getDeliverySchedule(period)
    if (active) schedule.value = result
  } catch {
    // The document can still be viewed if the calendar is unavailable.
  }
}, { immediate: true })

function display(value: unknown): string {
  if (typeof value === 'number') return String(value)
  return typeof value === 'string' && value.trim() ? value : '—'
}

const content = computed(() => {
  switch (props.task.formatKey) {
    case 'Anexo14': {
      const data = payload.value as Partial<Anexo14Payload>
      const subjects = Array.isArray(data.subjects) ? data.subjects : []
      return {
        fields: [
          ['Plantel', data.instituteName || prefilled.value.plantel || 'Instituto Tecnológico Superior de Monclova'],
          ['Carrera', data.career || prefilled.value.carrera],
          ['Semestre', data.semester || prefilled.value.semestre],
          ['Mes de captura', data.monthLabel],
          ['Tutor', tutor.value],
          ['Grupo', data.groupName || prefilled.value.grupo],
          ['Aula', data.classroom || prefilled.value.aula],
          ['Evaluación parcial', data.partialEvaluation],
          ['Sesiones individuales', data.individualSessions],
          ['Sesiones grupales', data.groupSessions],
          ['Observaciones', data.observations],
          ['Fecha del reporte', data.reportDate],
        ],
        columns: [
          'Núm.',
          'Matrícula',
          'Estudiante',
          ...Array.from({ length: subjects.length || 1 }, (_, index) => subjects[index] || `Asignatura ${index + 1}`),
          'Observaciones individuales',
        ],
        rows: (Array.isArray(data.students) ? data.students : []).map((row, index) => [
          row.listNumber ?? index + 1,
          row.controlNumber,
          row.studentName,
          ...Array.from({ length: subjects.length || 1 }, (_, subject) => row.incidencesBySubject?.[subject]?.join(', ')),
          row.observations ?? '',
        ]),
      }
    }
    case 'Anexo15': {
      const data = payload.value as Partial<Anexo15Payload>
      return {
        fields: [
          ['Semestre', data.semester || prefilled.value.semestre],
          ['Estudiante', data.studentName || prefilled.value.alumno_nombre],
          ['Matrícula', data.studentControlNumber || prefilled.value.matricula],
        ],
        columns: ['Núm.', 'Asignaturas', ...topics, 'Observaciones'],
        rows: (Array.isArray(data.subjects) ? data.subjects : Array.from({ length: 7 }, () => null))
          .map((row, index) => [row?.rowNumber ?? index + 1, row?.subjectName,
            ...topics.map((_, topic) => row?.topics?.[topic]), row?.observations]),
      }
    }
    case 'Anexo19AMensual': {
      const data = payload.value as Partial<Anexo19APayload>
      return {
        fields: [
          ['Plantel', data.instituteName || prefilled.value.plantel || 'Instituto Tecnológico Superior de Monclova'],
          ['Carrera', data.educationalProgram || prefilled.value.carrera],
          ['Grupo', data.groupName || prefilled.value.grupo],
          ['Hora', data.scheduleHour || prefilled.value.hora],
          ['Fecha del reporte', data.reportDate],
          ['Fecha de entrega', data.deliveryDate],
          ['Observaciones', data.observations],
        ],
        columns: ['Núm.', 'Lista de estudiantes', 'Grupal', 'Individual', 'Canalizados', 'Área canalizada'],
        rows: (Array.isArray(data.students) ? data.students : []).map((row, index) => [
          row.listNumber ?? index + 1, row.studentName, row.groupTutoringCount,
          row.individualTutoringCount, row.referredCount, row.referredArea,
        ]),
      }
    }
    case 'PlanTrabajo': {
      const data = payload.value as Partial<PlanTrabajoPayload>
      return {
        fields: [
          ['Carrera', data.career || prefilled.value.carrera],
          ['Grupo', data.groupSemester || prefilled.value.grupo],
          ['Turno', data.shift || prefilled.value.turno],
          ['Objetivo general', data.generalObjective],
          ['Notas de actividades mensuales', data.monthlyActivitiesNotes],
        ],
        columns: ['Sesión', 'Fechas', 'Título', 'Objetivo', 'Actividades estratégicas'],
        rows: (Array.isArray(data.sessions) ? data.sessions : []).map((row, index) =>
          [row.sessionNumber ?? index + 1, row.dateRange, row.title, row.objective, row.strategicActivities]),
      }
    }
    case 'DiagnosticoInicial': {
      const data = payload.value as Partial<DiagnosticoInicialPayload>
      return {
        fields: [
          ['Grupo', data.groupName || prefilled.value.grupo],
          ['Turno', data.shift || prefilled.value.turno],
          ['Fecha del diagnóstico', data.reportDate],
        ],
        columns: ['Indicador del diagnóstico', 'Captura'],
        rows: [
          ['Total de alumnos recibidos', data.totalReceivedStudents],
          ['Alumnos que desertaron', data.droppedOutCount],
          ['Motivos de deserción', data.dropoutReasons],
          ['Alumnos aprobados', data.approvedCount],
          ['Alumnos reprobados', data.failedCount],
          ['Características generales del grupo', data.groupCharacteristics],
        ],
      }
    }
    default:
      return { fields: [], columns: [], rows: [] }
  }
})

function isFailing(value: unknown, column: number): boolean {
  return props.task.formatKey === 'Anexo15' && column >= 2 && column < 10
    && display(value) !== '—' && Number(value) < Number(payload.value.passingGrade ?? 70)
}
</script>

<template>
  <div class="document-sheet" tabindex="0" role="region" :aria-label="task.title">
    <header class="document-heading">
      <p class="institution">TECNOLÓGICO NACIONAL DE MÉXICO · CAMPUS MONCLOVA</p>
      <h3>{{ task.title }}</h3>
      <div class="document-context">
        <span v-if="templates[task.formatKey]"><strong>Plantilla oficial:</strong> {{ templates[task.formatKey] }}</span>
        <span><strong>Tutor:</strong> {{ tutor }} ({{ task.docenteClave }})</span>
        <span><strong>Periodo:</strong> {{ periodLabel || prefilled.periodo || task.periodoId }}</span>
        <span v-if="task.reportingMonth">
          <strong>Mes de entrega:</strong> {{ academicMonthLabel(task.reportingMonth) }} {{ delivery?.dueYear }}
        </span>
        <span v-if="delivery"><strong>Informe:</strong> {{ delivery.entregaNumero }}<template v-if="delivery.opcional"> · Opcional</template></span>
        <span v-if="delivery">
          <strong>Fecha límite:</strong> {{ delivery.dueDate ? dueDate.format(new Date(delivery.dueDate)) : 'Día pendiente de asignar' }}
        </span>
        <span v-if="task.updatedAt"><strong>Última actualización:</strong> {{ dateTime.format(new Date(task.updatedAt)) }}</span>
      </div>
    </header>

    <dl class="document-fields">
      <div v-for="([label, value]) in content.fields" :key="String(label)">
        <dt>{{ label }}</dt>
        <dd>{{ display(value) }}</dd>
      </div>
    </dl>

    <table v-if="content.rows.length" class="document-table" :aria-label="task.title">
      <thead>
        <tr><th v-for="(label, index) in content.columns" :key="index" scope="col">{{ label }}</th></tr>
      </thead>
      <tbody>
        <tr v-for="(row, index) in content.rows" :key="index">
          <td v-for="(value, column) in row" :key="column" :class="{ failing: isFailing(value, column) }">
            {{ display(value) }}
          </td>
        </tr>
      </tbody>
    </table>
    <p v-else class="document-empty">Aún no hay filas guardadas en este formato.</p>
  </div>
</template>

<style scoped>
.document-sheet {
  min-width: 0;
  max-height: min(30rem, 62dvh);
  overflow: auto;
  padding: 1rem;
  border: 1px solid #cbd5e1;
  border-radius: 8px;
  background: #fff;
  color: #0f172a;
  font-size: 0.82rem;
}
.document-heading {
  padding-bottom: 0.75rem;
  border-bottom: 2px solid #1b396a;
}
.document-heading h3 { margin: 0 0 0.45rem; }
.institution { margin: 0 0 0.4rem; font-weight: 700; color: #1b396a; }
.document-context { display: flex; flex-wrap: wrap; gap: 0.25rem 1rem; }
.document-fields {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 12rem), 1fr));
  gap: 0.5rem;
  margin: 0.75rem 0;
}
.document-fields div { padding: 0.55rem; border: 1px solid #dbe2eb; border-radius: 6px; background: #f5f7fa; }
.document-fields dt { color: #475569; }
.document-fields dd { margin: 0; font-weight: 600; overflow-wrap: anywhere; white-space: pre-wrap; }
.document-table { width: 100%; border-collapse: collapse; }
.document-table th,
.document-table td { border: 1px solid #cbd5e1; padding: 0.4rem; text-align: left; white-space: pre-wrap; }
.document-table th { color: #1b396a; background: #eef2f7; }
.document-table tr:hover td { background: #eaf2fc; }
.document-table .failing { color: #b91c1c; font-weight: 700; }
.document-empty { color: #475569; }
</style>
