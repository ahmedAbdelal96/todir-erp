CREATE TABLE IF NOT EXISTS business_inventory.inventory_transfer_document (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    source_warehouse_id uuid NOT NULL,
    source_location_id uuid NOT NULL,
    destination_warehouse_id uuid NOT NULL,
    destination_location_id uuid NOT NULL,
    transfer_mode varchar(12) NOT NULL CHECK (transfer_mode IN ('Instant','InTransit')),
    status varchar(24) NOT NULL CHECK (status IN ('Draft','PartiallyShipped','Shipped','PartiallyReceived','Received')),
    idempotency_key varchar(200) NOT NULL,
    request_hash char(64) NOT NULL CHECK (request_hash ~ '^[0-9a-f]{64}$'),
    actor_id uuid NOT NULL,
    operational_date date NOT NULL,
    posting_date date NOT NULL CHECK (posting_date >= operational_date),
    created_at timestamptz NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id, source_warehouse_id, source_location_id)
        REFERENCES business_inventory.location (tenant_id, legal_entity_id, warehouse_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, destination_warehouse_id, destination_location_id)
        REFERENCES business_inventory.location (tenant_id, legal_entity_id, warehouse_id, id)
);

CREATE TABLE IF NOT EXISTS business_inventory.inventory_transfer_document_line (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    document_id uuid NOT NULL,
    line_number integer NOT NULL CHECK (line_number > 0),
    transfer_id uuid NOT NULL,
    product_variant_id uuid NOT NULL,
    requested_quantity numeric(20,6) NOT NULL CHECK (requested_quantity > 0),
    shipped_quantity numeric(20,6) NOT NULL DEFAULT 0 CHECK (shipped_quantity >= 0),
    received_quantity numeric(20,6) NOT NULL DEFAULT 0 CHECK (received_quantity >= 0),
    status varchar(24) NOT NULL CHECK (status IN ('Draft','Shipped','PartiallyReceived','Received')),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, document_id, line_number),
    UNIQUE (tenant_id, legal_entity_id, document_id, transfer_id),
    FOREIGN KEY (tenant_id, legal_entity_id, document_id)
        REFERENCES business_inventory.inventory_transfer_document (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, transfer_id)
        REFERENCES business_inventory.inventory_transfer (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, product_variant_id)
        REFERENCES business_inventory.product_inventory_profile (tenant_id, legal_entity_id, product_variant_id),
    CHECK (shipped_quantity <= requested_quantity AND received_quantity <= shipped_quantity)
);

CREATE INDEX IF NOT EXISTS inventory_transfer_document_status_idx
    ON business_inventory.inventory_transfer_document (tenant_id, legal_entity_id, status, created_at, id);
CREATE INDEX IF NOT EXISTS inventory_transfer_document_line_document_idx
    ON business_inventory.inventory_transfer_document_line (tenant_id, legal_entity_id, document_id, line_number);

GRANT SELECT, INSERT, UPDATE, DELETE ON business_inventory.inventory_transfer_document TO erp_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON business_inventory.inventory_transfer_document_line TO erp_app;

ALTER TABLE business_inventory.inventory_transfer_document ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.inventory_transfer_document FORCE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.inventory_transfer_document_line ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.inventory_transfer_document_line FORCE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS tenant_isolation ON business_inventory.inventory_transfer_document;
CREATE POLICY tenant_isolation ON business_inventory.inventory_transfer_document
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
DROP POLICY IF EXISTS tenant_isolation ON business_inventory.inventory_transfer_document_line;
CREATE POLICY tenant_isolation ON business_inventory.inventory_transfer_document_line
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
