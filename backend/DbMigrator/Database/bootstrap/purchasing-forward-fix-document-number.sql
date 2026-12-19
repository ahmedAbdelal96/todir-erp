ALTER TABLE business_purchasing.purchase_order
    ADD COLUMN IF NOT EXISTS document_number text;

CREATE UNIQUE INDEX IF NOT EXISTS ux_purchase_order_document_number
    ON business_purchasing.purchase_order (tenant_id, legal_entity_id, document_number)
    WHERE document_number IS NOT NULL;
