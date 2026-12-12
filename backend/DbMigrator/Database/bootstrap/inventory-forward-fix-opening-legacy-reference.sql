-- Preserve an operator-supplied migration reference without treating it as a fabricated source document.
ALTER TABLE business_inventory.opening_stock_batch_line
    ADD COLUMN IF NOT EXISTS legacy_reference varchar(200);

CREATE UNIQUE INDEX IF NOT EXISTS ux_inventory_opening_batch_line_operation
    ON business_inventory.opening_stock_batch_line(tenant_id,legal_entity_id,operation_id)
    WHERE operation_id IS NOT NULL;

CREATE OR REPLACE FUNCTION business_inventory.prevent_opening_legacy_reference_change()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.legacy_reference IS DISTINCT FROM OLD.legacy_reference THEN
        RAISE EXCEPTION 'Opening stock legacy reference is immutable';
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS tr_inventory_opening_legacy_reference_immutable
    ON business_inventory.opening_stock_batch_line;
CREATE TRIGGER tr_inventory_opening_legacy_reference_immutable
    BEFORE UPDATE ON business_inventory.opening_stock_batch_line
    FOR EACH ROW EXECUTE FUNCTION business_inventory.prevent_opening_legacy_reference_change();
