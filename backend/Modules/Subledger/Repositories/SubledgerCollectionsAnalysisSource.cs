using Npgsql;
using Shared.Contracts.Directory;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

/// <summary>Read-only owner capability for bounded Collections Hygiene extraction.</summary>
public sealed class SubledgerCollectionsAnalysisSource(NpgsqlDataSource dataSource, IDirectoryCapabilities directory) : ICollectionsAnalysisReadCapability
{
    public async Task<CollectionsAnalysisPage> ListReceivableFactsAsync(TenantId tenantId, CollectionsAnalysisQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(query));
        if (query.BranchId is not null) throw new InvalidOperationException("subledger.collections_analysis_branch_unsupported");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (query.AsOfDate is { } asOf && asOf != today) throw new InvalidOperationException("subledger.collections_analysis_historical_cutoff_unsupported");

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }

        var cursor = ParseCursor(query.Cursor);
        var sql = """
            select id, party_id, source_type, source_reference, source_display_number,
                   document_date, posting_date, due_date, transaction_currency,
                   original_transaction_amount, settled_transaction_amount, open_transaction_amount,
                   base_currency, original_base_amount, settled_base_carrying_amount,
                   open_base_carrying_amount, status, polarity, source_version, row_version
            from finance_subledger.party_open_item
            where tenant_id = $1 and legal_entity_id = $2 and direction = 'Receivable' and is_open
              and ($3::date is null or (due_date, id) > ($3, $4::uuid))
              and ($5::uuid[] is null or party_id = any($5))
            order by due_date, id
            limit $6
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(query.LegalEntityId);
        command.Parameters.AddWithValue(cursor is null ? DBNull.Value : cursor.Value.DueDate.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue(cursor is null ? DBNull.Value : cursor.Value.Id);
        command.Parameters.AddWithValue(query.PartyIds is { Count: > 0 } ids ? ids.Distinct().ToArray() : DBNull.Value);
        command.Parameters.AddWithValue(query.Limit + 1);

        var facts = new List<CollectionsAnalysisFact>(query.Limit + 1);
        long watermark = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            watermark = Math.Max(watermark, reader.GetInt64(19));
            facts.Add(new(
                query.LegalEntityId, reader.GetGuid(1), reader.GetGuid(0), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetFieldValue<DateOnly>(5), reader.GetFieldValue<DateOnly>(6),
                reader.GetFieldValue<DateOnly>(7), reader.GetString(8), reader.GetDecimal(9), reader.GetDecimal(10), reader.GetDecimal(11),
                reader.GetString(12), reader.GetDecimal(13), reader.GetDecimal(14), reader.GetDecimal(15), reader.GetString(16), reader.GetInt64(18), reader.GetString(17)));
        }
        await reader.CloseAsync();
        await transaction.CommitAsync(cancellationToken);

        var hasMore = facts.Count > query.Limit;
        if (hasMore) facts.RemoveAt(facts.Count - 1);
        var next = hasMore && facts.Count > 0 ? $"{facts[^1].DueDate:yyyy-MM-dd}|{facts[^1].SourceItemId:D}" : null;
        if (facts.Count > 0)
        {
            var partyNames = await directory.ReadVisiblePartyDisplayNamesAsync(tenantId, facts.Select(item => item.PartyId).Distinct().ToArray(), query.LegalEntityId, cancellationToken);
            facts = facts.Select(item => partyNames.TryGetValue(item.PartyId, out var name) ? item with { PartyDisplayName = name } : item).ToList();
        }
        var warnings = facts.Any(item => item.PartyDisplayName is null) ? new[] { "analysis.party_identity_unavailable" } : Array.Empty<string>();
        return new(facts, next, !hasMore, warnings, $"subledger-party-open-item:{watermark}");
    }

    private static (DateOnly DueDate, Guid Id)? ParseCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return null;
        var parts = cursor.Split('|', 2);
        if (parts.Length != 2 || !DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", out var date) || !Guid.TryParse(parts[1], out var id))
            throw new ArgumentException("subledger.collections_analysis_cursor_invalid", nameof(cursor));
        return (date, id);
    }
}
