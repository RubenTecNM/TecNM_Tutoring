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

## Parametrización Semestral de Periodos, Ventanas y Semestres Habilitados

Resuelta en [`frontend/src/shared/utils/academicPeriod.ts`](../../frontend/src/shared/utils/academicPeriod.ts) (sin año fijo en código, con soporte `configureAcademicPeriodOverrides`):

| Periodo escolar (alumno) | Ventana laboral | Mes preparación | Semestres habilitados | Deshabilitados | Calendario fijo de 5 informes (día asignado por Coordinación) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Febrero – Junio** (`<año>1`) | **Enero – Junio** | Enero | **Pares:** `2, 4, 6, 8` | `1, 3, 5, 7, 9` | 1° **Feb** · 2° **Mar** · 3° **Abr** · 4° **May** *(Final tutor)* · 5° **Jun** *(Solo coordinación)* |
| **Agosto – Diciembre** (`<año>2`) | **Julio – Diciembre** | Julio | **Impares:** `1, 3, 5, 7, 9` | `2, 4, 6, 8` | 1° **Sep** · 2° **Oct** · 3° **Nov** · 4° **Dic** *(Final tutor)* · 5° **Ene año+1** *(Solo coordinación)* |

---

## Modo de Datos de Prueba Realistas (`realisticSeed.ts`)

Aislado en [`frontend/src/shared/mocks/realisticSeed.ts`](../../frontend/src/shared/mocks/realisticSeed.ts):
- **3 Coordinadores** con visibilidad global (`Coordinador Matutino`, `Coordinador Nocturno`, `Coordinador General`).
- **6 Carreras con retículas completas (semestres 1–9):** Ingeniería Industrial, Mecánica, Electrónica, Gestión Empresarial, Energías Renovables e Informática (+ estructura extensible preparada para `Ingeniería Mecatrónica` y `Maestría en Ingeniería Industrial`).
- **20 Tutores** con regla estricta: **1 carrera y 1 semestre habilitado por tutor**.
- **Matrícula progresiva + recursadores:** 40 alumnos en 1.er semestre por carrera, reducción gradual de 1–5 por semestre (5–10 en semestres finales, nunca 0), bajas tipificadas (`baja_temporal`, `baja_definitiva`, `cambio_carrera`, `desercion_academica`) y ~10 recursadores por carrera inscritos en materias de semestres previos conservando su `semestreBase`.
- **Desactivación / limpieza para producción:** definir `VITE_ENABLE_DEMO_SEED=false` en build/env, ejecutar `window.__TECNM_DEMO__.resetDemoSeed({ disableAfterReset: true })` en consola o usar el botón **Reiniciar datos de prueba** en Compliance/Metrics (solo `Admin`).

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
