CREATE TABLE business_real_estate.contract_amendment (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    contract_id uuid NOT NULL,
    id uuid NOT NULL,
    prior_revision integer NOT NULL,
    result_revision integer NOT NULL,
    kind text NOT NULL CHECK (kind IN ('Reschedule','EarlySettlement','Assignment','Swap','Cancellation','Termination','Release','Refund')),
    state text NOT NULL CHECK (state IN ('CommercialRevision','PendingReview','Restricted')),
    effective_on date NOT NULL,
    operation_key text NOT NULL,
    request_hash text NOT NULL,
    snapshot jsonb NOT NULL CHECK (jsonb_typeof(snapshot)='object'),
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id,legal_entity_id,id),
    UNIQUE (tenant_id,legal_entity_id,operation_key),
    FOREIGN KEY (tenant_id,legal_entity_id,contract_id) REFERENCES business_real_estate.sale_contract(tenant_id,legal_entity_id,id),
    FOREIGN KEY (tenant_id,contract_id,prior_revision) REFERENCES business_real_estate.sale_contract_revision(tenant_id,contract_id,revision),
    FOREIGN KEY (tenant_id,contract_id,result_revision) REFERENCES business_real_estate.sale_contract_revision(tenant_id,contract_id,revision),
    CHECK (result_revision=prior_revision + CASE WHEN state='CommercialRevision' THEN 1 ELSE 0 END)
);
CREATE INDEX contract_amendment_history ON business_real_estate.contract_amendment
    (tenant_id,legal_entity_id,contract_id,created_at DESC,id);
CREATE UNIQUE INDEX issued_obligation_identity ON business_real_estate.issued_obligation
    (tenant_id,legal_entity_id,contract_id,sequence_no);
CREATE UNIQUE INDEX schedule_event_identity ON business_real_estate.schedule_event
    (tenant_id,legal_entity_id,contract_id,sequence_no);
ALTER TABLE business_real_estate.contract_amendment ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_real_estate.contract_amendment FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_entity_scope ON business_real_estate.contract_amendment USING (
    tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND
    legal_entity_id=nullif(current_setting('app.legal_entity_id',true),'')::uuid);
REVOKE UPDATE, DELETE, TRUNCATE ON business_real_estate.contract_amendment FROM erp_app;
GRANT SELECT, INSERT ON business_real_estate.contract_amendment TO erp_app;
