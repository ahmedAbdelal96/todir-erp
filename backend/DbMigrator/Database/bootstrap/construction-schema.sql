CREATE SCHEMA IF NOT EXISTS business_construction AUTHORIZATION erp_owner;
REVOKE ALL ON SCHEMA business_construction FROM PUBLIC;
GRANT USAGE ON SCHEMA business_construction TO erp_app;

CREATE TABLE IF NOT EXISTS business_construction.construction_site (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    project_id uuid NOT NULL,
    site_code text NOT NULL,
    display_name text NOT NULL,
    state text NOT NULL DEFAULT 'Draft',
    created_by uuid NOT NULL,
    updated_by uuid NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, site_code),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    FOREIGN KEY (tenant_id, updated_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (site_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,39}$'),
    CHECK (length(btrim(display_name)) BETWEEN 2 AND 160),
    CHECK (state = 'Draft'),
    CHECK (version > 0)
);

-- project_id is an opaque reference. Its owner validates it through
-- IProjectReferenceReader; this schema deliberately has no cross-module FK.
CREATE TABLE IF NOT EXISTS business_construction.construction_site_operation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    site_id uuid NOT NULL,
    operation_id uuid NOT NULL,
    idempotency_key text NOT NULL,
    payload_hash char(64) NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_id),
    UNIQUE (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, site_id) REFERENCES business_construction.construction_site (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (length(btrim(idempotency_key)) BETWEEN 1 AND 200),
    CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);

CREATE INDEX IF NOT EXISTS ix_construction_site_scope
    ON business_construction.construction_site (tenant_id, legal_entity_id, site_code);

ALTER TABLE business_construction.construction_site ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_site FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.construction_site;
CREATE POLICY tenant_entity_scope ON business_construction.construction_site
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT ON business_construction.construction_site TO erp_app;

ALTER TABLE business_construction.construction_site_operation ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_site_operation FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.construction_site_operation;
CREATE POLICY tenant_entity_scope ON business_construction.construction_site_operation
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT ON business_construction.construction_site_operation TO erp_app;
