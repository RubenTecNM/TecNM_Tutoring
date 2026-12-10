-- Ejecutar en tecnm_tutoring después de 06_initial_diagnosis_assignment.sql.
CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_monthly
    ON tutoring_deliverables (docente_clave, periodo_id, reporting_month)
    WHERE is_deleted = false AND report_type = 'Asistencia';
