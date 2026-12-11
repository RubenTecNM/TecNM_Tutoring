-- =============================================================================
-- Migración 29: Lista de Asignaturas por Grupo del Tutor (máx. 10)
-- =============================================================================
-- Persiste las asignaturas (clave, nombre y docente) cargadas manualmente por
-- cada tutor para su grupo/periodo, con los 10 campos estándar de auditoría
-- y triggers BEFORE UPDATE / AFTER I-U-D.
-- Idempotente: segura para re-ejecutar en bases existentes y limpias.
-- =============================================================================
BEGIN;

CREATE TABLE IF NOT EXISTS tutoring_group_subjects (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    assignment_id   uuid         NOT NULL REFERENCES tutoring_group_assignments (id),
    subject_order   smallint     NOT NULL CHECK (subject_order BETWEEN 1 AND 10),
    subject_code    varchar(32)  NOT NULL,
    subject_name    varchar(160) NOT NULL,
    teacher_name    varchar(160) NOT NULL,

    -- Campos de Auditoría Inmutable (Estándar TecNM)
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

CREATE UNIQUE INDEX IF NOT EXISTS uq_group_subjects_active_code
    ON tutoring_group_subjects (assignment_id, UPPER(subject_code))
    WHERE is_deleted = false;

CREATE INDEX IF NOT EXISTS idx_group_subjects_assignment_order
    ON tutoring_group_subjects (assignment_id, subject_order)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_group_subjects_updated_at ON tutoring_group_subjects;
CREATE TRIGGER trg_group_subjects_updated_at
    BEFORE UPDATE ON tutoring_group_subjects
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

DROP TRIGGER IF EXISTS trg_audit_tutoring_group_subjects ON tutoring_group_subjects;
CREATE TRIGGER trg_audit_tutoring_group_subjects
    AFTER INSERT OR UPDATE OR DELETE ON tutoring_group_subjects
    FOR EACH ROW
    EXECUTE FUNCTION fn_audit_trigger();

COMMIT;
