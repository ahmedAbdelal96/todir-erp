CREATE UNIQUE INDEX instrument_statement_line_once ON finance_payments.instrument_event
    (tenant_id,legal_entity_id,(snapshot->'BankEvidence'->>'StatementLineId'))
    WHERE snapshot->'BankEvidence'->>'StatementLineId' IS NOT NULL;
