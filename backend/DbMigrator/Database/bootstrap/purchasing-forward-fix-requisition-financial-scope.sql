-- Preserve financial scope on Purchasing-owned requisitions and orders.
alter table business_purchasing.purchase_requisition
    add column if not exists project_id uuid,
    add column if not exists budget_bucket_id uuid;

alter table business_purchasing.purchase_order
    add column if not exists budget_bucket_id uuid;

alter table business_purchasing.purchase_requisition_conversion
    add column if not exists payload_hash text;

create table if not exists business_purchasing.purchase_order_command (
    tenant_id uuid not null,
    legal_entity_id uuid not null,
    purchase_order_id uuid not null,
    idempotency_key text not null,
    command_type text not null,
    payload_hash text not null,
    result_version bigint not null,
    result_state text not null,
    actor_id uuid not null,
    created_at timestamptz not null default now(),
    primary key (tenant_id, purchase_order_id, idempotency_key),
    foreign key (tenant_id, legal_entity_id, purchase_order_id)
        references business_purchasing.purchase_order(tenant_id, legal_entity_id, id),
    check (length(btrim(idempotency_key)) between 1 and 200),
    check (length(payload_hash) = 64),
    check (result_version > 0)
);

alter table business_purchasing.purchase_order_command enable row level security;
alter table business_purchasing.purchase_order_command force row level security;
drop policy if exists tenant_isolation on business_purchasing.purchase_order_command;
create policy tenant_isolation on business_purchasing.purchase_order_command
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

grant select, insert on business_purchasing.purchase_order_command to erp_app;
