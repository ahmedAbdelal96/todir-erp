using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Shared.Primitives.Identifiers;

namespace Modules.Construction;

public sealed class ConstructionStore(NpgsqlDataSource dataSource)
{
    internal static readonly HashSet<string> Kinds = ["estimates","contracts","work-packages","activities","certificates","funding","opening-batches"];

    internal async Task<T> InScopeAsync<T>(TenantId tenant, Guid entity, bool write,
        Func<NpgsqlConnection,NpgsqlTransaction,Task<T>> action, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await ExecuteAsync(connection, transaction, "select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)",
            ct, tenant.Value.ToString("D"), entity.ToString("D"));
        if (write)
        {
            // All commercial writes for one entity serialize before reading cumulative values.
            await ExecuteAsync(connection, transaction, "select pg_advisory_xact_lock(hashtextextended($1,0))",
                ct, $"construction:{tenant.Value:D}:{entity:D}");
        }
        var result = await action(connection,transaction);
        await transaction.CommitAsync(ct);
        return result;
    }

    internal static NpgsqlCommand Command(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object?[] values)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values)
        {
            if (value is null) command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Unknown, Value = DBNull.Value });
            else command.Parameters.AddWithValue(value);
        }
        return command;
    }
    internal static async Task<int> ExecuteAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql, CancellationToken ct, params object?[] values)
    {
        await using var command = Command(c,t,sql,values);
        return await command.ExecuteNonQueryAsync(ct);
    }
    internal static async Task<object?> ScalarAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql, CancellationToken ct, params object?[] values)
    {
        await using var command = Command(c,t,sql,values);
        var value = await command.ExecuteScalarAsync(ct);
        return value is DBNull ? null : value;
    }
    private const string Select = """
        select d.id,d.legal_entity_id,d.number,d.name,d.project_id,d.site_id,d.contract_id,d.correction_of_id,
               d.state,d.version,d.revision,d.created_at,
               (case when h.items is not null then r.details || jsonb_build_object('ownerHandoffs',h.items,'invoicedAmount',h.total,'ownerInvoiceId',h.last_id) else r.details end)::text
        from business_construction.construction_document d
        join business_construction.construction_document_revision r on
          r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id and r.document_id=d.id and r.revision=d.revision
        left join lateral (select jsonb_agg(jsonb_build_object('ownerInvoiceId',owner_id,'amount',amount,'state',state) order by created_at) items,
            coalesce(sum(amount) filter(where state='Completed'),0) total,
            (array_agg(owner_id order by created_at desc) filter(where state='Completed'))[1] last_id from business_construction.owner_handoff
            where tenant_id=d.tenant_id and legal_entity_id=d.legal_entity_id and document_id=d.id) h on true
        """;
    internal static ConstructionDocumentDto Read(NpgsqlDataReader r)
    {
        using var json = JsonDocument.Parse(r.GetString(12));
        return new(r.GetGuid(0),r.GetGuid(1),r.GetString(2),r.GetString(3),
            r.IsDBNull(4)?null:r.GetGuid(4),r.IsDBNull(5)?null:r.GetGuid(5),
            r.IsDBNull(6)?null:r.GetGuid(6),r.IsDBNull(7)?null:r.GetGuid(7),
            r.GetString(8),r.GetInt64(9),r.GetInt32(10),r.GetFieldValue<DateTimeOffset>(11),json.RootElement.Clone());
    }
    internal static async Task<ConstructionDocumentDto?> GetAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant,
        Guid entity, string? kind, Guid id, CancellationToken ct)
    {
        await using var command = Command(c,t,Select + " where d.tenant_id=$1 and d.legal_entity_id=$2 and d.id=$3 and ($4::text is null or d.kind=$4)",
            tenant.Value,entity,id,kind);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }
    public Task<ConstructionDocumentDto?> GetAsync(TenantId tenant, Guid entity, string kind, Guid id, CancellationToken ct) =>
        InScopeAsync(tenant,entity,false,(c,t)=>GetAsync(c,t,tenant,entity,kind,id,ct),ct);

    public Task<ConstructionPage> ListAsync(TenantId tenant, Guid entity, string kind, Guid? project, Guid? site, Guid? contract,
        string? search, int page, int pageSize, CancellationToken ct)
    {
        if (!Kinds.Contains(kind)) throw new ConstructionException("construction.collection_not_found");
        page = Math.Clamp(page,1,1000000); pageSize = Math.Clamp(pageSize,1,100);
        return InScopeAsync(tenant,entity,false,async (c,t) =>
        {
            const string filter = """
                where d.tenant_id=$1 and d.legal_entity_id=$2 and d.kind=$3
                  and ($4::uuid is null or d.project_id=$4) and ($5::uuid is null or d.site_id=$5)
                  and ($6::uuid is null or d.contract_id=$6)
                  and ($7::text is null or position(lower($7) in lower(d.name || ' ' || d.number))>0)
                """;
            var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            var count = Convert.ToInt32(await ScalarAsync(c,t,"select count(*) from business_construction.construction_document d "+filter,ct,
                tenant.Value,entity,kind,project,site,contract,term),System.Globalization.CultureInfo.InvariantCulture);
            await using var command = Command(c,t,Select+" "+filter+" order by d.created_at desc,d.id limit $8 offset $9",
                tenant.Value,entity,kind,project,site,contract,term,pageSize,(long)(page-1)*pageSize);
            var items = new List<ConstructionDocumentDto>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while(await reader.ReadAsync(ct)) items.Add(Read(reader));
            return new ConstructionPage(items,count,page,pageSize);
        },ct);
    }

    internal static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value,ConstructionJson.Options)))).ToLowerInvariant();
    internal static string Key(string? key)
    {
        var value=key?.Trim();
        if(string.IsNullOrEmpty(value) || value.Length>200) throw new ConstructionException("construction.idempotency_key_invalid");
        return value;
    }
    internal static async Task<Guid?> ReplayAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,string key,string hash,CancellationToken ct)
    {
        await using var command=Command(c,t,"select document_id,payload_hash from business_construction.command_receipt where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3",
            tenant.Value,entity,key);
        await using var reader=await command.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)) return null;
        if(reader.GetString(1)!=hash) throw new ConstructionException("construction.idempotency_conflict");
        return reader.GetGuid(0);
    }
    internal static Task<int> ReceiptAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,string key,string hash,Guid id,Guid actor,CancellationToken ct) =>
        ExecuteAsync(c,t,"insert into business_construction.command_receipt(tenant_id,legal_entity_id,idempotency_key,payload_hash,document_id,actor_id) values($1,$2,$3,$4,$5,$6)",
            ct,tenant.Value,entity,key,hash,id,actor);
    internal static async Task<string> NextNumberAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,string kind,CancellationToken ct)
    {
        var next=Convert.ToInt64(await ScalarAsync(c,t,"""
            insert into business_construction.document_number(tenant_id,legal_entity_id,kind,next_value) values($1,$2,$3,2)
            on conflict(tenant_id,legal_entity_id,kind) do update set next_value=business_construction.document_number.next_value+1
            returning next_value-1
            """,ct,tenant.Value,entity,kind),System.Globalization.CultureInfo.InvariantCulture);
        var prefix=kind switch {"estimates"=>"EST","contracts"=>"CON","work-packages"=>"WP","activities"=>"ACT",
            "certificates"=>"CERT","funding"=>"FUND","opening-batches"=>"OPEN",_=>throw new ConstructionException("construction.collection_not_found")};
        return $"{prefix}-{next:D6}";
    }
    internal static async Task InsertRevisionAsync(NpgsqlConnection c,NpgsqlTransaction t,TenantId tenant,Guid entity,Guid id,int revision,
        JsonElement details,string? reason,Guid actor,CancellationToken ct)
    {
        await ExecuteAsync(c,t,"insert into business_construction.construction_document_revision(tenant_id,legal_entity_id,document_id,revision,details,reason,created_by) values($1,$2,$3,$4,$5::jsonb,$6,$7)",
            ct,tenant.Value,entity,id,revision,details.GetRawText(),reason,actor);
        await InsertFactsAsync(c,t,tenant.Value,entity,id,revision,details,ct);
    }
    // Typed rows are inserted with the immutable revision. Reporting and owner handoffs use these facts.
    private static async Task InsertFactsAsync(NpgsqlConnection c,NpgsqlTransaction t,Guid tenant,Guid entity,Guid id,int revision,JsonElement details,CancellationToken ct)
    {
        var kind=(string?)await ScalarAsync(c,t,"select kind from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=$3",ct,tenant,entity,id);
        switch(kind)
        {
            case "estimates":
            {
                var d=ConstructionJson.Read<EstimateDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.estimate_revision values($1,$2,$3,$4,$5,$6,$7,$8)",ct,tenant,entity,id,revision,d.CurrencyCode,d.QuotationId,d.CustomerPartyId,d.AwardedOn);
                for(var n=0;n<d.Lines.Count;n++)
                {
                    var l=d.Lines[n];
                    await ExecuteAsync(c,t,"""
                       insert into business_construction.estimate_line(tenant_id,legal_entity_id,document_id,revision,line_id,position,section,description,basis,unit_id,quantity,material_rate,labor_rate,equipment_rate,subcontract_rate,overhead_rate,selling_rate,fixed_amount,margin_percent,markup_percent,estimated_cost,selling_amount)
                       values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20,$21,$22)
                       """,ct,tenant,entity,id,revision,l.Id,n,l.Section,l.Description,l.Basis,l.UnitId,l.Quantity,l.MaterialRate,l.LaborRate,l.EquipmentRate,l.SubcontractRate,l.OverheadRate,l.SellingRate,l.FixedAmount,l.MarginPercent,l.MarkupPercent,l.EstimatedCost,l.SellingAmount);
                } break;
            }
            case "contracts":
            {
                var d=ConstructionJson.Read<ContractDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.contract_revision values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",ct,tenant,entity,id,revision,d.Direction,d.PartyId,d.CurrencyCode,d.Reference,d.SignedOn,d.EffectiveOn,d.SourceEstimateId,d.PurchaseOrderId);
                for(var n=0;n<d.Lines.Count;n++)
                {
                    var l=d.Lines[n];
                    await ExecuteAsync(c,t,"""
                      insert into business_construction.contract_line(tenant_id,legal_entity_id,document_id,revision,line_id,position,description,basis,unit_id,unit_code,quantity,rate,fixed_amount,fee_percent,material_responsibility,amount,purchase_order_line_id)
                      values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17)
                      """,ct,tenant,entity,id,revision,l.Id,n,l.Description,l.Basis,l.UnitId,l.UnitCode,l.Quantity,l.Rate,l.FixedAmount,l.FeePercent,l.MaterialResponsibility,l.Amount,l.PurchaseOrderLineId);
                } break;
            }
            case "work-packages":
            {
                var d=ConstructionJson.Read<WorkPackageDetails>(details);
                var contractRevision=await ScalarAsync(c,t,"select revision from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=(select contract_id from business_construction.construction_document where tenant_id=$1 and legal_entity_id=$2 and id=$3)",ct,tenant,entity,id);
                await ExecuteAsync(c,t,"insert into business_construction.work_package(tenant_id,legal_entity_id,document_id,revision,contract_line_id,contract_revision,assignment,subcontract_id,quantity,subcontract_line_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)",ct,tenant,entity,id,revision,d.ContractLineId,contractRevision,d.Assignment,d.SubcontractId,d.Quantity,d.SubcontractLineId); break;
            }
            case "activities":
            {
                var d=ConstructionJson.Read<ActivityDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.activity values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",ct,tenant,entity,id,revision,d.WorkPackageId,d.Kind,d.OccurredOn,d.Quantity,d.UnitId,d.SourceReference,d.Notes,d.EvidenceReference); break;
            }
            case "certificates":
            {
                var d=ConstructionJson.Read<CertificateDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.certificate values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13)",ct,tenant,entity,id,revision,d.ContractRevision,d.PeriodStart,d.PeriodEnd,d.CertifiedOn,d.EvidenceReference,d.ExternalReference,d.GrossAmount,d.AdjustmentTotal,d.NetAmount);
                foreach(var l in d.Lines)
                {
                    await ExecuteAsync(c,t,"insert into business_construction.certificate_line values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)",ct,tenant,entity,id,revision,l.ContractLineId,l.Mode,l.RequestedQuantity,l.AcceptedQuantity,l.PreviousQuantity,l.CurrentQuantity,l.GrossAmount);
                    foreach(var funding in l.EligibleFundingIds??[])
                        await ExecuteAsync(c,t,"""
                           insert into business_construction.certificate_basis(tenant_id,legal_entity_id,document_id,revision,contract_line_id,funding_id,eligible_amount)
                           select $1,$2,$3,$4,$5,$6,f.amount from business_construction.funding f
                           join business_construction.construction_document d on d.tenant_id=f.tenant_id and d.legal_entity_id=f.legal_entity_id and d.id=f.document_id and d.revision=f.revision
                           where f.tenant_id=$1 and f.legal_entity_id=$2 and f.document_id=$6
                           """,ct,tenant,entity,id,revision,l.ContractLineId,funding);
                }
                for(var n=0;n<(d.Adjustments?.Count??0);n++)
                    await ExecuteAsync(c,t,"insert into business_construction.certificate_adjustment values($1,$2,$3,$4,$5,$6,$7)",ct,tenant,entity,id,revision,n,d.Adjustments![n].Kind,d.Adjustments[n].Amount);
                break;
            }
            case "funding":
            {
                var d=ConstructionJson.Read<FundingDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.funding(tenant_id,legal_entity_id,document_id,revision,kind,payment_id,amount,currency_code,occurred_on,reference,notes,project_cost_fact_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",ct,tenant,entity,id,revision,d.Kind,d.PaymentId,d.Amount,d.CurrencyCode,d.OccurredOn,d.Reference,d.Notes,d.ProjectCostFactId??(object)DBNull.Value);
                foreach(var a in d.Allocations??[])
                    await ExecuteAsync(c,t,"insert into business_construction.funding_allocation values($1,$2,$3,$4,$5,$6)",ct,tenant,entity,id,revision,a.ProjectId,a.Amount);
                break;
            }
            case "opening-batches":
            {
                var d=ConstructionJson.Read<OpeningDetails>(details);
                await ExecuteAsync(c,t,"insert into business_construction.opening_batch values($1,$2,$3,$4,$5)",ct,tenant,entity,id,revision,d.SourceName);
                foreach(var l in d.Rows)
                    await ExecuteAsync(c,t,"insert into business_construction.opening_row values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)",ct,tenant,entity,id,revision,l.RowKey,l.Kind,l.ContractLineId,l.Quantity,l.Amount,l.CurrencyCode,l.Reference);
                break;
            }
        }
    }
}
