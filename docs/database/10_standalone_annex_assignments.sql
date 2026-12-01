-- Ejecutar en tecnm_tutoring para actualizar un volumen existente.
CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_annex
    ON tutoring_deliverables (docente_clave, periodo_id, report_type, reporting_month)
    WHERE is_deleted = false AND report_type IN ('Anexo14', 'Anexo15', 'Anexo19AMensual');
