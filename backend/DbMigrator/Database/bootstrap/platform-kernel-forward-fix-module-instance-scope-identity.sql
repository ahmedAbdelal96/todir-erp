-- PostgreSQL UNIQUE constraints treat NULL values as distinct, so the original
-- composite constraint did not prevent duplicate tenant-scoped module instances.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM platform.module_instance
        WHERE scope_type = 'tenant'
        GROUP BY tenant_id, module_id
        HAVING count(*) > 1
    ) OR EXISTS (
        SELECT 1
        FROM platform.module_instance
        WHERE scope_type = 'legal_entity'
        GROUP BY tenant_id, module_id, scope_id
        HAVING count(*) > 1
    ) THEN
        RAISE EXCEPTION 'platform.module_instance_scope_identity_conflict';
    END IF;

    IF EXISTS (
        SELECT 1
        FROM platform.module_instance
        WHERE (scope_type = 'tenant' AND scope_id IS NOT NULL)
           OR (scope_type = 'legal_entity' AND scope_id IS NULL)
    ) THEN
        RAISE EXCEPTION 'platform.module_instance_scope_identity_invalid';
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_module_instance_tenant_identity
    ON platform.module_instance (tenant_id, module_id)
    WHERE scope_type = 'tenant';

CREATE UNIQUE INDEX IF NOT EXISTS ux_module_instance_legal_entity_identity
    ON platform.module_instance (tenant_id, module_id, scope_id)
    WHERE scope_type = 'legal_entity';

ALTER TABLE platform.module_instance
    ADD CONSTRAINT module_instance_scope_identity_check
    CHECK (
        (scope_type = 'tenant' AND scope_id IS NULL)
        OR (scope_type = 'legal_entity' AND scope_id IS NOT NULL)
    ) NOT VALID;

ALTER TABLE platform.module_instance
    VALIDATE CONSTRAINT module_instance_scope_identity_check;

ALTER TABLE platform.module_operation
    ADD COLUMN IF NOT EXISTS operation_step text NOT NULL DEFAULT 'requested',
    ADD COLUMN IF NOT EXISTS lease_until timestamp with time zone,
    ADD COLUMN IF NOT EXISTS attempt_count integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS result_json jsonb,
    ADD COLUMN IF NOT EXISTS updated_at timestamp with time zone NOT NULL DEFAULT now();

ALTER TABLE platform.module_operation
    ADD CONSTRAINT module_operation_attempt_count_check CHECK (attempt_count >= 0) NOT VALID;

ALTER TABLE platform.module_operation
    VALIDATE CONSTRAINT module_operation_attempt_count_check;
