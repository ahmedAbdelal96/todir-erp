extern alias DbMigratorAssembly;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Core.Identity;
using Shared.Primitives.Identifiers;
using SeedIds = DbMigratorAssembly::DbMigrator.SeedData.SeedIds;
using Npgsql;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class ControlPlaneLastAdministratorConcurrencyTests
{
    private static readonly string[] AdministratorEmails = ["admin@atlas.com", "accountant@atlas.com"];

    [Fact]
    public async Task DifferentTargetsCannotRemoveBothPlatformAdministrators()
    {
        // This test commits both contenders. It must never run against the shared Development database.
        if (Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DISPOSABLE") != "true")
            throw new InvalidOperationException("Run this test with disposable-postgres-acceptance.ps1 and its scoped Development seed.");

        var adminConnection = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Disposable administrator connection is required for the isolated fixture.");
        await using (var fixture = await new NpgsqlDataSourceBuilder(adminConnection).Build().OpenConnectionAsync())
        await using (var transaction = await fixture.BeginTransactionAsync())
        {
            await using var setup = new NpgsqlCommand("""
                insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason)
                select i.id,i.tenant_id,'Active',1,i.id,'Disposable last administrator fixture'
                  from platform.identity i where i.email=any($1::text[])
                on conflict(identity_id) do nothing
                """, fixture, transaction);
            setup.Parameters.AddWithValue(AdministratorEmails);
            await setup.ExecuteNonQueryAsync();
            await using var grant = new NpgsqlCommand("""
                insert into platform.control_plane_operator_permission(identity_id,permission_code,granted_by)
                select i.id,'control_plane.operator.manage',i.id from platform.identity i where i.email=any($1::text[])
                on conflict do nothing
                """, fixture, transaction);
            grant.Parameters.AddWithValue(AdministratorEmails);
            await grant.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        var source = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var lookup = await source.OpenConnectionAsync();
        await using var lookupTransaction = await lookup.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", lookup, lookupTransaction))
        {
            scope.Parameters.AddWithValue(SeedIds.AtlasTenant.ToString("D"));
            await scope.ExecuteNonQueryAsync();
        }
        await using var query = new NpgsqlCommand("select o.identity_id,o.permission_version from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id where i.email=any($1::text[]) and o.status='Active' and i.status='Active' and exists(select 1 from platform.control_plane_operator_permission p where p.identity_id=o.identity_id and p.permission_code='control_plane.operator.manage') order by i.email", lookup, lookupTransaction);
        query.Parameters.AddWithValue(AdministratorEmails);
        var admins = new List<(Guid Id, long Version)>();
        await using (var reader = await query.ExecuteReaderAsync())
            while (await reader.ReadAsync()) admins.Add((reader.GetGuid(0), reader.GetInt64(1)));
        Assert.Equal(2, admins.Count);

        async Task<Exception?> RevokeAsync((Guid Id, long Version) actor, (Guid Id, long Version) target)
        {
            try
            {
                await using var connection = await source.OpenConnectionAsync();
                await using var command = new NpgsqlCommand("select platform.set_control_plane_operator_permissions($1,$2,$3,$4,$5,$6)", connection);
                command.Parameters.AddWithValue(actor.Id);
                command.Parameters.AddWithValue(target.Id);
                command.Parameters.AddWithValue(target.Version);
                command.Parameters.AddWithValue(Array.Empty<string>());
                command.Parameters.AddWithValue("Suspended");
                command.Parameters.AddWithValue("Disposable concurrency acceptance");
                await command.ExecuteNonQueryAsync();
                return null;
            }
            catch (PostgresException error) { return error; }
        }

        var results = await Task.WhenAll(RevokeAsync(admins[0], admins[1]), RevokeAsync(admins[1], admins[0]));
        Assert.Single(results, result => result is null);
        Assert.Single(results, result => result is PostgresException { SqlState: "40001" or "42501" });
        await using var count = new NpgsqlCommand("select count(*) from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id join platform.membership m on m.identity_id=i.id and m.tenant_id=i.tenant_id join platform.control_plane_operator_permission p on p.identity_id=o.identity_id where o.identity_id=any($1::uuid[]) and o.status='Active' and i.status='Active' and m.status='Active' and p.permission_code='control_plane.operator.manage'", lookup, lookupTransaction);
        count.Parameters.AddWithValue(admins.Select(admin => admin.Id).ToArray());
        Assert.Equal(1L, (long)(await count.ExecuteScalarAsync())!);
        await using var survivor = new NpgsqlCommand("select o.identity_id from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where o.identity_id=any($1::uuid[]) and o.status='Active' and i.status='Active'", lookup, lookupTransaction);
        survivor.Parameters.AddWithValue(admins.Select(admin => admin.Id).ToArray());
        var survivorId = (Guid)(await survivor.ExecuteScalarAsync() ?? throw new InvalidOperationException("No surviving administrator."));
        var users = factory.Services.GetRequiredService<IUserAccountAdminStore>();
        var denial = await Assert.ThrowsAsync<InvalidOperationException>(() => users.SetActiveAsync(new TenantId(SeedIds.AtlasTenant), new IdentityId(survivorId), false));
        Assert.Equal("control_plane.last_operator_admin_protected", denial.Message);
    }
}
