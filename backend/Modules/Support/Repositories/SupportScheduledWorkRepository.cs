using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Support.Repositories;

/// <summary>Exposes Support-owned scheduler scopes without letting Worker read Support tables directly.</summary>
public sealed class SupportScheduledWorkRepository(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<(TenantId Tenant, Guid LegalEntityId)>> ListScheduledScopesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select tenant_id,legal_entity_id from business_support.list_scheduled_scopes() order by tenant_id,legal_entity_id", connection);
        var scopes = new List<(TenantId, Guid)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) scopes.Add((new TenantId(reader.GetGuid(0)), reader.GetGuid(1)));
        return scopes;
    }
}
