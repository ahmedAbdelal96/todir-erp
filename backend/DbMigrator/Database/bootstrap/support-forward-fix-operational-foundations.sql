create table if not exists business_support.support_category (
 tenant_id uuid not null,
 id uuid not null,
 parent_id uuid,
 code text not null,
 name_ar text not null,
 name_en text not null,
 status text not null default 'Active',
 version integer not null default 1,
 primary key (tenant_id,id),
 unique (tenant_id,code),
 foreign key (tenant_id,parent_id) references business_support.support_category(tenant_id,id),
 check (status in ('Draft','Active','Retired'))
);

create table if not exists business_support.support_external_identity (
 tenant_id uuid not null,
 id uuid not null,
 channel text not null,
 normalized_address text not null,
 display_name text,
 provider_identity_ref text,
 verification_state text not null default 'Unverified',
 linked_contact_id uuid,
 linked_party_id uuid,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,channel,normalized_address),
 check (channel in ('Email','WhatsApp','Phone','Portal','WebForm')),
 check (verification_state in ('Unverified','Verified','Ambiguous','Rejected'))
);

create table if not exists business_support.support_case_reference (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 source_module text not null,
 source_type text not null,
 source_id uuid not null,
 reference_label text,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,case_id,source_module,source_type,source_id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id)
);

create table if not exists business_support.support_phone_interaction (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 direction text not null,
 phone_number text not null,
 started_at timestamptz not null,
 duration_seconds integer,
 outcome text,
 recording_reference text,
 notes text,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (direction in ('Inbound','Outbound')),
 check (duration_seconds is null or duration_seconds >= 0)
);

create table if not exists business_support.support_escalation (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 escalation_type text not null,
 reason text not null,
 trigger text not null,
 owner_agent_id uuid,
 status text not null default 'Open',
 created_by uuid not null,
 created_at timestamptz not null default now(),
 resolved_at timestamptz,
 primary key (tenant_id,id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (status in ('Open','Acknowledged','Resolved','Cancelled'))
);

create table if not exists business_support.support_handoff (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 target_capability text not null,
 request_type text not null,
 context jsonb not null default '{}'::jsonb,
 state text not null default 'Requested',
 linked_object_type text,
 linked_object_id uuid,
 idempotency_key text not null,
 requested_by uuid not null,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,idempotency_key),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (state in ('Requested','Accepted','InProgress','Completed','Rejected','Cancelled'))
);

create table if not exists business_support.support_knowledge_article (
 tenant_id uuid not null,
 id uuid not null,
 slug text not null,
 title text not null,
 locale text not null,
 body text not null,
 category_id uuid,
 status text not null default 'Draft',
 owner_team_id uuid,
 review_due_at timestamptz,
 published_at timestamptz,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,slug,locale),
 check (status in ('Draft','InReview','Published','Retired'))
);

create table if not exists business_support.support_reply_template (
 tenant_id uuid not null,
 id uuid not null,
 code text not null,
 locale text not null,
 name text not null,
 body text not null,
 status text not null default 'Draft',
 created_by uuid not null,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,code,locale),
 check (status in ('Draft','Active','Retired'))
);

create table if not exists business_support.support_case_csat (
 tenant_id uuid not null,
 id uuid not null,
 case_id uuid not null,
 score integer not null,
 comment text,
 channel text not null,
 submitted_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,case_id),
 foreign key (tenant_id,case_id) references business_support.support_case(tenant_id,id),
 check (score between 1 and 5)
);

create table if not exists business_support.support_known_issue (
 tenant_id uuid not null,
 id uuid not null,
 code text not null,
 title text not null,
 description text not null,
 status text not null default 'Open',
 workaround text,
 knowledge_article_id uuid,
 created_by uuid not null,
 created_at timestamptz not null default now(),
 updated_at timestamptz not null default now(),
 primary key (tenant_id,id),
 unique (tenant_id,code),
 check (status in ('Open','Mitigated','Resolved','Retired'))
);

do $$ declare item record; begin
 for item in select table_name from information_schema.tables where table_schema='business_support' and table_name like 'support_%' loop
  execute format('alter table business_support.%I enable row level security',item.table_name);
  execute format('alter table business_support.%I force row level security',item.table_name);
  execute format('drop policy if exists tenant_isolation on business_support.%I',item.table_name);
  execute format('create policy tenant_isolation on business_support.%I using (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',item.table_name);
  execute format('grant select,insert,update on business_support.%I to erp_app',item.table_name);
 end loop;
end $$;

create index if not exists ix_support_external_identity_lookup on business_support.support_external_identity(tenant_id,channel,normalized_address);
create index if not exists ix_support_case_references on business_support.support_case_reference(tenant_id,case_id,source_module,source_type);
create index if not exists ix_support_knowledge_search on business_support.support_knowledge_article using gin(to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')));
