-- Ejecutar en tecnm_tutoring después de 04_plan_trabajo_capture.sql.
BEGIN;
ALTER TABLE tutoring_deliverables
    ADD COLUMN IF NOT EXISTS reviewed_at timestamptz,
    ADD COLUMN IF NOT EXISTS reviewed_by varchar(254),
    ADD COLUMN IF NOT EXISTS reviewed_ip varchar(45);

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_plan
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'PlanTrabajo';
COMMIT;
