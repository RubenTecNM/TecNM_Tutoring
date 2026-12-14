-- =============================================================================
-- Migración 26: Permitir rol 'Pending' en users (ck_users_role)
-- =============================================================================
-- Actualiza la restricción CHECK `ck_users_role` en `users` para aceptar
-- ('Admin', 'User', 'Pending'), permitiendo el alta automática de usuarios
-- autenticados vía TecNM_LoginControl que aún están pendientes de asignación
-- por Coordinación en el módulo TutorRoster.
-- Idempotente: segura para re-ejecutar en bases existentes y limpias.
-- =============================================================================
BEGIN;

ALTER TABLE users DROP CONSTRAINT IF EXISTS ck_users_role;
ALTER TABLE users ADD CONSTRAINT ck_users_role CHECK (role IN ('Admin', 'User', 'Pending'));

COMMIT;
