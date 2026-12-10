BEGIN;

CREATE TABLE IF NOT EXISTS tutoring_deliverable_photo_evidence (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    deliverable_id uuid NOT NULL REFERENCES tutoring_deliverables (id),
    file_name varchar(255) NOT NULL,
    content_type varchar(16) NOT NULL CHECK (content_type IN ('image/jpeg', 'image/png', 'image/webp')),
    content_hash varchar(64) NOT NULL,
    content bytea NOT NULL CHECK (octet_length(content) BETWEEN 1 AND 5242880),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by varchar(254) NOT NULL,
    created_ip varchar(45) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(254) NULL,
    updated_ip varchar(45) NULL,
    is_deleted boolean NOT NULL DEFAULT false,
    deleted_at timestamptz NULL,
    deleted_by varchar(254) NULL,
    deleted_ip varchar(45) NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_deliverable_photo_evidence_content
    ON tutoring_deliverable_photo_evidence (deliverable_id, content_hash)
    WHERE is_deleted = false;

DROP TRIGGER IF EXISTS trg_deliverable_photo_evidence_updated_at ON tutoring_deliverable_photo_evidence;
CREATE TRIGGER trg_deliverable_photo_evidence_updated_at
    BEFORE UPDATE ON tutoring_deliverable_photo_evidence
    FOR EACH ROW
    EXECUTE FUNCTION update_updated_at_column();

COMMIT;
