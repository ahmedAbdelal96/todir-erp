namespace Shared.Contracts.SetupReadiness;

public sealed record OwnerSetupReadiness(string Owner, string Capability, Guid LegalEntityId, bool Ready,
    int ConfiguredRecordCount, IReadOnlyList<string> Missing);
