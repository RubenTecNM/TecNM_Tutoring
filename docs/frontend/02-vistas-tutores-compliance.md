# 02 — Vistas de Tutores y Reglas de Entregas (Módulo Compliance)

El dashboard [`ComplianceView.vue`](../../frontend/src/modules/compliance/views/ComplianceView.vue) organiza la operación del tutor en **4 entregas bimestrales secuenciales** definidas en [`deliverySchedule.ts`](../../frontend/src/modules/compliance/utils/deliverySchedule.ts) y abre cada entregable en su vista dedicada propagando `entregaNumero`, `tabKey`, bimestre y periodo de elaboración y entrega.

---

## 1. Calendario de 5 Informes (Mes Fijo) y Orden por Documento

Cada informe tiene **mes fijo** por periodo (`Feb–Jun` en P1; `Sep–Dic` + `Ene año+1` en P2). El **día exacto de entrega** (`1..maxDay`) lo asigna y edita únicamente el rol de **Coordinación (`Admin`)** por cada documento vía [`CoordinatorDeliverySchedulePanel.vue`](../../frontend/src/modules/compliance/components/CoordinatorDeliverySchedulePanel.vue); el rol **Tutor (`User`)** lo visualiza en **solo lectura** en tarjetas, tablas, [`DeliveryContextBanner.vue`](../../frontend/src/modules/compliance/components/DeliveryContextBanner.vue) y [`FormatDocumentPreview.vue`](../../frontend/src/modules/compliance/components/FormatDocumentPreview.vue).

| Informe | Mes fijo (`P1` / `P2`) | Audiencia | Documentos en orden estricto | Regla |
| :---: | :--- | :--- | :--- | :---: |
| **1** | **Febrero** / **Septiembre** | Tutor | 1. Plan de Trabajo (`PlanTrabajo`)<br>2. Informe Diagnóstico (`DiagnosticoInicial`)<br>3. Anexo 14 (`Anexo14`)<br>4. Anexo 15 (`Anexo15` — **opcional**)<br>5. Anexo 19-A (`Anexo19AMensual`)<br>6. Lista de asistencia (`SeguimientoMensual`, hoja `lista_asistencia`) | 5 oblig. + 1 opc. |
| **2** | **Marzo** / **Octubre** | Tutor | 1. Anexo 14 (`Anexo14`)<br>2. Anexo 15 (`Anexo15` — **opcional**)<br>3. Anexo 19-A (`Anexo19AMensual`)<br>4. Índice de reprobación (`SeguimientoMensual`, hoja `seguimiento_ind_reprob`)<br>5. Lista de asistencia (`SeguimientoMensual`, hoja `lista_asistencia`) | 4 oblig. + 1 opc. |
| **3** | **Abril** / **Noviembre** | Tutor | Igual que el 2° informe (Anexo 14, Anexo 15 **opcional**, Anexo 19-A, Índice de reprobación y Lista de asistencia) | 4 oblig. + 1 opc. |
| **4** | **Mayo** / **Diciembre** | Tutor | 1. Características de grupo (`SeguimientoFinal`, hoja `caracteristicas_gpo`)<br>2. Índice de reprobación (`SeguimientoFinal`, hoja `resultados_indice_reprob`)<br>3. Anexo 19 Reporte semestral (`SeguimientoFinal`, hoja `anexo_19_reporte_semestral`)<br>4. Informe final de tutores (`SeguimientoFinal`, hoja `informe_final_tutores`, con evidencia fotográfica) | 4 oblig. |
| **5** | **Junio** / **Enero (`año+1`)** | **Solo Coordinación** | 1. Informe final coordinación (`InformeFinalCoordinacion` → `ReporteSemestralCoordinadorView`) | Exclusivo Admin (no asignado a tutores) |

---

## 2. Reglas de Bloqueo Secuencial y Anexo 15 Opcional

1. **Candado secuencial (`computeDeliveryGroups` / `getTaskLockState`):**
   - Mientras falte por enviar (`status !== 'OnTime' && status !== 'Late'`) cualquier formato **obligatorio** de la entrega `N`, la entrega `N+1` (y posteriores) permanece bloqueada.
   - En UI (`ComplianceView.vue`): el bloque muestra badge `Bloqueada`, lista exacta de formatos obligatorios faltantes en `Entrega N-1` y botón `Bloqueada` deshabilitado.
   - En vistas dedicadas (`DeliveryContextBanner.vue` + `complianceApi.getDeliverableLockReason`): si un tutor intenta abrir directamente por URL un formato de una entrega bloqueada, la vista entra en modo solo lectura (`isReadOnly = true`) y muestra el aviso de bloqueo.
   - En capa API (`complianceApi.saveDeliverableForm`): rechaza con `409 DELIVERY_LOCKED` cualquier intento de guardado/envío sobre una entrega bloqueada.
2. **Anexo 15 opcional (`opcional: true`):**
   - Muestra badge `Opcional` y aviso explícito tanto en el bloque de entrega como en `DeliveryContextBanner.vue`:
     > *"Opcional: solo se proporciona a estudiantes cuando no conocen sus evaluaciones; su omisión no bloquea el cumplimiento de la entrega ni el avance al siguiente bimestre."*
   - Excluido del conteo de pendientes obligatorios, del candado secuencial y del umbral del 90% de Coordinación.

---

## 3. Propagación de Contexto (`DeliveryContextBanner` y `deliveryContext`)

Todas las 7 vistas dedicadas y `FormatDocumentPreview.vue` reciben y muestran `DeliveryContextMetadata`:

- `entregaNumero`: `1 | 2 | 3 | 4`
- `deliveryLabel`: `'Primera entrega' | 'Segunda entrega' | 'Tercera entrega' | 'Cuarta entrega'`
- `reportLabel`: `'Primer reporte' | 'Segundo reporte' | 'Tercer reporte' | 'Cuarto reporte / Informe final'`
- `bimesterLabel` y `elaborationWindowLabel` (resueltos dinámicamente para el año/periodo)
- `finalReportNote` (en entregas 3 y 4)
- `opcional` y `optionalNote` (en Anexo 15)

Al guardar borrador o entregar (`saveDeliverableForm`), `deliveryContext` se envía tanto en la raíz del request como dentro de `formPayload.deliveryContext`.

---

## 4. Catálogo de las 7 Vistas Dedicadas

1. **`PlanTrabajoView.vue`** (`/compliance/plan-trabajo/:deliverableId`) — 16 sesiones semanales con fechas parametrizadas según el año/semestre del periodo, actividades mensuales normativas y firma del tutor.
2. **`DiagnosticoInicialView.vue`** (`/compliance/diagnostico-inicial/:deliverableId`) — 4 preguntas estructuradas con validaciones de consistencia (`desertores <= total`, `aprobados + reprobados <= total`).
3. **`Anexo14View.vue`** (`/compliance/anexo-14/:deliverableId`) — Matriz de estudiantes × 6 asignaturas × incidencias `1–7`; selector de meses derivado dinámicamente del periodo (`Ene–Jun` o `Jul–Dic`).
4. **`Anexo15View.vue`** (`/compliance/anexo-15/:deliverableId`) — 7 asignaturas × temas `I–VIII` (`0–100`, `< 70` en rojo, alerta `> 1` tema reprobado); marcado explícitamente como `opcional: true`.
5. **`Anexo19AView.vue`** (`/compliance/anexo-19a/:deliverableId`) — 25 estudiantes, atención grupal/individual, canalizaciones y área de apoyo (alimenta gráficas de Métricas).
6. **`SeguimientoMensualView.vue`** (`/compliance/seguimiento-mensual/:deliverableId`) — 6 pestañas independientes (`anexo_14_trayectoria_academica`, `anexo_15_desempeno_acad`, `seguimiento_ind_reprob`, `anexo_19a_mensual_tutor`, `seguimiento_individual`, `lista_asistencia`). Selecciona automáticamente la hoja indicada por `?tabKey=` o `task.defaultTabKey`.
7. **`SeguimientoFinalView.vue`** (`/compliance/seguimiento-final/:deliverableId`) — 4 pestañas ordenadas conforme a Entrega 4 (`caracteristicas_gpo`, `resultados_indice_reprob`, `anexo_19_reporte_semestral`, `informe_final_tutores`) + carga de evidencia fotográfica (JPG/PNG/WEBP, máx. 5 MB, hasta 10 imágenes). Selecciona automáticamente la hoja indicada por `?tabKey=` o `task.defaultTabKey`.

---

## 5. Supervisión de Coordinación y Consumo del Seed Realista

- **Coordinadores (3):** Matutino, Nocturno y General operan con visibilidad global sobre los 20 tutores y 6 carreras activas, mostrando el banner de periodo escolar vs. laboral, semestres habilitados (`Impares` en Ago–Dic; `Pares` en Feb–Jun) y botón **Reiniciar datos de prueba** (`Admin`).
- **Aislamiento de tutor (1 carrera · 1 semestre):** cada tutor (`D0001`–`D0020`) recibe en `prefilledData` y en sus vistas dedicadas las materias reales de su retícula y su cohorte activa + alumnos **recursadores** etiquetados `[Recursador X° · Materia]` en `Anexo14View`, `Anexo15View`, `Anexo19AView`, `SeguimientoMensualView` (`lista_asistencia`, `seguimiento_ind_reprob`) y `SeguimientoFinalView`.
- Filtros por **Periodo semestral**, **Entrega / Reporte (`1..4`)**, **Mes**, **Estado**, **Formato** y búsqueda de docente.
- **Archivos y Anexos Oficiales de Tutoría:** muestra badges de entregas (`E1`–`E4`), indicador `Opcional` en Anexo 15, conteo de tutores actualizados y panel `Ver detalles` con todos los tutores activos para inspeccionar modificaciones, previsualizar y descargar el formato llenado.
- **Lista de Docentes Tutores:** muestra pendientes obligatorios y diálogo de detalle con columna `Entrega / Bimestre`.
