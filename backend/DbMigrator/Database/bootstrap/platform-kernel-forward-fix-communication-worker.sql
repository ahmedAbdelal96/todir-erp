alter table platform.communication_outbound_operation add column if not exists template_name text;
alter table platform.communication_outbound_operation add column if not exists media_url text;
alter table platform.communication_outbound_operation add column if not exists attempt_count integer not null default 0;
alter table platform.communication_outbound_operation add column if not exists last_attempt_at timestamptz;
create index if not exists ix_communication_outbound_worker
 on platform.communication_outbound_operation(tenant_id,status,last_attempt_at,created_at)
 where status in ('Pending','Unknown');
