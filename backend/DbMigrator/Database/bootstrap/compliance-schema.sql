create schema if not exists business_compliance authorization erp_owner;
revoke all on schema business_compliance from public;
grant usage on schema business_compliance to erp_app;

create table if not exists business_compliance.provider_configuration (
 tenant_id uuid not null,
 id uuid not null,
 legal_entity_id uuid not null,
 country_code text not null,
 provider_code text not null,
 environment text not null,
 client_id text not null,
 client_secret_ref text not null,
 signing_certificate_ref text not null,
 status text not null default 'Disabled',
 version bigint not null default 1,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 updated_by uuid not null,
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,legal_entity_id,country_code,provider_code,environment),
 check (country_code ~ '^[A-Z]{2}$'),
 check (provider_code ~ '^[a-z0-9-]{2,40}$'),
 check (environment in ('Sandbox','Production')),
 check (status in ('Disabled','Enabled')),
 check (length(client_id) between 1 and 200),
 check (length(client_secret_ref) between 1 and 500),
 check (length(signing_certificate_ref) between 1 and 500),
 check (version > 0)
);

create table if not exists business_compliance.document_submission (
 tenant_id uuid not null,
 id uuid not null,
 legal_entity_id uuid not null,
 invoice_id uuid not null,
 country_code text not null,
 provider_code text not null,
 document_type text not null,
 snapshot_schema_version integer not null,
 snapshot_hash char(64) not null,
 prepared_payload_hash char(64) not null,
 internal_document_id text not null,
 idempotency_key text not null,
 state text not null,
 external_submission_id text,
 external_document_id text,
 external_long_id text,
 accepted_at timestamptz,
 valid_at timestamptz,
 cancelled_at timestamptz,
 next_attempt_at timestamptz,
 attempt_count integer not null default 0,
 lease_id uuid,
 lease_until timestamptz,
 last_safe_error_code text,
 last_safe_error_message text,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 row_version bigint not null default 1,
 primary key (tenant_id,id),
 unique (tenant_id,legal_entity_id,invoice_id,provider_code,document_type),
 unique (tenant_id,legal_entity_id,idempotency_key),
 check (country_code ~ '^[A-Z]{2}$'),
 check (state in ('Ready','Prepared','Submitting','Submitted','PendingValidation','Valid','Invalid','Rejected','CancelPending','Cancelled','Unknown','FailedRetryable')),
 check (snapshot_schema_version > 0),
 check (snapshot_hash ~ '^[0-9a-f]{64}$'),
 check (prepared_payload_hash ~ '^[0-9a-f]{64}$'),
 check (attempt_count >= 0),
 check (row_version > 0),
 check ((state='Submitting') = (lease_id is not null and lease_until is not null))
);

create table if not exists business_compliance.submission_attempt (
 tenant_id uuid not null,
 id uuid not null,
 submission_id uuid not null,
 attempt_number integer not null,
 operation text not null,
 request_hash char(64) not null,
 result_class text not null,
 external_http_status integer,
 started_at timestamptz not null,
 completed_at timestamptz,
 safe_error_code text,
 correlation_id uuid not null,
 primary key (tenant_id,id),
 unique (tenant_id,submission_id,attempt_number),
 foreign key (tenant_id,submission_id) references business_compliance.document_submission(tenant_id,id),
 check (operation in ('Submit','Reconcile','Cancel')),
 check (result_class in ('Started','Accepted','Rejected','Unknown','Retryable','Reconciled','Cancelled')),
 check (request_hash ~ '^[0-9a-f]{64}$'),
 check (attempt_number > 0)
);

create table if not exists business_compliance.regulatory_state_history (
 tenant_id uuid not null,
 id uuid not null,
 submission_id uuid not null,
 from_state text,
 to_state text not null,
 actor_kind text not null,
 actor_id uuid,
 reason_code text,
 occurred_at timestamptz not null default now(),
 correlation_id uuid not null,
 primary key (tenant_id,id),
 foreign key (tenant_id,submission_id) references business_compliance.document_submission(tenant_id,id),
 check (actor_kind in ('User','Worker','Provider'))
);

create index if not exists ix_compliance_submission_entity_state on business_compliance.document_submission(tenant_id,legal_entity_id,state,updated_at desc,id desc);
create index if not exists ix_compliance_submission_invoice on business_compliance.document_submission(tenant_id,legal_entity_id,invoice_id,created_at desc);
create index if not exists ix_compliance_submission_retry on business_compliance.document_submission(next_attempt_at,created_at) where state='FailedRetryable';

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_compliance' and table_type='BASE TABLE' loop
  execute format('alter table business_compliance.%I enable row level security',item.table_name);
  execute format('alter table business_compliance.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_compliance.%I',item.table_name);
  execute format('create policy tenant_isolation on business_compliance.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_compliance.%I to erp_app',item.table_name);
 end loop;
end $$;
