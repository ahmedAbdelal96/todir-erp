CREATE TABLE IF NOT EXISTS business_construction.construction_site_handover (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    site_id uuid NOT NULL,
    revision integer NOT NULL,
    PRIMARY KEY (tenant_id, legal_entity_id, site_id),
    FOREIGN KEY (tenant_id, legal_entity_id, site_id)
        REFERENCES business_construction.construction_site (tenant_id, legal_entity_id, id),
    CHECK (revision > 0)
);

CREATE TABLE IF NOT EXISTS business_construction.construction_site_handover_revision (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    site_id uuid NOT NULL,
    revision integer NOT NULL,
    handed_over_on date NOT NULL,
    work_scope text NOT NULL,
    recipient text NOT NULL,
    unresolved_items jsonb NOT NULL DEFAULT '[]'::jsonb,
    outstanding_contractual_obligations jsonb NOT NULL DEFAULT '[]'::jsonb,
    evidence_file_refs uuid[] NOT NULL DEFAULT '{}',
    recorded_by uuid NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT now(),
    correction_reason text,
    PRIMARY KEY (tenant_id, legal_entity_id, site_id, revision),
    FOREIGN KEY (tenant_id, legal_entity_id, site_id)
        REFERENCES business_construction.construction_site (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, recorded_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (revision > 0),
    CHECK (length(btrim(work_scope)) BETWEEN 2 AND 2000),
    CHECK (length(btrim(recipient)) BETWEEN 2 AND 200),
    CHECK (jsonb_typeof(unresolved_items) = 'array'),
    CHECK (jsonb_typeof(outstanding_contractual_obligations) = 'array'),
    CHECK (correction_reason IS NULL OR length(btrim(correction_reason)) BETWEEN 2 AND 1000)
);

DO $scope$
DECLARE name text;
BEGIN
 FOREACH name IN ARRAY ARRAY['construction_site_handover','construction_site_handover_revision'] LOOP
  EXECUTE format('ALTER TABLE business_construction.%I ENABLE ROW LEVEL SECURITY',name);
  EXECUTE format('ALTER TABLE business_construction.%I FORCE ROW LEVEL SECURITY',name);
  EXECUTE format('DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.%I',name);
  EXECUTE format('CREATE POLICY tenant_entity_scope ON business_construction.%I USING (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid AND legal_entity_id=nullif(current_setting(''app.legal_entity_id'',true),'''')::uuid) WITH CHECK (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid AND legal_entity_id=nullif(current_setting(''app.legal_entity_id'',true),'''')::uuid)',name);
  EXECUTE format('GRANT SELECT, INSERT ON business_construction.%I TO erp_app',name);
 END LOOP;
END $scope$;
GRANT UPDATE ON business_construction.construction_site_handover TO erp_app;
