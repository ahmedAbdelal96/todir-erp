ALTER TABLE business_manufacturing.production_order
    ADD COLUMN IF NOT EXISTS ordered_base_quantity numeric(28,10),
    ADD COLUMN IF NOT EXISTS order_conversion_factor_snapshot numeric(28,10),
    ADD COLUMN IF NOT EXISTS order_conversion_verified boolean NOT NULL DEFAULT false;

-- Legacy rows lack Catalog UOM identity and effective conversion evidence. Keep
-- unknown quantities/factors NULL and block output until a trusted owner snapshot exists.
UPDATE business_manufacturing.production_order
SET ordered_base_quantity = NULL,
    order_conversion_factor_snapshot = NULL,
    order_conversion_verified = false
WHERE ordered_base_quantity IS NULL OR order_conversion_factor_snapshot IS NULL;

ALTER TABLE business_manufacturing.production_order
    ADD CONSTRAINT production_order_base_quantity_positive CHECK (ordered_base_quantity IS NULL OR ordered_base_quantity > 0),
    ADD CONSTRAINT production_order_conversion_snapshot_positive CHECK (order_conversion_factor_snapshot IS NULL OR order_conversion_factor_snapshot > 0);

ALTER TABLE business_manufacturing.production_output
    ADD COLUMN IF NOT EXISTS request_payload jsonb NOT NULL DEFAULT '{}'::jsonb,
    ADD COLUMN IF NOT EXISTS conversion_factor_snapshot numeric(28,10),
    ADD COLUMN IF NOT EXISTS base_quantity numeric(28,10),
    ADD COLUMN IF NOT EXISTS order_uom_quantity numeric(28,10),
    ADD COLUMN IF NOT EXISTS unit_cost_snapshot numeric(28,10),
    ADD COLUMN IF NOT EXISTS conversion_snapshot_verified boolean NOT NULL DEFAULT false;

-- The legacy UOM code alone cannot prove a Catalog unit ID or conversion factor.
-- Retain business identity fields but leave all non-recoverable conversion facts NULL.
UPDATE business_manufacturing.production_output
SET conversion_factor_snapshot = NULL,
    base_quantity = NULL,
    order_uom_quantity = NULL,
    request_payload = jsonb_build_object(
        'Quantity', quantity,
        'UomCode', uom_code,
        'OutputType', output_type,
        'IdempotencyKey', idempotency_key,
        'OperationId', operation_id,
        'ProvisionalValue', provisional_value,
        'CurrencyCode', currency_code,
        'LotId', lot_id,
        'SerialId', serial_id,
        'InventoryOperationId', inventory_operation_id,
        'ProductVariantId', product_variant_id,
        'ConversionSnapshotVerified', false
    ),
    conversion_snapshot_verified = false
WHERE conversion_factor_snapshot IS NULL OR base_quantity IS NULL OR order_uom_quantity IS NULL OR request_payload = '{}'::jsonb;

ALTER TABLE business_manufacturing.production_output
    ADD CONSTRAINT production_output_conversion_snapshot_positive CHECK (conversion_factor_snapshot IS NULL OR conversion_factor_snapshot > 0),
    ADD CONSTRAINT production_output_base_quantity_positive CHECK (base_quantity IS NULL OR base_quantity > 0),
    ADD CONSTRAINT production_output_order_uom_quantity_positive CHECK (order_uom_quantity IS NULL OR order_uom_quantity > 0),
    ADD CONSTRAINT production_output_request_payload_object CHECK (jsonb_typeof(request_payload) = 'object');

CREATE INDEX IF NOT EXISTS production_output_pending_recovery_idx
    ON business_manufacturing.production_output (tenant_id, production_order_id, reported_at, id)
    WHERE inventory_receipt_status = 'Pending';
