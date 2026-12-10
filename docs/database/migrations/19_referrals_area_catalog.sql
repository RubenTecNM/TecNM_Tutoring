ALTER TABLE tutoring_referrals
    DROP CONSTRAINT IF EXISTS chk_referrals_area;

ALTER TABLE tutoring_referrals
    ADD CONSTRAINT chk_referrals_area CHECK (
        support_area IN (
            'Psychology',
            'SocialWork',
            'Nursing',
            'Tutoring',
            'Performance',
            'Academic',
            'Sports',
            'MaintenanceScholarship',
            'TransportScholarship',
            'FoodScholarship'
        )
    );
