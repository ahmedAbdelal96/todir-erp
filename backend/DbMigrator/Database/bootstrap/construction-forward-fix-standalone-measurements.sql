ALTER TABLE business_construction.activity
    ALTER COLUMN work_package_id DROP NOT NULL;

COMMENT ON COLUMN business_construction.activity.work_package_id IS
    'Optional for site-scoped Measurement and Note observations recorded before a work package exists.';
