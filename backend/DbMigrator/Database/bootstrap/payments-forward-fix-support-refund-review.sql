create table if not exists finance_payments.payment_refund_review (
    tenant_id uuid not null,
    legal_entity_id uuid not null,
    id uuid not null,
    customer_party_id uuid not null,
    original_payment_id uuid not null,
    payment_account_id uuid not null,
    amount numeric(20,6) not null check (amount > 0),
    reason_code text not null,
    requested_date date not null,
    state text not null default 'Requested' check (state in ('Requested','UnderReview','Approved','Rejected','Converted')),
    support_external_reference text not null,
    created_by uuid not null,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    primary key (tenant_id,id),
    unique (tenant_id,support_external_reference),
    foreign key (tenant_id,legal_entity_id,original_payment_id) references finance_payments.payment(tenant_id,legal_entity_id,id),
    foreign key (tenant_id,legal_entity_id,payment_account_id) references finance_payments.payment_account(tenant_id,legal_entity_id,id)
);
alter table finance_payments.payment_refund_review enable row level security;
alter table finance_payments.payment_refund_review force row level security;
drop policy if exists tenant_isolation on finance_payments.payment_refund_review;
create policy tenant_isolation on finance_payments.payment_refund_review using (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid);
grant select,insert,update on finance_payments.payment_refund_review to erp_app;
