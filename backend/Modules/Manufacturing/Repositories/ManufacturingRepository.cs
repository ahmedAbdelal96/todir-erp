using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Messaging;
using Core.Services;
using Core.Transactions;
using Modules.Manufacturing.DTOs;
using Modules.Manufacturing.Entities;
using Npgsql;
using Shared.Contracts.Manufacturing;
using Shared.Contracts.ManufacturingPlanning;
using Shared.Primitives.Identifiers;

namespace Modules.Manufacturing.Repositories;

public sealed partial class ManufacturingRepository(
    ITransactionCoordinator coordinator,
    ITransactionalSequenceAllocator sequences,
    NpgsqlDataSource dataSource,
    IEnumerable<IManufacturingDemandCapabilities>? demandCapabilities = null,
    IManufacturingSupplyCapabilities? supplyCapabilities = null,
    Shared.Contracts.Inventory.IInventoryCapabilities? inventoryCapabilities = null,
    Shared.Contracts.Maintenance.IMaintenanceDowntimeCapabilities? maintenanceDowntime = null,
    Shared.Contracts.Quality.IQualityDecisionCapabilities? qualityDecisions = null,
    Shared.Contracts.Hr.IHumanResourcesPayrollCapability? hrPayroll = null,
    Shared.Contracts.Purchasing.IManufacturingSubcontractSourceCapabilities? subcontractSources = null,
    Shared.Contracts.Ledger.IManufacturingLedgerCloseRead? ledgerCloseRead = null,
    Shared.Contracts.Catalog.ICatalogCapabilities? catalogCapabilities = null) : IManufacturingCostReader

{
    /// <summary>
    /// Serializes output valuation and its Inventory/Persisted Manufacturing effects
    /// for one order. The lock must span the cross-module operation because those
    /// owners commit in separate transactions.
    /// </summary>
    public async Task<IAsyncDisposable> AcquireOutputAdmissionLockAsync(TenantId tenant, Guid orderId, string idempotencyKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new ManufacturingException("manufacturing.idempotency_required");
        var connection = await dataSource.OpenConnectionAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand("select pg_advisory_lock(hashtextextended($1,0))", connection);
            command.Parameters.AddWithValue($"manufacturing-output:{tenant.Value:D}:{orderId:D}");
            await command.ExecuteScalarAsync(ct);
            await using var commandLock = new NpgsqlCommand("select pg_advisory_lock(hashtextextended($1,0))", connection);
            commandLock.Parameters.AddWithValue($"manufacturing-output-command:{tenant.Value:D}:{idempotencyKey}");
            await commandLock.ExecuteScalarAsync(ct);
            return new OutputAdmissionLock(connection, tenant.Value, orderId, idempotencyKey);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class OutputAdmissionLock(NpgsqlConnection connection, Guid tenantId, Guid orderId, string idempotencyKey) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = new NpgsqlCommand("select pg_advisory_unlock(hashtextextended($1,0))", connection);
                command.Parameters.AddWithValue($"manufacturing-output-command:{tenantId:D}:{idempotencyKey}");
                await command.ExecuteScalarAsync();
            }
            finally
            {
                try
                {
                    await using var command = new NpgsqlCommand("select pg_advisory_unlock(hashtextextended($1,0))", connection);
                    command.Parameters.AddWithValue($"manufacturing-output:{tenantId:D}:{orderId:D}");
                    await command.ExecuteScalarAsync();
                }
                finally { await connection.DisposeAsync(); }
            }
        }
    }

    public Task<PlantResponse> CreatePlantAsync(TenantId tenant, Guid actor, CreatePlantRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name)) throw new ManufacturingException("manufacturing.plant_identity_required");
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.plant(tenant_id,id,legal_entity_id,code,name,branch_id,time_zone,created_by) values($1,$2,$3,$4,$5,$6,$7,$8)", token, tenant.Value, id, request.LegalEntityId, request.Code.Trim(), request.Name.Trim(), Db(request.BranchId), request.TimeZone.Trim(), actor);
        await AuditAsync(context, tenant.Value, "Plant", id, "created", actor, null, new { request.Code, request.Name }, token);
        return new PlantResponse(id, request.LegalEntityId, request.Code.Trim(), request.Name.Trim(), request.TimeZone.Trim(), "Active");
    }, ct);

    public Task<ManufacturingProfileResponse> SaveProfileAsync(TenantId tenant, Guid actor, CreateManufacturingProfileRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.DefaultMode is not ("Discrete" or "ProcessBatch") || request.MakeBuyPolicy is not ("Make" or "Buy" or "MakeOrBuy" or "Subcontract")) throw new ManufacturingException("manufacturing.profile_policy_invalid");
        var id = await ScalarAsync<Guid?>(context, "select id from business_manufacturing.manufacturing_product_profile where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", token, tenant.Value, request.LegalEntityId, request.ProductVariantId) ?? Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.manufacturing_product_profile(tenant_id,id,legal_entity_id,product_variant_id,default_mode,make_buy_policy,default_plant_id,created_by) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict (tenant_id,legal_entity_id,product_variant_id) do update set default_mode=excluded.default_mode,make_buy_policy=excluded.make_buy_policy,default_plant_id=excluded.default_plant_id,updated_at=now(),row_version=business_manufacturing.manufacturing_product_profile.row_version+1", token, tenant.Value, id, request.LegalEntityId, request.ProductVariantId, request.DefaultMode, request.MakeBuyPolicy, Db(request.DefaultPlantId), actor);
        return new ManufacturingProfileResponse(id, request.LegalEntityId, request.ProductVariantId, true, request.DefaultMode, request.MakeBuyPolicy, request.DefaultPlantId);
    }, ct);

    public Task<BomResponse> CreateBomAsync(TenantId tenant, Guid actor, CreateBomRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.bom(tenant_id,id,product_variant_id,code,name,created_by) values($1,$2,$3,$4,$5,$6)", token, tenant.Value, id, request.ProductVariantId, request.Code.Trim(), request.Name.Trim(), actor);
        return new BomResponse(id, request.ProductVariantId, request.Code.Trim(), request.Name.Trim(), "Active");
    }, ct);

    public Task<BomVersionResponse> CreateBomVersionAsync(TenantId tenant, Guid actor, Guid bomId, CreateBomVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        ManufacturingRules.ValidateBomLines(request.Lines);
        var product = await ScalarAsync<Guid?>(context, "select product_variant_id from business_manufacturing.bom where tenant_id=$1 and id=$2", token, tenant.Value, bomId) ?? throw new ManufacturingException("manufacturing.bom_not_found");
        if (await HasBomCycleAsync(context, tenant.Value, product, request.Lines, token)) throw new ManufacturingException("manufacturing.bom_cycle_detected");
        var revision = Convert.ToInt32(await ScalarAsync(context, "select coalesce(max(revision),0)+1 from business_manufacturing.bom_version where tenant_id=$1 and bom_id=$2", token, tenant.Value, bomId), CultureInfo.InvariantCulture);
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.bom_version(tenant_id,id,bom_id,revision,valid_from,valid_to,base_output_qty,output_uom_code,expected_yield,expected_scrap,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, id, bomId, revision, request.ValidFrom, Db(request.ValidTo), request.BaseOutputQty, request.OutputUomCode, request.ExpectedYield, request.ExpectedScrap, actor);
        var lines = new List<BomLineResponse>(); var lineNo = 1;
        foreach (var line in request.Lines)
        {
            var lineId = Guid.CreateVersion7();
            await ExecuteAsync(context, "insert into business_manufacturing.bom_component_line(tenant_id,id,bom_version_id,line_no,component_product_variant_id,required_qty,uom_code,scrap_factor,consumption_method,operation_sequence,substitute_group_id,phantom) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)", token, tenant.Value, lineId, id, lineNo, line.ComponentProductVariantId, line.RequiredQty, line.UomCode, line.ScrapFactor, line.ConsumptionMethod, Db(line.OperationSequence), Db(line.SubstituteGroupId), line.Phantom);
            lines.Add(new(lineId, lineNo++, line.ComponentProductVariantId, line.RequiredQty, line.UomCode, line.ScrapFactor, line.ConsumptionMethod, line.SubstituteGroupId, line.Phantom));
        }
        await AuditAsync(context, tenant.Value, "BomVersion", id, "created", actor, null, new { bomId, revision }, token);
        return new BomVersionResponse(id, bomId, revision, "Draft", request.ValidFrom, request.ValidTo, request.BaseOutputQty, request.OutputUomCode, lines);
    }, ct);

    public Task<BomVersionResponse?> GetBomVersionAsync(TenantId tenant, Guid versionId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, (context, token) => ReadBomVersionAsync(context, tenant.Value, versionId, token), ct);

    public Task<BomVersionResponse> ChangeBomVersionStateAsync(TenantId tenant, Guid actor, Guid versionId, string action, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var row = await ReadBomStateAsync(context, tenant.Value, versionId, token) ?? throw new ManufacturingException("manufacturing.bom_version_not_found");
        var next = (row.State, action) switch { ("Draft", "approve") => "Approved", ("Approved", "activate") => "Active", ("Active", "supersede") => "Superseded", _ => throw new ManufacturingException("manufacturing.invalid_bom_transition") };
        await ExecuteAsync(context, "update business_manufacturing.bom_version set state=$1,approved_by=case when $1='Approved' then $2 else approved_by end,approved_at=case when $1='Approved' then now() else approved_at end,activated_at=case when $1='Active' then now() else activated_at end,row_version=row_version+1 where tenant_id=$3 and id=$4", token, next, actor, tenant.Value, versionId);
        if (next == "Active") await ExecuteAsync(context, "update business_manufacturing.bom_version set state='Superseded',row_version=row_version+1 where tenant_id=$1 and bom_id=$2 and id<>$3 and state='Active'", token, tenant.Value, row.BomId, versionId);
        return await ReadBomVersionAsync(context, tenant.Value, versionId, token) ?? throw new ManufacturingException("manufacturing.bom_version_not_found");
    }, ct);

    public Task<FormulaResponse> CreateFormulaAsync(TenantId tenant, Guid actor, CreateFormulaRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.formula(tenant_id,id,product_variant_id,code,name,state) values($1,$2,$3,$4,$5,'Active')", token, tenant.Value, id, request.ProductVariantId, request.Code.Trim(), request.Name.Trim());
        return new FormulaResponse(id, request.ProductVariantId, request.Code.Trim(), request.Name.Trim(), "Active");
    }, ct);

    public Task<FormulaVersionResponse> CreateFormulaVersionAsync(TenantId tenant, Guid actor, Guid formulaId, CreateFormulaVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.BaseBatchQty <= 0 || request.ExpectedYield <= 0 || request.ExpectedYield > 1 || request.Ingredients.Count == 0 || request.Outputs.Count == 0) throw new ManufacturingException("manufacturing.formula_version_invalid");
        var exists = await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.formula where tenant_id=$1 and id=$2)", token, tenant.Value, formulaId); if (!exists) throw new ManufacturingException("manufacturing.formula_not_found");
        var revision = Convert.ToInt32(await ScalarAsync(context, "select coalesce(max(revision),0)+1 from business_manufacturing.formula_version where tenant_id=$1 and formula_id=$2", token, tenant.Value, formulaId), CultureInfo.InvariantCulture);
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.formula_version(tenant_id,id,formula_id,revision,state,valid_from,valid_to,base_batch_qty,output_uom_code,expected_yield) values($1,$2,$3,$4,'Draft',$5,$6,$7,$8,$9)", token, tenant.Value, id, formulaId, revision, request.ValidFrom, Db(request.ValidTo), request.BaseBatchQty, request.OutputUomCode, request.ExpectedYield);
        var ingredients = new List<FormulaIngredientResponse>(); var lineNo = 1;
        foreach (var ingredient in request.Ingredients)
        {
            var ingredientId = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.formula_ingredient_line(tenant_id,id,formula_version_id,line_no,product_variant_id,quantity,uom_code,fixed_quantity) values($1,$2,$3,$4,$5,$6,$7,$8)", token, tenant.Value, ingredientId, id, lineNo, ingredient.ProductVariantId, ingredient.Quantity, ingredient.UomCode, ingredient.FixedQuantity);
            ingredients.Add(new(ingredientId, lineNo++, ingredient.ProductVariantId, ingredient.Quantity, ingredient.UomCode, ingredient.FixedQuantity));
        }
        var outputs = new List<FormulaOutputResponse>(); lineNo = 1;
        foreach (var output in request.Outputs)
        {
            if (output.OutputType is not ("Primary" or "CoProduct" or "ByProduct" or "Loss")) throw new ManufacturingException("manufacturing.formula_output_invalid");
            var outputId = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.formula_output_line(tenant_id,id,formula_version_id,line_no,product_variant_id,output_type,quantity,uom_code,allocation_basis) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", token, tenant.Value, outputId, id, lineNo, output.ProductVariantId, output.OutputType, output.Quantity, output.UomCode, output.AllocationBasis);
            outputs.Add(new(outputId, lineNo++, output.ProductVariantId, output.OutputType, output.Quantity, output.UomCode, output.AllocationBasis));
        }
        return new FormulaVersionResponse(id, formulaId, revision, "Draft", request.ValidFrom, request.ValidTo, request.BaseBatchQty, request.OutputUomCode, request.ExpectedYield, ingredients, outputs);
    }, ct);

    public Task<RoutingResponse> CreateRoutingAsync(TenantId tenant, Guid actor, CreateRoutingRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.routing(tenant_id,id,product_variant_id,code,name,state) values($1,$2,$3,$4,$5,'Active')", token, tenant.Value, id, Db(request.ProductVariantId), request.Code.Trim(), request.Name.Trim()); return new RoutingResponse(id, request.ProductVariantId, request.Code.Trim(), request.Name.Trim(), "Active");
    }, ct);

    public Task<RoutingVersionResponse> CreateRoutingVersionAsync(TenantId tenant, Guid actor, Guid routingId, CreateRoutingVersionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.Operations.Count == 0 || request.Operations.Any(operation => operation.SequenceNo <= 0 || operation.SetupMinutes < 0 || operation.RunMinutesPerUnit < 0 || operation.QueueMinutes < 0 || operation.MoveMinutes < 0)) throw new ManufacturingException("manufacturing.routing_version_invalid");
        var exists = await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.routing where tenant_id=$1 and id=$2)", token, tenant.Value, routingId); if (!exists) throw new ManufacturingException("manufacturing.routing_not_found");
        var revision = Convert.ToInt32(await ScalarAsync(context, "select coalesce(max(revision),0)+1 from business_manufacturing.routing_version where tenant_id=$1 and routing_id=$2", token, tenant.Value, routingId), CultureInfo.InvariantCulture); var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.routing_version(tenant_id,id,routing_id,revision,state,valid_from,valid_to) values($1,$2,$3,$4,'Draft',$5,$6)", token, tenant.Value, id, routingId, revision, request.ValidFrom, Db(request.ValidTo));
        var operations = new List<RoutingOperationResponse>(); foreach (var operation in request.Operations)
        {
            var operationId = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.routing_operation(tenant_id,id,routing_version_id,sequence_no,code,name,work_center_id,setup_minutes,run_minutes_per_unit,queue_minutes,move_minutes,operation_type,depends_on_sequence,quality_gate_required) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)", token, tenant.Value, operationId, id, operation.SequenceNo, operation.Code.Trim(), operation.Name.Trim(), Db(operation.WorkCenterId), operation.SetupMinutes, operation.RunMinutesPerUnit, operation.QueueMinutes, operation.MoveMinutes, operation.OperationType, Db(operation.DependsOnSequence), operation.QualityGateRequired);
            operations.Add(new(operationId, operation.SequenceNo, operation.Code.Trim(), operation.Name.Trim(), operation.WorkCenterId, operation.SetupMinutes, operation.RunMinutesPerUnit, operation.QueueMinutes, operation.MoveMinutes, operation.OperationType, operation.DependsOnSequence, operation.QualityGateRequired));
        }
        return new RoutingVersionResponse(id, routingId, revision, "Draft", request.ValidFrom, request.ValidTo, operations);
    }, ct);

    public Task<bool> CreateWorkCenterCalendarAsync(TenantId tenant, Guid actor, Guid workCenterId, CreateWorkCenterCalendarRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.Weekday is < 0 or > 6 || request.ShiftEnd <= request.ShiftStart || request.BreakMinutes < 0) throw new ManufacturingException("manufacturing.calendar_invalid");
        await ExecuteAsync(context, "insert into business_manufacturing.work_center_calendar(tenant_id,id,work_center_id,weekday,shift_start,shift_end,effective_from,effective_to,break_minutes) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", token, tenant.Value, Guid.CreateVersion7(), workCenterId, request.Weekday, request.ShiftStart, request.ShiftEnd, request.EffectiveFrom, Db(request.EffectiveTo), request.BreakMinutes); return true;
    }, ct);

    public Task<ProductionDefinitionResponse> CreateDefinitionAsync(TenantId tenant, Guid actor, CreateProductionDefinitionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        ManufacturingRules.ValidateMode(request.ManufacturingMode, request.BomVersionId, request.FormulaVersionId);
        if (request.ValidTo is not null && request.ValidTo < request.ValidFrom || request.MinQty is <= 0 || request.MaxQty is <= 0 || request.MaxQty is not null && request.MinQty is not null && request.MaxQty < request.MinQty) throw new ManufacturingException("manufacturing.definition_range_invalid");
        var id = Guid.CreateVersion7();
        await ExecuteAsync(context, "insert into business_manufacturing.production_definition(tenant_id,id,legal_entity_id,plant_id,product_variant_id,manufacturing_mode,bom_version_id,formula_version_id,routing_version_id,valid_from,valid_to,min_qty,max_qty,priority,state,expected_yield,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,'Approved',$15,$16)", token, tenant.Value, id, request.LegalEntityId, request.PlantId, request.ProductVariantId, request.ManufacturingMode, Db(request.BomVersionId), Db(request.FormulaVersionId), Db(request.RoutingVersionId), request.ValidFrom, Db(request.ValidTo), Db(request.MinQty), Db(request.MaxQty), request.Priority, request.ExpectedYield, actor);
        return new ProductionDefinitionResponse(id, request.LegalEntityId, request.PlantId, request.ProductVariantId, request.ManufacturingMode, request.BomVersionId, request.FormulaVersionId, request.RoutingVersionId, request.ValidFrom, request.ValidTo, request.MinQty, request.MaxQty, request.Priority, "Approved");
    }, ct);

    public Task<ProductionDefinitionResponse?> ResolveDefinitionAsync(TenantId tenant, ResolveDefinitionRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,legal_entity_id,plant_id,product_variant_id,manufacturing_mode,bom_version_id,formula_version_id,routing_version_id,valid_from,valid_to,min_qty,max_qty,priority,state from business_manufacturing.production_definition where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3 and product_variant_id=$4 and state in ('Approved','Active') and valid_from <= $5 and (valid_to is null or valid_to >= $5) and (min_qty is null or min_qty <= $6) and (max_qty is null or max_qty >= $6) order by priority asc,valid_from desc,id asc", tenant.Value, request.LegalEntityId, request.PlantId, request.ProductVariantId, request.AsOfDate, request.Quantity);
        await using var reader = await command.ExecuteReaderAsync(token); var rows = new List<ProductionDefinitionResponse>();
        while (await reader.ReadAsync(token)) rows.Add(ReadDefinition(reader));
        if (rows.Count > 1 && rows[0].Priority == rows[1].Priority) throw new ManufacturingException("manufacturing.definition_ambiguous");
        return rows.FirstOrDefault();
    }, ct);

    public Task<IReadOnlyList<PlantResponse>> ListPlantsAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,legal_entity_id,code,name,time_zone,state from business_manufacturing.plant where tenant_id=$1 and legal_entity_id=$2 and state='Active' order by code", tenant.Value, legalEntityId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<PlantResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5)));
        return (IReadOnlyList<PlantResponse>)list;
    }, ct);

    public Task<IReadOnlyList<ManufacturingProfileResponse>> ListProfilesAsync(TenantId tenant, Guid legalEntityId, Guid? productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,legal_entity_id,product_variant_id,default_mode,make_buy_policy,default_plant_id from business_manufacturing.manufacturing_product_profile where tenant_id=$1 and legal_entity_id=$2 and ($3::uuid is null or product_variant_id=$3) order by id", tenant.Value, legalEntityId, Db(productVariantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<ManufacturingProfileResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), true, reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetGuid(5)));
        return (IReadOnlyList<ManufacturingProfileResponse>)list;
    }, ct);

    public Task<IReadOnlyList<BomResponse>> ListBomsAsync(TenantId tenant, Guid? productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,product_variant_id,code,name,state from business_manufacturing.bom where tenant_id=$1 and ($2::uuid is null or product_variant_id=$2) order by code", tenant.Value, Db(productVariantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<BomResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        return (IReadOnlyList<BomResponse>)list;
    }, ct);

    public Task<IReadOnlyList<BomVersionResponse>> ListBomVersionsAsync(TenantId tenant, Guid bomId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,revision,state,valid_from,valid_to,base_output_qty,output_uom_code from business_manufacturing.bom_version where tenant_id=$1 and bom_id=$2 order by revision desc", tenant.Value, bomId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<BomVersionResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), bomId, reader.GetInt32(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4), reader.GetDecimal(5), reader.GetString(6), []));
        return (IReadOnlyList<BomVersionResponse>)list;
    }, ct);

    public Task<IReadOnlyList<FormulaResponse>> ListFormulasAsync(TenantId tenant, Guid? productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,product_variant_id,code,name,state from business_manufacturing.formula where tenant_id=$1 and ($2::uuid is null or product_variant_id=$2) order by code", tenant.Value, Db(productVariantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<FormulaResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        return (IReadOnlyList<FormulaResponse>)list;
    }, ct);

    public Task<IReadOnlyList<FormulaVersionResponse>> ListFormulaVersionsAsync(TenantId tenant, Guid formulaId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,revision,state,valid_from,valid_to,base_batch_qty,output_uom_code,expected_yield from business_manufacturing.formula_version where tenant_id=$1 and formula_id=$2 order by revision desc", tenant.Value, formulaId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<FormulaVersionResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), formulaId, reader.GetInt32(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4), reader.GetDecimal(5), reader.GetString(6), reader.GetDecimal(7), [], []));
        return (IReadOnlyList<FormulaVersionResponse>)list;
    }, ct);

    public Task<IReadOnlyList<RoutingResponse>> ListRoutingsAsync(TenantId tenant, Guid? productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,product_variant_id,code,name,state from business_manufacturing.routing where tenant_id=$1 and ($2::uuid is null or product_variant_id=$2) order by code", tenant.Value, Db(productVariantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<RoutingResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        return (IReadOnlyList<RoutingResponse>)list;
    }, ct);

    public Task<IReadOnlyList<RoutingVersionResponse>> ListRoutingVersionsAsync(TenantId tenant, Guid routingId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,revision,state,valid_from,valid_to from business_manufacturing.routing_version where tenant_id=$1 and routing_id=$2 order by revision desc", tenant.Value, routingId);
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<RoutingVersionResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), routingId, reader.GetInt32(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4), []));
        return (IReadOnlyList<RoutingVersionResponse>)list;
    }, ct);

    public Task<IReadOnlyList<WorkCenterResponse>> ListWorkCentersAsync(TenantId tenant, Guid? plantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,plant_id,code,name,capacity_model,default_efficiency,state from business_manufacturing.work_center where tenant_id=$1 and ($2::uuid is null or plant_id=$2) and state='Active' order by code", tenant.Value, Db(plantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<WorkCenterResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetDecimal(5), reader.GetString(6)));
        return (IReadOnlyList<WorkCenterResponse>)list;
    }, ct);

    public Task<IReadOnlyList<ProductionDefinitionResponse>> ListDefinitionsAsync(TenantId tenant, Guid legalEntityId, Guid? plantId, Guid? productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,legal_entity_id,plant_id,product_variant_id,manufacturing_mode,bom_version_id,formula_version_id,routing_version_id,valid_from,valid_to,min_qty,max_qty,priority,state from business_manufacturing.production_definition where tenant_id=$1 and legal_entity_id=$2 and ($3::uuid is null or plant_id=$3) and ($4::uuid is null or product_variant_id=$4) order by priority asc, valid_from desc, id asc", tenant.Value, legalEntityId, Db(plantId), Db(productVariantId));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<ProductionDefinitionResponse>();
        while (await reader.ReadAsync(token))
            list.Add(ReadDefinition(reader));
        return (IReadOnlyList<ProductionDefinitionResponse>)list;
    }, ct);

    public Task<IReadOnlyList<SubstitutionGroupResponse>> ListSubstitutionGroupsAsync(TenantId tenant, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,code,name,policy from business_manufacturing.material_substitution_group where tenant_id=$1 order by code", tenant.Value);
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<SubstitutionGroupResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        return (IReadOnlyList<SubstitutionGroupResponse>)list;
    }, ct);

    public Task<IReadOnlyList<PlanningRunResponse>> ListPlanningRunsAsync(TenantId tenant, Guid legalEntityId, int limit, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,legal_entity_id,plant_id,horizon_start,horizon_end,state,(select count(*) from business_manufacturing.planning_demand where tenant_id=$1 and planning_run_id=r.id),(select count(*) from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=r.id),(select count(*) from business_manufacturing.planning_exception where tenant_id=$1 and planning_run_id=r.id) from business_manufacturing.planning_run r where r.tenant_id=$1 and r.legal_entity_id=$2 order by r.created_at desc limit $3", tenant.Value, legalEntityId, Math.Clamp(limit, 1, 200));
        await using var reader = await command.ExecuteReaderAsync(token);
        var list = new List<PlanningRunResponse>();
        while (await reader.ReadAsync(token))
            list.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetGuid(2), reader.GetFieldValue<DateOnly>(3), reader.GetFieldValue<DateOnly>(4), reader.GetString(5), reader.GetInt32(6), reader.GetInt32(7), reader.GetInt32(8)));
        return (IReadOnlyList<PlanningRunResponse>)list;
    }, ct);

    public Task<SubstitutionGroupResponse> CreateSubstitutionGroupAsync(TenantId tenant, Guid actor, CreateSubstitutionGroupRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.material_substitution_group(tenant_id,id,code,name,policy) values($1,$2,$3,$4,$5)", token, tenant.Value, id, request.Code.Trim(), request.Name.Trim(), request.Policy); return new SubstitutionGroupResponse(id, request.Code.Trim(), request.Name.Trim(), request.Policy);
    }, ct);

    public Task<SubstituteResponse> AddSubstituteAsync(TenantId tenant, Guid actor, Guid groupId, AddSubstituteRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.material_substitute(tenant_id,id,group_id,product_variant_id,priority,valid_from,valid_to,replacement_ratio,uom_code,auto_apply_allowed,max_cost_increase_pct,quality_approval_required) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)", token, tenant.Value, id, groupId, request.ProductVariantId, request.Priority, request.ValidFrom, Db(request.ValidTo), request.ReplacementRatio, request.UomCode, request.AutoApplyAllowed, Db(request.MaxCostIncreasePct), request.QualityApprovalRequired); return new SubstituteResponse(id, groupId, request.ProductVariantId, request.Priority, request.ReplacementRatio, request.UomCode, request.ValidFrom, request.ValidTo);
    }, ct);

    public Task<WorkCenterResponse> CreateWorkCenterAsync(TenantId tenant, Guid actor, CreateWorkCenterRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.work_center(tenant_id,id,plant_id,code,name,capacity_model,time_zone,default_efficiency) values($1,$2,$3,$4,$5,$6,$7,$8)", token, tenant.Value, id, request.PlantId, request.Code.Trim(), request.Name.Trim(), request.CapacityModel, request.TimeZone, request.DefaultEfficiency); return new WorkCenterResponse(id, request.PlantId, request.Code.Trim(), request.Name.Trim(), request.CapacityModel, request.DefaultEfficiency, "Active");
    }, ct);

    public async Task<ProductionOrderResponse> CreateProductionOrderAsync(TenantId tenant, Guid actor, CreateProductionOrderRequest request, Guid correlationId, CancellationToken ct)
    {
        var conversionFactor = 1m;
        var conversionVerified = false;
        if (catalogCapabilities is not null)
        {
            var effectiveAt = new DateTimeOffset(request.NeedDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var allowed = await catalogCapabilities.GetAllowedUomsAsync(tenant, request.ProductVariantId, effectiveAt, request.LegalEntityId, ct);
            var unit = allowed.SingleOrDefault(item => string.Equals(item.UnitCode, request.UomCode, StringComparison.OrdinalIgnoreCase));
            if (unit is null || unit.FactorToBase <= 0m) throw new ManufacturingException("manufacturing.output_uom_invalid");
            conversionFactor = unit.FactorToBase;
            conversionVerified = true;
        }
        return await coordinator.ExecuteAsync(tenant, (context, token) => CreateProductionOrderInContextAsync(context, tenant, actor, request, correlationId, conversionFactor, conversionVerified, token), ct);
    }

    public Task<ProductionOrderResponse?> GetProductionOrderAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, (context, token) => ReadOrderAsync(context, tenant.Value, orderId, token), ct);

    public Task<Guid?> GetProductionOrderLegalEntityAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select legal_entity_id from business_manufacturing.production_order where tenant_id=$1 and id=$2", token, tenant.Value, orderId), ct);

    public Task<Guid?> GetPlantLegalEntityAsync(TenantId tenant, Guid plantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select legal_entity_id from business_manufacturing.plant where tenant_id=$1 and id=$2", token, tenant.Value, plantId), ct);

    public Task<Guid?> GetOperationLegalEntityAsync(TenantId tenant, Guid operationId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select o.legal_entity_id from business_manufacturing.production_operation p join business_manufacturing.production_order o on o.tenant_id=p.tenant_id and o.id=p.production_order_id where p.tenant_id=$1 and p.id=$2", token, tenant.Value, operationId), ct);

    public Task<Guid?> GetWorkCenterLegalEntityAsync(TenantId tenant, Guid workCenterId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select p.legal_entity_id from business_manufacturing.work_center w join business_manufacturing.plant p on p.tenant_id=w.tenant_id and p.id=w.plant_id where w.tenant_id=$1 and w.id=$2", token, tenant.Value, workCenterId), ct);

    public Task<Guid?> GetPlanningRunLegalEntityAsync(TenantId tenant, Guid runId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select legal_entity_id from business_manufacturing.planning_run where tenant_id=$1 and id=$2", token, tenant.Value, runId), ct);

    public Task<Guid?> GetMpsPlanLegalEntityAsync(TenantId tenant, Guid planId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select legal_entity_id from business_manufacturing.mps_plan where tenant_id=$1 and id=$2", token, tenant.Value, planId), ct);

    public Task<Guid?> GetPlannedSupplyLegalEntityAsync(TenantId tenant, Guid supplyId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select r.legal_entity_id from business_manufacturing.planned_supply s join business_manufacturing.planning_run r on r.tenant_id=s.tenant_id and r.id=s.planning_run_id where s.tenant_id=$1 and s.id=$2", token, tenant.Value, supplyId), ct);

    public Task<Guid?> GetOutputLegalEntityAsync(TenantId tenant, Guid outputId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select o.legal_entity_id from business_manufacturing.production_output p join business_manufacturing.production_order o on o.tenant_id=p.tenant_id and o.id=p.production_order_id where p.tenant_id=$1 and p.id=$2", token, tenant.Value, outputId), ct);

    public Task<Guid?> GetMaterialEventLegalEntityAsync(TenantId tenant, Guid inputEventId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select o.legal_entity_id from business_manufacturing.production_material_event e join business_manufacturing.production_material_requirement r on r.tenant_id=e.tenant_id and r.id=e.requirement_id join business_manufacturing.production_order o on o.tenant_id=r.tenant_id and o.id=r.production_order_id where e.tenant_id=$1 and e.id=$2", token, tenant.Value, inputEventId), ct);

    public Task<Guid?> GetOutputKeyLegalEntityAsync(TenantId tenant, string key, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        (context, token) => ScalarAsync<Guid?>(context, "select o.legal_entity_id from business_manufacturing.production_output p join business_manufacturing.production_order o on o.tenant_id=p.tenant_id and o.id=p.production_order_id where p.tenant_id=$1 and p.idempotency_key=$2", token, tenant.Value, key), ct);
    public Task<IReadOnlyList<ProductionOrderResponse>> ListProductionOrdersAsync(TenantId tenant, Guid legalEntityId, string? state, Guid? productVariantId, Guid? plantId = null, string? search = null, int limit = 50, int offset = 0, CancellationToken ct = default) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var searchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";
        await using var command = Command(context, "select id,number,legal_entity_id,plant_id,product_variant_id,ordered_qty,uom_code,need_date,state,material_state,operation_state,quality_state,cost_state,completed_qty,scrap_qty,row_version from business_manufacturing.production_order where tenant_id=$1 and legal_entity_id=$2 and ($3::text is null or state=$3) and ($4::uuid is null or product_variant_id=$4) and ($5::uuid is null or plant_id=$5) and ($6::text is null or number ilike $6) order by need_date asc, id asc limit $7 offset $8", tenant.Value, legalEntityId, Db(state), Db(productVariantId), Db(plantId), Db(searchPattern), Math.Clamp(limit, 1, 200), Math.Max(0, offset));
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<ProductionOrderResponse>(); while (await reader.ReadAsync(token)) result.Add(ReadOrder(reader)); return (IReadOnlyList<ProductionOrderResponse>)result;
    }, ct);

    public Task<int> CountProductionOrdersAsync(TenantId tenant, Guid legalEntityId, string? state, Guid? productVariantId, Guid? plantId = null, string? search = null, CancellationToken ct = default) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var searchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";
        return await ScalarAsync<int>(context, "select count(*) from business_manufacturing.production_order where tenant_id=$1 and legal_entity_id=$2 and ($3::text is null or state=$3) and ($4::uuid is null or product_variant_id=$4) and ($5::uuid is null or plant_id=$5) and ($6::text is null or number ilike $6)", token, tenant.Value, legalEntityId, Db(state), Db(productVariantId), Db(plantId), Db(searchPattern));
    }, ct);

    public Task<ProductionOrderResponse> TransitionProductionOrderAsync(TenantId tenant, Guid actor, Guid orderId, string action, long expectedVersion, Guid correlationId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        var order = await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        if (action == "close" && order.State == "Closed" && await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_close_reconciliation where tenant_id=$1 and production_order_id=$2 and state='Closed')", token, tenant.Value, orderId)) return order;
        if (order.RowVersion != expectedVersion) throw new ManufacturingException("manufacturing.concurrency_conflict");
        if (action == "release" && order.QualityState is "Blocked" or "Pending") throw new ManufacturingException("manufacturing.quality_gate_pending");
        if ((action is "complete" or "cancel")
            && await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status in ('Pending','Unknown'))", token, tenant.Value, orderId))
            throw new ManufacturingException("manufacturing.output_recovery_required");
        if (action == "close")
        {
            if (order.CompletedQty < order.OrderedQty || await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_material_requirement where tenant_id=$1 and production_order_id=$2 and consumed_qty+returned_qty+scrapped_qty < issued_qty)", token, tenant.Value, orderId)) throw new ManufacturingException("manufacturing.close_blocked");
            if (await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status <> 'Committed')", token, tenant.Value, orderId)) throw new ManufacturingException("manufacturing.close_output_unreconciled");
            if (order.QualityState is "Blocked" or "Unknown" or "Pending") throw new ManufacturingException("manufacturing.close_quality_unreconciled");
            if (order.CostState is "Unknown" or "Pending") throw new ManufacturingException("manufacturing.close_cost_unreconciled");
            if (await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_operation where tenant_id=$1 and production_order_id=$2 and state <> 'Complete')", token, tenant.Value, orderId)) throw new ManufacturingException("manufacturing.close_operations_incomplete");
            var wip = await ScalarAsync<decimal>(context, "select coalesce((select sum(f.amount) from business_manufacturing.production_actual_cost_fact f where f.tenant_id=$1 and f.production_order_id=$2),0)-coalesce((select sum(p.final_value) from business_manufacturing.production_output p where p.tenant_id=$1 and p.production_order_id=$2 and p.inventory_receipt_status='Committed'),0)", token, tenant.Value, orderId);
            if (wip < 0) throw new ManufacturingException("manufacturing.wip_negative");
            if (Math.Abs(wip) > 0.000001m) throw new ManufacturingException("manufacturing.wip_unreconciled");
            var ledgerFactCount = await ScalarAsync<int>(context, "select count(*) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 and cost_category <> 'Material' and amount > 0", token, tenant.Value, orderId);
            if (ledgerFactCount > 0)
            {
                if (ledgerCloseRead is null) throw new ManufacturingException("manufacturing.ledger_provider_unavailable");
                var ledgerFacts = await ledgerCloseRead.GetManufacturingFactsAsync(tenant, new Shared.Primitives.Identifiers.LegalEntityId(order.LegalEntityId), orderId, token);
                if (ledgerFacts.Count != ledgerFactCount || ledgerFacts.Any(fact => fact.Status != "Posted" || fact.JournalEntryId is null || Math.Abs(fact.DebitTotal - fact.Amount) > 0.000001m || Math.Abs(fact.CreditTotal - fact.Amount) > 0.000001m)) throw new ManufacturingException("manufacturing.ledger_unposted");
            }
            await ExecuteAsync(context, "insert into business_manufacturing.production_close_reconciliation(tenant_id,id,production_order_id,material_issued_qty,material_accounted_qty,good_output_qty,scrap_qty,operation_completed,quality_state,cost_state,wip_amount,state,idempotency_key,closed_at) select $1,$3,$2,coalesce(sum(r.issued_qty),0),coalesce(sum(r.consumed_qty+r.returned_qty+r.scrapped_qty),0),o.completed_qty,o.scrap_qty,true,o.quality_state,o.cost_state,coalesce((select sum(f.amount) from business_manufacturing.production_actual_cost_fact f where f.tenant_id=$1 and f.production_order_id=$2),0)-coalesce((select sum(p.final_value) from business_manufacturing.production_output p where p.tenant_id=$1 and p.production_order_id=$2 and p.inventory_receipt_status='Committed'),0),'Ready',$4,now() from business_manufacturing.production_order o left join business_manufacturing.production_material_requirement r on r.tenant_id=o.tenant_id and r.production_order_id=o.id where o.tenant_id=$1 and o.id=$2 group by o.tenant_id,o.id,o.completed_qty,o.scrap_qty,o.quality_state,o.cost_state on conflict (tenant_id,production_order_id) do update set state='Ready',closed_at=excluded.closed_at,idempotency_key=excluded.idempotency_key", token, tenant.Value, orderId, Guid.CreateVersion7(), $"close:{orderId:D}:{expectedVersion}");
        }
        var state = ManufacturingRules.NextOrderState(order.State, action);
        await ExecuteAsync(context, "update business_manufacturing.production_order set state=$1,released_at=case when $1='Released' then now() else released_at end,updated_at=now(),row_version=row_version+1 where tenant_id=$2 and id=$3 and row_version=$4", token, state, tenant.Value, orderId, expectedVersion);
        if (action == "close") await ExecuteAsync(context, "update business_manufacturing.production_close_reconciliation set state='Closed',closed_at=coalesce(closed_at,now()) where tenant_id=$1 and production_order_id=$2", token, tenant.Value, orderId);
        var eventType = state switch { "Released" => "ProductionOrderReleasedV1", "InProgress" => "ProductionOrderStartedV1", "Closed" => "ProductionOrderClosedV1", _ => null };
        if (eventType is not null) context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), eventType, JsonSerializer.Serialize(new { productionOrderId = orderId, state }), tenant, DateTimeOffset.UtcNow, correlationId, orderId, "manufacturing"));
        return await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
    }, ct);

    public Task<IReadOnlyList<ProductionMaterialResponse>> ListMaterialsAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,product_variant_id,preferred_product_variant_id,required_qty,reserved_qty,issued_qty,consumed_qty,returned_qty,scrapped_qty,uom_code,state from business_manufacturing.production_material_requirement where tenant_id=$1 and production_order_id=$2 order by id", tenant.Value, orderId);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<ProductionMaterialResponse>(); while (await reader.ReadAsync(token)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetDecimal(8), reader.GetString(9), reader.GetString(10))); return (IReadOnlyList<ProductionMaterialResponse>)result;
    }, ct);

    public Task<(decimal? UnitCost, string? CurrencyCode)> GetMaterialReturnValuationAsync(
        TenantId tenant, Guid orderId, Guid requirementId, Guid productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, """
            select count(distinct f.currency_code),min(f.currency_code),
                   case when coalesce(sum(f.quantity),0)=0 then null else sum(f.amount)/sum(f.quantity) end
              from business_manufacturing.production_material_event e
              join business_manufacturing.production_actual_cost_fact f
                on f.tenant_id=e.tenant_id and f.production_order_id=$2
               and f.source_type='InventoryOperation' and f.cost_category='Material'
               and f.source_id=e.inventory_operation_id::text
             where e.tenant_id=$1 and e.requirement_id=$3 and e.product_variant_id=$4
               and e.event_type='Issued' and e.inventory_operation_id is not null
            """, tenant.Value, orderId, requirementId, productVariantId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token) || reader.GetInt64(0) == 0 || reader.IsDBNull(2))
            return (UnitCost: (decimal?)null, CurrencyCode: (string?)null);
        if (reader.GetInt64(0) != 1)
            throw new ManufacturingException("manufacturing.material_return_currency_mismatch");
        return (UnitCost: (decimal?)reader.GetDecimal(2), CurrencyCode: reader.GetString(1).Trim().ToUpperInvariant());
    }, ct);

    public Task<ProductionMaterialResponse> RecordMaterialAsync(TenantId tenant, Guid actor, Guid orderId, MaterialActionRequest request, Guid correlationId, CancellationToken ct,
        Shared.Contracts.Inventory.InventoryOperationSnapshot? inventoryEvidence = null) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        if (request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new ManufacturingException("manufacturing.material_event_invalid");
        if (request.EventType is not ("Reserved" or "Issued" or "Consumed" or "Returned" or "Scrapped")) throw new ManufacturingException("manufacturing.material_event_invalid");
        var material = await ReadMaterialAsync(context, tenant.Value, request.RequirementId, token) ?? throw new ManufacturingException("manufacturing.material_requirement_not_found");
        var orderLegalEntity = await ScalarAsync<Guid?>(context, "select legal_entity_id from business_manufacturing.production_order where tenant_id=$1 and id=$2 and state in ('Released','InProgress','OnHold')", token, tenant.Value, orderId) ?? throw new ManufacturingException("manufacturing.production_not_executable");
        if (request.EventType is "Issued" or "Returned")
        {
            if (inventoryEvidence is null || inventoryEvidence.OperationId != request.InventoryOperationId || inventoryEvidence.LegalEntityId != orderLegalEntity
                || !string.Equals(inventoryEvidence.Status, "Confirmed", StringComparison.Ordinal)
                || !string.Equals(inventoryEvidence.SourceModule, "manufacturing", StringComparison.OrdinalIgnoreCase)
                || inventoryEvidence.SourceDocumentId != orderId || !string.Equals(inventoryEvidence.IdempotencyKey, request.IdempotencyKey, StringComparison.Ordinal)
                || inventoryEvidence.ProductVariantId != (request.SubstituteProductVariantId ?? material.PreferredProductVariantId)
                || inventoryEvidence.BaseQuantity != decimal.Abs(request.Quantity * request.ConversionFactorSnapshot))
                throw new ManufacturingException("manufacturing.inventory_operation_mismatch");
        }
        var belongsToOrder = await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_material_requirement where tenant_id=$1 and id=$2 and production_order_id=$3)", token, tenant.Value, request.RequirementId, orderId); if (!belongsToOrder) throw new ManufacturingException("manufacturing.material_order_mismatch");
        var requestHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            request.RequirementId,
            request.Quantity,
            request.UomCode,
            request.EventType,
            request.SubstituteProductVariantId,
            request.WarehouseId,
            request.LocationId,
            request.EnteredUomId,
            request.ConversionFactorSnapshot,
            request.InventoryReservationId,
            request.InventoryOperationId
        }))).ToLowerInvariant();
        var replay = await ReadMaterialReplayAsync(context, tenant.Value, request.IdempotencyKey, token);
        if (replay is { } replayRow)
        {
            if (replayRow.RequirementId != request.RequirementId || replayRow.RequestHash is not null && !string.Equals(replayRow.RequestHash, requestHash, StringComparison.Ordinal)) throw new ManufacturingException("manufacturing.idempotency_conflict");
            return await ReadMaterialAsync(context, tenant.Value, request.RequirementId, token) ?? throw new ManufacturingException("manufacturing.material_requirement_not_found");
        }
        var authoritativeUnitCost = inventoryEvidence is { BaseQuantity: > 0 } && request.EventType == "Issued"
            ? Math.Abs(inventoryEvidence.ValuationAmount) / inventoryEvidence.BaseQuantity
            : (decimal?)null;
        var materialEventId = await ScalarAsync<Guid?>(context, "insert into business_manufacturing.production_material_event(tenant_id,id,requirement_id,event_type,quantity,uom_code,product_variant_id,inventory_operation_id,inventory_reservation_id,source_key,substitute_product_variant_id,unit_cost,currency_code,request_hash,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15) on conflict (tenant_id,source_key) do nothing returning id", token, tenant.Value, Guid.CreateVersion7(), request.RequirementId, request.EventType, request.Quantity, request.UomCode, request.SubstituteProductVariantId ?? material.PreferredProductVariantId, Db(request.InventoryOperationId), Db(request.InventoryReservationId), request.IdempotencyKey, Db(request.SubstituteProductVariantId), Db(authoritativeUnitCost), Db(inventoryEvidence?.CurrencyCode), requestHash, actor);
        if (materialEventId is null)
        {
            var concurrentReplay = await ReadMaterialReplayAsync(context, tenant.Value, request.IdempotencyKey, token) ?? throw new ManufacturingException("manufacturing.idempotency_conflict");
            if (concurrentReplay.RequirementId != request.RequirementId || concurrentReplay.RequestHash is not null && !string.Equals(concurrentReplay.RequestHash, requestHash, StringComparison.Ordinal)) throw new ManufacturingException("manufacturing.idempotency_conflict");
            return await ReadMaterialAsync(context, tenant.Value, request.RequirementId, token) ?? throw new ManufacturingException("manufacturing.material_requirement_not_found");
        }
        if (request.EventType is "Issued" or "Returned" && inventoryEvidence is { ValuationAmount: not 0, CurrencyCode: not null, OperationId: var inventoryOperationId })
        {
            var costFactId = Guid.CreateVersion7();
            var amount = request.EventType == "Returned" ? -Math.Abs(inventoryEvidence.ValuationAmount) : Math.Abs(inventoryEvidence.ValuationAmount);
            var insertedCostFact = await ExecuteCountAsync(context, "insert into business_manufacturing.production_actual_cost_fact(tenant_id,id,production_order_id,source_type,source_id,cost_category,amount,currency_code,quantity,source_date,idempotency_key) values($1,$2,$3,'InventoryOperation',$4,'Material',$5,$6,$7,current_date,$8) on conflict (tenant_id,idempotency_key) do nothing", token, tenant.Value, costFactId, orderId, inventoryOperationId.ToString("D"), amount, inventoryEvidence.CurrencyCode, inventoryEvidence.BaseQuantity, $"inventory-material:{inventoryOperationId:D}");
            if (insertedCostFact == 1)
                context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), "ProductionCostFactRecordedV1", JsonSerializer.Serialize(new { productionOrderId = orderId, costFactId, costCategory = "Material", amount, currencyCode = inventoryEvidence.CurrencyCode }), tenant, DateTimeOffset.UtcNow, correlationId, orderId, "manufacturing"));
            await RefreshVarianceAsync(context, tenant.Value, orderId, token);
        }
        var column = request.EventType switch { "Reserved" => "reserved_qty", "Issued" => "issued_qty", "Consumed" => "consumed_qty", "Returned" => "returned_qty", "Scrapped" => "scrapped_qty", _ => throw new ManufacturingException("manufacturing.material_event_invalid") };
        var issued = request.EventType == "Issued" ? material.IssuedQty + request.Quantity : material.IssuedQty; var consumed = request.EventType == "Consumed" ? material.ConsumedQty + request.Quantity : material.ConsumedQty; var returned = request.EventType == "Returned" ? material.ReturnedQty + request.Quantity : material.ReturnedQty; var scrapped = request.EventType == "Scrapped" ? material.ScrappedQty + request.Quantity : material.ScrappedQty;
        ManufacturingRules.ValidateMaterialConservation(issued, consumed, returned, scrapped);
        await ExecuteAsync(context, $"update business_manufacturing.production_material_requirement set {column}={column}+$1,state=case when issued_qty + case when $2='Issued' then $1 else 0 end >= required_qty and consumed_qty + case when $2='Consumed' then $1 else 0 end + returned_qty + case when $2='Returned' then $1 else 0 end + scrapped_qty + case when $2='Scrapped' then $1 else 0 end >= issued_qty + case when $2='Issued' then $1 else 0 end then 'Resolved' when consumed_qty + case when $2='Consumed' then $1 else 0 end > 0 then 'PartiallyConsumed' when issued_qty + case when $2='Issued' then $1 else 0 end > 0 then 'PartiallyIssued' when reserved_qty + case when $2='Reserved' then $1 else 0 end > 0 then 'Reserved' else state end where tenant_id=$3 and id=$4", token, request.Quantity, request.EventType, tenant.Value, request.RequirementId);
        await ExecuteAsync(context, "update business_manufacturing.production_order o set material_state=case when exists(select 1 from business_manufacturing.production_material_requirement r where r.tenant_id=o.tenant_id and r.production_order_id=o.id and r.state in ('Required','Short')) then 'Short' when exists(select 1 from business_manufacturing.production_material_requirement r where r.tenant_id=o.tenant_id and r.production_order_id=o.id and r.state not in ('Consumed','Resolved')) then 'PartiallyReady' else 'Resolved' end,cost_state=case when $3='Issued' and exists(select 1 from business_manufacturing.production_actual_cost_fact f where f.tenant_id=o.tenant_id and f.production_order_id=o.id) then 'Accumulating' else o.cost_state end,updated_at=now(),row_version=row_version+1 where o.tenant_id=$1 and o.id=$2", token, tenant.Value, orderId, request.EventType);
        context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), "MaterialConsumedForProductionV1", JsonSerializer.Serialize(new { productionOrderId = orderId, requirementId = request.RequirementId, eventType = request.EventType, quantity = request.Quantity, inventoryOperationId = request.InventoryOperationId, inventoryReservationId = request.InventoryReservationId }), tenant, DateTimeOffset.UtcNow, correlationId, orderId, "manufacturing"));
        return await ReadMaterialAsync(context, tenant.Value, request.RequirementId, token) ?? throw new ManufacturingException("manufacturing.material_requirement_not_found");
    }, ct);

    public Task<ProductionOrderOutputContext?> GetProductionOrderOutputContextAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select o.id,o.number,o.legal_entity_id,o.plant_id,o.product_variant_id,o.ordered_qty,o.uom_code,o.need_date,o.state,o.material_state,o.operation_state,o.quality_state,o.cost_state,o.completed_qty,o.scrap_qty,o.row_version,o.ordered_base_quantity,o.order_conversion_factor_snapshot,o.order_conversion_verified,p.time_zone from business_manufacturing.production_order o join business_manufacturing.plant p on p.tenant_id=o.tenant_id and p.id=o.plant_id where o.tenant_id=$1 and o.id=$2", tenant.Value, orderId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        var order = ReadOrder(reader);
        return new ProductionOrderOutputContext(order, reader.IsDBNull(16) ? null : reader.GetDecimal(16), reader.IsDBNull(17) ? null : reader.GetDecimal(17), reader.GetBoolean(18), reader.GetString(19));
    }, ct);

    public Task<ProductionOutputIntentSnapshot> PrepareOutputIntentAsync(TenantId tenant, Guid actor, Guid orderId, OutputReportRequest request,
        decimal provisionalValue, string currencyCode, Guid productVariantId, CancellationToken ct, decimal? expectedTotalCost = null) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new ManufacturingException("manufacturing.idempotency_required");
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        var requestHash = HashOutputRequest(orderId, request);
        var existing = await ReadOutputIntentAsync(context, tenant.Value, request.IdempotencyKey, token);
        if (existing is not null)
        {
            if (!IsOutputRequestHashCompatible(existing, orderId, request, requestHash)) throw new ManufacturingException("manufacturing.idempotency_conflict");
            return existing;
        }
        if (await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status in ('Pending','Unknown'))", token, tenant.Value, orderId))
            throw new ManufacturingException("manufacturing.output_recovery_required");

        var orderContext = await ReadOutputOrderContextAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        var order = orderContext.Order;
        if (!orderContext.ConversionVerified || orderContext.OrderedBaseQuantity is null or <= 0m
            || orderContext.OrderConversionFactorSnapshot is null or <= 0m)
            throw new ManufacturingException("manufacturing.output_conversion_history_unverified");
        if (order.State is not ("Released" or "InProgress" or "OnHold"))
            throw new ManufacturingException("manufacturing.production_not_executable");
        var configuredCurrency = await ScalarAsync<string?>(context,
            "select base_currency_code from platform.legal_entity where tenant_id=$1 and id=$2", token, tenant.Value, order.LegalEntityId);
        if (string.IsNullOrWhiteSpace(configuredCurrency)) throw new ManufacturingException("manufacturing.legal_entity_currency_missing");
        if (request.EffectiveDate is null) throw new ManufacturingException("manufacturing.output_effective_date_required");
        var currentCost = await GetProductionCostInContextAsync(context, tenant.Value, orderId, token);
        if (expectedTotalCost is { } expected && currentCost.TotalCost != expected)
            throw new ManufacturingException("manufacturing.concurrency_conflict");
        if (!string.Equals(currentCost.CurrencyCode, configuredCurrency.Trim(), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(currencyCode.Trim(), configuredCurrency.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ManufacturingException("manufacturing.cost_currency_requires_base_snapshot");
        if (request.ConversionFactorSnapshot <= 0m) throw new ManufacturingException("manufacturing.output_uom_invalid");
        var baseQuantity = request.Quantity * request.ConversionFactorSnapshot;
        var orderUomQuantity = baseQuantity / orderContext.OrderConversionFactorSnapshot.Value;
        var policyResolution = await ResolveOutputCostAllocationAsync(context, tenant.Value, orderId, request.OutputType,
            productVariantId, request.EffectiveDate.Value, token);
        Guid? allocationPolicyId = null;
        int? allocationPolicyVersion = null;
        Guid? allocationPolicyLineId = null;
        decimal? allocatedCostSnapshot = null;
        var unitCostSnapshot = provisionalValue;
        if (policyResolution is { } allocation)
        {
            if (!string.Equals(allocation.Policy.CurrencyCode, currencyCode.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ManufacturingException("manufacturing.output_cost_currency_mismatch");
            var rules = allocation.Policy.Lines.Select(line => new OutputCostAllocationRule(line.Id, line.OutputType,
                line.ProductVariantId, line.PlannedBaseQuantity, line.AllocationBasis, line.AllocationValue)).ToArray();
            var outputAllocationCost = await GetOutputAllocationCostInContextAsync(context, tenant.Value, orderId,
                allocation.Policy.LossTreatment, token);
            var result = ManufacturingOutputCostAllocation.Allocate(outputAllocationCost, allocation.Policy.LossTreatment,
                allocation.Policy.ResidualTreatment, rules, allocation.Rule, allocation.PriorValue, allocation.PriorQuantity, baseQuantity);
            unitCostSnapshot = result.UnitCost;
            allocatedCostSnapshot = result.AllocatedValue;
            allocationPolicyId = allocation.Policy.Id;
            allocationPolicyVersion = allocation.Policy.Version;
            allocationPolicyLineId = allocation.Rule.Id;
        }
        else
        {
            if (request.OutputType != "Good" || await RequiresOutputCostAllocationInContextAsync(context, tenant.Value, orderId, token))
                throw new ManufacturingException("manufacturing.output_cost_allocation_required");
            (decimal Value, decimal Quantity) committed;
            await using (var committedCommand = Command(context,
                "select coalesce(sum(final_value),0),coalesce(sum(base_quantity),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and output_type='Good' and inventory_receipt_status='Committed'",
                tenant.Value, orderId))
            await using (var committedReader = await committedCommand.ExecuteReaderAsync(token))
            {
                if (!await committedReader.ReadAsync(token)) throw new ManufacturingException("manufacturing.output_cost_source_missing");
                committed = (committedReader.GetDecimal(0), committedReader.GetDecimal(1));
            }
            unitCostSnapshot = ManufacturingOutputValuationPolicy.GetGoodOutputUnitCost(currentCost.TotalCost, committed.Value,
                orderContext.OrderedBaseQuantity.Value, committed.Quantity, baseQuantity);
        }
        if (unitCostSnapshot <= 0m) throw new ManufacturingException("manufacturing.output_cost_source_missing");
        if (request.OutputType == "Good")
        {
            var committedBase = await ScalarAsync<decimal>(context, "select coalesce(sum(base_quantity),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and output_type='Good' and inventory_receipt_status='Committed'", token, tenant.Value, orderId);
            if (committedBase + baseQuantity > orderContext.OrderedBaseQuantity.Value) throw new ManufacturingException("manufacturing.output_exceeds_order");
        }
        var outputProductVariantId = productVariantId;
        var id = Guid.CreateVersion7();
        var normalizedRequest = request with { ProductVariantId = outputProductVariantId, InventoryOperationId = null, ProvisionalValue = unitCostSnapshot, CurrencyCode = currencyCode.Trim().ToUpperInvariant() };
        var provisionalTotalValue = allocatedCostSnapshot ?? decimal.Round(unitCostSnapshot * baseQuantity, 6, MidpointRounding.ToEven);
        if (!orderContext.ConversionVerified || await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and inventory_receipt_status='Committed' and not conversion_snapshot_verified)", token, tenant.Value, orderId))
            throw new ManufacturingException("manufacturing.output_conversion_history_unverified");
        await ExecuteAsync(context, "insert into business_manufacturing.production_output(tenant_id,id,production_order_id,operation_id,product_variant_id,output_type,quantity,uom_code,inventory_receipt_status,lot_id,serial_id,provisional_value,unit_cost_snapshot,currency_code,idempotency_key,request_hash,actor_id,request_payload,conversion_factor_snapshot,base_quantity,order_uom_quantity,conversion_snapshot_verified,reported_at,allocation_policy_id,allocation_policy_version,allocation_policy_line_id,effective_date) values($1,$2,$3,$4,$5,$6,$7,$8,'Pending',$9,$10,$11,$12,$13,$14,$15,$16,$17::jsonb,$18,$19,$20,true,now(),$21,$22,$23,$24)", token,
            tenant.Value, id, orderId, Db(request.OperationId), outputProductVariantId, request.OutputType, request.Quantity, request.UomCode, Db(request.LotId), Db(request.SerialId), Db(provisionalTotalValue), unitCostSnapshot, currencyCode.Trim().ToUpperInvariant(), request.IdempotencyKey, requestHash, actor,
            JsonSerializer.Serialize(normalizedRequest), request.ConversionFactorSnapshot, baseQuantity, orderUomQuantity, Db(allocationPolicyId), Db(allocationPolicyVersion), Db(allocationPolicyLineId), request.EffectiveDate.Value);
        if (allocationPolicyId is { } policyId && allocationPolicyLineId is { } policyLineId && allocationPolicyVersion is { } policyVersion)
        {
            var allocationId = Guid.CreateVersion7();
            var allocationRecord = new OutputCostAllocationResponse(allocationId, orderId, id, policyResolution!.Value.Rule.Basis,
                policyResolution.Value.Rule.Value, allocatedCostSnapshot!.Value, currencyCode.Trim().ToUpperInvariant(), $"output-allocation:{request.IdempotencyKey}");
            await ExecuteAsync(context, "insert into business_manufacturing.production_cost_allocation(tenant_id,id,production_order_id,output_id,allocation_basis,allocation_value,allocated_amount,currency_code,idempotency_key,policy_id,policy_version,policy_line_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)", token,
                tenant.Value, allocationId, orderId, id, allocationRecord.AllocationBasis, allocationRecord.AllocationValue,
                allocationRecord.AllocatedAmount, allocationRecord.CurrencyCode, allocationRecord.IdempotencyKey, policyId, policyVersion, policyLineId);
            await AuditAsync(context, tenant.Value, "ProductionCostAllocation", allocationId, "reserved_for_output", actor, null,
                new { allocation = allocationRecord, policyId, policyVersion, policyLineId }, token);
        }
        return new ProductionOutputIntentSnapshot(new ProductionOutputResponse(id, orderId, outputProductVariantId, request.Quantity, request.OutputType, "Pending", request.IdempotencyKey),
            normalizedRequest, baseQuantity, orderUomQuantity, request.ConversionFactorSnapshot, unitCostSnapshot, currencyCode.Trim().ToUpperInvariant(), requestHash, null, true,
            AllocationPolicyId: allocationPolicyId, AllocationPolicyVersion: allocationPolicyVersion, AllocationPolicyLineId: allocationPolicyLineId, AllocatedCostSnapshot: provisionalTotalValue);
    }, ct);

    public Task<ProductionOutputResponse> CommitOutputIntentAsync(TenantId tenant, Guid actor, Guid orderId, ProductionOutputIntentSnapshot intent,
        Guid inventoryOperationId, Shared.Contracts.Inventory.InventoryOperationSnapshot inventoryEvidence, Guid correlationId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        var request = intent.Request;
        var persistedIntent = await ReadOutputIntentAsync(context, tenant.Value, request.IdempotencyKey, token, forUpdate: true)
            ?? throw new ManufacturingException("manufacturing.output_recovery_required");
        if (persistedIntent.Response.Id != intent.Response.Id || persistedIntent.Response.ProductionOrderId != orderId
            || persistedIntent.Request != intent.Request
            || persistedIntent.BaseQuantity != intent.BaseQuantity
            || persistedIntent.OrderUomQuantity != intent.OrderUomQuantity
            || persistedIntent.ConversionFactorSnapshot != intent.ConversionFactorSnapshot
            || persistedIntent.UnitCostSnapshot != intent.UnitCostSnapshot
            || persistedIntent.AllocationPolicyId != intent.AllocationPolicyId
            || persistedIntent.AllocationPolicyVersion != intent.AllocationPolicyVersion
            || persistedIntent.AllocationPolicyLineId != intent.AllocationPolicyLineId
            || persistedIntent.AllocatedCostSnapshot != intent.AllocatedCostSnapshot
            || !string.Equals(persistedIntent.CurrencyCode, intent.CurrencyCode, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(persistedIntent.RequestHash, intent.RequestHash, StringComparison.Ordinal))
            throw new ManufacturingException("manufacturing.output_recovery_required");
        if (persistedIntent.Response.ReceiptStatus == "Committed")
            return persistedIntent.Response with { ReceiptStatus = "Committed" };
        if (persistedIntent.Response.ReceiptStatus is not ("Pending" or "Unknown")
            || !persistedIntent.ConversionVerified || persistedIntent.BaseQuantity is null or <= 0m
            || persistedIntent.OrderUomQuantity is null or <= 0m || persistedIntent.ConversionFactorSnapshot is null or <= 0m
            || persistedIntent.UnitCostSnapshot is null or <= 0m || string.IsNullOrWhiteSpace(persistedIntent.CurrencyCode))
            throw new ManufacturingException("manufacturing.output_recovery_required");

        request = persistedIntent.Request;
        var orderContext = await ReadOutputOrderContextAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        var order = orderContext.Order;
        if (!orderContext.ConversionVerified || orderContext.OrderedBaseQuantity is null or <= 0m
            || orderContext.OrderConversionFactorSnapshot is null or <= 0m)
            throw new ManufacturingException("manufacturing.output_conversion_history_unverified");

        var intentBaseQuantity = persistedIntent.BaseQuantity.Value;
        var intentConversionFactor = persistedIntent.ConversionFactorSnapshot.Value;
        var expectedValue = decimal.Round(persistedIntent.UnitCostSnapshot.Value * intentBaseQuantity, 6, MidpointRounding.ToEven);
        var currencyMismatch = inventoryEvidence.CurrencyCode is null
            || !string.Equals(inventoryEvidence.CurrencyCode.Trim(), persistedIntent.CurrencyCode.Trim(), StringComparison.OrdinalIgnoreCase);
        if (inventoryEvidence.OperationId != inventoryOperationId || !string.Equals(inventoryEvidence.Status, "Confirmed", StringComparison.Ordinal)
            || inventoryEvidence.LegalEntityId != order.LegalEntityId || !string.Equals(inventoryEvidence.SourceModule, "manufacturing", StringComparison.OrdinalIgnoreCase)
            || inventoryEvidence.SourceDocumentId != orderId || !string.Equals(inventoryEvidence.IdempotencyKey, request.IdempotencyKey, StringComparison.Ordinal)
            || inventoryEvidence.ProductVariantId != request.ProductVariantId || inventoryEvidence.BaseQuantity != intentBaseQuantity
            || inventoryEvidence.WarehouseId != request.WarehouseId || inventoryEvidence.LocationId != request.LocationId
            || inventoryEvidence.EnteredUomId != request.EnteredUomId
            || inventoryEvidence.ConversionFactorSnapshot != intentConversionFactor
            || inventoryEvidence.LotId != request.LotId || inventoryEvidence.SerialId != request.SerialId
            || currencyMismatch
            || inventoryEvidence.ValuationAmount != expectedValue)
            throw new ManufacturingException("manufacturing.inventory_operation_mismatch");

        var sourceCost = await ReadOutputWipAuthorityAsync(context, tenant.Value, orderId, token);
        if (!sourceCost.HasCost || sourceCost.TotalCost <= 0m)
            throw new ManufacturingException("manufacturing.output_cost_source_missing");
        if (!string.Equals(sourceCost.CurrencyCode, persistedIntent.CurrencyCode.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ManufacturingException("manufacturing.output_cost_currency_mismatch");
        if (persistedIntent.AllocationPolicyId is { } policyId)
        {
            if (persistedIntent.AllocationPolicyVersion is null || persistedIntent.AllocationPolicyLineId is null
                || persistedIntent.AllocatedCostSnapshot != expectedValue)
                throw new ManufacturingException("manufacturing.output_recovery_required");
            var persistedAllocation = await ScalarAsync<decimal?>(context,
                "select allocated_amount from business_manufacturing.production_cost_allocation where tenant_id=$1 and output_id=$2 and policy_id=$3 and policy_version=$4 and policy_line_id=$5",
                token, tenant.Value, persistedIntent.Response.Id, policyId, persistedIntent.AllocationPolicyVersion.Value, persistedIntent.AllocationPolicyLineId.Value);
            if (persistedAllocation != expectedValue) throw new ManufacturingException("manufacturing.output_recovery_required");
        }
        else if (persistedIntent.AllocationPolicyVersion is not null || persistedIntent.AllocationPolicyLineId is not null)
            throw new ManufacturingException("manufacturing.output_recovery_required");
        var committedOutput = await ReadCommittedOutputAuthorityAsync(context, tenant.Value, orderId, persistedIntent.Response.Id, persistedIntent.CurrencyCode, token);
        if (!committedOutput.CurrencyConsistent)
            throw new ManufacturingException("manufacturing.output_cost_currency_mismatch");
        if (committedOutput.AllocatedValue + expectedValue > sourceCost.TotalCost)
            throw new ManufacturingException("manufacturing.output_cost_exceeds_approved");

        var updated = await ExecuteCountAsync(context, "update business_manufacturing.production_output set inventory_operation_id=$1,inventory_receipt_status='Committed',final_value=$2,currency_code=$3 where tenant_id=$4 and id=$5 and production_order_id=$6 and idempotency_key=$7 and request_hash is not distinct from $8 and inventory_receipt_status in ('Pending','Unknown')", token,
            inventoryOperationId, inventoryEvidence.ValuationAmount, persistedIntent.CurrencyCode.Trim().ToUpperInvariant(), tenant.Value, persistedIntent.Response.Id, orderId, request.IdempotencyKey, Db(persistedIntent.RequestHash));
        if (updated == 0)
        {
            var existing = await ReadOutputIntentAsync(context, tenant.Value, request.IdempotencyKey, token)
                ?? throw new ManufacturingException("manufacturing.output_recovery_required");
            if (!IsOutputRequestHashCompatible(existing, orderId, request, HashOutputRequest(orderId, request))) throw new ManufacturingException("manufacturing.idempotency_conflict");
            return existing.Response;
        }
        if (request.OutputType == "Good")
            await ExecuteAsync(context, "update business_manufacturing.production_order set completed_qty=completed_qty+$1,state=case when completed_qty+$1 >= ordered_qty then 'Completed' else state end,updated_at=now(),row_version=row_version+1 where tenant_id=$2 and id=$3", token,
                persistedIntent.OrderUomQuantity.Value, tenant.Value, orderId);
        context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), "ProductionOutputReportedV1", JsonSerializer.Serialize(new { legalEntityId = order.LegalEntityId, productionOrderId = orderId, outputId = persistedIntent.Response.Id, productVariantId = request.ProductVariantId, quantity = request.Quantity, outputType = request.OutputType }), tenant, DateTimeOffset.UtcNow, correlationId, orderId, "manufacturing"));
        return persistedIntent.Response with { ReceiptStatus = "Committed" };
    }, ct);

    public Task<ProductionOutputIntentSnapshot?> GetOutputIntentReplayAsync(TenantId tenant, Guid orderId, OutputReportRequest request, CancellationToken ct) =>
        coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            if (string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new ManufacturingException("manufacturing.idempotency_required");
            var existing = await ReadOutputIntentAsync(context, tenant.Value, request.IdempotencyKey, token);
            if (existing is null) return null;
            if (!IsOutputRequestHashCompatible(existing, orderId, request, HashOutputRequest(orderId, request)))
                throw new ManufacturingException("manufacturing.idempotency_conflict");
            if (existing.Response.ProductionOrderId != orderId) throw new ManufacturingException("manufacturing.idempotency_conflict");
            return existing;
        }, ct);

    public Task<bool> IsOutputProductAllowedAsync(TenantId tenant, Guid orderId, Guid productVariantId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        return await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.production_order where tenant_id=$1 and id=$2 and product_variant_id=$3) or exists(select 1 from business_manufacturing.production_definition_snapshot s join business_manufacturing.formula_output_line o on o.tenant_id=s.tenant_id and o.formula_version_id=s.formula_version_id where s.tenant_id=$1 and s.production_order_id=$2 and o.product_variant_id=$3)", token, tenant.Value, orderId, productVariantId);
    }, ct);

    public async Task<IReadOnlyList<Shared.Contracts.Catalog.CatalogAllowedUom>> GetOutputAllowedUomsAsync(TenantId tenant, Guid orderId, Guid productVariantId, DateOnly effectiveDate, CancellationToken ct)
    {
        if (catalogCapabilities is null) throw new ManufacturingException("manufacturing.output_uom_unavailable");
        var legalEntityId = await GetProductionOrderLegalEntityAsync(tenant, orderId, ct) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        var effectiveAt = new DateTimeOffset(effectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return await catalogCapabilities.GetAllowedUomsAsync(tenant, productVariantId, effectiveAt, legalEntityId, ct);
    }

    public Task<bool> IsOutputWarehouseInPlantScopeAsync(TenantId tenant, Guid orderId, Guid warehouseId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        async (context, token) => await ScalarAsync<bool>(context, """
            select not exists (
                       select 1 from business_manufacturing.plant_warehouse_scope s
                       join business_manufacturing.production_order o on o.tenant_id=s.tenant_id and o.plant_id=s.plant_id
                       where o.tenant_id=$1 and o.id=$2
                   )
                   or exists (
                       select 1 from business_manufacturing.plant_warehouse_scope s
                       join business_manufacturing.production_order o on o.tenant_id=s.tenant_id and o.plant_id=s.plant_id
                       where o.tenant_id=$1 and o.id=$2 and s.warehouse_id=$3 and s.active
                   )
            """, token, tenant.Value, orderId, warehouseId), ct);

    public Task<(bool IsRestricted, IReadOnlySet<Guid> WarehouseIds)> GetOutputPlantWarehouseScopeAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant,
        async (context, token) =>
        {
            var rows = new HashSet<Guid>();
            await using var command = Command(context, "select s.warehouse_id,s.active from business_manufacturing.plant_warehouse_scope s join business_manufacturing.production_order o on o.tenant_id=s.tenant_id and o.plant_id=s.plant_id where o.tenant_id=$1 and o.id=$2", tenant.Value, orderId);
            var restricted = false;
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                restricted = true;
                if (reader.GetBoolean(1)) rows.Add(reader.GetGuid(0));
            }
            return (restricted, (IReadOnlySet<Guid>)rows);
        }, ct);

    public async Task ValidateOutputRequestAsync(TenantId tenant, Guid orderId, Guid productVariantId, decimal quantity, string outputType = "Good", CancellationToken ct = default)
    {
        _ = await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var order = await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
            if (quantity <= 0m) throw new ManufacturingException("manufacturing.output_invalid");
            if (outputType == "Good" && order.QualityState is "Blocked" or "Pending") throw new ManufacturingException("manufacturing.quality_gate_pending");
            if (outputType is not ("Good" or "CoProduct" or "ByProduct")) throw new ManufacturingException("manufacturing.output_type_invalid");
            if (!await ScalarAsync<bool>(context, "select ($4='Good' and exists(select 1 from business_manufacturing.production_order where tenant_id=$1 and id=$2 and product_variant_id=$3)) or exists(select 1 from business_manufacturing.production_definition_snapshot s join business_manufacturing.formula_output_line o on o.tenant_id=s.tenant_id and o.formula_version_id=s.formula_version_id where s.tenant_id=$1 and s.production_order_id=$2 and o.product_variant_id=$3 and o.output_type=$4)", token, tenant.Value, orderId, productVariantId, outputType)) throw new ManufacturingException("manufacturing.output_product_not_allowed");
            return true;
        }, ct);
    }

    public Task<ProductionOutputResponse?> GetOutputByKeyAsync(TenantId tenant, string key, CancellationToken ct) => coordinator.ExecuteAsync(tenant, (context, token) => ReadOutputByKeyAsync(context, tenant.Value, key, token), ct);

    public Task<PlanningRunResponse> CreatePlanningRunAsync(TenantId tenant, Guid actor, CreatePlanningRunRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.planning_run(tenant_id,id,legal_entity_id,plant_id,horizon_start,horizon_end,as_of,policy_version,source_watermark,state,created_by) values($1,$2,$3,$4,$5,$6,now(),$7,jsonb_build_object('createdAt',now()),'Draft',$8)", token, tenant.Value, id, request.LegalEntityId, Db(request.PlantId), request.HorizonStart, request.HorizonEnd, request.PolicyVersion, actor); return new PlanningRunResponse(id, request.LegalEntityId, request.PlantId, request.HorizonStart, request.HorizonEnd, "Draft", 0, 0, 0);
    }, ct);

    public async Task AddPlanningDemandAsync(TenantId tenant, Guid runId, PlanningDemandRequest request, CancellationToken ct)
    {
        await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var state = await ScalarAsync<string?>(context, "select state from business_manufacturing.planning_run where tenant_id=$1 and id=$2", token, tenant.Value, runId) ?? throw new ManufacturingException("manufacturing.planning_run_not_found"); if (state != "Draft") throw new ManufacturingException("manufacturing.planning_run_immutable");
            await ExecuteAsync(context, "insert into business_manufacturing.planning_demand(tenant_id,id,planning_run_id,product_variant_id,plant_id,source_type,source_ref,need_date,quantity,uom_code,consumed_forecast_qty) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, Guid.CreateVersion7(), runId, request.ProductVariantId, Db(request.PlantId), request.SourceType, request.SourceRef, request.NeedDate, request.Quantity, request.UomCode, request.ConsumedForecastQty);
            return true;
        }, ct);
    }

    public Task<PlanningRunResponse> RunPlanningAsync(TenantId tenant, Guid actor, Guid runId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        var run = await ReadPlanningRunAsync(context, tenant.Value, runId, token) ?? throw new ManufacturingException("manufacturing.planning_run_not_found"); if (run.State is not ("Draft" or "Completed")) throw new ManufacturingException("manufacturing.planning_run_not_runnable");
        await ExecuteAsync(context, "update business_manufacturing.planning_run set state='Running',started_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, runId);
        await ExecuteAsync(context, "delete from business_manufacturing.mrp_pegging_link where tenant_id=$1 and planned_supply_id in (select id from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2 and state='Suggested')", token, tenant.Value, runId);
        await ExecuteAsync(context, "delete from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2 and state='Suggested'", token, tenant.Value, runId);
        await ExecuteAsync(context, "delete from business_manufacturing.planning_exception where tenant_id=$1 and planning_run_id=$2", token, tenant.Value, runId);
        await ExecuteAsync(context, "delete from business_manufacturing.mrp_pegging_link where tenant_id=$1 and planning_run_id=$2 and demand_id in (select id from business_manufacturing.planning_demand where tenant_id=$1 and planning_run_id=$2 and parent_demand_id is not null)", token, tenant.Value, runId);
        // Nested dependent demands reference one another. Detach the rows in
        // the replacement snapshot before deleting them; an immediate
        // self-FK otherwise makes a rerun fail when a child has children.
        await ExecuteAsync(context, "update business_manufacturing.planning_demand set parent_demand_id=null where tenant_id=$1 and planning_run_id=$2 and parent_demand_id is not null", token, tenant.Value, runId);
        await ExecuteAsync(context, "delete from business_manufacturing.planning_demand where tenant_id=$1 and planning_run_id=$2 and source_type='Dependent'", token, tenant.Value, runId);
        var demands = await ReadPlanningDemandsAsync(context, tenant.Value, runId, token);
        await ExpandDependentDemandsAsync(context, tenant.Value, run, token);
        demands = await ReadPlanningDemandsAsync(context, tenant.Value, runId, token);
        var firmedSupplies = new List<(Guid Id, Guid ProductVariantId, Guid? PlantId, DateOnly NeedDate, decimal Quantity, string UomCode)>();
        await using (var firmedCommand = Command(context, "select id,product_variant_id,plant_id,need_date,quantity,uom_code from business_manufacturing.planned_supply where tenant_id=$1 and state='Firmed' order by need_date,id", tenant.Value))
        await using (var firmedReader = await firmedCommand.ExecuteReaderAsync(token))
        {
            while (await firmedReader.ReadAsync(token))
                firmedSupplies.Add((firmedReader.GetGuid(0), firmedReader.GetGuid(1), firmedReader.IsDBNull(2) ? null : firmedReader.GetGuid(2), firmedReader.GetFieldValue<DateOnly>(3), firmedReader.GetDecimal(4), firmedReader.GetString(5)));
        }
        var firmedRemaining = firmedSupplies.ToDictionary(row => row.Id, row => row.Quantity);
        // Keep inventory pools scoped to the planning demand's product, plant and UOM,
        // and to each warehouse returned by Inventory. A product-only pool can let one
        // plant or warehouse consume stock that belongs to another planning scope.
        var stockRemaining = new Dictionary<(Guid ProductVariantId, Guid? PlantId, string UomCode, Guid WarehouseId), decimal>();

        foreach (var demandGroup in demands.GroupBy(demand => new { demand.ProductVariantId, demand.PlantId, demand.NeedDate, demand.UomCode }).OrderBy(group => group.Key.NeedDate))
        {
            var forecastDemands = demandGroup.Where(demand => string.Equals(demand.SourceType, "Forecast", StringComparison.OrdinalIgnoreCase)).OrderBy(demand => demand.Id).ToList();
            var forecast = forecastDemands.Sum(demand => demand.Quantity);
            var acceptedDemand = demandGroup.Where(demand => !string.Equals(demand.SourceType, "Forecast", StringComparison.OrdinalIgnoreCase)).Sum(demand => demand.Quantity);
            var explicitConsumedForecast = forecastDemands.Sum(demand => demand.ConsumedForecastQty);
            // Accepted demand consumes the matching forecast bucket; standalone demand on
            // another date remains additive. Preserve explicit source consumption while
            // filling the missing overlap from the owner-published accepted demand.
            var consumedForecast = Math.Min(forecast, Math.Max(explicitConsumedForecast, acceptedDemand));
            if (forecastDemands.Count > 0 && consumedForecast != explicitConsumedForecast)
            {
                var remainingForecastConsumption = consumedForecast;
                foreach (var forecastDemand in forecastDemands)
                {
                    var allocatedConsumption = Math.Min(forecastDemand.Quantity, remainingForecastConsumption);
                    await ExecuteAsync(context, "update business_manufacturing.planning_demand set consumed_forecast_qty=$1 where tenant_id=$2 and id=$3", token, allocatedConsumption, tenant.Value, forecastDemand.Id);
                    remainingForecastConsumption -= allocatedConsumption;
                }
            }
            var remainingForecast = Math.Max(0m, forecast - consumedForecast);
            // Accepted demand consumes the matching forecast bucket; it does not
            // erase the unconsumed forecast. Therefore forecast 1,000 + accepted
            // sales 600 produces a gross requirement of 1,000, not 400.
            var grossRequirement = acceptedDemand + remainingForecast;
            var policy = await ReadPlanningPolicyAsync(context, tenant.Value, run.LegalEntityId, demandGroup.Key.ProductVariantId, token);
            var preNetted = demandGroup.Any(item => item.StockAllocatedQty > 0m || item.UncoveredQty > 0m);
            // The persisted stock allocation is the only stock deduction. Keep
            // the gross requirement here so the supply residual subtracts it
            // exactly once; using the uncovered quantity as the denominator
            // would double-deduct finished/component stock.
            var planningRequirement = grossRequirement + policy.SafetyStock;
            if (forecast > 0 && acceptedDemand > 0 && consumedForecast > 0)
                await ExecuteAsync(context, "insert into business_manufacturing.planning_exception(tenant_id,id,planning_run_id,product_variant_id,exception_type,severity,need_date,quantity,message) select $1,$2,$3,$4,'ForecastOverlap','Info',$5,$6,'Accepted demand consumed a same-bucket forecast quantity; gross requirement was preserved.' where not exists(select 1 from business_manufacturing.planning_exception where tenant_id=$1 and planning_run_id=$3 and product_variant_id=$4 and exception_type='ForecastOverlap' and need_date=$5)", token, tenant.Value, Guid.CreateVersion7(), runId, demandGroup.Key.ProductVariantId, demandGroup.Key.NeedDate, consumedForecast);
            var warehouseScope = await ReadPlantWarehouseScopeAsync(context, tenant.Value, demandGroup.Key.PlantId, token);
            var availability = inventoryCapabilities is null
                ? []
                : await inventoryCapabilities.GetAvailabilityAsync(tenant.Value, run.LegalEntityId, demandGroup.Key.ProductVariantId, true, token);
            var stockPools = availability
                .Where(row => string.Equals(row.BaseUnitCode, demandGroup.Key.UomCode, StringComparison.OrdinalIgnoreCase))
                .Where(row => !warehouseScope.HasScope || warehouseScope.WarehouseIds.Contains(row.WarehouseId))
                .Select(row =>
                {
                    var key = (demandGroup.Key.ProductVariantId, demandGroup.Key.PlantId, demandGroup.Key.UomCode, row.WarehouseId);
                    return (key, available: stockRemaining.TryGetValue(key, out var remaining) ? remaining : row.Available);
                })
                .ToList();
            var committedSupply = 0m;
            var supplyAllocations = new List<(Guid Id, decimal Quantity)>();
            foreach (var supply in firmedSupplies.Where(row => row.ProductVariantId == demandGroup.Key.ProductVariantId
                && row.PlantId == demandGroup.Key.PlantId && row.UomCode == demandGroup.Key.UomCode && row.NeedDate <= demandGroup.Key.NeedDate))
            {
                var remaining = firmedRemaining[supply.Id];
                if (remaining <= 0) continue;
                var allocation = Math.Min(remaining, Math.Max(0m, planningRequirement - committedSupply));
                if (allocation <= 0) break;
                firmedRemaining[supply.Id] = remaining - allocation;
                committedSupply += allocation;
                supplyAllocations.Add((supply.Id, allocation));
            }
            var stockAllocation = preNetted ? demandGroup.Sum(item => item.StockAllocatedQty) : 0m;
            if (!preNetted)
                foreach (var pool in stockPools)
                {
                    var allocation = Math.Min(pool.available, Math.Max(0m, planningRequirement - committedSupply - stockAllocation));
                    stockRemaining[pool.key] = pool.available - allocation;
                    stockAllocation += allocation;
                    if (stockAllocation >= planningRequirement - committedSupply) break;
                }
            var residual = Math.Max(0m, planningRequirement - committedSupply - stockAllocation);
            var demand = demandGroup.FirstOrDefault(item => string.Equals(item.SourceType, "Forecast", StringComparison.OrdinalIgnoreCase)) is var selectedForecastDemand && selectedForecastDemand.Id != Guid.Empty ? selectedForecastDemand : demandGroup.First();
            foreach (var lateSupply in firmedSupplies.Where(row => row.ProductVariantId == demandGroup.Key.ProductVariantId && row.PlantId == demandGroup.Key.PlantId && row.UomCode == demandGroup.Key.UomCode && row.NeedDate > demandGroup.Key.NeedDate && firmedRemaining[row.Id] > 0))
                await ExecuteAsync(context, "insert into business_manufacturing.planning_exception(tenant_id,id,planning_run_id,product_variant_id,exception_type,severity,need_date,quantity,message) select $1,$2,$3,$4,'LateSupply','Warning',$5,$6,$7 where not exists(select 1 from business_manufacturing.planning_exception where tenant_id=$1 and planning_run_id=$3 and product_variant_id=$4 and exception_type='LateSupply' and need_date=$5 and message=$7)", token, tenant.Value, Guid.CreateVersion7(), runId, demandGroup.Key.ProductVariantId, lateSupply.NeedDate, lateSupply.Quantity, $"Firmed supply {lateSupply.Id:D} arrives after the demand date.");
            foreach (var allocation in supplyAllocations)
                await ExecuteAsync(context, "insert into business_manufacturing.mrp_pegging_link(tenant_id,id,planning_run_id,demand_id,planned_supply_id,allocated_qty) values($1,$2,$3,$4,$5,$6)", token, tenant.Value, Guid.CreateVersion7(), runId, demand.Id, allocation.Id, allocation.Quantity);
            if (residual <= 0) continue;
            var otherPlantWarehouses = warehouseScope.HasScope ? await ReadOtherPlantWarehousesAsync(context, tenant.Value, demandGroup.Key.PlantId, token) : [];
            var transferWarehouse = availability.Where(row => otherPlantWarehouses.Contains(row.WarehouseId) && string.Equals(row.BaseUnitCode, demandGroup.Key.UomCode, StringComparison.OrdinalIgnoreCase) && row.Available > 0).OrderByDescending(row => row.Available).Select(row => (Guid?)row.WarehouseId).FirstOrDefault();
            var supplyType = transferWarehouse is not null ? "Transfer" : await ResolvePlanningSupplyTypeAsync(context, tenant.Value, run.LegalEntityId, demandGroup.Key.ProductVariantId, demandGroup.Key.NeedDate, residual, token);
            var leadTime = supplyType == "Purchase" ? policy.PurchaseLead : supplyType == "Production" ? policy.ManufacturingLead : 0;
            var plannedQuantity = ApplyLotSizing(residual, 0, policy.MinimumOrder, policy.Multiple, policy.MaximumOrder, policy.LotPolicy);
            var start = demandGroup.Key.NeedDate.AddDays(-leadTime);
            var supplyId = Guid.CreateVersion7();
            var sourceRef = transferWarehouse is { } warehouseId ? $"TransferFromWarehouse:{warehouseId:D}:Demand:{demand.Id:D}" : $"Demand:{demand.Id:D}";
            await ExecuteAsync(context, "insert into business_manufacturing.planned_supply(tenant_id,id,planning_run_id,product_variant_id,plant_id,supply_type,source_ref,parent_demand_id,need_date,suggested_start,source_supply_date,quantity,uom_code,lead_time_days,source_policy,source_watermark) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,jsonb_build_object('demandId',$2::text,'forecast',$16,'acceptedDemand',$17,'consumedForecast',$18,'remainingForecast',$19,'grossRequirement',$20,'planningRequirement',$21,'firmedSupply',$22,'stock',$23,'supplyType',$6,'leadTimeDays',$14,'policy',$15,'transferFromWarehouse',$24::text))", token, tenant.Value, supplyId, runId, demandGroup.Key.ProductVariantId, Db(demandGroup.Key.PlantId), supplyType, sourceRef, Db(demand.ParentDemandId), demandGroup.Key.NeedDate, start, demandGroup.Key.NeedDate, plannedQuantity, demandGroup.Key.UomCode, leadTime, policy.Policy, forecast, acceptedDemand, consumedForecast, remainingForecast, grossRequirement, planningRequirement, committedSupply, stockAllocation, Db(transferWarehouse));
            await ExecuteAsync(context, "insert into business_manufacturing.mrp_pegging_link(tenant_id,id,planning_run_id,demand_id,planned_supply_id,allocated_qty) values($1,$2,$3,$4,$5,$6)", token, tenant.Value, Guid.CreateVersion7(), runId, demand.Id, supplyId, residual);
        }
        await ExecuteAsync(context, "update business_manufacturing.planning_run set state='Completed',completed_at=now() where tenant_id=$1 and id=$2", token, tenant.Value, runId); return await ReadPlanningRunAsync(context, tenant.Value, runId, token) ?? throw new ManufacturingException("manufacturing.planning_run_not_found");
    }, ct);

    public async Task<PlanningRunResponse> RunPlanningWithOwnerSourcesAsync(TenantId tenant, Guid actor, Guid runId, CancellationToken ct)
    {
        var run = await coordinator.ExecuteAsync(tenant, async (context, token) =>
            await ReadPlanningRunAsync(context, tenant.Value, runId, token) ?? throw new ManufacturingException("manufacturing.planning_run_not_found"), ct);
        if (run.State is not ("Draft" or "Completed")) throw new ManufacturingException("manufacturing.planning_run_not_runnable");

        if (demandCapabilities is null || !demandCapabilities.Any() || supplyCapabilities is null) throw new ManufacturingException("manufacturing.planning_source_provider_unavailable");
        var demandBatches = await Task.WhenAll(demandCapabilities.Select(provider => provider.ListAcceptedDemandAsync(tenant, run.LegalEntityId, run.HorizonStart, run.HorizonEnd, ct)));
        var demands = demandBatches.SelectMany(batch => batch).ToArray();
        var sourceSupplies = await supplyCapabilities.ListEligibleSupplyAsync(tenant, run.LegalEntityId, run.HorizonStart, run.HorizonEnd, ct);
        // A date-based plan cannot firm purchase supply without an owner-provided arrival date.
        var supplies = sourceSupplies.Where(supply => supply.ExpectedDate.HasValue).ToArray();

        await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            var current = await ReadPlanningRunAsync(context, tenant.Value, runId, token) ?? throw new ManufacturingException("manufacturing.planning_run_not_found");
            if (current.State is not ("Draft" or "Completed")) throw new ManufacturingException("manufacturing.planning_run_not_runnable");
            await ExecuteAsync(context, "delete from business_manufacturing.mrp_pegging_link where tenant_id=$1 and planned_supply_id in (select id from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2 and supply_type='Purchase' and source_ref like 'PurchaseOrder:%') and not exists (select 1 from business_manufacturing.planned_supply ps where ps.tenant_id=$1 and ps.id=mrp_pegging_link.planned_supply_id and ps.firmed_order_id is not null)", token, tenant.Value, runId);
            await ExecuteAsync(context, "delete from business_manufacturing.planned_supply ps where ps.tenant_id=$1 and ps.planning_run_id=$2 and ps.supply_type='Purchase' and ps.source_ref like 'PurchaseOrder:%' and ps.firmed_order_id is null and not exists (select 1 from business_manufacturing.mrp_pegging_link l where l.tenant_id=$1 and l.planned_supply_id=ps.id)", token, tenant.Value, runId);
            await ExecuteAsync(context, "delete from business_manufacturing.planning_demand d where d.tenant_id=$1 and d.planning_run_id=$2 and d.source_type in ('SalesOrder','CrmWonOpportunity') and not exists (select 1 from business_manufacturing.mrp_pegging_link l where l.tenant_id=$1 and l.demand_id=d.id) and not exists (select 1 from business_manufacturing.planning_demand child where child.tenant_id=d.tenant_id and child.parent_demand_id=d.id)", token, tenant.Value, runId);

            foreach (var demand in demands)
            {
                var sourceType = demand.DemandType.Trim();
                var sourceRef = sourceType == "SalesOrder" ? $"SalesOrder:{demand.SourceDocumentId:D}:{demand.SourceLineId:D}" : demand.SourceReference.Trim();
                if (string.IsNullOrWhiteSpace(sourceRef)) throw new ManufacturingException("manufacturing.planning_source_reference_missing");
                var demandId = await ScalarAsync<Guid?>(context, "select id from business_manufacturing.planning_demand where tenant_id=$1 and planning_run_id=$2 and source_type=$3 and source_ref=$4", token, tenant.Value, runId, sourceType, sourceRef);
                if (demandId is { } existingDemandId)
                    await ExecuteAsync(context, "update business_manufacturing.planning_demand set product_variant_id=$1,plant_id=$2,need_date=$3,quantity=$4,uom_code=$5 where tenant_id=$6 and id=$7", token, demand.ProductVariantId, Db(run.PlantId), demand.NeedDate, demand.RemainingQuantity, demand.UomCode, tenant.Value, existingDemandId);
                else
                    await ExecuteAsync(context, "insert into business_manufacturing.planning_demand(tenant_id,id,planning_run_id,product_variant_id,plant_id,source_type,source_ref,need_date,quantity,uom_code,consumed_forecast_qty) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,0)", token, tenant.Value, Guid.CreateVersion7(), runId, demand.ProductVariantId, Db(run.PlantId), sourceType, sourceRef, demand.NeedDate, demand.RemainingQuantity, demand.UomCode);
            }

            foreach (var supply in supplies)
            {
                var sourceRef = $"PurchaseOrder:{supply.SourceDocumentId:D}:{supply.SourceLineId:D}";
                var supplyId = await ScalarAsync<Guid?>(context, "select id from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2 and supply_type='Purchase' and source_ref=$3", token, tenant.Value, runId, sourceRef);
                if (supplyId is { } existingSupplyId)
                    await ExecuteAsync(context, "update business_manufacturing.planned_supply set product_variant_id=$1,plant_id=$2,need_date=$3,suggested_start=$3,quantity=$4,uom_code=$5,source_watermark=jsonb_build_object('sourceDocumentId',$6::text,'sourceLineId',$7::text,'sourceState',$8) where tenant_id=$9 and id=$10 and firmed_order_id is null", token, supply.ProductVariantId, Db(run.PlantId), supply.ExpectedDate!.Value, supply.RemainingQuantity, supply.UomCode, supply.SourceDocumentId, supply.SourceLineId, supply.State, tenant.Value, existingSupplyId);
                else
                    await ExecuteAsync(context, "insert into business_manufacturing.planned_supply(tenant_id,id,planning_run_id,product_variant_id,plant_id,supply_type,source_ref,need_date,suggested_start,quantity,uom_code,state,source_watermark,firming_key) values($1,$2,$3,$4,$5,'Purchase',$6,$7,$7,$8,$9,'Firmed',jsonb_build_object('sourceDocumentId',$10::text,'sourceLineId',$11::text,'sourceState',$12),$13)", token, tenant.Value, Guid.CreateVersion7(), runId, supply.ProductVariantId, Db(run.PlantId), sourceRef, supply.ExpectedDate!.Value, supply.RemainingQuantity, supply.UomCode, supply.SourceDocumentId, supply.SourceLineId, supply.State, $"external-purchase:{runId:D}:{supply.SourceLineId:D}");
            }

            await ExecuteAsync(context, "update business_manufacturing.planning_run set source_watermark=jsonb_build_object('refreshedAt',now(),'salesDemandCount',$3,'purchaseSupplyCount',$4) where tenant_id=$1 and id=$2", token, tenant.Value, runId, demands.Length, supplies.Length);
            return true;
        }, ct);

        return await RunPlanningAsync(tenant, actor, runId, ct);
    }

    public Task<IReadOnlyList<PlannedSupplyResponse>> ListPlannedSupplyAsync(TenantId tenant, Guid runId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select id,planning_run_id,product_variant_id,supply_type,need_date,suggested_start,quantity,uom_code,state,firmed_order_id from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2 order by need_date,id", tenant.Value, runId); await using var reader = await command.ExecuteReaderAsync(token); var result = new List<PlannedSupplyResponse>(); while (await reader.ReadAsync(token)) result.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.GetFieldValue<DateOnly>(4), reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5), reader.GetDecimal(6), reader.GetString(7), reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetGuid(9))); return (IReadOnlyList<PlannedSupplyResponse>)result;
    }, ct);

    public async Task<ProductionOrderResponse> FirmProductionAsync(TenantId tenant, Guid actor, Guid plannedSupplyId, Guid legalEntityId, Guid plantId, Guid correlationId, CancellationToken ct)
    {
        var supplyContext = await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
            await using var command = Command(context, "select product_variant_id,need_date,uom_code,state from business_manufacturing.planned_supply where tenant_id=$1 and id=$2", tenant.Value, plannedSupplyId);
            await using var reader = await command.ExecuteReaderAsync(token);
            return await reader.ReadAsync(token) ? (ProductVariantId: (Guid?)reader.GetGuid(0), NeedDate: reader.GetFieldValue<DateOnly>(1), UomCode: reader.GetString(2), State: reader.GetString(3)) : (ProductVariantId: (Guid?)null, NeedDate: default(DateOnly), UomCode: string.Empty, State: string.Empty);
        }, ct);
        if (supplyContext.ProductVariantId is null) throw new ManufacturingException("manufacturing.planned_supply_not_found");
        var orderConversionFactor = 1m;
        var orderConversionVerified = false;
        if (supplyContext.State == "Suggested" && catalogCapabilities is not null)
        {
            var effectiveAt = new DateTimeOffset(supplyContext.NeedDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var allowed = await catalogCapabilities.GetAllowedUomsAsync(tenant, supplyContext.ProductVariantId.Value, effectiveAt, legalEntityId, ct);
            var unit = allowed.SingleOrDefault(item => string.Equals(item.UnitCode, supplyContext.UomCode, StringComparison.OrdinalIgnoreCase));
            if (unit is null || unit.FactorToBase <= 0m) throw new ManufacturingException("manufacturing.output_uom_invalid");
            orderConversionFactor = unit.FactorToBase;
            orderConversionVerified = true;
        }
        return await coordinator.ExecuteAsync(tenant, async (context, token) =>
        {
        var supply = await ReadSupplyAsync(context, tenant.Value, plannedSupplyId, token) ?? throw new ManufacturingException("manufacturing.planned_supply_not_found");
        if (supply.State == "Firmed" && supply.FirmedOrderId is { } existingOrderId)
            return await ReadOrderAsync(context, tenant.Value, existingOrderId, token) ?? throw new ManufacturingException("manufacturing.planned_supply_firmed_order_missing");
        if (supply.State != "Suggested") throw new ManufacturingException("manufacturing.planned_supply_stale");
        if (!await ScalarAsync<bool>(context, "select exists(select 1 from business_manufacturing.mrp_pegging_link l join business_manufacturing.planning_demand d on d.tenant_id=l.tenant_id and d.id=l.demand_id where l.tenant_id=$1 and l.planned_supply_id=$2 and d.quantity > 0)", token, tenant.Value, plannedSupplyId))
        {
            await ExecuteAsync(context, "update business_manufacturing.planned_supply set state='Stale' where tenant_id=$1 and id=$2 and state='Suggested'", token, tenant.Value, plannedSupplyId);
            await ExecuteAsync(context, "insert into business_manufacturing.planning_exception(tenant_id,id,planning_run_id,product_variant_id,exception_type,severity,need_date,quantity,message) select $1,$2,planning_run_id,product_variant_id,'StalePlan','Error',need_date,quantity,'The recommendation no longer has an eligible demand source.' from business_manufacturing.planned_supply where tenant_id=$1 and id=$3", token, tenant.Value, Guid.CreateVersion7(), plannedSupplyId);
            throw new ManufacturingException("manufacturing.planned_supply_stale");
        }
        var updated = await ExecuteCountAsync(context, "update business_manufacturing.planned_supply set state='Firmed',firming_key=coalesce(firming_key,$3) where tenant_id=$1 and id=$2 and state='Suggested'", token, tenant.Value, plannedSupplyId, $"production:{plannedSupplyId:D}");
        if (updated != 1) throw new ManufacturingException("manufacturing.planned_supply_stale");
        var order = await CreateProductionOrderInContextAsync(context, tenant, actor, new CreateProductionOrderRequest(legalEntityId, plantId, supply.ProductVariantId, supply.Quantity, supply.UomCode, supply.NeedDate, supply.SuggestedStart, supply.NeedDate, "MRP", plannedSupplyId.ToString("D")), correlationId, orderConversionFactor, orderConversionVerified, token);
        await ExecuteAsync(context, "update business_manufacturing.planned_supply set firmed_order_id=$1 where tenant_id=$2 and id=$3", token, order.Id, tenant.Value, plannedSupplyId); return order;
        }, ct);
    }

    public Task<ProductionOrderResponse> ReportScrapAsync(TenantId tenant, Guid actor, Guid orderId, ScrapReportRequest request, Guid correlationId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.Quantity <= 0 || string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new ManufacturingException("manufacturing.scrap_invalid");
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        var order = await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        await ExecuteAsync(context, "select pg_advisory_xact_lock(hashtextextended($1,0))", token,
            $"manufacturing-scrap:{tenant.Value:D}:{request.IdempotencyKey}");
        await using (var existing = Command(context, "select production_order_id,operation_id,quantity,uom_code,category,reason from business_manufacturing.production_scrap where tenant_id=$1 and idempotency_key=$2 for update", tenant.Value, request.IdempotencyKey))
        {
            await using var reader = await existing.ExecuteReaderAsync(token);
            if (await reader.ReadAsync(token))
            {
                var exactReplay = reader.GetGuid(0) == orderId
                    && (reader.IsDBNull(1) ? request.OperationId is null : request.OperationId == reader.GetGuid(1))
                    && reader.GetDecimal(2) == request.Quantity
                    && StringComparer.Ordinal.Equals(reader.GetString(3), request.UomCode)
                    && StringComparer.Ordinal.Equals(reader.GetString(4), request.Category)
                    && (reader.IsDBNull(5) ? request.Reason is null : StringComparer.Ordinal.Equals(reader.GetString(5), request.Reason));
                if (!exactReplay) throw new ManufacturingException("manufacturing.idempotency_conflict");
                await reader.DisposeAsync();
                return order;
            }
        }
        if (order.State is not ("Released" or "InProgress" or "OnHold"))
            throw new ManufacturingException("manufacturing.production_not_executable");
        var id = Guid.CreateVersion7(); await ExecuteAsync(context, "insert into business_manufacturing.production_scrap(tenant_id,id,production_order_id,operation_id,product_variant_id,quantity,uom_code,category,reason,idempotency_key,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, id, orderId, Db(request.OperationId), order.ProductVariantId, request.Quantity, request.UomCode, request.Category, Db(request.Reason), request.IdempotencyKey, actor);
        await ExecuteAsync(context, "update business_manufacturing.production_order set scrap_qty=scrap_qty+$1,updated_at=now(),row_version=row_version+1 where tenant_id=$2 and id=$3 and row_version=$4", token, request.Quantity, tenant.Value, orderId, order.RowVersion);
        context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), "ProductionScrapReportedV1", JsonSerializer.Serialize(new { productionOrderId = orderId, scrapId = id, request.Quantity, request.Category }), tenant, DateTimeOffset.UtcNow, correlationId, orderId, "manufacturing"));
        return await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
    }, ct);

    public Task<ProductionCostResponse> RecordCostFactAsync(TenantId tenant, Guid actor, Guid orderId, RecordCostFactRequest request, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        if (request.Amount < 0 || string.IsNullOrWhiteSpace(request.IdempotencyKey) || string.IsNullOrWhiteSpace(request.SourceType)
            || string.IsNullOrWhiteSpace(request.SourceId) || string.IsNullOrWhiteSpace(request.CostCategory)
            || string.IsNullOrWhiteSpace(request.CurrencyCode)) throw new ManufacturingException("manufacturing.cost_fact_invalid");
        await LockProductionOrderAsync(context, tenant.Value, orderId, token);
        var order = await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        var sourceType = request.SourceType.Trim();
        var sourceId = request.SourceId.Trim();
        var costCategory = request.CostCategory.Trim();
        var currencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
        await ExecuteAsync(context, "select pg_advisory_xact_lock(hashtextextended($1,0))", token,
            $"manufacturing-cost-fact:{tenant.Value:D}:{request.IdempotencyKey}");
        await using (var existing = Command(context, "select production_order_id,source_type,source_id,cost_category,amount,currency_code,quantity,source_date from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and idempotency_key=$2 for update", tenant.Value, request.IdempotencyKey))
        {
            await using var reader = await existing.ExecuteReaderAsync(token);
            if (await reader.ReadAsync(token))
            {
                var exactReplay = reader.GetGuid(0) == orderId
                    && StringComparer.Ordinal.Equals(reader.GetString(1), sourceType)
                    && StringComparer.Ordinal.Equals(reader.GetString(2), sourceId)
                    && StringComparer.Ordinal.Equals(reader.GetString(3), costCategory)
                    && reader.GetDecimal(4) == request.Amount
                    && StringComparer.Ordinal.Equals(reader.GetString(5).Trim(), currencyCode)
                    && (reader.IsDBNull(6) ? request.Quantity is null : request.Quantity == reader.GetDecimal(6))
                    && reader.GetFieldValue<DateOnly>(7) == request.SourceDate;
                if (!exactReplay) throw new ManufacturingException("manufacturing.idempotency_conflict");
                await reader.DisposeAsync();
                return await GetProductionCostInContextAsync(context, tenant.Value, orderId, token);
            }
        }

        if (order.State is "Closed" or "Cancelled")
            throw new ManufacturingException("manufacturing.production_not_executable");

        var baseCurrency = await ScalarAsync<string?>(context,
            "select base_currency_code from platform.legal_entity where tenant_id=$1 and id=$2", token, tenant.Value, order.LegalEntityId);
        if (string.IsNullOrWhiteSpace(baseCurrency))
            throw new ManufacturingException("manufacturing.legal_entity_currency_missing");
        if (currencyCode.Length != 3 || !string.Equals(currencyCode, baseCurrency.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ManufacturingException("manufacturing.cost_currency_requires_base_snapshot");

        {
            var costFactId = Guid.CreateVersion7();
            await ExecuteAsync(context, "insert into business_manufacturing.production_actual_cost_fact(tenant_id,id,production_order_id,source_type,source_id,cost_category,amount,currency_code,quantity,source_date,idempotency_key) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)", token, tenant.Value, costFactId, orderId, sourceType, sourceId, costCategory, request.Amount, currencyCode, Db(request.Quantity), request.SourceDate, request.IdempotencyKey);
            context.AddOutbox(new OutboxMessage(Guid.CreateVersion7(), "ProductionCostFactRecordedV1", JsonSerializer.Serialize(new { productionOrderId = orderId, costFactId, legalEntityId = order.LegalEntityId, sourceReference = costFactId.ToString("D"), sourceDate = request.SourceDate, costCategory, amount = request.Amount, currencyCode }), tenant, DateTimeOffset.UtcNow, Guid.CreateVersion7(), orderId, "manufacturing"));
        }
        await RefreshVarianceAsync(context, tenant.Value, orderId, token);
        await ExecuteAsync(context, "update business_manufacturing.production_order set cost_state='Accumulating',updated_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2", token, tenant.Value, orderId);
        return await GetProductionCostInContextAsync(context, tenant.Value, orderId, token);
    }, ct);

    public Task<ProductionCostResponse> GetProductionCostAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        return await GetProductionCostInContextAsync(context, tenant.Value, orderId, token);
    }, ct);

    public Task<(decimal AllocatedValue, decimal AllocatedQuantity)> GetCommittedGoodOutputTotalsAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
    {
        await using var command = Command(context, "select coalesce(sum(final_value),0),coalesce(sum(base_quantity),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and output_type='Good' and inventory_receipt_status='Committed'", tenant.Value, orderId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return (0m, 0m);
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }, ct);

    public Task<bool> RequiresOutputCostAllocationAsync(TenantId tenant, Guid orderId, CancellationToken ct) => coordinator.ExecuteAsync(tenant, async (context, token) =>
        await RequiresOutputCostAllocationInContextAsync(context, tenant.Value, orderId, token), ct);

    private static Task<bool> RequiresOutputCostAllocationInContextAsync(ITransactionContext context, Guid tenant, Guid orderId, CancellationToken token) =>
        ScalarAsync<bool>(context, """
            select exists(
                select 1
                from business_manufacturing.production_definition_snapshot s
                join business_manufacturing.formula_output_line f
                  on f.tenant_id=s.tenant_id and f.formula_version_id=s.formula_version_id
                where s.tenant_id=$1 and s.production_order_id=$2
                  and f.output_type in ('CoProduct','ByProduct','Loss')
            ) or exists(
                select 1
                from business_manufacturing.production_actual_cost_fact f
                where f.tenant_id=$1 and f.production_order_id=$2
                  and f.cost_category in ('Loss','Variance')
            ) or exists(
                select 1
                from business_manufacturing.production_scrap s
                where s.tenant_id=$1 and s.production_order_id=$2
            )
            """, token, tenant, orderId);

    public Task<ManufacturingProductionFact?> GetProductionFactAsync(Guid tenantId, Guid productionOrderId, CancellationToken cancellationToken = default) => coordinator.ExecuteAsync(new TenantId(tenantId), async (context, token) =>
    {
        await using var command = Command(context, "select o.legal_entity_id,o.plant_id,o.number,o.product_variant_id,o.completed_qty,coalesce(sum(f.amount),0),coalesce(min(f.currency_code),le.base_currency_code),count(distinct f.currency_code),o.need_date from business_manufacturing.production_order o join platform.legal_entity le on le.tenant_id=o.tenant_id and le.id=o.legal_entity_id left join business_manufacturing.production_actual_cost_fact f on f.tenant_id=o.tenant_id and f.production_order_id=o.id where o.tenant_id=$1 and o.id=$2 group by o.legal_entity_id,o.plant_id,o.number,o.product_variant_id,o.completed_qty,le.base_currency_code,o.need_date", tenantId, productionOrderId); await using var reader = await command.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) return null; if (reader.GetInt64(7) > 1) throw new ManufacturingException("manufacturing.cost_currency_mixed"); return new ManufacturingProductionFact(tenantId, reader.GetGuid(0), reader.GetGuid(1), productionOrderId, reader.GetString(2), reader.GetGuid(3), reader.GetDecimal(4), reader.GetDecimal(5), reader.GetString(6).Trim(), reader.GetFieldValue<DateOnly>(8));
    }, cancellationToken);

    private static async Task<ProductionCostResponse> GetProductionCostInContextAsync(ITransactionContext context, Guid tenant, Guid orderId, CancellationToken token)
    {
        var order = await ReadOrderAsync(context, tenant, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
        var configuredCurrency = await ScalarAsync<string?>(context, "select base_currency_code from platform.legal_entity where tenant_id=$1 and id=$2", token, tenant, order.LegalEntityId);
        if (string.IsNullOrWhiteSpace(configuredCurrency)) throw new ManufacturingException("manufacturing.legal_entity_currency_missing");
        await using var command = Command(context, "select currency_code,coalesce(sum(amount) filter(where cost_category='Material'),0),coalesce(sum(amount) filter(where cost_category='Labor'),0),coalesce(sum(amount) filter(where cost_category='Machine'),0),coalesce(sum(amount) filter(where cost_category='Overhead'),0),coalesce(sum(amount) filter(where cost_category='Subcontract'),0),coalesce(sum(amount),0) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2 group by currency_code order by currency_code", tenant, orderId); await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return new ProductionCostResponse(orderId, configuredCurrency.Trim().ToUpperInvariant(), 0m, 0m, 0m, 0m, 0m, 0m, 0m);
        var currency = reader.GetString(0).Trim().ToUpperInvariant();
        var material = reader.GetDecimal(1); var labor = reader.GetDecimal(2); var machine = reader.GetDecimal(3); var overhead = reader.GetDecimal(4); var subcontract = reader.GetDecimal(5); var total = reader.GetDecimal(6);
        if (await reader.ReadAsync(token)) throw new ManufacturingException("manufacturing.cost_currency_mixed");
        return new ProductionCostResponse(orderId, currency, material, labor, machine, overhead, subcontract, total, order.CompletedQty == 0 ? 0 : total / order.CompletedQty);
    }

    private static Task<decimal> GetOutputAllocationCostInContextAsync(ITransactionContext context, Guid tenant,
        Guid orderId, string lossTreatment, CancellationToken token)
    {
        var retainLossInWip = string.Equals(lossTreatment, "RetainInWip", StringComparison.Ordinal);
        return ScalarAsync<decimal>(context, """
            select coalesce(sum(amount) filter(where not ($3 and cost_category in ('Loss','Scrap'))),0)
            from business_manufacturing.production_actual_cost_fact
            where tenant_id=$1 and production_order_id=$2
            """, token, tenant, orderId, retainLossInWip);
    }

    private async Task<ProductionOrderResponse> CreateProductionOrderInContextAsync(ITransactionContext context, TenantId tenant, Guid actor, CreateProductionOrderRequest request, Guid correlationId, decimal orderConversionFactor, bool conversionVerified, CancellationToken token)
    {
        var definition = request.ProductionDefinitionId is { } definitionId
            ? await ReadDefinitionByIdAsync(context, tenant.Value, definitionId, token)
            : await ResolveDefinitionInternalAsync(context, tenant.Value, request.LegalEntityId, request.PlantId, request.ProductVariantId, request.OrderedQty, request.NeedDate, token);
        if (definition is null) throw new ManufacturingException("manufacturing.definition_missing");
        var orderId = Guid.CreateVersion7(); var number = await sequences.AllocateAsync(context, new SequenceDefinition("manufacturing.production-order", tenant, request.LegalEntityId, null, null, null, "MO-", 8, 1), token);
        if (orderConversionFactor <= 0m) throw new ManufacturingException("manufacturing.output_uom_invalid");
        await ExecuteAsync(context, "insert into business_manufacturing.production_order(tenant_id,id,number,legal_entity_id,plant_id,product_variant_id,ordered_qty,uom_code,ordered_base_quantity,order_conversion_factor_snapshot,order_conversion_verified,need_date,planned_start,planned_end,source_type,source_ref,project_id,project_task_id,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19)", token, tenant.Value, orderId, number, request.LegalEntityId, request.PlantId, request.ProductVariantId, request.OrderedQty, request.UomCode, request.OrderedQty * orderConversionFactor, orderConversionFactor, conversionVerified, request.NeedDate, Db(request.PlannedStart), Db(request.PlannedEnd), request.SourceType, Db(request.SourceRef), Db(request.ProjectId), Db(request.ProjectTaskId), actor);
        var snapshot = new { definition.Id, definition.BomVersionId, definition.FormulaVersionId, definition.RoutingVersionId }; await ExecuteAsync(context, "insert into business_manufacturing.production_definition_snapshot(tenant_id,id,production_order_id,production_definition_id,bom_version_id,formula_version_id,routing_version_id,snapshot,source_hash) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9)", token, tenant.Value, Guid.CreateVersion7(), orderId, definition.Id, Db(definition.BomVersionId), Db(definition.FormulaVersionId), Db(definition.RoutingVersionId), JsonSerializer.Serialize(snapshot), Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot))).ToLowerInvariant());
        if (definition.BomVersionId is { } bomVersionId)
        {
            var requirements = await ExpandExecutionBomAsync(context, tenant.Value, bomVersionId, request.OrderedQty, token);
            foreach (var line in requirements)
            {
                await ExecuteAsync(context, "insert into business_manufacturing.production_material_requirement(tenant_id,id,production_order_id,line_ref,product_variant_id,required_qty,uom_code,need_by,preferred_product_variant_id,substitute_group_id) values($1,$2,$3,$4,$5,$6,$7,$8,$5,$9)", token, tenant.Value, Guid.CreateVersion7(), orderId, line.LineId, line.ProductVariantId, line.RequiredQty, line.UomCode, request.NeedDate, Db(line.SubstituteGroupId));
            }
        }
        else if (definition.FormulaVersionId is { } formulaVersionId)
        {
            await using var ingredients = Command(context, "select product_variant_id,quantity,uom_code,fixed_quantity,base_batch_qty,expected_yield from business_manufacturing.formula_ingredient_line l join business_manufacturing.formula_version v on v.tenant_id=l.tenant_id and v.id=l.formula_version_id where l.tenant_id=$1 and l.formula_version_id=$2 order by l.line_no", tenant.Value, formulaVersionId);
            await using var ingredientReader = await ingredients.ExecuteReaderAsync(token);
            var formulaLines = new List<(Guid ProductVariantId, decimal Quantity, string UomCode, bool Fixed, decimal BaseBatch, decimal Yield)>();
            while (await ingredientReader.ReadAsync(token)) formulaLines.Add((ingredientReader.GetGuid(0), ingredientReader.GetDecimal(1), ingredientReader.GetString(2), ingredientReader.GetBoolean(3), ingredientReader.GetDecimal(4), ingredientReader.GetDecimal(5)));
            await ingredientReader.DisposeAsync();
            foreach (var line in formulaLines)
            {
                var requiredQty = line.Fixed ? line.Quantity : line.Quantity * request.OrderedQty / line.BaseBatch / line.Yield;
                await ExecuteAsync(context, "insert into business_manufacturing.production_material_requirement(tenant_id,id,production_order_id,product_variant_id,required_qty,uom_code,need_by,preferred_product_variant_id) values($1,$2,$3,$4,$5,$6,$7,$4)", token, tenant.Value, Guid.CreateVersion7(), orderId, line.ProductVariantId, requiredQty, line.UomCode, request.NeedDate);
            }
        }
        if (definition.RoutingVersionId is { } routingVersionId)
        {
            await using var operations = Command(context, "select sequence_no,name,work_center_id,setup_minutes,run_minutes_per_unit,quality_gate_required from business_manufacturing.routing_operation where tenant_id=$1 and routing_version_id=$2 order by sequence_no", tenant.Value, routingVersionId);
            await using var operationReader = await operations.ExecuteReaderAsync(token);
            var routingOperations = new List<(int SequenceNo, string Name, Guid? WorkCenterId, decimal SetupMinutes, decimal RunMinutesPerUnit, bool QualityGateRequired)>();
            while (await operationReader.ReadAsync(token)) routingOperations.Add((operationReader.GetInt32(0), operationReader.GetString(1), operationReader.IsDBNull(2) ? null : operationReader.GetGuid(2), operationReader.GetDecimal(3), operationReader.GetDecimal(4), operationReader.GetBoolean(5)));
            await operationReader.DisposeAsync();
            foreach (var operation in routingOperations)
                await ExecuteAsync(context, "insert into business_manufacturing.production_operation(tenant_id,id,production_order_id,sequence_no,name,work_center_id,setup_minutes,run_minutes_per_unit,quality_gate_required) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", token, tenant.Value, Guid.CreateVersion7(), orderId, operation.SequenceNo, operation.Name, Db(operation.WorkCenterId), operation.SetupMinutes, operation.RunMinutesPerUnit, operation.QualityGateRequired);
        }
        return await ReadOrderAsync(context, tenant.Value, orderId, token) ?? throw new ManufacturingException("manufacturing.production_order_not_found");
    }

    private static async Task<ProductionDefinitionResponse?> ResolveDefinitionInternalAsync(ITransactionContext context, Guid tenant, Guid legalEntityId, Guid plantId, Guid productVariantId, decimal qty, DateOnly date, CancellationToken token)
    {
        await using var command = Command(context, "select id,legal_entity_id,plant_id,product_variant_id,manufacturing_mode,bom_version_id,formula_version_id,routing_version_id,valid_from,valid_to,min_qty,max_qty,priority,state from business_manufacturing.production_definition where tenant_id=$1 and legal_entity_id=$2 and plant_id=$3 and product_variant_id=$4 and state in ('Approved','Active') and valid_from <= $5 and (valid_to is null or valid_to >= $5) and (min_qty is null or min_qty <= $6) and (max_qty is null or max_qty >= $6) order by priority,valid_from desc,id", tenant, legalEntityId, plantId, productVariantId, date, qty); await using var reader = await command.ExecuteReaderAsync(token); var rows = new List<ProductionDefinitionResponse>(); while (await reader.ReadAsync(token)) rows.Add(ReadDefinition(reader)); if (rows.Count > 1 && rows[0].Priority == rows[1].Priority) throw new ManufacturingException("manufacturing.definition_ambiguous"); return rows.FirstOrDefault();
    }

    private static async Task<BomVersionResponse?> ReadBomVersionAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token)
    {
        await using var command = Command(context, "select bom_id,revision,state,valid_from,valid_to,base_output_qty,output_uom_code from business_manufacturing.bom_version where tenant_id=$1 and id=$2", tenant, id); await using var reader = await command.ExecuteReaderAsync(token); if (!await reader.ReadAsync(token)) return null; var bomId = reader.GetGuid(0); var response = new BomVersionResponse(id, bomId, reader.GetInt32(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4), reader.GetDecimal(5), reader.GetString(6), []); await reader.DisposeAsync(); await using var lines = Command(context, "select id,line_no,component_product_variant_id,required_qty,uom_code,scrap_factor,consumption_method,substitute_group_id,phantom from business_manufacturing.bom_component_line where tenant_id=$1 and bom_version_id=$2 order by line_no", tenant, id); await using var lineReader = await lines.ExecuteReaderAsync(token); var items = new List<BomLineResponse>(); while (await lineReader.ReadAsync(token)) items.Add(new(lineReader.GetGuid(0), lineReader.GetInt32(1), lineReader.GetGuid(2), lineReader.GetDecimal(3), lineReader.GetString(4), lineReader.GetDecimal(5), lineReader.GetString(6), lineReader.IsDBNull(7) ? null : lineReader.GetGuid(7), lineReader.GetBoolean(8))); return response with { Lines = items };
    }
    private static async Task<(Guid BomId, string State)?> ReadBomStateAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select bom_id,state from business_manufacturing.bom_version where tenant_id=$1 and id=$2", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? (r.GetGuid(0), r.GetString(1)) : null; }
    private static async Task<ProductionDefinitionResponse?> ReadDefinitionByIdAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select id,legal_entity_id,plant_id,product_variant_id,manufacturing_mode,bom_version_id,formula_version_id,routing_version_id,valid_from,valid_to,min_qty,max_qty,priority,state from business_manufacturing.production_definition where tenant_id=$1 and id=$2", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? ReadDefinition(r) : null; }
    private static ProductionDefinitionResponse ReadDefinition(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetGuid(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.GetFieldValue<DateOnly>(8), r.IsDBNull(9) ? null : r.GetFieldValue<DateOnly>(9), r.IsDBNull(10) ? null : r.GetDecimal(10), r.IsDBNull(11) ? null : r.GetDecimal(11), r.GetInt32(12), r.GetString(13));
    private static async Task<ProductionOrderResponse?> ReadOrderAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select id,number,legal_entity_id,plant_id,product_variant_id,ordered_qty,uom_code,need_date,state,material_state,operation_state,quality_state,cost_state,completed_qty,scrap_qty,row_version from business_manufacturing.production_order where tenant_id=$1 and id=$2", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? ReadOrder(r) : null; }
    private static ProductionOrderResponse ReadOrder(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetGuid(3), r.GetGuid(4), r.GetDecimal(5), r.GetString(6), r.GetFieldValue<DateOnly>(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetDecimal(13), r.GetDecimal(14), r.GetInt64(15));
    private static async Task<ProductionMaterialResponse?> ReadMaterialAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select id,product_variant_id,preferred_product_variant_id,required_qty,reserved_qty,issued_qty,consumed_qty,returned_qty,scrapped_qty,uom_code,state from business_manufacturing.production_material_requirement where tenant_id=$1 and id=$2", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetString(9), r.GetString(10)) : null; }
    private static async Task<(Guid RequirementId, string? RequestHash)?> ReadMaterialReplayAsync(ITransactionContext context, Guid tenant, string key, CancellationToken token) { await using var c = Command(context, "select requirement_id,request_hash from business_manufacturing.production_material_event where tenant_id=$1 and source_key=$2", tenant, key); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? (r.GetGuid(0), r.IsDBNull(1) ? null : r.GetString(1)) : null; }
    private static async Task<(ProductionOutputResponse Response, string? RequestHash, Guid? InventoryOperationId)?> ReadOutputReplayAsync(ITransactionContext context, Guid tenant, string key, CancellationToken token) { await using var c = Command(context, "select id,production_order_id,product_variant_id,quantity,output_type,inventory_receipt_status,idempotency_key,request_hash,inventory_operation_id from business_manufacturing.production_output where tenant_id=$1 and idempotency_key=$2", tenant, key); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? (new ProductionOutputResponse(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3), r.GetString(4), r.GetString(5), r.GetString(6)), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetGuid(8)) : null; }
    private static async Task<ProductionOutputIntentSnapshot?> ReadOutputIntentAsync(ITransactionContext context, Guid tenant, string key, CancellationToken token, bool forUpdate = false)
    {
        await using var command = Command(context, $"select id,production_order_id,product_variant_id,quantity,output_type,inventory_receipt_status,idempotency_key,request_hash,inventory_operation_id,request_payload,base_quantity,order_uom_quantity,conversion_factor_snapshot,unit_cost_snapshot,currency_code,conversion_snapshot_verified,uom_code,lot_id,serial_id,effective_date,allocation_policy_id,allocation_policy_version,allocation_policy_line_id,provisional_value from business_manufacturing.production_output where tenant_id=$1 and idempotency_key=$2{(forUpdate ? " for update" : string.Empty)}", tenant, key);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        var response = new ProductionOutputResponse(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetDecimal(3), reader.GetString(4), reader.GetString(5), reader.GetString(6));
        var requestHash = reader.IsDBNull(7) ? null : reader.GetString(7);
        Guid? operationId = reader.IsDBNull(8) ? null : reader.GetGuid(8);
        var request = JsonSerializer.Deserialize<OutputReportRequest>(reader.GetString(9)) ?? throw new ManufacturingException("manufacturing.output_recovery_required");
        var conversionVerified = reader.GetBoolean(15);
        var currencyCode = reader.IsDBNull(14) ? null : reader.GetString(14).Trim();
        var effectiveDate = reader.IsDBNull(19) ? (DateOnly?)null : reader.GetFieldValue<DateOnly>(19);
        if (request.EffectiveDate is null && effectiveDate is not null) request = request with { EffectiveDate = effectiveDate };
        if (request.EffectiveDate != effectiveDate) throw new ManufacturingException("manufacturing.output_recovery_required");
        if (request.Quantity != response.Quantity || !string.Equals(request.OutputType, response.OutputType, StringComparison.Ordinal)
            || !string.Equals(request.IdempotencyKey, response.IdempotencyKey, StringComparison.Ordinal)
            || request.ProductVariantId != response.ProductVariantId
            || !string.Equals(request.UomCode, reader.GetString(16), StringComparison.OrdinalIgnoreCase)
            || request.LotId != (reader.IsDBNull(17) ? null : reader.GetGuid(17))
            || request.SerialId != (reader.IsDBNull(18) ? null : reader.GetGuid(18)))
            throw new ManufacturingException("manufacturing.output_recovery_required");
        decimal? unitCostSnapshot = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
        if (conversionVerified && (unitCostSnapshot is null || request.ProvisionalValue != unitCostSnapshot
            || !string.Equals(request.CurrencyCode?.Trim(), currencyCode, StringComparison.OrdinalIgnoreCase)))
            throw new ManufacturingException("manufacturing.output_recovery_required");
        var payloadIsComplete = HasCompleteOutputRequestSnapshot(reader.GetString(9));
        return new ProductionOutputIntentSnapshot(response, request, reader.IsDBNull(10) ? null : reader.GetDecimal(10), reader.IsDBNull(11) ? null : reader.GetDecimal(11), reader.IsDBNull(12) ? null : reader.GetDecimal(12), unitCostSnapshot, currencyCode, requestHash, operationId, conversionVerified, payloadIsComplete,
            reader.IsDBNull(20) ? null : reader.GetGuid(20), reader.IsDBNull(21) ? null : reader.GetInt32(21), reader.IsDBNull(22) ? null : reader.GetGuid(22), reader.IsDBNull(23) ? null : reader.GetDecimal(23));
    }

    private static bool HasCompleteOutputRequestSnapshot(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
            string[] immutableFields = ["Quantity", "UomCode", "OutputType", "OperationId", "LotId", "SerialId", "WarehouseId", "LocationId", "EnteredUomId", "ConversionFactorSnapshot", "ProductVariantId"];
            return immutableFields.All(field => document.RootElement.TryGetProperty(field, out _));
        }
        catch (JsonException)
        {
            return false;
        }
    }
    private static async Task<ProductionOrderOutputContext?> ReadOutputOrderContextAsync(ITransactionContext context, Guid tenant, Guid orderId, CancellationToken token)
    {
        await using var command = Command(context, "select o.id,o.number,o.legal_entity_id,o.plant_id,o.product_variant_id,o.ordered_qty,o.uom_code,o.need_date,o.state,o.material_state,o.operation_state,o.quality_state,o.cost_state,o.completed_qty,o.scrap_qty,o.row_version,o.ordered_base_quantity,o.order_conversion_factor_snapshot,o.order_conversion_verified,p.time_zone from business_manufacturing.production_order o join business_manufacturing.plant p on p.tenant_id=o.tenant_id and p.id=o.plant_id where o.tenant_id=$1 and o.id=$2", tenant, orderId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        return new ProductionOrderOutputContext(ReadOrder(reader), reader.IsDBNull(16) ? null : reader.GetDecimal(16), reader.IsDBNull(17) ? null : reader.GetDecimal(17), reader.GetBoolean(18), reader.GetString(19));
    }

    private static async Task LockProductionOrderAsync(ITransactionContext context, Guid tenant, Guid orderId, CancellationToken token)
    {
        var locked = await ScalarAsync<Guid?>(context,
            "select id from business_manufacturing.production_order where tenant_id=$1 and id=$2 for update", token, tenant, orderId);
        if (locked is null) throw new ManufacturingException("manufacturing.production_order_not_found");
    }

    private static async Task<(bool HasCost, string CurrencyCode, decimal TotalCost)> ReadOutputWipAuthorityAsync(
        ITransactionContext context, Guid tenant, Guid orderId, CancellationToken token)
    {
        await using var command = Command(context,
            "select count(distinct currency_code),min(currency_code),coalesce(sum(amount),0) from business_manufacturing.production_actual_cost_fact where tenant_id=$1 and production_order_id=$2",
            tenant, orderId);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return (false, string.Empty, 0m);
        var currencyCount = reader.GetInt64(0);
        var persistedCurrency = reader.IsDBNull(1) ? string.Empty : reader.GetString(1).Trim().ToUpperInvariant();
        if (currencyCount > 1) throw new ManufacturingException("manufacturing.output_cost_currency_mismatch");
        return (currencyCount == 1,
            persistedCurrency, reader.GetDecimal(2));
    }

    private static async Task<(bool CurrencyConsistent, decimal AllocatedValue)> ReadCommittedOutputAuthorityAsync(
        ITransactionContext context, Guid tenant, Guid orderId, Guid currentOutputId, string currencyCode, CancellationToken token)
    {
        await using var command = Command(context,
            "select count(*) filter(where final_value is null or currency_code is null or btrim(currency_code)<>$4),coalesce(sum(final_value),0) from business_manufacturing.production_output where tenant_id=$1 and production_order_id=$2 and id<>$3 and inventory_receipt_status='Committed'",
            tenant, orderId, currentOutputId, currencyCode.Trim().ToUpperInvariant());
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return (false, 0m);
        return (reader.GetInt64(0) == 0, reader.GetDecimal(1));
    }
    private static string HashOutputRequest(Guid orderId, OutputReportRequest request) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        orderId,
        request.Quantity,
        request.UomCode,
        request.OutputType,
        request.IdempotencyKey,
        request.OperationId,
        request.ProvisionalValue,
        request.CurrencyCode,
        request.LotId,
        request.SerialId,
        request.WarehouseId,
        request.LocationId,
        request.EnteredUomId,
        request.ConversionFactorSnapshot,
        request.ProductVariantId,
        request.EffectiveDate
    }))).ToLowerInvariant();
    private static string HashOutputRequestBeforeEffectiveDate(Guid orderId, OutputReportRequest request) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        orderId,
        request.Quantity,
        request.UomCode,
        request.OutputType,
        request.IdempotencyKey,
        request.OperationId,
        request.ProvisionalValue,
        request.CurrencyCode,
        request.LotId,
        request.SerialId,
        request.WarehouseId,
        request.LocationId,
        request.EnteredUomId,
        request.ConversionFactorSnapshot,
        request.ProductVariantId
    }))).ToLowerInvariant();
    private static bool IsOutputRequestHashCompatible(ProductionOutputIntentSnapshot existing, Guid orderId, OutputReportRequest request, string currentHash)
    {
        if (existing.Response.ProductionOrderId != orderId) return false;
        var stored = existing.Request;
        if (!string.Equals(stored.IdempotencyKey, request.IdempotencyKey, StringComparison.Ordinal)
            || stored.Quantity != request.Quantity
            || !string.Equals(stored.UomCode, request.UomCode, StringComparison.Ordinal)
            || !string.Equals(stored.OutputType, request.OutputType, StringComparison.Ordinal)
            || stored.OperationId != request.OperationId
            || request.ProvisionalValue is { } requestedProvisionalValue && requestedProvisionalValue != existing.UnitCostSnapshot
            || request.CurrencyCode is { } requestedCurrencyCode && !string.Equals(requestedCurrencyCode.Trim(), existing.CurrencyCode, StringComparison.OrdinalIgnoreCase)
            || stored.LotId != request.LotId
            || stored.SerialId != request.SerialId
            || (request.EffectiveDate is not null && stored.EffectiveDate != request.EffectiveDate)
            || stored.WarehouseId != request.WarehouseId
            || stored.LocationId != request.LocationId
            || stored.EnteredUomId != request.EnteredUomId
            || stored.ConversionFactorSnapshot != request.ConversionFactorSnapshot
            || (stored.ProductVariantId ?? existing.Response.ProductVariantId) != (request.ProductVariantId ?? existing.Response.ProductVariantId)) return false;
        if (request.ProductVariantId is { } requestedVariant && requestedVariant != existing.Response.ProductVariantId) return false;
        if (request.InventoryOperationId is { } requestedOperation && requestedOperation != existing.InventoryOperationId) return false;
        if (!string.IsNullOrWhiteSpace(existing.RequestHash) && string.Equals(existing.RequestHash, currentHash, StringComparison.Ordinal)) return true;
        if (request.EffectiveDate is null && stored.EffectiveDate is { } persistedEffectiveDate
            && string.Equals(existing.RequestHash, HashOutputRequest(orderId, request with { EffectiveDate = persistedEffectiveDate }), StringComparison.Ordinal)) return true;
        if (request.EffectiveDate is null
            && string.Equals(existing.RequestHash, HashOutputRequestBeforeEffectiveDate(orderId, request), StringComparison.Ordinal)) return true;
        if (string.IsNullOrWhiteSpace(existing.RequestHash))
        {
            // Legacy conversion snapshots are deliberately unverified because the old
            // request payload did not retain every Catalog identity/factor. Comparing
            // only the columns that survived would accept an ambiguous changed replay.
            if (!existing.RequestSnapshotComplete || !existing.ConversionVerified || existing.BaseQuantity is null or <= 0m
                || existing.OrderUomQuantity is null or <= 0m || existing.ConversionFactorSnapshot is null or <= 0m)
                return false;
            return request.InventoryOperationId is null || request.InventoryOperationId == existing.InventoryOperationId;
        }
        if (string.Equals(existing.RequestHash, currentHash, StringComparison.Ordinal)) return true;
        // Older rows fingerprinted the server-resolved variant and Inventory operation.
        var legacyRequest = request with { ProductVariantId = request.ProductVariantId ?? existing.Response.ProductVariantId, InventoryOperationId = existing.InventoryOperationId };
        var legacyHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            orderId,
            legacyRequest.Quantity,
            legacyRequest.UomCode,
            legacyRequest.OutputType,
            legacyRequest.OperationId,
            legacyRequest.LotId,
            legacyRequest.SerialId,
            legacyRequest.WarehouseId,
            legacyRequest.LocationId,
            legacyRequest.EnteredUomId,
            legacyRequest.ConversionFactorSnapshot,
            legacyRequest.ProductVariantId,
            legacyRequest.InventoryOperationId
        }))).ToLowerInvariant();
        if (string.Equals(existing.RequestHash, legacyHash, StringComparison.Ordinal)) return true;
        if (request.EffectiveDate is null)
        {
            var legacyRequestWithEffectiveDate = legacyRequest with { EffectiveDate = null };
            var legacyHashWithoutOptionalDate = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                orderId,
                legacyRequestWithEffectiveDate.Quantity,
                legacyRequestWithEffectiveDate.UomCode,
                legacyRequestWithEffectiveDate.OutputType,
                legacyRequestWithEffectiveDate.IdempotencyKey,
                legacyRequestWithEffectiveDate.OperationId,
                legacyRequestWithEffectiveDate.ProvisionalValue,
                legacyRequestWithEffectiveDate.CurrencyCode,
                legacyRequestWithEffectiveDate.LotId,
                legacyRequestWithEffectiveDate.SerialId,
                legacyRequestWithEffectiveDate.WarehouseId,
                legacyRequestWithEffectiveDate.LocationId,
                legacyRequestWithEffectiveDate.EnteredUomId,
                legacyRequestWithEffectiveDate.ConversionFactorSnapshot,
                legacyRequestWithEffectiveDate.ProductVariantId
            }))).ToLowerInvariant();
            if (string.Equals(existing.RequestHash, legacyHashWithoutOptionalDate, StringComparison.Ordinal)) return true;
        }
        return false;
    }
    private static async Task<ProductionOutputResponse?> ReadOutputByKeyAsync(ITransactionContext context, Guid tenant, string key, CancellationToken token) { var replay = await ReadOutputReplayAsync(context, tenant, key, token); return replay?.Response; }
    private static async Task<PlanningRunResponse?> ReadPlanningRunAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select id,legal_entity_id,plant_id,horizon_start,horizon_end,state,(select count(*) from business_manufacturing.planning_demand where tenant_id=$1 and planning_run_id=$2),(select count(*) from business_manufacturing.planned_supply where tenant_id=$1 and planning_run_id=$2),(select count(*) from business_manufacturing.planning_exception where tenant_id=$1 and planning_run_id=$2) from business_manufacturing.planning_run where tenant_id=$1 and id=$2", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? new(r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetFieldValue<DateOnly>(3), r.GetFieldValue<DateOnly>(4), r.GetString(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8)) : null; }
    private static async Task<(Guid Id, Guid ProductVariantId, DateOnly NeedDate, DateOnly? SuggestedStart, decimal Quantity, string UomCode, string State, Guid? FirmedOrderId)?> ReadSupplyAsync(ITransactionContext context, Guid tenant, Guid id, CancellationToken token) { await using var c = Command(context, "select id,product_variant_id,need_date,suggested_start,quantity,uom_code,state,firmed_order_id from business_manufacturing.planned_supply where tenant_id=$1 and id=$2 for update", tenant, id); await using var r = await c.ExecuteReaderAsync(token); return await r.ReadAsync(token) ? (r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2), r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), r.GetDecimal(4), r.GetString(5), r.GetString(6), r.IsDBNull(7) ? null : r.GetGuid(7)) : null; }
    private static async Task<T?> ScalarAsync<T>(ITransactionContext context, string sql, CancellationToken token, params object[] values)
    {
        var value = await ScalarAsync(context, sql, token, values);
        if (value is null or DBNull) return default;
        if (value is T typed) return typed;

        var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object converted = targetType == typeof(Guid)
            ? Guid.Parse(Convert.ToString(value, CultureInfo.InvariantCulture)!)
            : Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        return (T)converted;
    }
    private static async Task<object?> ScalarAsync(ITransactionContext context, string sql, CancellationToken token, params object[] values) { await using var c = Command(context, sql, values); return await c.ExecuteScalarAsync(token); }
    private static async Task<int> ExecuteCountAsync(ITransactionContext context, string sql, CancellationToken token, params object[] values) { await using var c = Command(context, sql, values); return await c.ExecuteNonQueryAsync(token); }
    private static async Task ExecuteAsync(ITransactionContext context, string sql, CancellationToken token, params object[] values) { await using var c = Command(context, sql, values); await c.ExecuteNonQueryAsync(token); }
    private static NpgsqlCommand Command(ITransactionContext context, string sql, params object[] values)
    {
        var command = new NpgsqlCommand(sql, context.Connection, context.Transaction);
        foreach (var value in values)
            command.Parameters.AddWithValue(value is null ? DBNull.Value : value);
        return command;
    }
    private static object Db(object? value) => value ?? DBNull.Value;
    private static async Task AuditAsync(ITransactionContext context, Guid tenant, string entityType, Guid entityId, string action, Guid actor, object? before, object? after, CancellationToken token) => await ExecuteAsync(context, "insert into business_manufacturing.manufacturing_audit_event(tenant_id,id,entity_type,entity_id,action,actor_id,before_json,after_json) values($1,$2,$3,$4,$5,$6,$7::jsonb,$8::jsonb)", token, tenant, Guid.CreateVersion7(), entityType, entityId, action, actor, Db(before is null ? null : JsonSerializer.Serialize(before)), Db(after is null ? null : JsonSerializer.Serialize(after)));
}
