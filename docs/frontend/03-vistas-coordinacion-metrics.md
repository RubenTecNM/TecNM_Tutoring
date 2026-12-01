# 03 — Módulo de Métricas, Gráficas de los 4 Informes y Vistas de Coordinación

El módulo [`frontend/src/modules/metrics/`](../../frontend/src/modules/metrics/) concentra las gráficas analíticas alimentadas por los 4 informes, el seguimiento por unidad (`I–VIII`), alertas de reprobación, el umbral de cierre del 90% y los 2 libros oficiales de Coordinación.

---

## 1. Dashboard Principal (`MetricsView.vue`)

- **Ruta:** `/metrics` (`metrics-dashboard`)
- **Aislamiento estricto por rol (`Tutor` vs. `Admin`):**
  - **Tutor (`User`):** solo consulta las métricas, seguimiento por unidad (`I–VIII`), gráficas SVG y alertas de **su grupo tutorado** (`tutorClave`, carrera y semestre asignado). Se bloquea cualquier acceso al 5.º informe, libros de coordinación o métricas de otros tutores.
  - **Coordinación (`Admin` — 3 coordinadores):** visibilidad global sobre los 20 tutores y 6 carreras, umbral del 90% y acceso exclusivo a `ReporteSemestralCoordinadorView`, `MatrizControlCoordinacionView` y el 5.º informe.
- **Bloques en pantalla:**
  1. **Umbral del 90% (`ReadinessThresholdBanner.vue`):** calcula `completedDeliveries / totalExpectedDeliveries` únicamente sobre los entregables **obligatorios** (Anexo 15 opcional no penaliza el umbral). Requiere `>= 90%` (9 de 10 entregas) para habilitar el cierre oficial.
  2. **Libros Oficiales de Coordinación (solo `Admin`):** accesos directos a `ReporteSemestralCoordinadorView` y `MatrizControlCoordinacionView`.
  3. **Seguimiento de Índices de Reprobación por Unidad (`UnitFailureTrackingPanel.vue`):** tabla directa por periodo (`Materia`, `Docente`, unidades `I–VIII`, alerta `> 30%`, promedio por fila, `PROMEDIO FINAL DE REPROB.` y comentarios).
  4. **Filtros (`MetricsFiltersBar.vue`):** filtra en sincronía por **Periodo semestral** (`Febrero – Junio` / `Agosto – Diciembre`), **Informe (`1..5`, mes fijo `Feb–Jun` o `Sep–Dic` + `Ene`)**, **Mes evaluado**, **Nivel de riesgo** y búsqueda sin acentos (`NFD`).
  5. **Gráficas Analíticas de los Informes (`MetricsReportsCharts.vue`):** 3 visualizaciones SVG responsivas y accesibles.
  6. **KPIs + Tabla Paginada de Alertas:** resumen de registros, intervención `> 30%`, riesgo crítico `>= 45%` y captura manual para Tutores.

---

## 2. Gráficas Alimentadas por los 4 Informes (`MetricsReportsCharts.vue`)

Componente inline SVG sin dependencias externas adicionales, compatible con modo claro/oscuro (`var(--color-*)`), lectura interactiva al pasar cursor o enfocar por teclado (`tabindex="0"`) y filtrable por `periodoId`, `entregaNumero` y `month`:

| # | Gráfica | Tipo visual | Métricas y reglas |
| :-: | :--- | :--- | :--- |
| **1** | **Índice de reprobación mensual (%)** | Barras verticales SVG (`0–100%`) | Evolución por mes del semestre (`Ene–Jun` o `Jul–Dic`), etiqueta de reporte (`R1`–`R4`), línea punteada de umbral `30%`, color por severidad (`<30%` primario, `>=30%` alerta, `>=45%` crítico). |
| **2** | **Índices de canalizaciones por área (%)** | Barras horizontales ordenadas (%) | Distribución porcentual y conteo de casos por código institucional TecNM: `SP`, `SS`, `AA`, `APAA`, `AS`, `AD`, `BM`, `BT`, `BA`. |
| **3** | **Comparación mensual: Reprobación vs. Canalización (%)** | Barras agrupadas SVG + líneas de tendencia (`0–100%`) | Contraste mensual directo entre `% Reprobación` (relleno sólido alerta) y `% Canalización` (trama diagonal + borde primario para accesibilidad cromática), con cálculo de brecha en puntos porcentuales. |

### Fuentes integradas en `metricsApi.getReportsAnalytics`
1. **Entregas 1, 2 y 3 (Compliance):** `Anexo19AMensual` y `SeguimientoMensual` (`seguimiento_ind_reprob`, `anexo_19a_mensual_tutor`).
2. **Entrega 4 / Informe final (Compliance):** `SeguimientoFinal` (`resultados_indice_reprob`, `informe_final_tutores`, `anexo_19_reporte_semestral`).
3. **Reportes de reprobación y unidades (Metrics):** `FailureReportItem[]` y `UnitFailureTrackingPayload`.
4. **Canalizaciones y Concentrado (Referrals + Coordinación):** `Referral[]` y `ReporteSemestralCoordinador` (`hoja1`).

---

## 3. `ReporteSemestralCoordinador` (2 Pestañas + Regla 90%)

- **Vista:** [`ReporteSemestralCoordinadorView.vue`](../../frontend/src/modules/metrics/views/ReporteSemestralCoordinadorView.vue)
- **Ruta:** `/metrics/reporte-semestral/:periodoId?` (`metrics-reporte-semestral`)
- **Plantilla:** `REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx`
- **Pestañas:** `hoja1` (`'Hoja1'`) con apoyos `SP/SS/AD/BM/BT/BA/AA/APAA/AS` y tabla por programa educativo; `hoja2` (`'Hoja2'`) con seguimiento nominal por estudiante.
- **Cierre oficial:** bloqueado si `canGenerateFinalReport === false` (`< 90%`) o existen cambios sin guardar (`isTabDirty`). Al finalizar (`status === 'Finalized'`), toda la vista pasa a solo lectura.

---

## 4. `MatrizControlCoordinacion` (4 Pestañas)

- **Vista:** [`MatrizControlCoordinacionView.vue`](../../frontend/src/modules/metrics/views/MatrizControlCoordinacionView.vue)
- **Ruta:** `/metrics/matriz-control/:periodoId?` (`metrics-matriz-control`)
- **Plantilla:** `tutores a-d 2026.xlsx`
- **Pestañas:** `actividades` (`'actividades '`), `asesores` (`'asesores'`), `primero_y_tercero` (`'1°Y 3°'` — etiqueta dinámica `1º y 3º` en periodos impares Ago–Dic o `2º y 4º` en periodos pares Feb–Jun), `quinto_y_septimo` (`'5° Y 7°'` — etiqueta dinámica `5º, 7º y 9º` en impares o `6º y 8º` en pares).
- **Controles:** validación numérica entera `>= 0`, porcentajes `0–100%`, inputs sin spinners, persistencia por pestaña con `rowVersion`, `useUnsavedChangesGuard`, vista previa y exportación `.xlsx`.
