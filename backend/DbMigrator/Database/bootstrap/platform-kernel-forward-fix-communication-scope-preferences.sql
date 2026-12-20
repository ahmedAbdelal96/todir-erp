ALTER TABLE platform.communication_account
    ADD COLUMN IF NOT EXISTS legal_entity_id uuid,
    ADD COLUMN IF NOT EXISTS usage_module text,
    ADD COLUMN IF NOT EXISTS usage_key text;

DO $migration$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='platform.communication_account'::regclass AND conname='communication_account_entity_scope_fk') THEN
        ALTER TABLE platform.communication_account ADD CONSTRAINT communication_account_entity_scope_fk
            FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity(tenant_id,id);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='platform.communication_account'::regclass AND conname='communication_account_usage_scope_valid') THEN
        ALTER TABLE platform.communication_account ADD CONSTRAINT communication_account_usage_scope_valid
            CHECK ((legal_entity_id IS NULL AND usage_module IS NULL AND usage_key IS NULL) OR
                (legal_entity_id IS NOT NULL AND usage_module=lower(trim(usage_module)) AND length(usage_module) between 1 and 64
                    AND usage_key=lower(trim(usage_key)) AND length(usage_key) between 1 and 100));
    END IF;
END
$migration$;

CREATE INDEX IF NOT EXISTS ix_communication_account_usage_scope
    ON platform.communication_account(tenant_id,legal_entity_id,usage_module,usage_key,channel)
    WHERE enabled;

CREATE TABLE IF NOT EXISTS platform.notification_channel_preference (
    tenant_id uuid NOT NULL,
    membership_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    channel text NOT NULL,
    enabled boolean NOT NULL DEFAULT false,
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id,membership_id,legal_entity_id,channel),
    FOREIGN KEY (tenant_id,membership_id) REFERENCES platform.membership(tenant_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id) REFERENCES platform.legal_entity(tenant_id,id),
    CHECK (channel IN ('Email','WhatsApp'))
);
ALTER TABLE platform.notification_channel_preference ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.notification_channel_preference FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS notification_channel_preference_tenant_isolation ON platform.notification_channel_preference;
CREATE POLICY notification_channel_preference_tenant_isolation ON platform.notification_channel_preference
    USING (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
REVOKE ALL PRIVILEGES ON TABLE platform.notification_channel_preference FROM erp_app;
GRANT SELECT,INSERT,UPDATE ON platform.notification_channel_preference TO erp_app;

ALTER TABLE platform.communication_outbound_operation
    ADD COLUMN IF NOT EXISTS legal_entity_id uuid,
    ADD COLUMN IF NOT EXISTS usage_module text,
    ADD COLUMN IF NOT EXISTS usage_key text,
    ADD COLUMN IF NOT EXISTS notification_id uuid,
    ADD COLUMN IF NOT EXISTS recipient_membership_id uuid;

DO $migration$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='platform.communication_outbound_operation'::regclass AND conname='communication_operation_entity_scope_fk') THEN
        ALTER TABLE platform.communication_outbound_operation ADD CONSTRAINT communication_operation_entity_scope_fk
            FOREIGN KEY (tenant_id,legal_entity_id) REFERENCES platform.legal_entity(tenant_id,id);
    END IF;
END
$migration$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_communication_notification_recipient_channel
    ON platform.communication_outbound_operation(tenant_id,notification_id,recipient_membership_id,channel)
    WHERE notification_id IS NOT NULL AND recipient_membership_id IS NOT NULL;
