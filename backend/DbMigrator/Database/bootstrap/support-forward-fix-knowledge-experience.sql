alter table business_support.support_knowledge_article add column if not exists audience text not null default 'InternalAgent';
do $$ begin
 if not exists (select 1 from pg_constraint where conname='support_knowledge_audience_check') then
  alter table business_support.support_knowledge_article add constraint support_knowledge_audience_check check (audience in ('InternalAgent','CustomerPortal','Public','Partner'));
 end if;
end $$;
create index if not exists ix_support_knowledge_customer_search on business_support.support_knowledge_article(tenant_id,locale,status,audience,updated_at desc);
