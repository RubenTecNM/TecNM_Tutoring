# Diagrama Entidad-Relación — Dominio de Tutorías (`tecnm_tutoring` + `tecnm_main`)

> Esquema real vigente en PostgreSQL 18 (`02_tutoring.sql` + `21_audit_log_triggers.sql` + `22_external_identity_users.sql` + `03_main_legacy.sql`).
> **11 tablas de dominio** en `tecnm_tutoring` (9 operativas de tutoría + `users` + `tutoring_audit_log`) + `schema_migrations` (control de despliegues en servidor), integradas mediante **llaves foráneas lógicas** con `tecnm_main` (solo lectura).

---

## 1. Arquitectura Dual, Conexiones y Réplica

```mermaid
flowchart LR
    LC[TecNM_LoginControl] -->|Identidad externa / SSO| API[Backend .NET 10 Web API]
    API -->|DefaultConnection · TecNMDbContext R/W| MASTER[(tecnm_tutoring · PostgreSQL 18 Maestro)]
    API -->|MainConnection · MainDbContext Read-Only| MAIN[(tecnm_main · Catálogos Escolares)]
    API -.->|ReadReplicaConnection · Opcional Reportes| REPLICA[(tecnm-db-replica · Hot Standby RO)]
    MASTER -->|Streaming WAL + summarize_wal=on| REPLICA
    MASTER -->|9 triggers BEFORE UPDATE| TS[update_updated_at_column]
    MASTER -->|10 triggers AFTER I/U/D| AUDIT[(tutoring_audit_log)]
```

---

## 2. Diagrama Entidad-Relación (`erDiagram`)

```mermaid
erDiagram
    %% ======================================================
    %% BD PRINCIPAL / INSTITUCIONAL (tecnm_main — Read-Only)
    %% ======================================================
    MAIN_periodos {
        int periodo_id PK
        varchar periodo
        varchar nombre_corto
    }

    MAIN_departamentos {
        int cve_depto PK
        varchar departamento
    }

    MAIN_carreras {
        int carrera_id PK
        varchar carrera
        varchar nombre_corto
        varchar modalidad
        varchar nivel
        boolean vigente
    }

    MAIN_asignaturas {
        varchar clave_materia PK
        varchar clave_oficial
        varchar asignatura
        varchar nombre_corto
        int creditos
    }

    MAIN_docentes {
        varchar clave PK
        varchar nombre
        varchar apellidos
        varchar sexo
        varchar correo
        varchar tipo
        int cve_depto FK
        int total_horas
        boolean vigente
    }

    MAIN_alumnos {
        varchar matricula PK
        varchar apellidos
        varchar nombre
        varchar sexo
        int semestre
        int carrera_id FK
        varchar estatus_id FK
        int turno_id FK
        int periodo_ingreso FK
        boolean inscrito
        varchar correo
        varchar seccion
    }

    %% ======================================================
    %% BD TUTORÍAS (tecnm_tutoring — Read/Write)
    %% ======================================================
    users {
        uuid id PK
        uuid external_id UK "Identidad TecNM_LoginControl"
        varchar username UK "max 254"
        varchar email UK "max 254"
        varchar password "Nullable · Excluido de audit_log"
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
        int file_id "Opcional"
        varchar report_type "PlanTrabajo | DiagnosticoInicial | Anexo14 | Anexo15 | Anexo19AMensual | Asistencia | Anexo19Final"
        smallint reporting_month "1..12"
        varchar status "Pending | OnTime | Late"
        int delay_days
        jsonb form_payload
        timestamptz reviewed_at
        varchar reviewed_by
        varchar reviewed_ip
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_deliverable_photo_evidence {
        uuid id PK
        uuid deliverable_id FK "FK física -> tutoring_deliverables.id"
        varchar file_name
        varchar content_type "image/jpeg | image/png | image/webp"
        varchar content_hash "SHA-256 deduplicación"
        bytea content "1B..5MB · Excluido de audit_log"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_delivery_schedules {
        int periodo_id PK "Llave Lógica -> MAIN_periodos.periodo_id"
        jsonb days_payload "Días límite por documento (Informes 1..5)"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_referrals {
        uuid id PK
        uuid request_id UK "Idempotencia por tutor"
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar matricula "Llave Lógica -> MAIN_alumnos.matricula"
        varchar tutor_clave "Llave Lógica -> MAIN_docentes.clave"
        varchar detection_source "Tutor | Docente"
        varchar detected_by_teacher_name
        varchar support_area "Psychology | SocialWork | Nursing | Tutoring | Performance | Academic | Sports | MaintenanceScholarship | TransportScholarship | FoodScholarship"
        varchar referral_reason "Academic | Emotional | Personal | Discipline | Health | Socioeconomic"
        text observations
        varchar contact_phone
        text coordinator_notes
        varchar status "Sent | Received | Read | Unread | Attended | Unattended"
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
        numeric failure_percentage "0.00..100.00"
        varchar failed_units
        varchar risk_level "Low | Medium | High | Critical"
        text preventive_actions
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_unit_failure_tracking {
        uuid id PK
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave"
        jsonb rows_payload "Array seguimiento por unidades I..VIII"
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
        int version "Concurrencia optimista (>= 2)"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_group_assignments {
        uuid id PK
        int periodo_id "Llave Lógica -> MAIN_periodos.periodo_id"
        varchar docente_clave "Llave Lógica -> MAIN_docentes.clave (1 activo/periodo)"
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

    schema_migrations {
        varchar filename PK "Control idempotente (init-host-db.sh)"
        varchar checksum "SHA-256"
        timestamptz applied_at
    }

    %% ======================================================
    %% RELACIONES FÍSICAS
    %% ======================================================
    MAIN_departamentos ||--o{ MAIN_docentes : "FK cve_depto"
    MAIN_carreras ||--o{ MAIN_alumnos : "FK carrera_id"
    MAIN_periodos ||--o{ MAIN_alumnos : "FK periodo_ingreso"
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
    %% AUDITORÍA ACTIVA (10 triggers AFTER INSERT/UPDATE/DELETE)
    %% ======================================================
    users ||..o{ tutoring_audit_log : "trg_audit_users"
    tutoring_deliverables ||..o{ tutoring_audit_log : "trg_audit_tutoring_deliverables"
    tutoring_deliverable_photo_evidence ||..o{ tutoring_audit_log : "trg_audit_tutoring_deliverable_photo_evidence"
    tutoring_delivery_schedules ||..o{ tutoring_audit_log : "trg_audit_tutoring_delivery_schedules"
    tutoring_referrals ||..o{ tutoring_audit_log : "trg_audit_tutoring_referrals"
    tutoring_failure_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_failure_reports"
    tutoring_unit_failure_tracking ||..o{ tutoring_audit_log : "trg_audit_tutoring_unit_failure_tracking"
    tutoring_semester_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_semester_reports"
    tutoring_coordinator_matrix_tabs ||..o{ tutoring_audit_log : "trg_audit_tutoring_coordinator_matrix_tabs"
    tutoring_group_assignments ||..o{ tutoring_audit_log : "trg_audit_tutoring_group_assignments"
```

---

## 3. Resumen de Triggers Activos en `tecnm_tutoring` (19 en total)

| Grupo | Cantidad | Función PL/pgSQL | Momento / Eventos | Propósito |
| :--- | :---: | :--- | :--- | :--- |
| **Timestamp automático** | **9** | `update_updated_at_column()` | `BEFORE UPDATE` | Asigna `NEW.updated_at = CURRENT_TIMESTAMP` en las 9 tablas operativas de tutorías (`tutoring_*`, excluyendo `users` y `tutoring_audit_log`). |
| **Bitácora de auditoría** | **10** | `fn_audit_trigger()` | `AFTER INSERT OR UPDATE OR DELETE` | Registra cambios reales (`old_data`, `new_data`, `changed_fields`, `actor`) en `tutoring_audit_log` para las 9 tablas `tutoring_*` + `users`. Ignora updates sin cambios reales y redacta `users.password` y `photo_evidence.content`. |
