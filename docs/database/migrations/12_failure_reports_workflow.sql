-- Ejecutar en tecnm_tutoring para actualizar un volumen existente.
CREATE UNIQUE INDEX IF NOT EXISTS uq_failure_reports_active
    ON tutoring_failure_reports (docente_clave, clave_materia, grupo, periodo_id, reporting_month)
    WHERE is_deleted = false;
