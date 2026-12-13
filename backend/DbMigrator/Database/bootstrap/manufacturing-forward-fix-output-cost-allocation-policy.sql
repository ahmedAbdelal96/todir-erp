-- Versioned Manufacturing-owned allocation policy and immutable output attribution.
create table if not exists business_manufacturing.output_cost_allocation_policy (
  tenant_id uuid not null,
  id uuid not null,
  legal_entity_id uuid not null,
  plant_id uuid not null,
  version integer not null,
  effective_from date not null,
  currency_code char(3) not null,
  state text not null default 'Draft',
  residual_treatment text not null,
  loss_treatment text not null,
  created_by uuid not null,
  approved_by uuid,
  approved_at timestamptz,
  created_at timestamptz not null default now(),
  primary key (tenant_id,id),
  unique (tenant_id,legal_entity_id,plant_id,version),
  unique (tenant_id,legal_entity_id,plant_id,effective_from,version),
  foreign key (tenant_id,legal_entity_id) references platform.legal_entity(tenant_id,id),
  foreign key (tenant_id,plant_id) references business_manufacturing.plant(tenant_id,id),
  check (version > 0),
  check (state in ('Draft','Approved','Cancelled')),
  check (residual_treatment in ('AssignToOutput','RetainInWip')),
  check (loss_treatment in ('AbsorbIntoGoodOutputs','RetainInWip')),
  check (currency_code = upper(currency_code)),
  check ((state = 'Approved') = (approved_by is not null and approved_at is not null))
);

create table if not exists business_manufacturing.output_cost_allocation_policy_line (
  tenant_id uuid not null,
  id uuid not null,
  policy_id uuid not null,
  sequence_no integer not null,
  output_type text not null,
  product_variant_id uuid,
  planned_base_quantity numeric(28,10) not null,
  allocation_basis text not null,
  allocation_value numeric(28,10) not null,
  primary key (tenant_id,id),
  unique (tenant_id,policy_id,sequence_no),
  unique (tenant_id,policy_id,output_type,product_variant_id),
  foreign key (tenant_id,policy_id) references business_manufacturing.output_cost_allocation_policy(tenant_id,id),
  check (sequence_no > 0 and planned_base_quantity > 0 and allocation_value >= 0),
  check (output_type in ('Good','CoProduct','ByProduct','Loss')),
  check (allocation_basis in ('FixedValue','Percentage','Residual')),
  check ((allocation_basis = 'Residual' and allocation_value = 0) or (allocation_basis <> 'Residual' and allocation_value > 0)),
  check ((output_type = 'Loss' and product_variant_id is null) or (output_type <> 'Loss' and product_variant_id is not null)),
  check (allocation_basis <> 'Percentage' or allocation_value <= 100)
);

create unique index if not exists output_cost_policy_approved_effective_uq
  on business_manufacturing.output_cost_allocation_policy(tenant_id,legal_entity_id,plant_id,effective_from)
  where state = 'Approved';
create unique index if not exists output_cost_policy_line_identity_uq
  on business_manufacturing.output_cost_allocation_policy_line(tenant_id,policy_id,output_type,coalesce(product_variant_id,'00000000-0000-0000-0000-000000000000'::uuid));
create index if not exists output_cost_policy_effective_idx
  on business_manufacturing.output_cost_allocation_policy(tenant_id,legal_entity_id,plant_id,effective_from desc,version desc)
  where state = 'Approved';

alter table business_manufacturing.production_output
  add column if not exists allocation_policy_id uuid,
  add column if not exists allocation_policy_version integer,
  add column if not exists allocation_policy_line_id uuid,
  add column if not exists effective_date date;
alter table business_manufacturing.production_cost_allocation
  add column if not exists policy_id uuid,
  add column if not exists policy_version integer,
  add column if not exists policy_line_id uuid;

do $$ begin
  if not exists (select 1 from pg_constraint where conname='production_output_allocation_policy_fk') then
    alter table business_manufacturing.production_output add constraint production_output_allocation_policy_fk
      foreign key (tenant_id,allocation_policy_id) references business_manufacturing.output_cost_allocation_policy(tenant_id,id);
  end if;
  if not exists (select 1 from pg_constraint where conname='production_output_allocation_policy_line_fk') then
    alter table business_manufacturing.production_output add constraint production_output_allocation_policy_line_fk
      foreign key (tenant_id,allocation_policy_line_id) references business_manufacturing.output_cost_allocation_policy_line(tenant_id,id);
  end if;
  if not exists (select 1 from pg_constraint where conname='production_cost_allocation_policy_fk') then
    alter table business_manufacturing.production_cost_allocation add constraint production_cost_allocation_policy_fk
      foreign key (tenant_id,policy_id) references business_manufacturing.output_cost_allocation_policy(tenant_id,id);
  end if;
  if not exists (select 1 from pg_constraint where conname='production_cost_allocation_policy_line_fk') then
    alter table business_manufacturing.production_cost_allocation add constraint production_cost_allocation_policy_line_fk
      foreign key (tenant_id,policy_line_id) references business_manufacturing.output_cost_allocation_policy_line(tenant_id,id);
  end if;
end $$;

update business_manufacturing.production_output output
set effective_date = (output.reported_at at time zone plant.time_zone)::date
from business_manufacturing.production_order production_order
join business_manufacturing.plant plant
  on plant.tenant_id=production_order.tenant_id and plant.id=production_order.plant_id
where production_order.tenant_id=output.tenant_id and production_order.id=output.production_order_id
  and output.effective_date is null;
alter table business_manufacturing.production_output alter column effective_date set not null;

create unique index if not exists production_cost_allocation_policy_output_uq
  on business_manufacturing.production_cost_allocation(tenant_id,output_id)
  where policy_line_id is not null;
create index if not exists production_cost_allocation_policy_line_idx
  on business_manufacturing.production_cost_allocation(tenant_id,policy_id,policy_version,policy_line_id);

do $$ declare table_name text; begin
  foreach table_name in array array['output_cost_allocation_policy','output_cost_allocation_policy_line'] loop
    execute format('alter table business_manufacturing.%I enable row level security', table_name);
    execute format('alter table business_manufacturing.%I force row level security', table_name);
    execute format('drop policy if exists tenant_isolation on business_manufacturing.%I', table_name);
    execute format('create policy tenant_isolation on business_manufacturing.%I using (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid) with check (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
    execute format('revoke all on table business_manufacturing.%I from public', table_name);
    execute format('grant select,insert,update,delete on business_manufacturing.%I to erp_app', table_name);
  end loop;
end $$;

create or replace function business_manufacturing.guard_output_cost_policy_header() returns trigger
language plpgsql as $$
begin
  if tg_op = 'DELETE' then
    if old.state = 'Approved' then raise exception 'approved output allocation policy is immutable'; end if;
    return old;
  end if;
  if old.state = 'Approved' then raise exception 'approved output allocation policy is immutable'; end if;
  if old.state = 'Draft' and new.state = 'Approved'
    and (new.tenant_id,new.id,new.legal_entity_id,new.plant_id,new.version,new.effective_from,new.currency_code,new.residual_treatment,new.loss_treatment,new.created_by)
      is distinct from
        (old.tenant_id,old.id,old.legal_entity_id,old.plant_id,old.version,old.effective_from,old.currency_code,old.residual_treatment,old.loss_treatment,old.created_by)
  then raise exception 'policy approval cannot change policy content'; end if;
  if old.state = 'Draft' and new.state = 'Approved' and new.approved_by = old.created_by
  then raise exception 'output allocation policy creator cannot approve the policy'; end if;
  return new;
end $$;
drop trigger if exists output_cost_policy_header_immutable on business_manufacturing.output_cost_allocation_policy;
create trigger output_cost_policy_header_immutable before update or delete
  on business_manufacturing.output_cost_allocation_policy for each row execute function business_manufacturing.guard_output_cost_policy_header();

create or replace function business_manufacturing.guard_output_cost_policy_line() returns trigger
language plpgsql as $$
declare policy_state text;
begin
  if tg_op in ('UPDATE','DELETE') then
    select state into policy_state from business_manufacturing.output_cost_allocation_policy
      where tenant_id=old.tenant_id and id=old.policy_id;
    if policy_state is distinct from 'Draft' then raise exception 'approved output allocation policy lines are immutable'; end if;
  end if;
  if tg_op in ('INSERT','UPDATE') then
    select state into policy_state from business_manufacturing.output_cost_allocation_policy
      where tenant_id=new.tenant_id and id=new.policy_id;
    if policy_state is distinct from 'Draft' then raise exception 'approved output allocation policy lines are immutable'; end if;
    return new;
  end if;
  return old;
end $$;
drop trigger if exists output_cost_policy_line_immutable on business_manufacturing.output_cost_allocation_policy_line;
create trigger output_cost_policy_line_immutable before insert or update or delete
  on business_manufacturing.output_cost_allocation_policy_line for each row execute function business_manufacturing.guard_output_cost_policy_line();

grant select,insert,update,delete on table business_manufacturing.production_output to erp_app;
grant select,insert,update,delete on table business_manufacturing.production_cost_allocation to erp_app;
