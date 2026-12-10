BEGIN;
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
COMMIT;
