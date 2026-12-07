BEGIN;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM tutoring_group_assignments
        WHERE is_deleted = false
        GROUP BY periodo_id, docente_clave
        HAVING count(*) > 1
    ) THEN
        RAISE EXCEPTION 'Hay tutores con varios grupos activos en un periodo. Corrige las asignaciones en el padrón antes de aplicar esta migración.';
    END IF;
END $$;

DROP INDEX IF EXISTS uq_tutor_group_assignments_active;

CREATE UNIQUE INDEX uq_tutor_group_assignments_active
    ON tutoring_group_assignments (periodo_id, docente_clave)
    WHERE is_deleted = false;

COMMIT;
