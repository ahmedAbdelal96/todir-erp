CREATE TABLE finance_payments.instrument_event (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    series_id uuid NOT NULL,
    version integer NOT NULL CHECK (version > 0),
    instrument_id uuid NOT NULL,
    party_id uuid NOT NULL,
    event_type text NOT NULL CHECK (event_type IN ('Received','Transferred','Presented','Returned','Replaced','ClearanceReported','Cancelled')),
    occurred_on date NOT NULL,
    evidence_ref text NOT NULL CHECK (length(trim(evidence_ref)) BETWEEN 1 AND 200),
    actor_id uuid NOT NULL,
    operation_key text NOT NULL CHECK (length(operation_key) BETWEEN 1 AND 180),
    request_hash text NOT NULL,
    snapshot jsonb NOT NULL CHECK (jsonb_typeof(snapshot)='object'),
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id,legal_entity_id,series_id,version),
    UNIQUE (tenant_id,legal_entity_id,operation_key)
);
CREATE UNIQUE INDEX instrument_received_once ON finance_payments.instrument_event
    (tenant_id,legal_entity_id,instrument_id) WHERE event_type IN ('Received','Replaced');
CREATE INDEX instrument_by_party ON finance_payments.instrument_event
    (tenant_id,legal_entity_id,party_id,series_id,version DESC);
ALTER TABLE finance_payments.instrument_event ENABLE ROW LEVEL SECURITY;
ALTER TABLE finance_payments.instrument_event FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_entity_scope ON finance_payments.instrument_event USING (
    tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND
    legal_entity_id=nullif(current_setting('app.legal_entity_id',true),'')::uuid);
REVOKE UPDATE, DELETE, TRUNCATE ON finance_payments.instrument_event FROM erp_app;
GRANT SELECT, INSERT ON finance_payments.instrument_event TO erp_app;
