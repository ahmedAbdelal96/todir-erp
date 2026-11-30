using System.Data;
using Npgsql;
using Shared.Contracts.Directory;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;

namespace Modules.Subledger.Repositories;

/// <summary>Read-only owner capability for bounded, source-consistent Collections Hygiene extraction.</summary>
public sealed class SubledgerCollectionsAnalysisSource(NpgsqlDataSource dataSource, IDirectoryCapabilities directory) : ICollectionsAnalysisReadCapability
{
    private static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(30);

    public async Task<ICollectionsAnalysisReadSession> BeginReadSessionAsync(
        TenantId tenantId,
        CollectionsAnalysisQuery query,
        CancellationToken cancellationToken = default)
    {
        ValidateQuery(query);
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            try
            {
                await using (var readOnly = new NpgsqlCommand("set transaction read only", connection, transaction))
                    await readOnly.ExecuteNonQueryAsync(cancellationToken);

                await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
                {
                    scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
                    await scope.ExecuteNonQueryAsync(cancellationToken);
                }

                await using var snapshot = new NpgsqlCommand("select txid_current_snapshot()::text", connection, transaction);
                var snapshotId = (string?)await snapshot.ExecuteScalarAsync(cancellationToken)
                    ?? throw new InvalidOperationException("subledger.collections_analysis_snapshot_unavailable");
                var sourceWatermark = $"subledger-party-open-item:snapshot:{snapshotId}";
                return new SnapshotReadSession(connection, transaction, directory, tenantId, query, snapshotId, sourceWatermark, SnapshotLifetime);
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static void ValidateQuery(CollectionsAnalysisQuery query)
    {
        if (query.Limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(query));
        if (query.BranchId is not null) throw new InvalidOperationException("subledger.collections_analysis_branch_unsupported");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (query.AsOfDate is { } asOf && asOf != today) throw new InvalidOperationException("subledger.collections_analysis_historical_cutoff_unsupported");
    }

    private sealed class SnapshotReadSession : ICollectionsAnalysisReadSession
    {
        private readonly NpgsqlConnection connection;
        private readonly NpgsqlTransaction transaction;
        private readonly IDirectoryCapabilities directory;
        private readonly TenantId tenantId;
        private readonly CollectionsAnalysisQuery query;
        private readonly CancellationTokenSource lifetime;
        private bool disposed;

        public SnapshotReadSession(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            IDirectoryCapabilities directory,
            TenantId tenantId,
            CollectionsAnalysisQuery query,
            string sourceSnapshotId,
            string sourceWatermark,
            TimeSpan snapshotLifetime)
        {
            this.connection = connection;
            this.transaction = transaction;
            this.directory = directory;
            this.tenantId = tenantId;
            this.query = query with { PartyIds = query.PartyIds?.Distinct().ToArray() };
            SourceSnapshotId = sourceSnapshotId;
            SourceWatermark = sourceWatermark;
            lifetime = new CancellationTokenSource(snapshotLifetime);
        }

        public string SourceSnapshotId { get; }
        public string SourceWatermark { get; }

        public async Task<CollectionsAnalysisPage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            try
            {
                var parsedCursor = ParseCursor(cursor);
                const string sql = """
                    select id, party_id, source_type, source_reference, source_display_number,
                           document_date, posting_date, due_date, transaction_currency,
                           original_transaction_amount, settled_transaction_amount, open_transaction_amount,
                           base_currency, original_base_amount, settled_base_carrying_amount,
                           open_base_carrying_amount, status, polarity, source_version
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
                command.Parameters.AddWithValue(parsedCursor is null ? DBNull.Value : parsedCursor.Value.DueDate.ToDateTime(TimeOnly.MinValue));
                command.Parameters.AddWithValue(parsedCursor is null ? DBNull.Value : parsedCursor.Value.Id);
                command.Parameters.AddWithValue(query.PartyIds is { Count: > 0 } ids ? ids.ToArray() : DBNull.Value);
                command.Parameters.AddWithValue(query.Limit + 1);

                var facts = new List<CollectionsAnalysisFact>(query.Limit + 1);
                await using var reader = await command.ExecuteReaderAsync(linked.Token);
                while (await reader.ReadAsync(linked.Token))
                {
                    facts.Add(new(
                        query.LegalEntityId, reader.GetGuid(1), reader.GetGuid(0), reader.GetString(2), reader.GetString(3),
                        reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetFieldValue<DateOnly>(5), reader.GetFieldValue<DateOnly>(6),
                        reader.GetFieldValue<DateOnly>(7), reader.GetString(8), reader.GetDecimal(9), reader.GetDecimal(10), reader.GetDecimal(11),
                        reader.GetString(12), reader.GetDecimal(13), reader.GetDecimal(14), reader.GetDecimal(15), reader.GetString(16),
                        reader.GetInt64(18), reader.GetString(17)));
                }
                await reader.CloseAsync();

                var hasMore = facts.Count > query.Limit;
                if (hasMore) facts.RemoveAt(facts.Count - 1);
                var next = hasMore && facts.Count > 0 ? $"{facts[^1].DueDate:yyyy-MM-dd}|{facts[^1].SourceItemId:D}" : null;
                return new(facts, next, !hasMore, [], SourceWatermark);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("subledger.collections_analysis_snapshot_timeout");
            }
        }

        public async Task<CollectionsAnalysisPartyIdentityRead> ReadVisiblePartyDisplayNamesAsync(
            IReadOnlyCollection<Guid> partyIds,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            try
            {
                var result = new Dictionary<Guid, string>();
                foreach (var batch in partyIds.Distinct().Chunk(500))
                {
                    var names = await directory.ReadVisiblePartyDisplayNamesAsync(tenantId, batch, query.LegalEntityId, linked.Token);
                    foreach (var pair in names) result[pair.Key] = pair.Value;
                }
                return new(result, DateTimeOffset.UtcNow);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("subledger.collections_analysis_snapshot_timeout");
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            lifetime.Dispose();
            try { await transaction.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
        }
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
