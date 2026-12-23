create table if not exists platform.tenant_data_export_job (
    id uuid primary key,
    tenant_id uuid not null references platform.tenant(id),
    requested_by uuid not null,
    idempotency_key text not null check (length(trim(idempotency_key)) between 8 and 160),
    request_sha256 char(64) not null check (request_sha256 ~ '^[0-9a-f]{64}$'),
    status text not null check (status in ('Requested','Running','Completed','Partial','Failed','Revoked')),
    attempt integer not null default 0 check (attempt >= 0),
    lease_token uuid,
    lease_until timestamptz,
    requested_at timestamptz not null default now(),
    started_at timestamptz,
    completed_at timestamptz,
    file_id uuid,
    file_size bigint check (file_size is null or file_size >= 0),
    sha256 char(64) check (sha256 is null or sha256 ~ '^[0-9a-f]{64}$'),
    coverage jsonb not null default '[]'::jsonb check (jsonb_typeof(coverage) = 'array'),
    failure_code text,
    unique (tenant_id, requested_by, idempotency_key),
    check ((status in ('Completed','Partial')) = (file_id is not null and file_size is not null and sha256 is not null)),
    check (status not in ('Completed','Partial') or completed_at is not null)
);

create index if not exists ix_tenant_data_export_job_queue
    on platform.tenant_data_export_job (requested_at, id)
    where status in ('Requested','Running');
create index if not exists ix_tenant_data_export_job_tenant_timeline
    on platform.tenant_data_export_job (tenant_id, requested_at desc, id desc);

alter table platform.tenant_data_export_job enable row level security;
alter table platform.tenant_data_export_job force row level security;
drop policy if exists tenant_isolation on platform.tenant_data_export_job;
create policy tenant_isolation on platform.tenant_data_export_job
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

revoke all privileges on table platform.tenant_data_export_job from public, erp_app, erp_dispatcher;
grant select, insert, update on table platform.tenant_data_export_job to erp_app;
