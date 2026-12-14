ALTER TABLE platform.industry_profile_apply
    ADD COLUMN IF NOT EXISTS expected_preview_fingerprint text NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS request_json jsonb NOT NULL DEFAULT '{}'::jsonb;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'platform.industry_profile_apply'::regclass
          AND conname = 'ck_industry_profile_apply_request_json_object'
    ) THEN
        ALTER TABLE platform.industry_profile_apply
            ADD CONSTRAINT ck_industry_profile_apply_request_json_object
            CHECK (jsonb_typeof(request_json) = 'object');
    END IF;
END $$;
