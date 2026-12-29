CREATE TABLE IF NOT EXISTS business_real_estate.development (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_code text NOT NULL,
    display_name text NOT NULL,
    legal_seller_party_id uuid NOT NULL,
    jurisdiction_code text NOT NULL,
    seller_authority_reference text NULL,
    authority_evidence_reference text NULL,
    authority_state text NOT NULL DEFAULT 'Unverified',
    state text NOT NULL DEFAULT 'Draft',
    created_by uuid NOT NULL,
    updated_by uuid NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_code),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    FOREIGN KEY (tenant_id, updated_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (development_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,39}$'),
    CHECK (length(btrim(display_name)) BETWEEN 2 AND 160),
    CHECK (jurisdiction_code ~ '^[A-Z]{2}(-[A-Z0-9]{1,8})?$'),
    CHECK (authority_state IN ('Unverified','EvidenceRecorded','Verified','Rejected')),
    CHECK (state IN ('Draft','Active','Restricted','Archived')),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.development_project_scope (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    project_id uuid NOT NULL,
    scope_role text NOT NULL DEFAULT 'Execution',
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, development_id, project_id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (scope_role IN ('Execution','Cost','Both'))
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_location (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    parent_location_id uuid NULL,
    location_kind text NOT NULL,
    location_code text NOT NULL,
    display_name text NOT NULL,
    sort_order integer NOT NULL DEFAULT 0,
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    UNIQUE (tenant_id, development_id, parent_location_id, location_code),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, parent_location_id) REFERENCES business_real_estate.property_location (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (location_kind IN ('Parcel','Phase','Building','Floor','Section')),
    CHECK (location_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,39}$'),
    CHECK (length(btrim(display_name)) BETWEEN 1 AND 160),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_unit (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    location_id uuid NULL,
    unit_code text NOT NULL,
    unit_type text NOT NULL,
    purpose text NOT NULL,
    planned_area numeric(18,4) NULL,
    measured_area numeric(18,4) NULL,
    area_unit_code text NULL,
    measurement_basis text NULL,
    expected_delivery_date date NULL,
    release_state text NOT NULL DEFAULT 'Unreleased',
    operational_state text NOT NULL DEFAULT 'Active',
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    updated_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, unit_code),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, location_id) REFERENCES business_real_estate.property_location (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    FOREIGN KEY (tenant_id, updated_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (unit_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,39}$'),
    CHECK (unit_type IN ('Apartment','Villa','Commercial','Plot','Building','LandParcel','Other')),
    CHECK (purpose IN ('Residential','Commercial','Mixed','Land','Other')),
    CHECK (planned_area IS NULL OR planned_area > 0),
    CHECK (measured_area IS NULL OR measured_area > 0),
    CHECK ((planned_area IS NULL AND area_unit_code IS NULL) OR (planned_area IS NOT NULL AND area_unit_code IS NOT NULL AND measurement_basis IS NOT NULL)),
    CHECK (release_state IN ('Unreleased','Released','Withdrawn','Blocked')),
    CHECK (operational_state IN ('Active','Retired','Disputed')),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_unit_revision (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    unit_id uuid NOT NULL,
    revision integer NOT NULL,
    specification_reference text NULL,
    attributes jsonb NOT NULL DEFAULT '{}'::jsonb,
    planned_area numeric(18,4) NULL,
    measured_area numeric(18,4) NULL,
    measurement_basis text NULL,
    expected_delivery_date date NULL,
    reason text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, unit_id, revision),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, unit_id) REFERENCES business_real_estate.property_unit (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (revision > 0), CHECK (jsonb_typeof(attributes) = 'object'), CHECK (length(btrim(reason)) BETWEEN 3 AND 500)
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_release_event (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    unit_id uuid NOT NULL,
    from_state text NOT NULL,
    to_state text NOT NULL,
    authority_reference text NULL,
    authority_evidence_reference text NULL,
    evidence_reference text NULL,
    decision_reason text NOT NULL,
    authority_verified boolean NOT NULL DEFAULT false,
    actor_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, unit_id) REFERENCES business_real_estate.property_unit (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (from_state IN ('Unreleased','Released','Withdrawn','Blocked')),
    CHECK (to_state IN ('Unreleased','Released','Withdrawn','Blocked')),
    CHECK (from_state <> to_state), CHECK (length(btrim(decision_reason)) BETWEEN 3 AND 500),
    CHECK (to_state <> 'Released' OR (authority_verified AND authority_reference IS NOT NULL AND evidence_reference IS NOT NULL))
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_right (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    unit_id uuid NOT NULL,
    right_code text NOT NULL,
    right_kind text NOT NULL,
    authority_reference text NULL,
    authority_evidence_reference text NULL,
    is_exclusive boolean NOT NULL DEFAULT true,
    is_independence_verified boolean NOT NULL DEFAULT false,
    active boolean NOT NULL DEFAULT true,
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, right_code),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, unit_id) REFERENCES business_real_estate.property_unit (tenant_id, legal_entity_id, development_id, id),
    CHECK (right_kind IN ('Unit','Building','Plot','Parking','Storage','ExclusiveUse','Bundle')),
    CHECK (NOT is_independence_verified OR (right_kind IN ('Parking','Storage','Plot') AND authority_reference IS NOT NULL AND authority_evidence_reference IS NOT NULL AND length(btrim(authority_reference)) > 0 AND length(btrim(authority_evidence_reference)) > 0)),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.right_conflict_atom (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    unit_id uuid NOT NULL,
    atom_code text NOT NULL,
    authority_reference text NULL,
    authority_evidence_reference text NULL,
    verified boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, atom_code),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, unit_id) REFERENCES business_real_estate.property_unit (tenant_id, legal_entity_id, development_id, id),
    CHECK (atom_code ~ '^[A-Z0-9][A-Z0-9._/-]{0,59}$'),
    CHECK (NOT verified OR (authority_reference IS NOT NULL AND authority_evidence_reference IS NOT NULL))
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_right_atom (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    property_right_id uuid NOT NULL,
    atom_id uuid NOT NULL,
    PRIMARY KEY (tenant_id, property_right_id, atom_id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, property_right_id) REFERENCES business_real_estate.property_right (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, atom_id) REFERENCES business_real_estate.right_conflict_atom (tenant_id, legal_entity_id, development_id, id)
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_claim (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    claim_kind text NOT NULL,
    claim_state text NOT NULL,
    customer_party_id uuid NULL,
    expires_at timestamptz NULL,
    deposit_payment_id uuid NULL,
    disputed boolean NOT NULL DEFAULT false,
    source_reference text NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (claim_kind IN ('TemporaryHold','Reservation','EffectiveSale','DisputedBlock')),
    CHECK (claim_state IN ('Active','Expired','Released','Converted','Disputed')),
    CHECK (claim_kind <> 'TemporaryHold' OR expires_at IS NOT NULL),
    CHECK (version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.active_right_slot (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    atom_id uuid NOT NULL,
    claim_id uuid NOT NULL,
    occupied_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, atom_id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, atom_id) REFERENCES business_real_estate.right_conflict_atom (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, claim_id) REFERENCES business_real_estate.property_claim (tenant_id, legal_entity_id, development_id, id)
);

CREATE TABLE IF NOT EXISTS business_real_estate.claim_atom (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    claim_id uuid NOT NULL,
    atom_id uuid NOT NULL,
    PRIMARY KEY (tenant_id, claim_id, atom_id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, claim_id) REFERENCES business_real_estate.property_claim (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, atom_id) REFERENCES business_real_estate.right_conflict_atom (tenant_id, legal_entity_id, development_id, id)
);

CREATE TABLE IF NOT EXISTS business_real_estate.property_claim_event (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    claim_id uuid NOT NULL,
    event_type text NOT NULL,
    event_reason text NOT NULL,
    source_reference text NULL,
    actor_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, claim_id) REFERENCES business_real_estate.property_claim (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (event_type IN ('Held','Reserved','DepositLinked','Disputed','Released','Expired','Converted','SaleRecorded')),
    CHECK (length(btrim(event_reason)) BETWEEN 3 AND 500)
);

CREATE TABLE IF NOT EXISTS business_real_estate.command_operation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    operation_type text NOT NULL,
    idempotency_key text NOT NULL,
    payload_hash char(64) NOT NULL,
    result_reference uuid NULL,
    result_state text NOT NULL,
    actor_id uuid NOT NULL,
    correlation_id uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, operation_type, idempotency_key),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, actor_id) REFERENCES platform.identity (tenant_id, id),
    CHECK (length(btrim(idempotency_key)) BETWEEN 1 AND 200),
    CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);

CREATE TABLE IF NOT EXISTS business_real_estate.price_list (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    code text NOT NULL,
    display_name text NOT NULL,
    currency_code text NOT NULL,
    state text NOT NULL DEFAULT 'Draft',
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, code),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (currency_code ~ '^[A-Z]{3}$'), CHECK (state IN ('Draft','Published','Archived'))
);

CREATE TABLE IF NOT EXISTS business_real_estate.price_list_version (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    price_list_id uuid NOT NULL,
    revision integer NOT NULL,
    effective_from date NOT NULL,
    effective_to date NULL,
    version_state text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, price_list_id, revision),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, price_list_id) REFERENCES business_real_estate.price_list (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (revision > 0), CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CHECK (version_state IN ('Draft','Published','Superseded'))
);

CREATE TABLE IF NOT EXISTS business_real_estate.price_rule (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    price_list_version_id uuid NOT NULL,
    priority smallint NOT NULL,
    scope_kind text NOT NULL,
    scope_reference uuid NULL,
    unit_type text NULL,
    fixed_price numeric(20,6) NULL,
    area_rate numeric(20,6) NULL,
    area_basis text NULL,
    included_premium numeric(20,6) NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, price_list_version_id) REFERENCES business_real_estate.price_list_version (tenant_id, legal_entity_id, id),
    CHECK (priority BETWEEN 1 AND 4),
    CHECK (scope_kind IN ('Development','UnitType','Location','Unit')),
    CHECK ((scope_kind = 'Development' AND scope_reference IS NULL AND unit_type IS NULL)
        OR (scope_kind = 'UnitType' AND scope_reference IS NULL AND unit_type IS NOT NULL)
        OR (scope_kind IN ('Location','Unit') AND scope_reference IS NOT NULL AND unit_type IS NULL)),
    CHECK ((fixed_price IS NOT NULL AND fixed_price >= 0 AND area_rate IS NULL)
        OR (area_rate IS NOT NULL AND area_rate >= 0 AND fixed_price IS NULL)),
    CHECK (area_basis IS NULL OR area_basis IN ('Planned','Measured')),
    CHECK (included_premium >= 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.payment_plan_template (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    code text NOT NULL,
    display_name text NOT NULL,
    currency_code text NOT NULL,
    state text NOT NULL DEFAULT 'Draft',
    version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, code),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (currency_code ~ '^[A-Z]{3}$'), CHECK (state IN ('Draft','Published','Archived'))
);

CREATE TABLE IF NOT EXISTS business_real_estate.payment_plan_version (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    plan_template_id uuid NOT NULL,
    revision integer NOT NULL,
    version_state text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, plan_template_id, revision),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, plan_template_id) REFERENCES business_real_estate.payment_plan_template (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (revision > 0), CHECK (version_state IN ('Draft','Published','Superseded'))
);

CREATE TABLE IF NOT EXISTS business_real_estate.payment_plan_line (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    plan_version_id uuid NOT NULL,
    sequence integer NOT NULL,
    allocation_kind text NOT NULL,
    amount numeric(20,6) NULL,
    percentage numeric(9,6) NULL,
    due_date_basis text NOT NULL,
    due_date date NULL,
    days_after_basis integer NULL,
    component_code text NOT NULL DEFAULT 'UnitPrice',
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, plan_version_id, sequence),
    FOREIGN KEY (tenant_id, legal_entity_id, plan_version_id) REFERENCES business_real_estate.payment_plan_version (tenant_id, legal_entity_id, id),
    CHECK (sequence > 0), CHECK (allocation_kind IN ('FixedAmount','Percentage','Residual')),
    CHECK ((allocation_kind = 'FixedAmount' AND amount > 0 AND percentage IS NULL) OR (allocation_kind = 'Percentage' AND percentage > 0 AND percentage <= 100 AND amount IS NULL) OR (allocation_kind = 'Residual' AND amount IS NULL AND percentage IS NULL)),
    CHECK (due_date_basis IN ('FixedDate','ContractDate','Handover','CustomEvent')),
    CHECK ((due_date_basis = 'FixedDate' AND due_date IS NOT NULL) OR (due_date_basis <> 'FixedDate' AND due_date IS NULL)),
    CHECK (days_after_basis IS NULL OR days_after_basis >= 0),
    CHECK (component_code ~ '^[A-Z][A-Z0-9_]{0,39}$')
);

CREATE TABLE IF NOT EXISTS business_real_estate.offer (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    property_right_id uuid NOT NULL,
    customer_party_id uuid NULL,
    state text NOT NULL DEFAULT 'Draft',
    current_revision integer NOT NULL DEFAULT 1,
    valid_until date NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, development_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, property_right_id) REFERENCES business_real_estate.property_right (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (state IN ('Draft','Issued','Accepted','Expired','Withdrawn')),
    CHECK (current_revision > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.offer_revision (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    offer_id uuid NOT NULL,
    revision integer NOT NULL,
    price_list_version_id uuid NULL,
    plan_version_id uuid NULL,
    currency_code text NOT NULL,
    base_price numeric(20,6) NOT NULL,
    negotiated_price numeric(20,6) NOT NULL,
    discount_amount numeric(20,6) NOT NULL DEFAULT 0,
    discount_reason text NULL,
    commercial_snapshot jsonb NOT NULL,
    schedule_snapshot jsonb NOT NULL,
    valid_from date NOT NULL,
    valid_until date NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, offer_id, revision),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, offer_id) REFERENCES business_real_estate.offer (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, price_list_version_id) REFERENCES business_real_estate.price_list_version (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, plan_version_id) REFERENCES business_real_estate.payment_plan_version (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (currency_code ~ '^[A-Z]{3}$'), CHECK (base_price >= 0 AND negotiated_price >= 0 AND discount_amount >= 0),
    CHECK (negotiated_price + discount_amount = base_price),
    CHECK (jsonb_typeof(commercial_snapshot) = 'object' AND jsonb_typeof(schedule_snapshot) = 'array'),
    CHECK (valid_until IS NULL OR valid_until >= valid_from)
);

CREATE TABLE IF NOT EXISTS business_real_estate.inquiry (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    customer_party_id uuid NULL,
    crm_lead_id uuid NULL,
    crm_opportunity_id uuid NULL,
    crm_reference text NULL,
    channel_code text NOT NULL,
    source_reference text NULL,
    state text NOT NULL DEFAULT 'Open',
    notes text NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (channel_code ~ '^[A-Z][A-Z0-9_]{0,39}$'),
    CHECK (state IN ('Open','Qualified','Closed','Disputed')),
    CHECK (crm_lead_id IS NULL OR crm_opportunity_id IS NULL)
);

CREATE TABLE IF NOT EXISTS business_real_estate.reservation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    claim_id uuid NOT NULL,
    inquiry_id uuid NULL,
    offer_id uuid NULL,
    reservation_number text NOT NULL,
    state text NOT NULL,
    deposit_payment_id uuid NULL,
    deposit_state text NOT NULL DEFAULT 'NotLinked',
    deposit_amount numeric(20,6) NULL,
    deposit_currency_code text NULL,
    expected_version bigint NOT NULL DEFAULT 1,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, reservation_number),
    UNIQUE (tenant_id, claim_id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, claim_id) REFERENCES business_real_estate.property_claim (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, inquiry_id) REFERENCES business_real_estate.inquiry (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, offer_id) REFERENCES business_real_estate.offer (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (state IN ('Reserved','Disputed','Released','Converted','Expired')),
    CHECK (deposit_state IN ('NotLinked','VerifiedPending','VerifiedCleared','Disputed')),
    CHECK ((deposit_payment_id IS NULL AND deposit_amount IS NULL AND deposit_currency_code IS NULL AND deposit_state='NotLinked')
        OR (deposit_payment_id IS NOT NULL AND deposit_amount > 0 AND deposit_currency_code ~ '^[A-Z]{3}$' AND deposit_state IN ('VerifiedPending','VerifiedCleared','Disputed'))),
    CHECK (expected_version > 0)
);

CREATE TABLE IF NOT EXISTS business_real_estate.sale_contract (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    development_id uuid NOT NULL,
    contract_number text NOT NULL,
    legal_seller_party_id uuid NOT NULL,
    property_right_id uuid NOT NULL,
    reservation_id uuid NULL,
    offer_id uuid NULL,
    state text NOT NULL DEFAULT 'Recorded',
    legal_effect_state text NOT NULL DEFAULT 'NotAssessed',
    finance_effect_state text NOT NULL DEFAULT 'NotRequested',
    current_revision integer NOT NULL DEFAULT 1,
    signed_on date NOT NULL,
    effective_on date NULL,
    evidence_reference text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, contract_number),
    UNIQUE (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id) REFERENCES business_real_estate.development (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, development_id, property_right_id) REFERENCES business_real_estate.property_right (tenant_id, legal_entity_id, development_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, reservation_id) REFERENCES business_real_estate.reservation (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, offer_id) REFERENCES business_real_estate.offer (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (state IN ('Recorded','Disputed','Terminated','Superseded')),
    CHECK (legal_effect_state IN ('NotAssessed','Blocked','PendingReview','Effective','Rejected')),
    CHECK (finance_effect_state IN ('NotRequested','Blocked','PendingOwner','Completed','Failed')),
    CHECK (current_revision > 0), CHECK (length(btrim(evidence_reference)) BETWEEN 1 AND 500),
    CHECK (effective_on IS NULL OR legal_effect_state = 'Effective')
);

CREATE TABLE IF NOT EXISTS business_real_estate.sale_contract_revision (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    contract_id uuid NOT NULL,
    revision integer NOT NULL,
    currency_code text NOT NULL,
    total_consideration numeric(20,6) NOT NULL,
    commercial_snapshot jsonb NOT NULL,
    schedule_snapshot jsonb NOT NULL,
    source_offer_revision_id uuid NULL,
    reason text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, contract_id, revision),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, source_offer_revision_id) REFERENCES business_real_estate.offer_revision (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (revision > 0), CHECK (currency_code ~ '^[A-Z]{3}$'), CHECK (total_consideration >= 0),
    CHECK (jsonb_typeof(commercial_snapshot) = 'object' AND jsonb_typeof(schedule_snapshot) = 'array'),
    CHECK (length(btrim(reason)) BETWEEN 3 AND 500)
);

CREATE TABLE IF NOT EXISTS business_real_estate.contract_party_role (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    contract_id uuid NOT NULL,
    party_id uuid NOT NULL,
    role_code text NOT NULL,
    ownership_share numeric(9,6) NULL,
    liability_basis text NOT NULL,
    authority_reference text NULL,
    party_name_snapshot text NOT NULL,
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, contract_id, party_id, role_code),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, legal_entity_id, contract_id) REFERENCES business_real_estate.sale_contract (tenant_id, legal_entity_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    CHECK (role_code IN ('Buyer','CoBuyer','Representative','Beneficiary','Payer')),
    CHECK (ownership_share IS NULL OR ownership_share BETWEEN 0 AND 100),
    CHECK (liability_basis IN ('Unspecified','Individual','Joint','Several','JointAndSeveral','Other')),
    CHECK (length(btrim(party_name_snapshot)) BETWEEN 1 AND 200)
);

CREATE INDEX IF NOT EXISTS ix_real_estate_property_availability
    ON business_real_estate.property_unit (tenant_id, legal_entity_id, development_id, release_state, operational_state, unit_type, unit_code);
CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_property_root_location_code
    ON business_real_estate.property_location (tenant_id, legal_entity_id, development_id, location_code)
    WHERE parent_location_id IS NULL;
CREATE INDEX IF NOT EXISTS ix_real_estate_right_atom_by_right
    ON business_real_estate.property_right_atom (tenant_id, property_right_id, atom_id);
CREATE INDEX IF NOT EXISTS ix_real_estate_claim_expiry
    ON business_real_estate.property_claim (tenant_id, legal_entity_id, expires_at) WHERE claim_kind = 'TemporaryHold' AND claim_state = 'Active';
CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_contract_reservation
    ON business_real_estate.sale_contract (tenant_id, legal_entity_id, reservation_id)
    WHERE reservation_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_real_estate_offer_scope
    ON business_real_estate.offer (tenant_id, legal_entity_id, development_id, created_at DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_real_estate_contract_scope
    ON business_real_estate.sale_contract (tenant_id, legal_entity_id, development_id, signed_on DESC, id DESC);
CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_reservation_payment
    ON business_real_estate.reservation (tenant_id, legal_entity_id, deposit_payment_id) WHERE deposit_payment_id IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_price_rule_scope
    ON business_real_estate.price_rule (tenant_id, price_list_version_id, priority,
        scope_kind, coalesce(scope_reference, '00000000-0000-0000-0000-000000000000'::uuid), coalesce(unit_type, ''));

DO $$
DECLARE table_name text;
BEGIN
  FOREACH table_name IN ARRAY ARRAY[
    'development','development_project_scope','property_location','property_unit','property_unit_revision','property_release_event',
    'property_right','right_conflict_atom','property_right_atom','property_claim','active_right_slot','claim_atom','property_claim_event',
    'command_operation','price_list','price_list_version','price_rule','payment_plan_template','payment_plan_version','payment_plan_line',
    'offer','offer_revision','inquiry','reservation','sale_contract','sale_contract_revision','contract_party_role'
  ] LOOP
    EXECUTE format('ALTER TABLE business_real_estate.%I ENABLE ROW LEVEL SECURITY', table_name);
    EXECUTE format('ALTER TABLE business_real_estate.%I FORCE ROW LEVEL SECURITY', table_name);
    EXECUTE format('DROP POLICY IF EXISTS tenant_entity_scope ON business_real_estate.%I', table_name);
    EXECUTE format('CREATE POLICY tenant_entity_scope ON business_real_estate.%I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid AND legal_entity_id = nullif(current_setting(''app.legal_entity_id'', true), '''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid AND legal_entity_id = nullif(current_setting(''app.legal_entity_id'', true), '''')::uuid)', table_name);
    IF table_name = ANY(ARRAY['property_unit_revision','property_release_event','property_claim_event','command_operation','offer_revision','sale_contract_revision','contract_party_role']) THEN
      EXECUTE format('GRANT SELECT, INSERT ON business_real_estate.%I TO erp_app', table_name);
    ELSIF table_name = 'right_conflict_atom' THEN
      EXECUTE format('GRANT SELECT, INSERT, UPDATE ON business_real_estate.%I TO erp_app', table_name);
    ELSE
      EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON business_real_estate.%I TO erp_app', table_name);
    END IF;
  END LOOP;
END $$;
