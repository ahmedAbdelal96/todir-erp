create table if not exists business_support.support_case_sla_event (
 tenant_id uuid not null,
 id uuid not null,
 sla_id uuid not null,
 case_id uuid not null,
 event_type text not null,
 metric text,
 deadline_at timestamptz,
 previous_deadline_at timestamptz,
 new_deadline_at timestamptz,
 reason text,
 actor_id uuid,
 source text not null,
 occurred_at timestamptz not null default now(),
 primary key (tenant_id,id),
 foreign key (tenant_id,sla_id) references business_support.support_case_sla(tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (event_type in ('Breach','Override')),
 check (metric is null or metric in ('FirstResponse','NextResponse','Resolution'))
);
alter table business_support.support_case_sla_event add column if not exists details jsonb not null default '{}'::jsonb;

alter table business_support.support_case_sla_event enable row level security;
alter table business_support.support_case_sla_event force row level security;
drop policy if exists tenant_isolation on business_support.support_case_sla_event;
create policy tenant_isolation on business_support.support_case_sla_event
 using (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid)
 with check (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid);
grant select,insert on business_support.support_case_sla_event to erp_app;
create unique index if not exists ux_support_case_sla_breach_event
 on business_support.support_case_sla_event(tenant_id,sla_id,metric)
 where event_type='Breach';

create index if not exists ix_support_case_sla_first_response_deadlines
 on business_support.support_case_sla(tenant_id,first_response_due_at,first_response_breached)
 where first_response_at is null and first_response_breached=false;
create index if not exists ix_support_case_sla_resolution_deadlines
 on business_support.support_case_sla(tenant_id,resolution_due_at,resolution_breached)
 where resolution_at is null and resolution_breached=false;

create or replace function business_support.list_scheduled_scopes()
returns table(tenant_id uuid, legal_entity_id uuid)
language plpgsql
security definer
set search_path = business_support, platform, pg_catalog
as $$
begin
    return query
    select distinct c.tenant_id, c.legal_entity_id
    from business_support.support_case c
    join business_support.support_case_sla s on s.tenant_id=c.tenant_id and s.case_id=c.id
    where c.status in ('Open','InProgress','Waiting')
    order by c.tenant_id, c.legal_entity_id;
end;
$$;
revoke all on function business_support.list_scheduled_scopes() from public;
grant execute on function business_support.list_scheduled_scopes() to erp_app;
reset role;
alter function business_support.list_scheduled_scopes() owner to erp_dispatcher;
set role erp_owner;
