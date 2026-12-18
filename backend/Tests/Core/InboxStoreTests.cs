using Core.Messaging;
using Shared.Primitives.Identifiers;
using Xunit;

namespace CoreTests;

public sealed class InboxStoreTests
{
    [Fact]
    public async Task AbandonedMessageCanBeRetriedButProcessedMessageCannot()
    {
        var store = new InMemoryInboxStore();
        var tenantId = new TenantId(Guid.CreateVersion7());
        var messageId = Guid.CreateVersion7();

        Assert.True(await store.TryBeginAsync("catalog-import-worker", messageId, tenantId));
        Assert.False(await store.TryBeginAsync("catalog-import-worker", messageId, tenantId));
        await store.AbandonAsync("catalog-import-worker", messageId, tenantId);
        Assert.True(await store.TryBeginAsync("catalog-import-worker", messageId, tenantId));
        await store.MarkProcessedAsync("catalog-import-worker", messageId, tenantId);
        await store.AbandonAsync("catalog-import-worker", messageId, tenantId);
        Assert.False(await store.TryBeginAsync("catalog-import-worker", messageId, tenantId));
    }

    [Fact]
    public async Task ExpiredClaimCannotCompleteOrAbandonItsReplacement()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryInboxStore(clock, TimeSpan.FromMinutes(5));
        var tenantId = new TenantId(Guid.CreateVersion7());
        var messageId = Guid.CreateVersion7();

        var first = await store.TryBeginFencedAsync("notification-worker", messageId, tenantId);
        Assert.NotNull(first);
        clock.Advance(TimeSpan.FromMinutes(6));
        var replacement = await store.TryBeginFencedAsync("notification-worker", messageId, tenantId);
        Assert.NotNull(replacement);
        Assert.True(replacement > first);

        Assert.False(await store.MarkProcessedFencedAsync("notification-worker", messageId, tenantId, first!.Value));
        Assert.False(await store.AbandonFencedAsync("notification-worker", messageId, tenantId, first.Value));
        Assert.Null(await store.TryBeginFencedAsync("notification-worker", messageId, tenantId));
        Assert.True(await store.MarkProcessedFencedAsync("notification-worker", messageId, tenantId, replacement!.Value));
        Assert.Null(await store.TryBeginFencedAsync("notification-worker", messageId, tenantId));
    }

    [Fact]
    public async Task DetailedClaimDistinguishesBusyLeaseFromCompletedMessageAndRecoversExpiredLease()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryInboxStore(clock, TimeSpan.FromMinutes(5));
        var tenantId = new TenantId(Guid.CreateVersion7());
        var messageId = Guid.CreateVersion7();

        var first = await store.TryClaimFencedAsync("notification-worker", messageId, tenantId);
        Assert.Equal(InboxClaimStatus.Acquired, first.Status);
        Assert.NotNull(first.Generation);
        Assert.Equal(InboxClaimStatus.LeaseHeld,
            (await store.TryClaimFencedAsync("notification-worker", messageId, tenantId)).Status);

        clock.Advance(TimeSpan.FromMinutes(6));
        var recovered = await store.TryClaimFencedAsync("notification-worker", messageId, tenantId);
        Assert.Equal(InboxClaimStatus.Acquired, recovered.Status);
        Assert.True(recovered.Generation > first.Generation);
        Assert.True(await store.MarkProcessedFencedAsync("notification-worker", messageId, tenantId, recovered.Generation!.Value));
        Assert.Equal(InboxClaimStatus.AlreadyProcessed,
            (await store.TryClaimFencedAsync("notification-worker", messageId, tenantId)).Status);
    }

    private sealed class ManualTimeProvider(DateTimeOffset current) : TimeProvider
    {
        private DateTimeOffset now = current;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now = now.Add(duration);
    }
}
