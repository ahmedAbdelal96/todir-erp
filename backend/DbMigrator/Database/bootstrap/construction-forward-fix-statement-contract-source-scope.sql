ALTER TABLE business_construction.construction_site_owner_source_link
    ADD COLUMN IF NOT EXISTS contract_id uuid;

-- The migration owner must validate this same-module foreign key while the
-- tenant table has forced RLS enabled. Keep the policy enabled and restore its
-- forced-owner behavior immediately after the constraint is installed.
ALTER TABLE business_construction.construction_site_owner_source_link
    NO FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document
    NO FORCE ROW LEVEL SECURITY;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'fk_construction_site_owner_source_contract'
          AND conrelid = 'business_construction.construction_site_owner_source_link'::regclass
    ) THEN
        ALTER TABLE business_construction.construction_site_owner_source_link
            ADD CONSTRAINT fk_construction_site_owner_source_contract
            FOREIGN KEY (tenant_id, legal_entity_id, contract_id)
            REFERENCES business_construction.construction_document (tenant_id, legal_entity_id, id);
    END IF;
END $$;

ALTER TABLE business_construction.construction_site_owner_source_link
    FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document
    FORCE ROW LEVEL SECURITY;

CREATE INDEX IF NOT EXISTS ix_construction_owner_source_contract
    ON business_construction.construction_site_owner_source_link
        (tenant_id, legal_entity_id, project_id, contract_id, source_module, source_type, source_id)
    WHERE contract_id IS NOT NULL;
