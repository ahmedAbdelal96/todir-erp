create table if not exists platform.control_plane_collection_reminder_policy (
    singleton boolean primary key default true check (singleton),
    reminder_days_before_due integer[] not null check (cardinality(reminder_days_before_due) between 1 and 10),
    recipient_operator_ids uuid[] not null default array[]::uuid[] check (cardinality(recipient_operator_ids) <= 100),
    version bigint not null default 1 check (version > 0),
    changed_by uuid not null,
    changed_at timestamptz not null default now(),
    reason text not null check (length(trim(reason)) between 1 and 500),
    check (array_position(reminder_days_before_due, null) is null),
    check (array_position(recipient_operator_ids, null) is null)
);

create table if not exists platform.control_plane_collection_reminder_policy_audit (
    id uuid primary key,
    policy_version bigint not null check (policy_version > 0),
    actor_identity_id uuid not null,
    reminder_days_before_due integer[] not null,
    recipient_operator_ids uuid[] not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    changed_at timestamptz not null
);

revoke all privileges on table platform.control_plane_collection_reminder_policy, platform.control_plane_collection_reminder_policy_audit from public, erp_app;
grant select, insert, update on table platform.control_plane_collection_reminder_policy to erp_app;
grant select, insert on table platform.control_plane_collection_reminder_policy_audit to erp_app;
