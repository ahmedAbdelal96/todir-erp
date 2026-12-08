ALTER TABLE business_inventory.physical_count
  DROP CONSTRAINT IF EXISTS physical_count_status_check;

ALTER TABLE business_inventory.physical_count
  ADD CONSTRAINT physical_count_status_check
  CHECK (status IN ('Draft','Counting','PendingApproval','Approved','Posted','Cancelled'));

ALTER TABLE business_inventory.physical_count
  ADD COLUMN IF NOT EXISTS submitted_by uuid,
  ADD COLUMN IF NOT EXISTS submitted_at timestamptz,
  ADD COLUMN IF NOT EXISTS approved_by uuid,
  ADD COLUMN IF NOT EXISTS approved_at timestamptz;

DO $$
DECLARE table_name text;
BEGIN
  FOREACH table_name IN ARRAY ARRAY['physical_count'] LOOP
    EXECUTE format('ALTER TABLE business_inventory.%I ENABLE ROW LEVEL SECURITY', table_name);
    EXECUTE format('ALTER TABLE business_inventory.%I FORCE ROW LEVEL SECURITY', table_name);
  END LOOP;
END $$;
