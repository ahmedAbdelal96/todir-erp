-- R07 Brokers, Attribution, Commissions & Recovery + R08 Development Cost Attribution, Allocation & Assigned Rights

CREATE TABLE business_real_estate.commission_agreement (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    agreement_code text NOT NULL,
    title text NOT NULL,
    beneficiary_kind text NOT NULL CHECK (beneficiary_kind IN ('ExternalBroker', 'InternalSalesperson', 'Agency')),
    party_id uuid NULL,
    employment_id uuid NULL,
    development_id uuid NULL,
    currency_code text NOT NULL,
    state text NOT NULL CHECK (state IN ('Active', 'Suspended', 'Closed')),
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, agreement_code),
    CHECK (
        (beneficiary_kind IN ('ExternalBroker', 'Agency') AND party_id IS NOT NULL AND employment_id IS NULL) OR
        (beneficiary_kind = 'InternalSalesperson' AND employment_id IS NOT NULL AND party_id IS NULL)
    )
);

CREATE TABLE business_real_estate.commission_agreement_version (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    agreement_id uuid NOT NULL,
    version_number integer NOT NULL,
    effective_from date NOT NULL,
    effective_to date NULL,
    rate_percent numeric(9,4) NOT NULL CHECK (rate_percent >= 0 AND rate_percent <= 100),
    fixed_amount numeric(18,4) NULL CHECK (fixed_amount IS NULL OR fixed_amount >= 0),
    max_cap_amount numeric(18,4) NULL CHECK (max_cap_amount IS NULL OR max_cap_amount >= 0),
    excluded_components text[] NOT NULL DEFAULT '{}',
    earning_trigger text NOT NULL CHECK (earning_trigger IN ('Signing', 'CollectionThreshold', 'Milestone')),
    collection_threshold_percent numeric(9,4) NULL CHECK (collection_threshold_percent IS NULL OR (collection_threshold_percent > 0 AND collection_threshold_percent <= 100)),
    signing_share_percent numeric(9,4) NULL CHECK (signing_share_percent IS NULL OR (signing_share_percent >= 0 AND signing_share_percent <= 100)),
    clawback_on_cancellation boolean NOT NULL DEFAULT true,
    policy_reference text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, agreement_id, version_number),
    FOREIGN KEY (tenant_id, legal_entity_id, agreement_id) REFERENCES business_real_estate.commission_agreement(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.contract_attribution (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    contract_id uuid NOT NULL,
    contract_revision integer NOT NULL,
    crm_reference text NULL,
    attribution_mode text NOT NULL CHECK (attribution_mode IN ('Direct', 'ExternalBroker', 'Shared')),
    state text NOT NULL CHECK (state IN ('Active', 'Disputed', 'Superseded')),
    dispute_reason text NULL,
    evidence_reference text NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract(tenant_id, legal_entity_id, id)
);

CREATE UNIQUE INDEX contract_attribution_active_uniq ON business_real_estate.contract_attribution
    (tenant_id, legal_entity_id, contract_id) WHERE state = 'Active';

CREATE TABLE business_real_estate.contract_attribution_split (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    attribution_id uuid NOT NULL,
    agreement_id uuid NOT NULL,
    agreement_version_id uuid NOT NULL,
    beneficiary_kind text NOT NULL CHECK (beneficiary_kind IN ('ExternalBroker', 'InternalSalesperson', 'Agency')),
    party_id uuid NULL,
    employment_id uuid NULL,
    split_percent numeric(9,4) NOT NULL CHECK (split_percent > 0 AND split_percent <= 100),
    role_label text NOT NULL,
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, attribution_id) REFERENCES business_real_estate.contract_attribution(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, agreement_id) REFERENCES business_real_estate.commission_agreement(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, agreement_version_id) REFERENCES business_real_estate.commission_agreement_version(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.commission_entitlement (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    contract_id uuid NOT NULL,
    attribution_id uuid NOT NULL,
    split_id uuid NOT NULL,
    agreement_id uuid NOT NULL,
    agreement_version_id uuid NOT NULL,
    source_occurrence_key text NOT NULL,
    stage_code text NOT NULL CHECK (stage_code IN ('Estimated', 'Calculated', 'EligibleEarned', 'ApprovedPayable', 'Paid', 'Recovered')),
    commission_base_amount numeric(18,4) NOT NULL,
    excluded_amount numeric(18,4) NOT NULL DEFAULT 0,
    calculated_amount numeric(18,4) NOT NULL,
    earned_amount numeric(18,4) NOT NULL DEFAULT 0,
    payable_amount numeric(18,4) NOT NULL DEFAULT 0,
    paid_amount numeric(18,4) NOT NULL DEFAULT 0,
    recoverable_amount numeric(18,4) NOT NULL DEFAULT 0,
    recovered_amount numeric(18,4) NOT NULL DEFAULT 0,
    currency_code text NOT NULL,
    qualified_collected_amount numeric(18,4) NOT NULL DEFAULT 0,
    owner_settlement_module text NULL,
    owner_settlement_ref text NULL,
    evidence_reference text NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, source_occurrence_key),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, attribution_id) REFERENCES business_real_estate.contract_attribution(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, split_id) REFERENCES business_real_estate.contract_attribution_split(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.commission_event (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    entitlement_id uuid NOT NULL,
    event_kind text NOT NULL CHECK (event_kind IN ('Calculated', 'EarnedProgressed', 'PayableRequested', 'Settled', 'ClawbackRecorded', 'Recovered')),
    amount_delta numeric(18,4) NOT NULL,
    currency_code text NOT NULL,
    owner_module text NULL,
    owner_reference text NULL,
    operation_key text NOT NULL,
    evidence_reference text NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_key),
    FOREIGN KEY (tenant_id, legal_entity_id, entitlement_id) REFERENCES business_real_estate.commission_entitlement(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.development_cost_pool (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    development_id uuid NOT NULL,
    pool_code text NOT NULL,
    display_name text NOT NULL,
    scope_kind text NOT NULL CHECK (scope_kind IN ('Development', 'Location', 'Unit')),
    location_id uuid NULL,
    property_unit_id uuid NULL,
    allocation_method text NOT NULL CHECK (allocation_method IN ('Direct', 'MeasuredArea', 'PlannedArea', 'EqualCount', 'RelativeValue')),
    currency_code text NOT NULL,
    policy_reference text NOT NULL,
    state text NOT NULL CHECK (state IN ('Active', 'Closed')),
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, pool_code),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.cost_source_attribution (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    development_id uuid NOT NULL,
    project_id uuid NOT NULL,
    source_fact_id uuid NOT NULL,
    source_module text NOT NULL,
    source_document_id text NOT NULL,
    cost_category text NOT NULL,
    pool_id uuid NULL,
    target_scope_kind text NOT NULL CHECK (target_scope_kind IN ('Development', 'Location', 'Unit')),
    target_location_id uuid NULL,
    target_unit_id uuid NULL,
    source_amount numeric(18,4) NOT NULL,
    attributed_amount numeric(18,4) NOT NULL,
    currency_code text NOT NULL,
    fact_date date NOT NULL,
    state text NOT NULL CHECK (state IN ('Active', 'Reversed')),
    correction_of_id uuid NULL,
    operation_key text NOT NULL,
    evidence_reference text NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_key),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, pool_id) REFERENCES business_real_estate.development_cost_pool(tenant_id, legal_entity_id, id)
);

CREATE UNIQUE INDEX cost_source_attribution_pool_uniq ON business_real_estate.cost_source_attribution
    (tenant_id, legal_entity_id, source_fact_id, pool_id) WHERE state = 'Active' AND pool_id IS NOT NULL;

CREATE TABLE business_real_estate.cost_allocation_run (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    development_id uuid NOT NULL,
    pool_id uuid NOT NULL,
    run_number text NOT NULL,
    allocation_method text NOT NULL,
    driver_basis text NOT NULL,
    currency_code text NOT NULL,
    eligible_amount numeric(18,4) NOT NULL,
    allocated_amount numeric(18,4) NOT NULL,
    unallocated_amount numeric(18,4) NOT NULL,
    rounding_residual numeric(18,4) NOT NULL,
    total_weight numeric(18,4) NOT NULL,
    prior_run_id uuid NULL,
    is_correction boolean NOT NULL DEFAULT false,
    policy_reference text NOT NULL,
    operation_key text NOT NULL,
    actor_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_key),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, pool_id) REFERENCES business_real_estate.development_cost_pool(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.cost_allocation_line (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    run_id uuid NOT NULL,
    property_unit_id uuid NOT NULL,
    unit_code_snapshot text NOT NULL,
    weight numeric(18,4) NOT NULL,
    raw_share numeric(18,8) NOT NULL,
    rounded_share numeric(18,4) NOT NULL,
    residual_adjustment numeric(18,4) NOT NULL,
    final_amount numeric(18,4) NOT NULL,
    currency_code text NOT NULL,
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, run_id) REFERENCES business_real_estate.cost_allocation_run(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_real_estate.assigned_collection_right (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    development_id uuid NOT NULL,
    contract_id uuid NOT NULL,
    beneficiary_party_id uuid NOT NULL,
    assigned_amount numeric(18,4) NOT NULL CHECK (assigned_amount > 0),
    currency_code text NOT NULL,
    effective_from date NOT NULL,
    effective_to date NULL,
    authority_reference text NOT NULL,
    evidence_reference text NOT NULL,
    state text NOT NULL CHECK (state IN ('Active', 'Released')),
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development(tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract(tenant_id, legal_entity_id, id)
);

DO $$
DECLARE
    tbl text;
BEGIN
    FOREACH tbl IN ARRAY ARRAY[
        'commission_agreement',
        'commission_agreement_version',
        'contract_attribution',
        'contract_attribution_split',
        'commission_entitlement',
        'commission_event',
        'development_cost_pool',
        'cost_source_attribution',
        'cost_allocation_run',
        'cost_allocation_line',
        'assigned_collection_right'
    ]
    LOOP
        EXECUTE format('ALTER TABLE business_real_estate.%I ENABLE ROW LEVEL SECURITY;', tbl);
        EXECUTE format('ALTER TABLE business_real_estate.%I FORCE ROW LEVEL SECURITY;', tbl);
        EXECUTE format(
            'CREATE POLICY tenant_entity_scope ON business_real_estate.%I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid AND legal_entity_id = nullif(current_setting(''app.legal_entity_id'', true), '''')::uuid);',
            tbl
        );
        EXECUTE format('GRANT SELECT, INSERT, UPDATE ON business_real_estate.%I TO erp_app;', tbl);
    END LOOP;

    FOREACH tbl IN ARRAY ARRAY[
        'commission_agreement_version',
        'commission_event',
        'cost_allocation_run',
        'cost_allocation_line'
    ]
    LOOP
        EXECUTE format('REVOKE UPDATE, DELETE, TRUNCATE ON business_real_estate.%I FROM erp_app;', tbl);
    END LOOP;
END $$;
