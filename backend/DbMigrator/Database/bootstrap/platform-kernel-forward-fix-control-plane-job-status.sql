create table if not exists platform.control_plane_job_status (
    job_key text primary key check (length(trim(job_key)) between 3 and 120),
    status text not null check (status in ('Running', 'Succeeded', 'Failed')),
    last_started_at timestamptz,
    last_completed_at timestamptz,
    last_succeeded_at timestamptz,
    consecutive_failures integer not null default 0 check (consecutive_failures >= 0),
    last_failure_code text,
    version bigint not null default 1 check (version > 0),
    updated_at timestamptz not null default now(),
    check (status = 'Running' or last_completed_at is null or last_started_at is null or last_completed_at >= last_started_at),
    check (last_succeeded_at is null or last_completed_at is null or last_succeeded_at <= last_completed_at)
);

revoke all privileges on table platform.control_plane_job_status from public, erp_app;
grant select, insert, update on table platform.control_plane_job_status to erp_app;
