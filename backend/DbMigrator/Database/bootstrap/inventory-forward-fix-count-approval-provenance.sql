ALTER TABLE business_inventory.physical_count
  ADD COLUMN IF NOT EXISTS approval_policy_version bigint,
  ADD COLUMN IF NOT EXISTS approval_count_version bigint;
