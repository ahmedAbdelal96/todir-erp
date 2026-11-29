-- Durable retry keys for annual-budget creation. Keys are tenant-scoped and
-- remain internal operation identifiers rather than user-facing data.
ALTER TABLE business_planning.planning_cycle ADD COLUMN IF NOT EXISTS idempotency_key text;
ALTER TABLE business_planning.plan_version ADD COLUMN IF NOT EXISTS idempotency_key text;
ALTER TABLE business_planning.budget_baseline ADD COLUMN IF NOT EXISTS idempotency_key text;

CREATE UNIQUE INDEX IF NOT EXISTS ux_planning_cycle_idempotency
  ON business_planning.planning_cycle(tenant_id, idempotency_key)
  WHERE idempotency_key IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_plan_version_idempotency
  ON business_planning.plan_version(tenant_id, idempotency_key)
  WHERE idempotency_key IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_budget_baseline_idempotency
  ON business_planning.budget_baseline(tenant_id, idempotency_key)
  WHERE idempotency_key IS NOT NULL;
