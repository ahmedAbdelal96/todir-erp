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
        if (query.LegalEntityId == Guid.Empty || query.FromDate > query.ToDate || query.Limit is < 1 or > 500)
            throw new ArgumentException("pos.sales_analysis_query_invalid");
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var readOnly = new NpgsqlCommand("set transaction read only", connection, transaction)) await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            { scope.Parameters.AddWithValue(tenantId.Value.ToString("D")); await scope.ExecuteNonQueryAsync(cancellationToken); }
            await using var snapshot = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var id = (string?)await snapshot.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("pos.sales_analysis_snapshot_unavailable");
            return new Session(connection, transaction, tenantId, query, id, Guid.CreateVersion7().ToString("D"), DateTimeOffset.UtcNow, SnapshotLifetime);
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, string snapshot, string sessionId, DateTimeOffset startedAtUtc, TimeSpan lifetime) : ICommercialSalesAnalysisReadSession
    {
        private readonly CancellationTokenSource timeout = new(lifetime);
        private bool disposed;
        public string SourceSnapshotId => snapshot;
        public string SourceWatermark => $"pos-completed-sales:session:{sessionId}";
        public CommercialSalesReadMetadata Metadata => new(
            "pos.completed-sales",
            sessionId,
            startedAtUtc,
            startedAtUtc,
            startedAtUtc.Add(lifetime),
            "RepeatableRead",
            true,
            null,
            true,
            false);

        public async Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            var parsed = ParseCursor(cursor);
            const string sql = """
                select s.id, sl.id, s.business_date, s.currency_code, sl.line_total, sl.tax_amount, sl.discount_amount,
                       s.customer_party_id, r.branch_id, sl.variant_id, s.receipt_number, false as is_return, sl.document_source_ref, sl.line_no
                from business_pos.pos_sale s
                join business_pos.pos_checkout c on c.tenant_id=s.tenant_id and c.id=s.checkout_id
                join business_pos.pos_session ps on ps.tenant_id=s.tenant_id and ps.id=s.session_id
                join business_pos.pos_register r on r.tenant_id=s.tenant_id and r.id=s.register_id
                join business_pos.pos_sale_line sl on sl.tenant_id=s.tenant_id and sl.sale_id=s.id
                where s.tenant_id=$1 and r.legal_entity_id=$2 and s.business_date between $3 and $4
                  and c.state='Completed' and c.commercial_state='Completed' and s.commercial_state='Completed'
                  and s.accounting_state='Completed'
                  and ($5::date is null or (s.business_date, s.id, sl.id) > ($5,$6::uuid,$7::uuid))
                  and ($8::uuid is null or r.branch_id=$8)
                union all
                select r0.id, rl.id, s0.business_date, s0.currency_code, -abs(rl.amount), 0, 0,
                       s0.customer_party_id, reg.branch_id, sl0.variant_id, r0.id::text, true as is_return, sl0.document_source_ref, 0 as line_no
                from business_pos.pos_return r0
                join business_pos.pos_return_line rl on rl.tenant_id=r0.tenant_id and rl.return_id=r0.id
                join business_pos.pos_sale s0 on s0.tenant_id=r0.tenant_id and s0.id=r0.original_sale_id
                join business_pos.pos_session ps0 on ps0.tenant_id=s0.tenant_id and ps0.id=s0.session_id
                join business_pos.pos_register reg on reg.tenant_id=s0.tenant_id and reg.id=s0.register_id
                join business_pos.pos_sale_line sl0 on sl0.tenant_id=rl.tenant_id and sl0.id=rl.original_sale_line_id
                where r0.tenant_id=$1 and reg.legal_entity_id=$2 and s0.business_date between $3 and $4
                  and r0.state='Completed' and s0.commercial_state='Completed' and s0.accounting_state='Completed'
                  and ($5::date is null or (s0.business_date, r0.id, rl.id) > ($5,$6::uuid,$7::uuid))
                  and ($8::uuid is null or reg.branch_id=$8)
                order by 3,1,2
                limit $9
                """;
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(query.LegalEntityId); command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
            command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.Date); command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.Id); command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.LineId);
            command.Parameters.AddWithValue((object?)query.BranchId ?? DBNull.Value); command.Parameters.AddWithValue(query.Limit + 1);
            var facts = new List<CommercialSalesFact>(query.Limit + 1);
            await using var reader = await command.ExecuteReaderAsync(linked.Token);
            while (await reader.ReadAsync(linked.Token))
            {
                var sourceId = reader.GetGuid(0); var lineId = reader.GetGuid(1); var isReturn = reader.GetBoolean(11);
                var economicId = isReturn ? sourceId : sourceId;
                var partyId = reader.IsDBNull(7) ? (Guid?)null : reader.GetGuid(7);
                var documentSourceRef = reader.IsDBNull(12) ? (Guid?)null : reader.GetGuid(12);
                var lineSequence = reader.GetInt32(13);
                facts.Add(new(query.LegalEntityId, economicId, sourceId, lineId, partyId is null ? "AnonymousPos" : "NamedPos", isReturn ? "pos-return" : "pos-sale",
                    isReturn ? $"pos-return:{reader.GetString(10)}" : $"pos-sale:{sourceId:D}", reader.GetFieldValue<DateOnly>(2), reader.GetString(3),
                    reader.GetDecimal(4), reader.GetDecimal(4) + reader.GetDecimal(5), reader.GetDecimal(5), reader.GetDecimal(6), isReturn,
                    reader.IsDBNull(8) ? null : reader.GetGuid(8), partyId, reader.IsDBNull(9) ? null : reader.GetGuid(9), null, reader.GetString(10),
                    documentSourceRef is null ? null : $"invoice:{documentSourceRef:D}", true, lineSequence));
            }
            await reader.CloseAsync();
            var more = facts.Count > query.Limit; if (more) facts.RemoveAt(facts.Count - 1);
            return new(facts, more && facts.Count > 0 ? $"{sessionId}|{facts[^1].SaleDate:yyyy-MM-dd}|{facts[^1].SourceDocumentId:D}|{facts[^1].SourceLineSequence}|{facts[^1].SourceLineId:D}" : null, !more, [], SourceWatermark, "Complete", true, false);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return; disposed = true; timeout.Cancel(); timeout.Dispose();
            try { await transaction.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            await transaction.DisposeAsync(); await connection.DisposeAsync();
        }

        private (DateOnly Date, Guid Id, Guid LineId)? ParseCursor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var p = value.Split('|');
            if (p.Length != 5 || p[0] != sessionId || !DateOnly.TryParseExact(p[1], "yyyy-MM-dd", out var date) || !Guid.TryParse(p[2], out var id) || !Guid.TryParse(p[4], out var line)) throw new ArgumentException("pos.sales_analysis_cursor_invalid");
            return (date, id, line);
        }
    }
}
