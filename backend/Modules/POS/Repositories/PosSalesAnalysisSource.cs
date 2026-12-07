using System.Data;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.POS.Repositories;

/// <summary>Read-only POS owner capability. A row is eligible only after authoritative checkout completion.</summary>
public sealed class PosSalesAnalysisSource(NpgsqlDataSource dataSource) : ICommercialSalesAnalysisReadCapability
{
    private static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(30);

    public async Task<ICommercialSalesAnalysisReadSession> BeginReadSessionAsync(TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken cancellationToken = default)
    {
        if (query.LegalEntityId == Guid.Empty || query.FromDate > query.ToDate || query.Limit is < 1 or > 500 || query.DateBasis is not ("DocumentDate" or "PostingDate"))
            throw new ArgumentException("pos.sales_analysis_query_invalid");
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var readOnly = new NpgsqlCommand("set transaction read only", connection, transaction)) await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            { scope.Parameters.AddWithValue(tenantId.Value.ToString("D")); await scope.ExecuteNonQueryAsync(cancellationToken); }
            await using var snapshot = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var snapshotId = (string?)await snapshot.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("pos.sales_analysis_snapshot_unavailable");
            var population = query.DateBasis.Equals("DocumentDate", StringComparison.OrdinalIgnoreCase)
                ? await ReadPopulationAsync(connection, transaction, tenantId, query, cancellationToken)
                : Population.NotReady;
            return new Session(connection, transaction, tenantId, query, snapshotId, Guid.CreateVersion7().ToString("D"), DateTimeOffset.UtcNow, SnapshotLifetime, population);
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, string snapshot, string sessionId, DateTimeOffset startedAtUtc, TimeSpan lifetime, Population population) : ICommercialSalesAnalysisReadSession
    {
        private readonly CancellationTokenSource timeout = new(lifetime);
        private bool disposed;
        public string SourceSnapshotId => snapshot;
        public string SourceWatermark => population.DurableMarker ?? $"pos-completed-sales:session:{sessionId}";
        public CommercialSalesReadMetadata Metadata => new(
            "pos.completed-sales", sessionId, startedAtUtc, startedAtUtc, startedAtUtc.Add(lifetime), "RepeatableRead", true,
            population.DurableMarker, population.Ready, population.DurableMarker is not null, population.Documents, population.Lines, population.NetAmounts, population.Exclusions, population.BoundedFingerprint);

        public async Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            if (!population.Ready) return new([], null, true, ["analysis.pos_posting_date_unsupported"], SourceWatermark, "NotReady", false, false);
            var parsed = ParseCursor(cursor);
            const string sql = """
                select s.id, sl.id, s.business_date, s.currency_code,
                       (sl.quantity * sl.unit_price - sl.discount_amount) as net_amount, sl.line_total, sl.tax_amount, sl.discount_amount,
                       s.customer_party_id, r.branch_id, sl.variant_id, s.receipt_number, false as is_return, sl.document_source_ref, sl.line_no, null::uuid as original_sale_id
                from business_pos.pos_sale s
                join business_pos.pos_checkout c on c.tenant_id=s.tenant_id and c.id=s.checkout_id
                join business_pos.pos_session ps on ps.tenant_id=s.tenant_id and ps.id=s.session_id
                join business_pos.pos_register r on r.tenant_id=s.tenant_id and r.id=s.register_id
                join business_pos.pos_sale_line sl on sl.tenant_id=s.tenant_id and sl.sale_id=s.id
                where s.tenant_id=$1 and r.legal_entity_id=$2 and s.business_date between $3 and $4
                  and c.state='Completed' and c.commercial_state='Completed' and s.commercial_state='Completed' and s.accounting_state='Completed'
                  and ($5::date is null or (s.business_date, s.id, sl.line_no, sl.id) > ($5,$6::uuid,$7,$8::uuid))
                  and ($9::uuid is null or r.branch_id=$9)
                union all
                select r0.id, rl.id, r0.created_at::date, s0.currency_code, -abs(rl.amount), -abs(rl.amount), 0, 0,
                       s0.customer_party_id, reg.branch_id, sl0.variant_id, r0.id::text, true as is_return, sl0.document_source_ref, 0 as line_no, r0.original_sale_id
                from business_pos.pos_return r0
                join business_pos.pos_return_line rl on rl.tenant_id=r0.tenant_id and rl.return_id=r0.id
                join business_pos.pos_sale s0 on s0.tenant_id=r0.tenant_id and s0.id=r0.original_sale_id
                join business_pos.pos_session ps0 on ps0.tenant_id=s0.tenant_id and ps0.id=s0.session_id
                join business_pos.pos_register reg on reg.tenant_id=s0.tenant_id and reg.id=s0.register_id
                join business_pos.pos_sale_line sl0 on sl0.tenant_id=rl.tenant_id and sl0.id=rl.original_sale_line_id
                where r0.tenant_id=$1 and reg.legal_entity_id=$2 and r0.created_at::date between $3 and $4
                  and r0.state='Completed' and s0.commercial_state='Completed' and s0.accounting_state='Completed'
                  and ($5::date is null or (r0.created_at::date, r0.id, 0, rl.id) > ($5,$6::uuid,$7,$8::uuid))
                  and ($9::uuid is null or reg.branch_id=$9)
                order by 3,1,15,2
                limit $10
                """;
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(query.LegalEntityId); command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
            command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.Date); command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.Id); command.Parameters.AddWithValue(parsed?.Sequence ?? 0); command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.LineId);
            command.Parameters.AddWithValue((object?)query.BranchId ?? DBNull.Value); command.Parameters.AddWithValue(query.Limit + 1);
            var facts = new List<CommercialSalesFact>(query.Limit + 1);
            await using var reader = await command.ExecuteReaderAsync(linked.Token);
            while (await reader.ReadAsync(linked.Token))
            {
                var sourceId = reader.GetGuid(0); var lineId = reader.GetGuid(1); var isReturn = reader.GetBoolean(12);
                var partyId = reader.IsDBNull(8) ? (Guid?)null : reader.GetGuid(8);
                var branchId = reader.IsDBNull(9) ? (Guid?)null : reader.GetGuid(9);
                var variantId = reader.IsDBNull(10) ? (Guid?)null : reader.GetGuid(10);
                var documentSourceRef = reader.IsDBNull(13) ? (Guid?)null : reader.GetGuid(13);
                var lineSequence = reader.GetInt32(14);
                var originalSaleId = reader.IsDBNull(15) ? (Guid?)null : reader.GetGuid(15);
                var net = reader.GetDecimal(4);
                facts.Add(new(query.LegalEntityId, isReturn ? originalSaleId ?? sourceId : sourceId, sourceId, lineId, partyId is null ? "AnonymousPos" : "NamedPos", isReturn ? "pos-return" : "pos-sale",
                    isReturn ? $"pos-return:{sourceId:D}" : $"pos-sale:{sourceId:D}", reader.GetFieldValue<DateOnly>(2), reader.GetString(3), net, reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), isReturn,
                    branchId, partyId, variantId, null, reader.GetString(11), originalSaleId is null ? (documentSourceRef is null ? null : $"invoice:{documentSourceRef:D}") : $"pos-sale:{originalSaleId:D}", true, lineSequence));
            }
            await reader.CloseAsync();
            var more = facts.Count > query.Limit; if (more) facts.RemoveAt(facts.Count - 1);
            var next = more && facts.Count > 0 ? $"{sessionId}|{facts[^1].SaleDate:yyyy-MM-dd}|{facts[^1].SourceDocumentId:D}|{facts[^1].SourceLineSequence}|{facts[^1].SourceLineId:D}" : null;
            return new(facts, next, !more, [], SourceWatermark, "Complete", true, false);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return; disposed = true; timeout.Cancel(); timeout.Dispose();
            try { await transaction.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            await transaction.DisposeAsync(); await connection.DisposeAsync();
        }

        private (DateOnly Date, Guid Id, int Sequence, Guid LineId)? ParseCursor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var parts = value.Split('|');
            if (parts.Length != 5 || parts[0] != sessionId || !DateOnly.TryParseExact(parts[1], "yyyy-MM-dd", out var date) || !Guid.TryParse(parts[2], out var id) || !int.TryParse(parts[3], out var sequence) || !Guid.TryParse(parts[4], out var line))
                throw new ArgumentException("pos.sales_analysis_cursor_invalid");
            return (date, id, sequence, line);
        }
    }

    private sealed record Population(bool Ready, long Documents, long Lines, IReadOnlyDictionary<string, decimal> NetAmounts, string? BoundedFingerprint, IReadOnlyList<string> Exclusions, string? DurableMarker)
    {
        public static Population NotReady => new(false, 0, 0, new Dictionary<string, decimal>(), null, ["posting_date_not_owned_by_pos"], null);
    }

    private static async Task<Population> ReadPopulationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken ct)
    {
        const string sql = """
            select x.currency_code, count(distinct x.document_id), count(*), coalesce(sum(x.net_amount),0), max(x.changed_at)
              from (
                select s.id as document_id, sl.id as line_id, s.currency_code, (sl.quantity * sl.unit_price - sl.discount_amount) as net_amount, s.created_at as changed_at
                  from business_pos.pos_sale s
                  join business_pos.pos_checkout c on c.tenant_id=s.tenant_id and c.id=s.checkout_id
                  join business_pos.pos_session ps on ps.tenant_id=s.tenant_id and ps.id=s.session_id
                  join business_pos.pos_register r on r.tenant_id=s.tenant_id and r.id=s.register_id
                  join business_pos.pos_sale_line sl on sl.tenant_id=s.tenant_id and sl.sale_id=s.id
                 where s.tenant_id=$1 and r.legal_entity_id=$2 and s.business_date between $3 and $4
                   and c.state='Completed' and c.commercial_state='Completed' and s.commercial_state='Completed' and s.accounting_state='Completed'
                   and ($5::uuid is null or r.branch_id=$5)
                union all
                select r0.id, rl.id, s0.currency_code, -abs(rl.amount), r0.created_at
                  from business_pos.pos_return r0
                  join business_pos.pos_return_line rl on rl.tenant_id=r0.tenant_id and rl.return_id=r0.id
                  join business_pos.pos_sale s0 on s0.tenant_id=r0.tenant_id and s0.id=r0.original_sale_id
                  join business_pos.pos_session ps0 on ps0.tenant_id=s0.tenant_id and ps0.id=s0.session_id
                  join business_pos.pos_register reg on reg.tenant_id=s0.tenant_id and reg.id=s0.register_id
                 where r0.tenant_id=$1 and reg.legal_entity_id=$2 and r0.created_at::date between $3 and $4
                   and r0.state='Completed' and s0.commercial_state='Completed' and s0.accounting_state='Completed'
                   and ($5::uuid is null or reg.branch_id=$5)
              ) x
             group by x.currency_code
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(query.LegalEntityId); command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate); command.Parameters.AddWithValue((object?)query.BranchId ?? DBNull.Value);
        var documents = 0L; var lines = 0L; var markerParts = new List<string>(); var amounts = new Dictionary<string, decimal>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) { var currency = reader.GetString(0); documents += reader.GetInt64(1); lines += reader.GetInt64(2); amounts[currency] = reader.GetDecimal(3); markerParts.Add($"{currency}:{(reader.IsDBNull(4) ? DateTimeOffset.UnixEpoch : reader.GetFieldValue<DateTimeOffset>(4)):O}"); }
        await reader.CloseAsync();
        var boundedState = $"pos-completed-sales:v1:{documents}:{lines}:{string.Join(",", markerParts.Order(StringComparer.Ordinal))}:{string.Join(",", amounts.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}:{x.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"))}";
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(boundedState))).ToLowerInvariant();
        await using var markerCommand = new NpgsqlCommand("select revision from business_pos.source_change_marker where tenant_id=$1 and legal_entity_id=$2 and source_code='completed-sales'", connection, transaction);
        markerCommand.Parameters.AddWithValue(tenantId.Value); markerCommand.Parameters.AddWithValue(query.LegalEntityId);
        var markerValue = await markerCommand.ExecuteScalarAsync(ct);
        var marker = markerValue is null or DBNull ? null : $"pos-completed-sales:revision:{Convert.ToInt64(markerValue, System.Globalization.CultureInfo.InvariantCulture)}";
        return new Population(true, documents, lines, amounts, fingerprint, ["failed_or_recovery_checkouts", "draft_or_cancelled_sales", "non_completed_returns", "posting_date_not_owned_by_pos"], marker);
    }
}
