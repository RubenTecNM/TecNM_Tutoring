-- Ejecutar en tecnm_tutoring para actualizar un volumen existente.
CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverables_active_final
    ON tutoring_deliverables (docente_clave, periodo_id)
    WHERE is_deleted = false AND report_type = 'Anexo19Final';
