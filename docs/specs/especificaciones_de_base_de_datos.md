# Especificación Técnica de Arquitectura de Base de Datos e Integración de Tutorías

## 1. Visión General de la Arquitectura de Datos Dual (Bounded Context)

El **Sistema de Tutorías del TecNM Campus Monclova** opera bajo el patrón de diseño **Bounded Context** (Dominio Limitado Autónomo). Para garantizar el aislamiento de responsabilidades, alta disponibilidad y prevenir alteraciones no autorizadas en el sistema escolar central, la arquitectura utiliza una **Estrategia de Base de Datos Dual**:

```
┌──────────────────────────────────────┐        ┌──────────────────────────────────────────┐
│  BASE DE DATOS PRINCIPAL (HEREDADA)  │        │     BASE DE DATOS EXCLUSIVA TUTORÍAS     │
│     (tecnm_main · Read-Only API)     │        │     (tecnm_tutoring · 11 Tablas)         │
├──────────────────────────────────────┤        ├──────────────────────────────────────────┤
│ - Alumnos, Docentes, Periodos        │        │ - tutoring_deliverables + photo_evidence │
│ - Asignaturas, Carreras, Catálogos   │        │ - tutoring_delivery_schedules            │
│ - Lectura Exclusiva (MainDbContext)  │        │ - tutoring_referrals                     │
└──────────────────┬───────────────────┘        │ - tutoring_failure_reports + unit_track  │
                   │                            │ - tutoring_semester_reports + matrix_tabs│
                   │                            │ - tutoring_group_assignments             │
                   │                            │ - users (temporal) + tutoring_audit_log  │
                   │                            └────────────────────┬─────────────────────┘
                   │                                                 │ Streaming WAL
                   │           LLAVES LÓGICAS DE INTEGRACIÓN         ▼
                   └───────────────────────┬──────────────┬────────────────────────┐
                                           ▼              │ tecnm-db-replica (RO)  │
                       ┌──────────────────────────────────┴────────────────────────┘
                       │      Capa de Servicios .NET 10 (Lectura / Escritura)
                       └───────────────────────────────────────────────────────────┘
```

### Principios Fundamentales
1. **Desacoplamiento Estructural (Loose Coupling):** La BD de Tutorías no crea Foreign Keys (`CONSTRAINT FK`) físicas dirigidas a la BD Principal. En su lugar, almacena **Llaves Lógicas** (`docente_clave`, `matricula`, `periodo_id`, `clave_materia`, `carrera_id`, `file_id`).
2. **Consultas a Nivel Aplicación (Application-Level Joins):** La API REST en .NET 10 mantiene cadenas de conexión separadas (`DefaultConnection`, `MainConnection` y `ReadReplicaConnection` opcional para lectura de reportes).
3. **Auditoría Inmutable Estándar (10 Campos + Bitácora Activa):** Todas las tablas del dominio de tutorías implementan los 10 campos de auditoría/soft-delete, triggers `BEFORE UPDATE` (`updated_at`) y triggers `AFTER INSERT/UPDATE/DELETE` hacia `tutoring_audit_log`.

---

## 2. Diagrama Entidad-Relación Integrado (Mermaid ERD)

> **Versión completa y fuente de verdad vigente (11 tablas + `tecnm_main` + triggers):** ver [`docs/database/DIAGRAMA_ER_TUTORIAS.md`](../database/DIAGRAMA_ER_TUTORIAS.md).

```mermaid
erDiagram
    MAIN_periodos {
        int periodo_id PK
        varchar periodo
    }
    MAIN_docentes {
        varchar clave PK
        varchar nombre
        varchar apellidos
    }
    MAIN_alumnos {
        varchar matricula PK
        varchar nombre
        varchar apellidos
        int carrera_id
    }
    MAIN_asignaturas {
        varchar clave_materia PK
        varchar asignatura
    }
    users {
        uuid id PK
        varchar username UK
        varchar role
        varchar docente_clave UK "Llave Lógica"
    }
    tutoring_deliverables {
        uuid id PK
        varchar docente_clave "Llave Lógica"
        int periodo_id "Llave Lógica"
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
        int periodo_id "Llave Lógica"
        varchar matricula "Llave Lógica"
        varchar tutor_clave "Llave Lógica"
        varchar support_area
        varchar status
    }
    tutoring_failure_reports {
        uuid id PK
        int periodo_id "Llave Lógica"
        varchar docente_clave "Llave Lógica"
        varchar clave_materia "Llave Lógica"
        varchar grupo
        decimal failure_percentage
        varchar risk_level
    }
    tutoring_unit_failure_tracking {
        uuid id PK
        int periodo_id "Llave Lógica"
        varchar docente_clave "Llave Lógica"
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
        int periodo_id "Llave Lógica"
        varchar docente_clave "Llave Lógica"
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
    MAIN_docentes |o--o| users : "Llave Lógica"
    MAIN_docentes ||--o{ tutoring_deliverables : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_deliverables : "Llave Lógica"
    MAIN_periodos ||--o| tutoring_delivery_schedules : "Llave Lógica"
    MAIN_periodos ||--o| tutoring_semester_reports : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_coordinator_matrix_tabs : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_group_assignments : "Llave Lógica"
    MAIN_docentes ||--o{ tutoring_group_assignments : "Llave Lógica"
    MAIN_alumnos ||--o{ tutoring_referrals : "Llave Lógica"
    MAIN_docentes ||--o{ tutoring_referrals : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_referrals : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_failure_reports : "Llave Lógica"
    MAIN_docentes ||--o{ tutoring_failure_reports : "Llave Lógica"
    MAIN_asignaturas ||--o{ tutoring_failure_reports : "Llave Lógica"
    MAIN_periodos ||--o{ tutoring_unit_failure_tracking : "Llave Lógica"
    MAIN_docentes ||--o{ tutoring_unit_failure_tracking : "Llave Lógica"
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

## 6. Espejo de BD Principal (desarrollo) y vínculo usuario-docente

- Script: `docs/database/03_main_legacy.sql` → crea BD `tecnm_main` (separada de `tecnm_tutoring`).
- Tablas (snake_case, espejo reducido de SET_MX): `periodos`, `departamentos`, `turnos`, `estatus`, `carreras`, `plan_estudios`, `especialidades`, `asignaturas`, `docentes`, `alumnos`.
- FK solo **dentro** de `tecnm_main`. Nunca entre BDs.
- Excluido por privacidad: contraseñas, CURP, RFC, NSS, fotos, datos médicos/socioeconómicos.
- Solo lectura desde API (`MainDbContext`). Producción: conexión directa a la BD institucional real (sin datos demo).
- `users.docente_clave varchar(5) NULL` (único) → llave lógica a `docentes.clave`. `NULL` = no docente. Claim JWT pendiente de definir en `specs/auth.spec.md` antes de codificar.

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