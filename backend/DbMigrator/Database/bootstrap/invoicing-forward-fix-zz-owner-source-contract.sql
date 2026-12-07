-- Owner contract: trusted provenance is explicit; historical rows stay conservative.
alter table business_invoicing.invoice
  add column if not exists source_provenance_state text not null default 'UnknownLegacyOrigin',
  add column if not exists source_provenance_evidence text;

update business_invoicing.invoice
   set source_provenance_state = 'UnknownLegacyOrigin'
 where source_provenance_state is null or btrim(source_provenance_state) = '';

alter table business_invoicing.invoice
  drop constraint if exists invoice_source_provenance_state_check,
  add constraint invoice_source_provenance_state_check
    check (source_provenance_state in ('UnknownLegacyOrigin','ConfirmedSource','ConfirmedDirect')),
  drop constraint if exists invoice_source_provenance_consistency_check,
  add constraint invoice_source_provenance_consistency_check
    check (source_provenance_state <> 'ConfirmedDirect' or (source_module = 'direct' and source_provenance_evidence = 'DirectApi'));

create table if not exists business_invoicing.source_change_marker (
  tenant_id uuid not null,
  legal_entity_id uuid not null,
  source_code text not null,
  revision bigint not null default 1,
  changed_at timestamptz not null default now(),
  primary key (tenant_id, legal_entity_id, source_code),
  check (revision > 0)
);
alter table business_invoicing.source_change_marker enable row level security;
alter table business_invoicing.source_change_marker force row level security;
drop policy if exists tenant_isolation on business_invoicing.source_change_marker;
create policy tenant_isolation on business_invoicing.source_change_marker
  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
grant select,insert,update on business_invoicing.source_change_marker to erp_app;

create or replace function business_invoicing.bump_finalized_receivable_marker()
returns trigger language plpgsql as $$
declare
  candidate business_invoicing.invoice%rowtype;
begin
  candidate := case when tg_op = 'DELETE' then old else new end;
  if candidate.lifecycle_state = 'Finalized' and candidate.direction = 'Receivable' then
    insert into business_invoicing.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
    values(candidate.tenant_id, candidate.legal_entity_id, 'finalized-receivable', 1, now())
    on conflict (tenant_id, legal_entity_id, source_code) do update
      set revision = business_invoicing.source_change_marker.revision + 1, changed_at = excluded.changed_at;
  end if;
  return candidate;
end;
$$;

drop trigger if exists trg_invoicing_finalized_receivable_marker on business_invoicing.invoice;
create trigger trg_invoicing_finalized_receivable_marker
after insert or update or delete on business_invoicing.invoice
for each row execute function business_invoicing.bump_finalized_receivable_marker();

create or replace function business_invoicing.bump_relationship_marker()
returns trigger language plpgsql as $$
declare
  invoice_id uuid := case when tg_op = 'DELETE' then old.invoice_id else new.invoice_id end;
begin
  insert into business_invoicing.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
  select i.tenant_id, i.legal_entity_id, 'finalized-receivable', 1, now()
    from business_invoicing.invoice i
   where i.tenant_id = (case when tg_op = 'DELETE' then old.tenant_id else new.tenant_id end)
     and i.legal_entity_id = (case when tg_op = 'DELETE' then old.legal_entity_id else new.legal_entity_id end)
     and i.id = invoice_id and i.lifecycle_state = 'Finalized' and i.direction = 'Receivable'
  on conflict (tenant_id, legal_entity_id, source_code) do update
    set revision = business_invoicing.source_change_marker.revision + 1, changed_at = excluded.changed_at;
  return case when tg_op = 'DELETE' then old else new end;
end;
$$;

drop trigger if exists trg_invoicing_relationship_marker on business_invoicing.invoice_relationship;
create trigger trg_invoicing_relationship_marker
after insert or update or delete on business_invoicing.invoice_relationship
for each row execute function business_invoicing.bump_relationship_marker();
