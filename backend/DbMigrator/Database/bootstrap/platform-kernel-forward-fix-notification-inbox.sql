create table if not exists platform.notification_occurrence (
    tenant_id uuid not null,
    id uuid not null,
    legal_entity_id uuid not null,
    owner_module text not null,
    owner_entity_type text not null,
    owner_entity_id uuid not null,
    resource_version bigint not null,
    policy_version_id uuid not null,
    semantic_key text not null,
    title_key text not null,
    summary_key text not null,
    created_at timestamptz not null default now(),
    expires_at timestamptz,
    correlation_id text,
    primary key (tenant_id, id),
    unique (tenant_id, owner_module, owner_entity_type, owner_entity_id, semantic_key, policy_version_id),
    foreign key (tenant_id) references platform.tenant(id),
    foreign key (tenant_id, legal_entity_id) references platform.legal_entity(tenant_id, id),
    check (owner_module = lower(trim(owner_module)) and owner_entity_type = lower(trim(owner_entity_type))),
    check (resource_version > 0),
    check (length(semantic_key) between 1 and 160),
    check (length(title_key) between 1 and 160 and length(summary_key) between 1 and 160),
    check (correlation_id is null or length(correlation_id) <= 120),
    check (expires_at is null or expires_at > created_at)
);

create index if not exists ix_platform_notification_occurrence_recipient_page
    on platform.notification_occurrence(tenant_id, legal_entity_id, created_at desc, id desc);

create table if not exists platform.notification_occurrence_recipient (
    tenant_id uuid not null,
    notification_id uuid not null,
    membership_id uuid not null,
    created_at timestamptz not null default now(),
    read_at timestamptz,
    primary key (tenant_id, notification_id, membership_id),
    foreign key (tenant_id, notification_id) references platform.notification_occurrence(tenant_id, id),
    foreign key (tenant_id, membership_id) references platform.membership(tenant_id, id)
);

create index if not exists ix_platform_notification_recipient_unread
    on platform.notification_occurrence_recipient(tenant_id, membership_id, notification_id)
    where read_at is null;

alter table platform.notification_occurrence enable row level security;
alter table platform.notification_occurrence force row level security;
drop policy if exists notification_occurrence_tenant_isolation on platform.notification_occurrence;
create policy notification_occurrence_tenant_isolation on platform.notification_occurrence
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

alter table platform.notification_occurrence_recipient enable row level security;
alter table platform.notification_occurrence_recipient force row level security;
drop policy if exists notification_occurrence_recipient_tenant_isolation on platform.notification_occurrence_recipient;
create policy notification_occurrence_recipient_tenant_isolation on platform.notification_occurrence_recipient
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

revoke all privileges on table platform.notification_occurrence from erp_app;
revoke all privileges on table platform.notification_occurrence_recipient from erp_app;
grant select, insert on platform.notification_occurrence to erp_app;
grant select, insert on platform.notification_occurrence_recipient to erp_app;
grant update (read_at) on platform.notification_occurrence_recipient to erp_app;
