# Diagrama Entidad-Relación — Dominio de Tutorías (`tecnm_tutoring` + `tecnm_main`)

> Esquema real vigente en PostgreSQL 18 (`02_tutoring.sql` + `21_audit_log_triggers.sql` + `01_users.sql` + `03_main_legacy.sql`).
> **11 tablas** en `tecnm_tutoring` (9 operativas + `users` + `tutoring_audit_log`) integradas por **llaves foráneas lógicas** con `tecnm_main` (solo lectura).

---

## 1. Arquitectura Dual + Réplica de Lectura

```mermaid
flowchart LR
    API[Backend .NET 10 Web API] -->|Lectura / Escritura| MASTER[(tecnm-db · PostgreSQL 18 Maestro)]
    API -->|Lectura de Reportes| REPLICA[(tecnm-db-replica · Streaming Replica RO)]
    API -->|Catálogos Read-Only| MAIN[(tecnm_main · Espejo Legacy)]
    MASTER -->|Streaming WAL + summarize_wal=on| REPLICA
    MASTER -->|AFTER INSERT/UPDATE/DELETE| AUDIT[(tutoring_audit_log)]
```

---

## 2. Diagrama Entidad-Relación (`erDiagram`)

```mermaid
erDiagram
    %% ======================================================
    %% BD PRINCIPAL / ESPEJO (tecnm_main — Read-Only)
    %% ======================================================
    MAIN_periodos {
        int periodo_id PK
        varchar periodo
        varchar nombre_corto
    }

    MAIN_docentes {
        varchar clave PK
        varchar nombre
        varchar apellidos
        varchar correo
        boolean vigente
    }

    MAIN_alumnos {
        varchar matricula PK
        int carrera_id FK
        varchar nombre
        varchar apellidos
        varchar estatus_id
    }

    MAIN_asignaturas {
        varchar clave_materia PK
        varchar clave_oficial
        varchar asignatura
        int creditos
    }

    MAIN_carreras {
        int carrera_id PK
        varchar carrera
        varchar nombre_corto
    }

    %% ======================================================
    %% BD TUTORÍAS (tecnm_tutoring — Read/Write)
    %% ======================================================
    users {
        uuid id PK
        varchar username UK
        varchar email UK
        varchar password "Excluido de tutoring_audit_log"
        varchar name
        varchar role "Admin | User"
        varchar docente_clave UK "Llave Lógica -> MAIN_docentes.clave"
        boolean is_active
        timestamptz created_at
    }

    tutoring_deliverables {
        uuid id PK
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave"
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        int file_id "Llave Lógica opcional"
        varchar report_type "PlanTrabajo | DiagnosticoInicial | Anexo14 | Anexo15 | Anexo19AMensual | Asistencia | Anexo19Final"
        smallint reporting_month "1..12"
        varchar status "Pending | OnTime | Late"
        int delay_days
        jsonb form_payload
        timestamptz reviewed_at
        varchar reviewed_by
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_deliverable_photo_evidence {
        uuid id PK
        uuid deliverable_id FK "FK física -> tutoring_deliverables.id"
        varchar file_name
        varchar content_type
        varchar content_hash
        bytea content "Excluido de tutoring_audit_log"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_delivery_schedules {
        int periodo_id PK "Llave Lógica -> MAIN_periodos.periodo_id"
        jsonb days_payload "Días límite asignados por Coordinación (Informes 1..5)"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_referrals {
        uuid id PK
        uuid request_id UK "Idempotencia"
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar matricula "Llave Lógica -> MAIN_alumnos.matricula"
        varchar tutor_clave "Llave Lógica -> MAIN_docentes.clave"
        varchar detection_source "Tutor | Maestro"
        varchar detected_by_teacher_name
        varchar support_area "SP | SS | AA | APAA | AS | AD | BM | BT | BA"
        varchar referral_reason
        text observations
        text coordinator_notes
        varchar status "InTracking | Resolved"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_failure_reports {
        uuid id PK
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave"
        varchar clave_materia "Llave Lógica -> MAIN_asignaturas.clave_materia"
        varchar grupo
        smallint reporting_month "1..12"
        int total_students
        int failed_students
        decimal failure_percentage
        varchar failed_units
        varchar risk_level "Low | Medium | High | Critical"
        text preventive_actions
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_unit_failure_tracking {
        uuid id PK
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave"
        jsonb rows_payload "Seguimiento por unidades I..VIII"
        text comments
        int version "Concurrencia optimista"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_semester_reports {
        int periodo_id PK "Llave Lógica -> MAIN_periodos.periodo_id"
        jsonb tabs_payload "Reporte Semestral Coordinador (Informe 5)"
        jsonb closure_payload
        timestamptz finalized_at
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_coordinator_matrix_tabs {
        int periodo_id PK "PK compuesta (periodo_id, tab_key)"
        varchar tab_key PK "actividades | asesores | primero_y_tercero | quinto_y_septimo"
        jsonb tab_payload
        boolean is_completed
        int version
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_group_assignments {
        uuid id PK
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave"
        int carrera_id "Llave Lógica -> MAIN_carreras.carrera_id"
        varchar career_name
        smallint semestre "1..12"
        varchar grupo
        varchar turno
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_audit_log {
        bigserial id PK
        varchar table_name "Entidad auditada"
        varchar record_id "id | periodo_id | periodo_id:tab_key"
        varchar action "INSERT | UPDATE | DELETE"
        varchar actor "app.current_user -> JWT -> current_user"
        timestamptz changed_at
        jsonb old_data
        jsonb new_data
        text_array changed_fields
    }

    %% ======================================================
    %% RELACIONES FÍSICAS (dentro de tecnm_tutoring)
    %% ======================================================
    tutoring_deliverables ||--o{ tutoring_deliverable_photo_evidence : "FK física (deliverable_id)"

    %% ======================================================
    %% RELACIONES LÓGICAS (tecnm_main -> tecnm_tutoring)
    %% ======================================================
    MAIN_docentes |o--o| users : "Llave Lógica (docente_clave)"
    MAIN_docentes ||--o{ tutoring_deliverables : "Llave Lógica (docente_clave)"
    MAIN_periodos ||--o{ tutoring_deliverables : "Llave Lógica (periodo_id)"
    MAIN_periodos ||--o| tutoring_delivery_schedules : "Llave Lógica (periodo_id)"
    MAIN_periodos ||--o| tutoring_semester_reports : "Llave Lógica (periodo_id)"
    MAIN_periodos ||--o{ tutoring_coordinator_matrix_tabs : "Llave Lógica (periodo_id)"
    MAIN_periodos ||--o{ tutoring_group_assignments : "Llave Lógica (periodo_id)"
    MAIN_docentes ||--o{ tutoring_group_assignments : "Llave Lógica (docente_clave)"
    MAIN_carreras |o--o{ tutoring_group_assignments : "Llave Lógica (carrera_id)"
    MAIN_alumnos ||--o{ tutoring_referrals : "Llave Lógica (matricula)"
    MAIN_docentes ||--o{ tutoring_referrals : "Llave Lógica (tutor_clave)"
    MAIN_periodos ||--o{ tutoring_referrals : "Llave Lógica (periodo_id)"
    MAIN_periodos ||--o{ tutoring_failure_reports : "Llave Lógica (periodo_id)"
    MAIN_docentes ||--o{ tutoring_failure_reports : "Llave Lógica (docente_clave)"
    MAIN_asignaturas ||--o{ tutoring_failure_reports : "Llave Lógica (clave_materia)"
    MAIN_periodos ||--o{ tutoring_unit_failure_tracking : "Llave Lógica (periodo_id)"
    MAIN_docentes ||--o{ tutoring_unit_failure_tracking : "Llave Lógica (docente_clave)"

    %% ======================================================
    %% AUDITORÍA ACTIVA (triggers AFTER INSERT/UPDATE/DELETE)
    %% ======================================================
    tutoring_deliverables ||..o{ tutoring_audit_log : "trg_audit_tutoring_deliverables"
    tutoring_referrals ||..o{ tutoring_audit_log : "trg_audit_tutoring_referrals"
    tutoring_failure_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_failure_reports"
    tutoring_delivery_schedules ||..o{ tutoring_audit_log : "trg_audit_tutoring_delivery_schedules"
    tutoring_semester_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_semester_reports"
    tutoring_group_assignments ||..o{ tutoring_audit_log : "trg_audit_tutoring_group_assignments"
    users ||..o{ tutoring_audit_log : "trg_audit_users"
```

---

## 3. Triggers Activos en `tecnm_tutoring`
- **9 triggers `BEFORE UPDATE`** (`update_updated_at_column()`): actualizan `updated_at` en todas las tablas de tutorías.
- **10 triggers `AFTER INSERT OR UPDATE OR DELETE`** (`fn_audit_trigger()`): escriben historial inmutable en `tutoring_audit_log` (todas las tablas de tutorías + `users`), excluyendo contraseñas y binarios `bytea`.
