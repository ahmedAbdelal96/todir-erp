namespace DbMigrator.SeedData;

public static class RealEstateDevelopmentSeed
{
    // The seed demonstrates setup and identity without asserting statutory seller authority or a sale.
    public static async Task SeedAsync(SeedContext context, CancellationToken ct)
    {
        if (context.Tenant.Id != SeedIds.AtlasTenant) return;
        await context.ExecuteAsync("select set_config('app.legal_entity_id',$1,true)", ct, context.EntityId.ToString("D"));
        var development = SeedIds.Child(context.Tenant.Id, "real-estate-development", 1);
        var project = SeedIds.Child(context.Tenant.Id, "project-customer", 1);
        var seller = SeedIds.Party(context.Tenant.Id, 2);
        var parcel = SeedIds.Child(context.Tenant.Id, "real-estate-location-parcel", 1);
        var phase = SeedIds.Child(context.Tenant.Id, "real-estate-location-phase", 1);
        var building = SeedIds.Child(context.Tenant.Id, "real-estate-location-building", 1);
        var floor = SeedIds.Child(context.Tenant.Id, "real-estate-location-floor", 1);
        var unit = SeedIds.Child(context.Tenant.Id, "real-estate-unit", 1);
        var right = SeedIds.Child(context.Tenant.Id, "real-estate-right", 1);
        var atom = SeedIds.Child(context.Tenant.Id, "real-estate-atom", 1);
        await context.ExecuteAsync("""
            insert into business_real_estate.development(tenant_id,id,legal_entity_id,development_code,display_name,legal_seller_party_id,jurisdiction_code,authority_state,state,created_by,updated_by)
            values($1,$2,$3,'DEV-ATLAS-01','مشروع تطوير تجريبي - الصلاحية قيد التحقق',$4,'EG','Unverified','Draft',$5,$5)
            on conflict(tenant_id,id) do nothing
            """, ct, context.Tenant.Id, development, context.EntityId, seller, context.AdministratorId);
        await context.ExecuteAsync("insert into business_real_estate.development_project_scope(tenant_id,legal_entity_id,development_id,project_id,scope_role,created_by) values($1,$2,$3,$4,'Both',$5) on conflict(tenant_id,development_id,project_id) do nothing", ct, context.Tenant.Id, context.EntityId, development, project, context.AdministratorId);
        await SeedLocation(context, parcel, development, null, "Parcel", "P-01", "القطعة الأولى", ct);
        await SeedLocation(context, phase, development, parcel, "Phase", "PH-01", "المرحلة الأولى", ct);
        await SeedLocation(context, building, development, phase, "Building", "B-01", "المبنى الأول", ct);
        await SeedLocation(context, floor, development, building, "Floor", "F-01", "الدور الأول", ct);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_unit(tenant_id,id,legal_entity_id,development_id,location_id,unit_code,unit_type,purpose,planned_area,area_unit_code,measurement_basis,release_state,operational_state,created_by,updated_by)
            values($1,$2,$3,$4,$5,'APT-001','Apartment','Residential',120,'M2','Planned','Unreleased','Active',$6,$6)
            on conflict(tenant_id,id) do nothing
            """, ct, context.Tenant.Id, unit, context.EntityId, development, floor, context.AdministratorId);
        await context.ExecuteAsync("insert into business_real_estate.property_unit_revision(tenant_id,id,legal_entity_id,development_id,unit_id,revision,specification_reference,attributes,planned_area,measurement_basis,reason,created_by) values($1,$2,$3,$4,$5,1,'Development seed setup only','{}'::jsonb,120,'Planned','Initial deterministic development seed',$6) on conflict(tenant_id,unit_id,revision) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "real-estate-unit-revision", 1), context.EntityId, development, unit, context.AdministratorId);
        await context.ExecuteAsync("insert into business_real_estate.property_right(tenant_id,id,legal_entity_id,development_id,unit_id,right_code,right_kind,is_exclusive) values($1,$2,$3,$4,$5,'UNIT-SEED-001','Unit',true) on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, right, context.EntityId, development, unit);
        await context.ExecuteAsync("insert into business_real_estate.right_conflict_atom(tenant_id,id,legal_entity_id,development_id,unit_id,atom_code) values($1,$2,$3,$4,$5,'APT-001') on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, atom, context.EntityId, development, unit);
        await context.ExecuteAsync("insert into business_real_estate.property_right_atom(tenant_id,legal_entity_id,development_id,property_right_id,atom_id) values($1,$2,$3,$4,$5) on conflict(tenant_id,property_right_id,atom_id) do nothing", ct, context.Tenant.Id, context.EntityId, development, right, atom);
    }

    private static Task<int> SeedLocation(SeedContext context, Guid id, Guid development, Guid? parent, string kind, string code, string name, CancellationToken ct) =>
        context.ExecuteAsync("insert into business_real_estate.property_location(tenant_id,id,legal_entity_id,development_id,parent_location_id,location_kind,location_code,display_name,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9) on conflict(tenant_id,id) do nothing", ct,
            context.Tenant.Id, id, context.EntityId, development, parent, kind, code, name, context.AdministratorId);
}
