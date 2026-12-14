# Compliance — Spec Frontend

Contrato compartido de BD: [`docs/specs/especificaciones_de_base_de_datos.md`](../../../../../docs/specs/especificaciones_de_base_de_datos.md).
Spec de BD del módulo: [`backend/Modules/Compliance/specs/compliance_database_spec.md`](../../../../../backend/Modules/Compliance/specs/compliance_database_spec.md).
Spec de Métricas y Cierre: [`frontend/src/modules/metrics/specs/metrics.spec.md`](../../metrics/specs/metrics.spec.md).
Este archivo añade responsabilidades exclusivas del frontend. No duplica contratos HTTP ni esquema de BD.

---

## 1. Dominio y Reglas de Captura

Migra el flujo del tutor de subida de archivos arbitrarios a **tareas/formularios estructurados pre-rellenados** desde PostgreSQL 19 (`snake_case`), manteniendo el monitoreo de cumplimiento de los 54 docentes y el semáforo de mora para `Admin`[cite: 3, 4, 5, 6].

**Reglas de negocio de captura y exportación:**
- **Sin subida de archivos como flujo principal:** El tutor no sube archivos arbitrarios. El sistema pre-rellena datos existentes en BD (alumnos, matrículas, números de lista, carrera, semestre, grupo, turno, tutor) y el docente completa únicamente campos faltantes (checklists, calificaciones/incidencias, observaciones y datos requeridos).
- **Evidencias fotográficas condicionales:** Solo se habilitan/solicitan evidencias fotográficas en los formatos o actividades que lo requieran; no se exigen cuando no aplican.
- **Tiempos de entrega parametrizables:** Las fechas o ventanas de entrega quedan configurables para agregarse después sin bloquear la captura, guardado, vista previa ni exportación.
- **Vista previa y exportación desde plantilla:** La Vista PDF se presenta dentro del diálogo de la aplicación. Al exportar, los datos guardados se inyectan en la plantilla oficial. Los libros también ofrecen Vista XLSX.
- **Cierre / Reporte Semestral Final:** Se consolida dentro del módulo `metrics` al alcanzar el umbral del 90% (9 de 10 entregas) para elaborar el reporte semestral final.

**Roles y alcance:**

| Rol JWT | Acceso |
| :--- | :--- |
| `Admin` | Visualiza tabla completa de los 54 docentes, filtra por periodo, mes, formato/pestaña y estado, consulta detalle de tareas/respuestas por docente, previsualiza y exporta desde plantilla. No llena tareas de tutor. |
| `User` (Docente) | Ve solo sus propias tareas/formatos asignados (`docente_clave` resuelto en backend). Completa formularios/tablas pre-rellenados, guarda/envía avances, adjunta evidencias fotográficas solo si el formato lo requiere y consulta vista previa/exportación propia según aplique. |

Filtrado por rol y autoridad de negocio ocurren en el backend (.NET 10). Frontend no infiere permisos ni calcula reglas críticas de estado.

---

## 2. Catálogo de Formatos / Tareas del Docente / Tutor (7 Archivos)

Los 7 archivos del Docente / Tutor se estructuran como **ventanas únicas** (sin múltiples hojas) o **vistas con pestañas** (libros `.xlsx` multi-hoja):

### Ventana única (5 formatos)
1. `PlanTrabajo` — **Plan de trabajo del tutor** (`FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx`)[cite: 3].
2. `DiagnosticoInicial` — **Informe del Diagnóstico** (`DIAGNOSTICO-INICIAL TUTORIAS - FJ-26.xlsx`).
3. `Anexo14` — **Formato de Seguimiento de la Trayectoria Académica** (`Anexo 14.docx`)[cite: 5].
4. `Anexo15` — **Formato de Registro para Desempeño Académico** (`Anexo 15.docx`)[cite: 4].
5. `Anexo19AMensual` — **Reporte Mensual del Tutor** (`Anexo 19-A.docx`)[cite: 6].

### Vista con pestañas — Seguimiento Mensual (`Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx`, 6 pestañas)
6. `SeguimientoMensual` — Pestañas:
   - `anexo_14_trayectoria_academica` (*ANEXO 14 Trayectoria Academica*)
   - `anexo_15_desempeno_acad` (*ANEXO 15 desempeño acad*)
   - `seguimiento_ind_reprob` (*SEGUIMIENTO IND. REPROB.*)
   - `anexo_19a_mensual_tutor` (*Anexo 19A Mensual del tutor*)
   - `seguimiento_individual` (*SEGUIMIENTO INDIVIDUAL*)
   - `lista_asistencia` (*LISTA DE ASISTENCIA*)

### Vista con pestañas — Seguimiento Final (`Anexos Seguimiento de Tutorías-FINAL- FJ-26.xlsx`, 4 pestañas)
7. `SeguimientoFinal` — Pestañas:
   - `anexo_19_reporte_semestral` (*Anexo 19 Reporte Semestral*)
   - `informe_final_tutores` (*informe final de tutores*)
   - `resultados_indice_reprob` (*RESULTADOS DE INDICE DE REPROB.*)
   - `caracteristicas_gpo` (*CARACTERISTICAS DEL GPO.*)

*(Nota: Los formatos de Coordinación —`REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx` y `tutores a-d 2026.xlsx`— y el insumo `Resultados-por-unidad FINAL.xls` pertenecen al módulo `metrics`).*

---

## 3. Tipos TypeScript (`types/compliance.ts`)

```ts
export type FormatKey =
  | 'PlanTrabajo'
  | 'DiagnosticoInicial'
  | 'Anexo14'
  | 'Anexo15'
  | 'Anexo19AMensual'
  | 'SeguimientoMensual'
  | 'SeguimientoFinal';

export type DeliverableStatus = 'Pending' | 'OnTime' | 'Late';

export interface FormatTabDefinition {
  tabKey: string;
  label: string;
  requiresPhotoEvidence?: boolean;
}

export interface PrefilledFieldValue {
  key: string;
  label: string;
  value: string | number | boolean | null;
}

export interface DeliverableTask {
  id: string;
  docenteClave: string;
  periodoId: number;
  formatKey: FormatKey;
  title: string;
  hasTabs: boolean;
  tabs?: FormatTabDefinition[];
  activeTabKey?: string;
  reportingMonth?: number; // 1-12 si aplica
  status: DeliverableStatus;
  delayDays: number;
  requiresPhotoEvidence: boolean;
  photoEvidenceUrls?: string[];
  prefilledData: Record<string, unknown>;
  formPayload: Record<string, unknown>;
  updatedAt?: string;
}

export interface DocenteComplianceSummary {
  docenteClave: string;
  docenteName: string;
  totalDeliverables: number;
  pending: number;
  pendingRequired: number;
  onTime: number;
  late: number;
  totalDelayDays: number;
}

export interface ComplianceFilters {
  periodoId: number;
  month?: number;
  formatKey?: FormatKey;
  status?: DeliverableStatus;
  search?: string;
}

export interface PaginatedResponse<T> {
  data: T[];
  page: number;
  limit: number;
  total: number;
}
```

---

## 4. Guardas de Integridad, Pestañas y Manejo de Errores HTTP

- **Persistencia por pestaña:** Los libros multi-hoja (`SeguimientoMensual` y `SeguimientoFinal`) guardan su contenido por `tabKey` de forma independiente, advirtiendo antes de descartar cambios no guardados al cambiar de pestaña o cerrar el formulario.
- **Reentrancia:** Botones de guardado, vista previa y exportación bloquean ejecuciones concurrentes (`isSaving`, `isPreviewing`, `isExporting`).
- **Errores HTTP manejados en UI:** `409 Conflict` (concurrencia optimista/duplicado), `413 Payload Too Large` (evidencia fotográfica > 5 MB), `415 Unsupported Media Type` (MIME distinto a `image/jpeg`, `image/png`, `image/webp`) y `422 Unprocessable Entity` (campos obligatorios faltantes o rangos numéricos inválidos al exportar).
- **Pre-validación de exportación:** Advierte o bloquea la descarga si faltan campos obligatorios en la captura del formato o pestaña.

## Asignación y revisión del Plan de Trabajo

- En el detalle de docente, Admin selecciona un mes y asigna el Plan de Trabajo para el periodo consultado.
- Admin abre el Plan de Trabajo para consultar su contenido y marcar como revisada una entrega enviada.
- Ambos roles ven la revisión por separado de la puntualidad. Un Plan de Trabajo real enviado se muestra en solo lectura.
- Las operaciones de asignación y revisión muestran la respuesta de la API y bloquean reentrancia.

## Diagnóstico Inicial

Admin puede asignar y revisar el Diagnóstico Inicial desde los mismos puntos de Cumplimiento. El docente propietario guarda borrador y entrega. Ambos roles ven la revisión por separado de la puntualidad. La pantalla muestra el error de la API en registros reales.

## Seguimiento Mensual en la API

Admin puede asignar un libro por docente, periodo y mes. El docente guarda cada hoja de forma independiente y puede entregar cuando estén guardadas las seis hojas y confirme la firma. Admin puede revisar la entrega. Ambos roles consultan el libro enviado en solo lectura.

Los libros empiezan vacíos y sin datos de demostración; cuando el grupo tiene alumnado inscrito en BD Principal se precarga la lista real, y el tutor puede registrar filas manualmente cuando aplique.

## Seguimiento Final en la API

Admin asigna un libro por docente y periodo y puede revisar la entrega. El docente guarda las cuatro hojas de forma independiente y confirma la firma al entregar. Los libros reales permiten captura manual de alumnos y materias.

## Anexos independientes y descarga mensual

Admin asigna y revisa los anexos 14, 15 y 19A por docente, periodo y mes. Sus formularios Word tienen captura independiente del libro mensual. El docente propietario guarda y entrega. La descarga de un libro mensual real usa las hojas guardadas.

## Descarga de Plan de Trabajo

El botón Exportar .docx descarga la captura guardada en la plantilla oficial editable. Si hay cambios sin guardar, el usuario puede elegir continuar con la versión guardada. Las firmas WebP nuevas se convierten a JPEG antes de guardarse.

## Descarga de anexos Word

Anexos 14, 15 y 19A descargan la última captura guardada en su plantilla oficial DOCX. Los cambios sin guardar se advierten antes de descargar. En Anexos 14 y 19A las firmas WebP nuevas se convierten a JPEG antes de guardarse.

## Vista previa de los siete formatos

La Vista PDF de los anexos Word, el Plan de Trabajo y el Diagnóstico Inicial muestra el diseño integrado con encabezados y tablas. En el tablero muestra los datos guardados y de referencia, con el periodo y la fecha límite cuando existe. En un formulario muestra la captura en pantalla e identifica los cambios sin guardar. La descarga editable usa la versión guardada.

### Vista previa desde el detalle del docente

Admin abre Vista previa desde la fila de un entregable en Ver detalle o en Cumplimiento por formato. Al cerrar la vista desde Ver detalle se recupera el mismo detalle. En un libro se puede consultar el documento completo o seleccionar una hoja. La ruta permanece en Cumplimiento.

Ver detalle muestra el periodo, la entrega y el mes del calendario institucional. Distingue los formatos opcionales y las tareas fuera del calendario. Coordinación puede filtrar por informe, consultar las modificaciones guardadas y descargar. La selección de una hoja programada se comparte entre la consulta, la vista previa y la descarga. Volver de la vista previa conserva el filtro y la posición. La asignación está disponible en una sección desplegable.

## Calendario de cinco informes

El calendario en Cumplimiento muestra los documentos y fechas del periodo consultado. Coordinación fija el día de cada documento y consulta el quinto informe. Los docentes consultan los informes 1 a 4 en solo lectura. Los días se cargan y guardan en la API. Si el servidor rechaza la versión, se informa el conflicto y se puede recargar el calendario.
Cada formulario muestra sus documentos programados para el mes de la asignación. El quinto informe se consulta desde el calendario de coordinación.

## Avance entre informes

La pantalla del docente muestra los cuatro informes y distingue los formatos pendientes de asignar de los pendientes de envío. En los formularios bloqueados se explica qué informe previo falta y se desactiva la captura. El Anexo 15 es opcional para el avance.

## Puntualidad de las entregas

El estado y los días de retraso que muestran las tablas y los indicadores se toman de la API al enviar. Se cuenta como a tiempo todo el día límite en Monclova. Los libros usan la última fecha programada entre sus documentos obligatorios. Sin fecha aplicable se conservan el estado «A tiempo» y cero días de retraso.

## Evidencias del Informe final de tutores

La hoja permite guardar hasta 10 fotografías JPG, PNG o WEBP de máximo 5 MiB cada una. Las fotos seleccionadas se guardan con el formulario, y las fotos persistidas se pueden abrir al volver al borrador o desde la consulta de coordinación. Solo se permite agregar fotos al tutor propietario de un borrador habilitado.

## Cumplimiento por formato

Coordinación selecciona uno de los cuatro informes de tutor y un formato para consultar el padrón activo y sus estados, incluido «Sin asignar». Puede buscar por clave o nombre, filtrar por estado y usar las acciones de formulario, vista previa, exportación y revisión de una tarea asignada.

El panel muestra cuántos docentes tienen actualizaciones, la fecha más reciente registrada y el estado de captura de cada tarea. En los libros mensual y final, cada fila asignada muestra las hojas guardadas sobre el total del libro, por ejemplo «Borrador (2/6 hojas)». El conteo general del libro se conserva al seleccionar una hoja. El filtro «Con actualizaciones» o «Sin cambios» se aplica junto con el estado y la búsqueda. «Sin cambios» muestra solo tareas asignadas y aún sin captura. Formulario, vista previa y exportación usan la misma hoja seleccionada.

El indicador y la columna «Pendientes obligatorios» de Coordinación muestran el conteo de tareas asignadas obligatorias pendientes. Las tarjetas usan el resumen de todo el conjunto filtrado. El Anexo 15 sigue visible como opcional y su estado se consulta en el detalle.

## Tareas agrupadas por informe

El docente ve sus tareas dentro de cada uno de los cuatro informes y puede filtrar por informe, por mes, por formato y por estado. Los contadores muestran el avance real de la secuencia aunque se filtren las filas. Las tareas anteriores que quedan fuera del calendario se muestran aparte. Las opciones de consulta y exportación siguen disponibles en informes bloqueados.

## Vista previa de hojas

Diagnóstico Inicial, Seguimiento Mensual y Seguimiento Final abren en Vista PDF y permiten alternar a Vista XLSX. En los libros de seguimiento, ambas vistas usan las celdas guardadas de la hoja seleccionada. Vista XLSX agrega letras y números de coordenadas. Los registros sin libro disponible muestran un aviso informativo. La descarga editable permanece disponible.

## Protección de cambios sin guardar

Los siete formularios de Cumplimiento y el formulario de captura del tablero avisan antes de salir con cambios sin guardar. En la navegación interna se muestra la confirmación de la aplicación. Al recargar o cerrar la pestaña, se solicita el aviso nativo del navegador. Un guardado exitoso o descartar los cambios desactiva el aviso. Un error al guardar mantiene la protección.

La vista previa comparte un diálogo amplio y adaptable en los siete formatos.

## Catálogo de periodos escolares

El selector usa el catálogo nativo `tutoring_academic_periods` de `tecnm_tutoring`. Consulta el [contrato de periodos](../../../../../backend/Modules/AcademicPeriods/specs/academic_periods.spec.md).

## Apertura de formularios después de un despliegue

Abrir formulario, Capturar y Consultar abren la ruta del formato con la tarea seleccionada. Si Vite detecta que falta un recurso de la aplicación anterior, se abre esa misma ruta con una carga completa. Si hay cambios sin guardar se conserva el formulario y se muestra un aviso. Otros errores de navegación aparecen en el tablero o en el detalle del docente.

## Abrir la hoja del documento programado

En las tareas del tutor y en Ver detalle o Cumplimiento por formato de Coordinación, las acciones de apertura seleccionan la hoja programada. Si el libro tiene varios documentos para el informe, se elige cuál abrir. Los formularios aceptan `?tabKey=` con una clave de su propio libro y la conservan al recargar. Una URL antigua o con clave inválida abre la hoja inicial habitual. Cambiar de hoja mantiene el aviso de cambios sin guardar.

## Calendario en interfaz, Plan de Trabajo multianual y padrón de grupos

- `PlanTrabajo` conserva las fechas oficiales de 2026 y calcula 16 rangos editables de lunes a viernes para otros años. Parte del primer lunes de febrero o del primer lunes a partir del 15 de agosto, según el calendario del periodo. Las fechas ya guardadas se conservan. Sin un calendario reconocible muestra «Semana N».
- `DeliveryContextBanner` resuelve el documento del calendario según formato e informe aplicable, mostrando número de informe, mes fijo y fecha límite configurada.
- `CoordinatorDeliverySchedulePanel` previsualiza en vivo la fecha límite al editar días y valida el rango del mes antes de guardar.
- `SeguimientoMensual` y `SeguimientoFinal` muestran indicador de pestaña con cambios sin guardar (`●`) y permiten eliminar filas agregadas dinámicamente cuando hay más de una fila. `Anexo14` acota los meses disponibles al calendario del periodo.
- Coordinación administra asignaciones de grupos tutorados por periodo (`tutoring_group_assignments`) y el tutor visualiza su alcance de grupo, carrera, semestre y turno, prellenando sus formatos.
- Cuando la captura está vacía y el grupo tiene estudiantes/asignaturas en `TutorRoster`, los anexos cargan automáticamente `groupStudents` (orden A–Z) y `groupSubjects` (hasta 10 materias).
- En Cumplimiento por formato se muestra el resumen de tutores con actualizaciones, fecha de última actualización, ordenamiento alfabético A–Z, paginación de 10 en 10 y filtros «Con actualizaciones» / «Sin cambios» (evaluados por hoja cuando se selecciona una pestaña de libro), y la exportación respeta la hoja elegida.
- Los contadores generales y tablas de Coordinación distinguen pendientes obligatorios de pendientes opcionales y excluyen el `Anexo15` pendiente del total general requerido.
- Las descargas unifican el nombre de archivo con formato, periodo, clave docente, número de entrega y hoja cuando aplica.

## Reglas vigentes de Plazos, Revisión/Firma y Exportadores Oficiales

1. **Sin bloqueo secuencial y tolerancia de 5 días naturales:**
   - Se elimina el candado secuencial rígido entre entregas `N` y `N+1`; los tutores pueden capturar y enviar formatos conforme a calendario.
   - Se aplica una **tolerancia de 5 días naturales** (`GraceToleranceDays = 5`) sobre la fecha límite asignada por Coordinación, con **cálculo unificado de retraso** (días, semanas y meses) en vista general, lista de tutores (`TeacherDetailPanel.vue`) y detalle.
2. **Flujo de Verificación (`Reviewer`) → Autorización y Firma (`Admin`):**
   - `User` (Tutor) firma y entrega usando su firma digital cargada en `/roster` (`users.signature_image`).
   - `Reviewer` (Trabajo Social) verifica el entregable y otorga **"luz verde"** con notas opcionales (`POST/PUT /api/compliance/tasks/{id}/verify`), **sin emitir firma**.
   - `Admin` (Coordinación) autoriza y estampa su firma digital (`POST /api/compliance/tasks/{id}/authorize-sign`), registrando `coordinator_signed_at/by/ip`.
3. **Reglas de captura limpia:**
   - Inicio limpio sin arrastre indebido entre meses/informes, codificación UTF-8 limpia y campos base prellenados bloqueados (`readonly`/`disabled`).
4. **Exportación oficial basada en plantillas (`docs/formats/templates/`):**
   - **Plan de Trabajo** (`FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx`): fidelidad tipográfica/visual, 16 sesiones, paginación y firma digital del tutor.
   - **Anexo 14** (`Anexo 14.docx` y `.xlsx`): N asignaturas (7 subcolumnas de incidencias `1..7`), N estudiantes sin tope fijo, observaciones individuales y generales, paginación por bloques, bordes de firma en filas 44–45 y `FitToWidth = 1` con títulos repetidos.
   - **Anexo 15** (`Anexo 15.docx` y `.xlsx`): llenado completo de datos/semestre/alumnos y soporte dinámico para más de 7 asignaturas.
   - **Anexo 19-A** (`Anexo 19-A.docx` y `.xlsx`): atención grupal/individual, canalizaciones, observaciones y firmas.
   - **Seguimiento Mensual** (`Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx`): 6 hojas en orden oficial; *Lista de asistencia* con sesiones/fechas dinámicas y marcas `✓`/`✕` en fuente estándar; *Seguimiento individual* con búsqueda de alumno, precarga desde otros anexos y exportación por sesión/alumno (`Seguimiento individual - <Nombre o Matrícula>`).

```mermaid
flowchart LR
    DB[(tecnm_tutoring<br/>form_payload + groupStudents<br/>+ groupSubjects + signatures)] --> EXP[ComplianceDocumentExport<br/>PlanWordExport · AnnexWordExport<br/>ComplianceWorkbookExport]
    TPL[docs/formats/templates/<br/>.docx · .xlsx oficiales] --> EXP
    EXP -->|.docx / .xlsx| DL[Descarga directa]
    EXP -->|LibreOffice Headless| PDF[Vista previa PDF]
    EXP -->|Hojas con coordenadas| XLSX[Vista previa XLSX]
```
