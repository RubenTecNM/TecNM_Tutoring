# Spec Backend — Módulo `TutorRoster` (`api/tutor-roster`)

> Fuente de verdad para importación Excel de tutores (Coordinación) y lista de alumnos por grupo (Tutor), con ventana de edición del primer mes del periodo académico.

## 1. Propósito y Reglas de Negocio

1. **Coordinación (`Admin`) — Padrón de Tutores por Periodo:**
   - Importa `Asigancion de tutores.xlsx` (encabezados fila 4–5, datos desde fila 6: `Nu`, `Correo institucional`, `Nombre del tutor`, `Carrera`, `Turno`, `Grupo`, `Semestre`).
   - Por cada fila válida:
     - Normaliza correo en minúsculas y valida formato de correo institucional.
     - Busca usuario en `users` por correo; si no existe lo crea con `role = 'User'` y `password = NULL`; si existe con `role = 'Pending'` lo promueve a `role = 'User'` (nunca degrada un `Admin`).
     - **Clave docente automática (Opción B):** conserva `users.docente_clave` si ya tiene; si no, genera una clave interna única `T0001..T9999` (≤5 caracteres) dentro de `tecnm_tutoring.users`.
     - Hace upsert en `tutoring_group_assignments` para `(periodo_id, docente_clave)`.
   - Permite alta/edición/eliminación manual de filas durante la ventana de edición.
   - **Baja/Reasignación:** al eliminar un tutor del periodo (soft delete de `tutoring_group_assignments`), si su usuario tiene `role = 'User'` y no posee otra asignación activa en ese periodo, cambia automáticamente a `role = 'Pending'`.

2. **Tutor (`User`) — Grupo y Lista de Alumnos:**
   - Consulta su asignación del periodo (precargada desde Coordinación) y puede corregir `carrera`, `semestre` (1–12), `grupo` y `turno` durante el primer mes.
   - Importa `Lista de alumnos del tutor.xlsx` (encabezado fila 3, datos desde fila 4: `No.`, `Matricula`, `Nombre del Alumno`, `Turno`, `Carrera`, `Semestre`, `Grupo`, `Sexo(H/M)`).
   - Al importar, reemplaza idempotente (soft delete previo + inserción) la lista activa en `tutoring_group_students` vinculada a su `tutoring_group_assignments.id`.
   - Permite alta, edición y eliminación manual de alumnos durante el primer mes.
   - Al importar o editar un alumno, además se ejecuta un **upsert idempotente en el padrón maestro `tutoring_students`** (PK `matricula`, FK `tutoring_careers`), preservando historial y campos existentes al cambiar de semestre o tutor entre periodos.
   - **Prellenado de formatos:** `TutorGroupAssignmentService.ApplyPrefillAsync` carga los alumnos activos de `tutoring_group_students` para `GroupStudents` (`ListNumber`, `ControlNumber`, `FullName`) y rellena `total_alumnos`, `hombres` y `mujeres` en `PrefilledData`.

3. **Ventana de Edición (Primer Mes del Periodo):**
   - Calculada a partir de `AcademicPeriodService.GetReportMonths(periodoId, label)[0]`:
     - `windowStart = firstMonth` (`YYYY-MM-01`)
     - `windowEnd = firstMonth.AddMonths(1).AddDays(-1)` (último día del primer mes).
   - `isEditable = today <= windowEnd`.
   - Pasado `windowEnd`, toda operación mutativa (importar, agregar, editar, eliminar) devuelve `403 Forbidden` en `es-MX`.

## 2. Endpoints (`api/tutor-roster`)

| Método y ruta | Rol | Propósito |
| :--- | :--- | :--- |
| `GET /api/tutor-roster/tutors?periodoId=` | `Admin` | Lista tutores del periodo + estado de ventana de edición + catálogo de carreras. |
| `POST /api/tutor-roster/tutors/import?periodoId=` | `Admin` | Importa `.xlsx` (`multipart/form-data`, campo `file`). |
| `PUT /api/tutor-roster/tutors` | `Admin` | Crea o actualiza un tutor manualmente (promueve `Pending` → `User`). |
| `POST /api/tutor-roster/tutors/{assignmentId}/release-group` | `Admin` | Libera/desasigna el grupo del periodo sin eliminar la cuenta ni revocar el rol del tutor. |
| `DELETE /api/tutor-roster/tutors/{assignmentId}` | `Admin` | Soft delete de asignación; si es `User` sin otra asignación en el periodo, pasa a `Pending`. |
| `POST /api/tutor-roster/pending/{userId}/authorize?periodoId=` | `Admin` | Promueve cuenta `Pending` → `User` y asigna clave `T0001..T9999`. |
| `POST /api/tutor-roster/pending/{userId}/reject` | `Admin` | Rechaza solicitud `Pending` guardando motivo y auditoría en `tutoring_pending_user_rejections`. |
| `POST /api/tutor-roster/periods/{periodId}/reset` | `Admin` | Reinicio de fin de periodo (evaluando cierre de coordinador y entregas completas). |
| `GET /api/tutor-roster/templates/tutors` | `Admin` | Descarga plantilla oficial `Asigancion de tutores.xlsx`. |
| `GET / PUT / DELETE /api/tutor-roster/signature` | `Admin,User` | Consulta, carga (PNG/JPEG/WEBP ≤ 2 MB) o elimina la firma digital almacenada en `users.signature_image` (`DigitalSignatureCard.vue`). |
| `GET /api/tutor-roster/students?periodoId=` | `User` | Devuelve asignación (solo lectura en UI), ventana de edición, lista de alumnos (3 columnas de nombre + `isRepeatingSemester`), hasta 10 asignaturas y fuentes de copia. |
| `PUT /api/tutor-roster/students/group` | `User` | Actualiza `careerName`, `semester`, `group`, `shift` del grupo del tutor. |
| `POST /api/tutor-roster/students/import?periodoId=` | `User` | Importa `.xlsx` de alumnos (`multipart/form-data`, campo `file`). |
| `PUT /api/tutor-roster/students` | `User` | Agrega o edita un alumno individual (matrícula normalizada sin espacios, 3 columnas de nombre, sexo y recursamiento), ordena A–Z y hace upsert en `tutoring_students`. |
| `DELETE /api/tutor-roster/students/{studentId}` | `User` | Soft delete de un alumno del grupo del tutor (conserva registro maestro en `tutoring_students`). |
| `PUT /api/tutor-roster/subjects` | `User` | Agrega o edita una asignatura del grupo (máx. 10, clave única activa, nombre y docente). |
| `POST /api/tutor-roster/subjects/copy` | `User` | Copia rápida de asignaturas desde periodos/grupos previos respetando el límite de 10. |
| `DELETE /api/tutor-roster/subjects/{subjectId}` | `User` | Soft delete de una asignatura del grupo. |
| `GET /api/tutor-roster/templates/students` | `User` | Descarga plantilla oficial `Lista de alumnos del tutor.xlsx`. |

## 3. Persistencia

- `tutoring_group_students` (Migraciones `23` y `28`: `first_names`, `paternal_last_name`, `maternal_last_name`, `full_name` canónico, `is_repeating_semester`), `tutoring_students` (Migración `25`), `tutoring_pending_user_rejections` (Migración `27`), `tutoring_group_subjects` (Migración `29`) y `users.signature_*` (Migración `30`). Todas con auditoría y triggers `BEFORE UPDATE` + `AFTER I/U/D`.
