using System.Text.Json;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.ControlPlane;

public sealed class PlatformTenantExportContribution(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string DatasetCode => "platform.company_structure";
    public string OwnerModule => "platform";
    public string FileExtension => "jsonl";

    public async Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }
        await using var writer = new StreamWriter(destination, new System.Text.UTF8Encoding(false), 32 * 1024, leaveOpen: true);
        long count = 0;
        await using (var tenant = new NpgsqlCommand("select id,slug,display_name,status,created_at from platform.tenant where id=$1", connection, transaction))
        {
            tenant.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await tenant.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(JsonSerializer.Serialize(new { dataset = "tenant", id = reader.GetGuid(0), slug = reader.GetString(1), displayName = reader.GetString(2), status = reader.GetString(3), createdAt = reader.GetFieldValue<DateTimeOffset>(4) }));
                count++;
            }
        }
        await using (var entities = new NpgsqlCommand("select id,code,legal_name,trade_name,country_code,base_currency_code,timezone,locale,status,created_at from platform.legal_entity where tenant_id=$1 order by id", connection, transaction))
        {
            entities.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await entities.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(JsonSerializer.Serialize(new { dataset = "legalEntity", id = reader.GetGuid(0), code = reader.GetString(1), legalName = reader.GetString(2), tradeName = reader.IsDBNull(3) ? null : reader.GetString(3), countryCode = reader.GetString(4), currencyCode = reader.GetString(5), timezone = reader.GetString(6), locale = reader.GetString(7), status = reader.GetString(8), createdAt = reader.GetFieldValue<DateTimeOffset>(9) }));
                count++;
            }
        }
        await using (var branches = new NpgsqlCommand("select id,legal_entity_id,code,name,timezone_override,status,created_at from platform.branch where tenant_id=$1 order by id", connection, transaction))
        {
            branches.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await branches.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(JsonSerializer.Serialize(new { dataset = "branch", id = reader.GetGuid(0), legalEntityId = reader.GetGuid(1), code = reader.GetString(2), name = reader.GetString(3), timezone = reader.IsDBNull(4) ? null : reader.GetString(4), status = reader.GetString(5), createdAt = reader.GetFieldValue<DateTimeOffset>(6) }));
                count++;
            }
        }
        await using (var memberships = new NpgsqlCommand("select m.id,m.identity_id,m.display_name,m.status,m.default_legal_entity_id,m.default_branch_id,m.locale,m.timezone,m.created_at,i.normalized_email,coalesce((select jsonb_agg(jsonb_build_object('roleCode',r.code,'scopeType',a.scope_type,'scopeId',a.scope_id) order by r.code,a.scope_type,a.scope_id) from platform.membership_role_assignment a join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id where a.tenant_id=m.tenant_id and a.membership_id=m.id),'[]'::jsonb)::text from platform.membership m join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id where m.tenant_id=$1 order by m.id", connection, transaction))
        {
            memberships.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await memberships.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                using var roles = JsonDocument.Parse(reader.GetString(10));
                Guid? defaultEntity = reader.IsDBNull(4) ? null : reader.GetGuid(4);
                Guid? defaultBranch = reader.IsDBNull(5) ? null : reader.GetGuid(5);
                await writer.WriteLineAsync(JsonSerializer.Serialize(new { dataset = "membership", id = reader.GetGuid(0), identityId = reader.GetGuid(1), displayName = reader.GetString(2), status = reader.GetString(3), defaultLegalEntityId = defaultEntity, defaultBranchId = defaultBranch, locale = reader.IsDBNull(6) ? null : reader.GetString(6), timezone = reader.IsDBNull(7) ? null : reader.GetString(7), createdAt = reader.GetFieldValue<DateTimeOffset>(8), email = reader.GetString(9), roles = roles.RootElement }));
                count++;
            }
        }
        await writer.FlushAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }
}
