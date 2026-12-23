ALTER TABLE platform.tenant
    ADD COLUMN IF NOT EXISTS module_entitlement_mode text NOT NULL DEFAULT 'CommercialManaged';

ALTER TABLE platform.tenant
    ADD COLUMN IF NOT EXISTS legacy_module_ids jsonb NOT NULL DEFAULT '[]'::jsonb;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
          FROM pg_constraint
         WHERE conrelid = 'platform.tenant'::regclass
           AND conname = 'ck_tenant_module_entitlement_mode'
    ) THEN
        ALTER TABLE platform.tenant
            ADD CONSTRAINT ck_tenant_module_entitlement_mode
            CHECK (module_entitlement_mode IN ('LegacyGrandfathered', 'CommercialManaged'));
    END IF;
END
$$;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
          FROM pg_constraint
         WHERE conrelid = 'platform.tenant'::regclass
           AND conname = 'ck_tenant_legacy_module_ids_array'
    ) THEN
        ALTER TABLE platform.tenant
            ADD CONSTRAINT ck_tenant_legacy_module_ids_array
            CHECK (jsonb_typeof(legacy_module_ids) = 'array');
    END IF;
END
$$;

-- Copy only positive pre-existing Platform entitlement evidence for already
-- active tenants. The explicit module set prevents future purchasable modules
-- from inheriting legacy access. Managed tenants and new rows stay fail-closed.
UPDATE platform.tenant AS tenant
   SET module_entitlement_mode = 'LegacyGrandfathered',
       legacy_module_ids = (
           SELECT snapshot.modules
             FROM platform.entitlement_snapshot AS snapshot
            WHERE snapshot.tenant_id = tenant.id
            ORDER BY snapshot.snapshot_version DESC
            LIMIT 1
       )
 WHERE tenant.status = 'Active'
   AND EXISTS (
       SELECT 1
         FROM platform.entitlement_snapshot AS snapshot
        WHERE snapshot.tenant_id = tenant.id
          AND jsonb_typeof(snapshot.modules) = 'array'
          AND jsonb_array_length(snapshot.modules) > 0
   )
   AND EXISTS (
       SELECT 1
         FROM platform.membership AS membership
        WHERE membership.tenant_id = tenant.id
          AND membership.status = 'Active'
   )
   AND NOT EXISTS (SELECT 1 FROM platform.control_plane_provisioning p WHERE p.tenant_id = tenant.id)
   AND NOT EXISTS (SELECT 1 FROM platform.control_plane_trial trial WHERE trial.tenant_id = tenant.id)
   AND NOT EXISTS (SELECT 1 FROM platform.control_plane_subscription subscription WHERE subscription.tenant_id = tenant.id)
   AND NOT EXISTS (SELECT 1 FROM platform.control_plane_access_restriction restriction WHERE restriction.tenant_id = tenant.id)
   AND tenant.module_entitlement_mode = 'CommercialManaged';

-- Runtime may maintain the tenant's existing lifecycle fields but cannot insert
-- or mutate the compatibility marker. Only the migration owner can classify it.
REVOKE INSERT, UPDATE ON TABLE platform.tenant FROM PUBLIC, erp_app;
GRANT INSERT (id, slug, display_name, status, created_at, version, login_domain, normalized_login_domain)
    ON TABLE platform.tenant TO erp_app;
GRANT UPDATE (status, version, login_domain, normalized_login_domain)
    ON TABLE platform.tenant TO erp_app;
