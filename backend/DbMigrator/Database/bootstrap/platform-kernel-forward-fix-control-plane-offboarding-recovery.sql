-- A commercial offboarding intent and its completed revocations are separate facts.
create table if not exists platform.control_plane_offboarding (
    customer_id uuid not null references platform.control_plane_customer(id),
    tenant_id uuid not null references platform.tenant(id),
    request_version bigint not null check (request_version > 0),
    requested_by uuid not null,
    reason text not null check (length(trim(reason)) between 1 and 500),
    status text not null default 'Pending' check (status in ('Pending','Completed')),
    requested_at timestamptz not null default now(),
    completed_at timestamptz,
    revoked_web_sessions integer not null default 0 check (revoked_web_sessions >= 0),
    revoked_mobile_sessions integer not null default 0 check (revoked_mobile_sessions >= 0),
    revoked_support_grants integer not null default 0 check (revoked_support_grants >= 0),
    primary key (customer_id, tenant_id, request_version),
    check ((status='Completed') = (completed_at is not null))
);
create unique index if not exists uq_control_plane_offboarding_pending_tenant
    on platform.control_plane_offboarding(tenant_id) where status='Pending';
create index if not exists ix_control_plane_offboarding_pending
    on platform.control_plane_offboarding(requested_at,tenant_id) where status='Pending';
revoke all privileges on table platform.control_plane_offboarding from public, erp_app, erp_dispatcher;
grant select, insert, update on table platform.control_plane_offboarding to erp_app;
