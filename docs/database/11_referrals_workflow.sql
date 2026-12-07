BEGIN;
ALTER TABLE tutoring_referrals
    ADD COLUMN IF NOT EXISTS request_id uuid,
    ADD COLUMN IF NOT EXISTS detected_by_teacher_name varchar(160),
    ADD COLUMN IF NOT EXISTS coordinator_notes text,
    DROP CONSTRAINT IF EXISTS chk_referrals_source,
    DROP CONSTRAINT IF EXISTS chk_referrals_area,
    DROP CONSTRAINT IF EXISTS chk_referrals_reason,
    DROP CONSTRAINT IF EXISTS chk_referrals_status;

ALTER TABLE tutoring_referrals DISABLE TRIGGER trg_tutoring_referrals_updated_at;
UPDATE tutoring_referrals SET detection_source = 'Docente' WHERE detection_source = 'Maestro';
UPDATE tutoring_referrals SET status = 'Read' WHERE status = 'InTracking';
UPDATE tutoring_referrals SET status = 'Attended' WHERE status = 'Resolved';
ALTER TABLE tutoring_referrals ENABLE TRIGGER trg_tutoring_referrals_updated_at;

ALTER TABLE tutoring_referrals
    ALTER COLUMN status SET DEFAULT 'Sent',
    ADD CONSTRAINT chk_referrals_source CHECK (detection_source IN ('Tutor', 'Docente')),
    ADD CONSTRAINT chk_referrals_area CHECK (support_area IN ('Psychology', 'SocialWork', 'Nursing', 'Tutoring', 'Performance', 'Academic')),
    ADD CONSTRAINT chk_referrals_reason CHECK (referral_reason IN ('Academic', 'Emotional', 'Personal', 'Discipline', 'Health', 'Socioeconomic')),
    ADD CONSTRAINT chk_referrals_status CHECK (status IN ('Sent', 'Received', 'Read', 'Unread', 'Attended', 'Unattended'));

CREATE UNIQUE INDEX IF NOT EXISTS uq_referrals_active
    ON tutoring_referrals (matricula, periodo_id, support_area)
    WHERE is_deleted = false AND status <> 'Attended';
CREATE UNIQUE INDEX IF NOT EXISTS uq_referrals_request
    ON tutoring_referrals (tutor_clave, request_id)
    WHERE request_id IS NOT NULL;
COMMIT;
