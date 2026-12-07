# Referrals (Canalizaciones) — Spec Frontend

> **SDD (Spec-Driven Development):** Contrato de interfaz, tipos, validaciones y flujos del módulo de Canalizaciones en Frontend, alineado a [`backend/Modules/Referrals/specs/referrals_database_spec.md`](../../../../../backend/Modules/Referrals/specs/referrals_database_spec.md) y [`AGENTS.md`](../../../../../AGENTS.md).

---

## 1. Dominio y Roles

| Rol | Alcance en la Interfaz |
| :--- | :--- |
| **Tutor (`User`)** | • Registra nuevas canalizaciones con validación de matrícula (ocho dígitos o una letra y ocho dígitos) y vista previa automática del alumno (Nombre completo, Carrera, Semestre, Matrícula).<br>• Si selecciona `Detectado por: Docente`, busca y selecciona al docente mediante autocompletado por nombre.<br>• Prevención de duplicados activos (misma matrícula + misma área en el periodo).<br>• Puede editar o cancelar (soft-delete) su reporte únicamente mientras siga en `Enviado` / `Sin leer`.<br>• Visualiza indicador `Con respuesta` cuando coordinación registra notas de seguimiento. |
| **Coordinadora / Admin (`Admin`)** | • Alerta flotante sobre **Canalizaciones** en el menú lateral con conteo global de reportes nuevos (`Sent` / `Unread`).<br>• Al abrir un reporte nuevo, se marca automáticamente como `Leído` (`Read`) y actualiza el badge al instante.<br>• Tarjetas KPI interactivas para filtrar con un clic.<br>• Búsqueda ampliada por matrícula, alumno, carrera y docente tutor.<br>• Listado ordenado de fecha más reciente a más antigua: primera columna muestra **Nombre completo** y debajo **Carrera · Matrícula**.<br>• Modal de atención muestra ficha completa del alumno (Nombre, Apellidos, Carrera, Semestre, Matrícula) + gestión de estatus y notas. |

---

## 2. Reglas de Validación y Catálogos

- **Formato de matrícula TecNM:** `^[A-Z]?[0-9]{8}$` (matrícula institucional de ocho dígitos con prefijo opcional).
- **Estatus (`ReferralStatus`):** `Sent` (Enviado), `Received` (Recibido), `Read` (Leído), `Unread` (Sin leer), `Unattended` (Sin atender), `Attended` (Atendido).
- **Áreas (`SupportArea`):** `Psychology` (Psicología), `Nursing` (Enfermería), `Performance` (Desempeño), `Tutoring` (Tutorías), `SocialWork` (Trabajo Social), `Academic` (Académico), `Sports` (Actividades Deportivas), `MaintenanceScholarship` (Beca Manutención), `TransportScholarship` (Beca Transporte), `FoodScholarship` (Beca Alimenticia).

La API aplica el alcance del usuario y devuelve la ficha de BD Principal. El frontend muestra los errores reales de consulta o guardado y conserva el identificador de solicitud para reintentos.

## Catálogo de periodos escolares

El selector usa el catálogo de la base principal. Consulta el [contrato de periodos](../../../../../backend/Modules/AcademicPeriods/specs/academic_periods.spec.md).
