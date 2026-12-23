create table if not exists platform.control_plane_collection_schedule_amendment (
    id uuid primary key,
    subscription_id uuid not null references platform.control_plane_subscription(id),
    subscription_version bigint not null check (subscription_version > 0),
    previous_schedule jsonb not null,
    actor_identity_id uuid not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    created_at timestamptz not null default now()
);

create index if not exists ix_control_plane_collection_schedule_amendment_history
    on platform.control_plane_collection_schedule_amendment(subscription_id, created_at desc, id desc);

revoke all privileges on table platform.control_plane_collection_schedule_amendment from public, erp_app;
grant select, insert on table platform.control_plane_collection_schedule_amendment to erp_app;
