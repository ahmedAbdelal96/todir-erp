-- Compatibility follow-up for databases whose baseline auto-named the
-- compound receipt upper-bound constraint as purchase_order_line_check2.
-- This remains forward-only and is safe for both fresh and upgraded schemas.

ALTER TABLE business_purchasing.purchase_order_line
    DROP CONSTRAINT IF EXISTS purchase_order_line_check2;

DO $$
DECLARE item record;
BEGIN
    FOR item IN
        SELECT conname
        FROM pg_constraint
        WHERE conrelid = 'business_purchasing.purchase_order_line'::regclass
          AND conname <> 'purchase_order_line_cancelled_and_closed_limit_check'
          AND pg_get_constraintdef(oid) ILIKE '%received_quantity%ordered_quantity%'
          AND pg_get_constraintdef(oid) ILIKE '%cancelled_quantity%closed_short_quantity%'
    LOOP
        EXECUTE format('ALTER TABLE business_purchasing.purchase_order_line DROP CONSTRAINT %I', item.conname);
    END LOOP;
END $$;
