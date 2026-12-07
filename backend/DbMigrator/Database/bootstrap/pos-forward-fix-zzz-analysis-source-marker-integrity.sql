-- Complete the POS source marker contract without rewriting the applied marker migration.
-- The marker advances once for each mutation that can change the eligible population.

create or replace function business_pos.bump_completed_sales_marker_for_sale(
  p_tenant_id uuid,
  p_sale_id uuid,
  p_session_id uuid
) returns void language plpgsql as $$
declare
  legal_entity uuid;
begin
  if p_sale_id is null or not exists (
    select 1
      from business_pos.pos_sale s
     where s.tenant_id = p_tenant_id
       and s.id = p_sale_id
       and s.commercial_state = 'Completed'
       and s.accounting_state = 'Completed'
  ) then
    return;
  end if;

  select r.legal_entity_id into legal_entity
    from business_pos.pos_session ps
    join business_pos.pos_register r on r.tenant_id = ps.tenant_id and r.id = ps.register_id
   where ps.tenant_id = p_tenant_id and ps.id = p_session_id;
  if legal_entity is null then return; end if;

  insert into business_pos.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
  values (p_tenant_id, legal_entity, 'completed-sales', 1, now())
  on conflict (tenant_id, legal_entity_id, source_code) do update
    set revision = business_pos.source_change_marker.revision + 1, changed_at = excluded.changed_at;
end;
$$;

create or replace function business_pos.bump_completed_sales_marker_for_return(
  p_tenant_id uuid,
  p_return_id uuid,
  p_original_sale_id uuid,
  p_session_id uuid,
  p_state text
) returns void language plpgsql as $$
begin
  if p_state = 'Completed' then
    perform business_pos.bump_completed_sales_marker_for_sale(p_tenant_id, p_original_sale_id, p_session_id);
  end if;
end;
$$;

create or replace function business_pos.bump_completed_sales_marker()
returns trigger language plpgsql as $$
begin
  if tg_table_name = 'pos_return' then
    if tg_op <> 'INSERT' then
      perform business_pos.bump_completed_sales_marker_for_return(old.tenant_id, old.id, old.original_sale_id, old.session_id, old.state);
    end if;
    if tg_op <> 'DELETE' and (tg_op = 'INSERT' or old.state is distinct from new.state
        or old.original_sale_id is distinct from new.original_sale_id or old.session_id is distinct from new.session_id) then
      perform business_pos.bump_completed_sales_marker_for_return(new.tenant_id, new.id, new.original_sale_id, new.session_id, new.state);
    end if;
  else
    if tg_op = 'DELETE' then
      perform business_pos.bump_completed_sales_marker_for_sale(old.tenant_id, old.id, old.session_id);
    elsif tg_op = 'INSERT' then
      perform business_pos.bump_completed_sales_marker_for_sale(new.tenant_id, new.id, new.session_id);
    else
      if old.commercial_state = 'Completed' and old.accounting_state = 'Completed'
         and (old.commercial_state is distinct from new.commercial_state or old.accounting_state is distinct from new.accounting_state
              or old.session_id is distinct from new.session_id) then
        perform business_pos.bump_completed_sales_marker_for_sale(old.tenant_id, old.id, old.session_id);
      end if;
      if new.commercial_state = 'Completed' and new.accounting_state = 'Completed' then
        perform business_pos.bump_completed_sales_marker_for_sale(new.tenant_id, new.id, new.session_id);
      end if;
    end if;
  end if;
  return case when tg_op = 'DELETE' then old else new end;
end;
$$;

create or replace function business_pos.bump_completed_sales_marker_for_sale_line()
returns trigger language plpgsql as $$
declare
  old_eligible boolean := false;
  new_eligible boolean := false;
begin
  if tg_op <> 'INSERT' then
    select s.commercial_state = 'Completed' and s.accounting_state = 'Completed' into old_eligible
      from business_pos.pos_sale s where s.tenant_id = old.tenant_id and s.id = old.sale_id;
    if old_eligible then
      perform business_pos.bump_completed_sales_marker_for_sale(old.tenant_id, old.sale_id,
        (select session_id from business_pos.pos_sale where tenant_id = old.tenant_id and id = old.sale_id));
    end if;
  end if;
  if tg_op <> 'DELETE' then
    select s.commercial_state = 'Completed' and s.accounting_state = 'Completed' into new_eligible
      from business_pos.pos_sale s where s.tenant_id = new.tenant_id and s.id = new.sale_id;
    if new_eligible and (tg_op = 'INSERT' or not old_eligible or old.sale_id is distinct from new.sale_id) then
      perform business_pos.bump_completed_sales_marker_for_sale(new.tenant_id, new.sale_id,
        (select session_id from business_pos.pos_sale where tenant_id = new.tenant_id and id = new.sale_id));
    end if;
  end if;
  return case when tg_op = 'DELETE' then old else new end;
end;
$$;

create or replace function business_pos.bump_completed_sales_marker_for_return_line()
returns trigger language plpgsql as $$
declare
  old_return record;
  new_return record;
begin
  if tg_op <> 'INSERT' then
    select r.tenant_id, r.id, r.original_sale_id, r.session_id, r.state into old_return
      from business_pos.pos_return r where r.tenant_id = old.tenant_id and r.id = old.return_id;
    if old_return.state = 'Completed' then
      perform business_pos.bump_completed_sales_marker_for_return(old_return.tenant_id, old_return.id,
        old_return.original_sale_id, old_return.session_id, old_return.state);
    end if;
  end if;
  if tg_op <> 'DELETE' then
    select r.tenant_id, r.id, r.original_sale_id, r.session_id, r.state into new_return
      from business_pos.pos_return r where r.tenant_id = new.tenant_id and r.id = new.return_id;
    if new_return.state = 'Completed' and (tg_op = 'INSERT' or old.return_id is distinct from new.return_id) then
      perform business_pos.bump_completed_sales_marker_for_return(new_return.tenant_id, new_return.id,
        new_return.original_sale_id, new_return.session_id, new_return.state);
    end if;
  end if;
  return case when tg_op = 'DELETE' then old else new end;
end;
$$;

drop trigger if exists trg_pos_completed_sale_lines_marker on business_pos.pos_sale_line;
create trigger trg_pos_completed_sale_lines_marker
after insert or update or delete on business_pos.pos_sale_line
for each row execute function business_pos.bump_completed_sales_marker_for_sale_line();

drop trigger if exists trg_pos_completed_return_lines_marker on business_pos.pos_return_line;
create trigger trg_pos_completed_return_lines_marker
after insert or update or delete on business_pos.pos_return_line
for each row execute function business_pos.bump_completed_sales_marker_for_return_line();

-- Existing eligible rows predate the first marker migration. Establish a conservative
-- revision baseline without pretending that historical intermediate mutations are known.
insert into business_pos.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
select distinct s.tenant_id, r.legal_entity_id, 'completed-sales', 1, now()
  from business_pos.pos_sale s
  join business_pos.pos_session ps on ps.tenant_id = s.tenant_id and ps.id = s.session_id
  join business_pos.pos_register r on r.tenant_id = ps.tenant_id and r.id = ps.register_id
 where s.commercial_state = 'Completed' and s.accounting_state = 'Completed'
on conflict (tenant_id, legal_entity_id, source_code) do nothing;

insert into business_pos.source_change_marker(tenant_id, legal_entity_id, source_code, revision, changed_at)
select distinct s.tenant_id, r.legal_entity_id, 'completed-sales', 1, now()
  from business_pos.pos_return pr
  join business_pos.pos_sale s on s.tenant_id = pr.tenant_id and s.id = pr.original_sale_id
  join business_pos.pos_session ps on ps.tenant_id = s.tenant_id and ps.id = s.session_id
  join business_pos.pos_register r on r.tenant_id = ps.tenant_id and r.id = ps.register_id
 where pr.state = 'Completed' and s.commercial_state = 'Completed' and s.accounting_state = 'Completed'
on conflict (tenant_id, legal_entity_id, source_code) do nothing;
