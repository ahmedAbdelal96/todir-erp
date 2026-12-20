ALTER TABLE platform.communication_outbound_operation
    ADD COLUMN IF NOT EXISTS dispatch_state text NOT NULL DEFAULT 'Idle';

ALTER TABLE platform.communication_outbound_operation
    ADD COLUMN IF NOT EXISTS dispatch_lease_until timestamptz;

DO $migration$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'platform.communication_outbound_operation'::regclass
          AND conname = 'communication_outbound_dispatch_state_valid'
    ) THEN
        ALTER TABLE platform.communication_outbound_operation
            ADD CONSTRAINT communication_outbound_dispatch_state_valid
            CHECK (dispatch_state IN ('Idle', 'Leased', 'ExternalAttempted', 'Completed'));
    END IF;
END
$migration$;

CREATE INDEX IF NOT EXISTS ix_communication_outbound_expired_dispatch
    ON platform.communication_outbound_operation (tenant_id, dispatch_lease_until)
    WHERE status = 'Pending' AND dispatch_state IN ('Leased', 'ExternalAttempted');
