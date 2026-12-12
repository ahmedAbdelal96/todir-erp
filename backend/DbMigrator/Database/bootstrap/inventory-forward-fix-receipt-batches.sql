CREATE TABLE IF NOT EXISTS business_inventory.receipt_batch (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    document_id uuid NOT NULL,
    request_hash char(64) NOT NULL,
    line_count integer NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,legal_entity_id,document_id),
    CHECK (line_count BETWEEN 1 AND 500)
);

CREATE TABLE IF NOT EXISTS business_inventory.receipt_batch_line (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    document_id uuid NOT NULL,
    line_id uuid NOT NULL,
    line_number integer NOT NULL,
    operation_id uuid NOT NULL,
    request_hash char(64) NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,legal_entity_id,document_id,line_id),
    UNIQUE (tenant_id,legal_entity_id,document_id,line_number),
    UNIQUE (tenant_id,legal_entity_id,operation_id),
    FOREIGN KEY (tenant_id,legal_entity_id,document_id)
        REFERENCES business_inventory.receipt_batch(tenant_id,legal_entity_id,document_id),
    FOREIGN KEY (tenant_id,legal_entity_id,operation_id)
        REFERENCES business_inventory.inventory_operation(tenant_id,legal_entity_id,id),
    CHECK (line_number>0)
);

CREATE INDEX IF NOT EXISTS ix_inventory_receipt_batch_created
    ON business_inventory.receipt_batch(tenant_id,legal_entity_id,created_at DESC,document_id DESC);

CREATE OR REPLACE FUNCTION business_inventory.prevent_receipt_batch_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Confirmed receipt batch evidence is immutable';
END;
$$;

DROP TRIGGER IF EXISTS tr_inventory_receipt_batch_immutable ON business_inventory.receipt_batch;
CREATE TRIGGER tr_inventory_receipt_batch_immutable
    BEFORE UPDATE OR DELETE ON business_inventory.receipt_batch
    FOR EACH ROW EXECUTE FUNCTION business_inventory.prevent_receipt_batch_mutation();
DROP TRIGGER IF EXISTS tr_inventory_receipt_batch_line_immutable ON business_inventory.receipt_batch_line;
CREATE TRIGGER tr_inventory_receipt_batch_line_immutable
    BEFORE UPDATE OR DELETE ON business_inventory.receipt_batch_line
    FOR EACH ROW EXECUTE FUNCTION business_inventory.prevent_receipt_batch_mutation();

ALTER TABLE business_inventory.receipt_batch ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.receipt_batch FORCE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.receipt_batch_line ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.receipt_batch_line FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation ON business_inventory.receipt_batch;
CREATE POLICY tenant_isolation ON business_inventory.receipt_batch
    USING (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS tenant_isolation ON business_inventory.receipt_batch_line;
CREATE POLICY tenant_isolation ON business_inventory.receipt_batch_line
    USING (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid);
GRANT SELECT,INSERT ON business_inventory.receipt_batch, business_inventory.receipt_batch_line TO erp_app;
