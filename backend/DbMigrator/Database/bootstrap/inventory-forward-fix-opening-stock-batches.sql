-- Opening imports are Inventory-owned; each accepted row still uses the canonical movement/valuation/Ledger transaction.
CREATE TABLE IF NOT EXISTS business_inventory.opening_stock_batch (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    idempotency_key varchar(200) NOT NULL,
    request_hash char(64) NOT NULL,
    status varchar(20) NOT NULL DEFAULT 'Draft',
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,legal_entity_id,id),
    UNIQUE (tenant_id,legal_entity_id,idempotency_key),
    CHECK (status IN ('Draft','PartiallyPosted','Posted','Failed'))
);

CREATE TABLE IF NOT EXISTS business_inventory.opening_stock_batch_line (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    batch_id uuid NOT NULL,
    line_number integer NOT NULL,
    external_line_identity varchar(120) NOT NULL,
    request_payload jsonb NOT NULL,
    request_hash char(64) NOT NULL,
    status varchar(16) NOT NULL DEFAULT 'Draft',
    operation_id uuid,
    error_code varchar(120),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,legal_entity_id,batch_id,id),
    UNIQUE (tenant_id,legal_entity_id,batch_id,line_number),
    UNIQUE (tenant_id,legal_entity_id,batch_id,external_line_identity),
    FOREIGN KEY (tenant_id,legal_entity_id,batch_id)
        REFERENCES business_inventory.opening_stock_batch(tenant_id,legal_entity_id,id),
    FOREIGN KEY (tenant_id,legal_entity_id,operation_id)
        REFERENCES business_inventory.inventory_operation(tenant_id,legal_entity_id,id),
    CHECK (line_number > 0),
    CHECK (status IN ('Draft','Failed','Posted')),
    CHECK ((status='Posted' AND operation_id IS NOT NULL AND error_code IS NULL)
        OR (status<>'Posted' AND operation_id IS NULL))
);

CREATE INDEX IF NOT EXISTS ix_inventory_opening_batch_status
    ON business_inventory.opening_stock_batch(tenant_id,legal_entity_id,status,updated_at);
CREATE INDEX IF NOT EXISTS ix_inventory_opening_batch_lines
    ON business_inventory.opening_stock_batch_line(tenant_id,legal_entity_id,batch_id,line_number);

CREATE OR REPLACE FUNCTION business_inventory.prevent_posted_opening_batch_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE current_batch_status text;
DECLARE has_posted boolean;
DECLARE has_unposted boolean;
BEGIN
    IF TG_TABLE_NAME='opening_stock_batch' THEN
        IF TG_OP='INSERT' THEN
            IF NEW.status<>'Draft' THEN
                RAISE EXCEPTION 'An opening stock batch must be created as Draft';
            END IF;
            RETURN NEW;
        END IF;
        IF TG_OP='DELETE' THEN
            RAISE EXCEPTION 'Opening stock batches cannot be deleted';
        END IF;
        IF OLD.status='Posted' THEN
            RAISE EXCEPTION 'A posted opening stock batch is immutable';
        END IF;
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id
            OR NEW.legal_entity_id IS DISTINCT FROM OLD.legal_entity_id
            OR NEW.id IS DISTINCT FROM OLD.id
            OR NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key
            OR NEW.request_hash IS DISTINCT FROM OLD.request_hash
            OR NEW.created_by IS DISTINCT FROM OLD.created_by
            OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
            RAISE EXCEPTION 'Opening stock batch identity is immutable';
        END IF;
        IF NEW.status NOT IN ('Draft','PartiallyPosted','Posted','Failed') THEN
            RAISE EXCEPTION 'Invalid opening stock batch state transition';
        END IF;
        SELECT EXISTS(SELECT 1 FROM business_inventory.opening_stock_batch_line l
            WHERE l.tenant_id=OLD.tenant_id AND l.legal_entity_id=OLD.legal_entity_id
              AND l.batch_id=OLD.id AND l.status='Posted'),
               EXISTS(SELECT 1 FROM business_inventory.opening_stock_batch_line l
            WHERE l.tenant_id=OLD.tenant_id AND l.legal_entity_id=OLD.legal_entity_id
              AND l.batch_id=OLD.id AND l.status<>'Posted')
          INTO has_posted,has_unposted;
        IF NEW.status='Posted' AND (has_unposted OR NOT has_posted) THEN
            RAISE EXCEPTION 'An opening stock batch cannot post until every line is linked and posted';
        END IF;
        IF NEW.status='PartiallyPosted' AND (NOT has_posted OR NOT has_unposted) THEN
            RAISE EXCEPTION 'A partially posted batch requires posted and unposted lines';
        END IF;
        IF NEW.status='Failed' AND has_posted THEN
            RAISE EXCEPTION 'A batch with posted rows cannot be marked wholly failed';
        END IF;
        RETURN NEW;
    END IF;

    IF TG_OP='INSERT' THEN
        SELECT status INTO current_batch_status FROM business_inventory.opening_stock_batch
          WHERE tenant_id=NEW.tenant_id AND legal_entity_id=NEW.legal_entity_id AND id=NEW.batch_id;
        IF current_batch_status IS DISTINCT FROM 'Draft' OR NEW.status<>'Draft' OR NEW.operation_id IS NOT NULL THEN
            RAISE EXCEPTION 'Opening stock lines can only be added to a draft batch';
        END IF;
        RETURN NEW;
    END IF;
    IF TG_OP='DELETE' THEN
        RAISE EXCEPTION 'Opening stock batch lines cannot be deleted';
    END IF;

    SELECT status INTO current_batch_status FROM business_inventory.opening_stock_batch
      WHERE tenant_id=OLD.tenant_id AND legal_entity_id=OLD.legal_entity_id AND id=OLD.batch_id;
    IF current_batch_status='Posted' OR OLD.status='Posted' THEN
        RAISE EXCEPTION 'A posted opening stock batch line is immutable';
    END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id
        OR NEW.legal_entity_id IS DISTINCT FROM OLD.legal_entity_id
        OR NEW.id IS DISTINCT FROM OLD.id
        OR NEW.batch_id IS DISTINCT FROM OLD.batch_id
        OR NEW.line_number IS DISTINCT FROM OLD.line_number
        OR NEW.external_line_identity IS DISTINCT FROM OLD.external_line_identity
        OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
        RAISE EXCEPTION 'Opening stock line request identity is immutable';
    END IF;
    IF (NEW.request_payload IS DISTINCT FROM OLD.request_payload OR NEW.request_hash IS DISTINCT FROM OLD.request_hash)
        AND (OLD.operation_id IS NOT NULL OR current_batch_status='Posted' OR NEW.status<>'Draft'
            OR NEW.operation_id IS NOT NULL OR NEW.error_code IS NOT NULL) THEN
        RAISE EXCEPTION 'Opening stock request can only be corrected before posting';
    END IF;
    IF NEW.request_payload IS DISTINCT FROM OLD.request_payload OR NEW.request_hash IS DISTINCT FROM OLD.request_hash THEN
        RETURN NEW;
    END IF;
    IF NEW.status NOT IN ('Failed','Posted') THEN
        RAISE EXCEPTION 'Invalid opening stock line state transition';
    END IF;
    IF NEW.status='Failed' AND (NEW.operation_id IS NOT NULL OR NEW.error_code IS NULL) THEN
        RAISE EXCEPTION 'A failed opening stock line cannot carry a movement operation';
    END IF;
    IF NEW.status='Posted' AND (NEW.operation_id IS NULL OR NEW.error_code IS NOT NULL
        OR NOT EXISTS(SELECT 1 FROM business_inventory.inventory_operation o
            WHERE o.tenant_id=NEW.tenant_id AND o.legal_entity_id=NEW.legal_entity_id
              AND o.id=NEW.operation_id AND o.operation_type='Opening' AND o.status='Confirmed'
              AND o.source_module='inventory' AND o.source_document_id=NEW.batch_id
              AND o.idempotency_key LIKE 'opening:' || replace(NEW.batch_id::text,'-','') || ':%')) THEN
        RAISE EXCEPTION 'A posted opening stock line requires its confirmed Inventory operation';
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS tr_inventory_opening_batch_immutable ON business_inventory.opening_stock_batch;
CREATE TRIGGER tr_inventory_opening_batch_immutable
    BEFORE INSERT OR UPDATE OR DELETE ON business_inventory.opening_stock_batch
    FOR EACH ROW EXECUTE FUNCTION business_inventory.prevent_posted_opening_batch_mutation();
DROP TRIGGER IF EXISTS tr_inventory_opening_line_immutable ON business_inventory.opening_stock_batch_line;
CREATE TRIGGER tr_inventory_opening_line_immutable
    BEFORE INSERT OR UPDATE OR DELETE ON business_inventory.opening_stock_batch_line
    FOR EACH ROW EXECUTE FUNCTION business_inventory.prevent_posted_opening_batch_mutation();

ALTER TABLE business_inventory.opening_stock_batch ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.opening_stock_batch FORCE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.opening_stock_batch_line ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_inventory.opening_stock_batch_line FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation ON business_inventory.opening_stock_batch;
CREATE POLICY tenant_isolation ON business_inventory.opening_stock_batch
    USING (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS tenant_isolation ON business_inventory.opening_stock_batch_line;
CREATE POLICY tenant_isolation ON business_inventory.opening_stock_batch_line
    USING (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid)
    WITH CHECK (tenant_id=NULLIF(current_setting('app.tenant_id',true),'')::uuid);
GRANT SELECT,INSERT,UPDATE ON business_inventory.opening_stock_batch,
    business_inventory.opening_stock_batch_line TO erp_app;
