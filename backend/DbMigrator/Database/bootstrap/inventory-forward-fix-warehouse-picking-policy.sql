ALTER TABLE business_inventory.warehouse
    ADD COLUMN IF NOT EXISTS picking_enabled boolean NOT NULL DEFAULT false;
