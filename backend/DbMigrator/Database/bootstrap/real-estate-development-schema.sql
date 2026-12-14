CREATE SCHEMA IF NOT EXISTS business_real_estate AUTHORIZATION erp_owner;
REVOKE ALL ON SCHEMA business_real_estate FROM PUBLIC;
GRANT USAGE ON SCHEMA business_real_estate TO erp_app;

CREATE TABLE IF NOT EXISTS business_real_estate.development_identity (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_code text NOT NULL,
    display_name text NOT NULL,
    state text NOT NULL DEFAULT 'Draft',
    created_by uuid NOT NULL,
    updated_by uuid NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_code),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    FOREIGN KEY (tenant_id, updated_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (length(btrim(display_name)) BETWEEN 2 AND 160),
    CHECK (development_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,39}$'),
    CHECK (state = 'Draft'),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.development_identity_operation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    identity_id uuid NOT NULL,
    operation_id uuid NOT NULL,
    idempotency_key text NOT NULL,
    payload_hash char(64) NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_id),
    UNIQUE (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, identity_id) REFERENCES business_real_estate.development_identity (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (length(btrim(idempotency_key)) BETWEEN 1 AND 200),
    CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);

CREATE INDEX IF NOT EXISTS ix_real_estate_development_identity_scope
    ON business_real_estate.development_identity (tenant_id, legal_entity_id, updated_at DESC);

ALTER TABLE business_real_estate.development_identity ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_real_estate.development_identity FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_real_estate.development_identity;
CREATE POLICY tenant_entity_scope ON business_real_estate.development_identity
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT, UPDATE ON business_real_estate.development_identity TO erp_app;

ALTER TABLE business_real_estate.development_identity_operation ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_real_estate.development_identity_operation FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_real_estate.development_identity_operation;
CREATE POLICY tenant_entity_scope ON business_real_estate.development_identity_operation
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT ON business_real_estate.development_identity_operation TO erp_app;
