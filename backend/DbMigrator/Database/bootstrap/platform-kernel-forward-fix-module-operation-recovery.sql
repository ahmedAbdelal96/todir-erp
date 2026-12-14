-- Durable lifecycle recovery state. Existing operations remain authoritative;
-- new attempts are fenced by lease_epoch and carry a request fingerprint.
ALTER TABLE platform.module_operation
    ADD COLUMN IF NOT EXISTS lease_epoch bigint NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS request_hash text NOT NULL DEFAULT '',
    ADD COLUMN IF NOT EXISTS expected_entitlement_version bigint;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'platform.module_operation'::regclass
          AND conname = 'module_operation_lease_epoch_check'
    ) THEN
        ALTER TABLE platform.module_operation
            ADD CONSTRAINT module_operation_lease_epoch_check CHECK (lease_epoch >= 0) NOT VALID;
    END IF;
END $$;

ALTER TABLE platform.module_operation
    VALIDATE CONSTRAINT module_operation_lease_epoch_check;
