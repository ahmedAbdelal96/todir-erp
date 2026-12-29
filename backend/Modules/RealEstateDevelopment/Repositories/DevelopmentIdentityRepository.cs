using System.Diagnostics;
using System.Text.Json;
using Core.IndustryProfiles;
using Core.Services;
using Modules.RealEstateDevelopment.DTOs;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class DevelopmentIdentityRepository(NpgsqlDataSource dataSource, IAuditWriter auditWriter)
{
    public async Task<IReadOnlyList<DevelopmentIdentityDto>> ListAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new NpgsqlCommand(
            "select id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 order by development_code,id",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        var result = new List<DevelopmentIdentityDto>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                result.Add(ReadIdentity(reader));
        }
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<IndustryProfileOwnerSetupResult?> FindAsync(TenantId tenant, Guid legalEntityId, Guid operationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using var command = new NpgsqlCommand(
            "select i.id,i.state,i.version from business_real_estate.development_identity_operation o join business_real_estate.development_identity i on i.tenant_id=o.tenant_id and i.id=o.identity_id where o.tenant_id=$1 and o.legal_entity_id=$2 and o.operation_id=$3",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(operationId);
        IndustryProfileOwnerSetupResult? result = null;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
                result = new(reader.GetGuid(0).ToString("D"), reader.GetString(1), reader.GetInt64(2));
        }
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<DevelopmentIdentityDto> ApplyCoreAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid operationId,
        Guid actorId,
        string normalizedKey,
        string developmentCode,
        string displayName,
        string payloadHash,
        Guid? membershipId,
        Guid correlationId,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);

        // The entity lock serializes setup writes without requiring UPDATE grants for row-lock-only reads.
        await using (var entityLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            entityLock.Parameters.AddWithValue($"{tenant.Value:D}:{legalEntityId:D}");
            await entityLock.ExecuteNonQueryAsync(ct);
        }

        await using (var entity = new NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction))
        {
            entity.Parameters.AddWithValue(tenant.Value);
            entity.Parameters.AddWithValue(legalEntityId);
            if (!(bool)(await entity.ExecuteScalarAsync(ct) ?? false))
                throw new DevelopmentIdentityException("realestate.entity_not_found");
        }

        await using (var prior = new NpgsqlCommand(
            "select o.idempotency_key,o.payload_hash,i.id,i.legal_entity_id,i.development_code,i.display_name,i.state,i.created_by,i.updated_by,i.version,i.created_at,i.updated_at from business_real_estate.development_identity_operation o join business_real_estate.development_identity i on i.tenant_id=o.tenant_id and i.id=o.identity_id where o.tenant_id=$1 and o.legal_entity_id=$2 and (o.operation_id=$3 or o.idempotency_key=$4)",
            connection, transaction))
        {
            prior.Parameters.AddWithValue(tenant.Value);
            prior.Parameters.AddWithValue(legalEntityId);
            prior.Parameters.AddWithValue(operationId);
            prior.Parameters.AddWithValue(normalizedKey);
            await using var reader = await prior.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var same = reader.GetString(0) == normalizedKey && reader.GetString(1) == payloadHash;
                if (!same)
                    throw new DevelopmentIdentityException("realestate.idempotency_conflict");
                var result = ReadIdentity(reader, 2);
                await reader.CloseAsync();
                await transaction.CommitAsync(ct);
                return result;
            }
        }

        DevelopmentIdentityDto? identity;
        await using (var existing = new NpgsqlCommand(
            "select id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 and development_code=$3",
            connection, transaction))
        {
            existing.Parameters.AddWithValue(tenant.Value);
            existing.Parameters.AddWithValue(legalEntityId);
            existing.Parameters.AddWithValue(developmentCode);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            identity = await reader.ReadAsync(ct) ? ReadIdentity(reader) : null;
        }

        if (identity is not null && identity.DisplayName != displayName)
            throw new DevelopmentIdentityException("realestate.development_code_conflict");

        var now = DateTimeOffset.UtcNow;
        if (identity is null)
        {
            var id = Guid.CreateVersion7();
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.development_identity(tenant_id,id,legal_entity_id,development_code,display_name,state,created_by,updated_by,version,created_at,updated_at) values($1,$2,$3,$4,$5,'Draft',$6,$6,1,$7,$7)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(id);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentCode);
            insert.Parameters.AddWithValue(displayName);
            insert.Parameters.AddWithValue(actorId);
            insert.Parameters.AddWithValue(now);
            await insert.ExecuteNonQueryAsync(ct);
            identity = new(id, legalEntityId, developmentCode, displayName, "Draft", actorId, actorId, 1, now, now);
        }

        await using (var operation = new NpgsqlCommand(
            "insert into business_real_estate.development_identity_operation(tenant_id,id,legal_entity_id,identity_id,operation_id,idempotency_key,payload_hash,actor_id,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9)",
            connection, transaction))
        {
            operation.Parameters.AddWithValue(tenant.Value);
            operation.Parameters.AddWithValue(Guid.CreateVersion7());
            operation.Parameters.AddWithValue(legalEntityId);
            operation.Parameters.AddWithValue(identity.Id);
            operation.Parameters.AddWithValue(operationId);
            operation.Parameters.AddWithValue(normalizedKey);
            operation.Parameters.AddWithValue(payloadHash);
            operation.Parameters.AddWithValue(actorId);
            operation.Parameters.AddWithValue(now);
            await operation.ExecuteNonQueryAsync(ct);
        }

        var audit = new AuditEntry(
            Guid.CreateVersion7(),
            tenant,
            legalEntityId,
            null,
            "Human",
            actorId,
            membershipId,
            "real-estate-development",
            "identity_setup_applied",
            "development_identity",
            identity.Id,
            null,
            JsonSerializer.Serialize(new { identity.Id, identity.Version, identity.State, operationId, idempotencyKey = normalizedKey, payloadHash }),
            null,
            "api",
            correlationId,
            Activity.Current?.Id,
            now,
            null);

        if (auditWriter is NpgsqlAuditWriter)
            await NpgsqlAuditWriter.WriteAsync(connection, transaction, audit, ct);
        else
            await auditWriter.WriteAsync(audit, ct);

        await transaction.CommitAsync(ct);
        return identity;
    }

    private static async Task SetScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D"));
        command.Parameters.AddWithValue(legalEntityId.ToString("D"));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static DevelopmentIdentityDto ReadIdentity(NpgsqlDataReader reader, int offset = 0) => new(
        reader.GetGuid(offset),
        reader.GetGuid(offset + 1),
        reader.GetString(offset + 2),
        reader.GetString(offset + 3),
        reader.GetString(offset + 4),
        reader.GetGuid(offset + 5),
        reader.GetGuid(offset + 6),
        reader.GetInt64(offset + 7),
        reader.GetFieldValue<DateTimeOffset>(offset + 8),
        reader.GetFieldValue<DateTimeOffset>(offset + 9));
}
