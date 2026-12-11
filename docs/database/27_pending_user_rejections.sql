-- =============================================================================
-- Migración 27: Historial de Rechazos / Bajas de Solicitudes Pendientes
-- =============================================================================
-- Registra el motivo y la auditoría cuando Coordinación rechaza o da de baja
-- una cuenta/solicitud en rol 'Pending' desde el módulo TutorRoster.
-- Idempotente: segura para re-ejecutar en bases existentes y limpias.
-- =============================================================================
BEGIN;

CREATE TABLE IF NOT EXISTS tutoring_pending_user_rejections (
    id              uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id         uuid         NOT NULL REFERENCES users (id),
    email           varchar(254) NOT NULL,
    full_name       varchar(160) NOT NULL,
    reason          varchar(300) NOT NULL,
    rejected_at     timestamptz  NOT NULL DEFAULT CURRENT_TIMESTAMP,
    rejected_by     varchar(254) NOT NULL,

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

CREATE INDEX IF NOT EXISTS idx_pending_user_rejections_rejected_at
    ON tutoring_pending_user_rejections (rejected_at DESC)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_pending_user_rejections_updated_at ON tutoring_pending_user_rejections;
CREATE TRIGGER trg_pending_user_rejections_updated_at
    BEFORE UPDATE ON tutoring_pending_user_rejections
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

DROP TRIGGER IF EXISTS trg_audit_tutoring_pending_user_rejections ON tutoring_pending_user_rejections;
CREATE TRIGGER trg_audit_tutoring_pending_user_rejections
    AFTER INSERT OR UPDATE OR DELETE ON tutoring_pending_user_rejections
    FOR EACH ROW
    EXECUTE FUNCTION fn_audit_trigger();

COMMIT;
