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
    ON tutoring_group_assignments (periodo_id, docente_clave, grupo)
    WHERE is_deleted = false;

CREATE INDEX IF NOT EXISTS idx_tutor_group_assignments_periodo_docente
    ON tutoring_group_assignments (periodo_id, docente_clave)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_tutor_group_assignments_updated_at ON tutoring_group_assignments;
CREATE TRIGGER trg_tutor_group_assignments_updated_at
    BEFORE UPDATE ON tutoring_group_assignments
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();
