-- =============================================================================
-- Migración 30: Rol Reviewer, Flujo Verificación -> Firma y Firmas Digitales
-- =============================================================================
-- 1. Amplía ck_users_role para permitir el rol 'Reviewer' (Revisor(a) Trabajo Social).
-- 2. Agrega almacenamiento de firma digital (PNG/JPEG/WEBP, máx. 2 MB) en `users`
--    para Tutor (`User`) y Coordinadora (`Admin`).
-- 3. Agrega trazabilidad de verificación ("luz verde" de Revisor) y autorización/firma
--    de Coordinación en `tutoring_deliverables`.
-- Idempotente: segura para re-ejecutar en bases existentes y limpias.
-- =============================================================================
BEGIN;

ALTER TABLE users DROP CONSTRAINT IF EXISTS ck_users_role;
ALTER TABLE users
    ADD CONSTRAINT ck_users_role CHECK (role IN ('Admin', 'User', 'Reviewer', 'Pending'));

ALTER TABLE users
    ADD COLUMN IF NOT EXISTS signature_image        bytea       NULL,
    ADD COLUMN IF NOT EXISTS signature_content_type varchar(32) NULL,
    ADD COLUMN IF NOT EXISTS signature_updated_at   timestamptz NULL;

ALTER TABLE users DROP CONSTRAINT IF EXISTS ck_users_signature_size;
ALTER TABLE users
    ADD CONSTRAINT ck_users_signature_size
        CHECK (signature_image IS NULL OR octet_length(signature_image) BETWEEN 1 AND 2097152);

ALTER TABLE users DROP CONSTRAINT IF EXISTS ck_users_signature_content_type;
ALTER TABLE users
    ADD CONSTRAINT ck_users_signature_content_type
        CHECK (signature_content_type IS NULL OR signature_content_type IN ('image/png', 'image/jpeg', 'image/webp'));

ALTER TABLE tutoring_deliverables
    ADD COLUMN IF NOT EXISTS verified_at            timestamptz  NULL,
    ADD COLUMN IF NOT EXISTS verified_by            varchar(254) NULL,
    ADD COLUMN IF NOT EXISTS verified_ip            varchar(45)  NULL,
    ADD COLUMN IF NOT EXISTS verification_notes     text         NULL,
    ADD COLUMN IF NOT EXISTS coordinator_signed_at  timestamptz  NULL,
    ADD COLUMN IF NOT EXISTS coordinator_signed_by  varchar(254) NULL,
    ADD COLUMN IF NOT EXISTS coordinator_signed_ip  varchar(45)  NULL;

COMMIT;
