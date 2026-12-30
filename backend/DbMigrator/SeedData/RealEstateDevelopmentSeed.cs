namespace DbMigrator.SeedData;

public static class RealEstateDevelopmentSeed
{
    // Keep the original authority fixture independent from historical collection review.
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
        await SeedCollectionReviewAsync(context,project,seller,ct);
        await SeedCommissionAndCostAsync(context, development, seller, ct);
    }

    private static async Task SeedCollectionReviewAsync(SeedContext context, Guid project, Guid seller, CancellationToken ct)
    {
        var tenant = context.Tenant.Id;
        Guid Id(string kind) => SeedIds.Child(tenant,"collection-review-" + kind,1);
        var entity = context.EntityId;
        var actor = context.AdministratorId;
        var dev = Id("development");
        var unit = Id("unit");
        var right = Id("right");
        var atom = Id("atom");
        var contract = Id("contract");
        var buyer = SeedIds.Party(tenant,1);
        var claim = Id("claim");
        // The imported agreement blocks resale. It supplies no statutory approval, invoice or cash.
        var created = await context.ExecuteAsync("""
            insert into business_real_estate.development(tenant_id,id,legal_entity_id,development_code,display_name,
                legal_seller_party_id,jurisdiction_code,authority_state,state,created_by,updated_by)
            values($1,$2,$3,'DEV-ATLAS-02','حدائق النيل',$4,'EG','EvidenceRecorded','Restricted',$5,$5)
            on conflict(tenant_id,id) do nothing
            """,ct,tenant,dev,entity,seller,actor);
        if (created == 0) return;
        await context.ExecuteAsync("""
            insert into business_real_estate.development_project_scope(tenant_id,legal_entity_id,development_id,project_id,scope_role,created_by)
            values($1,$2,$3,$4,'Both',$5)
            """,ct,tenant,entity,dev,project,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_unit(tenant_id,id,legal_entity_id,development_id,unit_code,unit_type,purpose,
                planned_area,area_unit_code,measurement_basis,release_state,operational_state,created_by,updated_by)
            values($1,$2,$3,$4,'NILE-302','Apartment','Residential',130,'M2','Planned','Unreleased','Active',$5,$5)
            """,ct,tenant,unit,entity,dev,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_unit_revision(tenant_id,id,legal_entity_id,development_id,unit_id,revision,
                specification_reference,attributes,planned_area,measurement_basis,reason,created_by)
            values($1,$2,$3,$4,$5,1,'NILE-302','{}',130,'Planned','Imported agreement',$6)
            """,ct,tenant,Id("unit-revision"),entity,dev,unit,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_right(tenant_id,id,legal_entity_id,development_id,unit_id,right_code,right_kind)
            values($1,$2,$3,$4,$5,'NILE-302','Unit')
            """,ct,tenant,right,entity,dev,unit);
        await context.ExecuteAsync("""
            insert into business_real_estate.right_conflict_atom(tenant_id,id,legal_entity_id,development_id,unit_id,atom_code)
            values($1,$2,$3,$4,$5,'NILE-302')
            """,ct,tenant,atom,entity,dev,unit);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_right_atom(tenant_id,legal_entity_id,development_id,property_right_id,atom_id)
            values($1,$2,$3,$4,$5)
            """,ct,tenant,entity,dev,right,atom);
        await context.ExecuteAsync("""
            insert into business_real_estate.sale_contract(tenant_id,id,legal_entity_id,development_id,contract_number,legal_seller_party_id,
                property_right_id,state,legal_effect_state,finance_effect_state,signed_on,evidence_reference,created_by)
            values($1,$2,$3,$4,'NILE-2026-302',$5,$6,'Recorded','PendingReview','NotRequested','2026-12-29','IMPORT-302',$7)
            """,ct,tenant,contract,entity,dev,seller,right,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.sale_contract_revision(tenant_id,id,legal_entity_id,contract_id,revision,currency_code,
                total_consideration,commercial_snapshot,schedule_snapshot,reason,created_by)
            values($1,$2,$3,$4,1,'EGP',1200000,'{"evidenceReference":"IMPORT-302"}',
                '[{"Sequence":1,"Amount":240000,"CurrencyCode":"EGP","DueDateBasis":"ContractDate","ComponentCode":"DOWNPAYMENT"},
                  {"Sequence":2,"Amount":80000,"CurrencyCode":"EGP","DueDateBasis":"FixedDate","DueDate":"2027-01-31","ComponentCode":"INSTALLMENT"},
                  {"Sequence":3,"Amount":880000,"CurrencyCode":"EGP","DueDateBasis":"EventTriggered","TriggerReference":"CERT-302","ComponentCode":"INSTALLMENT"}]',
                'Imported schedule pending reconciliation',$5)
            """,ct,tenant,Id("revision"),entity,contract,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.contract_party_role(tenant_id,id,legal_entity_id,contract_id,party_id,role_code,ownership_share,
                liability_basis,party_name_snapshot,created_by) values($1,$2,$3,$4,$5,'Buyer',100,'Individual','أحمد محمود عبدالسلام',$6)
            """,ct,tenant,Id("buyer"),entity,contract,buyer,actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.property_claim(tenant_id,id,legal_entity_id,development_id,claim_kind,claim_state,
                customer_party_id,disputed,source_reference,created_by) values($1,$2,$3,$4,'DisputedBlock','Disputed',$5,true,$6,$7)
            """,ct,tenant,claim,entity,dev,buyer,contract.ToString("D"),actor);
        await context.ExecuteAsync("""
            insert into business_real_estate.claim_atom(tenant_id,legal_entity_id,development_id,claim_id,atom_id) values($1,$2,$3,$4,$5)
            """,ct,tenant,entity,dev,claim,atom);
        await context.ExecuteAsync("""
            insert into business_real_estate.active_right_slot(tenant_id,legal_entity_id,development_id,claim_id,atom_id) values($1,$2,$3,$4,$5)
            """,ct,tenant,entity,dev,claim,atom);
    }

    private static async Task SeedCommissionAndCostAsync(SeedContext context, Guid development, Guid brokerParty, CancellationToken ct)
    {
        var tenant = context.Tenant.Id;
        var entity = context.EntityId;
        var actor = context.AdministratorId;
        var agreementId = SeedIds.Child(tenant, "real-estate-commission-agreement", 1);
        var versionId = SeedIds.Child(tenant, "real-estate-commission-agreement-version", 1);
        var poolId = SeedIds.Child(tenant, "real-estate-cost-pool", 1);
        var nileDev = SeedIds.Child(tenant, "collection-review-development", 1);
        var nileContract = SeedIds.Child(tenant, "collection-review-contract", 1);
        var assignedRightId = SeedIds.Child(tenant, "real-estate-assigned-right", 1);

        await context.ExecuteAsync("""
            insert into business_real_estate.commission_agreement(
                tenant_id, legal_entity_id, id, agreement_code, title, beneficiary_kind,
                party_id, development_id, currency_code, state, version, created_by)
            values($1,$2,$3,'BRK-ATLAS-01','اتفاقية وساطة عقارية قياسية','ExternalBroker',$4,$5,'EGP','Active',1,$6)
            on conflict(tenant_id, legal_entity_id, id) do nothing
            """, ct, tenant, entity, agreementId, brokerParty, development, actor);

        await context.ExecuteAsync("""
            insert into business_real_estate.commission_agreement_version(
                tenant_id, legal_entity_id, id, agreement_id, version_number, effective_from,
                rate_percent, excluded_components, earning_trigger, collection_threshold_percent,
                clawback_on_cancellation, policy_reference, created_by)
            values($1,$2,$3,$4,1,'2026-01-01',2.0000,ARRAY['MaintenanceDeposit'],'CollectionThreshold',20.0000,true,'POL-COMM-SEED-01',$5)
            on conflict(tenant_id, agreement_id, version_number) do nothing
            """, ct, tenant, entity, versionId, agreementId, actor);

        await context.ExecuteAsync("""
            insert into business_real_estate.development_cost_pool(
                tenant_id, legal_entity_id, id, development_id, pool_code, display_name,
                scope_kind, allocation_method, currency_code, policy_reference, state, version, created_by)
            values($1,$2,$3,$4,'POOL-ATLAS-INFRA','مجمع تكاليف البنية التحتية','Development','MeasuredArea','EGP','POL-COST-SEED-01','Active',1,$5)
            on conflict(tenant_id, legal_entity_id, id) do nothing
            """, ct, tenant, entity, poolId, development, actor);

        await context.ExecuteAsync("""
            insert into business_real_estate.assigned_collection_right(
                tenant_id, legal_entity_id, id, development_id, contract_id, beneficiary_party_id,
                assigned_amount, currency_code, effective_from, authority_reference, evidence_reference,
                state, version, created_by)
            values($1,$2,$3,$4,$5,$6,100000,'EGP','2026-12-29','AUTH-RIGHT-SEED-01','EVID-RIGHT-SEED-01','Active',1,$7)
            on conflict(tenant_id, legal_entity_id, id) do nothing
            """, ct, tenant, entity, assignedRightId, nileDev, nileContract, brokerParty, actor);
    }

    private static Task<int> SeedLocation(SeedContext context, Guid id, Guid development, Guid? parent, string kind, string code, string name, CancellationToken ct) =>
        context.ExecuteAsync("insert into business_real_estate.property_location(tenant_id,id,legal_entity_id,development_id,parent_location_id,location_kind,location_code,display_name,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9) on conflict(tenant_id,id) do nothing", ct,
            context.Tenant.Id, id, context.EntityId, development, parent, kind, code, name, context.AdministratorId);
}
