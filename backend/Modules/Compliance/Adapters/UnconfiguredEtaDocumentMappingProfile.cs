using System.Text.Json;
using Modules.Compliance.Contracts;
using Shared.Contracts.Invoicing;

namespace Modules.Compliance.Adapters;

public sealed class UnconfiguredEtaDocumentMappingProfile : IEtaDocumentMappingProfile
{
    public string Version => "unconfigured";
    public bool IsStatutorilyApproved => false;

    public EtaDocumentMappingResult Map(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId)
    {
        var fixture = new
        {
            documentType = snapshot.DocumentType,
            internalId = snapshot.DocumentNumber,
            date = snapshot.DocumentDate,
            currency = snapshot.CurrencyCode,
            net = snapshot.NetAmount,
            tax = snapshot.TaxAmount,
            gross = snapshot.GrossAmount,
            correctionSourceId = snapshot.CorrectionSourceInvoiceId,
            correctionExternalDocumentId
        };
        return new(JsonSerializer.Serialize(fixture), []);
    }
}
