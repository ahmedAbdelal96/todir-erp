using System.Data;
using System.Globalization;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Invoicing.Repositories;

/// <summary>Owner-controlled read capability for finalized receivable sales documents.</summary>
public sealed class InvoicingSalesAnalysisSource(NpgsqlDataSource dataSource) : ICommercialSalesAnalysisReadCapability
{
    private static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(30);

    public async Task<ICommercialSalesAnalysisReadSession> BeginReadSessionAsync(TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken cancellationToken = default)
    {
        if (query.LegalEntityId == Guid.Empty || query.FromDate > query.ToDate || query.Limit is < 1 or > 500 || query.DateBasis is not ("DocumentDate" or "PostingDate"))
            throw new ArgumentException("invoicing.sales_analysis_query_invalid");
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        try
        {
            await using (var readOnly = new NpgsqlCommand("set transaction read only", connection, transaction)) await readOnly.ExecuteNonQueryAsync(cancellationToken);
            await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
            {
                scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
                await scope.ExecuteNonQueryAsync(cancellationToken);
            }
            await using var snapshot = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
            var id = (string?)await snapshot.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("invoicing.sales_analysis_snapshot_unavailable");
            var population = await ReadPopulationAsync(connection, transaction, tenantId, query, cancellationToken);
            return new Session(connection, transaction, tenantId, query, id, Guid.CreateVersion7().ToString("D"), DateTimeOffset.UtcNow, SnapshotLifetime, population);
        }
        catch
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, string snapshot, string sessionId, DateTimeOffset startedAtUtc, TimeSpan lifetime, Population population) : ICommercialSalesAnalysisReadSession
    {
        private readonly CancellationTokenSource timeout = new(lifetime);
        private bool disposed;
        public string SourceSnapshotId => snapshot;
        public string SourceWatermark => population.DurableMarker ?? $"invoicing-finalized-receivable:session:{sessionId}";
        public CommercialSalesReadMetadata Metadata => new(
            "invoicing.finalized-receivable",
            sessionId,
            startedAtUtc,
            startedAtUtc,
            startedAtUtc.Add(lifetime),
            "RepeatableRead",
            true,
            population.DurableMarker,
            true,
            population.DurableMarker is not null,
            population.Documents,
            population.Lines,
            population.NetAmounts,
            ["payable_invoices", "draft_or_cancelled_invoices", "pos_origin_invoices"],
            population.BoundedFingerprint);

        public async Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            var parsed = ParseCursor(cursor);
            var dateColumn = query.DateBasis.Equals("DocumentDate", StringComparison.OrdinalIgnoreCase) ? "i.document_date" : "i.posting_date";
            var sql = $"""
                select i.id, l.id, i.branch_id, i.party_id, coalesce(p.evidence->>'displayName', p.evidence->>'DisplayName'), i.source_module, i.source_purpose,
                       {dateColumn} as analysis_date, i.currency_code, i.document_type, coalesce(l.sequence,0),
                       l.line_net_total, l.line_gross_total, l.line_tax_total, l.line_discount,
                       l.product_variant_id, i.source_document_id,
                       (select ir.related_invoice_id
                          from business_invoicing.invoice_relationship ir
                         where ir.tenant_id=i.tenant_id and ir.legal_entity_id=i.legal_entity_id
                           and ir.invoice_id=i.id and ir.relationship_type in ('Credits','Debits')
                         order by ir.related_invoice_id
                         limit 1),
                       (select count(*)
                          from business_invoicing.invoice_relationship ir
                         where ir.tenant_id=i.tenant_id and ir.legal_entity_id=i.legal_entity_id
                           and ir.invoice_id=i.id and ir.relationship_type in ('Credits','Debits')),
                       (with recursive lineage(invoice_id, path, cycle) as (
                            select i.id, array[i.id]::uuid[], false
                            union all
                            select relation.related_invoice_id, lineage.path || relation.related_invoice_id,
                                   relation.related_invoice_id = any(lineage.path)
                              from lineage
                              join business_invoicing.invoice_relationship relation
                                on relation.tenant_id=i.tenant_id and relation.legal_entity_id=i.legal_entity_id
                               and relation.invoice_id=lineage.invoice_id
                               and relation.relationship_type in ('Credits','Debits')
                             where not lineage.cycle
                        ), edge_counts as (
                            select lineage.invoice_id, count(relation.related_invoice_id) as edge_count
                              from lineage
                              left join business_invoicing.invoice_relationship relation
                                on relation.tenant_id=i.tenant_id and relation.legal_entity_id=i.legal_entity_id
                               and relation.invoice_id=lineage.invoice_id
                               and relation.relationship_type in ('Credits','Debits')
                             group by lineage.invoice_id
                        )
                        select not exists (select 1 from lineage where cycle)
                           and not exists (select 1 from edge_counts where edge_count > 1)),
                       i.net_total, i.gross_total, i.tax_total, i.discount_total, coalesce(i.rounding_adjustment, 0),
                       coalesce(sum(l.line_net_total) over (partition by i.id), 0),
                       count(l.id) over (partition by i.id), count(l.line_net_total) over (partition by i.id)
                       ,i.source_provenance_state
                from business_invoicing.invoice i
                left join business_invoicing.invoice_line l on l.tenant_id=i.tenant_id and l.legal_entity_id=i.legal_entity_id and l.invoice_id=i.id
                left join business_invoicing.invoice_party_snapshot p on p.tenant_id=i.tenant_id and p.legal_entity_id=i.legal_entity_id and p.invoice_id=i.id
                where i.tenant_id=$1 and i.legal_entity_id=$2 and i.direction='Receivable' and i.lifecycle_state='Finalized'
                  and {dateColumn} between $3 and $4
                  and (i.source_module is null or lower(i.source_module) <> 'pos')
                  and ($5::date is null or ({dateColumn}, i.id, coalesce(l.sequence,0), coalesce(l.id,'00000000-0000-0000-0000-000000000000'::uuid)) > ($5,$6::uuid,$7,$8::uuid))
                  and ($9::uuid is null or i.branch_id=$9)
                order by {dateColumn}, i.id, coalesce(l.sequence,0), coalesce(l.id,'00000000-0000-0000-0000-000000000000'::uuid)
                limit $10
                """;
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(query.LegalEntityId);
            command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate);
            command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.Date);
            command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.InvoiceId);
            command.Parameters.AddWithValue(parsed?.Sequence ?? 0);
            command.Parameters.AddWithValue(parsed is null ? DBNull.Value : parsed.Value.LineId);
            command.Parameters.AddWithValue((object?)query.BranchId ?? DBNull.Value);
            command.Parameters.AddWithValue(query.Limit + 1);
            var facts = new List<CommercialSalesFact>(query.Limit + 1);
            var sourceWarnings = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(linked.Token);
            while (await reader.ReadAsync(linked.Token))
            {
                var invoiceId = reader.GetGuid(0);
                var type = reader.GetString(9);
                var negative = type.Equals("CreditNote", StringComparison.OrdinalIgnoreCase);
                var partyDisplayName = reader.IsDBNull(4) ? null : reader.GetString(4);
                var sourceModule = reader.IsDBNull(5) ? null : reader.GetString(5);
                var purpose = reader.IsDBNull(6) ? null : reader.GetString(6);
                var provenanceState = reader.IsDBNull(28) ? "UnknownLegacyOrigin" : reader.GetString(28);
                var sourceId = reader.IsDBNull(16) ? invoiceId : reader.GetGuid(16);
                var relatedInvoiceId = reader.IsDBNull(17) ? (Guid?)null : reader.GetGuid(17);
                var relatedCount = reader.GetInt64(18);
                var lineageValid = reader.GetBoolean(19);
                Guid? lineId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                var identity = invoiceId;
                var correction = type.Equals("CreditNote", StringComparison.OrdinalIgnoreCase) || type.Equals("DebitNote", StringComparison.OrdinalIgnoreCase);
                var lineAmountAvailable = lineId is null || !reader.IsDBNull(11);
                var headerNet = reader.IsDBNull(20) ? (decimal?)null : reader.GetDecimal(20);
                var declaredRounding = reader.GetDecimal(24);
                var lineNetTotal = reader.GetDecimal(25);
                var lineCount = reader.GetInt64(26);
                var populatedLineCount = reader.GetInt64(27);
                var roundingReconciles = lineCount == 0 || populatedLineCount != lineCount
                    ? lineCount == 0 && headerNet is not null
                    : headerNet is null || headerNet.Value - lineNetTotal == declaredRounding;
                if (!lineAmountAvailable) sourceWarnings.Add("analysis.sales_line_amount_missing");
                if (!roundingReconciles) sourceWarnings.Add("analysis.sales_rounding_reconciliation_unverified");
                if (string.Equals(sourceModule, "direct", StringComparison.OrdinalIgnoreCase) && provenanceState != "ConfirmedDirect") sourceWarnings.Add("analysis.sales_direct_provenance_unverified");
                var sourceComplete = (!correction || relatedCount == 1) && (!correction || lineageValid) && lineAmountAvailable && roundingReconciles;
                if (!sourceComplete) sourceWarnings.Add("analysis.sales_correction_lineage_unverified");
                facts.Add(new(query.LegalEntityId, identity, invoiceId, lineId, Channel(sourceModule, provenanceState), "invoice",
                    $"invoice:{invoiceId:D}", reader.GetFieldValue<DateOnly>(7), reader.GetString(8),
                    Signed(Amount(reader, 11, 20, lineId), negative), Signed(Amount(reader, 12, 21, lineId), negative), Signed(Amount(reader, 13, 22, lineId), negative),
                    Signed(Amount(reader, 14, 23, lineId), negative), negative, reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3),
                    reader.IsDBNull(15) ? null : reader.GetGuid(15), null, null,
                    relatedCount == 1 && relatedInvoiceId is not null ? $"invoice:{relatedInvoiceId:D}" : null, sourceComplete, reader.GetInt32(10), partyDisplayName));
            }
            await reader.CloseAsync();
            var more = facts.Count > query.Limit;
            if (more) facts.RemoveAt(facts.Count - 1);
            var next = more && facts.Count > 0 ? Cursor(facts[^1]) : null;
            return new(facts, next, !more, sourceWarnings.Distinct(StringComparer.Ordinal).ToArray(), SourceWatermark, "Complete", true, false);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true; timeout.Cancel(); timeout.Dispose();
            try { await transaction.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            await transaction.DisposeAsync(); await connection.DisposeAsync();
        }

        private string Cursor(CommercialSalesFact item) => $"{sessionId}|{item.SaleDate:yyyy-MM-dd}|{item.SourceDocumentId:D}|{item.SourceLineSequence}|{item.SourceLineId ?? Guid.Empty:D}";
        private (DateOnly Date, Guid InvoiceId, int Sequence, Guid LineId)? ParseCursor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var p = value.Split('|');
            if (p.Length != 5 || p[0] != sessionId || !DateOnly.TryParseExact(p[1], "yyyy-MM-dd", out var date) || !Guid.TryParse(p[2], out var invoice) || !int.TryParse(p[3], out var sequence) || !Guid.TryParse(p[4], out var line))
                throw new ArgumentException("invoicing.sales_analysis_cursor_invalid");
            return (date, invoice, sequence, line);
        }
        private static decimal Signed(decimal amount, bool negative) => negative ? -Math.Abs(amount) : amount;
        private static decimal Amount(NpgsqlDataReader reader, int lineOrdinal, int headerOrdinal, Guid? lineId)
            => !reader.IsDBNull(lineOrdinal) ? reader.GetDecimal(lineOrdinal) : lineId is null && !reader.IsDBNull(headerOrdinal) ? reader.GetDecimal(headerOrdinal) : 0m;
        private static string Channel(string? source, string provenanceState) => source?.ToLowerInvariant() switch
        {
            "sales" => "Sales",
            "projects" => "Projects",
            "service" => "Service",
            "direct" when provenanceState == "ConfirmedDirect" => "ConfirmedDirect",
            _ => "UnknownLegacyOrigin"
        };

    }

    private sealed record Population(long Documents, long Lines, IReadOnlyDictionary<string, decimal> NetAmounts, string BoundedFingerprint, string? DurableMarker);

    private static async Task<Population> ReadPopulationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, CancellationToken ct)
    {
        var dateColumn = query.DateBasis.Equals("DocumentDate", StringComparison.OrdinalIgnoreCase) ? "i.document_date" : "i.posting_date";
        var sql = $"""
            select i.currency_code, count(distinct i.id), count(*),
                   coalesce(sum(case when i.document_type='CreditNote' then -abs(case when l.id is null then coalesce(i.net_total,0) else coalesce(l.line_net_total,0) end) else case when l.id is null then coalesce(i.net_total,0) else coalesce(l.line_net_total,0) end end),0),
                   max(i.updated_at), max(i.row_version)
              from business_invoicing.invoice i
              left join business_invoicing.invoice_line l on l.tenant_id=i.tenant_id and l.legal_entity_id=i.legal_entity_id and l.invoice_id=i.id
             where i.tenant_id=$1 and i.legal_entity_id=$2 and i.direction='Receivable' and i.lifecycle_state='Finalized'
               and {dateColumn} between $3 and $4
               and (i.source_module is null or lower(i.source_module) <> 'pos')
               and ($5::uuid is null or i.branch_id=$5)
             group by i.currency_code
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(query.LegalEntityId); command.Parameters.AddWithValue(query.FromDate); command.Parameters.AddWithValue(query.ToDate); command.Parameters.AddWithValue((object?)query.BranchId ?? DBNull.Value);
        var documents = 0L; var lines = 0L; var markerParts = new List<string>(); var amounts = new Dictionary<string, decimal>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var currency = reader.GetString(0); documents += reader.GetInt64(1); lines += reader.GetInt64(2); amounts[currency] = reader.GetDecimal(3);
            markerParts.Add($"{currency}:{reader.GetInt64(5)}:{(reader.IsDBNull(4) ? DateTimeOffset.UnixEpoch : reader.GetFieldValue<DateTimeOffset>(4)):O}");
        }
        await reader.CloseAsync();
        var boundedState = $"invoicing-finalized-receivable:v1:{documents}:{lines}:{string.Join(",", markerParts.Order(StringComparer.Ordinal))}:{string.Join(",", amounts.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}:{x.Value.ToString(CultureInfo.InvariantCulture)}"))}";
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(boundedState))).ToLowerInvariant();
        await using var markerCommand = new NpgsqlCommand("select revision from business_invoicing.source_change_marker where tenant_id=$1 and legal_entity_id=$2 and source_code='finalized-receivable'", connection, transaction);
        markerCommand.Parameters.AddWithValue(tenantId.Value); markerCommand.Parameters.AddWithValue(query.LegalEntityId);
        var markerValue = await markerCommand.ExecuteScalarAsync(ct);
        var marker = markerValue is null or DBNull ? null : $"invoicing-finalized-receivable:revision:{Convert.ToInt64(markerValue, CultureInfo.InvariantCulture)}";
        return new Population(documents, lines, amounts, fingerprint, marker);
    }
}
