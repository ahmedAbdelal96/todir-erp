ALTER TABLE business_construction.construction_site_cash_purchase
    ALTER COLUMN category_version_id DROP NOT NULL,
    DROP CONSTRAINT IF EXISTS construction_site_cash_purchase_purchase_kind_check,
    DROP CONSTRAINT IF EXISTS construction_site_cash_purchase_state_check,
    DROP CONSTRAINT IF EXISTS construction_site_cash_purchase_payment_source_check,
    ADD COLUMN IF NOT EXISTS purchase_order_id uuid,
    ADD COLUMN IF NOT EXISTS purchase_order_version bigint,
    ADD COLUMN IF NOT EXISTS receipt_ids uuid[] NOT NULL DEFAULT '{}',
    ADD COLUMN IF NOT EXISTS payable_open_item_ids uuid[] NOT NULL DEFAULT '{}',
    ADD COLUMN IF NOT EXISTS supplier_invoice_id uuid,
    ADD COLUMN IF NOT EXISTS payment_id uuid,
    ADD COLUMN IF NOT EXISTS invoice_state text,
    ADD COLUMN IF NOT EXISTS payment_state text,
    ADD COLUMN IF NOT EXISTS payment_application_state text;

ALTER TABLE business_construction.construction_site_cash_purchase
    ADD CONSTRAINT construction_site_cash_purchase_purchase_kind_check
        CHECK (purchase_kind IN ('ServiceExpense', 'Goods')),
    ADD CONSTRAINT construction_site_cash_purchase_state_check
        CHECK (state IN ('Pending', 'OwnerCreated', 'Draft', 'Received', 'InvoiceDraft', 'PendingApproval', 'PendingPayment', 'Paid', 'Finalized', 'NeedsAttention')),
    ADD CONSTRAINT construction_site_cash_purchase_payment_source_check
        CHECK (payment_source IN ('CompanyPaid', 'PettyCash', 'SupplierPayment'));

CREATE INDEX IF NOT EXISTS ix_construction_site_cash_purchase_site_created
    ON business_construction.construction_site_cash_purchase (tenant_id, legal_entity_id, site_id, created_at DESC);
