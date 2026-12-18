create table if not exists platform.approval_responsibility_policy (
    tenant_id uuid not null,
    id uuid not null,
    legal_entity_id uuid not null,
    owner_module text not null,
    owner_entity_type text not null,
    assignment_mode text not null,
    effective_from timestamptz not null,
    effective_to timestamptz,
    status text not null default 'Active',
    version bigint not null,
    created_by uuid not null,
    changed_by uuid not null,
    created_at timestamptz not null default now(),
    changed_at timestamptz not null default now(),
    primary key (tenant_id, id),
    unique (tenant_id, legal_entity_id, owner_module, owner_entity_type, version),
    foreign key (tenant_id, legal_entity_id) references platform.legal_entity(tenant_id, id),
    foreign key (tenant_id, created_by) references platform.identity(tenant_id, id),
    foreign key (tenant_id, changed_by) references platform.identity(tenant_id, id),
    check (owner_module = lower(trim(owner_module)) and owner_entity_type = lower(trim(owner_entity_type))),
    check (assignment_mode in ('Individual', 'Pool')),
    check (effective_to is null or effective_to > effective_from),
    check (status in ('Active', 'Revoked', 'Superseded')),
    check (version > 0)
);

create index if not exists ix_platform_approval_responsibility_scope
    on platform.approval_responsibility_policy(tenant_id, legal_entity_id, owner_module, owner_entity_type, effective_from, effective_to)
    where status = 'Active';

create table if not exists platform.approval_responsibility_member (
    tenant_id uuid not null,
    policy_id uuid not null,
    membership_id uuid not null,
    created_at timestamptz not null default now(),
    primary key (tenant_id, policy_id, membership_id),
    foreign key (tenant_id, policy_id) references platform.approval_responsibility_policy(tenant_id, id),
    foreign key (tenant_id, membership_id) references platform.membership(tenant_id, id)
);

create index if not exists ix_platform_approval_responsibility_member_lookup
    on platform.approval_responsibility_member(tenant_id, membership_id, policy_id);

create table if not exists platform.approval_responsibility_history (
    tenant_id uuid not null,
    id uuid not null,
    legal_entity_id uuid not null,
    policy_id uuid not null,
    actor_identity_id uuid not null,
    actor_membership_id uuid not null,
    action text not null,
    before_state jsonb,
    after_state jsonb not null,
    reason text,
    correlation_id text,
    occurred_at timestamptz not null default now(),
    primary key (tenant_id, id),
    foreign key (tenant_id, legal_entity_id) references platform.legal_entity(tenant_id, id),
    foreign key (tenant_id, policy_id) references platform.approval_responsibility_policy(tenant_id, id),
    foreign key (tenant_id, actor_identity_id) references platform.identity(tenant_id, id),
    foreign key (tenant_id, actor_membership_id) references platform.membership(tenant_id, id),
    check (action in ('Created', 'Reassigned', 'Revoked', 'Superseded'))
);

create index if not exists ix_platform_approval_responsibility_history_scope
    on platform.approval_responsibility_history(tenant_id, legal_entity_id, occurred_at desc, id desc);

alter table platform.approval_responsibility_policy enable row level security;
alter table platform.approval_responsibility_policy force row level security;
drop policy if exists approval_responsibility_policy_tenant_isolation on platform.approval_responsibility_policy;
create policy approval_responsibility_policy_tenant_isolation on platform.approval_responsibility_policy
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

alter table platform.approval_responsibility_member enable row level security;
alter table platform.approval_responsibility_member force row level security;
drop policy if exists approval_responsibility_member_tenant_isolation on platform.approval_responsibility_member;
create policy approval_responsibility_member_tenant_isolation on platform.approval_responsibility_member
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

alter table platform.approval_responsibility_history enable row level security;
alter table platform.approval_responsibility_history force row level security;
drop policy if exists approval_responsibility_history_tenant_isolation on platform.approval_responsibility_history;
create policy approval_responsibility_history_tenant_isolation on platform.approval_responsibility_history
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

revoke all privileges on table platform.approval_responsibility_policy from erp_app;
revoke all privileges on table platform.approval_responsibility_member from erp_app;
revoke all privileges on table platform.approval_responsibility_history from erp_app;
grant select, insert, update on platform.approval_responsibility_policy to erp_app;
grant select, insert on platform.approval_responsibility_member to erp_app;
grant select, insert on platform.approval_responsibility_history to erp_app;
