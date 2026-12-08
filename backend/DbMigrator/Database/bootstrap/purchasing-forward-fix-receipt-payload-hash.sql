-- Purchasing receipt replay integrity: the same command identity cannot be
-- reused with a different source document payload.

ALTER TABLE business_purchasing.purchase_order_receipt_link
    ADD COLUMN IF NOT EXISTS payload_hash char(64);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'business_purchasing.purchase_order_receipt_link'::regclass
          AND conname = 'purchase_order_receipt_link_payload_hash_check'
    ) THEN
        ALTER TABLE business_purchasing.purchase_order_receipt_link
            ADD CONSTRAINT purchase_order_receipt_link_payload_hash_check
            CHECK (payload_hash IS NULL OR payload_hash ~ '^[0-9a-f]{64}$');
    END IF;
END $$;
