create table if not exists business_expenses.business_advance_return_payment (
    tenant_id uuid not null,
    id uuid not null,
    legal_entity_id uuid not null,
    advance_id uuid not null,
    idempotency_key text not null,
    request_hash char(64) not null,
    amount numeric(19,4) not null,
    payment_account_id uuid not null,
    method text not null,
    payment_date date not null,
    posting_date date not null,
    payment_id uuid,
    state text not null default 'Pending',
    created_at timestamptz not null default now(),
    completed_at timestamptz,
    primary key (tenant_id,id),
    unique (tenant_id,advance_id,idempotency_key),
    foreign key (tenant_id,advance_id) references business_expenses.business_advance(tenant_id,id),
    check (amount > 0),
    check (length(idempotency_key) between 1 and 200),
    check (state in ('Pending','Completed'))
);
alter table business_expenses.business_advance_return_payment enable row level security;
alter table business_expenses.business_advance_return_payment force row level security;
drop policy if exists tenant_isolation on business_expenses.business_advance_return_payment;
create policy tenant_isolation on business_expenses.business_advance_return_payment using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
grant select,insert,update on business_expenses.business_advance_return_payment to erp_app;
create index if not exists ix_expenses_advance_return_scope on business_expenses.business_advance_return_payment(tenant_id,legal_entity_id,advance_id,state);
