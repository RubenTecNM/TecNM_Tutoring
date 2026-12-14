-- =============================================================================
-- Migración 28: Nombre estructurado (3 columnas) y recursamiento en alumnos
-- =============================================================================
-- Agrega first_names, paternal_last_name, maternal_last_name e
-- is_repeating_semester a `tutoring_group_students` para captura estructurada
-- sin depender de `sex`, manteniendo `full_name` en formato canónico
-- "Apellido Paterno Apellido Materno Nombre(s)" para reportes y prellenado.
-- Idempotente: segura para re-ejecutar en bases existentes y limpias.
-- =============================================================================
BEGIN;

ALTER TABLE tutoring_group_students
    ADD COLUMN IF NOT EXISTS first_names           varchar(120) NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS paternal_last_name    varchar(80)  NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS maternal_last_name    varchar(80)  NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS is_repeating_semester boolean      NOT NULL DEFAULT false;

-- Backfill idempotente para registros previos que solo tenían full_name
-- (asume formato "ApellidoPaterno ApellidoMaterno Nombre(s)" cuando tiene >= 3 tokens)
UPDATE tutoring_group_students
SET
    paternal_last_name = CASE
        WHEN array_length(regexp_split_to_array(TRIM(full_name), '\s+'), 1) >= 3
            THEN LEFT((regexp_split_to_array(TRIM(full_name), '\s+'))[1], 80)
        WHEN array_length(regexp_split_to_array(TRIM(full_name), '\s+'), 1) = 2
            THEN LEFT((regexp_split_to_array(TRIM(full_name), '\s+'))[2], 80)
        ELSE ''
    END,
    maternal_last_name = CASE
        WHEN array_length(regexp_split_to_array(TRIM(full_name), '\s+'), 1) >= 3
            THEN LEFT((regexp_split_to_array(TRIM(full_name), '\s+'))[2], 80)
        ELSE ''
    END,
    first_names = CASE
        WHEN array_length(regexp_split_to_array(TRIM(full_name), '\s+'), 1) >= 3
            THEN LEFT(array_to_string((regexp_split_to_array(TRIM(full_name), '\s+'))[3:], ' '), 120)
        ELSE LEFT((regexp_split_to_array(TRIM(full_name), '\s+'))[1], 120)
    END
WHERE TRIM(first_names) = ''
  AND TRIM(paternal_last_name) = ''
  AND TRIM(maternal_last_name) = ''
  AND TRIM(full_name) <> '';

COMMIT;
