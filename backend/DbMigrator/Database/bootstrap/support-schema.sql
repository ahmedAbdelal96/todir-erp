create schema if not exists business_support authorization erp_owner;
revoke all on schema business_support from public;
grant usage on schema business_support to erp_app;

create table if not exists business_support.support_case (
 tenant_id uuid not null,
 id uuid not null,
 legal_entity_id uuid not null,
 case_number text not null,
 customer_party_id uuid,
 requester_contact_id uuid,
 subject text not null,
 status text not null default 'Open',
 priority text not null default 'Normal',
 severity text not null default 'Normal',
 channel text not null,
 assigned_agent_id uuid,
 creation_idempotency_key text not null,
 row_version bigint not null default 1,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,case_number),
 unique (tenant_id,creation_idempotency_key),
 check (status in ('Open','InProgress','Waiting','Resolved','Closed')),
 check (priority in ('Low','Normal','High','Urgent')),
 check (severity in ('Minor','Normal','Major','Critical')),
 check (channel in ('Manual','Email','WhatsApp','Phone','Portal','Chat')),
 check (row_version > 0)
);

create table if not exists business_support.support_conversation (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 channel text not null,
 external_thread_key text,
 created_at timestamptz not null,
 last_activity_at timestamptz not null,
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (channel in ('Manual','Email','WhatsApp','Phone','Portal','Chat'))
);

create table if not exists business_support.support_message (
 tenant_id uuid not null,
 id uuid not null,
 conversation_id uuid not null,
 case_id uuid not null,
 visibility text not null,
 author_type text not null,
 author_id uuid,
 text_body text not null,
 idempotency_key text not null,
 created_at timestamptz not null,
 primary key (tenant_id,id),
 unique (tenant_id,idempotency_key),
 foreign key (tenant_id,conversation_id) references business_support.support_conversation(tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (visibility in ('Customer','Internal')),
 check (author_type in ('Agent','Customer','System'))
);

create table if not exists business_support.support_case_assignment (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 agent_id uuid,
 reason text,
 assigned_by uuid not null,
 assigned_at timestamptz not null,
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id)
);

create table if not exists business_support.support_case_state_history (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 from_status text,
 to_status text not null,
 reason text,
 actor_id uuid not null,
 occurred_at timestamptz not null,
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id)
);

create index if not exists ix_support_case_worklist on business_support.support_case(tenant_id,status,assigned_agent_id,updated_at desc,id desc);
create index if not exists ix_support_message_timeline on business_support.support_message(tenant_id,case_id,created_at,id);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_support' and table_type='BASE TABLE' loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;
