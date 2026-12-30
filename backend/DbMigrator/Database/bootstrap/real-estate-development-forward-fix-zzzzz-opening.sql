CREATE TABLE business_real_estate.opening_manifest(
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, id uuid NOT NULL,
 operation_key text NOT NULL, payload jsonb NOT NULL, actor_id uuid NOT NULL,
 created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 PRIMARY KEY(tenant_id,legal_entity_id,id), UNIQUE(tenant_id,legal_entity_id,operation_key)
);
CREATE TABLE business_real_estate.opening_link(
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, batch_id uuid NOT NULL,
 source_system text NOT NULL, row_key text NOT NULL, contract_id uuid NOT NULL, item_id uuid NOT NULL,
 actor_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 PRIMARY KEY(tenant_id,legal_entity_id,source_system,row_key),
 UNIQUE(tenant_id,legal_entity_id,item_id),
 UNIQUE(tenant_id,legal_entity_id,contract_id),
 FOREIGN KEY(tenant_id,legal_entity_id,batch_id) REFERENCES business_real_estate.opening_manifest,
 FOREIGN KEY(tenant_id,legal_entity_id,contract_id) REFERENCES business_real_estate.sale_contract(tenant_id,legal_entity_id,id)
);
DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY['opening_manifest','opening_link'] LOOP
 EXECUTE format('ALTER TABLE business_real_estate.%I ENABLE ROW LEVEL SECURITY',t);
 EXECUTE format('ALTER TABLE business_real_estate.%I FORCE ROW LEVEL SECURITY',t);
 EXECUTE format('CREATE POLICY tenant_entity_scope ON business_real_estate.%I USING(tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid AND legal_entity_id=nullif(current_setting(''app.legal_entity_id'',true),'''')::uuid)',t);
 EXECUTE format('GRANT SELECT,INSERT ON business_real_estate.%I TO erp_app',t);
 END LOOP;
END $$;
