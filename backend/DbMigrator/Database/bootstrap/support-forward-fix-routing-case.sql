alter table business_support.support_case add column if not exists assigned_queue_id uuid;
do $$ begin
 if not exists (select 1 from pg_constraint where conname='fk_support_case_assigned_queue') then
  alter table business_support.support_case no force row level security;
  alter table business_support.support_queue no force row level security;
  alter table business_support.support_case add constraint fk_support_case_assigned_queue foreign key (tenant_id,assigned_queue_id) references business_support.support_queue(tenant_id,id);
  alter table business_support.support_queue force row level security;
  alter table business_support.support_case force row level security;
 end if;
end $$;
create index if not exists ix_support_case_queue_work on business_support.support_case(tenant_id,assigned_queue_id,status,updated_at desc);
