-- Support analytics reads source facts directly; these indexes keep the bounded
-- report and drill-through queries tenant scoped and avoid a reporting cache.
create index if not exists ix_support_case_reporting_created
 on business_support.support_case(tenant_id,created_at,id);
create index if not exists ix_support_case_reporting_resolved
 on business_support.support_case(tenant_id,resolved_at,id)
 where resolved_at is not null;
create index if not exists ix_support_case_reporting_dimensions
 on business_support.support_case(tenant_id,channel,category_code_snapshot,assigned_queue_id,created_at);
create index if not exists ix_support_case_state_reporting
 on business_support.support_case_state_history(tenant_id,occurred_at,to_status,case_id);
create index if not exists ix_support_csat_reporting
 on business_support.support_case_csat(tenant_id,submitted_at,case_id);

create table if not exists business_support.support_legacy_import_batch (
 tenant_id uuid not null,
 id uuid not null,
 legal_entity_id uuid not null,
 source_system text not null,
 batch_reference text not null,
 file_sha256 text not null,
 status text not null default 'Previewed',
 total_rows integer not null default 0,
 imported_rows integer not null default 0,
 already_imported_rows integer not null default 0,
 error_rows integer not null default 0,
 message_count integer not null default 0,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 committed_at timestamptz,
 primary key (tenant_id,id),
 unique (tenant_id,source_system,batch_reference),
 check (status in ('Previewed','Validated','ValidationFailed','Committed','Replayed')),
 check (total_rows >= 0 and imported_rows >= 0 and already_imported_rows >= 0 and error_rows >= 0 and message_count >= 0),
 check (file_sha256 ~ '^[0-9a-fA-F]{64}$')
);

create table if not exists business_support.support_legacy_import_row (
 tenant_id uuid not null,
 id uuid not null,
 batch_id uuid not null,
 row_number integer not null,
 row_reference text not null,
 external_case_id text not null,
 payload jsonb not null,
 payload_sha256 text not null,
 status text not null default 'Ready',
 issue_codes jsonb not null default '[]'::jsonb,
 imported_case_id uuid,
 imported_message_count integer not null default 0,
 unknown_requester boolean not null default false,
 historical_sla_status text not null default 'Unknown',
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,batch_id,row_reference),
 unique (tenant_id,batch_id,external_case_id),
 foreign key (tenant_id,batch_id) references business_support.support_legacy_import_batch(tenant_id,id),
 check (status in ('Ready','Rejected','Imported','AlreadyImported')),
 check (historical_sla_status in ('Unknown','NotImported')),
 check (imported_message_count >= 0)
);

create table if not exists business_support.support_legacy_case_reference (
 tenant_id uuid not null,
 id uuid not null,
 source_system text not null,
 external_case_id text not null,
 batch_id uuid not null,
 case_id uuid not null,
 payload_sha256 text not null,
 original_created_at timestamptz not null,
 original_updated_at timestamptz,
 imported_at timestamptz not null default now(),
 unknown_requester boolean not null default false,
 historical_sla_status text not null default 'Unknown',
 primary key (tenant_id,id),
 unique (tenant_id,source_system,external_case_id),
 unique (tenant_id,batch_id,case_id),
 foreign key (tenant_id,batch_id) references business_support.support_legacy_import_batch(tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (historical_sla_status in ('Unknown','NotImported'))
);

create table if not exists business_support.support_legacy_message_reference (
 tenant_id uuid not null,
 id uuid not null,
 source_system text not null,
 external_message_id text not null,
 external_case_id text not null,
 batch_id uuid not null,
 case_id uuid not null,
 message_id uuid not null,
 original_created_at timestamptz not null,
 imported_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,source_system,external_message_id),
 foreign key (tenant_id,batch_id) references business_support.support_legacy_import_batch(tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 foreign key (tenant_id,message_id) references business_support.support_message(tenant_id,id)
);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables
   where table_schema='business_support' and table_name in ('support_legacy_import_batch','support_legacy_import_row','support_legacy_case_reference','support_legacy_message_reference') loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;

create index if not exists ix_support_legacy_import_rows on business_support.support_legacy_import_row(tenant_id,batch_id,status,row_number);
create index if not exists ix_support_legacy_case_reference_lookup on business_support.support_legacy_case_reference(tenant_id,source_system,external_case_id);
create index if not exists ix_support_legacy_case_reporting on business_support.support_legacy_case_reference(tenant_id,historical_sla_status,unknown_requester,case_id);
create index if not exists ix_support_legacy_message_reference_lookup on business_support.support_legacy_message_reference(tenant_id,source_system,external_case_id);
