using System.Data;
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
        if (query.LegalEntityId == Guid.Empty || query.FromDate > query.ToDate || query.Limit is < 1 or > 500)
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
            return new Session(connection, transaction, tenantId, query, id, SnapshotLifetime);
        }
        catch
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CommercialSalesAnalysisQuery query, string snapshot, TimeSpan lifetime) : ICommercialSalesAnalysisReadSession
    {
        private readonly CancellationTokenSource timeout = new(lifetime);
        private bool disposed;
        public string SourceSnapshotId => snapshot;
        public string SourceWatermark => $"invoicing-finalized-receivable:snapshot:{snapshot}";

        public async Task<CommercialSalesPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            var parsed = ParseCursor(cursor);
            const string sql = """
                select i.id, l.id, i.branch_id, i.party_id, i.source_module, i.source_purpose,
                       i.document_date, i.posting_date, i.currency_code, i.document_type,
                       coalesce(l.line_net_total, i.net_total, 0), coalesce(l.line_gross_total, i.gross_total, 0),
                       coalesce(l.line_tax_total, i.tax_total, 0), coalesce(l.line_discount, i.discount_total, 0),
                       l.product_variant_id, i.source_document_id,
                       (select ir.related_invoice_id
                          from business_invoicing.invoice_relationship ir
                         where ir.tenant_id=i.tenant_id and ir.legal_entity_id=i.legal_entity_id
                           and ir.invoice_id=i.id and ir.relationship_type in ('Credits','Debits')
                         order by ir.related_invoice_id
                         limit 1)
                from business_invoicing.invoice i
                left join business_invoicing.invoice_line l on l.tenant_id=i.tenant_id and l.legal_entity_id=i.legal_entity_id and l.invoice_id=i.id
                where i.tenant_id=$1 and i.legal_entity_id=$2 and i.direction='Receivable' and i.lifecycle_state='Finalized'
                  and i.posting_date between $3 and $4
                  and (i.source_module is null or i.source_module in ('sales','projects','service'))
                  and (i.source_module is null or i.source_module <> 'pos')
                  and ($5::date is null or (i.posting_date, i.id, coalesce(l.sequence,0), coalesce(l.id,'00000000-0000-0000-0000-000000000000'::uuid)) > ($5,$6::uuid,$7,$8::uuid))
                  and ($9::uuid is null or i.branch_id=$9)
                order by i.posting_date, i.id, coalesce(l.sequence,0), l.id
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
            await using var reader = await command.ExecuteReaderAsync(linked.Token);
            while (await reader.ReadAsync(linked.Token))
            {
                var invoiceId = reader.GetGuid(0);
                var type = reader.GetString(9);
                var negative = type.Equals("CreditNote", StringComparison.OrdinalIgnoreCase);
                var sourceModule = reader.IsDBNull(4) ? null : reader.GetString(4);
                var purpose = reader.IsDBNull(5) ? null : reader.GetString(5);
                var sourceId = reader.IsDBNull(15) ? invoiceId : reader.GetGuid(15);
                var relatedInvoiceId = reader.IsDBNull(16) ? (Guid?)null : reader.GetGuid(16);
                Guid? lineId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                var identity = invoiceId;
                facts.Add(new(query.LegalEntityId, identity, invoiceId, lineId, Channel(sourceModule), "invoice",
                    $"invoice:{invoiceId:D}", reader.GetFieldValue<DateOnly>(7), reader.GetString(8),
                    Signed(reader.GetDecimal(10), negative), Signed(reader.GetDecimal(11), negative), Signed(reader.GetDecimal(12), negative),
                    reader.GetDecimal(13), negative, reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3),
                    reader.IsDBNull(14) ? null : reader.GetGuid(14), null, null,
                    relatedInvoiceId is null ? null : $"invoice:{relatedInvoiceId:D}", true));
            }
            await reader.CloseAsync();
            var more = facts.Count > query.Limit;
            if (more) facts.RemoveAt(facts.Count - 1);
            var next = more && facts.Count > 0 ? Cursor(facts[^1]) : null;
            return new(facts, next, !more, [], SourceWatermark);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true; timeout.Cancel(); timeout.Dispose();
            try { await transaction.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            await transaction.DisposeAsync(); await connection.DisposeAsync();
        }

        private static string Cursor(CommercialSalesFact item) => $"{item.SaleDate:yyyy-MM-dd}|{item.SourceDocumentId:D}|0|{item.SourceLineId ?? Guid.Empty:D}";
        private static (DateOnly Date, Guid InvoiceId, int Sequence, Guid LineId)? ParseCursor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var p = value.Split('|');
            if (p.Length != 4 || !DateOnly.TryParseExact(p[0], "yyyy-MM-dd", out var date) || !Guid.TryParse(p[1], out var invoice) || !int.TryParse(p[2], out var sequence) || !Guid.TryParse(p[3], out var line))
                throw new ArgumentException("invoicing.sales_analysis_cursor_invalid");
            return (date, invoice, sequence, line);
        }
        private static decimal Signed(decimal amount, bool negative) => negative ? -Math.Abs(amount) : amount;
        private static string Channel(string? source) => source?.ToLowerInvariant() switch
        {
            "sales" => "Sales",
            "projects" => "Projects",
            "service" => "Service",
            "direct" => "ConfirmedDirect",
            _ => "UnknownLegacyOrigin"
        };
    }
}
