CREATE TABLE business_analysis.analysis_inventory_run_intent (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    idempotency_key text NOT NULL,
    run_id uuid NOT NULL,
    request_hash char(64) NOT NULL,
    requested_by uuid NOT NULL,
    requested_by_membership uuid NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id, run_id)
        REFERENCES business_analysis.analysis_run(tenant_id, legal_entity_id, id)
        ON DELETE CASCADE,
    CHECK (length(btrim(idempotency_key)) BETWEEN 1 AND 200)
);

INSERT INTO business_analysis.analysis_inventory_run_intent(
    tenant_id, legal_entity_id, idempotency_key, run_id, request_hash,
    requested_by, requested_by_membership, created_at)
SELECT r.tenant_id, r.legal_entity_id, r.idempotency_key, r.id, r.request_hash,
       r.requested_by, r.requested_by_membership, r.requested_at
FROM business_analysis.analysis_run r
JOIN business_analysis.analysis_definition d
  ON d.tenant_id = r.tenant_id AND d.id = r.definition_id
WHERE d.code = 'inventory-intelligence';

CREATE INDEX ix_analysis_inventory_run_intent_run
    ON business_analysis.analysis_inventory_run_intent(tenant_id, legal_entity_id, run_id);

ALTER TABLE business_analysis.analysis_inventory_run_intent ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_inventory_run_intent FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON business_analysis.analysis_inventory_run_intent
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
GRANT SELECT, INSERT ON business_analysis.analysis_inventory_run_intent TO erp_app;
