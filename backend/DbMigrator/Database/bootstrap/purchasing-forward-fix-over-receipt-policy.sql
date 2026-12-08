-- Purchasing over-receipt policies are enforced by the owner module before
-- Inventory effects. The original line check incorrectly made Tolerance and
-- Allow impossible and could reject after Inventory had already committed.
-- Keep the baseline immutable and retain the non-negative/closed quantity
-- invariants while allowing the configured owner policy to decide receipt
-- quantities.

DO $$
DECLARE item record;
BEGIN
    FOR item IN
        SELECT conname
        FROM pg_constraint
        WHERE conrelid = 'business_purchasing.purchase_order_line'::regclass
          AND pg_get_constraintdef(oid) ILIKE '%cancelled_quantity + closed_short_quantity + received_quantity <= ordered_quantity%'
    LOOP
        EXECUTE format('ALTER TABLE business_purchasing.purchase_order_line DROP CONSTRAINT %I', item.conname);
    END LOOP;
END $$;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conrelid = 'business_purchasing.purchase_order_line'::regclass
          AND conname = 'purchase_order_line_cancelled_and_closed_limit_check'
    ) THEN
        ALTER TABLE business_purchasing.purchase_order_line
            ADD CONSTRAINT purchase_order_line_cancelled_and_closed_limit_check
            CHECK (cancelled_quantity + closed_short_quantity <= ordered_quantity);
    END IF;
END $$;
