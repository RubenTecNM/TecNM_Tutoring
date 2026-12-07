-- =============================================================================
-- Migración 21: Bitácora Activa de Auditoría (IFF-1026)
-- =============================================================================
-- Crea `tutoring_audit_log`, la función genérica `fn_audit_trigger()` y los
-- triggers AFTER INSERT/UPDATE/DELETE en todas las entidades críticas.
-- Idempotente: segura para re-ejecutar en bases existentes y en instalaciones
-- limpias (integrada también al final de 02_tutoring.sql).
-- =============================================================================

BEGIN;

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
        -- Excluir secretos y binarios pesados de la bitácora JSONB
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
        -- Ignorar updates sin cambios reales (excepto marca de tiempo técnica)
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
        'unknown'
    );

    -- Prioridad de actor: variable de sesión -> columnas de auditoría JWT -> rol PostgreSQL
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
        table_name,
        record_id,
        action,
        actor,
        changed_at,
        old_data,
        new_data,
        changed_fields
    )
    VALUES (
        TG_TABLE_NAME,
        v_record_id,
        TG_OP,
        v_actor,
        NOW(),
        v_old,
        v_new,
        v_changed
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
