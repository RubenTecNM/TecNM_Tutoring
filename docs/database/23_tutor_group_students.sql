-- =============================================================================
-- Migración 23: Lista de Alumnos por Grupo del Tutor (tutoring_group_students)
-- =============================================================================
-- Almacena la lista oficial de alumnos cargada por el tutor (Excel o edición
-- manual durante el primer mes del periodo) para prellenar formatos/informes.
-- =============================================================================
BEGIN;

CREATE TABLE IF NOT EXISTS tutoring_group_students (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    assignment_id   uuid         NOT NULL REFERENCES tutoring_group_assignments (id),
    list_number     integer      NOT NULL CHECK (list_number > 0),
    matricula       varchar(32)  NOT NULL,
    full_name       varchar(160) NOT NULL,
    sex             varchar(1)   NULL CHECK (sex IS NULL OR sex IN ('H', 'M')),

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

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_proc WHERE proname = 'fn_audit_trigger') THEN
        DROP TRIGGER IF EXISTS trg_audit_tutoring_group_students ON tutoring_group_students;
        CREATE TRIGGER trg_audit_tutoring_group_students
            AFTER INSERT OR UPDATE OR DELETE ON tutoring_group_students
            FOR EACH ROW
            EXECUTE FUNCTION fn_audit_trigger();
    END IF;
END $$;

COMMIT;
