using System.Collections.Concurrent;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.Messaging;

public interface IInboxStore
{
    Task<bool> TryBeginAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default);
    Task AbandonAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default);
    Task MarkProcessedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default);
    Task<long?> TryBeginFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default);
    Task<InboxClaimResult> TryClaimFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default);
    Task<bool> AbandonFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default);
    Task<bool> MarkProcessedFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default);
}

public enum InboxClaimStatus { Acquired, AlreadyProcessed, LeaseHeld }

public sealed record InboxClaimResult(InboxClaimStatus Status, long? Generation = null);

public sealed class InboxLeaseHeldException(string consumerEndpoint, Guid messageId)
    : Exception($"Inbox message {messageId:D} for {consumerEndpoint} is currently leased.");

public sealed class InMemoryInboxStore(TimeProvider? timeProvider = null, TimeSpan? leaseDuration = null) : IInboxStore
{
    private readonly ConcurrentDictionary<(string Endpoint, Guid MessageId), InboxState> messages = new();
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly TimeSpan lease = leaseDuration ?? TimeSpan.FromMinutes(5);

    public async Task<bool> TryBeginAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
        => await TryBeginFencedAsync(consumerEndpoint, messageId, tenantId, cancellationToken) is not null;

    public Task<long?> TryBeginFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
        => ClaimGeneration(TryClaimFencedAsync(consumerEndpoint, messageId, tenantId, cancellationToken));

    private static async Task<long?> ClaimGeneration(Task<InboxClaimResult> claim)
    {
        var result = await claim;
        return result.Status == InboxClaimStatus.Acquired ? result.Generation : null;
    }

    public Task<InboxClaimResult> TryClaimFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (consumerEndpoint, messageId);
        var now = clock.GetUtcNow();
        var candidate = new InboxState(tenantId, now.Add(lease), false, 1);
        if (messages.TryAdd(key, candidate)) return Task.FromResult(new InboxClaimResult(InboxClaimStatus.Acquired, candidate.Generation));
        while (messages.TryGetValue(key, out var current))
        {
            if (current.TenantId != tenantId || current.Processed) return Task.FromResult(new InboxClaimResult(InboxClaimStatus.AlreadyProcessed));
            if (current.LeaseUntil > now) return Task.FromResult(new InboxClaimResult(InboxClaimStatus.LeaseHeld));
            candidate = new InboxState(tenantId, now.Add(lease), false, checked(current.Generation + 1));
            if (messages.TryUpdate(key, candidate, current)) return Task.FromResult(new InboxClaimResult(InboxClaimStatus.Acquired, candidate.Generation));
        }
        return Task.FromResult(new InboxClaimResult(InboxClaimStatus.LeaseHeld));
    }

    public Task MarkProcessedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (consumerEndpoint, messageId);
        while (messages.TryGetValue(key, out var current))
        {
            if (current.TenantId != tenantId || current.Processed) return Task.CompletedTask;
            if (messages.TryUpdate(key, current with { Processed = true }, current)) return Task.CompletedTask;
        }
        return Task.CompletedTask;
    }

    public Task<bool> MarkProcessedFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (consumerEndpoint, messageId);
        var now = clock.GetUtcNow();
        while (messages.TryGetValue(key, out var current))
        {
            if (current.TenantId != tenantId || current.Processed || current.Generation != generation || current.LeaseUntil <= now)
                return Task.FromResult(false);
            if (messages.TryUpdate(key, current with { Processed = true, LeaseUntil = DateTimeOffset.MinValue }, current))
                return Task.FromResult(true);
        }
        return Task.FromResult(false);
    }

    public Task AbandonAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (consumerEndpoint, messageId);
        while (messages.TryGetValue(key, out var current))
        {
            if (current.TenantId != tenantId || current.Processed) return Task.CompletedTask;
            if (messages.TryUpdate(key, current with { LeaseUntil = DateTimeOffset.MinValue }, current)) return Task.CompletedTask;
        }
        return Task.CompletedTask;
    }

    public Task<bool> AbandonFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = (consumerEndpoint, messageId);
        while (messages.TryGetValue(key, out var current))
        {
            if (current.TenantId != tenantId || current.Processed || current.Generation != generation) return Task.FromResult(false);
            if (messages.TryUpdate(key, current with { LeaseUntil = DateTimeOffset.MinValue }, current)) return Task.FromResult(true);
        }
        return Task.FromResult(false);
    }

    private sealed record InboxState(TenantId TenantId, DateTimeOffset LeaseUntil, bool Processed, long Generation);
}

public sealed class NpgsqlInboxStore(NpgsqlDataSource dataSource) : IInboxStore
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    public async Task<bool> TryBeginAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
        => await TryBeginFencedAsync(consumerEndpoint, messageId, tenantId, cancellationToken) is not null;

    public async Task<long?> TryBeginFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        var result = await TryClaimFencedAsync(consumerEndpoint, messageId, tenantId, cancellationToken);
        return result.Status == InboxClaimStatus.Acquired ? result.Generation : null;
    }

    public async Task<InboxClaimResult> TryClaimFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("insert into platform.inbox_message (consumer_endpoint, message_id, tenant_id, received_at, lease_until, attempts) values ($1, $2, $3, now(), now() + $4, 1) on conflict (consumer_endpoint, message_id) do update set received_at = now(), lease_until = now() + $4, attempts = platform.inbox_message.attempts + 1 where platform.inbox_message.processed_at is null and (platform.inbox_message.lease_until is null or platform.inbox_message.lease_until <= now()) returning attempts", connection, transaction);
        command.Parameters.AddWithValue(consumerEndpoint); command.Parameters.AddWithValue(messageId); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(LeaseDuration);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        if (result is not null and not DBNull)
        {
            var generation = Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
            await transaction.CommitAsync(cancellationToken);
            return new InboxClaimResult(InboxClaimStatus.Acquired, generation);
        }
        await using var stateCommand = new NpgsqlCommand("select processed_at is not null, lease_until > now() from platform.inbox_message where consumer_endpoint=$1 and message_id=$2 and tenant_id=$3", connection, transaction);
        stateCommand.Parameters.AddWithValue(consumerEndpoint); stateCommand.Parameters.AddWithValue(messageId); stateCommand.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await stateCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new InvalidOperationException("platform.inbox_claim_state_unavailable");
        var processed = reader.GetBoolean(0);
        var leaseActive = !await reader.IsDBNullAsync(1, cancellationToken) && reader.GetBoolean(1);
        await reader.CloseAsync();
        await transaction.CommitAsync(cancellationToken);
        return processed
            ? new InboxClaimResult(InboxClaimStatus.AlreadyProcessed)
            : leaseActive
                ? new InboxClaimResult(InboxClaimStatus.LeaseHeld)
                : throw new InvalidOperationException("platform.inbox_claim_state_unavailable");
    }

    public async Task MarkProcessedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.inbox_message set processed_at = now(), lease_until = null where consumer_endpoint = $1 and message_id = $2 and tenant_id = $3 and processed_at is null", connection, transaction);
        command.Parameters.AddWithValue(consumerEndpoint); command.Parameters.AddWithValue(messageId); command.Parameters.AddWithValue(tenantId.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> MarkProcessedFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.inbox_message set processed_at=now(),lease_until=null where consumer_endpoint=$1 and message_id=$2 and tenant_id=$3 and attempts=$4 and processed_at is null and lease_until>now() returning 1", connection, transaction);
        command.Parameters.AddWithValue(consumerEndpoint); command.Parameters.AddWithValue(messageId); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(generation);
        var updated = await command.ExecuteScalarAsync(cancellationToken) is not null;
        await transaction.CommitAsync(cancellationToken);
        return updated;
    }

    public async Task AbandonAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.inbox_message set lease_until=null where consumer_endpoint=$1 and message_id=$2 and tenant_id=$3 and processed_at is null", connection, transaction);
        command.Parameters.AddWithValue(consumerEndpoint); command.Parameters.AddWithValue(messageId); command.Parameters.AddWithValue(tenantId.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> AbandonFencedAsync(string consumerEndpoint, Guid messageId, TenantId tenantId, long generation, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("update platform.inbox_message set lease_until=null where consumer_endpoint=$1 and message_id=$2 and tenant_id=$3 and attempts=$4 and processed_at is null returning 1", connection, transaction);
        command.Parameters.AddWithValue(consumerEndpoint); command.Parameters.AddWithValue(messageId); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(generation);
        var updated = await command.ExecuteScalarAsync(cancellationToken) is not null;
        await transaction.CommitAsync(cancellationToken);
        return updated;
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id', $1, true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
