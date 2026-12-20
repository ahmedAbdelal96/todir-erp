CREATE TABLE IF NOT EXISTS platform.notification_device (
    tenant_id uuid NOT NULL,
    device_id uuid NOT NULL,
    identity_id uuid NOT NULL,
    membership_id uuid NOT NULL,
    mobile_session_id uuid NOT NULL,
    platform text NOT NULL,
    token_ciphertext bytea NOT NULL,
    token_fingerprint bytea NOT NULL,
    language text NOT NULL,
    registered_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    revoked_at timestamptz,
    PRIMARY KEY (tenant_id, device_id),
    FOREIGN KEY (tenant_id, membership_id) REFERENCES platform.membership(tenant_id, id),
    CHECK (platform IN ('Android', 'iOS')),
    CHECK (language IN ('ar', 'en')),
    CHECK (octet_length(token_fingerprint) = 32),
    CHECK (octet_length(token_ciphertext) > 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_notification_device_active_token
    ON platform.notification_device (tenant_id, token_fingerprint)
    WHERE revoked_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_notification_device_membership
    ON platform.notification_device (tenant_id, membership_id, updated_at DESC)
    WHERE revoked_at IS NULL;

ALTER TABLE platform.notification_device ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.notification_device FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS notification_device_tenant_isolation ON platform.notification_device;
CREATE POLICY notification_device_tenant_isolation ON platform.notification_device
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
REVOKE ALL PRIVILEGES ON TABLE platform.notification_device FROM erp_app;
GRANT SELECT, INSERT, UPDATE ON platform.notification_device TO erp_app;
