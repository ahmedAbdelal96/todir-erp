create table if not exists business_pos.source_change_marker (
  tenant_id uuid not null,
  legal_entity_id uuid not null,
  source_code text not null,
  revision bigint not null default 1,
  changed_at timestamptz not null default now(),
  primary key (tenant_id, legal_entity_id, source_code),
  check (revision > 0)
);
alter table business_pos.source_change_marker enable row level security;
alter table business_pos.source_change_marker force row level security;
drop policy if exists tenant_isolation on business_pos.source_change_marker;
create policy tenant_isolation on business_pos.source_change_marker
  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
grant select,insert,update on business_pos.source_change_marker to erp_app;

create or replace function business_pos.bump_completed_sales_marker()
returns trigger language plpgsql as $$
declare
  candidate business_pos.pos_sale%rowtype;
begin
  if tg_table_name = 'pos_return' then
    insert into business_pos.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
    select s.tenant_id, r.legal_entity_id, 'completed-sales', 1, now()
      from business_pos.pos_return pr
      join business_pos.pos_sale s on s.tenant_id = pr.tenant_id and s.id = pr.original_sale_id
      join business_pos.pos_session ps on ps.tenant_id = s.tenant_id and ps.id = s.session_id
      join business_pos.pos_register r on r.tenant_id = ps.tenant_id and r.id = ps.register_id
     where pr.tenant_id = (case when tg_op = 'DELETE' then old.tenant_id else new.tenant_id end)
       and pr.id = (case when tg_op = 'DELETE' then old.id else new.id end)
       and pr.state = 'Completed' and s.commercial_state = 'Completed' and s.accounting_state = 'Completed'
    on conflict (tenant_id, legal_entity_id, source_code) do update
      set revision = business_pos.source_change_marker.revision + 1, changed_at = excluded.changed_at;
  else
    candidate := case when tg_op = 'DELETE' then old else new end;
    if candidate.commercial_state = 'Completed' and candidate.accounting_state = 'Completed' then
      insert into business_pos.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
      select candidate.tenant_id, r.legal_entity_id, 'completed-sales', 1, now()
        from business_pos.pos_session ps
        join business_pos.pos_register r on r.tenant_id = ps.tenant_id and r.id = ps.register_id
       where ps.tenant_id = candidate.tenant_id and ps.id = candidate.session_id
      on conflict (tenant_id, legal_entity_id, source_code) do update
        set revision = business_pos.source_change_marker.revision + 1, changed_at = excluded.changed_at;
    end if;
  end if;
  return case when tg_op = 'DELETE' then old else new end;
end;
$$;

drop trigger if exists trg_pos_completed_sales_marker on business_pos.pos_sale;
create trigger trg_pos_completed_sales_marker after insert or update or delete on business_pos.pos_sale
for each row execute function business_pos.bump_completed_sales_marker();
drop trigger if exists trg_pos_completed_returns_marker on business_pos.pos_return;
create trigger trg_pos_completed_returns_marker after insert or update or delete on business_pos.pos_return
for each row execute function business_pos.bump_completed_sales_marker();
