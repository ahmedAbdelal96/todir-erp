create or replace function platform.set_control_plane_operator_permissions(
    p_actor_identity_id uuid,
    p_target_identity_id uuid,
    p_expected_version bigint,
    p_permission_codes text[],
    p_status text,
    p_reason text
) returns bigint
language plpgsql
security definer
set search_path = platform, pg_catalog
as $$
declare
    current_operator platform.control_plane_operator%rowtype;
    next_version bigint;
    current_permissions jsonb;
    normalized_permissions text[];
    allowed_permissions text[] := array[
        'control_plane.dashboard.read','control_plane.inquiry.read','control_plane.inquiry.manage',
        'control_plane.customer.read','control_plane.customer.create','control_plane.customer.manage','control_plane.customer.assign',
        'control_plane.plan.read','control_plane.plan.manage','control_plane.plan.publish',
        'control_plane.trial.manage','control_plane.subscription.read','control_plane.subscription.manage',
        'control_plane.collection.read','control_plane.collection.manage','control_plane.collection.correct','control_plane.access.restrict','control_plane.access.restore',
        'control_plane.provisioning.create','control_plane.provisioning.read','control_plane.provisioning.retry',
        'control_plane.support.read','control_plane.operator.manage','control_plane.operations.read'];
begin
    if p_actor_identity_id is null or p_target_identity_id is null or p_actor_identity_id = p_target_identity_id
       or p_expected_version < 0 or p_status not in ('Active', 'Suspended', 'Revoked')
       or p_reason is null or length(trim(p_reason)) not between 1 and 500 then
        raise exception using errcode = '22023', message = 'control_plane.operator_request_invalid';
    end if;
    select tenant_id into current_operator.tenant_id
      from platform.control_plane_operator where identity_id = p_actor_identity_id and status = 'Active';
    if current_operator.tenant_id is null then
        raise exception using errcode = '42501', message = 'control_plane.operator_manage_forbidden';
    end if;
    perform set_config('app.tenant_id', current_operator.tenant_id::text, true);
    -- The tenant row is the shared serialization point for permission and identity availability changes.
    perform 1 from platform.tenant where id = current_operator.tenant_id for update;
    if not exists (
        select 1 from platform.control_plane_operator o
        join platform.control_plane_operator_permission p using (identity_id)
        join platform.identity i on i.id = o.identity_id and i.tenant_id = o.tenant_id
        join platform.membership m on m.identity_id = i.id and m.tenant_id = i.tenant_id
        where o.identity_id = p_actor_identity_id and o.status = 'Active'
          and i.status = 'Active' and m.status = 'Active'
          and p.permission_code = 'control_plane.operator.manage'
    ) then
        raise exception using errcode = '42501', message = 'control_plane.operator_manage_forbidden';
    end if;
    select array_agg(distinct lower(trim(code)) order by lower(trim(code))) into normalized_permissions
      from unnest(coalesce(p_permission_codes, array[]::text[])) as permission(code)
     where length(trim(code)) between 3 and 120;
    if cardinality(coalesce(normalized_permissions, array[]::text[])) <> cardinality(coalesce(p_permission_codes, array[]::text[]))
       or exists(select 1 from unnest(coalesce(normalized_permissions, array[]::text[])) as requested(code) where not (code = any(allowed_permissions))) then
        raise exception using errcode = '22023', message = 'control_plane.operator_permissions_invalid';
    end if;
    select * into current_operator from platform.control_plane_operator
      where identity_id = p_target_identity_id for update;
    if not found then
        if p_expected_version <> 0 then
            raise exception using errcode = 'P0002', message = 'control_plane.operator_not_found';
        end if;
        select tenant_id into current_operator.tenant_id from platform.identity
          where id = p_target_identity_id and status = 'Active';
        if current_operator.tenant_id is null then
            raise exception using errcode = 'P0002', message = 'control_plane.operator_identity_not_found';
        end if;
        if current_operator.tenant_id <> (current_setting('app.tenant_id'))::uuid then
            raise exception using errcode = '42501', message = 'control_plane.operator_tenant_mismatch';
        end if;
        insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason)
          values(p_target_identity_id,current_operator.tenant_id,p_status,1,p_actor_identity_id,trim(p_reason));
        next_version := 1;
    else
        if current_operator.permission_version <> p_expected_version then
            raise exception using errcode = '40001', message = 'control_plane.operator_version_conflict';
        end if;
        if current_operator.tenant_id <> (current_setting('app.tenant_id'))::uuid then
            raise exception using errcode = '42501', message = 'control_plane.operator_tenant_mismatch';
        end if;
        if current_operator.status = 'Active'
           and exists (
               select 1 from platform.control_plane_operator_permission
                where identity_id = p_target_identity_id
                  and permission_code = 'control_plane.operator.manage'
           )
           and (p_status <> 'Active' or not ('control_plane.operator.manage' = any(coalesce(normalized_permissions, array[]::text[]))))
           and not exists (
               select 1 from platform.control_plane_operator o
               join platform.control_plane_operator_permission p using (identity_id)
               join platform.identity i on i.id = o.identity_id and i.tenant_id = o.tenant_id
               join platform.membership m on m.identity_id = i.id and m.tenant_id = i.tenant_id
               where o.tenant_id = current_operator.tenant_id
                 and o.identity_id <> p_target_identity_id
                 and o.status = 'Active'
                 and i.status = 'Active'
                 and m.status = 'Active'
                 and p.permission_code = 'control_plane.operator.manage'
           ) then
            raise exception using errcode = '40001', message = 'control_plane.last_operator_admin_protected';
        end if;
        select coalesce(jsonb_agg(permission_code order by permission_code), '[]'::jsonb) into current_permissions
          from platform.control_plane_operator_permission where identity_id = p_target_identity_id;
        update platform.control_plane_operator
           set status = p_status, permission_version = permission_version + 1,
               changed_at = now(), changed_by = p_actor_identity_id, reason = trim(p_reason)
         where identity_id = p_target_identity_id returning permission_version into next_version;
    end if;
    delete from platform.control_plane_operator_permission where identity_id = p_target_identity_id;
    insert into platform.control_plane_operator_permission(identity_id, permission_code, granted_by)
    select p_target_identity_id, code, p_actor_identity_id from unnest(coalesce(normalized_permissions, array[]::text[])) as permission(code)
    on conflict do nothing;
    insert into platform.control_plane_operator_audit(id, actor_identity_id, target_identity_id, action, before_json, after_json, reason)
    values (gen_random_uuid(), p_actor_identity_id, p_target_identity_id,
        case when p_expected_version = 0 then 'Granted' when p_status = 'Revoked' then 'Revoked' when current_operator.status = 'Revoked' and p_status = 'Active' then 'Reactivated' else 'PermissionsChanged' end,
        case when p_expected_version = 0 then null else jsonb_build_object('status', current_operator.status, 'permissions', current_permissions, 'version', current_operator.permission_version) end,
        jsonb_build_object('status', p_status, 'permissions', coalesce(to_jsonb(normalized_permissions), '[]'::jsonb), 'version', next_version), trim(p_reason));
    update platform.identity set security_stamp = gen_random_uuid(), version = version + 1
      where tenant_id = current_operator.tenant_id and id = p_target_identity_id and status = 'Active';
    delete from platform.auth_challenge where identity_id = p_target_identity_id;
    return next_version;
end;
$$;

revoke all on function platform.set_control_plane_operator_permissions(uuid, uuid, bigint, text[], text, text) from public;
grant execute on function platform.set_control_plane_operator_permissions(uuid, uuid, bigint, text[], text, text) to erp_app;
