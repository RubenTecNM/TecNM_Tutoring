-- =============================================================================
-- Migración 24: Catálogos Nativos de Tutorías (Base de Datos 100% Autónoma)
-- =============================================================================
-- Crea los catálogos institucionales propios dentro de `tecnm_tutoring`
-- (periodos académicos, carreras y asignaturas) con los 10 campos de auditoría,
-- triggers BEFORE UPDATE y triggers AFTER INSERT/UPDATE/DELETE, eliminando
-- cualquier dependencia de una base de datos externa.
-- =============================================================================
BEGIN;

-- 1. Catálogo de Periodos Académicos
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

-- 2. Catálogo de Carreras (TecNM Campus Monclova)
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

-- 3. Catálogo de Asignaturas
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

-- 4. Catálogo base institucional (idempotente)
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

-- 5. Actualizar fn_audit_trigger() para soportar PKs carrera_id y clave_materia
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

-- 6. Asociar triggers de auditoría a las nuevas tablas de catálogo
DO $$
DECLARE
    v_table text;
    v_trigger text;
    v_tables text[] := ARRAY[
        'tutoring_academic_periods',
        'tutoring_careers',
        'tutoring_subjects'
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
