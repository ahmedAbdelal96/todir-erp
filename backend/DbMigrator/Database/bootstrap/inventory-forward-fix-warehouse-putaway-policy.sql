-- Putaway guidance is optional per warehouse; old and fresh warehouses remain in the simple mode.
ALTER TABLE business_inventory.warehouse
    ADD COLUMN IF NOT EXISTS putaway_enabled boolean NOT NULL DEFAULT false;
