BEGIN;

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

COMMIT;
