CREATE TABLE IF NOT EXISTS business_construction.construction_site_cash_purchase (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    site_id uuid NOT NULL,
    request_key text NOT NULL,
    payload_hash char(64) NOT NULL,
    purchase_kind text NOT NULL,
    project_id uuid NOT NULL,
    category_version_id uuid NOT NULL,
    merchant_name text NOT NULL,
    expense_date date NOT NULL,
    amount numeric(19,4) NOT NULL,
    currency_code char(3) NOT NULL,
    payment_source text NOT NULL,
    business_purpose text,
    owner_expense_id uuid,
    state text NOT NULL DEFAULT 'Pending',
    failure_code text,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, request_key),
    FOREIGN KEY (tenant_id, legal_entity_id, site_id) REFERENCES business_construction.construction_site (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (purchase_kind IN ('ServiceExpense')),
    CHECK (state IN ('Pending', 'OwnerCreated', 'NeedsAttention')),
    CHECK (amount > 0),
    CHECK (payment_source IN ('CompanyPaid', 'PettyCash')),
    CHECK (length(currency_code) = 3),
    CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);
ALTER TABLE business_construction.construction_site_cash_purchase ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_site_cash_purchase FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_entity_scope ON business_construction.construction_site_cash_purchase;
CREATE POLICY tenant_entity_scope ON business_construction.construction_site_cash_purchase
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
       AND legal_entity_id = nullif(current_setting('app.legal_entity_id', true), '')::uuid);
GRANT SELECT, INSERT, UPDATE ON business_construction.construction_site_cash_purchase TO erp_app;
