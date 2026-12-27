ALTER TABLE business_expenses.expense ADD COLUMN IF NOT EXISTS idempotency_key text;
ALTER TABLE business_expenses.expense ADD COLUMN IF NOT EXISTS source_payload_hash char(64);
CREATE UNIQUE INDEX IF NOT EXISTS ux_expenses_expense_idempotency
    ON business_expenses.expense (tenant_id, legal_entity_id, idempotency_key)
    WHERE idempotency_key IS NOT NULL;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_expenses_expense_source_payload_hash') THEN
        ALTER TABLE business_expenses.expense ADD CONSTRAINT ck_expenses_expense_source_payload_hash
            CHECK (source_payload_hash IS NULL OR source_payload_hash ~ '^[0-9a-f]{64}$');
    END IF;
END $$;
