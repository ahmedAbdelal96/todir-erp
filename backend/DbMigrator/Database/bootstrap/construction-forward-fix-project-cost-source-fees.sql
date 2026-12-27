ALTER TABLE business_construction.funding
    ADD COLUMN IF NOT EXISTS project_cost_fact_id uuid;

CREATE UNIQUE INDEX IF NOT EXISTS ux_construction_funding_project_cost_fact
    ON business_construction.funding(tenant_id, legal_entity_id, project_cost_fact_id)
    WHERE project_cost_fact_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS ix_construction_funding_project_cost_fact
    ON business_construction.funding(tenant_id, project_cost_fact_id)
    WHERE project_cost_fact_id IS NOT NULL;
