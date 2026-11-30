create table if not exists business_support.support_knowledge_article_version (
 tenant_id uuid not null,
 id uuid not null,
 article_id uuid not null,
 version_number integer not null,
 title text not null,
 body text not null,
 locale text not null,
 status text not null default 'Draft',
 created_by uuid not null,
 created_at timestamptz not null default now(),
 reviewed_by uuid,
 reviewed_at timestamptz,
 published_at timestamptz,
 primary key (tenant_id,id),
 unique (tenant_id,article_id,version_number),
 check (status in ('Draft','InReview','Published','Retired'))
);
alter table business_support.support_knowledge_article no force row level security;
alter table business_support.support_knowledge_article_version no force row level security;
do $$ begin
 if not exists (select 1 from pg_constraint where conname='fk_support_knowledge_version_article') then
  alter table business_support.support_knowledge_article_version add constraint fk_support_knowledge_version_article foreign key (tenant_id,article_id) references business_support.support_knowledge_article(tenant_id,id);
 end if;
end $$;
alter table business_support.support_knowledge_article_version enable row level security;
alter table business_support.support_knowledge_article_version force row level security;
alter table business_support.support_knowledge_article force row level security;
drop policy if exists tenant_isolation on business_support.support_knowledge_article_version;
create policy tenant_isolation on business_support.support_knowledge_article_version using (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid) with check (tenant_id = nullif(current_setting('app.tenant_id',true),'')::uuid);
grant select,insert,update on business_support.support_knowledge_article_version to erp_app;
create index if not exists ix_support_knowledge_versions on business_support.support_knowledge_article_version(tenant_id,article_id,status,version_number desc);
