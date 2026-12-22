using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Core.Services;
using Modules.Compliance.Contracts;
using Shared.Primitives.Identifiers;

namespace Modules.Compliance.Services;

public sealed class CadesBesComplianceDocumentSigner(IPlatformProtectedValueResolver protectedValues) : IComplianceDocumentSigner
{
    private const string SigningCertificateV2Oid = "1.2.840.113549.1.9.16.2.47";
    public bool IsAvailable => true;

    public async Task<byte[]> SignCadesBesAsync(TenantId tenantId, LegalEntityId legalEntityId, ReadOnlyMemory<byte> canonicalDocument,
        string certificateReference, CancellationToken cancellationToken)
    {
        var protectedCertificate = await protectedValues.ResolveAsync(tenantId, legalEntityId, certificateReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(protectedCertificate))
            throw new ComplianceException("compliance.certificate_unavailable", "The protected signing certificate is unavailable.");

        ProtectedCertificateMaterial material;
        try { material = System.Text.Json.JsonSerializer.Deserialize<ProtectedCertificateMaterial>(protectedCertificate, System.Text.Json.JsonSerializerOptions.Web) ?? throw new FormatException(); }
        catch (Exception error) when (error is System.Text.Json.JsonException or FormatException)
        { throw new ComplianceException("compliance.certificate_reference_invalid", "The protected signing certificate reference is invalid."); }

        byte[] encodedCertificate;
        try { encodedCertificate = Convert.FromBase64String(material.PfxBase64); }
        catch (FormatException) { throw new ComplianceException("compliance.certificate_reference_invalid", "The protected signing certificate reference is invalid."); }

        X509Certificate2 certificate;
        try { certificate = X509CertificateLoader.LoadPkcs12(encodedCertificate, material.Password, X509KeyStorageFlags.EphemeralKeySet); }
        finally { CryptographicOperations.ZeroMemory(encodedCertificate); }
        using (certificate)
        {
        if (!certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            throw new ComplianceException("compliance.signing_certificate_unusable", "The signing certificate is not currently usable.");

        var content = new ContentInfo(canonicalDocument.ToArray());
        var signed = new SignedCms(content, detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate)
        {
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1", "sha256"),
            IncludeOption = X509IncludeOption.EndCertOnly
        };
        signer.SignedAttributes.Add(new Pkcs9AttributeObject(new Oid(SigningCertificateV2Oid), EncodeSigningCertificateV2(certificate)));
        signed.ComputeSignature(signer, silent: true);
            return signed.Encode();
        }
    }

    private static byte[] EncodeSigningCertificateV2(X509Certificate2 certificate)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.PushSequence();
        writer.PushSequence();
        writer.PushSequence();
        writer.WriteOctetString(SHA256.HashData(certificate.RawData));
        writer.PopSequence();
        writer.PopSequence();
        writer.PopSequence();
        return writer.Encode();
    }

    private sealed record ProtectedCertificateMaterial(string PfxBase64, string? Password);
}
