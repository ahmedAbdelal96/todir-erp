-- Physical counts may be limited to one authorized location without freezing
-- the rest of the warehouse. The nullable scope preserves existing sessions.
ALTER TABLE business_inventory.physical_count
    ADD COLUMN IF NOT EXISTS location_scope_id uuid;

-- The canonical bootstrap enables FORCE RLS before forward migrations run.
-- PostgreSQL validates a new FK as the table owner and rejects that validation
-- while FORCE RLS is active; restore the security posture before the script ends.
ALTER TABLE business_inventory.physical_count NO FORCE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.location NO FORCE ROW LEVEL SECURITY;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conrelid = 'business_inventory.physical_count'::regclass
          AND conname = 'physical_count_location_scope_fk'
    ) THEN
        ALTER TABLE business_inventory.physical_count
            ADD CONSTRAINT physical_count_location_scope_fk
            FOREIGN KEY (tenant_id, legal_entity_id, warehouse_id, location_scope_id)
            REFERENCES business_inventory.location (tenant_id, legal_entity_id, warehouse_id, id);
    END IF;
END $$;

ALTER TABLE business_inventory.physical_count FORCE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.location FORCE ROW LEVEL SECURITY;
