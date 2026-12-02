-- The Collections Analysis owner query orders the unfiltered population by
-- due_date, id. Keep the tenant/entity scope and Receivable/open predicate in
-- the index so bounded cursor pages do not scan a party-first index.
CREATE INDEX IF NOT EXISTS ix_subledger_analysis_open_due
    ON finance_subledger.party_open_item (tenant_id, legal_entity_id, due_date, id)
    WHERE is_open AND direction = 'Receivable';
