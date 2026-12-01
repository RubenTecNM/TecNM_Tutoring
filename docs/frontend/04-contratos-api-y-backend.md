# 04 — Contratos API, Payloads, Errores y Verificación (Guía Backend)

Referencia directa de lo que el frontend consume en `complianceApi.ts`, `metricsApi.ts` y `referralsApi.ts` para alinear controladores y servicios en **.NET 10**.

---

## 1. Endpoints Esperados por Módulo

### 1.1 Auth (`authApi.ts`)
- `POST /auth/login` · `POST /auth/logout` · `GET /auth/me` (cookie `HttpOnly`, retorna `{ username, name, role, email }`).

### 1.2 Compliance (`complianceApi.ts`)

| Método | Ruta | Query / Body | Respuesta |
| :--- | :--- | :--- | :--- |
| `GET` | `/compliance/{docenteClave}/{periodoId}` | `page, limit, entregaNumero?, month?, formatKey?, status?` | `PaginatedResponse<DeliverableTask>` |
| `GET` | `/compliance/summary` | `periodoId, entregaNumero?, month?, formatKey?, status?, search?, page, limit` | `PaginatedResponse<DocenteComplianceSummary>` |
| `GET` | `/compliance/formats/overview` | `periodoId, entregaNumero?` | `FormatComplianceOverview[]` |
| `GET` | `/compliance/formats/{formatKey}/tutors` | `periodoId, entregaNumero?` | `FormatTutorEntry[]` |
| `GET` | `/compliance/schedule/{periodoId}` | — | `DocumentDueDayConfig[]` (mes fijo + `assignedDueDay` por documento en informes `1..5`) |
| `PUT` | `/compliance/schedule/{periodoId}` | `{ items: [{ entregaNumero, itemKey, assignedDueDay }] }` *(solo rol `Admin`)* | `DocumentDueDayConfig[]` o `403 FORBIDDEN` / `422 VALIDATION_ERROR` |
| `GET` | `/compliance/tasks/{deliverableId}` | `tabKey?` | `DeliverableTask` (incluye `prefilledData`, `formPayload`, `assignedDueDay`, `dueDateIso` y `deliveryContext`) |
| `PUT` | `/compliance/tasks/{deliverableId}/form` | `{ tabKey?, formPayload, deliveryContext?, submit }` | `DeliverableTask` actualizado o `409 DELIVERY_LOCKED` |
| `POST` | `/compliance/tasks/{deliverableId}/form` | `multipart/form-data` (`formPayload` JSON, `tabKey?`, `deliveryContext?`, `submit`, `photoEvidenceFiles[]`) | `DeliverableTask` actualizado o `409 DELIVERY_LOCKED` |
| `GET` | `/compliance/tasks/{deliverableId}/preview` | `tabKey?, format=pdf\|xlsx` | `TemplatePreviewResult` |
| `GET` | `/compliance/tasks/{deliverableId}/export` | `tabKey?` (`responseType: 'blob'`) | Binario `.docx` / `.xlsx` |

#### Contrato actualizado de `DeliverableTask` y `deliveryContext`

```json
{
  "id": "D0001-E2-Anexo15-20262",
  "docenteClave": "D0001",
  "periodoId": 20262,
  "entregaNumero": 2,
  "itemKey": "Anexo15",
  "orderInDelivery": 2,
  "formatKey": "Anexo15",
  "title": "Anexo 15 — Desempeño Académico",
  "opcional": true,
  "optionalNote": "Opcional: solo se proporciona a estudiantes cuando no conocen sus evaluaciones; su omisión no bloquea el cumplimiento de la entrega ni el avance al siguiente bimestre.",
  "hasTabs": false,
  "defaultTabKey": null,
  "reportingMonth": 10,
  "reportLabel": "Segundo reporte",
  "bimesterLabel": "Septiembre – Octubre",
  "elaborationWindowLabel": "Elaboración y entrega: Septiembre – Octubre 2026",
  "deliveryContext": {
    "entregaNumero": 2,
    "deliveryLabel": "Segunda entrega",
    "reportLabel": "Segundo informe",
    "bimesterLabel": "Octubre 2026",
    "elaborationWindowLabel": "Mes fijo de entrega: Octubre 2026 (día asignado por coordinación, 1–31)",
    "periodoId": 20262,
    "periodLabel": "Agosto - Diciembre 2026",
    "fixedMonth": 10,
    "fixedMonthLabel": "Octubre",
    "dueYear": 2026,
    "maxDay": 31,
    "assignedDueDay": 24,
    "dueDateIso": "2026-10-24",
    "dueDateLabel": "24 de Octubre de 2026",
    "coordinatorOnly": false,
    "opcional": true,
    "optionalNote": "Opcional: solo se proporciona a estudiantes cuando no conocen sus evaluaciones; su omisión no bloquea el cumplimiento de la entrega ni el avance al siguiente informe."
  },
  "status": "Pending",
  "delayDays": 0
}
```

**Reglas de negocio backend obligatorias:**
1. **`entregaNumero: 1 | 2 | 3 | 4`**: validar secuencia en servidor; si existe algún formato con `opcional = false` en estado `Pending` dentro de la entrega `N-1`, rechazar `PUT`/`POST /compliance/tasks/{id}/form` con **`409 Conflict`** y `{ code: "DELIVERY_LOCKED", message: "..." }`.
2. **`opcional: true` (Anexo 15)**: nunca bloquea el avance a la entrega `N+1` ni se cuenta en el denominador del umbral del 90% (`GET /metrics/readiness`).
3. **Libros multi-pestaña (`hasTabs: true`)**: guardan cada hoja en `formPayload.tabs[tabKey]` incluyendo `sheetKey`, `excelSheetName`, `header`, `deliveryContext` y `signature`.
4. **`periodoId`**: formato `YYYYT` (`1` = Enero–Junio, `2` = Julio–Diciembre; ej. `20261`, `20262`, `20271`).

---

### 1.3 Metrics (`metricsApi.ts`)

| Método | Ruta | Query / Body | Respuesta |
| :--- | :--- | :--- | :--- |
| `GET` | `/metrics/readiness` | `periodoId` | `FinalReportReadiness` (calculado sobre obligatorios; umbral `90%`) |
| `GET` | `/metrics/analytics/reports` | `periodoId, entregaNumero?, month?` | `ReportsMetricsAnalytics` (alimenta las 3 gráficas SVG desde los 4 informes) |
| `GET` | `/metrics/failures` | `periodoId, entregaNumero?, month?, riskLevel?, search?, page, limit` | `PaginatedResponse<FailureReportItem>` |
| `POST` | `/metrics/failures` | `CreateFailureReportRequest` *(acepta `entregaNumero?`)* | `FailureReportItem` |
| `GET` | `/metrics/unit-failure-tracking` | `periodoId` | `UnitFailureTrackingPayload` |
| `PUT` | `/metrics/unit-failure-tracking` | `UnitFailureTrackingPayload` | `UnitFailureTrackingPayload` |
| `GET` | `/metrics/workbooks/{formatKey}` | `periodoId, tabKey?` | `CoordinatorWorkbook` |
| `PUT` | `/metrics/workbooks/{workbookId}/tabs` | `{ tabKey, tabPayload, rowVersion, markCompleted? }` | `CoordinatorWorkbook` |
| `POST` | `/metrics/final-report/finalize` | `{ periodoId }` | `CoordinatorWorkbook` o `409 THRESHOLD_NOT_MET` |
| `GET` | `/metrics/workbooks/{workbookId}/preview` | `tabKey?, format=pdf\|xlsx` | `WorkbookPreviewResult` |
| `GET` | `/metrics/workbooks/{workbookId}/export` | `tabKey?` (`responseType: 'blob'`) | Binario `.xlsx` |

#### Contrato de respuesta `GET /metrics/analytics/reports`

```json
{
  "periodoId": 20262,
  "periodLabel": "Julio - Diciembre 2026",
  "entregaNumero": 2,
  "month": null,
  "contributingReportsCount": 4,
  "averageFailurePercentage": 26.6,
  "averageReferralPercentage": 19.3,
  "totalReferrals": 113,
  "monthlySeries": [
    {
      "month": 9,
      "monthLabel": "Septiembre",
      "shortLabel": "Sep",
      "entregaNumero": 2,
      "reportLabel": "Segundo reporte",
      "failurePercentage": 31.2,
      "referralPercentage": 22.8,
      "totalStudents": 120,
      "failedStudents": 37,
      "referredStudents": 27,
      "sourcesCount": 3
    }
  ],
  "referralAreas": [
    { "areaCode": "AA", "areaLabel": "Asesoría Académica", "count": 28, "percentage": 24.8 },
    { "areaCode": "SP", "areaLabel": "Servicios Psicológicos", "count": 24, "percentage": 21.2 },
    { "areaCode": "APAA", "areaLabel": "Apoyo Académico / Tutorías", "count": 19, "percentage": 16.8 },
    { "areaCode": "AS", "areaLabel": "Asistencia / Trabajo Social", "count": 14, "percentage": 12.4 },
    { "areaCode": "SS", "areaLabel": "Servicio de Salud / Enfermería", "count": 9, "percentage": 8.0 },
    { "areaCode": "BM", "areaLabel": "Beca Manutención", "count": 7, "percentage": 6.2 },
    { "areaCode": "BT", "areaLabel": "Beca Transporte", "count": 5, "percentage": 4.4 },
    { "areaCode": "BA", "areaLabel": "Beca Alimenticia", "count": 4, "percentage": 3.5 },
    { "areaCode": "AD", "areaLabel": "Actividades Deportivas", "count": 3, "percentage": 2.7 }
  ]
}
```

### 1.4 Referrals (`referralsApi.ts`)
- `GET /students/{matricula}` · `GET /teachers?q=...` · `GET /referrals` · `POST /referrals` · `PUT /referrals/{id}` · `PATCH /referrals/{id}/status` · `DELETE /referrals/{id}`.

---

## 2. Seguridad, Aislamiento por Rol (`RBAC`), Concurrencia (`rowVersion`) y Errores HTTP

### 2.1 Reglas de Aislamiento y Control de Acceso (Frontend + Obligatorio en Backend .NET 10)

1. **Identidad derivada únicamente del JWT (`HttpOnly`):** el backend **nunca** debe confiar en `tutorClave`, `docenteClave` ni parámetros de query enviados por el cliente cuando `role !== 'Admin'`. Debe derivar `tutorId`/`docenteClave` desde los claims del token JWT en servidor (`CurrentUserService`) y filtrar todos los `IQueryable` de `/compliance/*`, `/metrics/*` y `/referrals/*`.
2. **Aislamiento de Métricas para Tutores (`User`):**
   - `GET /metrics/analytics/reports`, `GET /metrics/failures`, `GET /metrics/unit-failure-tracking` y `GET /metrics/readiness` deben responder exclusivamente con registros del grupo tutorado del usuario autenticado (su carrera y semestre asignado).
   - Endpoints exclusivos de Coordinación (`GET/PUT /metrics/workbooks/*`, `POST /metrics/final-report/finalize`, `GET /compliance/summary`, `GET /compliance/formats/*`, `PUT /compliance/schedule/{periodoId}` y el 5.º informe) deben protegerse con `[Authorize(Roles = "Admin")]` y devolver `403 Forbidden` a cualquier rol no administrador.
3. **Propiedad de tareas y candado secuencial en servidor:** validar en `GET/PUT/POST /compliance/tasks/{id}/*` que la tarea pertenezca al tutor autenticado (`403 Forbidden` si es de otro tutor o `entregaNumero === 5`) y que todos los formatos obligatorios de `entregaNumero - 1` estén enviados (`409 DELIVERY_LOCKED`), impidiendo saltos por manipulación de URL o estado local.
4. **Prevención de XSS e inyección de fórmulas en `.xlsx`:** el frontend no utiliza `v-html` con entradas de usuario y neutraliza fórmulas en `templateFiller.ts` (`neutralizeSpreadsheetFormula`: antepone `'` a textos que inicien con `=`, `+`, `-`, `@`, `\t`, `\r`). El motor de exportación backend debe aplicar la misma neutralización al escribir celdas de texto en `.xlsx`.
5. **Sesión y sanitización de errores:** ante `401 Unauthorized`, `http.ts` limpia marcador de sesión (`clearSessionMarker`) y caché en memoria (`clearAuthSession`) y redirige a `/login`. `normalizeApiError` sanitiza respuestas del servidor para no exponer trazas, SQL ni tokens en UI.

### 2.2 Tabla de Códigos HTTP y `rowVersion`

| Código | `code` | Comportamiento frontend (sin fallback mock) |
| :---: | :--- | :--- |
| `401` | `UNAUTHORIZED` | Limpia sesión (`clearAuthSession` + `clearSessionMarker`) y redirige a `/login` |
| `403` | `FORBIDDEN` | Bloquea acceso a recursos de otro tutor o exclusivos de Coordinación |
| `409` | `DELIVERY_LOCKED` | Bloquea guardado/envío si la entrega anterior tiene obligatorios pendientes |
| `409` | `CONFLICT` / `THRESHOLD_NOT_MET` | Muestra alerta de conflicto de `rowVersion`, duplicado o umbral `< 90%` |
| `413` | `PAYLOAD_TOO_LARGE` | Exceso de tamaño (firmas `2 MB`, fotos `5 MB`) |
| `415` | `UNSUPPORTED_MEDIA_TYPE` | Extensión o MIME no permitido |
| `422` | `VALIDATION_ERROR` | Mensaje de validación y `fieldErrors[]` |
| `5xx` | `SERVER_ERROR` | Mensaje genérico seguro sin exponer detalles internos del servidor |

> **Fallback local y modo de datos de prueba (`realisticSeed.ts`):** cuando el endpoint backend aún no existe (`404`/`502`/`503`/`504` o red caída) y `isDemoSeedEnabled() === true`, los servicios cargan el seed realista desde [`frontend/src/shared/mocks/realisticSeed.ts`](../../frontend/src/shared/mocks/realisticSeed.ts) y persisten cambios locales en `localStorage` (`tecnm_compliance_tasks_v4`, `tecnm_metrics_*`, `tecnm_referrals_mock_v5`, `tecnm_academic_period_overrides_v1`).
>
> ### Cómo desactivar y purgar datos de prueba en Producción
> 1. **En compilación / CI:** definir `VITE_ENABLE_DEMO_SEED=false` antes de ejecutar `vite build` (bloquea toda generación de seed local).
> 2. **En runtime / DevTools:** ejecutar `window.__TECNM_DEMO__.resetDemoSeed({ disableAfterReset: true })` (elimina todas las llaves `DEMO_SEED_STORAGE_KEYS` de `localStorage` y marca `tecnm_demo_seed_disabled = 'true'`).
> 3. **Reinicio rápido en QA:** botón **Reiniciar datos de prueba** visible para `Admin` en `ComplianceView` y `MetricsView` cuando el modo demo está activo.
>
> ### Esquema del Seed Realista
> - **Coordinadores (`DEMO_COORDINATORS`):** 3 (`C0001` Matutino, `C0002` Nocturno, `C0003` General) con `globalVisibility: true`.
> - **Carreras (`CAREER_CATALOG`):** 6 activas con retícula completa `1..9` (`IND`, `MEC`, `ELE`, `IGE`, `IER`, `INF`) + 2 preparadas (`MCT` Mecatrónica, `MII` Maestría en Ingeniería Industrial).
> - **Tutores (`getSeedTutorsForPeriod`):** 20 (`D0001`–`D0020`), asignación 1:1 a una sola carrera y un solo semestre habilitado (`1,3,5,7,9` en Ago–Dic; `2,4,6,8` en Feb–Jun).
> - **Alumnos (`getSeedDatasetForPeriod`):** 40 en 1.er semestre por carrera, reducción progresiva de 1–5 por semestre, 5–10 en semestres finales, bajas tipificadas (`baja_temporal`, `baja_definitiva`, `cambio_carrera`, `desercion_academica`) y ~10 recursadores por carrera con `semestreBase` preservado y `retakingSubjects[]` en materias previas.

---

## 3. Claves Exactas de Hojas Excel para Exportación

| Formato | `tabKey` | Nombre exacto de hoja en `.xlsx` |
| :--- | :--- | :--- |
| `DiagnosticoInicial` | `informe_del_diagnostico` | `'informe del diagnóstico'` |
| `SeguimientoMensual` | `anexo_14_trayectoria_academica` | `'ANEXO 14 Trayectoria Academica'` |
| `SeguimientoMensual` | `anexo_15_desempeno_acad` | `'ANEXO 15 desempeño acad '` *(espacio al final)* |
| `SeguimientoMensual` | `seguimiento_ind_reprob` | `'SEGUIMIENTO IND. REPROB.'` |
| `SeguimientoMensual` | `anexo_19a_mensual_tutor` | `'Anexo 19A Mensual del tutor'` |
| `SeguimientoMensual` | `seguimiento_individual` | `'SEGUIMIENTO INDIVIDUAL'` |
| `SeguimientoMensual` | `lista_asistencia` | `'LISTA DE ASISTENCIA'` |
| `SeguimientoFinal` | `caracteristicas_gpo` | `'CARACTERISTICAS DEL GPO.'` |
| `SeguimientoFinal` | `resultados_indice_reprob` | `'RESULTADOS DE INDICE DE REPROB.'` |
| `SeguimientoFinal` | `anexo_19_reporte_semestral` | `'Anexo 19 Reporte Semestral'` |
| `SeguimientoFinal` | `informe_final_tutores` | `'informe final de tutores'` |
| `ReporteSemestralCoordinador` | `hoja1` | `'Hoja1'` |
| `ReporteSemestralCoordinador` | `hoja2` | `'Hoja2'` |
| `MatrizControlCoordinacion` | `actividades` | `'actividades '` *(espacio al final)* |
| `MatrizControlCoordinacion` | `asesores` | `'asesores'` |
| `MatrizControlCoordinacion` | `primero_y_tercero` | `'1°Y 3°'` |
| `MatrizControlCoordinacion` | `quinto_y_septimo` | `'5° Y 7°'` |
