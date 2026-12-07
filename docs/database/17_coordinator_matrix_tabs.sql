BEGIN;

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

COMMIT;
