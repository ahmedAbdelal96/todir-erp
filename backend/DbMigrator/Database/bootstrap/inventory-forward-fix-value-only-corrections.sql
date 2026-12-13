-- D14: value-only correction history is independent from stock movements.
ALTER TABLE business_inventory.cost_layer
    ADD COLUMN IF NOT EXISTS remaining_carrying_value numeric(20,6);
ALTER TABLE business_inventory.cost_layer_consumption
    ADD COLUMN IF NOT EXISTS value_amount numeric(20,6);
-- The legacy unit_cost columns are rounded snapshots, not an authoritative
-- movement total. Reconcile the newly materialized consumption values to the
-- immutable valuation fact, assigning only the rounding residual to the last
-- stable layer row for that movement.
WITH weighted AS (
    SELECT c.tenant_id,c.legal_entity_id,c.id,c.movement_id,
           round(c.quantity*c.unit_cost,6) AS nominal_value,
           abs(v.value_delta) AS movement_value,
           sum(round(c.quantity*c.unit_cost,6)) OVER (PARTITION BY c.tenant_id,c.legal_entity_id,c.movement_id) AS nominal_total,
           row_number() OVER (PARTITION BY c.tenant_id,c.legal_entity_id,c.movement_id ORDER BY c.cost_layer_id,c.id) AS row_number,
           count(*) OVER (PARTITION BY c.tenant_id,c.legal_entity_id,c.movement_id) AS row_count
    FROM business_inventory.cost_layer_consumption c
    JOIN business_inventory.valuation_entry v ON v.tenant_id=c.tenant_id
      AND v.legal_entity_id=c.legal_entity_id AND v.movement_id=c.movement_id
    WHERE c.value_amount IS NULL
), shares AS (
    SELECT *, CASE WHEN row_number=row_count
        THEN movement_value-coalesce(sum(round(movement_value*nominal_value/nullif(nominal_total,0),6))
             FILTER (WHERE row_number<row_count) OVER (PARTITION BY tenant_id,legal_entity_id,movement_id),0)
        ELSE round(movement_value*nominal_value/nullif(nominal_total,0),6)
    END AS exact_value
    FROM weighted
)
UPDATE business_inventory.cost_layer_consumption c
SET value_amount=s.exact_value
FROM shares s
WHERE c.tenant_id=s.tenant_id AND c.legal_entity_id=s.legal_entity_id AND c.id=s.id;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM business_inventory.cost_layer_consumption c
        LEFT JOIN business_inventory.valuation_entry v ON v.tenant_id=c.tenant_id
          AND v.legal_entity_id=c.legal_entity_id AND v.movement_id=c.movement_id
        WHERE c.value_amount IS NULL OR v.id IS NULL OR c.value_amount<0
    ) THEN
        RAISE EXCEPTION 'Cannot reconstruct exact legacy FIFO consumption from immutable valuation facts.';
    END IF;
    IF EXISTS (
        SELECT c.tenant_id,c.legal_entity_id,c.movement_id
        FROM business_inventory.cost_layer_consumption c
        JOIN business_inventory.valuation_entry v ON v.tenant_id=c.tenant_id
          AND v.legal_entity_id=c.legal_entity_id AND v.movement_id=c.movement_id
        GROUP BY c.tenant_id,c.legal_entity_id,c.movement_id,v.value_delta
        HAVING sum(c.value_amount)<>abs(v.value_delta)
    ) THEN
        RAISE EXCEPTION 'Legacy FIFO consumption does not reconcile to its immutable valuation fact.';
    END IF;
END $$;

-- Existing cost_state is the authoritative carrying total. Legacy rows did not
-- retain exact remaining layer values, so distribute that total deterministically
-- over remaining FIFO layers and reject any quantity/value inconsistency.
WITH weighted AS (
    SELECT l.tenant_id,l.legal_entity_id,l.id,l.product_variant_id,
           l.remaining_quantity*l.unit_cost AS nominal_value,
           s.carrying_value,
           sum(l.remaining_quantity*l.unit_cost) OVER (PARTITION BY l.tenant_id,l.legal_entity_id,l.product_variant_id) AS nominal_total,
           row_number() OVER (PARTITION BY l.tenant_id,l.legal_entity_id,l.product_variant_id ORDER BY l.effective_at,l.id) AS row_number,
           count(*) OVER (PARTITION BY l.tenant_id,l.legal_entity_id,l.product_variant_id) AS row_count
    FROM business_inventory.cost_layer l
    JOIN business_inventory.cost_state s ON s.tenant_id=l.tenant_id
      AND s.legal_entity_id=l.legal_entity_id AND s.product_variant_id=l.product_variant_id
      AND s.costing_method='FIFO'
    WHERE l.remaining_carrying_value IS NULL AND l.remaining_quantity>0
), shares AS (
    SELECT *, CASE WHEN row_number=row_count
        THEN carrying_value-coalesce(sum(round(carrying_value*nominal_value/nullif(nominal_total,0),6))
             FILTER (WHERE row_number<row_count) OVER (PARTITION BY tenant_id,legal_entity_id,product_variant_id),0)
        ELSE round(carrying_value*nominal_value/nullif(nominal_total,0),6)
    END AS exact_value
    FROM weighted
)
UPDATE business_inventory.cost_layer l
SET remaining_carrying_value=s.exact_value
FROM shares s
WHERE l.tenant_id=s.tenant_id AND l.legal_entity_id=s.legal_entity_id AND l.id=s.id;
UPDATE business_inventory.cost_layer SET remaining_carrying_value=0
WHERE remaining_carrying_value IS NULL;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM business_inventory.cost_state s
        WHERE s.costing_method='FIFO' AND (
            s.quantity<>(SELECT coalesce(sum(l.remaining_quantity),0) FROM business_inventory.cost_layer l
                WHERE l.tenant_id=s.tenant_id AND l.legal_entity_id=s.legal_entity_id AND l.product_variant_id=s.product_variant_id)
            OR s.carrying_value<>(SELECT coalesce(sum(l.remaining_carrying_value),0) FROM business_inventory.cost_layer l
                WHERE l.tenant_id=s.tenant_id AND l.legal_entity_id=s.legal_entity_id AND l.product_variant_id=s.product_variant_id)
        )
    ) THEN
        RAISE EXCEPTION 'Legacy FIFO layers do not reconcile to authoritative cost_state; refusing lossy upgrade.';
    END IF;
END $$;
ALTER TABLE business_inventory.cost_layer
    ALTER COLUMN remaining_carrying_value SET DEFAULT 0,
    ALTER COLUMN remaining_carrying_value SET NOT NULL;
ALTER TABLE business_inventory.cost_layer
    ADD CONSTRAINT cost_layer_remaining_value_nonnegative
    CHECK (remaining_carrying_value >= 0);

ALTER TABLE business_inventory.cost_layer_consumption
    ALTER COLUMN value_amount SET NOT NULL,
    ALTER COLUMN value_amount SET DEFAULT 0;
ALTER TABLE business_inventory.cost_layer_consumption
    ALTER COLUMN value_amount SET DEFAULT 0,
    ALTER COLUMN value_amount SET NOT NULL;
ALTER TABLE business_inventory.cost_layer_consumption
    ADD CONSTRAINT cost_layer_consumption_value_nonnegative
    CHECK (value_amount >= 0);

CREATE TABLE business_inventory.inventory_value_correction (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    product_variant_id uuid NOT NULL,
    correction_scope varchar(24) NOT NULL CHECK (correction_scope IN ('CurrentStock','SourceReceipt')),
    costing_method varchar(20) NOT NULL CHECK (costing_method IN ('MovingAverage','FIFO')),
    requested_signed_value_delta numeric(20,6) NOT NULL CHECK (requested_signed_value_delta <> 0),
    posted_signed_value_delta numeric(20,6) NOT NULL CHECK (posted_signed_value_delta <> 0),
    unapplied_consumed_value_delta numeric(20,6) NOT NULL DEFAULT 0,
    currency_code char(3) NOT NULL,
    base_currency_code char(3) NOT NULL,
    exchange_rate numeric(20,10) NOT NULL CHECK (exchange_rate > 0),
    exchange_rate_snapshot_reference varchar(200),
    quantity_snapshot numeric(20,6) NOT NULL CHECK (quantity_snapshot > 0),
    cost_state_version bigint NOT NULL CHECK (cost_state_version > 0),
    posting_date date NOT NULL,
    effective_at timestamptz NOT NULL,
    source_module varchar(40) NOT NULL,
    source_document_reference varchar(240) NOT NULL,
    source_line_reference varchar(240),
    original_receipt_movement_id uuid,
    reason_code varchar(64) NOT NULL,
    status varchar(24) NOT NULL DEFAULT 'PendingApproval' CHECK (status = 'PendingApproval'),
    idempotency_key varchar(200) NOT NULL,
    request_hash char(64) NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL,
    CHECK (requested_signed_value_delta = posted_signed_value_delta + unapplied_consumed_value_delta),
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,legal_entity_id,id),
    UNIQUE (tenant_id,legal_entity_id,idempotency_key),
    FOREIGN KEY (tenant_id,legal_entity_id,product_variant_id)
        REFERENCES business_inventory.product_inventory_profile(tenant_id,legal_entity_id,product_variant_id),
    FOREIGN KEY (tenant_id,legal_entity_id,original_receipt_movement_id)
        REFERENCES business_inventory.stock_movement_entry(tenant_id,legal_entity_id,id)
);
CREATE INDEX inventory_value_correction_review_idx
    ON business_inventory.inventory_value_correction(tenant_id,legal_entity_id,created_at DESC,id DESC);
CREATE INDEX inventory_value_correction_valuation_idx
    ON business_inventory.inventory_value_correction(tenant_id,legal_entity_id,product_variant_id,effective_at,id);

CREATE TABLE business_inventory.inventory_value_correction_allocation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    correction_id uuid NOT NULL,
    cost_layer_id uuid,
    source_valuation_id uuid,
    source_movement_id uuid,
    quantity_basis numeric(20,6) NOT NULL CHECK (quantity_basis > 0),
    signed_value_delta numeric(20,6) NOT NULL,
    resulting_carrying_value numeric(20,6) NOT NULL CHECK (resulting_carrying_value >= 0),
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,legal_entity_id,correction_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id,correction_id)
        REFERENCES business_inventory.inventory_value_correction(tenant_id,legal_entity_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id,cost_layer_id)
        REFERENCES business_inventory.cost_layer(tenant_id,legal_entity_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id,source_valuation_id)
        REFERENCES business_inventory.valuation_entry(tenant_id,legal_entity_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id,source_movement_id)
        REFERENCES business_inventory.stock_movement_entry(tenant_id,legal_entity_id,id),
    CHECK ((cost_layer_id IS NULL) = (source_valuation_id IS NULL)),
    CHECK ((source_valuation_id IS NULL) = (source_movement_id IS NULL))
);
CREATE INDEX inventory_value_correction_allocation_source_idx
    ON business_inventory.inventory_value_correction_allocation(tenant_id,legal_entity_id,source_valuation_id,correction_id);

CREATE TABLE business_inventory.inventory_value_correction_event (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    correction_id uuid NOT NULL,
    event_type varchar(16) NOT NULL CHECK (event_type IN ('Posted','Stale')),
    actor_id uuid NOT NULL,
    accounting_fact_id uuid,
    occurred_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,legal_entity_id,correction_id),
    UNIQUE (tenant_id,legal_entity_id,accounting_fact_id),
    FOREIGN KEY (tenant_id,legal_entity_id,correction_id)
        REFERENCES business_inventory.inventory_value_correction(tenant_id,legal_entity_id,id),
    CHECK ((event_type = 'Posted') = (accounting_fact_id IS NOT NULL))
);

GRANT SELECT, INSERT, UPDATE ON business_inventory.inventory_value_correction TO erp_app;
GRANT SELECT, INSERT ON business_inventory.inventory_value_correction_allocation,
    business_inventory.inventory_value_correction_event TO erp_app;
DO $$
DECLARE table_name text;
BEGIN
    FOREACH table_name IN ARRAY ARRAY['inventory_value_correction','inventory_value_correction_allocation','inventory_value_correction_event'] LOOP
        EXECUTE format('ALTER TABLE business_inventory.%I ENABLE ROW LEVEL SECURITY', table_name);
        EXECUTE format('ALTER TABLE business_inventory.%I FORCE ROW LEVEL SECURITY', table_name);
        EXECUTE format('CREATE POLICY tenant_isolation ON business_inventory.%I USING (tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
        EXECUTE format('CREATE TRIGGER %I BEFORE UPDATE OR DELETE ON business_inventory.%I FOR EACH ROW EXECUTE FUNCTION business_inventory.reject_history_mutation()', table_name || '_immutable', table_name);
    END LOOP;
END $$;
