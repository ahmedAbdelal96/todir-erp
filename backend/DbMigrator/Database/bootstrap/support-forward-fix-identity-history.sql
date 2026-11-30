create table if not exists business_support.support_external_identity_link_history (
 tenant_id uuid not null,
 id uuid not null,
 external_identity_id uuid not null,
 previous_contact_id uuid,
 previous_party_id uuid,
 new_contact_id uuid,
 new_party_id uuid,
 reason text not null,
 actor_id uuid not null,
 occurred_at timestamptz not null default now(),
 primary key (tenant_id,id),
 foreign key (tenant_id,external_identity_id) references business_support.support_external_identity(tenant_id,id)
);

alter table business_support.support_external_identity_link_history enable row level security;
alter table business_support.support_external_identity_link_history force row level security;
drop policy if exists tenant_isolation on business_support.support_external_identity_link_history;
create policy tenant_isolation on business_support.support_external_identity_link_history using (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid);
grant select,insert on business_support.support_external_identity_link_history to erp_app;
