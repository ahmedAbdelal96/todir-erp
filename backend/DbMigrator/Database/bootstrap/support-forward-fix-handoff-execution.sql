alter table business_support.support_handoff add column if not exists attempt_count integer not null default 0;
alter table business_support.support_handoff add column if not exists last_attempt_at timestamptz;
alter table business_support.support_handoff add column if not exists last_error text;
create index if not exists ix_support_handoff_execution on business_support.support_handoff(tenant_id,state,last_attempt_at);
