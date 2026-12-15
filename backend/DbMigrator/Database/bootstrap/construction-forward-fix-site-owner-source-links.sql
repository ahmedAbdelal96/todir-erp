CREATE TABLE IF NOT EXISTS business_construction.construction_site_owner_source_link (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    site_id uuid NOT NULL,
    project_id uuid NOT NULL,
    source_module text NOT NULL,
    source_type text NOT NULL,
    source_id uuid NOT NULL,
    idempotency_key text NOT NULL,
    payload_hash char(64) NOT NULL,
    linked_by uuid NOT NULL,
    linked_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, source_module, source_type, source_id),
    UNIQUE (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id, site_id)
        REFERENCES business_construction.construction_site (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, linked_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (source_module IN ('expenses','payments','purchasing','inventory','invoicing')),
    CHECK (source_type ~ '^[a-z][a-z0-9-]{1,39}$'),
    CHECK (length(btrim(idempotency_key)) BETWEEN 1 AND 200),
    CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);

CREATE INDEX IF NOT EXISTS ix_construction_site_owner_source_site
    ON business_construction.construction_site_owner_source_link
        (tenant_id, legal_entity_id, site_id, linked_at DESC, id);

ALTER TABLE business_construction.construction_site_owner_source_link ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_site_owner_source_link FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.construction_site_owner_source_link;
CREATE POLICY tenant_entity_scope ON business_construction.construction_site_owner_source_link
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT ON business_construction.construction_site_owner_source_link TO erp_app;
