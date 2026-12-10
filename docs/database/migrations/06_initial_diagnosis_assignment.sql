-- Ejecutar en tecnm_tutoring después de 05_plan_trabajo_assignment.sql.
CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_diagnosis
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'DiagnosticoInicial';
