-- Opening links retain the finalized owner evidence without recreating financial items.
CREATE TABLE IF NOT EXISTS business_construction.owner_opening_link (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 row_key text NOT NULL, owner_batch_id uuid NOT NULL, owner_row_key text NOT NULL, owner_open_item_id uuid NOT NULL,
 verified_by uuid NOT NULL, verified_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,row_key),
 UNIQUE(tenant_id,legal_entity_id,owner_batch_id,owner_row_key),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision,row_key) REFERENCES business_construction.opening_row,
 FOREIGN KEY(tenant_id,verified_by) REFERENCES platform.identity(tenant_id,id)
);
ALTER TABLE business_construction.owner_opening_link ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_construction.owner_opening_link FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.owner_opening_link;
CREATE POLICY tenant_entity_scope ON business_construction.owner_opening_link
 USING (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND legal_entity_id=nullif(current_setting('app.legal_entity_id',true),'')::uuid)
 WITH CHECK (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND legal_entity_id=nullif(current_setting('app.legal_entity_id',true),'')::uuid);
GRANT SELECT, INSERT ON business_construction.owner_opening_link TO erp_app;
