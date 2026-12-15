using System.Text.Json;
using Modules.Construction;

namespace DbMigrator.SeedData;

public static class ConstructionSeed
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task SeedAsync(SeedContext c, CancellationToken ct)
    {
        if (c.Tenant.Id != SeedIds.AtlasTenant) return;
        Guid Id(string kind, int n) => SeedIds.Child(c.Tenant.Id, "construction-" + kind, n);
        var unit = SeedIds.Uom(c.Tenant.Id, "M3");
        var date = new DateOnly(2026, 9, 1);
        var names = new[] { "موقع الحي الأول", "موقع مبنى الخدمات", "موقع الإشراف", "موقع التوسعة", "موقع الشركة الثانية" };
        for (var i = 1; i <= names.Length; i++)
        {
            var entity = i == 5 ? SeedIds.TenantSecondaryEntity(c.Tenant.Id) : c.EntityId;
            await c.ExecuteAsync("select set_config('app.legal_entity_id',$1,true)", ct, entity.ToString("D"));
            await c.ExecuteAsync("""
                insert into business_construction.construction_site
                  (tenant_id,id,legal_entity_id,project_id,site_code,display_name,state,created_by,updated_by,version,created_at,updated_at)
                values($1,$2,$3,$4,$5,$6,'Active',$7,$7,1,$8,$8)
                on conflict(tenant_id,id) do nothing
                """, ct, c.Tenant.Id, Id("site", i), entity, SeedIds.Child(c.Tenant.Id, "construction-project", i),
                $"SITE-C{i:00}", names[i - 1], c.AdministratorId, c.AsOf);
        }
        await c.ExecuteAsync("select set_config('app.legal_entity_id',$1,true)", ct, c.EntityId.ToString("D"));

        async Task Document<T>(string kind, int n, string number, string name, int project, Guid? contract, string state, T details) where T : class
        {
            var entity = project == 5 ? SeedIds.TenantSecondaryEntity(c.Tenant.Id) : c.EntityId;
            await c.ExecuteAsync("select set_config('app.legal_entity_id',$1,true)", ct, entity.ToString("D"));
            var id = Id(kind, n);
            await c.ExecuteAsync("""
                insert into business_construction.construction_document
                  (tenant_id,legal_entity_id,id,kind,number,name,project_id,site_id,contract_id,state,version,revision,created_by,created_at,updated_at)
                values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,1,1,$11,$12,$12)
                on conflict(tenant_id,legal_entity_id,id) do nothing
                """, ct, c.Tenant.Id, entity, id, kind, number, name, SeedIds.Child(c.Tenant.Id, "construction-project", project),
                Id("site", project), contract, state, c.AdministratorId, c.AsOf);
            await c.ExecuteAsync("""
                insert into business_construction.construction_document_revision
                  (tenant_id,legal_entity_id,document_id,revision,details,reason,created_by,created_at)
                values($1,$2,$3,1,$4::jsonb,'development_seed',$5,$6)
                on conflict do nothing
                """, ct, c.Tenant.Id, entity, id, JsonSerializer.Serialize(details, Json), c.AdministratorId, c.AsOf);
        }

        async Task Contract(int n, int project, string name, ContractDetails details, string state = "Active")
        {
            await Document("contracts", n, $"CON-C{n:00}", name, project, null, state, details);
            var entity = project == 5 ? SeedIds.TenantSecondaryEntity(c.Tenant.Id) : c.EntityId;
            var id = Id("contracts", n);
            await c.ExecuteAsync("""
                insert into business_construction.contract_revision
                  (tenant_id,legal_entity_id,document_id,revision,direction,party_id,currency_code,reference,signed_on,effective_on,source_estimate_id,purchase_order_id)
                values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10,$11) on conflict do nothing
                """, ct, c.Tenant.Id, entity, id, details.Direction, details.PartyId, details.CurrencyCode, details.Reference,
                details.SignedOn, details.EffectiveOn, details.SourceEstimateId, details.PurchaseOrderId);
            for (var j = 0; j < details.Lines.Count; j++)
            {
                var l = details.Lines[j];
                await c.ExecuteAsync("""
                    insert into business_construction.contract_line
                      (tenant_id,legal_entity_id,document_id,revision,line_id,position,description,basis,unit_id,unit_code,quantity,rate,fixed_amount,fee_percent,material_responsibility,amount,purchase_order_line_id)
                    values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16) on conflict do nothing
                    """, ct, c.Tenant.Id, entity, id, l.Id!.Value, j + 1, l.Description, l.Basis, l.UnitId, l.UnitCode,
                    l.Quantity, l.Rate, l.FixedAmount, l.FeePercent, l.MaterialResponsibility, l.Amount, l.PurchaseOrderLineId);
            }
        }

        ContractLine RateLine(int n, string name, decimal rate, Guid? poLine = null) =>
            new(Id("line", n), name, "UnitRate", "Company", unit, "M3", 350m, rate, Amount: 350m * rate, PurchaseOrderLineId: poLine);
        ContractDetails Customer(int party, ContractLine line) =>
            new("Customer", SeedIds.Party(c.Tenant.Id, party), "EGP", date, [line], SignedOn: date);
        ContractDetails Subcontract(int n, int party, ContractLine line) =>
            new("Subcontract", SeedIds.Party(c.Tenant.Id, party), "EGP", date, [line],
                SignedOn: date, PurchaseOrderId: SeedIds.Child(c.Tenant.Id, "purchase-order-construction", n));

        var estimateLine = new EstimateLine(Id("estimate-line", 1), "أعمال الموقع", "حفر الأساسات", "UnitRate",
            unit, 350m, MaterialRate: 20m, LaborRate: 35m, EquipmentRate: 65m, OverheadRate: 10m,
            SellingRate: 180m, EstimatedCost: 45500m, SellingAmount: 63000m);
        var estimate = new EstimateDetails("EGP", [estimateLine]);
        await Document("estimates", 1, "EST-C01", "مقايسة حفر الحي الأول", 1, null, "Issued", estimate);
        await c.ExecuteAsync("insert into business_construction.estimate_revision values($1,$2,$3,1,$4,null) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("estimates", 1), estimate.CurrencyCode);
        await c.ExecuteAsync("""
            insert into business_construction.estimate_line
              (tenant_id,legal_entity_id,document_id,revision,line_id,position,section,description,basis,unit_id,quantity,
               material_rate,labor_rate,equipment_rate,subcontract_rate,overhead_rate,selling_rate,fixed_amount,
               margin_percent,markup_percent,estimated_cost,selling_amount)
            values($1,$2,$3,1,$4,1,$5,$6,$7,$8,$9,$10,$11,$12,null,$13,$14,null,null,null,$15,$16) on conflict do nothing
            """, ct, c.Tenant.Id, c.EntityId, Id("estimates", 1), estimateLine.Id, estimateLine.Section, estimateLine.Description,
            estimateLine.Basis, unit, estimateLine.Quantity, estimateLine.MaterialRate, estimateLine.LaborRate,
            estimateLine.EquipmentRate, estimateLine.OverheadRate, estimateLine.SellingRate, estimateLine.EstimatedCost, estimateLine.SellingAmount);

        var customer1 = RateLine(1, "حفر الأساسات", 180m);
        var customer2 = RateLine(2, "أعمال المبنى", 210m);
        var sub1 = RateLine(3, "حفر بواسطة المقاول", 120m, SeedIds.Child(c.Tenant.Id, "purchase-order-line-construction", 1));
        var sub2 = RateLine(4, "أعمال المقاول الأول", 120m, SeedIds.Child(c.Tenant.Id, "purchase-order-line-construction", 2));
        var sub3 = RateLine(5, "أعمال المقاول الثاني", 120m, SeedIds.Child(c.Tenant.Id, "purchase-order-line-construction", 3));
        await Contract(1, 1, "عقد حفر الحي الأول", Customer(2, customer1));
        await Contract(2, 2, "عقد مبنى الخدمات", Customer(4, customer2));
        await Contract(3, 1, "عقد مقاول الحفر", Subcontract(1, 3, sub1));
        await Contract(4, 2, "عقد المقاول الأول", Subcontract(2, 5, sub2));
        await Contract(5, 2, "عقد المقاول الثاني", Subcontract(3, 3, sub3));
        await Contract(6, 3, "عقد إدارة أعمال التشطيب",
            new("Customer", SeedIds.Party(c.Tenant.Id, 6), "EGP", date,
                [new(Id("line", 6), "أتعاب الإدارة", "FeeOnly", "NotApplicable", FeePercent: 8m)], SignedOn: date));
        await Contract(7, 4, "عقد التوسعة القائم",
            new("Customer", SeedIds.Party(c.Tenant.Id, 8), "EGP", date,
                [new(Id("line", 7), "أعمال التوسعة", "Fixed", "Company", FixedAmount: 90000m, Amount: 90000m)], SignedOn: date));
        await Contract(8, 5, "عقد الشركة الثانية",
            new("Customer", SeedIds.Party(c.Tenant.Id, 10), "EGP", date,
                [new(Id("line", 8), "أعمال الموقع", "Fixed", "Company", FixedAmount: 25000m, Amount: 25000m)], SignedOn: date));
        await c.ExecuteAsync("select set_config('app.legal_entity_id',$1,true)", ct, c.EntityId.ToString("D"));

        async Task Package(int n, int project, int contract, int line, string assignment, int? subcontract = null)
        {
            var d = new WorkPackageDetails(Id("line", line), assignment, subcontract is null ? null : Id("contracts", subcontract.Value),
                100m, subcontract is null ? null : Id("line", subcontract.Value));
            await Document("work-packages", n, $"WP-C{n:00}", "حزمة أعمال " + n, project, Id("contracts", contract), "Active", d);
            await c.ExecuteAsync("""
                insert into business_construction.work_package
                  (tenant_id,legal_entity_id,document_id,revision,contract_line_id,contract_revision,assignment,subcontract_id,quantity,subcontract_line_id)
                values($1,$2,$3,1,$4,1,$5,$6,$7,$8) on conflict do nothing
                """, ct, c.Tenant.Id, c.EntityId, Id("work-packages", n), d.ContractLineId, d.Assignment, d.SubcontractId, d.Quantity, d.SubcontractLineId);
        }
        await Package(1, 1, 1, 1, "Subcontract", 3);
        await Package(2, 2, 2, 2, "Self");
        await Package(3, 2, 2, 2, "Subcontract", 4);
        await Package(4, 2, 2, 2, "Subcontract", 5);
        var activity = new ActivityDetails(Id("work-packages", 1), "Measurement", date.AddDays(10), 80m, unit,
            "دفتر الموقع", EvidenceReference: "قياس الموقع الأول");
        await Document("activities", 1, "ACT-C01", "قياس الحفر", 1, Id("contracts", 1), "Recorded", activity);
        await c.ExecuteAsync("insert into business_construction.activity values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10,$11) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("activities", 1), activity.WorkPackageId, activity.Kind, activity.OccurredOn,
            activity.Quantity, activity.UnitId, activity.SourceReference, activity.Notes, activity.EvidenceReference);

        var certLine = new CertificateLine(Id("line", 1), "Current", 80m, 80m, PreviousQuantity: 0m, CurrentQuantity: 80m, GrossAmount: 14400m);
        var cert = new CertificateDetails(date, date.AddDays(15), [certLine], GrossAmount: 14400m, NetAmount: 14400m,
            ContractRevision: 1, CertifiedOn: date.AddDays(16));
        await Document("certificates", 1, "CERT-C01", "مستخلص الحفر الأول", 1, Id("contracts", 1), "Certified", cert);
        await c.ExecuteAsync("insert into business_construction.certificate values($1,$2,$3,1,1,$4,$5,$6,$7,$8,$9,0,$9) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("certificates", 1), cert.PeriodStart, cert.PeriodEnd, cert.CertifiedOn,
            cert.EvidenceReference, cert.ExternalReference, cert.GrossAmount);
        await c.ExecuteAsync("insert into business_construction.certificate_line values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("certificates", 1), certLine.ContractLineId, certLine.Mode, certLine.RequestedQuantity,
            certLine.AcceptedQuantity, certLine.PreviousQuantity, certLine.CurrentQuantity, certLine.GrossAmount);

        var subLine = new CertificateLine(Id("line", 3), "Current", 30m, 30m, CurrentQuantity: 30m, GrossAmount: 3600m);
        var subCert = new CertificateDetails(date, date.AddDays(15), [subLine], GrossAmount: 3600m, NetAmount: 3600m,
            ContractRevision: 1, CertifiedOn: date.AddDays(16));
        await Document("certificates", 2, "CERT-C02", "مستخلص مقاول الحفر", 1, Id("contracts", 3), "Certified", subCert);
        await c.ExecuteAsync("insert into business_construction.certificate values($1,$2,$3,1,1,$4,$5,$6,$7,$8,$9,0,$9) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("certificates", 2), subCert.PeriodStart, subCert.PeriodEnd, subCert.CertifiedOn,
            subCert.EvidenceReference, subCert.ExternalReference, subCert.GrossAmount);
        await c.ExecuteAsync("insert into business_construction.certificate_line values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("certificates", 2), subLine.ContractLineId, subLine.Mode, subLine.RequestedQuantity,
            subLine.AcceptedQuantity, subLine.PreviousQuantity, subLine.CurrentQuantity, subLine.GrossAmount);

        var funding = new FundingDetails("ManagedSpend", 2500m, "EGP", date.AddDays(12),
            Reference: "سجل مصروفات الإدارة", Allocations: [new(SeedIds.Child(c.Tenant.Id, "construction-project", 3), 2500m)]);
        await Document("funding", 1, "FUND-C01", "مصروفات تحت الإدارة", 3, Id("contracts", 6), "Recorded", funding);
        await c.ExecuteAsync("insert into business_construction.funding values($1,$2,$3,1,$4,null,$5,$6,$7,$8,$9) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("funding", 1), funding.Kind, funding.Amount, funding.CurrencyCode, funding.OccurredOn, funding.Reference, funding.Notes);
        await c.ExecuteAsync("insert into business_construction.funding_allocation values($1,$2,$3,1,$4,$5) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("funding", 1), SeedIds.Child(c.Tenant.Id, "construction-project", 3), funding.Amount);

        var opening = new OpeningDetails("كشف التوسعة السابق", [new("opening-1", "CertifiedValue", Id("line", 7), Amount: 15000m, CurrencyCode: "EGP")]);
        await Document("opening-batches", 1, "OPEN-C01", "الأعمال المعتمدة قبل التشغيل", 4, Id("contracts", 7), "Draft", opening);
        await c.ExecuteAsync("insert into business_construction.opening_batch values($1,$2,$3,1,$4) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("opening-batches", 1), opening.SourceName);
        var row = opening.Rows[0];
        await c.ExecuteAsync("insert into business_construction.opening_row values($1,$2,$3,1,$4,$5,$6,$7,$8,$9,$10) on conflict do nothing",
            ct, c.Tenant.Id, c.EntityId, Id("opening-batches", 1), row.RowKey, row.Kind, row.ContractLineId, row.Quantity, row.Amount, row.CurrencyCode, row.Reference);
    }
}
