BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS users (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    external_id uuid NULL,
    username varchar(254) NOT NULL,
    email varchar(254) NOT NULL,
    password varchar(512) NULL,
    name varchar(160) NOT NULL,
    role varchar(16) NOT NULL,
    docente_clave varchar(5) NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT uq_users_username UNIQUE (username),
    CONSTRAINT uq_users_email UNIQUE (email),
    CONSTRAINT ck_users_role CHECK (role IN ('Admin', 'User', 'Pending'))
);

-- Llave lógica -> tecnm_main.docentes.clave (sin FK: BD distinta). NULL = no es docente.
ALTER TABLE users ADD COLUMN IF NOT EXISTS external_id uuid NULL;
ALTER TABLE users ADD COLUMN IF NOT EXISTS docente_clave varchar(5) NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_users_external_id ON users (external_id) WHERE external_id IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_users_docente_clave ON users (docente_clave) WHERE docente_clave IS NOT NULL;

COMMIT;
