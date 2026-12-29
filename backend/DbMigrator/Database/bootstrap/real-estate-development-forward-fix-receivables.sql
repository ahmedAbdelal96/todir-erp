CREATE TABLE business_real_estate.issued_obligation (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    contract_id uuid NOT NULL,
    revision integer NOT NULL,
    sequence_no integer NOT NULL CHECK (sequence_no > 0),
    invoice_id uuid NOT NULL,
    open_item_id uuid NOT NULL,
    buyer_id uuid NOT NULL,
    evidence text NOT NULL CHECK (length(trim(evidence)) BETWEEN 1 AND 500),
    operation_key text NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, contract_id, revision, sequence_no),
    UNIQUE (tenant_id, legal_entity_id, open_item_id),
    UNIQUE (tenant_id, legal_entity_id, operation_key),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, contract_id, revision) REFERENCES business_real_estate.sale_contract_revision(tenant_id, contract_id, revision)
);
ALTER TABLE business_real_estate.issued_obligation ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_real_estate.issued_obligation FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_entity_scope ON business_real_estate.issued_obligation USING (
    tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid AND
    legal_entity_id = nullif(current_setting('app.legal_entity_id',true),'')::uuid
);
REVOKE UPDATE, DELETE, TRUNCATE ON business_real_estate.issued_obligation FROM erp_app;
GRANT SELECT, INSERT ON business_real_estate.issued_obligation TO erp_app;
