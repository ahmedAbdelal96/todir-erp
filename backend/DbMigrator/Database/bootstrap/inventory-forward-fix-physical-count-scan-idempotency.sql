CREATE TABLE IF NOT EXISTS business_inventory.physical_count_scan_command (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    count_id uuid NOT NULL,
    line_id uuid NOT NULL,
    command_id varchar(200) NOT NULL,
    request_hash char(64) NOT NULL,
    scan_code varchar(160) NOT NULL,
    quantity numeric(20,6) NOT NULL CHECK (quantity > 0),
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, count_id, command_id),
    FOREIGN KEY (tenant_id, legal_entity_id, count_id)
        REFERENCES business_inventory.physical_count (tenant_id, legal_entity_id, id),
    CHECK (request_hash ~ '^[0-9a-f]{64}$')
);

CREATE INDEX IF NOT EXISTS physical_count_scan_command_lookup_idx
    ON business_inventory.physical_count_scan_command (tenant_id, legal_entity_id, count_id, command_id);

GRANT SELECT, INSERT, UPDATE, DELETE
    ON business_inventory.physical_count_scan_command TO erp_app;

ALTER TABLE business_inventory.physical_count_scan_command ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.physical_count_scan_command FORCE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS tenant_isolation ON business_inventory.physical_count_scan_command;
CREATE POLICY tenant_isolation ON business_inventory.physical_count_scan_command
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
