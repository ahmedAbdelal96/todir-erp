-- Transfer receipt replay protection: a stable command identity must reject
-- changed quantity or date payloads after a receipt has been committed.

ALTER TABLE business_inventory.transfer_receipt
    ADD COLUMN IF NOT EXISTS request_hash char(64);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'business_inventory.transfer_receipt'::regclass
          AND conname = 'transfer_receipt_request_hash_check'
    ) THEN
        ALTER TABLE business_inventory.transfer_receipt
            ADD CONSTRAINT transfer_receipt_request_hash_check
            CHECK (request_hash IS NULL OR request_hash ~ '^[0-9a-f]{64}$');
    END IF;
END $$;
