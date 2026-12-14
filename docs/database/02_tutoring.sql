-- =============================================================================
-- BASE DE DATOS AUTÓNOMA: TUTORÍAS TecNM (`tecnm_tutoring`)
-- Motor: PostgreSQL 19 (compatible 16+)
-- Propósito: Almacenar el dominio completo de Tutorías (Cumplimiento,
--            Canalizaciones, Métricas, Padrón y Catálogos propios) de forma
--            100% independiente.
-- =============================================================================

BEGIN;

-- 1. Extensión pgcrypto (opcional en PostgreSQL 13+, donde gen_random_uuid() es nativa)
DO $$
BEGIN
    CREATE EXTENSION IF NOT EXISTS pgcrypto;
EXCEPTION
    WHEN insufficient_privilege THEN
        RAISE NOTICE 'Sin permiso CREATE ON DATABASE para pgcrypto; usando gen_random_uuid() nativa de PostgreSQL.';
END $$;

-- 2. Función Trigger para actualización automática del campo updated_at
CREATE OR REPLACE FUNCTION update_updated_at_column()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = CURRENT_TIMESTAMP;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;


-- =============================================================================
-- TABLA 1: tutoring_deliverables (Módulo de Cumplimiento Docente)
-- Referencias lógicas a la BD Principal:
--   - docente_clave  -> Docentes.Clave
--   - periodo_id     -> Periodos.PeriodoID
--   - file_id        -> Files.ID (Nullable, hasta que se suba el archivo)
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_deliverables (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    docente_clave varchar(64) NOT NULL,
    periodo_id integer NOT NULL,
    file_id integer NULL,
    report_type varchar(32) NOT NULL,
    reporting_month smallint NOT NULL,
    status varchar(16) NOT NULL DEFAULT 'Pending',
    delay_days integer NOT NULL DEFAULT 0,
    form_payload jsonb NOT NULL DEFAULT '{}',
    reviewed_at timestamptz NULL,
    reviewed_by varchar(254) NULL,
    reviewed_ip varchar(45) NULL,
    
    -- Campos de Auditoría Inmutable (Estándar TecNM)
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL,

    -- Restricciones de Dominio e Integridad
    CONSTRAINT chk_deliverables_month CHECK (reporting_month BETWEEN 1 AND 12),
    CONSTRAINT chk_deliverables_status CHECK (status IN ('Pending', 'OnTime', 'Late')),
    CONSTRAINT chk_deliverables_report_type CHECK (
        report_type IN (
            'PlanTrabajo',
            'DiagnosticoInicial',
            'Anexo14',
            'Anexo15',
            'Anexo19AMensual',
            'Asistencia',
            'Anexo19Final'
        )
    )
);

-- Índices de optimización de lectura
CREATE INDEX IF NOT EXISTS idx_deliverables_docente_periodo 
    ON tutoring_deliverables (docente_clave, periodo_id) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS idx_deliverables_status_month 
    ON tutoring_deliverables (status, reporting_month) WHERE is_deleted = false;

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_plan
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'PlanTrabajo';

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_diagnosis
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'DiagnosticoInicial';

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_monthly
    ON tutoring_deliverables (docente_clave, periodo_id, reporting_month)
    WHERE is_deleted = false AND report_type = 'Asistencia';

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_final
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'Anexo19Final';

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_annex
    ON tutoring_deliverables (docente_clave, periodo_id, report_type, reporting_month)
    WHERE is_deleted = false AND report_type IN ('Anexo14', 'Anexo15', 'Anexo19AMensual');

-- Trigger para mantener updated_at automáticamente
DROP TRIGGER IF EXISTS trg_tutoring_deliverables_updated_at ON tutoring_deliverables;
CREATE TRIGGER trg_tutoring_deliverables_updated_at
    BEFORE UPDATE ON tutoring_deliverables
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();


-- =============================================================================
-- TABLA 2: tutoring_referrals (Módulo de Canalizaciones a Áreas de Apoyo)
-- Referencias lógicas a la BD Principal:
--   - periodo_id  -> Periodos.PeriodoID
--   - matricula   -> Alumnos.Matricula
--   - tutor_clave -> Docentes.Clave
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_referrals (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    periodo_id integer NOT NULL,
    matricula varchar(32) NOT NULL,
    tutor_clave varchar(64) NOT NULL,
    detection_source varchar(32) NOT NULL,
    support_area varchar(32) NOT NULL,
    referral_reason varchar(32) NOT NULL,
    observations text NULL,
    contact_phone varchar(20) NULL,
    status varchar(16) NOT NULL DEFAULT 'Sent',
    request_id uuid NULL,
    detected_by_teacher_name varchar(160) NULL,
    coordinator_notes text NULL,
    
    -- Campos de Auditoría Inmutable (Estándar TecNM)
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL,

    -- Restricciones de Dominio e Integridad
    CONSTRAINT chk_referrals_source CHECK (detection_source IN ('Tutor', 'Docente')),
    CONSTRAINT chk_referrals_area CHECK (support_area IN ('Psychology', 'SocialWork', 'Nursing', 'Tutoring', 'Performance', 'Academic', 'Sports', 'MaintenanceScholarship', 'TransportScholarship', 'FoodScholarship')),
    CONSTRAINT chk_referrals_reason CHECK (referral_reason IN ('Academic', 'Emotional', 'Personal', 'Discipline', 'Health', 'Socioeconomic')),
    CONSTRAINT chk_referrals_status CHECK (status IN ('Sent', 'Received', 'Read', 'Unread', 'Attended', 'Unattended'))
);

-- Índices de optimización para búsquedas por estudiante y bandeja por área
CREATE INDEX IF NOT EXISTS idx_referrals_student_history 
    ON tutoring_referrals (matricula, periodo_id) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS idx_referrals_area_status 
    ON tutoring_referrals (support_area, status) WHERE is_deleted = false;

CREATE UNIQUE INDEX IF NOT EXISTS uq_referrals_active
    ON tutoring_referrals (matricula, periodo_id, support_area)
    WHERE is_deleted = false AND status <> 'Attended';
CREATE UNIQUE INDEX IF NOT EXISTS uq_referrals_request
    ON tutoring_referrals (tutor_clave, request_id)
    WHERE request_id IS NOT NULL;

-- Trigger para mantener updated_at automáticamente
DROP TRIGGER IF EXISTS trg_tutoring_referrals_updated_at ON tutoring_referrals;
CREATE TRIGGER trg_tutoring_referrals_updated_at
    BEFORE UPDATE ON tutoring_referrals
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();


-- =============================================================================
-- TABLA 3: tutoring_failure_reports (Módulo de Métricas e Índices de Reprobación)
-- Referencias lógicas a la BD Principal:
--   - periodo_id    -> Periodos.PeriodoID
--   - docente_clave -> Docentes.Clave
--   - clave_materia -> Asignaturas.ClaveMateria
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_failure_reports (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    periodo_id integer NOT NULL,
    docente_clave varchar(64) NOT NULL,
    clave_materia varchar(32) NOT NULL,
    grupo varchar(16) NOT NULL,
    reporting_month smallint NOT NULL,
    total_students integer NOT NULL,
    failed_students integer NOT NULL,
    failure_percentage numeric(5,2) NOT NULL DEFAULT 0.00,
    failed_units varchar(64) NULL,
    risk_level varchar(16) NOT NULL DEFAULT 'Low',
    preventive_actions text NULL,
    
    -- Campos de Auditoría Inmutable (Estándar TecNM)
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL,

    -- Restricciones de Dominio e Integridad
    CONSTRAINT chk_failure_month CHECK (reporting_month BETWEEN 1 AND 12),
    CONSTRAINT chk_failure_total_students CHECK (total_students >= 0),
    CONSTRAINT chk_failure_failed_students CHECK (failed_students >= 0 AND failed_students <= total_students),
    CONSTRAINT chk_failure_percentage CHECK (failure_percentage BETWEEN 0.00 AND 100.00),
    CONSTRAINT chk_failure_risk_level CHECK (risk_level IN ('Low', 'Medium', 'High', 'Critical'))
);

-- Índices de optimización para métricas por materia y semáforos de riesgo
CREATE INDEX IF NOT EXISTS idx_failure_reports_materia_month 
    ON tutoring_failure_reports (clave_materia, reporting_month, periodo_id) WHERE is_deleted = false;
CREATE INDEX IF NOT EXISTS idx_failure_reports_risk 
    ON tutoring_failure_reports (risk_level) WHERE is_deleted = false;

CREATE UNIQUE INDEX IF NOT EXISTS uq_failure_reports_active
    ON tutoring_failure_reports (docente_clave, clave_materia, grupo, periodo_id, reporting_month)
    WHERE is_deleted = false;

-- Trigger para mantener updated_at automáticamente
DROP TRIGGER IF EXISTS trg_tutoring_failure_reports_updated_at ON tutoring_failure_reports;
CREATE TRIGGER trg_tutoring_failure_reports_updated_at
    BEFORE UPDATE ON tutoring_failure_reports
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_unit_failure_tracking (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    periodo_id integer NOT NULL,
    docente_clave varchar(64) NOT NULL,
    rows_payload jsonb NOT NULL,
    comments text NOT NULL,
    version integer NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL,
    CONSTRAINT chk_unit_failure_rows CHECK (jsonb_typeof(rows_payload) = 'array'),
    CONSTRAINT chk_unit_failure_version CHECK (version > 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_unit_failure_tracking_active
    ON tutoring_unit_failure_tracking (periodo_id, docente_clave)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_unit_failure_tracking_updated_at ON tutoring_unit_failure_tracking;
CREATE TRIGGER trg_unit_failure_tracking_updated_at
    BEFORE UPDATE ON tutoring_unit_failure_tracking
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_delivery_schedules (
    periodo_id integer PRIMARY KEY CHECK (periodo_id > 0),
    days_payload jsonb NOT NULL CHECK (jsonb_typeof(days_payload) = 'object'),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL
);

DROP TRIGGER IF EXISTS trg_tutoring_delivery_schedules_updated_at ON tutoring_delivery_schedules;
CREATE TRIGGER trg_tutoring_delivery_schedules_updated_at
    BEFORE UPDATE ON tutoring_delivery_schedules
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();


CREATE TABLE IF NOT EXISTS tutoring_deliverable_photo_evidence (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    deliverable_id uuid NOT NULL REFERENCES tutoring_deliverables (id),
    file_name varchar(255) NOT NULL,
    content_type varchar(16) NOT NULL CHECK (content_type IN ('image/jpeg', 'image/png', 'image/webp')),
    content_hash varchar(64) NOT NULL,
    content bytea NOT NULL CHECK (octet_length(content) BETWEEN 1 AND 5242880),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverable_photo_evidence_content
    ON tutoring_deliverable_photo_evidence (deliverable_id, content_hash)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_deliverable_photo_evidence_updated_at ON tutoring_deliverable_photo_evidence;
CREATE TRIGGER trg_deliverable_photo_evidence_updated_at
    BEFORE UPDATE ON tutoring_deliverable_photo_evidence
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_semester_reports (
    periodo_id integer PRIMARY KEY CHECK (periodo_id > 0),
    tabs_payload jsonb NOT NULL CHECK (jsonb_typeof(tabs_payload) = 'object'),
    closure_payload jsonb NULL CHECK (jsonb_typeof(closure_payload) = 'object'),
    finalized_at timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL
);

DROP TRIGGER IF EXISTS trg_tutoring_semester_reports_updated_at ON tutoring_semester_reports;
CREATE TRIGGER trg_tutoring_semester_reports_updated_at
    BEFORE UPDATE ON tutoring_semester_reports
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_coordinator_matrix_tabs (
    periodo_id integer NOT NULL CHECK (periodo_id > 0),
    tab_key varchar(32) NOT NULL CHECK (tab_key IN ('actividades', 'asesores', 'primero_y_tercero', 'quinto_y_septimo')),
    tab_payload jsonb NOT NULL CHECK (jsonb_typeof(tab_payload) = 'object'),
    is_completed boolean NOT NULL DEFAULT false,
    version integer NOT NULL CHECK (version >= 2),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL,
    CONSTRAINT pk_tutoring_coordinator_matrix_tabs PRIMARY KEY (periodo_id, tab_key)
);

DROP TRIGGER IF EXISTS trg_tutoring_coordinator_matrix_tabs_updated_at ON tutoring_coordinator_matrix_tabs;
CREATE TRIGGER trg_tutoring_coordinator_matrix_tabs_updated_at
    BEFORE UPDATE ON tutoring_coordinator_matrix_tabs
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_group_assignments (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    periodo_id integer NOT NULL CHECK (periodo_id > 0),
    docente_clave varchar(64) NOT NULL,
    carrera_id integer NULL,
    career_name varchar(90) NOT NULL,
    semestre smallint NOT NULL CHECK (semestre BETWEEN 1 AND 12),
    grupo varchar(16) NOT NULL,
    turno varchar(20) NULL,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_tutor_group_assignments_active
    ON tutoring_group_assignments (periodo_id, docente_clave)
    WHERE is_deleted = false;

CREATE INDEX IF NOT EXISTS idx_tutor_group_assignments_periodo_docente
    ON tutoring_group_assignments (periodo_id, docente_clave)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_tutor_group_assignments_updated_at ON tutoring_group_assignments;
CREATE TRIGGER trg_tutor_group_assignments_updated_at
    BEFORE UPDATE ON tutoring_group_assignments
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_group_students (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    assignment_id   uuid         NOT NULL REFERENCES tutoring_group_assignments (id),
    list_number     integer      NOT NULL CHECK (list_number > 0),
    matricula       varchar(32)  NOT NULL,
    full_name       varchar(160) NOT NULL,
    sex             varchar(1)   NULL CHECK (sex IS NULL OR sex IN ('H', 'M')),
    created_at      timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      varchar(254) NOT NULL,
    created_ip      varchar(45)  NOT NULL,
    updated_at      timestamptz  NULL,
    updated_by      varchar(254) NULL,
    updated_ip      varchar(45)  NULL,
    is_deleted      boolean      NOT NULL DEFAULT false,
    deleted_at      timestamptz  NULL,
    deleted_by      varchar(254) NULL,
    deleted_ip      varchar(45)  NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_group_students_active_matricula
    ON tutoring_group_students (assignment_id, matricula)
    WHERE is_deleted = false;

CREATE INDEX IF NOT EXISTS idx_group_students_assignment_order
    ON tutoring_group_students (assignment_id, list_number)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_tutoring_group_students_updated_at ON tutoring_group_students;
CREATE TRIGGER trg_tutoring_group_students_updated_at
    BEFORE UPDATE ON tutoring_group_students
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

-- =============================================================================
-- CATÁLOGOS NATIVOS (Base de Datos Autónoma — Migración 24)
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_academic_periods (
    periodo_id      integer      PRIMARY KEY CHECK (periodo_id > 0),
    periodo         varchar(40)  NOT NULL,
    nombre_corto    varchar(20)  NOT NULL,
    is_active       boolean      NOT NULL DEFAULT true,
    created_at      timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      varchar(254) NOT NULL,
    created_ip      varchar(45)  NOT NULL,
    updated_at      timestamptz  NULL,
    updated_by      varchar(254) NULL,
    updated_ip      varchar(45)  NULL,
    is_deleted      boolean      NOT NULL DEFAULT false,
    deleted_at      timestamptz  NULL,
    deleted_by      varchar(254) NULL,
    deleted_ip      varchar(45)  NULL
);

DROP TRIGGER IF EXISTS trg_tutoring_academic_periods_updated_at ON tutoring_academic_periods;
CREATE TRIGGER trg_tutoring_academic_periods_updated_at
    BEFORE UPDATE ON tutoring_academic_periods
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_careers (
    carrera_id      integer      PRIMARY KEY CHECK (carrera_id > 0),
    carrera         varchar(90)  NOT NULL,
    nombre_corto    varchar(50)  NOT NULL,
    vigente         boolean      NOT NULL DEFAULT true,
    created_at      timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      varchar(254) NOT NULL,
    created_ip      varchar(45)  NOT NULL,
    updated_at      timestamptz  NULL,
    updated_by      varchar(254) NULL,
    updated_ip      varchar(45)  NULL,
    is_deleted      boolean      NOT NULL DEFAULT false,
    deleted_at      timestamptz  NULL,
    deleted_by      varchar(254) NULL,
    deleted_ip      varchar(45)  NULL
);

DROP TRIGGER IF EXISTS trg_tutoring_careers_updated_at ON tutoring_careers;
CREATE TRIGGER trg_tutoring_careers_updated_at
    BEFORE UPDATE ON tutoring_careers
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

CREATE TABLE IF NOT EXISTS tutoring_subjects (
    clave_materia   varchar(32)  PRIMARY KEY,
    clave_oficial   varchar(32)  NOT NULL,
    asignatura      varchar(120) NOT NULL,
    created_at      timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      varchar(254) NOT NULL,
    created_ip      varchar(45)  NOT NULL,
    updated_at      timestamptz  NULL,
    updated_by      varchar(254) NULL,
    updated_ip      varchar(45)  NULL,
    is_deleted      boolean      NOT NULL DEFAULT false,
    deleted_at      timestamptz  NULL,
    deleted_by      varchar(254) NULL,
    deleted_ip      varchar(45)  NULL
);

CREATE INDEX IF NOT EXISTS idx_tutoring_subjects_official_code
    ON tutoring_subjects (clave_oficial)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_tutoring_subjects_updated_at ON tutoring_subjects;
CREATE TRIGGER trg_tutoring_subjects_updated_at
    BEFORE UPDATE ON tutoring_subjects
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

INSERT INTO tutoring_academic_periods (periodo_id, periodo, nombre_corto, is_active, created_by, created_ip)
VALUES
    (1, 'Ene-Jun 2026', 'EJ26', true, 'system@tecnm.local', '127.0.0.1'),
    (2, 'Ago-Dic 2026', 'AD26', true, 'system@tecnm.local', '127.0.0.1')
ON CONFLICT (periodo_id) DO NOTHING;

INSERT INTO tutoring_careers (carrera_id, carrera, nombre_corto, vigente, created_by, created_ip)
VALUES
    (1, 'Ingeniería en Sistemas Computacionales', 'ISC', true, 'system@tecnm.local', '127.0.0.1'),
    (2, 'Ingeniería Industrial', 'II', true, 'system@tecnm.local', '127.0.0.1'),
    (3, 'Ingeniería Mecánica', 'IM', true, 'system@tecnm.local', '127.0.0.1'),
    (4, 'Ingeniería Electrónica', 'IE', true, 'system@tecnm.local', '127.0.0.1'),
    (5, 'Ingeniería en Gestión Empresarial', 'IGE', true, 'system@tecnm.local', '127.0.0.1'),
    (6, 'Ingeniería en Energías Renovables', 'IER', true, 'system@tecnm.local', '127.0.0.1'),
    (7, 'Ingeniería Informática', 'IINF', true, 'system@tecnm.local', '127.0.0.1'),
    (8, 'Ingeniería Mecatrónica', 'IMCT', true, 'system@tecnm.local', '127.0.0.1')
ON CONFLICT (carrera_id) DO NOTHING;

-- =============================================================================
-- PADRÓN MAESTRO DE ALUMNOS (Migración 25)
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_students (
    matricula       varchar(32)  PRIMARY KEY,
    nombre          varchar(120) NOT NULL,
    apellidos       varchar(120) NOT NULL DEFAULT '',
    sexo            varchar(1)   NULL CHECK (sexo IS NULL OR sexo IN ('H', 'M')),
    correo          varchar(254) NULL,
    carrera_id      integer      NULL REFERENCES tutoring_careers (carrera_id),
    semestre        smallint     NULL CHECK (semestre IS NULL OR semestre BETWEEN 1 AND 12),
    estatus         varchar(20)  NOT NULL DEFAULT 'Activo'
                                 CHECK (estatus IN ('Activo', 'BajaTemporal', 'BajaDefinitiva', 'Egresado')),
    created_at      timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      varchar(254) NOT NULL,
    created_ip      varchar(45)  NOT NULL,
    updated_at      timestamptz  NULL,
    updated_by      varchar(254) NULL,
    updated_ip      varchar(45)  NULL,
    is_deleted      boolean      NOT NULL DEFAULT false,
    deleted_at      timestamptz  NULL,
    deleted_by      varchar(254) NULL,
    deleted_ip      varchar(45)  NULL
);

CREATE INDEX IF NOT EXISTS idx_tutoring_students_carrera_semestre
    ON tutoring_students (carrera_id, semestre)
    WHERE is_deleted = false;

CREATE INDEX IF NOT EXISTS idx_tutoring_students_estatus
    ON tutoring_students (estatus)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_tutoring_students_updated_at ON tutoring_students;
CREATE TRIGGER trg_tutoring_students_updated_at
    BEFORE UPDATE ON tutoring_students
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

-- =============================================================================
-- Bitácora Activa de Auditoría (Migración 21 — IFF-1026)
-- =============================================================================
CREATE TABLE IF NOT EXISTS tutoring_audit_log (
    id              bigserial    PRIMARY KEY,
    table_name      varchar(128) NOT NULL,
    record_id       varchar(128) NOT NULL,
    action          varchar(10)  NOT NULL CHECK (action IN ('INSERT', 'UPDATE', 'DELETE')),
    actor           varchar(254) NOT NULL,
    changed_at      timestamptz  NOT NULL DEFAULT NOW(),
    old_data        jsonb        NULL,
    new_data        jsonb        NULL,
    changed_fields  text[]       NULL
);

CREATE INDEX IF NOT EXISTS idx_audit_log_table_changed_at
    ON tutoring_audit_log (table_name, changed_at DESC);

CREATE INDEX IF NOT EXISTS idx_audit_log_actor
    ON tutoring_audit_log (actor);

CREATE OR REPLACE FUNCTION fn_audit_trigger()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
DECLARE
    v_old           jsonb;
    v_new           jsonb;
    v_ref           jsonb;
    v_record_id     text;
    v_actor         text;
    v_changed       text[];
BEGIN
    IF TG_OP IN ('UPDATE', 'DELETE') THEN
        v_old := to_jsonb(OLD);
        IF TG_TABLE_NAME = 'users' THEN
            v_old := v_old - 'password';
        ELSIF TG_TABLE_NAME = 'tutoring_deliverable_photo_evidence' THEN
            v_old := v_old - 'content';
        END IF;
    END IF;

    IF TG_OP IN ('INSERT', 'UPDATE') THEN
        v_new := to_jsonb(NEW);
        IF TG_TABLE_NAME = 'users' THEN
            v_new := v_new - 'password';
        ELSIF TG_TABLE_NAME = 'tutoring_deliverable_photo_evidence' THEN
            v_new := v_new - 'content';
        END IF;
    END IF;

    IF TG_OP = 'UPDATE' THEN
        IF (v_old - 'updated_at') = (v_new - 'updated_at') THEN
            RETURN NEW;
        END IF;

        SELECT COALESCE(array_agg(k ORDER BY k), ARRAY[]::text[])
        INTO v_changed
        FROM (
            SELECT key AS k FROM jsonb_object_keys(v_old) AS key
            UNION
            SELECT key AS k FROM jsonb_object_keys(v_new) AS key
        ) keys
        WHERE (v_old -> k) IS DISTINCT FROM (v_new -> k);

        IF array_length(v_changed, 1) IS NULL THEN
            RETURN NEW;
        END IF;
    ELSIF TG_OP = 'INSERT' THEN
        SELECT COALESCE(array_agg(k ORDER BY k), ARRAY[]::text[])
        INTO v_changed
        FROM jsonb_object_keys(v_new) AS k;
    ELSE
        SELECT COALESCE(array_agg(k ORDER BY k), ARRAY[]::text[])
        INTO v_changed
        FROM jsonb_object_keys(v_old) AS k;
    END IF;

    v_ref := COALESCE(v_new, v_old);
    v_record_id := COALESCE(
        v_ref->>'id',
        CASE
            WHEN v_ref ? 'tab_key' AND v_ref ? 'periodo_id'
                THEN (v_ref->>'periodo_id') || ':' || (v_ref->>'tab_key')
            ELSE NULL
        END,
        v_ref->>'periodo_id',
        v_ref->>'carrera_id',
        v_ref->>'clave_materia',
        v_ref->>'matricula',
        'unknown'
    );

    v_actor := COALESCE(
        NULLIF(current_setting('app.current_user', true), ''),
        CASE
            WHEN TG_OP = 'INSERT' THEN NULLIF(v_new->>'created_by', '')
            WHEN TG_OP = 'UPDATE' THEN COALESCE(
                NULLIF(v_new->>'deleted_by', ''),
                NULLIF(v_new->>'updated_by', ''),
                NULLIF(v_new->>'created_by', '')
            )
            ELSE NULLIF(v_old->>'deleted_by', '')
        END,
        current_user
    );

    INSERT INTO tutoring_audit_log (
        table_name, record_id, action, actor, changed_at, old_data, new_data, changed_fields
    )
    VALUES (
        TG_TABLE_NAME, v_record_id, TG_OP, v_actor, NOW(), v_old, v_new, v_changed
    );

    RETURN COALESCE(NEW, OLD);
END;
$$;

DO $$
DECLARE
    v_table text;
    v_trigger text;
    v_tables text[] := ARRAY[
        'tutoring_deliverables',
        'tutoring_delivery_schedules',
        'tutoring_deliverable_photo_evidence',
        'tutoring_referrals',
        'tutoring_failure_reports',
        'tutoring_unit_failure_tracking',
        'tutoring_semester_reports',
        'tutoring_coordinator_matrix_tabs',
        'tutoring_group_assignments',
        'tutoring_group_students',
        'tutoring_academic_periods',
        'tutoring_careers',
        'tutoring_subjects',
        'tutoring_students',
        'users'
    ];
BEGIN
    FOREACH v_table IN ARRAY v_tables LOOP
        IF to_regclass('public.' || v_table) IS NOT NULL THEN
            v_trigger := 'trg_audit_' || v_table;
            EXECUTE format('DROP TRIGGER IF EXISTS %I ON %I;', v_trigger, v_table);
            EXECUTE format(
                'CREATE TRIGGER %I AFTER INSERT OR UPDATE OR DELETE ON %I FOR EACH ROW EXECUTE FUNCTION fn_audit_trigger();',
                v_trigger,
                v_table
            );
        END IF;
    END LOOP;
END;
$$;

COMMIT;
