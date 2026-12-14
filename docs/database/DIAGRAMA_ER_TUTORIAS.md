# Diagrama Entidad-Relación — Base de Datos Autónoma de Tutorías (`tecnm_tutoring`)

> Esquema real vigente en PostgreSQL 19 (`02_tutoring.sql` + migraciones `21`–`30`).
> **18 tablas de dominio** en `tecnm_tutoring` (12 operativas de tutoría + `tutoring_students` + 3 catálogos nativos + `users` + `tutoring_audit_log`) + `schema_migrations` (control de despliegues en servidor). **100% independiente**, sin dependencias de bases de datos externas.

---

## 1. Arquitectura Autónoma, Conexiones y Réplica

```mermaid
flowchart LR
    LC[TecNM_LoginControl] -->|Identidad externa / SSO| API[Backend .NET 10 Web API]
    API -->|DefaultConnection · TecNMDbContext R/W| MASTER[(tecnm_tutoring · PostgreSQL 19 Maestro)]
    API -.->|ReadReplicaConnection · Opcional Reportes| REPLICA[(tecnm-db-replica · Hot Standby RO)]
    MASTER -->|Streaming WAL + summarize_wal=on| REPLICA
    MASTER -->|16 triggers BEFORE UPDATE| TS[update_updated_at_column]
    MASTER -->|17 triggers AFTER I/U/D| AUDIT[(tutoring_audit_log)]
```

---

## 2. Diagrama Entidad-Relación (`erDiagram`)

```mermaid
erDiagram
    %% ======================================================
    %% CATÁLOGOS NATIVOS (tecnm_tutoring)
    %% ======================================================
    tutoring_academic_periods {
        int periodo_id PK
        varchar periodo
        varchar nombre_corto
        boolean is_active
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_careers {
        int carrera_id PK
        varchar carrera
        varchar nombre_corto
        boolean vigente
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_subjects {
        varchar clave_materia PK
        varchar clave_oficial
        varchar asignatura
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_students {
        varchar matricula PK
        varchar nombre
        varchar apellidos
        varchar sexo "H | M"
        varchar correo
        int carrera_id FK "FK física -> tutoring_careers.carrera_id"
        smallint semestre "1..12"
        varchar estatus "Activo | BajaTemporal | BajaDefinitiva | Egresado"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    %% ======================================================
    %% IDENTIDAD Y OPERACIÓN DE TUTORÍAS (tecnm_tutoring)
    %% ======================================================
    users {
        uuid id PK
        uuid external_id UK "Identidad TecNM_LoginControl"
        varchar username UK "max 254"
        varchar email UK "max 254"
        varchar password "Nullable · Excluido de audit_log"
        varchar name
        varchar role "Admin | User | Reviewer | Pending"
        varchar docente_clave UK "Clave interna de tutor"
        bytea signature_image "Firma digital <= 2MB (Mig 30)"
        varchar signature_content_type "png | jpeg | webp"
        timestamptz signature_updated_at
        boolean is_active
        timestamptz created_at
    }

    tutoring_pending_user_rejections {
        uuid id PK
        uuid user_id FK "FK física -> users.id (Mig 27)"
        varchar email
        varchar full_name
        varchar reason "Motivo de rechazo (max 300)"
        timestamptz rejected_at
        varchar rejected_by
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_deliverables {
        uuid id PK
        varchar docente_clave "Clave docente"
        int periodo_id "ID periodo"
        int file_id "Opcional"
        varchar report_type "PlanTrabajo | DiagnosticoInicial | Anexo14 | Anexo15 | Anexo19AMensual | Asistencia | Anexo19Final"
        smallint reporting_month "1..12"
        varchar status "Pending | OnTime | Late"
        int delay_days
        jsonb form_payload
        timestamptz reviewed_at
        varchar reviewed_by
        varchar reviewed_ip
        timestamptz verified_at "Luz verde Reviewer (Mig 30)"
        varchar verified_by
        text verification_notes
        timestamptz coordinator_signed_at "Firma Admin (Mig 30)"
        varchar coordinator_signed_by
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
        int periodo_id PK "ID periodo"
        jsonb days_payload "Días límite por documento (Informes 1..5)"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_referrals {
        uuid id PK
        uuid request_id UK "Idempotencia por tutor"
        int periodo_id "ID periodo"
        varchar matricula "Matrícula alumno"
        varchar tutor_clave "Clave tutor"
        varchar detection_source "Tutor | Docente"
        varchar detected_by_teacher_name
        varchar support_area "10 áreas institucionales"
        varchar referral_reason "Academic | Emotional | Personal | Discipline | Health | Socioeconomic"
        text observations
        varchar contact_phone
        text coordinator_notes
        varchar status "Sent | Received | Read | Unread | Attended | Unattended"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_failure_reports {
        uuid id PK
        int periodo_id "ID periodo"
        varchar docente_clave "Clave docente"
        varchar clave_materia "Clave asignatura"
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
        int periodo_id "ID periodo"
        varchar docente_clave "Clave docente"
        jsonb rows_payload "Array seguimiento por unidades I..VIII"
        text comments
        int version "Concurrencia optimista"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_semester_reports {
        int periodo_id PK "ID periodo"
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
        int periodo_id "ID periodo"
        varchar docente_clave "Clave docente (1 activo/periodo)"
        int carrera_id "ID carrera"
        varchar career_name
        smallint semestre "1..12"
        varchar grupo
        varchar turno
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_group_students {
        uuid id PK
        uuid assignment_id FK "FK física -> tutoring_group_assignments.id"
        int list_number
        varchar matricula
        varchar first_names "Mig 28"
        varchar paternal_last_name "Mig 28"
        varchar maternal_last_name "Mig 28"
        varchar full_name "Formato canónico ApellidoP ApellidoM Nombre"
        varchar sex "H | M"
        boolean is_repeating_semester "Mig 28"
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_group_subjects {
        uuid id PK
        uuid assignment_id FK "FK física -> tutoring_group_assignments.id (Mig 29)"
        smallint subject_order "1..10"
        varchar subject_code "Único activo por grupo"
        varchar subject_name
        varchar teacher_name
        boolean is_deleted "10 campos auditoría + soft delete"
    }

    tutoring_audit_log {
        bigserial id PK
        varchar table_name "Entidad auditada"
        varchar record_id "id | periodo_id | periodo_id:tab_key | carrera_id | clave_materia | matricula"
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
    %% RELACIONES FÍSICAS (dentro de tecnm_tutoring)
    %% ======================================================
    tutoring_deliverables ||--o{ tutoring_deliverable_photo_evidence : "FK física (deliverable_id)"
    tutoring_group_assignments ||--o{ tutoring_group_students : "FK física (assignment_id)"
    tutoring_group_assignments ||--o{ tutoring_group_subjects : "FK física (assignment_id)"
    tutoring_careers |o--o{ tutoring_students : "FK física (carrera_id)"
    users ||--o{ tutoring_pending_user_rejections : "FK física (user_id)"

    %% ======================================================
    %% AUDITORÍA ACTIVA (17 triggers AFTER INSERT/UPDATE/DELETE)
    %% ======================================================
    users ||..o{ tutoring_audit_log : "trg_audit_users"
    tutoring_pending_user_rejections ||..o{ tutoring_audit_log : "trg_audit_tutoring_pending_user_rejections"
    tutoring_deliverables ||..o{ tutoring_audit_log : "trg_audit_tutoring_deliverables"
    tutoring_deliverable_photo_evidence ||..o{ tutoring_audit_log : "trg_audit_tutoring_deliverable_photo_evidence"
    tutoring_delivery_schedules ||..o{ tutoring_audit_log : "trg_audit_tutoring_delivery_schedules"
    tutoring_referrals ||..o{ tutoring_audit_log : "trg_audit_tutoring_referrals"
    tutoring_failure_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_failure_reports"
    tutoring_unit_failure_tracking ||..o{ tutoring_audit_log : "trg_audit_tutoring_unit_failure_tracking"
    tutoring_semester_reports ||..o{ tutoring_audit_log : "trg_audit_tutoring_semester_reports"
    tutoring_coordinator_matrix_tabs ||..o{ tutoring_audit_log : "trg_audit_tutoring_coordinator_matrix_tabs"
    tutoring_group_assignments ||..o{ tutoring_audit_log : "trg_audit_tutoring_group_assignments"
    tutoring_group_students ||..o{ tutoring_audit_log : "trg_audit_tutoring_group_students"
    tutoring_group_subjects ||..o{ tutoring_audit_log : "trg_audit_tutoring_group_subjects"
    tutoring_academic_periods ||..o{ tutoring_audit_log : "trg_audit_tutoring_academic_periods"
    tutoring_careers ||..o{ tutoring_audit_log : "trg_audit_tutoring_careers"
    tutoring_subjects ||..o{ tutoring_audit_log : "trg_audit_tutoring_subjects"
    tutoring_students ||..o{ tutoring_audit_log : "trg_audit_tutoring_students"
```

---

## 3. Resumen de Triggers Activos en `tecnm_tutoring` (33 en total)

| Grupo | Cantidad | Función PL/pgSQL | Momento / Eventos | Propósito |
| :--- | :---: | :--- | :--- | :--- |
| **Timestamp automático** | **16** | `update_updated_at_column()` | `BEFORE UPDATE` | Asigna `NEW.updated_at = CURRENT_TIMESTAMP` en las 16 tablas `tutoring_*` operativas, maestras y de catálogo (excluyendo `users` y `tutoring_audit_log`). |
| **Bitácora de auditoría** | **17** | `fn_audit_trigger()` | `AFTER INSERT OR UPDATE OR DELETE` | Registra cambios reales (`old_data`, `new_data`, `changed_fields`, `actor`) en `tutoring_audit_log` para las 16 tablas `tutoring_*` + `users`. Ignora updates sin cambios reales y redacta `users.password` y `photo_evidence.content`. |
