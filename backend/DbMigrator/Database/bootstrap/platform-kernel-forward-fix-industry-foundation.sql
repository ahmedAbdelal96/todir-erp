-- Profile plans coordinate existing owner operations; they do not grant access
-- or replace the module lifecycle's authoritative state.
CREATE TABLE platform.industry_profile_selection (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    profile_id text NOT NULL CHECK (profile_id ~ '^[a-z][a-z0-9-]{0,63}$'),
    selected_version text NOT NULL CHECK (length(trim(selected_version)) > 0),
    definition_digest text NOT NULL CHECK (length(trim(definition_digest)) > 0),
    selection_state text NOT NULL CHECK (selection_state IN ('Selected', 'Applying', 'Ready', 'NeedsAttention', 'AwaitingOwnerGoLive', 'RemovingSelection', 'Removed')),
    version bigint NOT NULL DEFAULT 1 CHECK (version > 0),
    created_by uuid NOT NULL,
    changed_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    removed_at timestamptz,
    PRIMARY KEY (tenant_id, legal_entity_id, profile_id),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, created_by) REFERENCES platform.identity (tenant_id, id),
    FOREIGN KEY (tenant_id, changed_by) REFERENCES platform.identity (tenant_id, id),
    CHECK ((selection_state = 'Removed') = (removed_at IS NOT NULL))
);

CREATE TABLE platform.industry_profile_apply (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    operation_id uuid NOT NULL,
    profile_id text NOT NULL CHECK (profile_id ~ '^[a-z][a-z0-9-]{0,63}$'),
    profile_version text NOT NULL CHECK (length(trim(profile_version)) > 0),
    definition_digest text NOT NULL CHECK (length(trim(definition_digest)) > 0),
    mode text NOT NULL CHECK (mode IN ('Apply', 'Upgrade', 'RemoveSelection')),
    base_selection_version bigint CHECK (base_selection_version > 0),
    expected_entitlement_version bigint CHECK (expected_entitlement_version >= 0),
    expected_registry_digest text NOT NULL CHECK (length(trim(expected_registry_digest)) > 0),
    request_key text NOT NULL CHECK (length(trim(request_key)) BETWEEN 1 AND 128),
    payload_hash text NOT NULL CHECK (length(trim(payload_hash)) > 0),
    confirmed_by uuid NOT NULL,
    confirmed_at timestamptz NOT NULL DEFAULT now(),
    state text NOT NULL CHECK (state IN ('Confirmed', 'Running', 'WaitingOwner', 'Unknown', 'Partial', 'FailedRetryable', 'FailedPermanent', 'Succeeded', 'CancelledBeforeEffect')),
    last_failure_code text,
    lease_epoch bigint NOT NULL DEFAULT 0 CHECK (lease_epoch >= 0),
    lease_until timestamptz,
    attempt_count integer NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, legal_entity_id, operation_id),
    UNIQUE (tenant_id, legal_entity_id, request_key),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity (tenant_id, id),
    FOREIGN KEY (tenant_id, confirmed_by) REFERENCES platform.identity (tenant_id, id)
);

-- Uncertain and retryable operations retain exclusivity until reconciled.
CREATE UNIQUE INDEX ux_industry_profile_apply_active_entity
    ON platform.industry_profile_apply (tenant_id, legal_entity_id)
    WHERE state IN ('Confirmed', 'Running', 'WaitingOwner', 'Unknown', 'Partial', 'FailedRetryable');

CREATE TABLE platform.industry_profile_apply_step (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    operation_id uuid NOT NULL,
    step_code text NOT NULL CHECK (length(trim(step_code)) > 0),
    ordinal integer NOT NULL CHECK (ordinal >= 0),
    owner_module_id text NOT NULL CHECK (length(trim(owner_module_id)) > 0),
    owner_operation_ref text,
    expected_owner_version text,
    status text NOT NULL CHECK (status IN ('Pending', 'Running', 'WaitingOwner', 'Unknown', 'FailedRetryable', 'FailedPermanent', 'Succeeded', 'Skipped')),
    attempts integer NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    lease_epoch bigint NOT NULL DEFAULT 0 CHECK (lease_epoch >= 0),
    lease_until timestamptz,
    safe_error_ref text,
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, legal_entity_id, operation_id, step_code),
    UNIQUE (tenant_id, legal_entity_id, operation_id, ordinal),
    FOREIGN KEY (tenant_id, legal_entity_id, operation_id)
        REFERENCES platform.industry_profile_apply (tenant_id, legal_entity_id, operation_id)
);

ALTER TABLE platform.industry_profile_selection ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.industry_profile_selection FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON platform.industry_profile_selection
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE platform.industry_profile_apply ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.industry_profile_apply FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON platform.industry_profile_apply
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE platform.industry_profile_apply_step ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.industry_profile_apply_step FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON platform.industry_profile_apply_step
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

GRANT SELECT, INSERT, UPDATE, DELETE ON platform.industry_profile_selection, platform.industry_profile_apply, platform.industry_profile_apply_step TO erp_app;
