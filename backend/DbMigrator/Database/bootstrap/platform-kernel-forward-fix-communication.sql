create table if not exists platform.communication_provider_definition (
 provider text primary key,
 channel text not null,
 capabilities integer not null default 0,
 available boolean not null default true,
 check (channel in ('WhatsApp','Email','Sms'))
);
insert into platform.communication_provider_definition(provider,channel,capabilities,available) values
 ('MetaWhatsApp','WhatsApp',127,true),
 ('TwilioWhatsApp','WhatsApp',109,true),
 ('Email','Email',73,false)
on conflict (provider) do update set channel=excluded.channel,capabilities=excluded.capabilities,available=excluded.available;

create table if not exists platform.communication_account (
 tenant_id uuid not null,
 id uuid not null,
 channel text not null,
 provider text not null,
 display_name text not null,
 sender_reference text not null,
 credential_reference text not null,
 capabilities integer not null default 0,
 enabled boolean not null default false,
 last_verified_at timestamptz,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,provider,sender_reference),
 check (channel in ('WhatsApp','Email','Sms')),
 check (credential_reference <> '')
);

create table if not exists platform.communication_outbound_operation (
 tenant_id uuid not null,
 id uuid not null,
 account_id uuid not null,
 channel text not null,
 provider text not null,
 idempotency_key text not null,
 recipient text not null,
 text_body text not null,
 status text not null default 'Pending',
 provider_reference text,
 error_code text,
 correlation_id uuid,
 created_at timestamptz not null default now(),
 sent_at timestamptz,
 primary key (tenant_id,id),
 unique (tenant_id,account_id,idempotency_key),
 foreign key (tenant_id,account_id) references platform.communication_account(tenant_id,id),
 check (status in ('Pending','Sent','Delivered','Read','Failed','Unknown'))
);

create table if not exists platform.communication_inbound_event (
 tenant_id uuid not null,
 id uuid not null,
 account_id uuid not null,
 provider text not null,
 provider_event_reference text not null,
 sender text not null,
 recipient text,
 text_body text,
 occurred_at timestamptz not null,
 received_at timestamptz not null default now(),
 processed_at timestamptz,
 primary key (tenant_id,id),
 unique (tenant_id,provider,provider_event_reference),
 foreign key (tenant_id,account_id) references platform.communication_account(tenant_id,id)
);

alter table platform.communication_account enable row level security;
alter table platform.communication_account force row level security;
alter table platform.communication_outbound_operation enable row level security;
alter table platform.communication_outbound_operation force row level security;
alter table platform.communication_inbound_event enable row level security;
alter table platform.communication_inbound_event force row level security;
drop policy if exists tenant_isolation on platform.communication_account;
drop policy if exists tenant_isolation on platform.communication_outbound_operation;
drop policy if exists tenant_isolation on platform.communication_inbound_event;
create policy tenant_isolation on platform.communication_account using (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid);
create policy tenant_isolation on platform.communication_outbound_operation using (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid);
create policy tenant_isolation on platform.communication_inbound_event using (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid);
grant select on platform.communication_provider_definition to erp_app;
grant select,insert,update on platform.communication_account to erp_app;
grant select,insert,update on platform.communication_outbound_operation to erp_app;
grant select,insert,update on platform.communication_inbound_event to erp_app;
create index if not exists ix_communication_outbound_pending on platform.communication_outbound_operation(tenant_id,status,created_at) where status in ('Pending','Unknown');

alter table platform.communication_inbound_event add column if not exists provider_message_reference text;

create table if not exists platform.communication_delivery_event (
 tenant_id uuid not null,
 id uuid not null,
 account_id uuid not null,
 provider text not null,
 provider_event_reference text not null,
 provider_message_reference text not null,
 status text not null,
 occurred_at timestamptz not null,
 received_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,provider,provider_event_reference),
 foreign key (tenant_id,account_id) references platform.communication_account(tenant_id,id),
 check (status in ('Sent','Delivered','Read','Failed','Unknown'))
);

alter table platform.communication_delivery_event enable row level security;
alter table platform.communication_delivery_event force row level security;
drop policy if exists tenant_isolation on platform.communication_delivery_event;
create policy tenant_isolation on platform.communication_delivery_event using (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid);
grant select,insert on platform.communication_delivery_event to erp_app;
create index if not exists ix_communication_inbound_processing on platform.communication_inbound_event(tenant_id,processed_at,received_at);
create index if not exists ix_communication_delivery_message on platform.communication_delivery_event(tenant_id,account_id,provider_message_reference,occurred_at desc);
