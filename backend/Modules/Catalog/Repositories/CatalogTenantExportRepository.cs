using System.Data;
using System.Text;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Catalog.Repositories;

/// <summary>Owner-scoped portability contribution of explicitly selected catalog business records.
/// This is not a database backup or a claim of complete owner coverage.</summary>
public sealed class CatalogTenantExportRepository(NpgsqlDataSource dataSource) : ITenantExportDatasetContribution
{
    public string OwnerModule => "catalog";
    public string DatasetCode => "catalog.product_master_history";
    public string FileExtension => "jsonl";

    // Fixed owner allowlist. Never add provider credentials, secret references, raw provider
    // payloads, authentication material, request hashes, or internal operation storage here.
    private static readonly string[] Queries =
    [
        """
        select json_build_object('recordType','product_template','data',row_to_json(r))::text
          from (select id, display_name, name_ar, name_en, product_nature, category_id, brand_id, status, created_at, updated_at, version, product_template_code, product_source
                  from foundation_catalog.product_template where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_variant','data',row_to_json(r))::text
          from (select id, product_template_id, sku, is_default_variant, status, version, created_at, updated_at, display_suffix, combination_signature
                  from foundation_catalog.product_variant where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_category','data',row_to_json(r))::text
          from (select id, name, parent_id, status, version, created_at, updated_at
                  from foundation_catalog.product_category where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','brand','data',row_to_json(r))::text
          from (select id, name, status, version, created_at, updated_at
                  from foundation_catalog.brand where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','uom','data',row_to_json(r))::text
          from (select id, code, name_ar, name_en, dimension, allow_fraction, status, version, created_at, updated_at
                  from foundation_catalog.uom where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','uom_dimension','data',row_to_json(r))::text
          from (select id, code, name, status
                  from foundation_catalog.uom_dimension where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_uom','data',row_to_json(r))::text
          from (select id, variant_id, uom_id, factor_to_base, is_base, effective_from, effective_to, status, version, usage_flags, rounding_precision
                  from foundation_catalog.product_uom where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_barcode','data',row_to_json(r))::text
          from (select id, variant_id, uom_id, barcode_type, value, is_primary, status, created_at
                  from foundation_catalog.product_barcode where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_alias','data',row_to_json(r))::text
          from (select id, variant_id, alias, alias_type, language_code, created_at
                  from foundation_catalog.product_alias where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_translation','data',row_to_json(r))::text
          from (select id, template_id, language_code, name, description
                  from foundation_catalog.product_translation where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_reference','data',row_to_json(r))::text
          from (select id, variant_id, reference_type, party_id, reference_code, status
                  from foundation_catalog.product_reference where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_visibility','data',row_to_json(r))::text
          from (select template_id, scope_type, legal_entity_id, visibility_id
                  from foundation_catalog.product_visibility where tenant_id=$1 order by template_id, legal_entity_id, visibility_id) r
        """,
        """
        select json_build_object('recordType','product_attribute','data',row_to_json(r))::text
          from (select id, code, name_ar, name_en, is_variant_defining, status, version, created_at, updated_at
                  from foundation_catalog.product_attribute where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_attribute_value','data',row_to_json(r))::text
          from (select id, attribute_id, code, name_ar, name_en, status, version, created_at, updated_at
                  from foundation_catalog.product_attribute_value where tenant_id=$1 order by id) r
        """,
        """
        select json_build_object('recordType','product_template_attribute','data',row_to_json(r))::text
          from (select template_id, attribute_id, display_order, is_required
                  from foundation_catalog.product_template_attribute where tenant_id=$1 order by template_id, attribute_id) r
        """,
        """
        select json_build_object('recordType','product_variant_attribute_value','data',row_to_json(r))::text
          from (select variant_id, attribute_id, attribute_value_id
                  from foundation_catalog.product_variant_attribute_value where tenant_id=$1 order by variant_id, attribute_id, attribute_value_id) r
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
