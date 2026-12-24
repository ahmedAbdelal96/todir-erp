ALTER TABLE business_construction.opening_row
    DROP CONSTRAINT IF EXISTS opening_row_kind_check;

ALTER TABLE business_construction.opening_row
    ADD CONSTRAINT opening_row_kind_check
    CHECK (kind IN ('ContractLine', 'CertifiedQuantity', 'CertifiedValue', 'ManagedSpend', 'Receivable', 'Payable', 'AdvanceReference'));

COMMENT ON CONSTRAINT opening_row_kind_check ON business_construction.opening_row IS
    'AdvanceReference preserves a historical contractual advance amount and source without creating payment, receivable, payable, project cost, or journal facts.';
