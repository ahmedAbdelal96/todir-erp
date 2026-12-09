using Xunit;

// Inventory integration fixtures share the canonical Development Seed and perform real mutations.
// Serial execution keeps one fixture from changing the stock baseline of another fixture.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
