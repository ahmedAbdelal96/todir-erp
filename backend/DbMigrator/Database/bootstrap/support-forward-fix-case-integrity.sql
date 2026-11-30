alter table business_support.support_case add column if not exists category_id uuid;
alter table business_support.support_case add column if not exists waiting_on text;
alter table business_support.support_case add column if not exists resolution_code text;
alter table business_support.support_case add column if not exists resolution_notes text;
alter table business_support.support_case add column if not exists public_resolution text;
alter table business_support.support_case add column if not exists resolved_at timestamptz;
alter table business_support.support_case add column if not exists closed_at timestamptz;
alter table business_support.support_case add column if not exists requester_external_identity_id uuid;
alter table business_support.support_message add column if not exists channel text not null default 'Manual';
alter table business_support.support_message add column if not exists external_message_reference text;
alter table business_support.support_message add column if not exists original_text_body text;
alter table business_support.support_message add column if not exists translated_text_body text;

create table if not exists business_support.support_case_relation (
 tenant_id uuid not null,
 id uuid not null,
 source_case_id uuid not null,
 target_case_id uuid not null,
 relation_type text not null,
 reason text not null,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,source_case_id,target_case_id,relation_type),
 foreign key (tenant_id,source_case_id) references business_support.support_case(tenant_id,id),
 foreign key (tenant_id,target_case_id) references business_support.support_case(tenant_id,id),
 check (source_case_id <> target_case_id),
 check (relation_type in ('MergedInto','SplitFrom'))
);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_support' and table_name in ('support_case','support_message','support_case_relation') loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;

create unique index if not exists ux_support_message_external_reference on business_support.support_message(tenant_id,channel,external_message_reference) where external_message_reference is not null;
create index if not exists ix_support_case_waiting on business_support.support_case(tenant_id,waiting_on,status,updated_at desc);
