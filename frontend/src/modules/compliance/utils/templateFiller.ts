import JSZip from 'jszip'
import { getPeriodLabel } from '../../../shared/utils/academicPeriod'
import type { DeliverableTask } from '../types/compliance'

const W_NS = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main'
const XML_NS = 'http://www.w3.org/XML/1998/namespace'
const SPREADSHEET_NS = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'

function str(val: unknown, fallback = ''): string {
  if (val === null || val === undefined) return fallback
  return String(val).trim()
}

function getPayload(task: DeliverableTask): Record<string, unknown> {
  return (task.formPayload ?? {}) as Record<string, unknown>
}

function getTab(task: DeliverableTask, tabKey: string): Record<string, unknown> {
  const tabs = (task.formPayload?.tabs as Record<string, Record<string, unknown>> | undefined) ?? {}
  return tabs[tabKey] ?? {}
}

function getTutorName(task: DeliverableTask, source: Record<string, unknown>): string {
  const header = source.header as Record<string, unknown> | undefined
  return (
    str(header?.tutorName) ||
    str(source.tutorName) ||
    str(task.prefilledData?.docente_nombre) ||
    task.docenteClave
  )
}

// ============================================================================
// Helpers DOCX (OpenXML word/document.xml)
// ============================================================================

function getParagraphText(p: Element): string {
  const nodes = p.getElementsByTagNameNS(W_NS, 't')
  let out = ''
  for (let i = 0; i < nodes.length; i++) out += nodes[i].textContent ?? ''
  return out
}

function setParagraphText(doc: Document, p: Element, text: string, colorHex?: string): void {
  let savedRPr: Node | null = null
  const existingRuns = p.getElementsByTagNameNS(W_NS, 'r')
  for (let i = 0; i < existingRuns.length; i++) {
    const rPr = existingRuns[i].getElementsByTagNameNS(W_NS, 'rPr')[0]
    if (rPr) {
      savedRPr = rPr.cloneNode(true)
      break
    }
  }

  // Mantener únicamente propiedades del párrafo (<w:pPr>)
  for (let i = p.childNodes.length - 1; i >= 0; i--) {
    const child = p.childNodes[i]
    if (child.nodeType === 1 && (child as Element).localName === 'pPr') continue
    p.removeChild(child)
  }

  const run = doc.createElementNS(W_NS, 'w:r')
  if (savedRPr || colorHex) {
    const rPr = (savedRPr as Element | null) ?? doc.createElementNS(W_NS, 'w:rPr')
    if (colorHex) {
      const existingColors = rPr.getElementsByTagNameNS(W_NS, 'color')
      for (let i = existingColors.length - 1; i >= 0; i--) {
        existingColors[i].parentNode?.removeChild(existingColors[i])
      }
      const colorEl = doc.createElementNS(W_NS, 'w:color')
      colorEl.setAttributeNS(W_NS, 'w:val', colorHex)
      rPr.appendChild(colorEl)
    }
    run.appendChild(rPr)
  }

  const lines = text.split(/\r?\n/)
  lines.forEach((line, idx) => {
    if (idx > 0) run.appendChild(doc.createElementNS(W_NS, 'w:br'))
    const t = doc.createElementNS(W_NS, 'w:t')
    t.setAttributeNS(XML_NS, 'xml:space', 'preserve')
    t.textContent = line
    run.appendChild(t)
  })
  p.appendChild(run)
}

function getDirectChildren(parent: Element, localName: string): Element[] {
  const result: Element[] = []
  for (let i = 0; i < parent.childNodes.length; i++) {
    const n = parent.childNodes[i]
    if (n.nodeType === 1 && (n as Element).localName === localName) {
      result.push(n as Element)
    }
  }
  return result
}

function setCellText(doc: Document, tc: Element | undefined, text: string, colorHex?: string): void {
  if (!tc) return
  let p = getDirectChildren(tc, 'p')[0]
  if (!p) {
    p = doc.createElementNS(W_NS, 'w:p')
    tc.appendChild(p)
  }
  setParagraphText(doc, p, text, colorHex)
}

function replaceMatchingParagraph(
  doc: Document,
  bodyParagraphs: Element[],
  matcher: (txt: string) => boolean,
  newText: string,
): void {
  const target = bodyParagraphs.find((p) => matcher(getParagraphText(p)))
  if (target) setParagraphText(doc, target, newText)
}

function fillDocxPlanTrabajo(doc: Document, task: DeliverableTask): void {
  const body = doc.getElementsByTagNameNS(W_NS, 'body')[0]
  if (!body) return
  const data = getPayload(task)
  const paragraphs = getDirectChildren(body, 'p')
  const tables = getDirectChildren(body, 'tbl')

  const tutorName = getTutorName(task, data)
  const semesterLabel = str(data.semesterLabel, getPeriodLabel(task.periodoId))
  const groupSemester = str(data.groupSemester, str(task.prefilledData?.grupo, '1°A'))
  const career = str(data.career, str(task.prefilledData?.carrera))
  const shift = str(data.shift, str(task.prefilledData?.turno, 'Matutino'))
  const generalObjective = str(data.generalObjective)

  replaceMatchingParagraph(doc, paragraphs, (t) => /Grupo:/i.test(t), `Grupo: ${groupSemester} (${semesterLabel})`)
  if (career) {
    replaceMatchingParagraph(doc, paragraphs, (t) => /Carrera:/i.test(t), `Carrera: ${career}`)
  }
  replaceMatchingParagraph(doc, paragraphs, (t) => /Turno:/i.test(t), `Turno: ${shift}`)
  if (generalObjective) {
    replaceMatchingParagraph(
      doc,
      paragraphs,
      (t) => /Objetivo General del Curso:/i.test(t),
      `Objetivo General del Curso: ${generalObjective}`,
    )
  }

  const sessions = Array.isArray(data.sessions) ? (data.sessions as Record<string, unknown>[]) : []
  if (tables[0] && sessions.length > 0) {
    const rows = getDirectChildren(tables[0], 'tr')
    for (let i = 0; i < sessions.length && i + 1 < rows.length; i++) {
      const s = sessions[i]
      const cells = getDirectChildren(rows[i + 1], 'tc')
      setCellText(doc, cells[0], `${s.sessionNumber ?? i + 1}. ${str(s.dateRange)}`)
      setCellText(doc, cells[1], str(s.title))
      setCellText(doc, cells[2], str(s.objective))
      setCellText(doc, cells[3], str(s.strategicActivities))
    }
  }

  const notes = str(data.monthlyActivitiesNotes)
  if (notes) {
    const monthlyP = paragraphs.find((p) => /Diferentes actividades/i.test(getParagraphText(p)))
    if (monthlyP) {
      setParagraphText(doc, monthlyP, `${getParagraphText(monthlyP).trim()} — Notas: ${notes}`)
    }
  }

  replaceMatchingParagraph(doc, paragraphs, (t) => /^TUTOR:/i.test(t.trim()), `TUTOR: ${tutorName}`)
  const signedNote = data.tutorSignatureConfirmed ? `${tutorName} (Confirmado por tutor)` : tutorName
  replaceMatchingParagraph(doc, paragraphs, (t) => /^_{5,}$/.test(t.trim()), signedNote)
}

function fillDocxAnexo14(doc: Document, task: DeliverableTask): void {
  const body = doc.getElementsByTagNameNS(W_NS, 'body')[0]
  if (!body) return
  const data = getPayload(task)
  const paragraphs = getDirectChildren(body, 'p')
  const tables = getDirectChildren(body, 'tbl')
  const tutorName = getTutorName(task, data)

  if (tables[0]) {
    const rows = getDirectChildren(tables[0], 'tr')
    const setRow0 = (rIdx: number, cIdx: number, txt: string) => {
      if (!rows[rIdx]) return
      const cells = getDirectChildren(rows[rIdx], 'tc')
      setCellText(doc, cells[cIdx], txt)
    }

    setRow0(3, 0, `INSTITUTO TECNOLÓGICO DE: ${str(data.instituteName, 'Superior de Monclova')}`)
    setRow0(5, 0, `CARRERA: ${str(data.career, str(task.prefilledData?.carrera))}`)
    const subjects = Array.isArray(data.subjects) ? (data.subjects as string[]) : []
    for (let s = 0; s < 6; s++) {
      if (str(subjects[s])) setRow0(5, s + 1, `ASIGNATURA ${s + 1}: ${str(subjects[s])}`)
    }
    setRow0(
      6,
      0,
      `Semestre: ${str(data.semester)} · Grupo: ${str(data.groupName)} · Aula: ${str(data.classroom)}`,
    )
    setRow0(7, 0, `Evaluación parcial: ${str(data.partialEvaluation)}`)
    setRow0(8, 0, `Mes: ${str(data.monthLabel)}`)
    setRow0(9, 0, `Tutor: ${tutorName}`)

    // Estudiantes en filas 12..26 de TBL[0] y filas de TBL[1]
    const students = Array.isArray(data.students) ? (data.students as Record<string, unknown>[]) : []
    const studentRows: Element[] = []
    for (let r = 10; r < rows.length; r++) {
      const cells = getDirectChildren(rows[r], 'tc')
      if (cells.length >= 10) studentRows.push(rows[r])
    }
    if (tables[1]) {
      const rows2 = getDirectChildren(tables[1], 'tr')
      rows2.forEach((r) => {
        if (getDirectChildren(r, 'tc').length >= 10) studentRows.push(r)
      })
    }

    for (let i = 0; i < students.length && i < studentRows.length; i++) {
      const st = students[i]
      const cells = getDirectChildren(studentRows[i], 'tc')
      const offset = cells.length >= 45 ? 3 : 2
      if (offset === 3) {
        setCellText(doc, cells[0], String(st.listNumber ?? i + 1))
        setCellText(doc, cells[1], str(st.controlNumber))
        setCellText(doc, cells[2], str(st.studentName))
      } else {
        setCellText(doc, cells[0], str(st.controlNumber))
        setCellText(doc, cells[1], str(st.studentName))
      }
      const incMap = (st.incidencesBySubject ?? {}) as Record<string, number[]>
      for (let subj = 0; subj < 6; subj++) {
        const codes = Array.isArray(incMap[String(subj)]) ? incMap[String(subj)] : []
        for (const code of codes) {
          const colIdx = offset + subj * 7 + (Number(code) - 1)
          if (colIdx < cells.length) setCellText(doc, cells[colIdx], 'X')
        }
      }
    }
  }

  if (str(data.reportDate)) {
    replaceMatchingParagraph(doc, paragraphs, (t) => /^Fecha:/i.test(t.trim()), `Fecha: ${str(data.reportDate)}`)
  }
  replaceMatchingParagraph(doc, paragraphs, (t) => /Firma del tutor/i.test(t), `Firma del tutor: ${tutorName}`)
  if (str(data.coordinatorName)) {
    replaceMatchingParagraph(
      doc,
      paragraphs,
      (t) => /Firma del Coordinador/i.test(t),
      `Firma del Coordinador de Tutoría del Depto. Académico: ${str(data.coordinatorName)}`,
    )
  }
  const obs = str(data.observations)
  if (obs) {
    const pObs = doc.createElementNS(W_NS, 'w:p')
    setParagraphText(
      doc,
      pObs,
      `Sesiones individuales: ${str(data.individualSessions, '0')} · Sesiones grupales: ${str(data.groupSessions, '0')} · Observaciones: ${obs}`,
    )
    body.appendChild(pObs)
  }
}

function fillDocxAnexo15(doc: Document, task: DeliverableTask): void {
  const body = doc.getElementsByTagNameNS(W_NS, 'body')[0]
  if (!body) return
  const data = getPayload(task)
  const tables = getDirectChildren(body, 'tbl')
  if (!tables[0]) return
  const rows = getDirectChildren(tables[0], 'tr')

  if (rows[2]) setCellText(doc, getDirectChildren(rows[2], 'tc')[0], `SEMESTRE: ${str(data.semester)}`)
  if (rows[3]) {
    const ctrl = str(data.studentControlNumber)
    setCellText(
      doc,
      getDirectChildren(rows[3], 'tc')[0],
      `NOMBRE DEL ESTUDIANTE: ${str(data.studentName)}${ctrl ? ` (${ctrl})` : ''}`,
    )
  }

  const passing = Number(data.passingGrade ?? 70)
  const subjects = Array.isArray(data.subjects) ? (data.subjects as Record<string, unknown>[]) : []
  for (let i = 0; i < subjects.length && i + 6 < rows.length; i++) {
    const rowData = subjects[i]
    const cells = getDirectChildren(rows[i + 6], 'tc')
    setCellText(doc, cells[0], `${rowData.rowNumber ?? i + 1}. ${str(rowData.subjectName)}`)
    const topics = Array.isArray(rowData.topics) ? (rowData.topics as unknown[]) : []
    for (let t = 0; t < 8; t++) {
      const val = str(topics[t])
      const num = Number(val)
      const isFail = val !== '' && Number.isFinite(num) && num < passing
      setCellText(doc, cells[t + 1], val, isFail ? 'DC2626' : undefined)
    }
    setCellText(doc, cells[9], str(rowData.observations))
  }
}

function fillDocxAnexo19A(doc: Document, task: DeliverableTask): void {
  const body = doc.getElementsByTagNameNS(W_NS, 'body')[0]
  if (!body) return
  const data = getPayload(task)
  const paragraphs = getDirectChildren(body, 'p')
  const tables = getDirectChildren(body, 'tbl')
  const tutorName = getTutorName(task, data)

  const students = Array.isArray(data.students) ? (data.students as Record<string, unknown>[]) : []

  if (tables[0]) {
    const rows = getDirectChildren(tables[0], 'tr')
    if (rows[1]) {
      setCellText(doc, getDirectChildren(rows[1], 'tc')[0], `Instituto Tecnológico: ${str(data.instituteName, 'Superior de Monclova')}`)
    }
    if (rows[2]) {
      const c = getDirectChildren(rows[2], 'tc')
      setCellText(doc, c[0], `Nombre del Tutor: ${tutorName}`)
      setCellText(doc, c[1], `Fecha: ${str(data.reportDate)}`)
    }
    if (rows[3]) {
      const c = getDirectChildren(rows[3], 'tc')
      setCellText(doc, c[0], `Programa educativo: ${str(data.educationalProgram)}`)
      setCellText(doc, c[1], `Grupo: ${str(data.groupName)}`)
      setCellText(doc, c[2], `Hora: ${str(data.scheduleHour)}`)
    }

    for (let i = 0; i < 20 && i < students.length && i + 6 < rows.length; i++) {
      const st = students[i]
      const c = getDirectChildren(rows[i + 6], 'tc')
      setCellText(doc, c[0], `${st.listNumber ?? i + 1}. ${str(st.studentName)}`)
      setCellText(doc, c[1], str(st.groupTutoringCount))
      setCellText(doc, c[2], str(st.individualTutoringCount))
      setCellText(doc, c[3], str(st.referredCount))
      setCellText(doc, c[4], str(st.referredArea))
    }
  }

  if (tables[1]) {
    const rows2 = getDirectChildren(tables[1], 'tr')
    for (let i = 20; i < 25 && i < students.length && i - 20 < rows2.length; i++) {
      const st = students[i]
      const c = getDirectChildren(rows2[i - 20], 'tc')
      setCellText(doc, c[0], `${st.listNumber ?? i + 1}. ${str(st.studentName)}`)
      setCellText(doc, c[1], str(st.groupTutoringCount))
      setCellText(doc, c[2], str(st.individualTutoringCount))
      setCellText(doc, c[3], str(st.referredCount))
      setCellText(doc, c[4], str(st.referredArea))
    }
    if (rows2[6] && str(data.observations)) {
      setCellText(doc, getDirectChildren(rows2[6], 'tc')[0], `Observaciones: ${str(data.observations)}`)
    }
  }

  if (str(data.deliveryDate)) {
    replaceMatchingParagraph(
      doc,
      paragraphs,
      (t) => /Fecha de entrega/i.test(t),
      `Fecha de entrega de este reporte: ${str(data.deliveryDate)}`,
    )
  }
  const signedAt = str(data.tutorSignedAt)
  replaceMatchingParagraph(
    doc,
    paragraphs,
    (t) => /Nombre y firma del tutor/i.test(t),
    `Nombre y firma del tutor: ${tutorName}${signedAt ? ` (${signedAt})` : ''}`,
  )
}

// ============================================================================
// Helpers XLSX (OpenXML xl/worksheets/sheetN.xml)
// ============================================================================

function colLettersToNum(letters: string): number {
  let num = 0
  for (let i = 0; i < letters.length; i++) {
    num = num * 26 + (letters.charCodeAt(i) - 64)
  }
  return num
}

function parseCellRef(ref: string): { col: number; row: number } {
  const m = /^([A-Z]+)(\d+)$/.exec(ref)
  if (!m) return { col: 1, row: 1 }
  return { col: colLettersToNum(m[1]), row: Number(m[2]) }
}

const FORMULA_INJECTION_PREFIX = /^[\s\u0000-\u001F]*[=+\-@\t\r]/

/**
 * Neutraliza posible inyección de fórmulas en celdas de texto .xlsx
 * anteponiendo apóstrofe cuando inicia con =, +, -, @, tab o retorno.
 */
export function neutralizeSpreadsheetFormula(raw: string): string {
  if (!raw) return ''
  return FORMULA_INJECTION_PREFIX.test(raw) ? `'${raw}` : raw
}

function setXlsxCell(
  doc: Document,
  ref: string,
  value: string | number | undefined | null,
  asNumber = false,
): void {
  const textVal = value === null || value === undefined ? '' : String(value).trim()
  if (textVal === '') return

  const sheetData = doc.getElementsByTagNameNS(SPREADSHEET_NS, 'sheetData')[0]
  if (!sheetData) return

  const { col: targetCol, row: targetRow } = parseCellRef(ref)
  const rows = getDirectChildren(sheetData, 'row')
  let rowEl = rows.find((r) => Number(r.getAttribute('r')) === targetRow)

  if (!rowEl) {
    rowEl = doc.createElementNS(SPREADSHEET_NS, 'row')
    rowEl.setAttribute('r', String(targetRow))
    const nextRow = rows.find((r) => Number(r.getAttribute('r')) > targetRow)
    if (nextRow) sheetData.insertBefore(rowEl, nextRow)
    else sheetData.appendChild(rowEl)
  }

  const cells = getDirectChildren(rowEl, 'c')
  let cellEl = cells.find((c) => c.getAttribute('r') === ref)

  // Respetar celdas con fórmula existente válida
  if (cellEl) {
    const fEl = getDirectChildren(cellEl, 'f')[0]
    if (fEl && (fEl.textContent ?? '').trim() !== '') return
  } else {
    cellEl = doc.createElementNS(SPREADSHEET_NS, 'c')
    cellEl.setAttribute('r', ref)
    const nextCell = cells.find((c) => parseCellRef(c.getAttribute('r') ?? 'A1').col > targetCol)
    if (nextCell) rowEl.insertBefore(cellEl, nextCell)
    else rowEl.appendChild(cellEl)
  }

  // Limpiar hijos previos de valor preservando atributo de estilo s="..."
  while (cellEl.firstChild) cellEl.removeChild(cellEl.firstChild)

  const numericVal = Number(textVal)
  if (asNumber && Number.isFinite(numericVal)) {
    cellEl.removeAttribute('t')
    const v = doc.createElementNS(SPREADSHEET_NS, 'v')
    v.textContent = String(numericVal)
    cellEl.appendChild(v)
  } else {
    cellEl.setAttribute('t', 'inlineStr')
    const isEl = doc.createElementNS(SPREADSHEET_NS, 'is')
    const tEl = doc.createElementNS(SPREADSHEET_NS, 't')
    tEl.setAttributeNS(XML_NS, 'xml:space', 'preserve')
    tEl.textContent = neutralizeSpreadsheetFormula(textVal)
    isEl.appendChild(tEl)
    cellEl.appendChild(isEl)
  }
}

async function editXlsxSheet(
  zip: JSZip,
  sheetPath: string,
  mutator: (doc: Document) => void,
): Promise<void> {
  const file = zip.file(sheetPath)
  if (!file) return
  const xml = await file.async('string')
  const parser = new DOMParser()
  const doc = parser.parseFromString(xml, 'application/xml')
  if (doc.getElementsByTagName('parsererror').length > 0) return
  mutator(doc)
  const serializer = new XMLSerializer()
  zip.file(sheetPath, serializer.serializeToString(doc))
}

async function fillXlsxDiagnostico(zip: JSZip, task: DeliverableTask): Promise<void> {
  const data = getPayload(task)
  const tutorName = getTutorName(task, data)
  await editXlsxSheet(zip, 'xl/worksheets/sheet1.xml', (doc) => {
    setXlsxCell(doc, 'D5', `fecha: ${str(data.reportDate)}`)
    setXlsxCell(doc, 'B6', `Tutor: ${tutorName}`)
    setXlsxCell(doc, 'D6', `grupo: ${str(data.groupName, str(task.prefilledData?.grupo))}`)
    setXlsxCell(doc, 'D7', `Turno: ${str(data.shift, str(task.prefilledData?.turno))}`)
    setXlsxCell(doc, 'D8', `período: ${str(data.periodLabel, getPeriodLabel(task.periodoId))}`)

    if (data.totalReceivedStudents !== undefined) {
      setXlsxCell(doc, 'B11', Number(data.totalReceivedStudents), true)
    }
    if (data.droppedOutCount !== undefined || str(data.dropoutReasons)) {
      setXlsxCell(
        doc,
        'B15',
        `Desertaron: ${str(data.droppedOutCount, '0')}. Motivos: ${str(data.dropoutReasons, 'Sin deserción')}`,
      )
    }
    if (data.approvedCount !== undefined || data.failedCount !== undefined) {
      setXlsxCell(
        doc,
        'B19',
        `Aprobados: ${str(data.approvedCount, '0')} · Reprobados: ${str(data.failedCount, '0')}`,
      )
    }
    if (str(data.groupCharacteristics)) {
      setXlsxCell(doc, 'B23', str(data.groupCharacteristics))
    }
  })
}

async function fillXlsxSeguimientoMensual(zip: JSZip, task: DeliverableTask): Promise<void> {
  const t14 = getTab(task, 'anexo_14_trayectoria_academica')
  const t15 = getTab(task, 'anexo_15_desempeno_acad')
  const tReprob = getTab(task, 'seguimiento_ind_reprob')
  const t19A = getTab(task, 'anexo_19a_mensual_tutor')
  const tInd = getTab(task, 'seguimiento_individual')
  const tAsist = getTab(task, 'lista_asistencia')

  // Hoja 1: ANEXO 14 Trayectoria Academica
  await editXlsxSheet(zip, 'xl/worksheets/sheet1.xml', (doc) => {
    const h = (t14.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B6', str(h.career))
    setXlsxCell(doc, 'C9', str(h.monthLabel))
    setXlsxCell(doc, 'C10', `DOCENTE: ${getTutorName(task, t14)}`)
    setXlsxCell(doc, 'B11', str(h.groupName))
    const rows = Array.isArray(t14.rows) ? (t14.rows as Record<string, unknown>[]) : []
    const incCols = ['D', 'E', 'F', 'G', 'H', 'I', 'J']
    rows.forEach((r, idx) => {
      const rowNum = 13 + idx
      setXlsxCell(doc, `B${rowNum}`, str(r.matricula))
      setXlsxCell(doc, `C${rowNum}`, str(r.studentName))
      const incs = Array.isArray(r.incidences) ? (r.incidences as number[]) : []
      incs.forEach((code) => {
        const col = incCols[Number(code) - 1]
        if (col) setXlsxCell(doc, `${col}${rowNum}`, 'X')
      })
      setXlsxCell(doc, `BA${rowNum}`, str(r.notes))
    })
  })

  // Hoja 2: ANEXO 15 desempeño acad
  await editXlsxSheet(zip, 'xl/worksheets/sheet2.xml', (doc) => {
    const h = (t15.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B3', str(h.groupName))
    setXlsxCell(doc, 'B4', getTutorName(task, t15))
    const rows = Array.isArray(t15.rows) ? (t15.rows as Record<string, unknown>[]) : []
    const cols = ['B', 'C', 'D', 'E', 'F', 'G', 'H', 'I']
    rows.slice(0, 7).forEach((r, idx) => {
      const rowNum = 7 + idx
      setXlsxCell(doc, `A${rowNum}`, `${idx + 1}. ${str(r.subjectName)}`)
      const topics = Array.isArray(r.topics) ? (r.topics as unknown[]) : []
      topics.slice(0, 8).forEach((val, tIdx) => {
        if (str(val) !== '') setXlsxCell(doc, `${cols[tIdx]}${rowNum}`, str(val), true)
      })
      setXlsxCell(doc, `J${rowNum}`, str(r.observations))
    })
  })

  // Hoja 3: SEGUIMIENTO IND. REPROB.
  await editXlsxSheet(zip, 'xl/worksheets/sheet3.xml', (doc) => {
    const h = (tReprob.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B3', `Carrera: ${str(h.career)}`)
    setXlsxCell(doc, 'B5', `Nombre del Tutor: ${getTutorName(task, tReprob)}`)
    setXlsxCell(doc, 'G5', `Grupo: ${str(h.groupName)}`)
    setXlsxCell(doc, 'K5', `Turno: ${str(h.shift)}`)
    const rows = Array.isArray(tReprob.rows) ? (tReprob.rows as Record<string, unknown>[]) : []
    rows.slice(0, 14).forEach((r, idx) => {
      const rowNum = 8 + idx
      setXlsxCell(doc, `B${rowNum}`, `${str(r.claveMateria)} ${str(r.subjectName)}`.trim())
      setXlsxCell(doc, `D${rowNum}`, str(r.preventiveAction))
      const enrolled = Number(r.enrolled ?? 0)
      const failed = Number(r.failed ?? 0)
      if (enrolled > 0) {
        const pct = Number(((Math.min(failed, enrolled) * 100) / enrolled).toFixed(1))
        setXlsxCell(doc, `M${rowNum}`, pct, true)
      }
    })
  })

  // Hoja 4: Anexo 19A Mensual del tutor
  await editXlsxSheet(zip, 'xl/worksheets/sheet4.xml', (doc) => {
    const h = (t19A.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'A5', `Nombre del Tutor: ${getTutorName(task, t19A)}`)
    setXlsxCell(doc, 'A6', `Programa educativo: ${str(h.career)}`)
    setXlsxCell(doc, 'C6', `Grupo: ${str(h.groupName)}`)
    const rows = Array.isArray(t19A.rows) ? (t19A.rows as Record<string, unknown>[]) : []
    rows.slice(0, 25).forEach((r, idx) => {
      const rowNum = 9 + idx
      setXlsxCell(doc, `B${rowNum}`, str(r.studentName))
      setXlsxCell(doc, `C${rowNum}`, str(r.groupCount), true)
      setXlsxCell(doc, `D${rowNum}`, str(r.individualCount), true)
      setXlsxCell(doc, `E${rowNum}`, str(r.referredCount), true)
      setXlsxCell(doc, `F${rowNum}`, str(r.referredArea))
    })
  })

  // Hoja 5: SEGUIMIENTO INDIVIDUAL
  await editXlsxSheet(zip, 'xl/worksheets/sheet5.xml', (doc) => {
    const h = (tInd.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B7', `NOMBRE DEL TUTOR: ${getTutorName(task, tInd)}`)
    setXlsxCell(doc, 'B8', `PERÍODO: ${str(h.periodLabel, getPeriodLabel(task.periodoId))}`)
    setXlsxCell(doc, 'F8', `GRUPO: ${str(h.groupName)}`)
    setXlsxCell(doc, 'C9', str(h.shift))
    setXlsxCell(doc, 'F9', `CARRERA: ${str(h.career)}`)
    const rows = Array.isArray(tInd.rows) ? (tInd.rows as Record<string, unknown>[]) : []
    if (rows[0]) {
      setXlsxCell(doc, 'F7', `FECHA: ${str(rows[0].sessionDate)}`)
      setXlsxCell(doc, 'B11', `NOMBRE DEL ALUMNO: ${str(rows[0].studentName)}`)
      setXlsxCell(doc, 'B12', `MATRÍCULA: ${str(rows[0].matricula)}`)
      setXlsxCell(doc, 'B15', str(rows[0].reason))
      setXlsxCell(doc, 'B21', str(rows[0].agreements))
    }
  })

  // Hoja 6: LISTA DE ASISTENCIA
  await editXlsxSheet(zip, 'xl/worksheets/sheet6.xml', (doc) => {
    const h = (tAsist.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'A4', `PERIODO: ${str(h.periodLabel, getPeriodLabel(task.periodoId))}`)
    setXlsxCell(doc, 'A5', `DOCENTE: ${getTutorName(task, tAsist)}`)
    const rows = Array.isArray(tAsist.rows) ? (tAsist.rows as Record<string, unknown>[]) : []
    rows.slice(0, 35).forEach((r, idx) => {
      const rowNum = 9 + idx
      setXlsxCell(doc, `B${rowNum}`, `${str(r.matricula)} - ${str(r.studentName)}`.replace(/^ - /, ''))
      setXlsxCell(doc, `C${rowNum}`, r.s1 ? '✓' : 'F')
      setXlsxCell(doc, `D${rowNum}`, r.s2 ? '✓' : 'F')
      setXlsxCell(doc, `E${rowNum}`, r.s3 ? '✓' : 'F')
      setXlsxCell(doc, `F${rowNum}`, r.s4 ? '✓' : 'F')
    })
  })
}

async function fillXlsxSeguimientoFinal(zip: JSZip, task: DeliverableTask): Promise<void> {
  const t19 = getTab(task, 'anexo_19_reporte_semestral')
  const tInf = getTab(task, 'informe_final_tutores')
  const tRep = getTab(task, 'resultados_indice_reprob')
  const tCar = getTab(task, 'caracteristicas_gpo')

  // Hoja 1: Anexo 19 Reporte Semestral
  await editXlsxSheet(zip, 'xl/worksheets/sheet1.xml', (doc) => {
    const h = (t19.header ?? {}) as Record<string, unknown>
    const sig = (t19.signature ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'A5', `Nombre del Tutor: ${getTutorName(task, t19)}`)
    setXlsxCell(doc, 'F5', `Fecha: ${str(h.reportDate)}`)
    setXlsxCell(doc, 'B6', str(h.educationalProgram))
    setXlsxCell(doc, 'C6', `Grupo: ${str(h.groupName)}  Turno: ${str(h.shift)}`)
    setXlsxCell(doc, 'F6', `Hora: ${str(h.scheduleHour)}`)
    const rows = Array.isArray(t19.rows) ? (t19.rows as Record<string, unknown>[]) : []
    rows.slice(0, 26).forEach((r, idx) => {
      const rowNum = 9 + idx
      setXlsxCell(doc, `B${rowNum}`, str(r.studentName))
      setXlsxCell(doc, `C${rowNum}`, str(r.groupCount), true)
      setXlsxCell(doc, `D${rowNum}`, str(r.individualCount), true)
      setXlsxCell(doc, `E${rowNum}`, str(r.referredCount), true)
      setXlsxCell(doc, `F${rowNum}`, str(r.referredArea))
    })
    if (str(t19.observations)) setXlsxCell(doc, 'A46', str(t19.observations))
    if (str(sig.deliveryDate)) setXlsxCell(doc, 'A56', str(sig.deliveryDate))
    if (str(sig.tutorName)) {
      setXlsxCell(doc, 'B65', `${str(sig.tutorName)}${str(sig.signedAt) ? ` (${str(sig.signedAt)})` : ''}`)
    }
  })

  // Hoja 2: informe final de tutores
  await editXlsxSheet(zip, 'xl/worksheets/sheet2.xml', (doc) => {
    const h = (tInf.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'D3', `fecha: ${str(h.reportDate)}`)
    setXlsxCell(doc, 'B4', `Tutor: ${getTutorName(task, tInf)}`)
    setXlsxCell(doc, 'D4', `grupo: ${str(h.groupName)}`)
    setXlsxCell(doc, 'D5', `Turno: ${str(h.shift)}`)
    setXlsxCell(doc, 'B8', str(tInf.activitiesPerformed))
    if (tInf.droppedOutCount !== undefined || str(tInf.dropoutReasons)) {
      setXlsxCell(doc, 'B14', `Desertaron: ${str(tInf.droppedOutCount, '0')}. ${str(tInf.dropoutReasons)}`)
    }
    if (tInf.totalStudents !== undefined) {
      setXlsxCell(
        doc,
        'B17',
        `Total: ${str(tInf.totalStudents)} · Aprobados: ${str(tInf.approvedCount, '0')} · Reprobados: ${str(tInf.failedCount, '0')}`,
      )
    }
    const causes = Array.isArray(tInf.failureCausesBySubject)
      ? (tInf.failureCausesBySubject as Record<string, unknown>[])
      : []
    causes.slice(0, 18).forEach((c, idx) => {
      const rowNum = 23 + idx
      setXlsxCell(doc, `B${rowNum}`, str(c.subjectName))
      setXlsxCell(doc, `C${rowNum}`, str(c.teacherName))
      setXlsxCell(doc, `D${rowNum}`, str(c.students))
      setXlsxCell(doc, `E${rowNum}`, str(c.failureCause))
    })
    setXlsxCell(doc, 'B43', str(tInf.goalsMetSummary))
    setXlsxCell(doc, 'B46', str(tInf.tutorialFeedback))
  })

  // Hoja 3: RESULTADOS DE INDICE DE REPROB.
  await editXlsxSheet(zip, 'xl/worksheets/sheet3.xml', (doc) => {
    const h = (tRep.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B3', `Carrera: ${str(h.educationalProgram)}`)
    setXlsxCell(doc, 'K3', `Fecha: ${str(h.reportDate)}`)
    setXlsxCell(doc, 'B5', `Nombre del Tutor: ${getTutorName(task, tRep)}`)
    setXlsxCell(doc, 'G5', `Semestre: ${str(h.semester)}`)
    setXlsxCell(doc, 'K5', `Turno: ${str(h.shift)}`)
    const rows = Array.isArray(tRep.rows) ? (tRep.rows as Record<string, unknown>[]) : []
    const cols = ['E', 'F', 'G', 'H', 'I', 'J', 'K', 'L']
    rows.slice(0, 9).forEach((r, idx) => {
      const rowNum = 8 + idx
      setXlsxCell(doc, `B${rowNum}`, str(r.subjectName))
      setXlsxCell(doc, `D${rowNum}`, str(r.teacherName))
      const units = Array.isArray(r.units) ? (r.units as unknown[]) : []
      units.slice(0, 8).forEach((u, uIdx) => {
        if (str(u) !== '') setXlsxCell(doc, `${cols[uIdx]}${rowNum}`, str(u), true)
      })
      if (r.averageFailurePercent !== null && r.averageFailurePercent !== undefined) {
        setXlsxCell(doc, `M${rowNum}`, Number(r.averageFailurePercent), true)
      }
    })
    if (tRep.finalFailureAverage !== null && tRep.finalFailureAverage !== undefined) {
      setXlsxCell(doc, 'M17', Number(tRep.finalFailureAverage), true)
    }
    if (str(tRep.comments)) {
      setXlsxCell(doc, 'B18', `Comentarios: ${str(tRep.comments)}`)
    }
  })

  // Hoja 4: CARACTERISTICAS DEL GPO.
  await editXlsxSheet(zip, 'xl/worksheets/sheet4.xml', (doc) => {
    const h = (tCar.header ?? {}) as Record<string, unknown>
    setXlsxCell(doc, 'B4', `fecha: ${str(h.reportDate)}`)
    setXlsxCell(doc, 'B5', `Tutor: ${getTutorName(task, tCar)}`)
    const blocks = [
      str(tCar.groupDescription),
      str(tCar.strengths) ? `Fortalezas: ${str(tCar.strengths)}` : '',
      str(tCar.opportunityAreas) ? `Áreas de oportunidad: ${str(tCar.opportunityAreas)}` : '',
      str(tCar.recommendations) ? `Recomendaciones: ${str(tCar.recommendations)}` : '',
    ].filter(Boolean)
    if (blocks.length > 0) setXlsxCell(doc, 'B7', blocks.join('\n\n'))
  })
}

/**
 * Rellena la plantilla oficial (.docx o .xlsx) con los datos guardados por el tutor
 * preservando estilos, tablas, celdas combinadas y fórmulas del archivo original.
 */
export async function fillOfficialTemplate(
  templateBlob: Blob,
  task: DeliverableTask,
): Promise<Blob> {
  const zip = await JSZip.loadAsync(await templateBlob.arrayBuffer())

  const isDocx =
    task.formatKey === 'PlanTrabajo' ||
    task.formatKey === 'Anexo14' ||
    task.formatKey === 'Anexo15' ||
    task.formatKey === 'Anexo19AMensual'

  if (isDocx) {
    const docEntry = zip.file('word/document.xml')
    if (docEntry) {
      const xml = await docEntry.async('string')
      const doc = new DOMParser().parseFromString(xml, 'application/xml')
      if (doc.getElementsByTagName('parsererror').length === 0) {
        if (task.formatKey === 'PlanTrabajo') fillDocxPlanTrabajo(doc, task)
        else if (task.formatKey === 'Anexo14') fillDocxAnexo14(doc, task)
        else if (task.formatKey === 'Anexo15') fillDocxAnexo15(doc, task)
        else if (task.formatKey === 'Anexo19AMensual') fillDocxAnexo19A(doc, task)
        zip.file('word/document.xml', new XMLSerializer().serializeToString(doc))
      }
    }
    return await zip.generateAsync({
      type: 'blob',
      mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    })
  }

  if (task.formatKey === 'DiagnosticoInicial') {
    await fillXlsxDiagnostico(zip, task)
  } else if (task.formatKey === 'SeguimientoMensual') {
    await fillXlsxSeguimientoMensual(zip, task)
  } else if (task.formatKey === 'SeguimientoFinal') {
    await fillXlsxSeguimientoFinal(zip, task)
  }

  return await zip.generateAsync({
    type: 'blob',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  })
}
