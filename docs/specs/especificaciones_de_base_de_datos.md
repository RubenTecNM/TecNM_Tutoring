# Especificación Técnica de Arquitectura de Base de Datos e Integración de Tutorías

## 1. Visión General de la Arquitectura Autónoma (Base de Datos Única)

El **Sistema de Tutorías del TecNM Campus Monclova** opera de forma **100% autónoma** sobre una única base de datos PostgreSQL (`tecnm_tutoring`), con sus propios catálogos internos (periodos, carreras, asignaturas), padrón de grupos/alumnos (`tutoring_group_assignments`, `tutoring_group_students`), cuentas vinculadas a `TecNM_LoginControl` (`users`) y bitácora activa de auditoría (`tutoring_audit_log`).

```
┌──────────────────────────────────────────────────────────┐
│     BASE DE DATOS AUTÓNOMA DE TUTORÍAS                   │
│     (tecnm_tutoring · 18 Tablas + 33 Triggers)           │
├──────────────────────────────────────────────────────────┤
│ - Catálogos nativos: periods, careers, subjects          │
│ - Padrón maestro: tutoring_students (PK matricula)       │
│ - Padrón por periodo: group_assignments, group_students, │
│   group_subjects (máx. 10), pending_user_rejections      │
│ - Cumplimiento: deliverables, photo_evidence, schedules  │
│ - Canalizaciones: tutoring_referrals                     │
│ - Métricas: failure_reports, unit_failure_tracking       │
│ - Coordinación: semester_reports, coordinator_matrix_tabs│
│ - Seguridad/Auditoría: users + tutoring_audit_log        │
└───────────────────────────┬──────────────────────────────┘
                            │ Streaming WAL (opcional)
                            ▼
                ┌───────────────────────┐
                │ tecnm-db-replica (RO) │
                └───────────┬───────────┘
                            ▼
    ┌───────────────────────────────────────────────┐
    │  Capa de Servicios .NET 10 (TecNMDbContext)   │
    └───────────────────────────────────────────────┘
```

### Principios Fundamentales
1. **Autonomía Total:** Todas las entidades operativas y de catálogo viven dentro de `tecnm_tutoring` (sin dependencias de bases escolares externas).
2. **Conexión Única (con Réplica Opcional):** La API REST en .NET 10 opera vía `DefaultConnection` (`TecNMDbContext`) y soporta opcionalmente `ReadReplicaConnection` para consultas de reportes.
3. **Auditoría Inmutable Estándar (10 Campos + Bitácora Activa):** Todas las tablas del dominio de tutorías implementan los 10 campos de auditoría/soft-delete, 16 triggers `BEFORE UPDATE` (`updated_at`) y 17 triggers `AFTER INSERT/UPDATE/DELETE` hacia `tutoring_audit_log`.

---

## 2. Diagrama Entidad-Relación Integrado (Mermaid ERD)

> **Versión completa y fuente de verdad vigente (11 tablas de `tecnm_tutoring` + triggers):** ver [`docs/database/DIAGRAMA_ER_TUTORIAS.md`](../database/DIAGRAMA_ER_TUTORIAS.md).

```mermaid
erDiagram
    users {
        uuid id PK
        uuid external_id UK
        varchar username UK
        varchar role
        varchar docente_clave UK
    }
    tutoring_deliverables {
        uuid id PK
        varchar docente_clave
        int periodo_id
        varchar report_type
        smallint reporting_month
        varchar status
        jsonb form_payload
    }
    tutoring_deliverable_photo_evidence {
        uuid id PK
        uuid deliverable_id FK
        varchar file_name
        varchar content_hash
    }
    tutoring_delivery_schedules {
        int periodo_id PK
        jsonb days_payload
    }
    tutoring_referrals {
        uuid id PK
        uuid request_id UK
        int periodo_id
        varchar matricula
        varchar tutor_clave
        varchar support_area
        varchar status
    }
    tutoring_failure_reports {
        uuid id PK
        int periodo_id
        varchar docente_clave
        varchar clave_materia
        varchar grupo
        decimal failure_percentage
        varchar risk_level
    }
    tutoring_unit_failure_tracking {
        uuid id PK
        int periodo_id
        varchar docente_clave
        jsonb rows_payload
    }
    tutoring_semester_reports {
        int periodo_id PK
        jsonb tabs_payload
        timestamptz finalized_at
    }
    tutoring_coordinator_matrix_tabs {
        int periodo_id PK
        varchar tab_key PK
        jsonb tab_payload
    }
    tutoring_group_assignments {
        uuid id PK
        int periodo_id
        varchar docente_clave
        smallint semestre
        varchar grupo
    }
    tutoring_audit_log {
        bigserial id PK
        varchar table_name
        varchar record_id
        varchar action
        varchar actor
        timestamptz changed_at
        jsonb old_data
        jsonb new_data
        text_array changed_fields
    }

    tutoring_deliverables ||--o{ tutoring_deliverable_photo_evidence : "FK física"
    tutoring_deliverables ||..o{ tutoring_audit_log : "Trigger AFTER"
    tutoring_referrals ||..o{ tutoring_audit_log : "Trigger AFTER"
    tutoring_failure_reports ||..o{ tutoring_audit_log : "Trigger AFTER"
    users ||..o{ tutoring_audit_log : "Trigger AFTER"
```

---

## 3. Especificación Detallada de Tablas y Módulos

### Módulo 1: Cumplimiento Docente (`Compliance`)
* **Tabla:** `tutoring_deliverables`
* **Propósito:** Registrar el estado de entrega de los 7 anexos/formatos obligatorios que los 54 docentes deben subir mensualmente.
* **Control de Tiempo:** Evalúa las cargas realizadas entre los días 5 y 10 del mes. Si la entrega se realiza después del día 10, calcula automáticamente los días de retraso (`delay_days`) e incrementa el semáforo de mora.

#### Diccionario de Columnas
| Columna | Tipo de Dato | Nulabilidad | Valor por Defecto | Descripción y Restricciones |
| :--- | :--- | :---: | :--- | :--- |
| `id` | `uuid` | `NOT NULL` | `gen_random_uuid()` | Clave Primaria Única (UUID v4). |
| `docente_clave` | `varchar(64)` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Docentes.Clave`. |
| `periodo_id` | `integer` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Periodos.PeriodoID`. |
| `file_id` | `integer` | `NULL` | `NULL` | Llave Lógica ➜ `MAIN_Files.ID`. Se llena al cargar el archivo. |
| `report_type` | `varchar(32)` | `NOT NULL` | -- | Enum: `PlanTrabajo`, `DiagnosticoInicial`, `Anexo14`, `Anexo15`, `Anexo19AMensual`, `Asistencia`, `Anexo19Final`. |
| `reporting_month` | `smallint` | `NOT NULL` | -- | Mes del reporte (Rango: `1` a `12`). |
| `status` | `varchar(16)` | `NOT NULL` | `'Pending'` | Enum: `'Pending'` (Pendiente), `'OnTime'` (En Tiempo), `'Late'` (Con Retraso). |
| `delay_days` | `integer` | `NOT NULL` | `0` | Días de mora acumulados (Día de subida - 10). |

---

### Módulo 2: Canalizaciones a Áreas de Apoyo (`Referrals`)
* **Tabla:** `tutoring_referrals`
* **Propósito:** Unificar el expediente de atenciones estudiantiles enviadas a Psicología, Trabajo Social, Enfermería o Tutorías de nivelación.
* **Aislamiento por Rol:** Permite que las áreas de apoyo consulten únicamente los casos pertenecientes a su departamento mediante filtros LINQ inyectados por el JWT del especialista.

#### Diccionario de Columnas
| Columna | Tipo de Dato | Nulabilidad | Valor por Defecto | Descripción y Restricciones |
| :--- | :--- | :---: | :--- | :--- |
| `id` | `uuid` | `NOT NULL` | `gen_random_uuid()` | Clave Primaria Única (UUID v4). |
| `periodo_id` | `integer` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Periodos.PeriodoID`. |
| `matricula` | `varchar(32)` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Alumnos.Matricula`. |
| `tutor_clave` | `varchar(64)` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Docentes.Clave`. |
| `detection_source` | `varchar(32)` | `NOT NULL` | -- | Enum: `Tutor`, `Maestro`. |
| `support_area` | `varchar(32)` | `NOT NULL` | -- | Enum: `Psychology`, `SocialWork`, `Nursing`, `Tutoring`. |
| `referral_reason` | `varchar(32)` | `NOT NULL` | -- | Enum: `Academic`, `Emotional`, `Personal`, `Discipline`. |
| `observations` | `text` | `NULL` | `NULL` | Descripción detallada de la problemática. |
| `contact_phone` | `varchar(20)` | `NULL` | `NULL` | Teléfono de contacto directo del alumno. |
| `status` | `varchar(16)` | `NOT NULL` | `'InTracking'` | Enum: `'InTracking'` (En Seguimiento), `'Resolved'` (Terminado). |

---

### Módulo 3: Métricas y Alertas de Reprobación (`Metrics`)
* **Tabla:** `tutoring_failure_reports`
* **Propósito:** Almacenar las evaluaciones mensuales por materia/grupo para calcular porcentajes de reprobación y detonar alertas preventivas en asignaturas críticas (Cálculo, Dibujo, etc.).

#### Diccionario de Columnas
| Columna | Tipo de Dato | Nulabilidad | Valor por Defecto | Descripción y Restricciones |
| :--- | :--- | :---: | :--- | :--- |
| `id` | `uuid` | `NOT NULL` | `gen_random_uuid()` | Clave Primaria Única (UUID v4). |
| `periodo_id` | `integer` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Periodos.PeriodoID`. |
| `docente_clave` | `varchar(64)` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Docentes.Clave`. |
| `clave_materia` | `varchar(32)` | `NOT NULL` | -- | Llave Lógica ➜ `MAIN_Asignaturas.ClaveMateria`. |
| `grupo` | `varchar(16)` | `NOT NULL` | -- | Identificador de grupo (ej. `1A`, `3B`). |
| `reporting_month` | `smallint` | `NOT NULL` | -- | Mes de evaluación (Rango: `1` a `12`). |
| `total_students` | `integer` | `NOT NULL` | `0` | Total de alumnos inscritos en el grupo. |
| `failed_students` | `integer` | `NOT NULL` | `0` | Total de alumnos con unidades reprobadas. |
| `failure_percentage`| `numeric(5,2)` | `NOT NULL` | `0.00` | Porcentaje de reprobación: `(failed / total) * 100`. |
| `failed_units` | `varchar(64)` | `NULL` | `NULL` | Unidades reprobadas en formato comas (ej. `I, III`). |
| `risk_level` | `varchar(16)` | `NOT NULL` | `'Low'` | Enum: `'Low'`, `'Medium'`, `'High'`, `'Critical'`. |
| `preventive_actions`| `text` | `NULL` | `NULL` | Estrategias docentes para reducir el índice. |

---

## 4. Estándar Inmutable de Auditoría (10 Campos Obligatorios)

Todas las tablas anteriores incluyen los siguientes 10 campos de infraestructura para garantizar la rastreabilidad exigida en auditorías institucionales:

```sql
created_at   timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
created_by   varchar(254) NOT NULL,
created_ip   varchar(45) NOT NULL,
updated_at   timestamptz NULL,
updated_by   varchar(254) NULL,
updated_ip   varchar(45) NULL,
is_deleted   boolean NOT NULL DEFAULT false,
deleted_at   timestamptz NULL,
deleted_by   varchar(254) NULL,
deleted_ip   varchar(45) NULL
```

### Funcionalidad de Auditoría
* **Auto-Sellado (`created_by` / `created_ip`):** El servicio `CurrentUserService` de .NET extrae del HttpContext la IP pública del cliente y el correo del JWT activo para poblar estos datos automáticamente.
* **Borrado Lógico (`Soft Delete`):** Cuando un registro se elimina, el sistema ejecuta un `UPDATE` fijando `is_deleted = true`, guardando la fecha, IP y usuario en `deleted_*`. Ningún registro se destruye físicamente (`DELETE`) para cumplir la política de retención de 2 a 3 años.

---

## 5. Tabla de Mapeo de Claves Lógicas Inter-Base de Datos

| Campo en BD Tutorías | Tabla de BD Principal | Campo en BD Principal | Propósito de la Integración |
| :--- | :--- | :--- | :--- |
| `docente_clave` | `Docentes` | `Clave` | Obtener Nombre, Apellidos, Correo y Departamento del profesor. |
| `matricula` | `Alumnos` | `Matricula` | Obtener Nombre, Apellidos, Carrera y Expediente del estudiante. |
| `periodo_id` | `Periodos` | `PeriodoID` | Validar vigencia del semestre y agrupar reportes comparativos. |
| `clave_materia` | `Asignaturas` | `ClaveMateria` | Obtener Nombre Oficial de la materia (Cálculo, Dibujo, etc.). |
| `file_id` | `Files` | `ID` | Descargar o previsualizar el PDF/Word adjunto mediante el visor seguro. |

---

## 6. Catálogos Nativos y Vínculo Usuario-Docente

- Migración `docs/database/24_standalone_tutoring_db.sql` (consolidada en `02_tutoring.sql`) crea `tutoring_academic_periods`, `tutoring_careers` y `tutoring_subjects` dentro de `tecnm_tutoring`.
- Los tutores se gestionan mediante `users` (`docente_clave`, `name`, `email`, `role`, `is_active`) vinculados con `TecNM_LoginControl` (`external_id`).
- Los alumnos se consolidan en el padrón maestro `tutoring_students` (PK `matricula`, FK a `tutoring_careers`) y se vinculan por periodo/grupo mediante `tutoring_group_students` (FK física hacia `tutoring_group_assignments`).

---

## 7. Mantenimiento y Triggers Automatizados

Para garantizar que el campo `updated_at` se actualice de forma transparente a nivel de motor PostgreSQL sin depender exclusivamente del ORM, se ejecuta el siguiente Trigger en todas las tablas de Tutorías:

```sql
CREATE OR REPLACE FUNCTION update_updated_at_column()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = CURRENT_TIMESTAMP;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
```