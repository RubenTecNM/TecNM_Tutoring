# Especificación Técnica — Módulo de Métricas y Cierre (`metrics`)

Contrato compartido de BD: [`docs/specs/especificaciones_de_base_de_datos.md`](../../../../../docs/specs/especificaciones_de_base_de_datos.md).
Spec de BD del módulo: [`backend/Modules/Metrics/specs/metrics_database_spec.md`](../../../../../backend/Modules/Metrics/specs/metrics_database_spec.md).
Spec de Cumplimiento: [`frontend/src/modules/compliance/specs/compliance.spec.md`](../../compliance/specs/compliance.spec.md).

---

## 1. Propósito y Alcance
Consolidar el seguimiento de coordinación, los insumos de resultados por unidad y la elaboración del **Reporte Semestral Final** dentro del módulo `metrics` (`frontend/src/modules/metrics/`) bajo Spec-Driven Development (SDD).

---

## 2. Catálogo de Formatos de Coordinación e Insumos (3 Archivos)

| `format_key` | Archivo oficial | Tipo | Mapeo `sheet_key` → nombre exacto de hoja |
| :--- | :--- | :--- | :--- |
| `ReporteSemestralCoordinador` | `REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx` | Coordinación (2 pestañas) | `hoja1` → `hoja1` · `hoja2` → `hoja2` |
| `MatrizControlCoordinacion` | `tutores a-d 2026.xlsx` | Coordinación (4 pestañas) | `actividades` → `actividades` · `asesores` → `asesores` · `primero_y_tercero` → `1º y 3º` · `quinto_y_septimo` → `5º y 7º` |
| `ResultadosUnidadFinal` | `Resultados-por-unidad FINAL.xls` | Insumo externo (BIFF8 `.xls`) | `unit_results` → hoja por defecto (contraste estadístico de reprobación) |

---

## 3. Regla del Umbral del 90% y Reporte Semestral Final
- **Condición de habilitación (9 de 10):** El cierre/elaboración oficial del **Reporte Semestral Final** (`ReporteSemestralCoordinador`) se habilita cuando los tutores cumplan al menos el **90% de entregas (9 de 10)** en el periodo activo (`vw_metrics_final_report_readiness`).
- **Bloqueo en backend:** Si `< 90%`, `POST /api/metrics/final-report/finalize` responde `409 Conflict` (`code: "THRESHOLD_NOT_MET"`). La vista previa de borrador permanece disponible.
- **Consolidación:** Integra datos maestros de PostgreSQL 19 (`snake_case`), avance de cumplimiento, evaluaciones, índices de `Resultados-por-unidad FINAL.xls` y evidencias fotográficas aplicables.
- **Preservación de plantillas `.xlsx`:** Inyección de datos por `sheet_key` respetando hojas, celdas combinadas, estilos y fórmulas existentes (nunca sobrescribir celdas con fórmula salvo mapeo explícito).

---

## 4. Contrato Técnico (Backend .NET 10 / Frontend Vue 3 + TypeScript)
- **Base de datos (`snake_case`):** Tablas `tutoring_failure_reports`, `tutoring_unit_results_imports`, `tutoring_unit_result_rows`, `tutoring_coordinator_workbooks`, `tutoring_coordinator_workbook_tabs` y vista `vw_metrics_final_report_readiness`.
- **API (.NET 10):**
  - `GET /api/metrics/readiness?periodoId=` — Evaluador de umbral 90% (9/10).
  - `GET /api/metrics/failures` y `POST /api/metrics/failures` — Consulta paginada y captura de reprobación.
  - `POST /api/metrics/imports/unit-results` — Importación de `Resultados-por-unidad FINAL.xls` (`413`/`415`/`409`).
  - `GET /api/metrics/workbooks/{formatKey}` y `PUT /api/metrics/workbooks/{id}/tabs` — Guardado independiente por pestaña (`409` concurrencia).
  - `POST /api/metrics/final-report/finalize` — Cierre oficial protegido por umbral del 90%.
  - `GET /api/metrics/workbooks/{id}/preview` y `GET /api/metrics/workbooks/{id}/export` — Vista previa en navegador (PDF/XLSX) y descarga desde plantilla.
- **Frontend (Vue 3 + TypeScript):** Vistas diferenciadas por rol (`Admin` / `User`), filtros, tarjetas KPI, pestañas con guard de cambios sin guardar, barra de progreso hacia el 90%, vista previa en navegador, exportación con lock de reentrancia y compatibilidad con `withCredentials: true`.

## Registro de reprobación conectado a PostgreSQL

Los reportes por materia y grupo se consultan y guardan con la API. Se usa el nombre de materia del catálogo institucional y se muestran los indicadores del conjunto filtrado. La pantalla presenta errores reales de la API.

## Seguimiento por unidad conectado a PostgreSQL

User captura materia, grupo y porcentajes por periodo. El docente se resuelve de la sesión. Admin consulta las filas y comentarios en solo lectura. Se conserva la diferencia entre una unidad sin evaluar y 0%. El frontend envía la versión consultada para detectar ediciones concurrentes.

## Gráficas conectadas a PostgreSQL

Métricas muestra reprobación mensual y canalizaciones por área desde `GET /api/metrics/analytics/reports`. Las gráficas distinguen la ausencia de registros de un resultado de 0%. Se actualizan al cambiar filtros o guardar un reporte. Admin consulta el conjunto institucional y User las capturas y canalizaciones propias.
La comparación mensual usa barras rojas y azules rayadas lado a lado, una escala de 0 a 100 %, líneas de tendencia y el umbral de reprobación del 30 %. Muestra los meses del calendario en orden de informe, incluido el cierre de Coordinación. Los valores que exceden la escala conservan su etiqueta. El detalle mensual muestra los dos porcentajes y la brecha en puntos porcentuales. Las gráficas preservan los meses sin datos, distinguen 0 % de una captura ausente y muestran el conteo de canalizaciones cuando falta la base de inscritos.

## Cierre semestral conectado a PostgreSQL

El avance usa los cuatro informes obligatorios de los docentes del periodo y cuenta también los obligatorios sin asignar. El reporte semestral guarda ambas hojas en la API. Solo coordinación puede cerrarlo al llegar al 90%; un periodo sin tutores identificados permanece sin habilitar. Ambos libros son exclusivos de Admin. Si User intenta entrar directamente, vuelve a Métricas. User ve su avance personal por clave docente. El umbral institucional y las acciones de cierre son exclusivos de Coordinación.

## Catálogo de periodos escolares

El selector usa el catálogo de la base principal. Consulta el [contrato de periodos](../../../../../backend/Modules/AcademicPeriods/specs/academic_periods.spec.md).

## Filtro por número de informe

- El selector muestra los cuatro informes de tutoría con sus meses y el quinto informe de Coordinación para Admin.
- La selección filtra la tabla, sus indicadores y las gráficas. El selector mensual conserva únicamente opciones compatibles con el informe seleccionado. Al cambiar de periodo o limpiar los filtros se restablecen informe y mes.
- Seguimiento por unidad y cierre semestral conservan el alcance del periodo completo.

## Matriz de Control conectada a PostgreSQL

Solo Admin abre y guarda el libro. Cada hoja guarda sus datos y su versión sin sobrescribir las otras. Al abrir la matriz, se recuperan automáticamente las hojas de la versión anterior guardadas en el navegador cuando la hoja aún no tiene captura en PostgreSQL. Un conflicto de guardado conserva los cambios en pantalla. La vista previa del archivo y la exportación oficial siguen su propio contrato.

## Documentos de Coordinación

Los dos libros y sus accesos desde Métricas abren un diálogo con Vista PDF y Vista XLSX de la pestaña seleccionada. La exportación descarga esa misma hoja desde los datos guardados. La interfaz identifica los cambios pendientes de guardar y muestra errores de generación sin sustituir el documento con JSON.

## Fuentes de la gráfica de reprobación

La gráfica y la comparación mensual incorporan conteos de las entregas de Seguimiento Mensual y Final. El detalle mensual indica qué fuentes aportaron datos. La tabla mantiene las capturas de Métricas.

## Gráfica de reprobación por unidad

El panel de seguimiento muestra una gráfica de unidades I a VIII a partir de las filas guardadas del periodo. Reutiliza el alcance de la API: todas las capturas para Admin y solo las propias para User. Se puede ver el conjunto o seleccionar una materia y grupo. Cada unidad promedia aritméticamente los porcentajes disponibles de esa selección y muestra cuántas filas aportan datos. Las unidades sin captura se muestran con raya, el 0 % cuenta y los valores superiores al 30 % se resaltan. Guardar actualiza la gráfica. El indicador mensual conserva su cálculo con conteos.

## Concentrado semestral en Métricas

Coordinación consulta las filas guardadas de la hoja 1 del Reporte Semestral, filtradas por periodo y opcionalmente por programa. El panel muestra reprobación, rezago, deserción o eficiencia terminal por programa y semestre. Las tasas se muestran tal como se guardaron, sin sumar ni promediar porcentajes. El panel suma por separado los conteos registrados en las áreas institucionales y muestra el total declarado de canalizados. El cero es una captura válida. Las celdas vacías o inválidas permanecen sin captura. Se identifica si el reporte es borrador o está cerrado. El concentrado conserva su alcance semestral y exclusivo de Admin, sin mezclar sus cifras con las gráficas mensuales.

## Paridad semestral en Matriz, fuentes de canalizaciones y alcance por grupo

- `MatrizControlCoordinacion` adapta dinámicamente los rótulos de pestañas (`2º y 4º` / `6º y 8º` en Ene–Jun par; `1º y 3º` / `5º, 7º y 9º` en Ago–Dic impar), semestres iniciales de nuevas filas y cabeceras mensuales de tabla según el calendario del periodo.
- Las gráficas de canalizaciones incorporan con prioridad jerárquica por `(docente, mes)` los casos de `Referrals`, respaldados por `Anexo19AMensual` / `SeguimientoMensual` y en último término `SeguimientoFinal`, sin duplicar casos.
- Cuando el tutor cuenta con grupo asignado en `tutoring_group_assignments`, Métricas muestra su alcance de carrera, semestre y grupo y ofrece sus grupos en la captura de reprobación.
- Se retiran componentes legados de carga `.xls` (`UnitResultsImportModal`, `CoordinatorWorkbookPanel`) y `UnitFailureTrackingPanel` protege cambios sin guardar con `useUnsavedChangesGuard`.

## Grupo de tutoría en la Matriz

Admin puede escribir el grupo en las hojas de control. La Matriz conserva las hojas anteriores sin inferir un grupo a partir del turno. Los datos de reprobación por materia o unidad se limitan a los grupos activos de cada tutor cuando el periodo cuenta con padrón.

## Vista previa de los libros oficiales

Desde Métricas, Coordinación abre la Matriz de Control o el Reporte Semestral y previsualiza la hoja seleccionada. Vista PDF muestra las celdas guardadas con diseño de documento dentro del diálogo. Vista XLSX muestra las mismas celdas con coordenadas de hoja de cálculo. Ambas vistas permiten exportar la hoja editable con nombre unificado (formato, periodo, coordinación, entrega y hoja).

## Nueve categorías en canalizaciones por área

La gráfica «Canalizaciones por área (%)» presenta el catálogo institucional de nueve categorías (`SP`, `SS`, `AA`, `APAA`, `AS`, `AD`, `BM`, `BT`, `BA`) con código corto, etiqueta en español, porcentaje y conteo.
