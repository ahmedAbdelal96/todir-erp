using System.Collections.Concurrent;
using System.Data;
using Microsoft.Extensions.Logging;
using Modules.Inventory.Repositories;
using Npgsql;
using Shared.Contracts.Analysis;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace Inventory.Tests;

[Collection("inventory-postgres")]
public sealed class InventoryIntelligenceReadPerformanceTests(ITestOutputHelper output)
{
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid LegalEntityId = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");

    [Fact]
    public async Task MovementAggregationIsExecutedOnceForBalanceAndActivityReads()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_INVENTORY_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_INVENTORY_TEST_CONNECTION to a migrated and seeded PostgreSQL database.");
        var logger = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(logger));
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseLoggerFactory(loggerFactory);
        await using var dataSource = builder.Build();
        var source = new InventoryIntelligenceOwnerSource(dataSource);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var query = new InventoryIntelligenceQuery(LegalEntityId, null, null, today, today.AddYears(-10), today, 1, false);

        await using var session = await source.BeginReadSessionAsync(Tenant, query);
        var balancePages = 0;
        string? cursor = null;
        InventoryIntelligencePage page;
        do
        {
            page = await session.ReadPageAsync(cursor);
            balancePages++;
            cursor = page.NextCursor;
        } while (!page.Complete);

        var activityPages = 0;
        string? activityCursor = null;
        InventoryIntelligenceActivityPage activity;
        do
        {
            activity = await session.ReadActivityPageAsync(activityCursor);
            activityPages++;
            activityCursor = activity.NextCursor;
        } while (!activity.Complete);

        var commandLogs = logger.Messages.Where(message => message.Contains("Executing command", StringComparison.OrdinalIgnoreCase)).ToArray();
        var activityAggregateLogs = commandLogs.Count(message => message.Contains("group by m.product_variant_id", StringComparison.OrdinalIgnoreCase));
        var activityPopulationLogs = commandLogs.Count(message => message.Contains("count(distinct m.product_variant_id)", StringComparison.OrdinalIgnoreCase));
        Assert.True(balancePages >= 1);
        Assert.True(activityPages >= 1);
        Assert.Equal(1, activityAggregateLogs);
        Assert.Equal(1, activityPopulationLogs);

        var plan = await ExplainActivityPageAsync(dataSource, query);
        Assert.Contains("Execution Time", plan, StringComparison.OrdinalIgnoreCase);
        output.WriteLine($"Inventory Intelligence read measurement: sourceReadCommands={commandLogs.Length}, balancePages={balancePages}, activityPages={activityPages}, aggregateCommands={activityAggregateLogs}, populationCommands={activityPopulationLogs}.");
        output.WriteLine(plan);
    }

    private static async Task<string> ExplainActivityPageAsync(NpgsqlDataSource dataSource, InventoryIntelligenceQuery query)
    {
        const string sql = """
            explain (analyze, buffers, format text)
            select m.product_variant_id,
                   coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Issue' and m.movement_type='Issue'),0),
                   coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Return' and o.source_module in ('sales','manufacturing')),0),
                   coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Reversal' and original.operation_type='Issue'),0),
                   greatest(0,coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Issue' and m.movement_type='Issue'),0)
                       -coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Return' and o.source_module in ('sales','manufacturing')),0)
                       -coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Reversal' and original.operation_type='Issue'),0)),
                   coalesce(sum(abs(m.signed_base_quantity)) filter(where o.operation_type='Adjustment'),0),
                   count(*) filter(where o.operation_type='Issue' and m.movement_type='Issue'),
                   max(m.operational_date) filter(where o.operation_type='Issue' and m.movement_type='Issue')
            from business_inventory.stock_movement_entry m
            join business_inventory.inventory_operation o on o.tenant_id=m.tenant_id and o.legal_entity_id=m.legal_entity_id and o.id=m.operation_id
            left join business_inventory.inventory_operation original on original.tenant_id=o.tenant_id and original.legal_entity_id=o.legal_entity_id and original.id=o.reversal_of_id
            where m.tenant_id=$1 and m.legal_entity_id=$2 and m.operational_date between $3 and $4
              and ($5::uuid is null or m.warehouse_id=$5)
              and ($6::uuid is null or exists(select 1 from business_inventory.warehouse mw where mw.tenant_id=m.tenant_id and mw.legal_entity_id=m.legal_entity_id and mw.id=m.warehouse_id and mw.branch_id=$6))
              and o.status='Confirmed' and o.operation_type in ('Issue','Return','Adjustment','Reversal')
              and ($7::uuid is null or m.product_variant_id>$7)
            group by m.product_variant_id order by m.product_variant_id limit $8
            """;
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync();
        await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            tenant.Parameters.AddWithValue(Tenant.Value.ToString("D"));
            await tenant.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(Tenant.Value);
        command.Parameters.AddWithValue(query.LegalEntityId);
        command.Parameters.AddWithValue(query.FromDate);
        command.Parameters.AddWithValue(query.ToDate);
        command.Parameters.AddWithValue(query.WarehouseId is { } warehouse ? warehouse : DBNull.Value);
        command.Parameters.AddWithValue(query.BranchId is { } branch ? branch : DBNull.Value);
        command.Parameters.AddWithValue(DBNull.Value);
        command.Parameters.AddWithValue(2);
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<string>();
        while (await reader.ReadAsync()) lines.Add(reader.GetString(0));
        return string.Join(Environment.NewLine, lines);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> messages = new();
        public IReadOnlyCollection<string> Messages => messages.ToArray();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, messages);
        public void Dispose() { }
    }

    private sealed class CapturingLogger(string categoryName, ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) messages.Enqueue($"{categoryName} {eventId.Id} {formatter(state, exception)}");
        }
    }
}
