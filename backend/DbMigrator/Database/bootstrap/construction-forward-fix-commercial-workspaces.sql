-- Construction owns commercial and operational facts. Revisions and their typed rows are append-only.
ALTER TABLE business_construction.construction_site DROP CONSTRAINT IF EXISTS construction_site_state_check;
ALTER TABLE business_construction.construction_site ADD CONSTRAINT construction_site_state_check CHECK (state IN ('Draft','Active','Completed','Cancelled'));
GRANT UPDATE ON business_construction.construction_site TO erp_app;

CREATE TABLE IF NOT EXISTS business_construction.construction_document (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, id uuid NOT NULL, kind text NOT NULL,
 number text NOT NULL, name text NOT NULL, project_id uuid, site_id uuid, contract_id uuid, correction_of_id uuid,
 state text NOT NULL, version bigint NOT NULL DEFAULT 1, revision integer NOT NULL DEFAULT 1,
 created_at timestamptz NOT NULL DEFAULT now(), created_by uuid NOT NULL, updated_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,legal_entity_id,id), UNIQUE(tenant_id,legal_entity_id,kind,number),
 FOREIGN KEY(tenant_id,legal_entity_id) REFERENCES platform.legal_entity(tenant_id,id),
 FOREIGN KEY(tenant_id,created_by) REFERENCES platform.identity(tenant_id,id),
 FOREIGN KEY(tenant_id,legal_entity_id,site_id) REFERENCES business_construction.construction_site(tenant_id,legal_entity_id,id),
 FOREIGN KEY(tenant_id,legal_entity_id,contract_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 FOREIGN KEY(tenant_id,legal_entity_id,correction_of_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 CHECK(kind IN ('estimates','contracts','work-packages','activities','certificates','funding','opening-batches')),
 CHECK(state IN ('Draft','Issued','Awarded','Active','Recorded','Certified','Disputed','Corrected','Completed','Closed','Cancelled','Validated','Applied')),
 CHECK(version > 0 AND revision > 0), CHECK(length(btrim(name)) BETWEEN 2 AND 200),
 CHECK(kind IN ('opening-batches','estimates') OR project_id IS NOT NULL)
);
CREATE INDEX IF NOT EXISTS ix_construction_document_scope ON business_construction.construction_document(tenant_id,legal_entity_id,kind,project_id,site_id,contract_id,created_at DESC,id);
CREATE TABLE IF NOT EXISTS business_construction.construction_document_revision (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 details jsonb NOT NULL, reason text, created_by uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 FOREIGN KEY(tenant_id,created_by) REFERENCES platform.identity(tenant_id,id),
 CHECK(revision > 0 AND jsonb_typeof(details)='object')
);
CREATE TABLE IF NOT EXISTS business_construction.estimate_revision (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 currency_code char(3) NOT NULL, quotation_id uuid, customer_party_id uuid, awarded_on date,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision
);
CREATE TABLE IF NOT EXISTS business_construction.estimate_line (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 line_id uuid NOT NULL, position integer NOT NULL, section text, description text NOT NULL, basis text NOT NULL,
 unit_id uuid, quantity numeric(24,8), material_rate numeric(24,8), labor_rate numeric(24,8), equipment_rate numeric(24,8),
 subcontract_rate numeric(24,8), overhead_rate numeric(24,8), selling_rate numeric(24,8), fixed_amount numeric(24,8),
 margin_percent numeric(12,6), markup_percent numeric(12,6), estimated_cost numeric(28,8), selling_amount numeric(28,8),
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,line_id),
 UNIQUE(tenant_id,legal_entity_id,document_id,revision,position),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.estimate_revision,
 CHECK(quantity IS NULL OR quantity>0)
);
CREATE TABLE IF NOT EXISTS business_construction.contract_revision (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 direction text NOT NULL, party_id uuid NOT NULL, currency_code char(3) NOT NULL, reference text, signed_on date,
 effective_on date NOT NULL, source_estimate_id uuid, purchase_order_id uuid,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision,
 CHECK(direction IN ('Customer','Subcontract'))
);
CREATE TABLE IF NOT EXISTS business_construction.contract_line (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 line_id uuid NOT NULL, position integer NOT NULL, description text NOT NULL, basis text NOT NULL, unit_id uuid, unit_code text,
 quantity numeric(24,8), rate numeric(24,8), fixed_amount numeric(28,8), fee_percent numeric(12,6),
 material_responsibility text NOT NULL, amount numeric(28,8), purchase_order_line_id uuid,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,line_id),
 UNIQUE(tenant_id,legal_entity_id,document_id,revision,position),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.contract_revision,
 CHECK(basis IN ('UnitRate','Fixed','Milestone','TimeRate','EligibleCostPlus','FeeOnly')),
 CHECK(material_responsibility IN ('Company','Counterparty','Shared','NotApplicable'))
);
CREATE TABLE IF NOT EXISTS business_construction.work_package (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 contract_line_id uuid NOT NULL, contract_revision integer NOT NULL, assignment text NOT NULL, subcontract_id uuid, quantity numeric(24,8),
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision,
 CHECK(assignment IN ('Self','Subcontract')), CHECK(quantity IS NULL OR quantity>0)
);
CREATE TABLE IF NOT EXISTS business_construction.activity (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 work_package_id uuid NOT NULL, kind text NOT NULL, occurred_on date NOT NULL, quantity numeric(24,8), unit_id uuid,
 source_reference text, notes text, evidence_reference text,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision,
 FOREIGN KEY(tenant_id,legal_entity_id,work_package_id) REFERENCES business_construction.construction_document,
 CHECK(kind IN ('Measurement','Labor','Equipment','Material','Note'))
);
CREATE TABLE IF NOT EXISTS business_construction.certificate (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 contract_revision integer NOT NULL, period_start date NOT NULL, period_end date NOT NULL, certified_on date,
 evidence_reference text, external_reference text, gross_amount numeric(28,8) NOT NULL,
 adjustment_total numeric(28,8) NOT NULL, net_amount numeric(28,8) NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision,
 CHECK(period_end>=period_start)
);
CREATE TABLE IF NOT EXISTS business_construction.certificate_line (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 contract_line_id uuid NOT NULL, input_mode text NOT NULL, requested_quantity numeric(24,8), accepted_quantity numeric(24,8),
 previous_quantity numeric(24,8) NOT NULL, current_quantity numeric(24,8) NOT NULL, gross_amount numeric(28,8) NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,contract_line_id),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.certificate,
 CHECK(input_mode IN ('Current','Cumulative')), CHECK(current_quantity>=0 AND previous_quantity>=0)
);
CREATE TABLE IF NOT EXISTS business_construction.certificate_adjustment (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 position integer NOT NULL, kind text NOT NULL, amount numeric(28,8) NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,position),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.certificate,
 CHECK(kind IN ('Retention','AdvanceRecovery','Deduction','Addition'))
);
CREATE TABLE IF NOT EXISTS business_construction.certificate_basis (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 contract_line_id uuid NOT NULL, funding_id uuid NOT NULL, eligible_amount numeric(28,8) NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,contract_line_id,funding_id),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision,contract_line_id) REFERENCES business_construction.certificate_line,
 FOREIGN KEY(tenant_id,legal_entity_id,funding_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 CHECK(eligible_amount>0)
);
CREATE TABLE IF NOT EXISTS business_construction.funding (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 kind text NOT NULL, payment_id uuid, amount numeric(28,8) NOT NULL, currency_code char(3) NOT NULL, occurred_on date NOT NULL,
 reference text, notes text,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision,
 CHECK(kind IN ('Receipt','Advance','ManagedSpend','Observation')), CHECK(amount>0)
);
CREATE TABLE IF NOT EXISTS business_construction.funding_allocation (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 project_id uuid NOT NULL, amount numeric(28,8) NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,project_id),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.funding,
 CHECK(amount>0)
);
CREATE TABLE IF NOT EXISTS business_construction.opening_batch (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 source_name text NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.construction_document_revision
);
CREATE TABLE IF NOT EXISTS business_construction.opening_row (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, revision integer NOT NULL,
 row_key text NOT NULL, kind text NOT NULL, contract_line_id uuid, quantity numeric(24,8), amount numeric(28,8), currency_code char(3), reference text,
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,revision,row_key),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id,revision) REFERENCES business_construction.opening_batch,
 CHECK(kind IN ('ContractLine','CertifiedQuantity','CertifiedValue','ManagedSpend','Receivable','Payable'))
);
CREATE TABLE IF NOT EXISTS business_construction.command_receipt (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, idempotency_key text NOT NULL, payload_hash char(64) NOT NULL,
 document_id uuid NOT NULL, actor_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,legal_entity_id,idempotency_key),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 CHECK(length(btrim(idempotency_key)) BETWEEN 1 AND 200), CHECK(payload_hash ~ '^[0-9a-f]{64}$')
);
CREATE TABLE IF NOT EXISTS business_construction.document_event (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, version bigint NOT NULL,
 operation text NOT NULL, previous_state text, state text NOT NULL, reason text, actor_id uuid NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY(tenant_id,legal_entity_id,document_id,version),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 FOREIGN KEY(tenant_id,actor_id) REFERENCES platform.identity(tenant_id,id)
);
CREATE TABLE IF NOT EXISTS business_construction.document_number (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, kind text NOT NULL, next_value bigint NOT NULL,
 PRIMARY KEY(tenant_id,legal_entity_id,kind), FOREIGN KEY(tenant_id,legal_entity_id) REFERENCES platform.legal_entity(tenant_id,id),
 CHECK(next_value>0)
);
CREATE TABLE IF NOT EXISTS business_construction.owner_handoff (
 tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, document_id uuid NOT NULL, request_key text NOT NULL, owner_id uuid,
 amount numeric(28,8) NOT NULL, request_hash char(64) NOT NULL, state text NOT NULL DEFAULT 'Pending', created_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,legal_entity_id,document_id,request_key),
 FOREIGN KEY(tenant_id,legal_entity_id,document_id) REFERENCES business_construction.construction_document(tenant_id,legal_entity_id,id),
 CHECK(amount>0), CHECK((state='Pending' AND owner_id IS NULL) OR (state='Completed' AND owner_id IS NOT NULL))
);
DO $scope$
DECLARE name text;
BEGIN
 FOREACH name IN ARRAY ARRAY['construction_document','construction_document_revision','estimate_revision','estimate_line','contract_revision','contract_line','work_package','activity','certificate','certificate_line','certificate_adjustment','certificate_basis','funding','funding_allocation','opening_batch','opening_row','command_receipt','document_event','document_number','owner_handoff'] LOOP
  EXECUTE format('ALTER TABLE business_construction.%I ENABLE ROW LEVEL SECURITY',name);
  EXECUTE format('ALTER TABLE business_construction.%I FORCE ROW LEVEL SECURITY',name);
  EXECUTE format('DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.%I',name);
  EXECUTE format('CREATE POLICY tenant_entity_scope ON business_construction.%I USING (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid AND legal_entity_id=nullif(current_setting(''app.legal_entity_id'',true),'''')::uuid) WITH CHECK (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid AND legal_entity_id=nullif(current_setting(''app.legal_entity_id'',true),'''')::uuid)',name);
  EXECUTE format('GRANT SELECT, INSERT ON business_construction.%I TO erp_app',name);
 END LOOP;
END $scope$;
GRANT UPDATE ON business_construction.construction_document, business_construction.document_number, business_construction.owner_handoff TO erp_app;
