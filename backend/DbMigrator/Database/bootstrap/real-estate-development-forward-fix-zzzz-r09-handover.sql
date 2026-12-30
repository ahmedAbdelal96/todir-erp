CREATE TABLE business_real_estate.handover_event (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    contract_id uuid NOT NULL,
    contract_revision integer NOT NULL,
    property_right_id uuid NOT NULL,
    event_kind text NOT NULL CHECK (event_kind IN ('AppointmentScheduled','AppointmentCancelled','KeysDelivered','KeysReturned','ClearanceRecorded','DefectReported','InspectionDeclined')),
    occurred_on date NOT NULL,
    appointment_on date,
    recipient_party_id uuid,
    authority_reference text,
    checklist_reference text,
    evidence_reference text NOT NULL CHECK (length(trim(evidence_reference)) BETWEEN 1 AND 500),
    support_case_id uuid,
    actor_id uuid NOT NULL,
    operation_key text NOT NULL,
    request_hash text NOT NULL,
    project_state text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id,legal_entity_id,id),
    UNIQUE (tenant_id,legal_entity_id,operation_key),
    FOREIGN KEY (tenant_id,legal_entity_id,contract_id)
        REFERENCES business_real_estate.sale_contract(tenant_id,legal_entity_id,id)
);
CREATE INDEX ix_re_handover_contract ON business_real_estate.handover_event
    (tenant_id,legal_entity_id,contract_id,created_at,id);
ALTER TABLE business_real_estate.handover_event ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_real_estate.handover_event FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_scope ON business_real_estate.handover_event USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND
     legal_entity_id=nullif(current_setting('app.legal_entity_id',true),'')::uuid);
GRANT SELECT,INSERT ON business_real_estate.handover_event TO erp_app;
