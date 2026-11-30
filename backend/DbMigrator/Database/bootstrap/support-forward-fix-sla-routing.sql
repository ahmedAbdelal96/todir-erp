create table if not exists business_support.support_business_calendar (
 tenant_id uuid not null,
 id uuid not null,
 name text not null,
 time_zone text not null,
 working_days jsonb not null,
 daily_start time not null,
 daily_end time not null,
 holidays jsonb not null default '[]'::jsonb,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 check (daily_end > daily_start)
);

create table if not exists business_support.support_sla_policy_version (
 tenant_id uuid not null,
 id uuid not null,
 legal_entity_id uuid,
 name text not null,
 priority text,
 severity text,
 channel text,
 customer_tier text,
 business_calendar_id uuid,
 first_response_target_seconds integer,
 next_response_target_seconds integer,
 resolution_target_seconds integer not null,
 pause_policy text not null default 'WaitingCustomer',
 effective_from timestamptz not null,
 effective_to timestamptz,
 status text not null default 'Active',
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 check (first_response_target_seconds is null or first_response_target_seconds > 0),
 check (next_response_target_seconds is null or next_response_target_seconds > 0),
 check (resolution_target_seconds > 0),
 check (pause_policy in ('None','WaitingCustomer','WaitingCustomerAndApprovedDependency')),
 check (status in ('Draft','Active','Retired'))
);

create table if not exists business_support.support_case_sla (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 policy_version_id uuid not null,
 first_response_due_at timestamptz,
 next_response_due_at timestamptz,
 resolution_due_at timestamptz not null,
 first_response_at timestamptz,
 resolution_at timestamptz,
 first_response_breached boolean not null default false,
 resolution_breached boolean not null default false,
 paused_seconds bigint not null default 0,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,case_id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 foreign key (tenant_id,policy_version_id) references business_support.support_sla_policy_version(tenant_id,id)
);

create table if not exists business_support.support_case_sla_pause (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 reason text not null,
 started_at timestamptz not null,
 ended_at timestamptz,
 actor_id uuid,
 policy_basis text not null,
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (reason in ('WaitingCustomer','ApprovedExternalDependency')),
 check (ended_at is null or ended_at >= started_at)
);

create table if not exists business_support.support_team (
 tenant_id uuid not null,
 id uuid not null,
 name text not null,
 status text not null default 'Active',
 primary key (tenant_id,id),
 unique (tenant_id,name)
);

create table if not exists business_support.support_queue (
 tenant_id uuid not null,
 id uuid not null,
 team_id uuid,
 name text not null,
 status text not null default 'Active',
 primary key (tenant_id,id),
 unique (tenant_id,name),
 foreign key (tenant_id,team_id) references business_support.support_team(tenant_id,id)
);

create table if not exists business_support.support_queue_member (
 tenant_id uuid not null,
 queue_id uuid not null,
 agent_id uuid not null,
 capacity integer not null default 5,
 primary key (tenant_id,queue_id,agent_id),
 check (capacity > 0),
 foreign key (tenant_id,queue_id) references business_support.support_queue(tenant_id,id)
);

create table if not exists business_support.support_agent_presence (
 tenant_id uuid not null,
 agent_id uuid not null,
 presence text not null,
 capacity_override integer,
 changed_at timestamptz not null default now(),
 primary key (tenant_id,agent_id),
 check (presence in ('Available','Busy','Away','Offline')),
 check (capacity_override is null or capacity_override > 0)
);

create table if not exists business_support.support_routing_rule_version (
 tenant_id uuid not null,
 id uuid not null,
 name text not null,
 priority integer not null,
 conditions jsonb not null,
 target_queue_id uuid,
 assignment_mode text not null,
 effective_from timestamptz not null,
 effective_to timestamptz,
 status text not null default 'Active',
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 check (assignment_mode in ('QueueOnly','RoundRobin','LeastLoaded')),
 check (status in ('Draft','Active','Retired')),
 foreign key (tenant_id,target_queue_id) references business_support.support_queue(tenant_id,id)
);

create table if not exists business_support.support_case_routing_decision (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 rule_version_id uuid,
 queue_id uuid,
 agent_id uuid,
 routing_method text not null,
 explanation text not null,
 decided_at timestamptz not null default now(),
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 foreign key (tenant_id,rule_version_id) references business_support.support_routing_rule_version(tenant_id,id),
 foreign key (tenant_id,queue_id) references business_support.support_queue(tenant_id,id)
);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_support' and table_name like 'support_%' loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;

create index if not exists ix_support_case_sla_deadlines on business_support.support_case_sla(tenant_id,resolution_due_at,resolution_breached);
create index if not exists ix_support_case_sla_pause_open on business_support.support_case_sla_pause(tenant_id,case_id,ended_at) where ended_at is null;
create index if not exists ix_support_routing_rules on business_support.support_routing_rule_version(tenant_id,status,priority,effective_from);
