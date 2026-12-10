-- =============================================================================
-- Migración 25: Padrón Maestro de Alumnos (tutoring_students)
-- =============================================================================
-- Crea la tabla maestra propia de alumnos dentro de `tecnm_tutoring` con PK
-- `matricula`, FK opcional hacia `tutoring_careers(carrera_id)`, los 10 campos
-- estándar de auditoría/soft delete y sus triggers (BEFORE UPDATE + AFTER I/U/D).
-- También respalda el historial al cambiar de semestre o tutor entre periodos,
-- manteniendo intactas `tutoring_group_assignments` y `tutoring_group_students`.
-- =============================================================================
BEGIN;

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

-- Actualizar fn_audit_trigger() para capturar `matricula` como record_id en tutoring_students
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

DROP TRIGGER IF EXISTS trg_audit_tutoring_students ON tutoring_students;
CREATE TRIGGER trg_audit_tutoring_students
    AFTER INSERT OR UPDATE OR DELETE ON tutoring_students
    FOR EACH ROW
    EXECUTE FUNCTION fn_audit_trigger();

-- Backfill idempotente desde listas de grupo ya existentes (si hay datos previos)
INSERT INTO tutoring_students (matricula, nombre, apellidos, sexo, carrera_id, semestre, estatus, created_by, created_ip)
SELECT DISTINCT ON (UPPER(TRIM(gs.matricula)))
    UPPER(TRIM(gs.matricula)) AS matricula,
    LEFT(TRIM(gs.full_name), 120) AS nombre,
    '' AS apellidos,
    gs.sex,
    CASE WHEN c.carrera_id IS NOT NULL THEN ga.carrera_id ELSE NULL END AS carrera_id,
    ga.semestre,
    'Activo' AS estatus,
    gs.created_by,
    gs.created_ip
FROM tutoring_group_students gs
JOIN tutoring_group_assignments ga ON ga.id = gs.assignment_id
LEFT JOIN tutoring_careers c ON c.carrera_id = ga.carrera_id
WHERE gs.is_deleted = false AND ga.is_deleted = false
ORDER BY UPPER(TRIM(gs.matricula)), ga.periodo_id DESC, gs.created_at DESC
ON CONFLICT (matricula) DO NOTHING;

COMMIT;
