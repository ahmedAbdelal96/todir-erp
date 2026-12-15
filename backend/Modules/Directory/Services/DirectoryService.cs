using Modules.Directory.DTOs;
using Modules.Directory.Entities;
using Shared.Primitives.Identifiers;

namespace Modules.Directory.Services;

public sealed class DirectoryService(Repositories.DirectoryRepository repository, Repositories.DirectoryAdvancedRepository? advanced = null)
{
    public Task<Shared.Contracts.Directory.DirectoryPartyReferencePage> SearchActivePartiesAsync(TenantId tenant, Guid legalEntityId,
        string? role, string? search, int page, int pageSize, CancellationToken ct)
        => repository.SearchActivePartiesAsync(tenant, legalEntityId, role, search, page, pageSize, ct);
    public Task<bool> HasActiveRoleAsync(TenantId tenantId, Guid partyId, Guid legalEntityId, string roleCode, CancellationToken cancellationToken) => Advanced.HasActiveRoleAsync(tenantId, partyId, legalEntityId, roleCode, cancellationToken);
    public Task<IReadOnlySet<Guid>> FindActivePartiesAsync(TenantId tenantId, IReadOnlyCollection<Guid> partyIds, Guid? legalEntityId, CancellationToken cancellationToken) => repository.FindActivePartiesAsync(tenantId, partyIds, legalEntityId, cancellationToken);
    public Task<IReadOnlyDictionary<Guid, string>> ReadVisiblePartyDisplayNamesAsync(TenantId tenantId, IReadOnlyCollection<Guid> partyIds, Guid legalEntityId, CancellationToken cancellationToken) => repository.ReadVisiblePartyDisplayNamesAsync(tenantId, partyIds, legalEntityId, cancellationToken);
    public Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> ResolveExternalPartyReferencesAsync(TenantId tenantId, IReadOnlyCollection<string> references, Guid? legalEntityId, CancellationToken cancellationToken) => repository.ResolveExternalPartyReferencesAsync(tenantId, references, legalEntityId, cancellationToken);
    public Task<IReadOnlyDictionary<Guid, string>> FindStablePartyReferencesAsync(TenantId tenantId, IReadOnlyCollection<Guid> partyIds, Guid? legalEntityId, CancellationToken cancellationToken) => repository.FindStablePartyReferencesAsync(tenantId, partyIds, legalEntityId, cancellationToken);
    public Task<PartyDetails> CreateAsync(TenantId tenantId, Guid actorId, Guid membershipId, CreatePartyRequest request, Guid correlationId, string? traceParent, bool allowDuplicate, CancellationToken cancellationToken) => repository.CreateAsync(tenantId, actorId, membershipId, request, correlationId, traceParent, allowDuplicate, cancellationToken);
    public Task<PartyDetails> CreateAsync(TenantId tenantId, Guid actorId, Guid membershipId, CreatePartyRequest request, Guid correlationId, string? traceParent, bool allowDuplicate, string? idempotencyKey, CancellationToken cancellationToken) => repository.CreateAsync(tenantId, actorId, membershipId, request, correlationId, traceParent, allowDuplicate, idempotencyKey, cancellationToken);
    public Task<PartyDetails> UpdateAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, UpdatePartyRequest request, Guid correlationId, string? traceParent, CancellationToken cancellationToken) => repository.UpdateAsync(tenantId, actorId, membershipId, partyId, request, correlationId, traceParent, cancellationToken);
    public Task<PartyDetails> ChangeStatusAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, bool restore, long version, Guid correlationId, string? traceParent, CancellationToken cancellationToken) => repository.ChangeStatusAsync(tenantId, actorId, membershipId, partyId, restore, version, correlationId, traceParent, cancellationToken);
    public Task<PartyDetails> AddRoleAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, AddRoleRequest request, Guid correlationId, string? traceParent, CancellationToken cancellationToken) => repository.AddRoleAsync(tenantId, actorId, membershipId, partyId, request, correlationId, traceParent, cancellationToken);
    public Task<PartyDetails> AddIdentifierAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, IdentifierInput input, Guid correlationId, CancellationToken cancellationToken) => repository.AddIdentifierAsync(tenantId, actorId, membershipId, partyId, input, correlationId, cancellationToken);
    public Task<PartyDetails> AddContactPointAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, ContactPointInput input, Guid correlationId, CancellationToken cancellationToken) => repository.AddContactPointAsync(tenantId, actorId, membershipId, partyId, input, correlationId, cancellationToken);
    public Task<PartyDetails> AddAddressAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, AddressInput input, Guid correlationId, CancellationToken cancellationToken) => repository.AddAddressAsync(tenantId, actorId, membershipId, partyId, input, correlationId, cancellationToken);
    public Task<PartyDetails> DisableRoleAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, PartyRoleCode role, Guid correlationId, CancellationToken cancellationToken) => repository.DisableRoleAsync(tenantId, actorId, membershipId, partyId, role, correlationId, cancellationToken);
    public Task<PagedParties> ListAsync(TenantId tenantId, string? search, PartyType? partyType, PartyRoleCode? role, PartyStatus? status, int page, int pageSize, CancellationToken cancellationToken) => repository.ListAsync(tenantId, search, partyType, role, status, page, pageSize, cancellationToken);
    public Task<PartyDetails?> GetAsync(TenantId tenantId, Guid partyId, bool includeIdentifiers, CancellationToken cancellationToken) => repository.GetAsync(tenantId, partyId, includeIdentifiers, cancellationToken);
    public Task<IReadOnlyList<DuplicateCandidateDto>> DuplicatesAsync(TenantId tenantId, Guid partyId, CancellationToken cancellationToken) => repository.DuplicatesAsync(tenantId, partyId, cancellationToken);
    public Task<PartyReadinessDto?> ReadinessAsync(TenantId tenantId, Guid partyId, CancellationToken cancellationToken) => repository.ReadinessAsync(tenantId, partyId, cancellationToken);
    public Task<PartyDetails?> GetVisibleAsync(TenantId tenantId, Guid partyId, Guid? legalEntityId, CancellationToken cancellationToken) => Advanced.GetVisibleAsync(tenantId, partyId, legalEntityId, cancellationToken);
    public async Task<Shared.Contracts.Directory.InvoicePartySnapshotContract?> ReadInvoiceSnapshotAsync(TenantId tenantId, Guid partyId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        var party = await GetVisibleAsync(tenantId, partyId, legalEntityId, cancellationToken);
        if (party is null || party.Status != PartyStatus.Active) return null;
        var taxIdentifiers = party.Identifiers
            .Where(identifier => identifier.Type.Contains("tax", StringComparison.OrdinalIgnoreCase)
                || identifier.Type.Contains("vat", StringComparison.OrdinalIgnoreCase)
                || identifier.Type.Contains("tin", StringComparison.OrdinalIgnoreCase)
                || identifier.Type.Contains("registration", StringComparison.OrdinalIgnoreCase))
            .Select(identifier => new Shared.Contracts.Directory.InvoicePartyIdentifierContract(identifier.Type, identifier.Value, identifier.CountryCode, identifier.Authority))
            .ToArray();
        var addresses = party.Addresses.Select(address => new Shared.Contracts.Directory.InvoicePartyAddressContract(
            address.Id, address.Usage, address.CountryCode, address.City, address.Region, address.PostalCode, address.Line1, address.Line2, address.IsDefault)).ToArray();
        return new(party.Id, party.DisplayName, party.LegalName, party.TradeName, party.CountryCode, taxIdentifiers, addresses,
            party.Roles.Where(role => role.Status == "Active").Select(role => role.Code.ToString()).ToArray());
    }
    public Task<PagedParties> ListVisibleAsync(TenantId tenantId, string? search, PartyType? partyType, PartyRoleCode? role, PartyStatus? status, Guid? legalEntityId, int page, int pageSize, CancellationToken cancellationToken) => Advanced.ListVisibleAsync(tenantId, search, partyType, role, status, legalEntityId, page, pageSize, cancellationToken);
    public Task<PartyDetails> AddContactPersonAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, ContactPersonInput input, ContactPersonLinkInput link, Guid correlationId, CancellationToken cancellationToken) => Advanced.AddContactPersonAsync(tenantId, actorId, membershipId, partyId, input, link, correlationId, cancellationToken);
    public Task<PartyDetails> AddAliasAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, AliasInput input, Guid correlationId, CancellationToken cancellationToken) => Advanced.AddAliasAsync(tenantId, actorId, membershipId, partyId, input, correlationId, cancellationToken);
    public Task<PartyDetails> SetVisibilityAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid partyId, VisibilityInput input, Guid correlationId, CancellationToken cancellationToken) => Advanced.SetVisibilityAsync(tenantId, actorId, membershipId, partyId, input, correlationId, cancellationToken);
    public Task<DirectoryMergeResult> MergeAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid sourcePartyId, MergePartyRequest request, Guid correlationId, CancellationToken cancellationToken) => Advanced.MergeAsync(tenantId, actorId, membershipId, sourcePartyId, request, correlationId, cancellationToken);
    public Task<PartyReadinessDto?> ReadinessFrameworkAsync(TenantId tenantId, Guid partyId, CancellationToken cancellationToken) => Advanced.ReadinessAsync(tenantId, partyId, cancellationToken);
    public Task<IReadOnlyList<AuditEntryDto>> AuditAsync(TenantId tenantId, Guid partyId, CancellationToken cancellationToken) => Advanced.AuditAsync(tenantId, partyId, cancellationToken);
    public Task<string> ExportCsvAsync(TenantId tenantId, string? search, bool includeArchived, Guid? legalEntityId, CancellationToken cancellationToken) => Advanced.ExportCsvAsync(tenantId, search, includeArchived, legalEntityId, cancellationToken);
    public Task<DirectoryImportResult> ImportAsync(TenantId tenantId, Guid actorId, Guid membershipId, DirectoryImportRequest request, string idempotencyKey, Guid correlationId, CancellationToken cancellationToken) => Advanced.ImportAsync(tenantId, actorId, membershipId, request, idempotencyKey, correlationId, cancellationToken);

    private Repositories.DirectoryAdvancedRepository Advanced => advanced ?? throw new InvalidOperationException("Directory advanced capabilities require the registered advanced repository.");
}
