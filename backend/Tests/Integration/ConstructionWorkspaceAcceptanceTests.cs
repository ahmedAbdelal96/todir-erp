using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Modules.Construction;
using Shared.Contracts.Construction;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ProjectsCrossModuleAcceptanceTests
{
    [Fact(DisplayName = "Construction subcontract assignments retain the selected source line and cap scope")]
    public async Task ConstructionSubcontractAssignmentsRespectLineScope()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new Npgsql.NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        async Task<Guid> Id(string sql, params object[] args) => (Guid)(await ScalarAsync(db, sql, args))!;
        var project = await Id("select id from business_projects.project where tenant_id=$1 and project_number='PRJ-C01'", AtlasTenant.Value);
        var site = await Id("select id from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and project_id=$3", AtlasTenant.Value, AtlasEntity, project);
        var unit = await Id("select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1", AtlasTenant.Value, AtlasEntity);
        var customerParty = await FindPartyAsync(connection, AtlasTenant);
        var supplierParty = await FindPartyAsync(connection, AtlasTenant, "Supplier");
        var key = Guid.CreateVersion7().ToString("N");
        var contractSequence = 0;
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        async Task<ConstructionDocumentDto> Contract(string direction, Guid party, decimal quantity)
        {
            var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                new("Assignment " + direction, project, null, null, Json(new { direction, partyId = party, currencyCode = "EGP",
                    effectiveOn = new DateOnly(2026, 9, 1), signedOn = new DateOnly(2026, 9, 1), lines = new[] { new { description = "Excavation", basis = "UnitRate",
                        materialResponsibility = "Company", unitId = unit, quantity, rate = 130m } } })),
                "assignment-contract-" + direction + (++contractSequence).ToString(System.Globalization.CultureInfo.InvariantCulture) + key, CancellationToken.None);
            return await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                contract.Id, "agree", new(contract.Version, null, null), "assignment-agree-" + direction + contractSequence.ToString(System.Globalization.CultureInfo.InvariantCulture) + key,
                Guid.CreateVersion7(), CancellationToken.None);
        }
        var customerContract = await Contract("Customer", customerParty, 1000m);
        var supplierContractA = await Contract("Subcontract", supplierParty, 350m);
        var supplierContractB = await Contract("Subcontract", supplierParty, 250m);
        var customer = customerContract.Id;
        var customerLine = customerContract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var subcontractLineA = supplierContractA.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var subcontractLineB = supplierContractB.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        ConstructionDocumentRequest Request(ConstructionDocumentDto subcontractContract, Guid subcontractLine, decimal quantity) => new("Assigned scope", project, site, customer,
            JsonSerializer.SerializeToElement(new { contractLineId = customerLine, assignment = "Subcontract",
                subcontractId = subcontractContract.Id, subcontractLineId = subcontractLine, quantity }));
        var saved = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "work-packages",
            Request(supplierContractA, subcontractLineA, 350m), "assignment-a-" + key, CancellationToken.None);
        Assert.Equal(subcontractLineA, saved.Details.GetProperty("subcontractLineId").GetGuid());
        var savedB = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "work-packages",
            Request(supplierContractB, subcontractLineB, 250m), "assignment-b-" + key, CancellationToken.None);
        Assert.Equal(subcontractLineB, savedB.Details.GetProperty("subcontractLineId").GetGuid());
        var error = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "work-packages", Request(supplierContractB, subcontractLineB, 1m), "assignment-excess-" + key, CancellationToken.None));
        Assert.Equal("construction.scope_overallocated", error.Code);
        var assignedA = (decimal)(await ScalarAsync(db,
            "select coalesce(sum(quantity),0)::numeric from business_construction.work_package where tenant_id=$1 and legal_entity_id=$2 and contract_line_id=$3 and subcontract_id=$4",
            AtlasTenant.Value, AtlasEntity, customerLine, supplierContractA.Id))!;
        var assignedB = (decimal)(await ScalarAsync(db,
            "select coalesce(sum(quantity),0)::numeric from business_construction.work_package where tenant_id=$1 and legal_entity_id=$2 and contract_line_id=$3 and subcontract_id=$4",
            AtlasTenant.Value, AtlasEntity, customerLine, supplierContractB.Id))!;
        Assert.Equal(350m, assignedA);
        Assert.Equal(250m, assignedB);
        Assert.Equal(400m, 1000m - assignedA - assignedB);
    }

    [Fact(DisplayName = "Construction retention releases cannot exceed the certified holdback")]
    public async Task ConstructionRetentionReleasesRespectHeldBalance()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var key = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 9, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            new("Retention acceptance", project, null, null, Json(new { direction = "Customer", partyId = party,
                currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Fixed scope", basis = "Fixed", materialResponsibility = "Company", fixedAmount = 100m } } })),
            "retention-contract-" + key, CancellationToken.None);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "retention-agree-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var work = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Work", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = new[] { new { contractLineId = line, mode = "Current", requestedAmount = 100m, acceptedAmount = 100m } },
                adjustments = new[] { new { kind = "Retention", amount = 15m } } })), "retention-work-" + key, CancellationToken.None);
        await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", work.Id,
            "certify", new(work.Version, null, null), "retention-certify-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var release = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
            new("Release", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = Array.Empty<object>(), adjustments = new[] { new { kind = "RetentionRelease", amount = 10m } } })),
            "retention-release-" + key, CancellationToken.None);
        await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", release.Id,
            "certify", new(release.Version, null, null), "retention-release-certify-" + key, Guid.CreateVersion7(), CancellationToken.None);
        var error = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "certificates",
            new("Excess release", project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                lines = Array.Empty<object>(), adjustments = new[] { new { kind = "RetentionRelease", amount = 6m } } })),
            "retention-excess-" + key, CancellationToken.None));
        Assert.Equal("construction.retention_release_exceeds_held", error.Code);
        var terminated = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
            contract.Id, "terminate", new(contract.Version, "Scope terminated by agreement", null),
            "retention-terminate-" + key, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Terminated", terminated.State);
        var pending = await Assert.ThrowsAsync<ConstructionException>(() => service.ActAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "contracts", contract.Id, "close", new(terminated.Version, null, null),
            "retention-close-" + key, Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal("construction.unresolved_certificates_conflict", pending.Code);
    }

    [Fact(DisplayName = "Construction certificates serialize scope, preserve revisions and replay safely")]
    public async Task ConstructionCertificatesSerializeAndRespectScope()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var reader = factory.Services.GetRequiredService<IConstructionCertificateSourceReader>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        var project = (Guid)(await ScalarAsync(connection,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var party = await FindPartyAsync(connection, AtlasTenant);
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 1, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        var contractRequest = new ConstructionDocumentRequest("Acceptance contract", project, null, null,
            Json(new { direction = "Customer", partyId = party, currencyCode = "EGP", effectiveOn = date, signedOn = date,
                lines = new[] { new { description = "Site scope", basis = "Fixed", materialResponsibility = "Company", fixedAmount = 100m } } }));
        var key = "construction-test-contract-" + suffix;
        var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "contracts", contractRequest, key, CancellationToken.None);
        var replay = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "contracts", contractRequest, key, CancellationToken.None);
        Assert.Equal(contract.Id, replay.Id);
        var conflict = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, actor.MembershipId, "contracts", contractRequest with { Name = "Different contract" }, key, CancellationToken.None));
        Assert.Equal("construction.idempotency_conflict", conflict.Code);
        contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts", contract.Id,
            "agree", new(contract.Version, null, null), "construction-test-agree-" + suffix, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Active", contract.State);
        var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var certificateRequest = new ConstructionDocumentRequest("Acceptance certificate", project, null, contract.Id,
            Json(new { periodStart = date, periodEnd = date, lines = new[] { new { contractLineId = line, mode = "Current", requestedAmount = 70m, acceptedAmount = 70m } } }));
        var first = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "certificates", certificateRequest, "construction-test-cert-a-" + suffix, CancellationToken.None);
        var second = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId,
            "certificates", certificateRequest, "construction-test-cert-b-" + suffix, CancellationToken.None);
        Assert.Null(await reader.GetCertificateSourceAsync(AtlasTenant, AtlasEntity, first.Id));
        async Task<bool> Certify(ConstructionDocumentDto draft, string requestKey)
        {
            try
            {
                await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", draft.Id,
                    "certify", new(draft.Version, null, null), requestKey, Guid.CreateVersion7(), CancellationToken.None);
                return true;
            }
            catch (ConstructionException e) when (e.Code is "construction.amount_exceeds_scope" or "construction.certificate_stale_conflict")
            {
                return false;
            }
        }
        var results = await Task.WhenAll(Certify(first, "construction-test-certify-a-" + suffix),
            Certify(second, "construction-test-certify-b-" + suffix));
        Assert.Single(results, x => x);
        var winner = results[0] ? first : second;
        var winnerKey = (results[0] ? "construction-test-certify-a-" : "construction-test-certify-b-") + suffix;
        var certified = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates", winner.Id,
            "certify", new(winner.Version, null, null), winnerKey, Guid.CreateVersion7(), CancellationToken.None);
        Assert.Equal("Certified", certified.State);
        var source = await reader.GetCertificateSourceAsync(AtlasTenant, AtlasEntity, winner.Id);
        Assert.NotNull(source);
        Assert.Equal(70m, Assert.Single(source.Lines).NetAmount);
        Assert.Null(await reader.GetCertificateSourceAsync(AtlasTenant, Guid.CreateVersion7(), winner.Id));
        var denied = await Assert.ThrowsAsync<ConstructionException>(() => service.CreateAsync(AtlasTenant, AtlasEntity,
            actor.ActorId, Guid.CreateVersion7(), "contracts", contractRequest, "construction-test-denied-" + suffix, CancellationToken.None));
        Assert.Equal("construction.project_not_found", denied.Code);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/v1/construction/legal-entities/{AtlasEntity}/contracts");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact(DisplayName = "Construction upstream and downstream quantities retain independent commercial rates")]
    public async Task ConstructionIndependentCertificationRates()
    {
        var connection = RequireConnection();
        using var factory = CreateFactory(connection);
        var service = factory.Services.GetRequiredService<ConstructionWorkspaceService>();
        var actor = await FindAdminActorMembershipAsync(connection, AtlasTenant);
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await SetTenantAsync(db, AtlasTenant);
        await using (var scope = new Npgsql.NpgsqlCommand("select set_config('app.legal_entity_id',$1,false)", db))
        {
            scope.Parameters.AddWithValue(AtlasEntity.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        var project = (Guid)(await ScalarAsync(db,
            "select id from business_projects.project where tenant_id=$1 and legal_entity_id=$2 and project_number='PRJ-C01'",
            AtlasTenant.Value, AtlasEntity))!;
        var customer = (Guid)(await ScalarAsync(db,
            "select party_id from business_construction.contract_revision where tenant_id=$1 and legal_entity_id=$2 and document_id=(select id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and number='CON-C01') order by revision desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var supplier = (Guid)(await ScalarAsync(db,
            "select party_id from business_construction.contract_revision where tenant_id=$1 and legal_entity_id=$2 and document_id=(select id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and number='CON-C03') order by revision desc limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var unit = (Guid)(await ScalarAsync(db,
            "select unit_id from business_construction.contract_line where tenant_id=$1 and legal_entity_id=$2 and unit_id is not null limit 1",
            AtlasTenant.Value, AtlasEntity))!;
        var suffix = Guid.CreateVersion7().ToString("N");
        var date = new DateOnly(2026, 9, 1);
        static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        async Task<decimal> Certify(string direction, Guid party, decimal quantity, decimal rate, decimal measured)
        {
            var contract = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                new("Independent " + direction, project, null, null, Json(new { direction, partyId = party, currencyCode = "EGP",
                    effectiveOn = date, signedOn = date, lines = new[] { new { description = "Excavation", basis = "UnitRate",
                        materialResponsibility = "Company", unitId = unit, quantity, rate } } })),
                "independent-contract-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix, CancellationToken.None);
            contract = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "contracts",
                contract.Id, "agree", new(contract.Version, null, null), "independent-agree-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix,
                Guid.CreateVersion7(), CancellationToken.None);
            var line = contract.Details.GetProperty("lines")[0].GetProperty("id").GetGuid();
            var certificate = await service.CreateAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                new("Measured " + direction, project, null, contract.Id, Json(new { periodStart = date, periodEnd = date,
                    lines = new[] { new { contractLineId = line, mode = "Current", requestedQuantity = measured, acceptedQuantity = measured } } })),
                "independent-cert-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix, CancellationToken.None);
            certificate = await service.ActAsync(AtlasTenant, AtlasEntity, actor.ActorId, actor.MembershipId, "certificates",
                certificate.Id, "certify", new(certificate.Version, null, null), "independent-certify-" + direction + "-" + rate.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + suffix,
                Guid.CreateVersion7(), CancellationToken.None);
            return certificate.Details.GetProperty("grossAmount").GetDecimal();
        }
        var upstream = await Certify("Customer", customer, 1000m, 200m, 350m);
        var downstreamA = await Certify("Subcontract", supplier, 350m, 130m, 200m);
        var downstreamB = await Certify("Subcontract", supplier, 250m, 145m, 100m);
        Assert.Equal(70000m, upstream);
        Assert.Equal(40500m, downstreamA + downstreamB);
    }
}
