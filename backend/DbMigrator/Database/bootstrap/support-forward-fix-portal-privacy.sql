-- Support portal authorization is a scope over an already authenticated external principal.
-- It is not a Support-owned authentication or identity system.
alter table business_support.support_case add column if not exists site_id uuid;

create table if not exists business_support.support_portal_access_scope (
 tenant_id uuid not null,
 id uuid not null,
 external_identity_id uuid not null,
 party_id uuid not null,
 role text not null,
 site_id uuid,
 active boolean not null default true,
 reason text not null,
 granted_by uuid not null,
 granted_at timestamptz not null default now(),
 revoked_at timestamptz,
 primary key (tenant_id,id),
 foreign key (tenant_id,external_identity_id) references business_support.support_external_identity(tenant_id,id),
 check (role in ('Requester','AccountAdmin')),
 check ((role = 'AccountAdmin') or site_id is null)
);

create unique index if not exists ux_support_portal_scope_active
 on business_support.support_portal_access_scope(tenant_id,external_identity_id,party_id,role,coalesce(site_id,'00000000-0000-0000-0000-000000000000'::uuid))
 where active;
create index if not exists ix_support_portal_scope_lookup
 on business_support.support_portal_access_scope(tenant_id,external_identity_id,party_id,active,site_id);

create table if not exists business_support.support_case_attachment (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 message_id uuid,
 file_id uuid not null,
 visibility text not null,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,file_id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 foreign key (tenant_id,message_id) references business_support.support_message(tenant_id,id),
 check (visibility in ('Customer','Internal'))
);
create index if not exists ix_support_case_attachment_case on business_support.support_case_attachment(tenant_id,case_id,visibility,created_at,id);

alter table business_support.support_case_csat add column if not exists external_identity_id uuid;
create unique index if not exists ux_support_case_csat_external_identity
 on business_support.support_case_csat(tenant_id,case_id,external_identity_id)
 where external_identity_id is not null;

create table if not exists business_support.support_case_privacy_control (
 tenant_id uuid not null,
 case_id uuid not null,
 legal_hold boolean not null default false,
 legal_hold_reason text,
 legal_hold_set_by uuid,
 legal_hold_set_at timestamptz,
 redacted_at timestamptz,
 redacted_by uuid,
 redaction_reason text,
 last_exported_at timestamptz,
 primary key (tenant_id,case_id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (legal_hold = false or (legal_hold_reason is not null and legal_hold_set_at is not null)),
 check (redacted_at is null or redaction_reason is not null)
);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_support' and table_name in ('support_case','support_portal_access_scope','support_case_attachment','support_case_csat','support_case_privacy_control') loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;
