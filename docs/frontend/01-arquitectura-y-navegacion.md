# 01 — Arquitectura General, Parametrización de Periodos y Navegación

## 1. Estructura de Módulos (`frontend/src/`)

```text
frontend/src/
├── app/
│   ├── layouts/MainLayout.vue              ← Sidebar, tema, tarjeta usuario/rol, periodo y reporte activo
│   └── router/index.ts                     ← Guard auth + roles + rutas hijas por módulo
├── shared/
│   ├── api/http.ts                         ← Axios con cookies HttpOnly, timeout 15s y X-Requested-With
│   ├── api/apiErrors.ts                    ← Normalizador único (409, 413, 415, 422)
│   ├── api/apiFallback.ts                  ← Fallback local solo en 404/502/503/504 o error de red
│   ├── utils/academicPeriod.ts             ← Resolver parametrizado de periodos semestrales y 4 reportes
│   ├── composables/useUnsavedChangesGuard.ts
│   └── components/                         ← UiBasePage, UiCard, UiTable, UiField, UiButton, UiDialog, UiBadge, UiAlert
└── modules/
    ├── auth/
    ├── compliance/                         ← 4 entregas bimestrales (deliverySchedule.ts) + 7 vistas + templateFiller.ts
    ├── metrics/                            ← 3 gráficas SVG (MetricsReportsCharts.vue) + panel unidades + 2 vistas Admin
    └── referrals/                          ← Gestión canalizaciones Tutor / Admin
```

---

## 2. Resolver Parametrizado de Periodos y Reportes (`academicPeriod.ts`)

No existe ningún año fijo en lógica ni en fechas por defecto de formularios. Todo se deriva del par `(year, term)` o de `periodoId = year * 10 + term`:

- **Primer periodo (`term = 1`, meses `1..6`):** `Enero - Junio <año>` (`id = <año>1`, ej. `20261`, `20271`)
  - **Entrega 1 (Primer reporte):** Enero – Febrero (`months: [1, 2]`)
  - **Entrega 2 (Segundo reporte):** Marzo – Abril (`months: [3, 4]`)
  - **Entrega 3 (Tercer reporte):** Mayo – Junio (`months: [5, 6]`, nota de elaboración de informe final en Junio)
  - **Entrega 4 (Cuarto reporte / Informe final):** Junio (`months: [6]`)
- **Segundo periodo (`term = 2`, meses `7..12`):** `Julio - Diciembre <año>` (`id = <año>2`, ej. `20262`, `20272`)
  - **Entrega 1 (Primer reporte):** Julio – Agosto (`months: [7, 8]`)
  - **Entrega 2 (Segundo reporte):** Septiembre – Octubre (`months: [9, 10]`)
  - **Entrega 3 (Tercer reporte):** Noviembre – Diciembre (`months: [11, 12]`, nota de elaboración de informe final en Diciembre)
  - **Entrega 4 (Cuarto reporte / Informe final):** Diciembre (`months: [12]`)

### Sobreescritura de fechas y etiquetas por configuración

`configureAcademicPeriodOverrides(overrides, persist?)` permite ajustar fechas de inicio/cierre, etiquetas de periodo o ventanas de cualquiera de las 4 entregas (`reports[1..4]`) desde datos de configuración/API sin recompilar:

```ts
configureAcademicPeriodOverrides({
  20262: {
    reports: {
      1: { elaborationWindowLabel: 'Elaboración y entrega: 15 Jul – 31 Ago 2026' },
    },
  },
})
```

### Funciones clave exportadas
- `buildAcademicPeriod(year, term, override?)`
- `resolveAcademicPeriodById(periodoId, now?, override?)` *(compatible con IDs legados `1` y `2`)*
- `resolveAcademicPeriodReports(periodoId, override?)`
- `getReportWindowForEntrega(periodoId, entregaNumero, override?)`
- `getEntregaOptionsForPeriodo(periodoId)` · `getMonthOptionsForPeriodo(periodoId, entregaNumero?)`
- `useAcademicPeriod()` *(vigila cambios de fecha/semestre y expone `currentPeriod`, `currentReport`, `nextPeriod`, `currentStatus`)*

---

## 3. Mapa Completo de Rutas SPA

Todas las rutas bajo `/` pasan por `MainLayout.vue` y requieren sesión activa (`meta.requiresAuth: true`).

| Ruta | Nombre | Vista (lazy-loaded) | Query opcional | Rol |
| :--- | :--- | :--- | :--- | :--- |
| `/login` | `login` | `LoginView.vue` | — | Público |
| `/session` | `session` | `SessionView.vue` | — | Autenticado |
| `/compliance` | `compliance-dashboard` | `ComplianceView.vue` | — | Tutor / Admin |
| `/compliance/plan-trabajo/:deliverableId` | `compliance-plan-trabajo` | `PlanTrabajoView.vue` | `entrega` | Tutor / Admin (lectura) |
| `/compliance/diagnostico-inicial/:deliverableId` | `compliance-diagnostico-inicial` | `DiagnosticoInicialView.vue` | `entrega` | Tutor / Admin (lectura) |
| `/compliance/anexo-14/:deliverableId` | `compliance-anexo-14` | `Anexo14View.vue` | `entrega` | Tutor / Admin (lectura) |
| `/compliance/anexo-15/:deliverableId` | `compliance-anexo-15` | `Anexo15View.vue` | `entrega` | Tutor / Admin (lectura) |
| `/compliance/anexo-19a/:deliverableId` | `compliance-anexo-19a` | `Anexo19AView.vue` | `entrega` | Tutor / Admin (lectura) |
| `/compliance/seguimiento-mensual/:deliverableId` | `compliance-seguimiento-mensual` | `SeguimientoMensualView.vue` | `entrega`, `tabKey` | Tutor / Admin (lectura) |
| `/compliance/seguimiento-final/:deliverableId` | `compliance-seguimiento-final` | `SeguimientoFinalView.vue` | `entrega`, `tabKey` | Tutor / Admin (lectura) |
| `/referrals` | `referrals` | `ReferralsView.vue` | — | Tutor / Admin |
| `/metrics` | `metrics-dashboard` | `MetricsView.vue` | — | Tutor / Admin |
| `/metrics/reporte-semestral/:periodoId?` | `metrics-reporte-semestral` | `ReporteSemestralCoordinadorView.vue` | — | Admin |
| `/metrics/matriz-control/:periodoId?` | `metrics-matriz-control` | `MatrizControlCoordinacionView.vue` | — | Admin |

---

## 4. Vista Previa, Exportación Oficial y Patrones UI Globales

- **Exportación rellenada desde plantilla oficial:** cuando backend aún no responde `/export`, `templateFiller.ts` (`jszip`) inyecta los datos capturados directamente sobre el `.docx`/`.xlsx` en `frontend/public/templates/`, conservando estilos, bordes, celdas combinadas y fórmulas.
- **Nombre de archivo estandarizado (`buildOfficialDownloadFileName`):**
  `<Título del formato>_<Periodo>_<Año>_<ClaveMaestro>_Entrega<N>[_<tabKey>].<ext>`
  Ejemplo: `Anexo 14 — Trayectoria Académica_Julio-Diciembre_2026_D0001_Entrega2.docx`.
- **Resiliencia UI en tablas y formularios:**
  - Inputs numéricos con `:value` + `@input` + `toText()` (tablas siempre visibles al editar) y spinners ocultos (`appearance: textfield`).
  - Guards `useUnsavedChangesGuard` (`beforeunload` + `onBeforeRouteLeave`) y `switchTab` con confirmación.
  - Botones mutativos con guards `isSaving` / `isExporting` / `isFinalizing`.
