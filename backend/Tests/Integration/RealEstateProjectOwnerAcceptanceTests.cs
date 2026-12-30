using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Projects.DTOs;
using Modules.Projects.Services;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class RealEstateDevelopmentApiAcceptanceTests
{
    private sealed class ConstructionScope(string admin, Guid[] ids) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await ScalarAsync(admin, AtlasTenant, """
                update platform.module_instance set status='Active'
                where tenant_id=$1 and id=any($2) and module_id='construction' and status='Disabled'
                """, AtlasTenant.Value, ids);
        }
    }

    private static async Task<IAsyncDisposable> DisableConstructionForAcceptanceAsync(string admin)
    {
        var database = new NpgsqlConnectionStringBuilder(admin).Database;
        if (database?.StartsWith("acceptance_", StringComparison.Ordinal) != true ||
            await ScalarAsync(admin, AtlasTenant, "select current_database()") is not string current || current != database)
            throw new InvalidOperationException("The Construction lifecycle fixture requires an isolated acceptance database.");

        // Only restore rows actually changed by this fixture, including on assertion failure.
        var ids = (Guid[])(await ScalarAsync(admin, AtlasTenant, """
            with changed as (
                update platform.module_instance set status='Disabled'
                where tenant_id=$1 and module_id='construction' and status='Active'
                  and (scope_type='tenant' or (scope_type='legal_entity' and scope_id=$2))
                returning id
            ) select array(select id from changed)
            """, AtlasTenant.Value, AtlasEntity))!;
        return new ConstructionScope(admin, ids);
    }

    [Fact]
    public async Task R08ProjectSourceReplayPreservesActualizedCommitmentAndCorrection()
    {
        var (runtime, admin) = RequireConnections();
        using var factory = CreateFactory(runtime);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(admin, client, AtlasTenant, "admin@atlas.com");
        var fixture = await PaymentsPostgresIntegrationTests.ReadFixtureAsync(admin);
        var projects = factory.Services.GetRequiredService<ProjectService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ct = CancellationToken.None;
        var project = await projects.CreateAsync(AtlasTenant, fixture.ActorId, fixture.MembershipId,
            new CreateProjectRequest(AtlasEntity, $"SRC-{Guid.NewGuid():N}"[..20], "InternalProject",
                null, null, today, null, CurrencyCode: "EGP"), Guid.NewGuid(), ct);
        var root = $"/api/v1/real-estate-development/legal-entities/{AtlasEntity:D}/developments";
        using var created = await PostAsync(client, root, Guid.NewGuid().ToString("D"), new
        {
            projectId = project.Id, legalSellerPartyId = fixture.PartyId,
            developmentCode = $"SRC-{Guid.NewGuid():N}"[..16], displayName = "Supplier source replay", jurisdictionCode = "EG"
        });
        created.EnsureSuccessStatusCode();
        var development = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        async Task Check(decimal actual, decimal open)
        {
            using var response = await client.GetAsync($"{root}/{development}/cost-summary?currencyCode=EGP");
            response.EnsureSuccessStatusCode();
            var summary = await ReadJsonAsync(response);
            Assert.Equal(actual, summary.GetProperty("projectActualCost").GetDecimal());
            Assert.Equal(open, summary.GetProperty("projectOpenCommitment").GetDecimal());
        }

        var order = Guid.NewGuid().ToString("D");
        var invoice = Guid.NewGuid().ToString("D");
        var correction = Guid.NewGuid().ToString("D");
        await projects.RecordCommitmentAsync(AtlasTenant,
            new(project.Id, "purchasing", order, today, "EGP", 150000m, 0m, $"order-{order}", AtlasEntity), ct);
        await Check(0m, 150000m);
        for (var attempt = 0; attempt < 2; attempt++)
            await projects.ApplySupplierInvoiceActualAsync(AtlasTenant, fixture.ActorId, project.Id,
                order, invoice, 120000m, "EGP", today, AtlasEntity, Guid.NewGuid(), ct);
        await Check(120000m, 30000m);
        for (var attempt = 0; attempt < 2; attempt++)
            await projects.ApplySupplierInvoiceCorrectionAsync(AtlasTenant, fixture.ActorId, project.Id,
                order, correction, invoice, 20000m, "EGP", today, AtlasEntity, Guid.NewGuid(), ct);
        await Check(100000m, 50000m);
    }
}
