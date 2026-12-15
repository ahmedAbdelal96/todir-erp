using Npgsql;
using Shared.Primitives.Identifiers;
using static Modules.Construction.ConstructionStore;

namespace Modules.Construction;

public sealed partial class ConstructionWorkspaceService
{
    private static async Task ValidateAdjustmentsAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid entity,
        Guid project, Guid contract, string currency, IReadOnlyList<CertificateAdjustment> adjustments, decimal gross,
        Guid? correctionOf, CancellationToken ct)
    {
        decimal Total(string kind) => adjustments.Where(a => a.Kind == kind).Sum(a => a.Amount);
        var retention = Total("Retention");
        var release = Total("RetentionRelease");
        var recovery = Total("AdvanceRecovery");
        Require(retention <= gross, "retention_exceeds_work");
        if (release == 0 && recovery == 0) return;

        await using var command = Command(c, t, """
            select
              coalesce(sum(case when a.kind='Retention' then a.amount when a.kind='RetentionRelease' then -a.amount else 0 end),0),
              coalesce(sum(case when a.kind='AdvanceRecovery' then a.amount else 0 end),0),
              (select coalesce(sum(x.amount),0) from business_construction.funding_allocation x
                join business_construction.funding f on f.tenant_id=x.tenant_id and f.legal_entity_id=x.legal_entity_id
                  and f.document_id=x.document_id and f.revision=x.revision
                join business_construction.construction_document fd on fd.tenant_id=f.tenant_id and fd.legal_entity_id=f.legal_entity_id
                  and fd.id=f.document_id and fd.revision=f.revision
                where x.tenant_id=$1 and x.legal_entity_id=$2 and x.project_id=$3 and fd.contract_id=$4
                  and fd.state='Recorded' and f.kind='Advance' and trim(f.currency_code)=$5)
            from business_construction.certificate_adjustment a join business_construction.construction_document d
              on d.tenant_id=a.tenant_id and d.legal_entity_id=a.legal_entity_id and d.id=a.document_id and d.revision=a.revision
            where a.tenant_id=$1 and a.legal_entity_id=$2 and d.contract_id=$4 and d.state='Certified'
              and ($6::uuid is null or d.id<>$6)
            """, tenant.Value, entity, project, contract, currency, correctionOf);
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        var held = reader.GetDecimal(0);
        var recovered = reader.GetDecimal(1);
        var funded = reader.GetDecimal(2);
        Require(release <= held, "retention_release_exceeds_held");
        Require(recovered + recovery <= funded, "advance_recovery_exceeds_funding");
    }

    private static async Task RequireUnusedAdvanceAllocationAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant,
        Guid entity, Guid fundingId, CancellationToken ct)
    {
        var used = await ScalarAsync(c, t, """
            select exists(select 1 from business_construction.construction_document f
              join business_construction.funding ff on ff.tenant_id=f.tenant_id and ff.legal_entity_id=f.legal_entity_id
                and ff.document_id=f.id and ff.revision=f.revision and ff.kind='Advance'
              join business_construction.funding_allocation x on x.tenant_id=f.tenant_id and x.legal_entity_id=f.legal_entity_id
                and x.document_id=f.id and x.revision=f.revision
              join business_construction.construction_document d on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id
                and d.contract_id=f.contract_id and d.project_id=x.project_id and d.state='Certified'
              join business_construction.certificate_adjustment a on a.tenant_id=d.tenant_id and a.legal_entity_id=d.legal_entity_id
                and a.document_id=d.id and a.revision=d.revision and a.kind='AdvanceRecovery'
              where f.tenant_id=$1 and f.legal_entity_id=$2 and f.id=$3)
            """, ct, tenant.Value, entity, fundingId);
        Require(used is not true, "funding_used_conflict");
    }

    private static async Task RequireUnreleasedRetentionSourceAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant,
        Guid entity, Guid certificateId, CancellationToken ct)
    {
        var used = await ScalarAsync(c, t, """
            select exists(select 1 from business_construction.construction_document original
              join business_construction.certificate_adjustment held on held.tenant_id=original.tenant_id
                and held.legal_entity_id=original.legal_entity_id and held.document_id=original.id
                and held.revision=original.revision and held.kind='Retention'
              join business_construction.construction_document other on other.tenant_id=original.tenant_id
                and other.legal_entity_id=original.legal_entity_id and other.contract_id=original.contract_id
                and other.id<>original.id and other.state='Certified'
              join business_construction.certificate_adjustment released on released.tenant_id=other.tenant_id
                and released.legal_entity_id=other.legal_entity_id and released.document_id=other.id
                and released.revision=other.revision and released.kind='RetentionRelease'
              where original.tenant_id=$1 and original.legal_entity_id=$2 and original.id=$3)
            """, ct, tenant.Value, entity, certificateId);
        Require(used is not true, "retention_source_used_conflict");
    }
}
