create table if not exists platform.control_plane_operator (
    identity_id uuid primary key,
    tenant_id uuid not null references platform.tenant(id),
    status text not null check (status in ('Active', 'Suspended', 'Revoked')),
    permission_version bigint not null default 1 check (permission_version > 0),
    created_at timestamptz not null default now(),
    changed_at timestamptz not null default now(),
    changed_by uuid,
    reason text not null check (length(trim(reason)) between 1 and 500)
);

create table if not exists platform.control_plane_operator_permission (
    identity_id uuid not null references platform.control_plane_operator(identity_id),
    permission_code text not null check (permission_code = lower(trim(permission_code)) and length(permission_code) between 3 and 120),
    granted_at timestamptz not null default now(),
    granted_by uuid not null,
    primary key (identity_id, permission_code)
);

create table if not exists platform.control_plane_operator_audit (
    id uuid primary key,
    actor_identity_id uuid not null,
    target_identity_id uuid not null,
    action text not null check (action in ('Granted', 'PermissionsChanged', 'Revoked', 'Reactivated')),
    before_json jsonb,
    after_json jsonb not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    occurred_at timestamptz not null default now()
);

create table if not exists platform.control_plane_provisioning (
    id uuid primary key,
    idempotency_key text not null check (length(idempotency_key) between 8 and 160),
    request_sha256 char(64) not null check (request_sha256 ~ '^[0-9a-f]{64}$'),
    request_json jsonb not null,
    tenant_id uuid not null unique,
    legal_entity_id uuid not null,
    branch_id uuid not null,
    status text not null check (status in ('Requested', 'Provisioning', 'Ready', 'FailedRecoverable')),
    failure_code text,
    created_by uuid not null,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    version bigint not null default 1 check (version > 0),
    unique (created_by, idempotency_key)
);

create table if not exists platform.control_plane_provisioning_step (
    provisioning_id uuid not null references platform.control_plane_provisioning(id),
    step_key text not null check (step_key in ('TenantOrganization', 'InitialAdministrator')),
    status text not null check (status in ('Pending', 'Running', 'Complete', 'FailedRecoverable')),
    attempts integer not null default 0 check (attempts >= 0),
    lease_token uuid,
    lease_until timestamptz,
    completed_at timestamptz,
    failure_code text,
    updated_at timestamptz not null default now(),
    primary key (provisioning_id, step_key)
);

create table if not exists platform.control_plane_provisioning_audit (
    id uuid primary key,
    provisioning_id uuid not null references platform.control_plane_provisioning(id),
    actor_identity_id uuid not null,
    action text not null check (action in ('Requested', 'TenantOrganizationReady', 'AdministratorReady', 'RecoveryScheduled')),
    details jsonb not null,
    occurred_at timestamptz not null default now()
);

create table if not exists platform.control_plane_customer (
    id uuid primary key,
    contact_name text not null check (length(trim(contact_name)) between 1 and 200),
    company_name text check (company_name is null or length(trim(company_name)) <= 240),
    email text,
    normalized_email text,
    phone text,
    normalized_phone text,
    acquisition_source text not null,
    stage text not null,
    status text not null check (status in ('Prospect', 'Customer', 'FormerCustomer')),
    assigned_operator_id uuid,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    version bigint not null default 1 check (version > 0),
    check (email is null or normalized_email is not null),
    check (phone is null or normalized_phone is not null)
);

create index if not exists ix_control_plane_customer_email on platform.control_plane_customer(normalized_email) where normalized_email is not null;
create index if not exists ix_control_plane_customer_phone on platform.control_plane_customer(normalized_phone) where normalized_phone is not null;
create index if not exists ix_control_plane_customer_worklist on platform.control_plane_customer(status, stage, updated_at desc, id desc);

create table if not exists platform.control_plane_inquiry (
    id uuid primary key,
    customer_id uuid not null references platform.control_plane_customer(id),
    request_type text not null check (request_type in ('Contact', 'Demo', 'Trial')),
    note text,
    request_digest char(64) not null check (request_digest ~ '^[0-9a-f]{64}$'),
    idempotency_key text not null unique check (length(idempotency_key) between 8 and 160),
    source text not null check (source = 'Website'),
    contact_name_snapshot text not null,
    company_name_snapshot text,
    email_snapshot text,
    phone_snapshot text,
    created_at timestamptz not null default now()
);

create table if not exists platform.control_plane_inquiry_duplicate_candidate (
    inquiry_id uuid not null references platform.control_plane_inquiry(id),
    customer_id uuid not null references platform.control_plane_customer(id),
    matched_on text not null check (matched_on in ('Email', 'Phone')),
    resolution text not null default 'Unresolved' check (resolution in ('Unresolved', 'Linked', 'Dismissed')),
    primary key (inquiry_id, customer_id, matched_on)
);

create table if not exists platform.control_plane_operator_alert (
    id uuid primary key,
    operator_identity_id uuid not null references platform.control_plane_operator(identity_id),
    alert_type text not null,
    subject_id uuid not null,
    created_at timestamptz not null default now(),
    read_at timestamptz,
    unique (operator_identity_id, alert_type, subject_id)
);

create table if not exists platform.control_plane_customer_activity (
    id uuid primary key,
    customer_id uuid not null references platform.control_plane_customer(id),
    actor_identity_id uuid not null,
    activity_type text not null check (activity_type in ('Note', 'Call', 'DemoScheduled', 'FollowUpScheduled', 'AssignmentChanged', 'StageChanged', 'Converted', 'Reactivated')),
    note text,
    follow_up_at timestamptz,
    from_value text,
    to_value text,
    created_at timestamptz not null default now()
);

create index if not exists ix_control_plane_customer_activity_timeline on platform.control_plane_customer_activity(customer_id, created_at desc, id desc);

create table if not exists platform.control_plane_plan (
    id uuid primary key,
    code text not null unique check (length(trim(code)) between 2 and 64),
    name text not null check (length(trim(name)) between 2 and 160),
    visibility text not null check (visibility in ('Public', 'Private')),
    active boolean not null default true,
    published_version integer,
    draft_price numeric(28,10) not null default 0 check (draft_price >= 0),
    draft_currency_code char(3) not null default 'EGP',
    draft_period_unit text not null default 'Month' check (draft_period_unit in ('Day', 'Month', 'Year')),
    draft_period_count integer not null default 1 check (draft_period_count > 0),
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    version bigint not null default 1 check (version > 0)
);

create table if not exists platform.control_plane_plan_version (
    plan_id uuid not null references platform.control_plane_plan(id),
    version integer not null check (version > 0),
    name text not null check (length(trim(name)) between 2 and 160),
    visibility text not null check (visibility in ('Public', 'Private')),
    price numeric(28,10) not null check (price >= 0),
    currency_code char(3) not null,
    period_unit text not null check (period_unit in ('Day', 'Month', 'Year')),
    period_count integer not null check (period_count > 0),
    status text not null check (status in ('Draft', 'Published', 'Retired')),
    created_by uuid not null,
    created_at timestamptz not null default now(),
    primary key (plan_id, version)
);

create table if not exists platform.control_plane_plan_grant (
    plan_id uuid not null references platform.control_plane_plan(id),
    grant_type text not null check (grant_type in ('Module', 'Feature', 'Limit')),
    grant_key text not null,
    limit_value bigint,
    primary key (plan_id, grant_type, grant_key),
    check ((grant_type = 'Limit' and limit_value >= 0) or (grant_type <> 'Limit' and limit_value is null))
);

create table if not exists platform.control_plane_plan_version_grant (
    plan_id uuid not null,
    plan_version integer not null,
    grant_type text not null check (grant_type in ('Module', 'Feature', 'Limit')),
    grant_key text not null,
    limit_value bigint,
    primary key (plan_id, plan_version, grant_type, grant_key),
    foreign key (plan_id, plan_version) references platform.control_plane_plan_version(plan_id, version),
    check ((grant_type = 'Limit' and limit_value >= 0) or (grant_type <> 'Limit' and limit_value is null))
);

create table if not exists platform.control_plane_trial_settings (
    singleton boolean primary key default true check (singleton),
    default_duration_days integer not null check (default_duration_days between 1 and 3650),
    version bigint not null default 1 check (version > 0),
    changed_by uuid not null,
    changed_at timestamptz not null default now()
);

create table if not exists platform.control_plane_trial (
    id uuid primary key,
    customer_id uuid not null references platform.control_plane_customer(id),
    tenant_id uuid not null references platform.tenant(id),
    plan_id uuid not null,
    plan_version integer not null,
    starts_at timestamptz not null,
    expires_at timestamptz not null,
    status text not null check (status in ('Scheduled', 'Active', 'Expired', 'Converted', 'Ended')),
    converted_subscription_id uuid,
    idempotency_key text not null check (length(idempotency_key) between 8 and 128),
    request_hash text not null check (length(request_hash) = 64),
    version bigint not null default 1 check (version > 0),
    created_by uuid not null,
    created_at timestamptz not null default now(),
    foreign key (plan_id, plan_version) references platform.control_plane_plan_version(plan_id, version),
    check (expires_at > starts_at),
    unique (tenant_id, idempotency_key)
);

create table if not exists platform.control_plane_trial_grant (
    trial_id uuid not null references platform.control_plane_trial(id),
    grant_type text not null check (grant_type in ('Module', 'Feature', 'Limit')),
    grant_key text not null,
    limit_value bigint,
    primary key (trial_id, grant_type, grant_key),
    check ((grant_type = 'Limit' and limit_value >= 0) or (grant_type <> 'Limit' and limit_value is null))
);

create table if not exists platform.control_plane_trial_audit (
    id uuid primary key,
    trial_id uuid not null references platform.control_plane_trial(id),
    actor_identity_id uuid not null,
    action text not null check (action in ('Extended', 'Converted', 'Ended')),
    from_expires_at timestamptz,
    to_expires_at timestamptz,
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now()
);

create table if not exists platform.control_plane_subscription (
    id uuid primary key,
    customer_id uuid not null references platform.control_plane_customer(id),
    tenant_id uuid not null references platform.tenant(id),
    plan_id uuid not null,
    plan_version integer not null,
    starts_at timestamptz not null,
    valid_until timestamptz not null,
    agreed_amount numeric(28,10) not null check (agreed_amount >= 0),
    currency_code char(3) not null,
    period_unit text not null check (period_unit in ('Day', 'Month', 'Year')),
    period_count integer not null check (period_count > 0),
    status text not null check (status in ('Scheduled', 'Active', 'Expired', 'Suspended', 'Ended')),
    agreement_snapshot jsonb not null,
    idempotency_key text not null check (length(idempotency_key) between 8 and 128),
    request_hash text not null check (length(request_hash) = 64),
    version bigint not null default 1 check (version > 0),
    created_by uuid not null,
    created_at timestamptz not null default now(),
    foreign key (plan_id, plan_version) references platform.control_plane_plan_version(plan_id, version),
    check (valid_until > starts_at),
    unique (tenant_id, idempotency_key)
);

create table if not exists platform.control_plane_subscription_grant (
    subscription_id uuid not null references platform.control_plane_subscription(id),
    grant_type text not null check (grant_type in ('Module', 'Feature', 'Limit')),
    grant_key text not null,
    limit_value bigint,
    primary key (subscription_id, grant_type, grant_key),
    check ((grant_type = 'Limit' and limit_value >= 0) or (grant_type <> 'Limit' and limit_value is null))
);

create table if not exists platform.control_plane_subscription_audit (
    id uuid primary key,
    subscription_id uuid not null references platform.control_plane_subscription(id),
    actor_identity_id uuid not null,
    action text not null check (action in ('Active', 'Suspended', 'Ended', 'Amended')),
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now()
);

alter table platform.control_plane_subscription_audit drop constraint if exists control_plane_subscription_audit_action_check;
alter table platform.control_plane_subscription_audit add constraint control_plane_subscription_audit_action_check check (action in ('Active', 'Suspended', 'Ended', 'Amended'));

create table if not exists platform.control_plane_subscription_renewal (
    subscription_id uuid not null references platform.control_plane_subscription(id),
    idempotency_key text not null check (length(idempotency_key) between 8 and 128),
    request_hash text not null check (length(request_hash) = 64),
    previous_version bigint not null,
    result_version bigint not null,
    starts_at timestamptz not null,
    valid_until timestamptz not null,
    agreed_amount numeric(28,10) not null check (agreed_amount >= 0),
    currency_code char(3) not null,
    period_unit text not null check (period_unit in ('Day', 'Month', 'Year')),
    period_count integer not null check (period_count between 1 and 120),
    actor_identity_id uuid not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now(),
    primary key (subscription_id, idempotency_key),
    check (valid_until > starts_at)
);

create table if not exists platform.control_plane_subscription_amendment (
    id uuid primary key,
    subscription_id uuid not null references platform.control_plane_subscription(id),
    previous_version bigint not null,
    plan_id uuid not null,
    plan_version integer not null,
    agreed_amount numeric(28,10) not null check (agreed_amount >= 0),
    currency_code char(3) not null,
    previous_agreement jsonb not null,
    actor_identity_id uuid not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now(),
    foreign key (plan_id, plan_version) references platform.control_plane_plan_version(plan_id, version)
);

create index if not exists ix_control_plane_trial_expiry on platform.control_plane_trial(status, expires_at, id);
create index if not exists ix_control_plane_subscription_expiry on platform.control_plane_subscription(status, valid_until, id);
create unique index if not exists uq_control_plane_current_subscription on platform.control_plane_subscription(tenant_id) where status in ('Scheduled', 'Active', 'Suspended');

create table if not exists platform.control_plane_collection_installment (
    id uuid primary key,
    subscription_id uuid not null references platform.control_plane_subscription(id),
    sequence_number integer not null check (sequence_number > 0),
    due_at timestamptz not null,
    amount numeric(28,10) not null check (amount > 0),
    paid_amount numeric(28,10) not null default 0 check (paid_amount >= 0 and paid_amount <= amount),
    status text not null check (status in ('Due', 'PartiallyPaid', 'Paid', 'Overdue')),
    created_by uuid not null,
    created_at timestamptz not null default now(),
    version bigint not null default 1 check (version > 0),
    unique (subscription_id, sequence_number)
);

create table if not exists platform.control_plane_collection_receipt (
    id uuid primary key,
    subscription_id uuid not null references platform.control_plane_subscription(id),
    amount numeric(28,10) not null check (amount > 0),
    currency_code char(3) not null,
    received_at timestamptz not null,
    payment_method text not null check (payment_method in ('Cash', 'BankTransfer', 'Card', 'Other')),
    reference text,
    note text,
    idempotency_key text not null check (length(idempotency_key) between 8 and 128),
    request_hash text not null check (length(request_hash) = 64),
    status text not null check (status in ('Received', 'Reversed')),
    created_by uuid not null,
    created_at timestamptz not null default now(),
    version bigint not null default 1 check (version > 0),
    unique (subscription_id, idempotency_key)
);

create table if not exists platform.control_plane_collection_allocation (
    receipt_id uuid not null references platform.control_plane_collection_receipt(id),
    installment_id uuid not null references platform.control_plane_collection_installment(id),
    amount numeric(28,10) not null check (amount > 0),
    primary key (receipt_id, installment_id)
);

create table if not exists platform.control_plane_collection_correction (
    id uuid primary key,
    receipt_id uuid not null references platform.control_plane_collection_receipt(id),
    actor_identity_id uuid not null,
    correction_type text not null check (correction_type in ('Reversed')),
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now()
);

create index if not exists ix_control_plane_collection_due on platform.control_plane_collection_installment(status, due_at, id);

create table if not exists platform.control_plane_access_restriction (
    tenant_id uuid primary key references platform.tenant(id),
    status text not null check (status in ('Blocked', 'Restored')),
    reason text not null check (length(trim(reason)) between 1 and 500),
    changed_by uuid not null,
    changed_at timestamptz not null default now(),
    version bigint not null check (version > 0)
);

create table if not exists platform.control_plane_access_restriction_audit (
    id uuid primary key,
    tenant_id uuid not null references platform.tenant(id),
    actor_identity_id uuid not null,
    from_status text,
    to_status text not null check (to_status in ('Blocked', 'Restored')),
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now()
);

create or replace function platform.set_control_plane_operator_permissions(
    p_actor_identity_id uuid,
    p_target_identity_id uuid,
    p_expected_version bigint,
    p_permission_codes text[],
    p_status text,
    p_reason text
) returns bigint
language plpgsql
security definer
set search_path = platform, pg_catalog
as $$
declare
    current_operator platform.control_plane_operator%rowtype;
    next_version bigint;
    current_permissions jsonb;
    normalized_permissions text[];
    allowed_permissions text[] := array[
        'control_plane.dashboard.read','control_plane.inquiry.read','control_plane.inquiry.manage',
        'control_plane.customer.read','control_plane.customer.create','control_plane.customer.manage','control_plane.customer.assign',
        'control_plane.plan.read','control_plane.plan.manage','control_plane.plan.publish',
        'control_plane.trial.manage','control_plane.subscription.read','control_plane.subscription.manage',
        'control_plane.collection.read','control_plane.collection.manage','control_plane.collection.correct','control_plane.access.restrict','control_plane.access.restore',
        'control_plane.provisioning.create','control_plane.provisioning.read','control_plane.provisioning.retry',
        'control_plane.support.read','control_plane.operator.manage','control_plane.operations.read'];
begin
    if p_actor_identity_id is null or p_target_identity_id is null or p_actor_identity_id = p_target_identity_id
       or p_expected_version < 0 or p_status not in ('Active', 'Suspended', 'Revoked')
       or p_reason is null or length(trim(p_reason)) not between 1 and 500 then
        raise exception using errcode = '22023', message = 'control_plane.operator_request_invalid';
    end if;
    if not exists (
        select 1 from platform.control_plane_operator o
        join platform.control_plane_operator_permission p using (identity_id)
        where o.identity_id = p_actor_identity_id and o.status = 'Active'
          and p.permission_code = 'control_plane.operator.manage'
    ) then
        raise exception using errcode = '42501', message = 'control_plane.operator_manage_forbidden';
    end if;
    select array_agg(distinct lower(trim(code)) order by lower(trim(code))) into normalized_permissions
      from unnest(coalesce(p_permission_codes, array[]::text[])) as permission(code)
     where length(trim(code)) between 3 and 120;
    if cardinality(coalesce(normalized_permissions, array[]::text[])) <> cardinality(coalesce(p_permission_codes, array[]::text[]))
       or exists(select 1 from unnest(coalesce(normalized_permissions, array[]::text[])) as requested(code) where not (code = any(allowed_permissions))) then
        raise exception using errcode = '22023', message = 'control_plane.operator_permissions_invalid';
    end if;
    select * into current_operator from platform.control_plane_operator
      where identity_id = p_target_identity_id for update;
    if not found then
        if p_expected_version <> 0 then
            raise exception using errcode = 'P0002', message = 'control_plane.operator_not_found';
        end if;
        select tenant_id into current_operator.tenant_id from platform.identity
          where id = p_target_identity_id and status = 'Active';
        if current_operator.tenant_id is null then
            raise exception using errcode = 'P0002', message = 'control_plane.operator_identity_not_found';
        end if;
        insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason)
          values(p_target_identity_id,current_operator.tenant_id,p_status,1,p_actor_identity_id,trim(p_reason));
        next_version := 1;
    else
        if current_operator.permission_version <> p_expected_version then
            raise exception using errcode = '40001', message = 'control_plane.operator_version_conflict';
        end if;
        select coalesce(jsonb_agg(permission_code order by permission_code), '[]'::jsonb) into current_permissions
          from platform.control_plane_operator_permission where identity_id = p_target_identity_id;
        update platform.control_plane_operator
           set status = p_status, permission_version = permission_version + 1,
               changed_at = now(), changed_by = p_actor_identity_id, reason = trim(p_reason)
         where identity_id = p_target_identity_id returning permission_version into next_version;
    end if;
    delete from platform.control_plane_operator_permission where identity_id = p_target_identity_id;
    insert into platform.control_plane_operator_permission(identity_id, permission_code, granted_by)
    select p_target_identity_id, code, p_actor_identity_id from unnest(coalesce(normalized_permissions, array[]::text[])) as permission(code)
    on conflict do nothing;
    insert into platform.control_plane_operator_audit(id, actor_identity_id, target_identity_id, action, before_json, after_json, reason)
    values (gen_random_uuid(), p_actor_identity_id, p_target_identity_id,
        case when p_expected_version = 0 then 'Granted' when p_status = 'Revoked' then 'Revoked' when current_operator.status = 'Revoked' and p_status = 'Active' then 'Reactivated' else 'PermissionsChanged' end,
        case when p_expected_version = 0 then null else jsonb_build_object('status', current_operator.status, 'permissions', current_permissions, 'version', current_operator.permission_version) end,
        jsonb_build_object('status', p_status, 'permissions', coalesce(to_jsonb(normalized_permissions), '[]'::jsonb), 'version', next_version), trim(p_reason));
    perform set_config('app.tenant_id', current_operator.tenant_id::text, true);
    update platform.identity set security_stamp = gen_random_uuid(), version = version + 1
      where tenant_id = current_operator.tenant_id and id = p_target_identity_id and status = 'Active';
    delete from platform.auth_challenge where identity_id = p_target_identity_id;
    return next_version;
end;
$$;

revoke all privileges on table platform.control_plane_operator, platform.control_plane_operator_permission, platform.control_plane_operator_audit,
    platform.control_plane_provisioning, platform.control_plane_provisioning_step, platform.control_plane_customer, platform.control_plane_inquiry,
    platform.control_plane_inquiry_duplicate_candidate, platform.control_plane_operator_alert, platform.control_plane_customer_activity,
    platform.control_plane_plan, platform.control_plane_plan_grant, platform.control_plane_plan_version, platform.control_plane_plan_version_grant,
    platform.control_plane_trial_settings, platform.control_plane_trial, platform.control_plane_trial_grant, platform.control_plane_trial_audit,
    platform.control_plane_subscription, platform.control_plane_subscription_grant, platform.control_plane_subscription_audit, platform.control_plane_subscription_renewal, platform.control_plane_subscription_amendment from public, erp_app;
revoke all privileges on table platform.control_plane_collection_installment, platform.control_plane_collection_receipt,
    platform.control_plane_collection_allocation, platform.control_plane_collection_correction from public, erp_app;
revoke all privileges on table platform.control_plane_access_restriction, platform.control_plane_access_restriction_audit from public, erp_app;
revoke all privileges on table platform.control_plane_provisioning_audit from public, erp_app;
grant select on table platform.control_plane_operator, platform.control_plane_operator_permission, platform.control_plane_operator_audit to erp_app;
grant select, insert, update on table platform.control_plane_provisioning, platform.control_plane_provisioning_step to erp_app;
grant select, insert on table platform.control_plane_provisioning_audit to erp_app;
grant select, insert, update on table platform.control_plane_customer to erp_app;
grant select, insert on table platform.control_plane_inquiry, platform.control_plane_inquiry_duplicate_candidate to erp_app;
grant select, insert, update on table platform.control_plane_operator_alert to erp_app;
grant select, insert on table platform.control_plane_customer_activity to erp_app;
grant select, insert, update on table platform.control_plane_plan to erp_app;
grant select, insert, update, delete on table platform.control_plane_plan_grant to erp_app;
grant select, insert on table platform.control_plane_plan_version, platform.control_plane_plan_version_grant to erp_app;
grant select, insert, update on table platform.control_plane_trial_settings, platform.control_plane_trial, platform.control_plane_subscription to erp_app;
grant select, insert on table platform.control_plane_trial_grant, platform.control_plane_subscription_grant, platform.control_plane_trial_audit, platform.control_plane_subscription_audit, platform.control_plane_subscription_renewal, platform.control_plane_subscription_amendment to erp_app;
grant select, insert, update on table platform.control_plane_collection_installment to erp_app;
grant select, insert, update on table platform.control_plane_collection_receipt to erp_app;
grant select, insert on table platform.control_plane_collection_allocation, platform.control_plane_collection_correction to erp_app;
grant select, insert, update on table platform.control_plane_access_restriction to erp_app;
grant select, insert on table platform.control_plane_access_restriction_audit to erp_app;
revoke all on function platform.set_control_plane_operator_permissions(uuid, uuid, bigint, text[], text, text) from public;
grant execute on function platform.set_control_plane_operator_permissions(uuid, uuid, bigint, text[], text, text) to erp_app;
