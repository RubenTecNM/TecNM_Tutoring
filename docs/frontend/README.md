# Documentación Técnica Frontend — TecNM Campus Monclova (Tutorías)

> **Estado:** Implementado y compilando limpio (`vue-tsc --noEmit && vite build` → `0` errores).
> **Rama activa:** `Cano-FrontEnd` · **Stack:** Vue 3 · TypeScript · Vite 7 · Vue Router · Axios · JSZip.

Guía técnica para frontend, backend (.NET 10) y revisión de entregables del Sistema de Gestión de Tutorías.

---

## Índice

| Documento | Contenido | Audiencia principal |
| :--- | :--- | :--- |
| [01-arquitectura-y-navegacion.md](./01-arquitectura-y-navegacion.md) | Estructura modular, resolver parametrizado de periodos/reportes (`Enero – Junio` / `Julio – Diciembre`), mapa de rutas y patrones UI | Todo el equipo |
| [02-vistas-tutores-compliance.md](./02-vistas-tutores-compliance.md) | 4 entregas bimestrales secuenciales, candado de avance, Anexo 15 opcional, 7 vistas dedicadas y propagación de `deliveryContext` | Frontend / Backend / QA |
| [03-vistas-coordinacion-metrics.md](./03-vistas-coordinacion-metrics.md) | 3 gráficas SVG alimentadas por los 4 informes, seguimiento por unidad (I–VIII), vistas dedicadas de Coordinación y umbral 90% | Frontend / Backend / Coordinación |
| [04-contratos-api-y-backend.md](./04-contratos-api-y-backend.md) | Endpoints HTTP, payloads JSON con `entregaNumero: 1 \| 2 \| 3 \| 4`, `opcional: true`, `deliveryContext`, `GET /metrics/analytics/reports` y errores `409/413/415/422` | **Equipo Backend (.NET 10)** |

---

## Resumen de Módulos Implementados

| Módulo | Ruta base | Vistas / Componentes clave | Estado |
| :--- | :--- | :--- | :--- |
| `auth` | `/login` · `/session` | `LoginView`, `SessionView` (cookie `HttpOnly` + barra de periodo/reporte activo en `MainLayout`) | Activo |
| `compliance` | `/compliance` | `ComplianceView` (4 entregas bimestrales + candado secuencial + Anexo 15 opcional) + `DeliveryContextBanner` + **7 vistas dedicadas** + `templateFiller.ts` | Activo |
| `metrics` | `/metrics` | `MetricsView` + `MetricsReportsCharts` (3 gráficas SVG de los 4 informes) + `UnitFailureTrackingPanel` + **2 vistas de Coordinación** | Activo |
| `referrals` | `/referrals` | `ReferralsView` + `CreateReferralModal` + badge global en `MainLayout` | Activo |

---

## Parametrización Semestral de Periodos y Reportes

Resuelta en [`frontend/src/shared/utils/academicPeriod.ts`](../../frontend/src/shared/utils/academicPeriod.ts) por año y semestre (sin año fijo en código, con soporte de sobreescritura vía `configureAcademicPeriodOverrides`):

| Semestre | Código ID | 1er reporte (E1) | 2do reporte (E2) | 3er reporte (E3) | 4to reporte / Final (E4) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Primer periodo (Enero – Junio)** | `<año>1` | Enero – Febrero | Marzo – Abril | Mayo – Junio *(elaboración de informe final en Junio)* | Junio (cierre de periodo) |
| **Segundo periodo (Julio – Diciembre)** | `<año>2` | Julio – Agosto | Septiembre – Octubre | Noviembre – Diciembre *(elaboración de informe final en Diciembre)* | Diciembre (cierre de periodo) |

---

## Plantillas Oficiales Cubiertas (`docs/formats/templates/` y `frontend/public/templates/`)

| Plantilla oficial | Clave sistema | Vista dedicada | Entregas |
| :--- | :--- | :--- | :--- |
| `FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx` | `PlanTrabajo` | `PlanTrabajoView.vue` | E1 |
| `DIAGNOSTICO-INICIAL TUTORIAS - FJ-26.xlsx` | `DiagnosticoInicial` | `DiagnosticoInicialView.vue` | E1 |
| `Anexo 14.docx` | `Anexo14` | `Anexo14View.vue` | E1, E2, E3 |
| `Anexo 15.docx` | `Anexo15` *(opcional)* | `Anexo15View.vue` | E1, E2, E3 |
| `Anexo 19-A.docx` | `Anexo19AMensual` | `Anexo19AView.vue` | E1, E2, E3 |
| `Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx` | `SeguimientoMensual` | `SeguimientoMensualView.vue` | E1 (Asistencia), E2–E3 (Reprobación y Asistencia) |
| `Anexos Seguimiento de Tutorías-FINAL- FJ-26.xlsx` | `SeguimientoFinal` | `SeguimientoFinalView.vue` | E4 (4 hojas ordenadas + fotos) |
| `REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx` | `ReporteSemestralCoordinador` | `ReporteSemestralCoordinadorView.vue` | Cierre 90% |
| `tutores a-d 2026.xlsx` | `MatrizControlCoordinacion` | `MatrizControlCoordinacionView.vue` | Control semestral |

---

## Usuarios Demo Activos (Dev / Docker)

Definidos en [`docs/database/01_users.sql`](../database/01_users.sql) (contraseña local: `TecNM-Demo-2026!`):

| Usuario | Rol JWT | Clave docente mapeada | Vistas principales |
| :--- | :--- | :--- | :--- |
| `admin` | `Admin` | — | Supervisión Compliance (por formato y docente), Referrals, Métricas + 3 gráficas, Reporte Semestral y Matriz de Control |
| `usuario` | `User` | `D0001` | 4 entregas bimestrales secuenciales, Canalizaciones propias, Métricas/Reprobación |
| `usuario2` | `User` | `D0002` | Aislamiento estricto por tutor (`D0002`) |
