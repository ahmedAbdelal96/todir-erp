using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Directory.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected directory business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class DirectoryTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "directory";
    public string DatasetCode => "directory.relationships";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','party','data',row_to_json(r))::text
          from (select id, party_type, status, display_name, legal_name, trade_name, name_ar, name_en, first_name, middle_name, last_name, country_code, primary_language, created_by, updated_by, created_at, updated_at, version
                  from foundation_directory.party where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_role','data',row_to_json(r))::text
          from (select party_id, role_code, status, created_by, created_at, updated_at, version, active_from, active_to
                  from foundation_directory.party_role where tenant_id=$1 order by party_id, role_code, version) r
        """,
        """
        select json_build_object('recordType','party_alias','data',row_to_json(r))::text
          from (select id, party_id, alias, alias_type, created_at, language_code
                  from foundation_directory.party_alias where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_relationship','data',row_to_json(r))::text
          from (select id, from_party_id, to_party_id, relationship_type, valid_from, valid_to, created_at
                  from foundation_directory.party_relationship where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_merge_redirect','data',row_to_json(r))::text
          from (select source_party_id, target_party_id, merged_at, merged_by, reason
                  from foundation_directory.party_merge_redirect where tenant_id=$1 order by source_party_id, target_party_id) r
        """,
        """
        select json_build_object('recordType','party_visibility','data',row_to_json(r))::text
          from (select party_id, scope_type, legal_entity_id, branch_id, visibility_id
                  from foundation_directory.party_visibility where tenant_id=$1 order by party_id, legal_entity_id, branch_id, visibility_id) r
        """,
        """
        select json_build_object('recordType','contact_person','data',row_to_json(r))::text
          from (select id, display_name, job_title, created_at, updated_at, first_name, last_name, department, language_code, notes, status, version
                  from foundation_directory.contact_person where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','contact_point','data',row_to_json(r))::text
          from (select id, party_id, contact_person_id, contact_type, value, label, is_primary, created_at, status, verified_at
                  from foundation_directory.contact_point where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_contact','data',row_to_json(r))::text
          from (select party_id, contact_person_id, relationship_type, is_primary, usage, valid_from, valid_to, status
                  from foundation_directory.party_contact where tenant_id=$1 order by party_id, contact_person_id, relationship_type, usage) r
        """,
        """
        select json_build_object('recordType','address','data',row_to_json(r))::text
          from (select id, country_code, city, region, postal_code, line1, line2, created_at, updated_at, label, address_type, building_number, additional_number, short_address, status, version
                  from foundation_directory.address where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','party_address','data',row_to_json(r))::text
          from (select party_id, address_id, usage, is_default, valid_from, valid_to
                  from foundation_directory.party_address where tenant_id=$1 order by party_id, address_id, usage) r
        """,
        """
        select json_build_object('recordType','duplicate_candidate','data',row_to_json(r))::text
          from (select id, party_id, candidate_party_id, reason, confidence, status, created_at, resolved_at, resolved_by, resolution_reason
                  from foundation_directory.duplicate_candidate where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','external_reference','data',row_to_json(r))::text
          from (select id, party_id, system_code, external_key, created_at
                  from foundation_directory.external_reference where tenant_id=$1 order by id) r
        """
    ];

    public async Task<long> WriteAsync(TenantId tenantId, Stream destination, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }
        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 32 * 1024, leaveOpen: true);
        long count = 0;
        foreach (var sql in Queries)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(reader.GetString(0).AsMemory(), cancellationToken);
                count++;
            }
        }
        await writer.FlushAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }
}
