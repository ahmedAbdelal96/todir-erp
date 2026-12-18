create table if not exists business_purchasing.purchase_requisition_command (
    tenant_id uuid not null,
    legal_entity_id uuid not null,
    requisition_id uuid not null,
    id uuid not null,
    idempotency_key text not null,
    command_type text not null,
    actor_id uuid not null,
    request_version bigint not null,
    result_version bigint not null,
    created_at timestamptz not null default now(),
    primary key (tenant_id, id),
    unique (tenant_id, legal_entity_id, idempotency_key),
    unique (tenant_id, legal_entity_id, requisition_id, command_type, request_version),
    foreign key (tenant_id, legal_entity_id, requisition_id)
        references business_purchasing.purchase_requisition (tenant_id, legal_entity_id, id),
    check (length(btrim(idempotency_key)) between 1 and 200),
    check (command_type in ('Submit', 'Decision:Approved', 'Decision:Rejected')),
    check (request_version > 0 and result_version = request_version + 1)
);

alter table business_purchasing.purchase_requisition_command enable row level security;
alter table business_purchasing.purchase_requisition_command force row level security;
drop policy if exists purchase_requisition_command_tenant_isolation on business_purchasing.purchase_requisition_command;
create policy purchase_requisition_command_tenant_isolation
    on business_purchasing.purchase_requisition_command
    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
grant select, insert on business_purchasing.purchase_requisition_command to erp_app;
