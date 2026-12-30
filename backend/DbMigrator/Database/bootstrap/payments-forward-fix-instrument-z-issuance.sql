ALTER TABLE finance_payments.instrument_event DROP CONSTRAINT instrument_event_event_type_check,
    ADD CONSTRAINT instrument_event_event_type_check CHECK
      (event_type IN ('Issued','Received','Transferred','Presented','Returned','Replaced','ClearanceReported','Cancelled'));
CREATE UNIQUE INDEX instrument_identity_once ON finance_payments.instrument_event
    (tenant_id,legal_entity_id,instrument_id) WHERE event_type IN ('Received','Issued','Replaced');
DROP INDEX finance_payments.instrument_received_once;
