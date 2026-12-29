using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Core.Services;
using Modules.RealEstateDevelopment.DTOs;
using Modules.RealEstateDevelopment.Services;
using Npgsql;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Payments;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Repositories;

public sealed class RealEstateDevelopmentRepository(NpgsqlDataSource dataSource, IAuditWriter auditWriter)
{
    private const string ModuleId = "real-estate-development";
    private static readonly JsonSerializerOptions SnapshotJsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<IReadOnlyList<RealEstateDevelopmentDto>> ListDevelopmentsAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select d.id, d.legal_entity_id, s.project_id, d.legal_seller_party_id, d.development_code, d.display_name,
                   d.jurisdiction_code, d.authority_state, d.state, d.version
            from business_real_estate.development d
            join business_real_estate.development_project_scope s on s.tenant_id=d.tenant_id and s.development_id=d.id
            where d.tenant_id=$1 and d.legal_entity_id=$2
            order by d.development_code, d.id
            limit 201
            """;
        var items = new List<RealEstateDevelopmentDto>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) items.Add(ReadDevelopment(reader));
        }
        await transaction.CommitAsync(ct);
        return items;
    }

    public async Task<RealEstateDevelopmentDto> GetDevelopmentAsync(TenantId tenant, Guid legalEntityId, Guid id, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var development = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, id, ct);
        await transaction.CommitAsync(ct);
        return development;
    }

    public async Task<RealEstateDevelopmentDto> CreateDevelopmentAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid projectId,
        Guid legalSellerPartyId,
        string code,
        string name,
        string jurisdiction,
        string? authorityReference,
        string? evidenceReference,
        string authorityState,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "development.create", key, hash, ct);
        if (replay is not null)
        {
            var found = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, replay.Value, ct);
            await transaction.CommitAsync(ct);
            return found;
        }

        var id = Guid.CreateVersion7();
        const string insert = """
            insert into business_real_estate.development
                (tenant_id,id,legal_entity_id,development_code,display_name,legal_seller_party_id,jurisdiction_code,
                 seller_authority_reference,authority_evidence_reference,authority_state,created_by,updated_by)
            values ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$11)
            """;
        await using (var command = new NpgsqlCommand(insert, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(code);
            command.Parameters.AddWithValue(name);
            command.Parameters.AddWithValue(legalSellerPartyId);
            command.Parameters.AddWithValue(jurisdiction);
            command.Parameters.AddWithValue((object?)authorityReference ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)evidenceReference ?? DBNull.Value);
            command.Parameters.AddWithValue(authorityState);
            command.Parameters.AddWithValue(actorId);
            try { await command.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.development_code_conflict", 409); }
        }

        await using (var command = new NpgsqlCommand("insert into business_real_estate.development_project_scope(tenant_id,legal_entity_id,development_id,project_id,scope_role,created_by) values($1,$2,$3,$4,'Both',$5)", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(projectId);
            command.Parameters.AddWithValue(actorId);
            await command.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "development.create", key, hash, id, actorId, correlationId, "Created", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "development_created", "development", id,
            new { code, jurisdiction, authorityState, projectId }, ct);
        var result = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, id, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PropertyUnitDto> CreatePropertyUnitAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid developmentId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string code,
        CreatePropertyUnitRequest request,
        string evidence,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "property.create", key, hash, ct);
        if (replay is not null)
        {
            var found = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, replay.Value, ct);
            await transaction.CommitAsync(ct);
            return found;
        }

        var development = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, developmentId, ct);
        if (development.State is "Archived") throw new RealEstateDevelopmentException("realestate.development_not_editable", 409);

        var id = Guid.CreateVersion7();
        var rightId = Guid.CreateVersion7();
        var atomId = Guid.CreateVersion7();

        const string insertUnit = """
            insert into business_real_estate.property_unit(tenant_id,id,legal_entity_id,development_id,location_id,unit_code,unit_type,purpose,
                planned_area,measured_area,area_unit_code,measurement_basis,expected_delivery_date,created_by,updated_by)
            values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$14)
            """;
        await using (var command = new NpgsqlCommand(insertUnit, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue((object?)request.LocationId ?? DBNull.Value);
            command.Parameters.AddWithValue(code);
            command.Parameters.AddWithValue(request.UnitType);
            command.Parameters.AddWithValue(request.Purpose);
            command.Parameters.AddWithValue((object?)request.PlannedArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.MeasuredArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.AreaUnitCode ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.MeasurementBasis ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.ExpectedDeliveryDate ?? DBNull.Value);
            command.Parameters.AddWithValue(actorId);
            try { await command.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            { throw new RealEstateDevelopmentException("realestate.property_location_unavailable", 404); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.property_code_conflict", 409); }
        }

        await using (var command = new NpgsqlCommand(
            "insert into business_real_estate.property_unit_revision(tenant_id,id,legal_entity_id,development_id,unit_id,revision,specification_reference,attributes,planned_area,measured_area,measurement_basis,expected_delivery_date,reason,created_by) values($1,$2,$3,$4,$5,1,$6,'{}'::jsonb,$7,$8,$9,$10,$11,$12)",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(Guid.CreateVersion7());
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(evidence);
            command.Parameters.AddWithValue((object?)request.PlannedArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.MeasuredArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.MeasurementBasis ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)request.ExpectedDeliveryDate ?? DBNull.Value);
            command.Parameters.AddWithValue("Initial property registration");
            command.Parameters.AddWithValue(actorId);
            await command.ExecuteNonQueryAsync(ct);
        }

        var rightCode = $"UNIT-{rightId:N}"[..21].ToUpperInvariant();
        await using (var command = new NpgsqlCommand(
            "insert into business_real_estate.property_right(tenant_id,id,legal_entity_id,development_id,unit_id,right_code,right_kind) values($1,$2,$3,$4,$5,$6,$7)",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(rightId);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(rightCode);
            command.Parameters.AddWithValue(request.UnitType is "Building" ? "Building" : request.UnitType is "Plot" or "LandParcel" ? "Plot" : "Unit");
            try { await command.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.property_right_code_conflict", 409); }
        }

        await using (var command = new NpgsqlCommand(
            "insert into business_real_estate.right_conflict_atom(tenant_id,id,legal_entity_id,development_id,unit_id,atom_code) values($1,$2,$3,$4,$5,$6)",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(atomId);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(code);
            await command.ExecuteNonQueryAsync(ct);
        }

        await using (var command = new NpgsqlCommand(
            "insert into business_real_estate.property_right_atom(tenant_id,legal_entity_id,development_id,property_right_id,atom_id) values($1,$2,$3,$4,$5)",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue(rightId);
            command.Parameters.AddWithValue(atomId);
            await command.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "property.create", key, hash, id, actorId, correlationId, "Created", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_unit_created", "property_unit", id,
            new { developmentId, code, request.UnitType, request.Purpose, evidenceReference = evidence }, ct);
        var result = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, id, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PropertyLocationDto> CreatePropertyLocationAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid developmentId,
        Guid? parentLocationId,
        string kind,
        string code,
        string name,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "location.create", key, hash, ct);
        if (replay is { } priorId)
        {
            var prior = await ReadPropertyLocationAsync(connection, transaction, tenant, legalEntityId, priorId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        _ = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, developmentId, ct);
        if (parentLocationId is { } parentId)
        {
            await using var parent = new NpgsqlCommand(
                "select location_kind from business_real_estate.property_location where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4",
                connection, transaction);
            parent.Parameters.AddWithValue(tenant.Value);
            parent.Parameters.AddWithValue(legalEntityId);
            parent.Parameters.AddWithValue(developmentId);
            parent.Parameters.AddWithValue(parentId);
            var parentKind = await parent.ExecuteScalarAsync(ct) as string ?? throw new RealEstateDevelopmentException("realestate.location_parent_not_found", 404);
            var allowed = parentKind switch
            {
                "Parcel" => kind == "Phase",
                "Phase" => kind == "Building",
                "Building" => kind is "Floor" or "Section",
                "Floor" => kind == "Section",
                _ => false
            };
            if (!allowed) throw new RealEstateDevelopmentException("realestate.location_hierarchy_invalid", 409);
        }
        else if (kind != "Parcel")
        {
            throw new RealEstateDevelopmentException("realestate.location_parent_required", 409);
        }

        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_location(tenant_id,id,legal_entity_id,development_id,parent_location_id,location_kind,location_code,display_name,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(id);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue((object?)parentLocationId ?? DBNull.Value);
            insert.Parameters.AddWithValue(kind);
            insert.Parameters.AddWithValue(code);
            insert.Parameters.AddWithValue(name);
            insert.Parameters.AddWithValue(actorId);
            try { await insert.ExecuteNonQueryAsync(ct); }
            catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.location_code_conflict", 409); }
            catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            { throw new RealEstateDevelopmentException("realestate.location_parent_not_found", 404); }
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "location.create", key, hash, id, actorId, correlationId, "Created", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_location_created", "property_location", id,
            new { developmentId, parentLocationId, kind, code }, ct);
        var result = await ReadPropertyLocationAsync(connection, transaction, tenant, legalEntityId, id, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<IReadOnlyList<PropertyLocationDto>> ListPropertyLocationsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        _ = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, developmentId, ct);
        await using var command = new NpgsqlCommand(
            "select id,development_id,parent_location_id,location_kind,location_code,display_name,sort_order,version from business_real_estate.property_location where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 order by sort_order,location_code,id limit 5001",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(developmentId);
        var items = new List<PropertyLocationDto>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct)) items.Add(ReadPropertyLocation(reader));
        }
        if (items.Count > 5000) throw new RealEstateDevelopmentException("realestate.location_result_limit_exceeded", 413);
        await transaction.CommitAsync(ct);
        return items;
    }

    private const string AvailabilityStatusExpression = """
        case
            when p.operational_state = 'Disputed' or p.release_state = 'Blocked' then 'Blocked'
            when p.release_state = 'Unreleased' then 'Unreleased'
            when p.release_state = 'Withdrawn' then 'Withdrawn'
            when exists(
                select 1 from business_real_estate.active_right_slot s
                join business_real_estate.property_right_atom a on a.tenant_id=s.tenant_id and a.atom_id=s.atom_id
                join business_real_estate.property_claim c on c.tenant_id=s.tenant_id and c.id=s.claim_id
                where a.tenant_id=p.tenant_id and a.property_right_id=r.id
                  and not (c.claim_kind='TemporaryHold' and c.claim_state='Active' and c.disputed=false and c.deposit_payment_id is null and c.expires_at<=clock_timestamp())
                  and (c.disputed=true or c.claim_kind='DisputedBlock' or c.claim_state='Disputed')
            ) then 'Disputed'
            when exists(
                select 1 from business_real_estate.active_right_slot s
                join business_real_estate.property_right_atom a on a.tenant_id=s.tenant_id and a.atom_id=s.atom_id
                join business_real_estate.property_claim c on c.tenant_id=s.tenant_id and c.id=s.claim_id
                where a.tenant_id=p.tenant_id and a.property_right_id=r.id
                  and (c.claim_kind='EffectiveSale' or c.claim_state='Converted')
            ) then 'Contracted'
            when exists(
                select 1 from business_real_estate.active_right_slot s
                join business_real_estate.property_right_atom a on a.tenant_id=s.tenant_id and a.atom_id=s.atom_id
                join business_real_estate.property_claim c on c.tenant_id=s.tenant_id and c.id=s.claim_id
                where a.tenant_id=p.tenant_id and a.property_right_id=r.id
                  and c.claim_kind='Reservation' and c.claim_state='Active'
            ) then 'Reserved'
            when exists(
                select 1 from business_real_estate.active_right_slot s
                join business_real_estate.property_right_atom a on a.tenant_id=s.tenant_id and a.atom_id=s.atom_id
                join business_real_estate.property_claim c on c.tenant_id=s.tenant_id and c.id=s.claim_id
                where a.tenant_id=p.tenant_id and a.property_right_id=r.id
                  and c.claim_kind='TemporaryHold' and c.claim_state='Active'
                  and not (c.disputed=false and c.deposit_payment_id is null and c.expires_at<=clock_timestamp())
            ) then 'Held'
            else 'Available'
        end
        """;

    public async Task<PropertyAvailabilityPage> SearchPropertiesAsync(TenantId tenant, Guid legalEntityId, PropertyAvailabilityQuery query, CancellationToken ct)
    {
        var page = Math.Clamp(query.Page, 1, 100000);
        var size = Math.Clamp(query.PageSize, 1, 200);
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim()[..Math.Min(120, query.Search.Trim().Length)];
        var orderColumn = query.SortBy?.ToLowerInvariant() switch
        {
            "area" => "coalesce(measured_area, planned_area, 0)",
            "unitcode" => "unit_code",
            "deliverydate" => "expected_delivery_date",
            _ => "unit_code"
        };
        var orderDir = string.Equals(query.SortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var sql = $"""
            with derived as (
                select p.id,p.development_id,p.unit_code,p.unit_type,p.purpose,p.planned_area,p.measured_area,p.area_unit_code,p.measurement_basis,
                       p.expected_delivery_date,p.release_state,p.operational_state,p.version,r.id as property_right_id,
                       ({AvailabilityStatusExpression}) as availability_status,
                       r.right_kind, r.right_code, p.location_id
                from business_real_estate.property_unit p
                join business_real_estate.property_right r on r.tenant_id=p.tenant_id and r.unit_id=p.id and r.legal_entity_id=p.legal_entity_id and r.active=true
                where p.tenant_id=$1 and p.legal_entity_id=$2 and ($3::uuid is null or p.development_id=$3)
                  and ($4::text is null or p.unit_type=$4) and ($5::text is null or p.release_state=$5)
                  and ($6::text is null or p.unit_code ilike '%' || $6 || '%') and p.operational_state='Active'
                  and ($9::uuid is null or exists(select 1 from business_real_estate.development_project_scope ps
                    where ps.tenant_id=p.tenant_id and ps.development_id=p.development_id and ps.project_id=$9))
                  and ($10::uuid is null or p.location_id=$10)
                  and ($11::numeric is null or coalesce(p.measured_area, p.planned_area) >= $11)
                  and ($12::numeric is null or coalesce(p.measured_area, p.planned_area) <= $12)
            )
            select id,development_id,unit_code,unit_type,purpose,planned_area,measured_area,area_unit_code,measurement_basis,
                   expected_delivery_date,release_state,operational_state,version,property_right_id,availability_status,
                   right_kind,right_code,location_id
            from derived
            where ($13::text is null or availability_status=$13)
            order by {orderColumn} {orderDir}, id {orderDir}
            offset $7 limit $8
            """;
        var items = new List<PropertyUnitDto>(size + 1);
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue((object?)query.DevelopmentId ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.UnitType ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.ReleaseState ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)search ?? DBNull.Value);
            command.Parameters.AddWithValue((page - 1) * size);
            command.Parameters.AddWithValue(size + 1);
            command.Parameters.AddWithValue((object?)query.ProjectId ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.LocationId ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.MinArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.MaxArea ?? DBNull.Value);
            command.Parameters.AddWithValue((object?)query.AvailabilityStatus ?? DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) items.Add(ReadPropertyUnit(reader));
        }
        var hasMore = items.Count > size;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, page, size, hasMore);
    }

    public async Task<PropertyUnitDto> RecordAuthorityAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid developmentId,
        Guid unitId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string authority,
        string evidence,
        string reason,
        long expectedVersion,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        await using (var check = new NpgsqlCommand("select version from business_real_estate.development where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update", connection, transaction))
        {
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(legalEntityId);
            check.Parameters.AddWithValue(developmentId);
            var version = await check.ExecuteScalarAsync(ct);
            if (version is null) throw new RealEstateDevelopmentException("realestate.development_not_found", 404);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.right_conflict_atom a set authority_reference=$5,authority_evidence_reference=$6,verified=true from business_real_estate.property_right_atom m where a.tenant_id=$1 and a.legal_entity_id=$2 and a.development_id=$3 and m.tenant_id=a.tenant_id and m.atom_id=a.id and exists(select 1 from business_real_estate.property_right r where r.tenant_id=$1 and r.unit_id=$4 and r.id=m.property_right_id) returning a.id",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(developmentId);
            update.Parameters.AddWithValue(unitId);
            update.Parameters.AddWithValue(authority);
            update.Parameters.AddWithValue(evidence);
            var atoms = new List<Guid>();
            await using var reader = await update.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) atoms.Add(reader.GetGuid(0));
            if (atoms.Count == 0) throw new RealEstateDevelopmentException("realestate.property_right_not_found", 404);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.development set authority_state='Verified',seller_authority_reference=coalesce(seller_authority_reference,$6),authority_evidence_reference=$7,version=version+1,updated_by=$4,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and id=$3 and version=$5 and (seller_authority_reference is null or seller_authority_reference=$6)",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(developmentId);
            update.Parameters.AddWithValue(actorId);
            update.Parameters.AddWithValue(expectedVersion);
            update.Parameters.AddWithValue(authority);
            update.Parameters.AddWithValue(evidence);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_authority_verified", "property_unit", unitId,
            new { developmentId, authorityReference = authority, evidenceReference = evidence, reason }, ct);
        var property = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return property;
    }

    public async Task<PropertyUnitDto> ChangeReleaseAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid developmentId,
        Guid unitId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string targetState,
        string authority,
        string evidence,
        string reason,
        long expectedVersion,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "property.release", key, hash, ct);
        if (replay is not null)
        {
            var replayedUnit = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, replay.Value, ct);
            await transaction.CommitAsync(ct);
            return replayedUnit;
        }

        await using var command = new NpgsqlCommand(
            "select p.release_state,p.version,d.authority_state from business_real_estate.property_unit p join business_real_estate.development d on d.tenant_id=p.tenant_id and d.id=p.development_id where p.tenant_id=$1 and p.legal_entity_id=$2 and p.development_id=$3 and p.id=$4 for update of p,d",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(developmentId);
        command.Parameters.AddWithValue(unitId);
        string current;
        long version;
        string authorityState;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.property_not_found", 404);
            current = reader.GetString(0);
            version = reader.GetInt64(1);
            authorityState = reader.GetString(2);
        }

        if (version != expectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (targetState == "Released" && authorityState != "Verified") throw new RealEstateDevelopmentException("realestate.seller_authority_unverified", 409);
        if (targetState == "Released")
        {
            await using var atomCheck = new NpgsqlCommand(
                "select count(*) from business_real_estate.property_right r join business_real_estate.property_right_atom m on m.tenant_id=r.tenant_id and m.property_right_id=r.id join business_real_estate.right_conflict_atom a on a.tenant_id=m.tenant_id and a.id=m.atom_id where r.tenant_id=$1 and r.unit_id=$2 and r.active and r.is_exclusive and not a.verified",
                connection, transaction);
            atomCheck.Parameters.AddWithValue(tenant.Value);
            atomCheck.Parameters.AddWithValue(unitId);
            if (Convert.ToInt64(await atomCheck.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0)
                throw new RealEstateDevelopmentException("realestate.property_right_unverified", 409);
        }
        if (targetState != "Released")
        {
            await using var held = new NpgsqlCommand(
                "select exists(select 1 from business_real_estate.property_right r join business_real_estate.property_right_atom m on m.tenant_id=r.tenant_id and m.property_right_id=r.id join business_real_estate.active_right_slot s on s.tenant_id=m.tenant_id and s.atom_id=m.atom_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.unit_id=$3)",
                connection, transaction);
            held.Parameters.AddWithValue(tenant.Value);
            held.Parameters.AddWithValue(legalEntityId);
            held.Parameters.AddWithValue(unitId);
            if ((bool)(await held.ExecuteScalarAsync(ct) ?? true)) throw new RealEstateDevelopmentException("realestate.property_has_active_claim", 409);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.property_unit set release_state=$5,version=version+1,updated_by=$6,updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4 and version=$7",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(developmentId);
            update.Parameters.AddWithValue(unitId);
            update.Parameters.AddWithValue(targetState);
            update.Parameters.AddWithValue(actorId);
            update.Parameters.AddWithValue(expectedVersion);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_release_event(tenant_id,id,legal_entity_id,development_id,unit_id,from_state,to_state,authority_reference,evidence_reference,decision_reason,authority_verified,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue(unitId);
            insert.Parameters.AddWithValue(current);
            insert.Parameters.AddWithValue(targetState);
            insert.Parameters.AddWithValue(authority);
            insert.Parameters.AddWithValue(evidence);
            insert.Parameters.AddWithValue(reason);
            insert.Parameters.AddWithValue(targetState == "Released");
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "property.release", key, hash, unitId, actorId, correlationId, targetState, ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_release_changed", "property_unit", unitId,
            new { developmentId, from = current, to = targetState, reason, authorityReference = authority, evidenceReference = evidence }, ct);
        var result = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<CreatePropertyRightResult> AddPropertyRightAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid developmentId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string rightCode,
        CreatePropertyRightRequest request,
        string authority,
        string evidence,
        Guid[] atomIds,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "property-right.create", key, hash, ct);
        if (replay is { } priorId)
        {
            var priorCount = await ReadPropertyRightAtomCountAsync(connection, transaction, tenant, legalEntityId, priorId, ct);
            await transaction.CommitAsync(ct);
            return new(priorId, rightCode, priorCount, 1);
        }

        var expandedAtomIds = new List<Guid>();
        if (request.RightKind == "Bundle")
        {
            await using var expand = new NpgsqlCommand(
                "select a.id from business_real_estate.right_conflict_atom a join business_real_estate.property_unit u on u.tenant_id=a.tenant_id and u.id=a.unit_id where a.tenant_id=$1 and a.legal_entity_id=$2 and a.development_id=$3 and a.id=any($4::uuid[]) and u.operational_state<>'Retired' order by a.id",
                connection, transaction);
            expand.Parameters.AddWithValue(tenant.Value);
            expand.Parameters.AddWithValue(legalEntityId);
            expand.Parameters.AddWithValue(developmentId);
            expand.Parameters.AddWithValue(atomIds);
            await using var reader = await expand.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) expandedAtomIds.Add(reader.GetGuid(0));
            if (expandedAtomIds.Count < 2 || !expandedAtomIds.Order().SequenceEqual(atomIds))
                throw new RealEstateDevelopmentException("realestate.right_atom_expansion_mismatch", 409);
        }
        else
        {
            var expansionSql = request.RightKind == "Building"
                ? """
                with recursive location_tree(id) as (
                  select location_id from business_real_estate.property_unit where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4 and location_id is not null
                  union all
                  select child.id from business_real_estate.property_location child join location_tree parent on child.parent_location_id=parent.id
                  where child.tenant_id=$1 and child.legal_entity_id=$2 and child.development_id=$3
                )
                select distinct a.id from business_real_estate.right_conflict_atom a
                where a.tenant_id=$1 and a.legal_entity_id=$2 and a.development_id=$3 and
                  (a.unit_id=$4 or exists(select 1 from business_real_estate.property_unit unit where unit.tenant_id=a.tenant_id and unit.id=a.unit_id and unit.location_id in (select id from location_tree)))
                order by a.id
                """
                : "select id from business_real_estate.right_conflict_atom where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and unit_id=$4 order by id";

            await using (var expand = new NpgsqlCommand(expansionSql, connection, transaction))
            {
                expand.Parameters.AddWithValue(tenant.Value);
                expand.Parameters.AddWithValue(legalEntityId);
                expand.Parameters.AddWithValue(developmentId);
                expand.Parameters.AddWithValue(request.UnitId);
                await using var reader = await expand.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) expandedAtomIds.Add(reader.GetGuid(0));
            }
            if (expandedAtomIds.Count == 0 || !expandedAtomIds.Order().SequenceEqual(atomIds))
                throw new RealEstateDevelopmentException("realestate.right_atom_expansion_mismatch", 409);
        }

        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_right(tenant_id,id,legal_entity_id,development_id,unit_id,right_code,right_kind,is_exclusive,is_independence_verified,authority_reference,authority_evidence_reference) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(id);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue(request.UnitId);
            insert.Parameters.AddWithValue(rightCode);
            insert.Parameters.AddWithValue(request.RightKind);
            insert.Parameters.AddWithValue(request.IsExclusive);
            insert.Parameters.AddWithValue(request.IndependenceVerified);
            insert.Parameters.AddWithValue(authority);
            insert.Parameters.AddWithValue(evidence);
            try { await insert.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) { throw new RealEstateDevelopmentException("realestate.property_not_found", 404); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { throw new RealEstateDevelopmentException("realestate.property_right_conflict", 409); }
        }

        const string link = """
            insert into business_real_estate.property_right_atom(tenant_id,legal_entity_id,development_id,property_right_id,atom_id)
            select $1,$2,$3,$4,a.id from business_real_estate.right_conflict_atom a
            where a.tenant_id=$1 and a.legal_entity_id=$2 and a.development_id=$3 and a.id=any($5::uuid[])
            """;
        await using (var command = new NpgsqlCommand(link, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(developmentId);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(expandedAtomIds.ToArray());
            if (await command.ExecuteNonQueryAsync(ct) != expandedAtomIds.Count) throw new RealEstateDevelopmentException("realestate.right_atom_scope_invalid", 404);
        }

        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_right_registered", "property_right", id,
            new { developmentId, request.UnitId, request.RightKind, request.IsExclusive, request.IndependenceVerified, authorityReference = authority, evidenceReference = evidence, conflictAtomIds = expandedAtomIds }, ct);
        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "property-right.create", key, hash, id, actorId, correlationId, "Created", ct);
        await transaction.CommitAsync(ct);
        return new(id, rightCode, expandedAtomIds.Count, 1);
    }

    public async Task<PropertyClaimResult> AcquireClaimAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid[] rights,
        AcquirePropertyClaimRequest request,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "claim.acquire", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, replay.Value, true, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        var development = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, request.DevelopmentId, ct);
        if (development.Version != request.ExpectedDevelopmentVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (development.AuthorityState != "Verified") throw new RealEstateDevelopmentException("realestate.seller_authority_unverified", 409);

        var atomIds = new List<Guid>();
        const string atomsSql = """
            select distinct a.id
            from business_real_estate.property_right r
            join business_real_estate.property_right_atom m on m.tenant_id=r.tenant_id and m.property_right_id=r.id
            join business_real_estate.right_conflict_atom a on a.tenant_id=m.tenant_id and a.id=m.atom_id
            join business_real_estate.property_unit p on p.tenant_id=r.tenant_id and p.id=r.unit_id
            where r.tenant_id=$1 and r.legal_entity_id=$2 and r.development_id=$3 and r.id=any($4::uuid[])
              and r.active and r.is_exclusive and a.verified and p.release_state='Released' and p.operational_state='Active'
            order by a.id
            """;
        await using (var command = new NpgsqlCommand(atomsSql, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(request.DevelopmentId);
            command.Parameters.AddWithValue(rights);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) atomIds.Add(reader.GetGuid(0));
        }
        if (atomIds.Count == 0) throw new RealEstateDevelopmentException("realestate.property_not_released", 409);

        await using (var validRights = new NpgsqlCommand(
            "select count(*) from business_real_estate.property_right r where r.tenant_id=$1 and r.legal_entity_id=$2 and r.development_id=$3 and r.id=any($4::uuid[]) and r.active and r.is_exclusive and exists(select 1 from business_real_estate.property_right_atom m join business_real_estate.right_conflict_atom a on a.tenant_id=m.tenant_id and a.id=m.atom_id join business_real_estate.property_unit p on p.tenant_id=r.tenant_id and p.id=r.unit_id where m.tenant_id=r.tenant_id and m.property_right_id=r.id and a.verified and p.release_state='Released' and p.operational_state='Active')",
            connection, transaction))
        {
            validRights.Parameters.AddWithValue(tenant.Value);
            validRights.Parameters.AddWithValue(legalEntityId);
            validRights.Parameters.AddWithValue(request.DevelopmentId);
            validRights.Parameters.AddWithValue(rights);
            if (Convert.ToInt32(await validRights.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) != rights.Length)
                throw new RealEstateDevelopmentException("realestate.property_not_released", 409);
        }

        // The ordered row locks serialize overlapping rights before any slot can be acquired.
        await using (var lockSlots = new NpgsqlCommand("select id from business_real_estate.right_conflict_atom where tenant_id=$1 and legal_entity_id=$2 and id=any($3::uuid[]) order by id for update", connection, transaction))
        {
            lockSlots.Parameters.AddWithValue(tenant.Value);
            lockSlots.Parameters.AddWithValue(legalEntityId);
            lockSlots.Parameters.AddWithValue(atomIds.ToArray());
            await using var reader = await lockSlots.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) { }
        }
        await using (var lockClaims = new NpgsqlCommand("select s.claim_id from business_real_estate.active_right_slot s where s.tenant_id=$1 and s.atom_id=any($2::uuid[]) order by s.atom_id for update", connection, transaction))
        {
            lockClaims.Parameters.AddWithValue(tenant.Value);
            lockClaims.Parameters.AddWithValue(atomIds.ToArray());
            await using var reader = await lockClaims.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) { }
        }

        await using (var expire = new NpgsqlCommand("""
            with expired as (
              update business_real_estate.property_claim c set claim_state='Expired',version=version+1
              where c.tenant_id=$1 and c.claim_kind='TemporaryHold' and c.claim_state='Active' and c.disputed=false
                and c.deposit_payment_id is null and c.expires_at<=clock_timestamp()
                and exists(select 1 from business_real_estate.active_right_slot s where s.tenant_id=c.tenant_id and s.claim_id=c.id and s.atom_id=any($2::uuid[]))
              returning c.id,c.legal_entity_id
            ), released as (
              delete from business_real_estate.active_right_slot s using expired e
              where s.tenant_id=$1 and s.claim_id=e.id returning e.legal_entity_id,e.id
            )
            insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,actor_id)
            select $1,gen_random_uuid(),e.legal_entity_id,e.id,'Expired','Temporary hold elapsed under authoritative database time',$3 from released e
            """, connection, transaction))
        {
            expire.Parameters.AddWithValue(tenant.Value);
            expire.Parameters.AddWithValue(atomIds.ToArray());
            expire.Parameters.AddWithValue(actorId);
            await expire.ExecuteNonQueryAsync(ct);
        }

        await using (var occupied = new NpgsqlCommand("select 1 from business_real_estate.active_right_slot where tenant_id=$1 and atom_id=any($2::uuid[]) limit 1", connection, transaction))
        {
            occupied.Parameters.AddWithValue(tenant.Value);
            occupied.Parameters.AddWithValue(atomIds.ToArray());
            if (await occupied.ExecuteScalarAsync(ct) is not null) throw new RealEstateDevelopmentException("realestate.property_unavailable", 409);
        }

        var claimId = Guid.CreateVersion7();
        DateTimeOffset? expiresAt = null;
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_claim(tenant_id,id,legal_entity_id,development_id,claim_kind,claim_state,customer_party_id,expires_at,source_reference,created_by) values($1,$2,$3,$4,$5,'Active',$6,case when $5='TemporaryHold' then clock_timestamp()+make_interval(mins=>$7) else null end,$8,$9) returning expires_at",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(request.DevelopmentId);
            insert.Parameters.AddWithValue(request.ClaimKind);
            insert.Parameters.AddWithValue((object?)request.CustomerPartyId ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)request.HoldMinutes ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)request.SourceReference ?? DBNull.Value);
            insert.Parameters.AddWithValue(actorId);
            await using var expiresReader = await insert.ExecuteReaderAsync(ct);
            if (await expiresReader.ReadAsync(ct) && !expiresReader.IsDBNull(0))
                expiresAt = expiresReader.GetFieldValue<DateTimeOffset>(0);
        }

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.claim_atom(tenant_id,legal_entity_id,development_id,claim_id,atom_id) select $1,$2,$5,$3,unnest($4::uuid[])",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(atomIds.ToArray());
            insert.Parameters.AddWithValue(request.DevelopmentId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.active_right_slot(tenant_id,legal_entity_id,development_id,atom_id,claim_id) select $1,$2,$5,unnest($4::uuid[]),$3",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(atomIds.ToArray());
            insert.Parameters.AddWithValue(request.DevelopmentId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        if (request.ClaimKind == "Reservation")
        {
            var reservationId = Guid.CreateVersion7();
            var number = "RSV-" + claimId.ToString("N")[..16].ToUpperInvariant();
            await using var reserve = new NpgsqlCommand(
                "insert into business_real_estate.reservation(tenant_id,id,legal_entity_id,development_id,claim_id,inquiry_id,offer_id,reservation_number,state,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,'Reserved',$9)",
                connection, transaction);
            reserve.Parameters.AddWithValue(tenant.Value);
            reserve.Parameters.AddWithValue(reservationId);
            reserve.Parameters.AddWithValue(legalEntityId);
            reserve.Parameters.AddWithValue(request.DevelopmentId);
            reserve.Parameters.AddWithValue(claimId);
            reserve.Parameters.AddWithValue((object?)request.InquiryId ?? DBNull.Value);
            reserve.Parameters.AddWithValue((object?)request.OfferId ?? DBNull.Value);
            reserve.Parameters.AddWithValue(number);
            reserve.Parameters.AddWithValue(actorId);
            try { await reserve.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            { throw new RealEstateDevelopmentException("realestate.reservation_context_unavailable", 409); }
        }

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,source_reference,actor_id) values($1,$2,$3,$4,$5,$6,$7,$8)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(request.ClaimKind == "TemporaryHold" ? "Held" : "Reserved");
            insert.Parameters.AddWithValue(request.ClaimKind == "TemporaryHold" ? "Temporary exclusive hold" : "Direct reservation");
            insert.Parameters.AddWithValue((object?)request.SourceReference ?? DBNull.Value);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "claim.acquire", key, hash, claimId, actorId, correlationId, "Active", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_claim_acquired", "property_claim", claimId,
            new { request.DevelopmentId, request.ClaimKind, atomCount = atomIds.Count, expiresAt }, ct);
        await transaction.CommitAsync(ct);
        return new(claimId, request.ClaimKind, "Active", expiresAt, atomIds.Count, 1, false);
    }

    public async Task<PropertyClaimResult> ReleaseClaimAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid claimId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string reason,
        long expectedVersion,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "claim.release", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, replay.Value, true, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var command = new NpgsqlCommand(
            "select claim_kind,claim_state,version,deposit_payment_id,disputed from business_real_estate.property_claim where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(claimId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.claim_not_found", 404);
            if (reader.GetInt64(2) != expectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
            if (reader.GetString(0) == "EffectiveSale" || reader.GetBoolean(4)) throw new RealEstateDevelopmentException("realestate.claim_release_requires_resolution", 409);
            if (!reader.IsDBNull(3)) throw new RealEstateDevelopmentException("realestate.paid_reservation_not_releasable", 409);
            if (reader.GetString(1) is not "Active") throw new RealEstateDevelopmentException("realestate.claim_not_active", 409);
        }

        await using (var delete = new NpgsqlCommand("delete from business_real_estate.active_right_slot where tenant_id=$1 and legal_entity_id=$2 and claim_id=$3", connection, transaction))
        {
            delete.Parameters.AddWithValue(tenant.Value);
            delete.Parameters.AddWithValue(legalEntityId);
            delete.Parameters.AddWithValue(claimId);
            await delete.ExecuteNonQueryAsync(ct);
        }

        await using (var update = new NpgsqlCommand("update business_real_estate.property_claim set claim_state='Released',version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and version=$4", connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(claimId);
            update.Parameters.AddWithValue(expectedVersion);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await using (var updateRes = new NpgsqlCommand("update business_real_estate.reservation set state='Released',expected_version=expected_version+1 where tenant_id=$1 and legal_entity_id=$2 and claim_id=$3 and state='Reserved'", connection, transaction))
        {
            updateRes.Parameters.AddWithValue(tenant.Value);
            updateRes.Parameters.AddWithValue(legalEntityId);
            updateRes.Parameters.AddWithValue(claimId);
            await updateRes.ExecuteNonQueryAsync(ct);
        }

        await using (var insert = new NpgsqlCommand("insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,actor_id) values($1,$2,$3,$4,'Released',$5,$6)", connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(reason);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "claim.release", key, hash, claimId, actorId, correlationId, "Released", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_claim_released", "property_claim", claimId, new { reason }, ct);
        var result = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, claimId, false, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PropertyClaimResult> LinkReservationDepositAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid reservationId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        CompletedPaymentSource source,
        string normalizedCurrency,
        long expectedVersion,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.deposit", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, replay.Value, true, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        Guid claimId;
        Guid? customerPartyId;
        await using (var lockReservation = new NpgsqlCommand(
            "select r.claim_id,r.expected_version,r.deposit_payment_id,c.customer_party_id,r.state from business_real_estate.reservation r join business_real_estate.property_claim c on c.tenant_id=r.tenant_id and c.legal_entity_id=r.legal_entity_id and c.id=r.claim_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.id=$3 for update of r,c",
            connection, transaction))
        {
            lockReservation.Parameters.AddWithValue(tenant.Value);
            lockReservation.Parameters.AddWithValue(legalEntityId);
            lockReservation.Parameters.AddWithValue(reservationId);
            await using var reader = await lockReservation.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.reservation_not_found", 404);
            claimId = reader.GetGuid(0);
            if (reader.GetInt64(1) != expectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
            if (reader.GetString(4) != "Reserved") throw new RealEstateDevelopmentException("realestate.reservation_not_active", 409);
            customerPartyId = reader.IsDBNull(3) ? null : reader.GetGuid(3);
            if (!reader.IsDBNull(2) && reader.GetGuid(2) != source.PaymentId) throw new RealEstateDevelopmentException("realestate.reservation_deposit_conflict", 409);
        }

        if (customerPartyId is { } expectedParty && source.PartyId != expectedParty)
            throw new RealEstateDevelopmentException("realestate.deposit_party_mismatch", 409);

        await using (var existing = new NpgsqlCommand("select 1 from business_real_estate.reservation where tenant_id=$1 and legal_entity_id=$2 and deposit_payment_id=$3 and id<>$4", connection, transaction))
        {
            existing.Parameters.AddWithValue(tenant.Value);
            existing.Parameters.AddWithValue(legalEntityId);
            existing.Parameters.AddWithValue(source.PaymentId);
            existing.Parameters.AddWithValue(reservationId);
            if (await existing.ExecuteScalarAsync(ct) is not null) throw new RealEstateDevelopmentException("realestate.deposit_already_linked", 409);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.reservation set deposit_payment_id=$4,deposit_state='VerifiedPending',deposit_amount=$6,deposit_currency_code=$7,expected_version=expected_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and expected_version=$5",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(reservationId);
            update.Parameters.AddWithValue(source.PaymentId);
            update.Parameters.AddWithValue(expectedVersion);
            update.Parameters.AddWithValue(source.Amount);
            update.Parameters.AddWithValue(normalizedCurrency);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await using (var update = new NpgsqlCommand("update business_real_estate.property_claim set deposit_payment_id=$4,version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and claim_state='Active'", connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(claimId);
            update.Parameters.AddWithValue(source.PaymentId);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.claim_not_active", 409);
        }

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,source_reference,actor_id) values($1,$2,$3,$4,'DepositLinked','Completed owner payment reference linked; instrument clearance is not inferred',$5,$6)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue(source.PaymentId.ToString("D"));
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.deposit", key, hash, claimId, actorId, correlationId, "VerifiedPending", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "reservation_deposit_linked", "reservation", reservationId,
            new { paymentId = source.PaymentId, source.PaymentNumber, source.Amount, source.CurrencyCode }, ct);
        var result = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, claimId, false, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<InquiryDto> CreateInquiryAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid developmentId,
        Guid? customerPartyId,
        Guid? crmLeadId,
        Guid? crmOpportunityId,
        string channel,
        string? source,
        string? notes,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.create", key, hash, ct);
        if (replay is { } priorId)
        {
            var prior = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, priorId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        var competingAttribution = false;
        if (source is not null && (customerPartyId is not null || crmLeadId is not null || crmOpportunityId is not null))
        {
            await using var checkCmd = new NpgsqlCommand("""
                select 1 from business_real_estate.inquiry
                where tenant_id=$1 and legal_entity_id=$2 and development_id=$3
                  and state in ('Open','Qualified')
                  and source_reference is not null and source_reference <> $4
                  and (($5::uuid is not null and customer_party_id=$5)
                    or ($6::uuid is not null and crm_lead_id=$6)
                    or ($7::uuid is not null and crm_opportunity_id=$7))
                limit 1
                """, connection, transaction);
            checkCmd.Parameters.AddWithValue(tenant.Value);
            checkCmd.Parameters.AddWithValue(legalEntityId);
            checkCmd.Parameters.AddWithValue(developmentId);
            checkCmd.Parameters.AddWithValue(source);
            checkCmd.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            checkCmd.Parameters.AddWithValue((object?)crmLeadId ?? DBNull.Value);
            checkCmd.Parameters.AddWithValue((object?)crmOpportunityId ?? DBNull.Value);
            competingAttribution = await checkCmd.ExecuteScalarAsync(ct) is not null;
        }

        var initialState = competingAttribution ? "Disputed" : "Open";
        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.inquiry(tenant_id,id,legal_entity_id,development_id,customer_party_id,crm_lead_id,crm_opportunity_id,channel_code,source_reference,state,notes,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(id);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)crmLeadId ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)crmOpportunityId ?? DBNull.Value);
            insert.Parameters.AddWithValue(channel);
            insert.Parameters.AddWithValue((object?)source ?? DBNull.Value);
            insert.Parameters.AddWithValue(initialState);
            insert.Parameters.AddWithValue((object?)notes ?? DBNull.Value);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.create", key, hash, id, actorId, correlationId, initialState, ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId,
            competingAttribution ? "inquiry_competing_attribution_detected" : "inquiry_created", "inquiry", id,
            new { developmentId, customerPartyId, channel, sourceReference = source, state = initialState }, ct);
        var result = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, id, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PropertyClaimResult> ConfirmHoldAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid claimId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string number,
        ConfirmHoldRequest request,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "hold.confirm", key, hash, ct);
        if (replay is { } priorId)
        {
            var prior = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, priorId, true, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        Guid developmentId;
        long version;
        string state;
        string kind;
        await using (var lockClaim = new NpgsqlCommand(
            "select development_id,version,claim_state,claim_kind from business_real_estate.property_claim where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update",
            connection, transaction))
        {
            lockClaim.Parameters.AddWithValue(tenant.Value);
            lockClaim.Parameters.AddWithValue(legalEntityId);
            lockClaim.Parameters.AddWithValue(claimId);
            await using var reader = await lockClaim.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.claim_not_found", 404);
            developmentId = reader.GetGuid(0);
            version = reader.GetInt64(1);
            state = reader.GetString(2);
            kind = reader.GetString(3);
        }

        if (version != request.ExpectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (kind != "TemporaryHold" || state != "Active") throw new RealEstateDevelopmentException("realestate.hold_not_confirmable", 409);

        if (request.InquiryId is { } inquiryId)
        {
            await using var check = new NpgsqlCommand("select 1 from business_real_estate.inquiry where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4 and state in ('Open','Qualified')", connection, transaction);
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(legalEntityId);
            check.Parameters.AddWithValue(developmentId);
            check.Parameters.AddWithValue(inquiryId);
            if (await check.ExecuteScalarAsync(ct) is null) throw new RealEstateDevelopmentException("realestate.inquiry_unavailable", 409);
        }
        if (request.OfferId is { } offerId)
        {
            await using var check = new NpgsqlCommand("select 1 from business_real_estate.offer o where o.tenant_id=$1 and o.legal_entity_id=$2 and o.development_id=$3 and o.id=$4 and o.state in ('Draft','Issued') and o.valid_until>=current_date", connection, transaction);
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(legalEntityId);
            check.Parameters.AddWithValue(developmentId);
            check.Parameters.AddWithValue(offerId);
            if (await check.ExecuteScalarAsync(ct) is null) throw new RealEstateDevelopmentException("realestate.offer_unavailable", 409);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.property_claim set claim_kind='Reservation',expires_at=null,version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and version=$4 and claim_state='Active' and expires_at>clock_timestamp()",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(claimId);
            update.Parameters.AddWithValue(version);
            if (await update.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.hold_expired", 409);
        }

        var reservationId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.reservation(tenant_id,id,legal_entity_id,development_id,claim_id,inquiry_id,offer_id,reservation_number,state,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,'Reserved',$9)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(reservationId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue(claimId);
            insert.Parameters.AddWithValue((object?)request.InquiryId ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)request.OfferId ?? DBNull.Value);
            insert.Parameters.AddWithValue(number);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await using (var eventInsert = new NpgsqlCommand(
            "insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,source_reference,actor_id) values($1,$2,$3,$4,'Reserved','Temporary hold confirmed as reservation',$5,$6)",
            connection, transaction))
        {
            eventInsert.Parameters.AddWithValue(tenant.Value);
            eventInsert.Parameters.AddWithValue(Guid.CreateVersion7());
            eventInsert.Parameters.AddWithValue(legalEntityId);
            eventInsert.Parameters.AddWithValue(claimId);
            eventInsert.Parameters.AddWithValue(number);
            eventInsert.Parameters.AddWithValue(actorId);
            await eventInsert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "hold.confirm", key, hash, claimId, actorId, correlationId, "Reserved", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "hold_confirmed", "reservation", reservationId, new { claimId, number, request.InquiryId, request.OfferId }, ct);
        var result = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, claimId, false, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<Guid> CreatePriceListAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid developmentId,
        string code,
        string name,
        string currency,
        DateOnly effectiveFrom,
        DateOnly? effectiveTo,
        NormalizedPriceRule[] rules,
        long roundingPolicyVersion,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "price-list.create", key, hash, ct);
        if (replay is not null) { await transaction.CommitAsync(ct); return replay.Value; }

        _ = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, developmentId, ct);
        var listId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.price_list(tenant_id,id,legal_entity_id,development_id,code,display_name,currency_code,created_by) values($1,$2,$3,$4,$5,$6,$7,$8)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(listId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue(code);
            insert.Parameters.AddWithValue(name);
            insert.Parameters.AddWithValue(currency);
            insert.Parameters.AddWithValue(actorId);
            try { await insert.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.price_list_code_conflict", 409); }
        }

        await using (var insertVer = new NpgsqlCommand(
            "insert into business_real_estate.price_list_version(tenant_id,id,legal_entity_id,price_list_id,revision,effective_from,effective_to,version_state,created_by) values($1,$2,$3,$4,1,$5,$6,'Draft',$7)",
            connection, transaction))
        {
            insertVer.Parameters.AddWithValue(tenant.Value);
            insertVer.Parameters.AddWithValue(versionId);
            insertVer.Parameters.AddWithValue(legalEntityId);
            insertVer.Parameters.AddWithValue(listId);
            insertVer.Parameters.AddWithValue(effectiveFrom);
            insertVer.Parameters.AddWithValue((object?)effectiveTo ?? DBNull.Value);
            insertVer.Parameters.AddWithValue(actorId);
            await insertVer.ExecuteNonQueryAsync(ct);
        }

        foreach (var rule in rules)
        {
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.price_rule(tenant_id,id,legal_entity_id,price_list_version_id,priority,scope_kind,scope_reference,unit_type,fixed_price,area_rate,area_basis,included_premium) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(rule.Priority);
            insert.Parameters.AddWithValue(rule.ScopeKind);
            insert.Parameters.AddWithValue((object?)rule.ScopeReference ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.UnitType ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.FixedPrice ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.AreaRate ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.AreaBasis ?? DBNull.Value);
            insert.Parameters.AddWithValue(rule.IncludedPremium);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "price-list.create", key, hash, listId, actorId, correlationId, "Draft", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "price_list_created", "price_list", listId,
            new { versionId, currency, ruleCount = rules.Length, roundingPolicyVersion }, ct);
        await transaction.CommitAsync(ct);
        return listId;
    }

    public async Task<Guid> CreatePaymentPlanAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        Guid developmentId,
        string code,
        string name,
        string currency,
        PaymentPlanLineInput[] lines,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "payment-plan.create", key, hash, ct);
        if (replay is not null) { await transaction.CommitAsync(ct); return replay.Value; }

        _ = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, developmentId, ct);
        var planId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.payment_plan_template(tenant_id,id,legal_entity_id,development_id,code,display_name,currency_code,created_by) values($1,$2,$3,$4,$5,$6,$7,$8)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(planId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(developmentId);
            insert.Parameters.AddWithValue(code);
            insert.Parameters.AddWithValue(name);
            insert.Parameters.AddWithValue(currency);
            insert.Parameters.AddWithValue(actorId);
            try { await insert.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.payment_plan_code_conflict", 409); }
        }

        await using (var insertVer = new NpgsqlCommand(
            "insert into business_real_estate.payment_plan_version(tenant_id,id,legal_entity_id,plan_template_id,revision,version_state,created_by) values($1,$2,$3,$4,1,'Draft',$5)",
            connection, transaction))
        {
            insertVer.Parameters.AddWithValue(tenant.Value);
            insertVer.Parameters.AddWithValue(versionId);
            insertVer.Parameters.AddWithValue(legalEntityId);
            insertVer.Parameters.AddWithValue(planId);
            insertVer.Parameters.AddWithValue(actorId);
            await insertVer.ExecuteNonQueryAsync(ct);
        }

        foreach (var line in lines)
        {
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.payment_plan_line(tenant_id,id,legal_entity_id,plan_version_id,sequence,allocation_kind,amount,percentage,due_date_basis,due_date,days_after_basis,component_code) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(line.Sequence);
            insert.Parameters.AddWithValue(line.AllocationKind);
            insert.Parameters.AddWithValue((object?)line.Amount ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)line.Percentage ?? DBNull.Value);
            insert.Parameters.AddWithValue(line.DueDateBasis);
            insert.Parameters.AddWithValue((object?)line.DueDate ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)line.DaysAfterBasis ?? DBNull.Value);
            insert.Parameters.AddWithValue(line.ComponentCode);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "payment-plan.create", key, hash, planId, actorId, correlationId, "Draft", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "payment_plan_created", "payment_plan_template", planId,
            new { versionId, lineCount = lines.Length }, ct);
        await transaction.CommitAsync(ct);
        return planId;
    }

    public async Task PublishPriceListAsync(TenantId tenant, Guid legalEntityId, Guid priceListId, Guid actorId, Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using (var supersede = new NpgsqlCommand(
            "update business_real_estate.price_list_version set version_state='Superseded' where tenant_id=$1 and legal_entity_id=$2 and price_list_id=$3 and version_state='Published'",
            connection, transaction))
        {
            supersede.Parameters.AddWithValue(tenant.Value);
            supersede.Parameters.AddWithValue(legalEntityId);
            supersede.Parameters.AddWithValue(priceListId);
            await supersede.ExecuteNonQueryAsync(ct);
        }
        await using (var updateVersion = new NpgsqlCommand(
            "update business_real_estate.price_list_version v set version_state='Published' where v.tenant_id=$1 and v.legal_entity_id=$2 and v.price_list_id=$3 and v.version_state='Draft' and exists(select 1 from business_real_estate.price_rule r where r.tenant_id=v.tenant_id and r.price_list_version_id=v.id) returning v.id",
            connection, transaction))
        {
            updateVersion.Parameters.AddWithValue(tenant.Value);
            updateVersion.Parameters.AddWithValue(legalEntityId);
            updateVersion.Parameters.AddWithValue(priceListId);
            var version = await updateVersion.ExecuteScalarAsync(ct);
            if (version is null) throw new RealEstateDevelopmentException("realestate.price_list_not_publishable", 409);
        }
        await using (var updateList = new NpgsqlCommand("update business_real_estate.price_list set state='Published',version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            updateList.Parameters.AddWithValue(tenant.Value);
            updateList.Parameters.AddWithValue(legalEntityId);
            updateList.Parameters.AddWithValue(priceListId);
            await updateList.ExecuteNonQueryAsync(ct);
        }
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "price_list_published", "price_list", priceListId, new { }, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task PublishPaymentPlanAsync(TenantId tenant, Guid legalEntityId, Guid planId, Guid actorId, Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await using (var check = new NpgsqlCommand(
            "select count(*),coalesce(sum(percentage),0),count(*) filter(where allocation_kind='Residual'),count(*) filter(where allocation_kind='FixedAmount') from business_real_estate.payment_plan_version v join business_real_estate.payment_plan_line l on l.tenant_id=v.tenant_id and l.plan_version_id=v.id where v.tenant_id=$1 and v.legal_entity_id=$2 and v.plan_template_id=$3 and v.version_state='Draft' group by v.id",
            connection, transaction))
        {
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(legalEntityId);
            check.Parameters.AddWithValue(planId);
            await using var reader = await check.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) || reader.GetInt32(0) == 0 || reader.GetDecimal(1) > 100m || reader.GetInt32(2) > 1
                || (reader.GetInt32(2) == 0 && (reader.GetInt32(3) != 0 || reader.GetDecimal(1) != 100m)))
                throw new RealEstateDevelopmentException("realestate.payment_plan_not_publishable", 409);
        }
        await using (var supersede = new NpgsqlCommand(
            "update business_real_estate.payment_plan_version set version_state='Superseded' where tenant_id=$1 and legal_entity_id=$2 and plan_template_id=$3 and version_state='Published'",
            connection, transaction))
        {
            supersede.Parameters.AddWithValue(tenant.Value);
            supersede.Parameters.AddWithValue(legalEntityId);
            supersede.Parameters.AddWithValue(planId);
            await supersede.ExecuteNonQueryAsync(ct);
        }
        await using (var updateVersion = new NpgsqlCommand("update business_real_estate.payment_plan_version set version_state='Published' where tenant_id=$1 and legal_entity_id=$2 and plan_template_id=$3 and version_state='Draft' returning id", connection, transaction))
        {
            updateVersion.Parameters.AddWithValue(tenant.Value);
            updateVersion.Parameters.AddWithValue(legalEntityId);
            updateVersion.Parameters.AddWithValue(planId);
            if (await updateVersion.ExecuteScalarAsync(ct) is null) throw new RealEstateDevelopmentException("realestate.payment_plan_not_found", 404);
        }
        await using (var updatePlan = new NpgsqlCommand("update business_real_estate.payment_plan_template set state='Published',version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            updatePlan.Parameters.AddWithValue(tenant.Value);
            updatePlan.Parameters.AddWithValue(legalEntityId);
            updatePlan.Parameters.AddWithValue(planId);
            await updatePlan.ExecuteNonQueryAsync(ct);
        }
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "payment_plan_published", "payment_plan_template", planId, new { }, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<string> ReadPriceListCurrencyAsync(TenantId tenant, Guid entity, Guid versionId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, entity, ct);
        await using var command = new NpgsqlCommand(
            "select l.currency_code from business_real_estate.price_list_version v join business_real_estate.price_list l on l.tenant_id=v.tenant_id and l.id=v.price_list_id where v.tenant_id=$1 and v.legal_entity_id=$2 and v.id=$3",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(versionId);
        var value = await command.ExecuteScalarAsync(ct);
        if (value is null) throw new RealEstateDevelopmentException("realestate.price_list_version_not_found", 404);
        await transaction.CommitAsync(ct);
        return (string)value;
    }

    public async Task<OfferPreviewResult> PreviewOfferAsync(
        TenantId tenant,
        Guid legalEntityId,
        OfferPreviewRequest request,
        FinancialCalculationContextSnapshotContract context,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await CalculateOfferAsync(connection, transaction, tenant, legalEntityId, request, context, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<OfferDto?> FindOfferReplayAsync(TenantId tenant, Guid legalEntityId, string key, string hash, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var priorId = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "offer.create", key, hash, ct);
        if (priorId is { } existingId)
        {
            var prior = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, existingId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }
        await transaction.CommitAsync(ct);
        return null;
    }

    public async Task<OfferDto> CreateOfferAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        CreateOfferRequest request,
        OfferPreviewResult terms,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "offer.create", key, hash, ct);
        if (replay is { } concurrentReplay)
        {
            var prior = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, concurrentReplay, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var check = new NpgsqlCommand("select p.version,p.release_state from business_real_estate.property_unit p join business_real_estate.property_right r on r.tenant_id=p.tenant_id and r.unit_id=p.id where p.tenant_id=$1 and p.legal_entity_id=$2 and r.id=$3 for update of p", connection, transaction))
        {
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(legalEntityId);
            check.Parameters.AddWithValue(request.Terms.PropertyRightId);
            await using var reader = await check.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.property_right_not_found", 404);
            if (reader.GetInt64(0) != terms.PropertyVersion || reader.GetString(1) != "Released")
                throw new RealEstateDevelopmentException("realestate.offer_preview_stale", 409);
        }

        await using (var occupied = new NpgsqlCommand("select 1 from business_real_estate.active_right_slot s join business_real_estate.property_right_atom a on a.tenant_id=s.tenant_id and a.atom_id=s.atom_id where s.tenant_id=$1 and a.property_right_id=$2 limit 1", connection, transaction))
        {
            occupied.Parameters.AddWithValue(tenant.Value);
            occupied.Parameters.AddWithValue(request.Terms.PropertyRightId);
            if (await occupied.ExecuteScalarAsync(ct) is not null)
                throw new RealEstateDevelopmentException("realestate.property_unavailable", 409);
        }

        var offerId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.offer(tenant_id,id,legal_entity_id,development_id,property_right_id,customer_party_id,state,current_revision,valid_until,created_by) select $1,$2,$3,r.development_id,$4,$5,'Draft',1,$6,$7 from business_real_estate.property_right r where r.tenant_id=$1 and r.legal_entity_id=$3 and r.id=$4",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(offerId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(request.Terms.PropertyRightId);
            insert.Parameters.AddWithValue((object?)request.Terms.CustomerPartyId ?? DBNull.Value);
            insert.Parameters.AddWithValue(request.Terms.ValidUntil);
            insert.Parameters.AddWithValue(actorId);
            if (await insert.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.property_right_not_found", 404);
        }

        var snapshot = JsonSerializer.Serialize(new
        {
            terms.PropertyRightId, terms.PropertyUnitId, terms.UnitCode, terms.PriceListVersionId,
            terms.PaymentPlanVersionId, terms.BasePrice, terms.DiscountAmount, terms.NegotiatedPrice,
            terms.CurrencyCode, terms.PriceDate, terms.ValidUntil, terms.SnapshotFingerprint,
            terms.PropertyVersion, terms.PriceListRevision, terms.PaymentPlanRevision
        });
        var schedule = JsonSerializer.Serialize(terms.Schedule);
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.offer_revision(tenant_id,id,legal_entity_id,offer_id,revision,price_list_version_id,plan_version_id,currency_code,base_price,negotiated_price,discount_amount,discount_reason,commercial_snapshot,schedule_snapshot,valid_from,valid_until,created_by) values($1,$2,$3,$4,1,$5,$6,$7,$8,$9,$10,$11,$12::jsonb,$13::jsonb,$14,$15,$16)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(offerId);
            insert.Parameters.AddWithValue(request.Terms.PriceListVersionId);
            insert.Parameters.AddWithValue(request.Terms.PaymentPlanVersionId);
            insert.Parameters.AddWithValue(terms.CurrencyCode);
            insert.Parameters.AddWithValue(terms.BasePrice);
            insert.Parameters.AddWithValue(terms.NegotiatedPrice);
            insert.Parameters.AddWithValue(terms.DiscountAmount);
            insert.Parameters.AddWithValue((object?)request.Terms.DiscountReason ?? DBNull.Value);
            insert.Parameters.AddWithValue(snapshot);
            insert.Parameters.AddWithValue(schedule);
            insert.Parameters.AddWithValue(terms.PriceDate);
            insert.Parameters.AddWithValue(terms.ValidUntil);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "offer.create", key, hash, offerId, actorId, correlationId, "Draft", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "offer_created", "offer", offerId,
            new { terms.SnapshotFingerprint, terms.PriceListVersionId, terms.PaymentPlanVersionId, terms.NegotiatedPrice, terms.CurrencyCode }, ct);
        await transaction.CommitAsync(ct);
        return new(offerId, 1, "Draft", terms, DateTimeOffset.UtcNow);
    }

    public async Task<OfferDto> GetOfferAsync(TenantId tenant, Guid legalEntityId, Guid offerId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PriceListPage> ListPriceListsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select l.id, l.development_id, l.code, l.display_name, l.currency_code, l.state, l.version,
                   v.id, v.revision, v.effective_from, v.effective_to
            from business_real_estate.price_list l
            join lateral (
                select id, revision, effective_from, effective_to
                from business_real_estate.price_list_version
                where tenant_id=l.tenant_id and price_list_id=l.id
                order by (version_state='Published') desc, revision desc
                limit 1
            ) v on true
            where l.tenant_id=$1 and l.legal_entity_id=$2
              and ($3::uuid is null or l.development_id=$3)
              and ($4::text is null or l.state=$4)
            order by l.code, l.id
            offset $5 limit $6
            """;
        var items = new List<PriceListSummaryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), reader.GetInt64(6), reader.GetGuid(7),
                    reader.GetInt32(8), DateOnly.FromDateTime(reader.GetDateTime(9)),
                    reader.IsDBNull(10) ? null : DateOnly.FromDateTime(reader.GetDateTime(10))));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<PriceListDto> GetPriceListAsync(TenantId tenant, Guid legalEntityId, Guid priceListId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);

        Guid developmentId; string code; string displayName; string currency; string state; long version;
        await using (var cmd = new NpgsqlCommand(
            "select development_id, code, display_name, currency_code, state, version from business_real_estate.price_list where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue(priceListId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.price_list_not_found", 404);
            developmentId = reader.GetGuid(0); code = reader.GetString(1); displayName = reader.GetString(2);
            currency = reader.GetString(3); state = reader.GetString(4); version = reader.GetInt64(5);
        }

        var versions = new List<PriceListVersionDto>();
        await using (var vCmd = new NpgsqlCommand(
            "select id, revision, effective_from, effective_to, version_state from business_real_estate.price_list_version where tenant_id=$1 and legal_entity_id=$2 and price_list_id=$3 order by revision desc",
            connection, transaction))
        {
            vCmd.Parameters.AddWithValue(tenant.Value);
            vCmd.Parameters.AddWithValue(legalEntityId);
            vCmd.Parameters.AddWithValue(priceListId);
            await using var reader = await vCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                versions.Add(new(reader.GetGuid(0), reader.GetInt32(1), DateOnly.FromDateTime(reader.GetDateTime(2)),
                    reader.IsDBNull(3) ? null : DateOnly.FromDateTime(reader.GetDateTime(3)), reader.GetString(4), []));
            }
        }

        for (var i = 0; i < versions.Count; i++)
        {
            var v = versions[i];
            var rules = new List<PriceRuleInput>();
            await using var rCmd = new NpgsqlCommand(
                "select scope_kind, scope_reference, unit_type, fixed_price, area_rate, area_basis, included_premium from business_real_estate.price_rule where tenant_id=$1 and legal_entity_id=$2 and price_list_version_id=$3 order by priority desc, id",
                connection, transaction);
            rCmd.Parameters.AddWithValue(tenant.Value);
            rCmd.Parameters.AddWithValue(legalEntityId);
            rCmd.Parameters.AddWithValue(v.Id);
            await using var reader = await rCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rules.Add(new(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetGuid(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                    reader.IsDBNull(4) ? null : reader.GetDecimal(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetDecimal(6)));
            }
            versions[i] = v with { Rules = rules };
        }

        var current = versions.FirstOrDefault(v => v.VersionState == "Published") ?? versions.First();
        await transaction.CommitAsync(ct);
        return new(priceListId, developmentId, code, displayName, currency, state, version, current.Id, current.Revision, current.EffectiveFrom, current.EffectiveTo, versions);
    }

    public async Task<PriceListVersionDto> CreatePriceListRevisionAsync(
        TenantId tenant, Guid legalEntityId, Guid priceListId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, DateOnly effectiveFrom, DateOnly? effectiveTo, NormalizedPriceRule[] rules, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "price-list.revise", key, hash, ct);
        if (replay is { } existingVersionId)
        {
            var dto = await GetPriceListAsync(tenant, legalEntityId, priceListId, ct);
            var existing = dto.Versions.First(v => v.Id == existingVersionId);
            await transaction.CommitAsync(ct);
            return existing;
        }

        int nextRevision;
        await using (var revCmd = new NpgsqlCommand(
            "select coalesce(max(v.revision), 0) + 1 from business_real_estate.price_list l join business_real_estate.price_list_version v on v.tenant_id=l.tenant_id and v.price_list_id=l.id where l.tenant_id=$1 and l.legal_entity_id=$2 and l.id=$3",
            connection, transaction))
        {
            revCmd.Parameters.AddWithValue(tenant.Value);
            revCmd.Parameters.AddWithValue(legalEntityId);
            revCmd.Parameters.AddWithValue(priceListId);
            var scalar = await revCmd.ExecuteScalarAsync(ct);
            if (scalar is null or DBNull) throw new RealEstateDevelopmentException("realestate.price_list_not_found", 404);
            nextRevision = Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
            if (nextRevision <= 1) throw new RealEstateDevelopmentException("realestate.price_list_not_found", 404);
        }

        var versionId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.price_list_version(tenant_id,id,legal_entity_id,price_list_id,revision,effective_from,effective_to,version_state,created_by) values($1,$2,$3,$4,$5,$6,$7,'Draft',$8)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(priceListId);
            insert.Parameters.AddWithValue(nextRevision);
            insert.Parameters.AddWithValue(effectiveFrom);
            insert.Parameters.AddWithValue((object?)effectiveTo ?? DBNull.Value);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        foreach (var rule in rules)
        {
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.price_rule(tenant_id,id,legal_entity_id,price_list_version_id,priority,scope_kind,scope_reference,unit_type,fixed_price,area_rate,area_basis,included_premium) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(rule.Priority);
            insert.Parameters.AddWithValue(rule.ScopeKind);
            insert.Parameters.AddWithValue((object?)rule.ScopeReference ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.UnitType ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.FixedPrice ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.AreaRate ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)rule.AreaBasis ?? DBNull.Value);
            insert.Parameters.AddWithValue(rule.IncludedPremium);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "price-list.revise", key, hash, versionId, actorId, correlationId, "Draft", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "price_list_revised", "price_list", priceListId,
            new { versionId, revision = nextRevision, ruleCount = rules.Length }, ct);
        await transaction.CommitAsync(ct);
        return new(versionId, nextRevision, effectiveFrom, effectiveTo, "Draft",
            rules.Select(r => new PriceRuleInput(r.ScopeKind, r.ScopeReference, r.UnitType, r.FixedPrice, r.AreaRate, r.AreaBasis, r.IncludedPremium)).ToArray());
    }

    public async Task<PaymentPlanPage> ListPaymentPlansAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select t.id, t.development_id, t.code, t.display_name, t.currency_code, t.state, t.version, v.id, v.revision
            from business_real_estate.payment_plan_template t
            join lateral (
                select id, revision
                from business_real_estate.payment_plan_version
                where tenant_id=t.tenant_id and plan_template_id=t.id
                order by (version_state='Published') desc, revision desc
                limit 1
            ) v on true
            where t.tenant_id=$1 and t.legal_entity_id=$2
              and ($3::uuid is null or t.development_id=$3)
              and ($4::text is null or t.state=$4)
            order by t.code, t.id
            offset $5 limit $6
            """;
        var items = new List<PaymentPlanSummaryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), reader.GetInt64(6), reader.GetGuid(7), reader.GetInt32(8)));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<PaymentPlanDto> GetPaymentPlanAsync(TenantId tenant, Guid legalEntityId, Guid planId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);

        Guid developmentId; string code; string displayName; string currency; string state; long version;
        await using (var cmd = new NpgsqlCommand(
            "select development_id, code, display_name, currency_code, state, version from business_real_estate.payment_plan_template where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue(planId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.payment_plan_not_found", 404);
            developmentId = reader.GetGuid(0); code = reader.GetString(1); displayName = reader.GetString(2);
            currency = reader.GetString(3); state = reader.GetString(4); version = reader.GetInt64(5);
        }

        var versions = new List<PaymentPlanVersionDto>();
        await using (var vCmd = new NpgsqlCommand(
            "select id, revision, version_state from business_real_estate.payment_plan_version where tenant_id=$1 and legal_entity_id=$2 and plan_template_id=$3 order by revision desc",
            connection, transaction))
        {
            vCmd.Parameters.AddWithValue(tenant.Value);
            vCmd.Parameters.AddWithValue(legalEntityId);
            vCmd.Parameters.AddWithValue(planId);
            await using var reader = await vCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                versions.Add(new(reader.GetGuid(0), reader.GetInt32(1), reader.GetString(2), []));
        }

        for (var i = 0; i < versions.Count; i++)
        {
            var v = versions[i];
            var lines = new List<PaymentPlanLineInput>();
            await using var lCmd = new NpgsqlCommand(
                "select sequence, allocation_kind, amount, percentage, due_date_basis, due_date, days_after_basis, component_code from business_real_estate.payment_plan_line where tenant_id=$1 and legal_entity_id=$2 and plan_version_id=$3 order by sequence",
                connection, transaction);
            lCmd.Parameters.AddWithValue(tenant.Value);
            lCmd.Parameters.AddWithValue(legalEntityId);
            lCmd.Parameters.AddWithValue(v.Id);
            await using var reader = await lCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                lines.Add(new(reader.GetInt32(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                    reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : DateOnly.FromDateTime(reader.GetDateTime(5)),
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.GetString(7)));
            }
            versions[i] = v with { Lines = lines };
        }

        var current = versions.FirstOrDefault(v => v.VersionState == "Published") ?? versions.First();
        await transaction.CommitAsync(ct);
        return new(planId, developmentId, code, displayName, currency, state, version, current.Id, current.Revision, versions);
    }

    public async Task<PaymentPlanVersionDto> CreatePaymentPlanRevisionAsync(
        TenantId tenant, Guid legalEntityId, Guid planId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, PaymentPlanLineInput[] lines, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "payment-plan.revise", key, hash, ct);
        if (replay is { } existingVersionId)
        {
            var dto = await GetPaymentPlanAsync(tenant, legalEntityId, planId, ct);
            var existing = dto.Versions.First(v => v.Id == existingVersionId);
            await transaction.CommitAsync(ct);
            return existing;
        }

        int nextRevision;
        await using (var revCmd = new NpgsqlCommand(
            "select coalesce(max(v.revision), 0) + 1 from business_real_estate.payment_plan_template t join business_real_estate.payment_plan_version v on v.tenant_id=t.tenant_id and v.plan_template_id=t.id where t.tenant_id=$1 and t.legal_entity_id=$2 and t.id=$3",
            connection, transaction))
        {
            revCmd.Parameters.AddWithValue(tenant.Value);
            revCmd.Parameters.AddWithValue(legalEntityId);
            revCmd.Parameters.AddWithValue(planId);
            var scalar = await revCmd.ExecuteScalarAsync(ct);
            if (scalar is null or DBNull) throw new RealEstateDevelopmentException("realestate.payment_plan_not_found", 404);
            nextRevision = Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
            if (nextRevision <= 1) throw new RealEstateDevelopmentException("realestate.payment_plan_not_found", 404);
        }

        var versionId = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.payment_plan_version(tenant_id,id,legal_entity_id,plan_template_id,revision,version_state,created_by) values($1,$2,$3,$4,$5,'Draft',$6)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(planId);
            insert.Parameters.AddWithValue(nextRevision);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        foreach (var line in lines)
        {
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.payment_plan_line(tenant_id,id,legal_entity_id,plan_version_id,sequence,allocation_kind,amount,percentage,due_date_basis,due_date,days_after_basis,component_code) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(versionId);
            insert.Parameters.AddWithValue(line.Sequence);
            insert.Parameters.AddWithValue(line.AllocationKind);
            insert.Parameters.AddWithValue((object?)line.Amount ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)line.Percentage ?? DBNull.Value);
            insert.Parameters.AddWithValue(line.DueDateBasis);
            insert.Parameters.AddWithValue((object?)line.DueDate ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)line.DaysAfterBasis ?? DBNull.Value);
            insert.Parameters.AddWithValue(line.ComponentCode);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "payment-plan.revise", key, hash, versionId, actorId, correlationId, "Draft", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "payment_plan_revised", "payment_plan_template", planId,
            new { versionId, revision = nextRevision, lineCount = lines.Length }, ct);
        await transaction.CommitAsync(ct);
        return new(versionId, nextRevision, "Draft", lines);
    }

    public async Task<OfferPage> ListOffersAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, Guid? propertyRightId, Guid? customerPartyId, string? state, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select o.id, o.development_id, o.property_right_id, o.customer_party_id, o.current_revision, o.state,
                   o.valid_until, r.currency_code, r.negotiated_price, o.created_at
            from business_real_estate.offer o
            join business_real_estate.offer_revision r on r.tenant_id=o.tenant_id and r.offer_id=o.id and r.revision=o.current_revision
            where o.tenant_id=$1 and o.legal_entity_id=$2
              and ($3::uuid is null or o.development_id=$3)
              and ($4::uuid is null or o.property_right_id=$4)
              and ($5::uuid is null or o.customer_party_id=$5)
              and ($6::text is null or o.state=$6)
            order by o.created_at desc, o.id desc
            offset $7 limit $8
            """;
        var items = new List<OfferSummaryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)propertyRightId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2),
                    reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.GetInt32(4), reader.GetString(5),
                    reader.IsDBNull(6) ? null : DateOnly.FromDateTime(reader.GetDateTime(6)),
                    reader.GetString(7), reader.GetDecimal(8), reader.GetFieldValue<DateTimeOffset>(9)));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<OfferDto> ReviseOfferAsync(
        TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, ReviseOfferRequest request, OfferPreviewResult terms, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "offer.revise", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        int currentRevision; string state; Guid existingRightId;
        await using (var lockOffer = new NpgsqlCommand(
            "select current_revision, state, property_right_id from business_real_estate.offer where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update",
            connection, transaction))
        {
            lockOffer.Parameters.AddWithValue(tenant.Value);
            lockOffer.Parameters.AddWithValue(legalEntityId);
            lockOffer.Parameters.AddWithValue(offerId);
            await using var reader = await lockOffer.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.offer_not_found", 404);
            currentRevision = reader.GetInt32(0);
            state = reader.GetString(1);
            existingRightId = reader.GetGuid(2);
        }

        if (currentRevision != request.ExpectedRevision) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (state is not ("Draft" or "Issued" or "Expired")) throw new RealEstateDevelopmentException("realestate.offer_not_revisable", 409);
        if (existingRightId != request.Terms.PropertyRightId) throw new RealEstateDevelopmentException("realestate.offer_property_mismatch", 409);

        var nextRevision = currentRevision + 1;
        var snapshot = JsonSerializer.Serialize(new
        {
            terms.PropertyRightId, terms.PropertyUnitId, terms.UnitCode, terms.PriceListVersionId,
            terms.PaymentPlanVersionId, terms.BasePrice, terms.DiscountAmount, terms.NegotiatedPrice,
            terms.CurrencyCode, terms.PriceDate, terms.ValidUntil, terms.SnapshotFingerprint,
            terms.PropertyVersion, terms.PriceListRevision, terms.PaymentPlanRevision
        });
        var schedule = JsonSerializer.Serialize(terms.Schedule);

        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.offer_revision(tenant_id,id,legal_entity_id,offer_id,revision,price_list_version_id,plan_version_id,currency_code,base_price,negotiated_price,discount_amount,discount_reason,commercial_snapshot,schedule_snapshot,valid_from,valid_until,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13::jsonb,$14::jsonb,$15,$16,$17)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(offerId);
            insert.Parameters.AddWithValue(nextRevision);
            insert.Parameters.AddWithValue(request.Terms.PriceListVersionId);
            insert.Parameters.AddWithValue(request.Terms.PaymentPlanVersionId);
            insert.Parameters.AddWithValue(terms.CurrencyCode);
            insert.Parameters.AddWithValue(terms.BasePrice);
            insert.Parameters.AddWithValue(terms.NegotiatedPrice);
            insert.Parameters.AddWithValue(terms.DiscountAmount);
            insert.Parameters.AddWithValue((object?)request.Terms.DiscountReason ?? DBNull.Value);
            insert.Parameters.AddWithValue(snapshot);
            insert.Parameters.AddWithValue(schedule);
            insert.Parameters.AddWithValue(terms.PriceDate);
            insert.Parameters.AddWithValue(terms.ValidUntil);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.offer set current_revision=$4, state='Draft', valid_until=$5, customer_party_id=coalesce($6, customer_party_id) where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(offerId);
            update.Parameters.AddWithValue(nextRevision);
            update.Parameters.AddWithValue(terms.ValidUntil);
            update.Parameters.AddWithValue((object?)request.Terms.CustomerPartyId ?? DBNull.Value);
            await update.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "offer.revise", key, hash, offerId, actorId, correlationId, $"Rev{nextRevision}", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "offer_revised", "offer", offerId,
            new { revision = nextRevision, terms.SnapshotFingerprint, terms.NegotiatedPrice }, ct);
        var result = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<OfferDto> IssueOfferAsync(
        TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "offer.issue", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.offer set state='Issued' where tenant_id=$1 and legal_entity_id=$2 and id=$3 and state='Draft' and (valid_until is null or valid_until >= current_date) returning id",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(offerId);
            if (await update.ExecuteScalarAsync(ct) is null)
                throw new RealEstateDevelopmentException("realestate.offer_not_issuable", 409);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "offer.issue", key, hash, offerId, actorId, correlationId, "Issued", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "offer_issued", "offer", offerId, new { }, ct);
        var result = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<OfferDto> WithdrawOfferAsync(
        TenantId tenant, Guid legalEntityId, Guid offerId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, string reason, int expectedRevision, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "offer.withdraw", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.offer set state='Withdrawn' where tenant_id=$1 and legal_entity_id=$2 and id=$3 and current_revision=$4 and state in ('Draft','Issued') returning id",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(offerId);
            update.Parameters.AddWithValue(expectedRevision);
            if (await update.ExecuteScalarAsync(ct) is null)
                throw new RealEstateDevelopmentException("realestate.offer_not_withdrawable", 409);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "offer.withdraw", key, hash, offerId, actorId, correlationId, "Withdrawn", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "offer_withdrawn", "offer", offerId, new { reason }, ct);
        var result = await ReadOfferAsync(connection, transaction, tenant, legalEntityId, offerId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<SaleContractDto> RecordSaleContractAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        string number,
        string evidence,
        string currency,
        CreateSaleContractRequest request,
        ContractPartyInput[] parties,
        ContractScheduleInput[] schedule,
        IReadOnlyDictionary<Guid, string> visibleNames,
        Guid expectedSellerPartyId,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "sale-contract.record", key, hash, ct);
        if (replay is { } priorId)
        {
            var prior = await ReadSaleContractAsync(connection, transaction, tenant, legalEntityId, priorId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        var development = await GetDevelopmentAsync(connection, transaction, tenant, legalEntityId, request.DevelopmentId, ct);
        Guid sellerPartyId;
        await using (var property = new NpgsqlCommand(
            "select d.legal_seller_party_id,p.release_state,p.operational_state,r.development_id from business_real_estate.development d join business_real_estate.property_right r on r.tenant_id=d.tenant_id and r.development_id=d.id join business_real_estate.property_unit p on p.tenant_id=r.tenant_id and p.id=r.unit_id where d.tenant_id=$1 and d.legal_entity_id=$2 and d.id=$3 and r.id=$4 for share of d,p,r",
            connection, transaction))
        {
            property.Parameters.AddWithValue(tenant.Value);
            property.Parameters.AddWithValue(legalEntityId);
            property.Parameters.AddWithValue(request.DevelopmentId);
            property.Parameters.AddWithValue(request.PropertyRightId);
            await using var reader = await property.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.property_right_not_found", 404);
            sellerPartyId = reader.GetGuid(0);
            if (reader.GetString(1) != "Released" || reader.GetString(2) != "Active") throw new RealEstateDevelopmentException("realestate.property_not_released", 409);
            if (reader.GetGuid(3) != development.Id) throw new RealEstateDevelopmentException("realestate.property_scope_invalid", 409);
        }

        if (sellerPartyId != expectedSellerPartyId)
            throw new RealEstateDevelopmentException("realestate.seller_party_unavailable", 409);

        if (request.OfferId is { } offerId)
        {
            await using var offer = new NpgsqlCommand(
                "select o.customer_party_id from business_real_estate.offer o join business_real_estate.offer_revision r on r.tenant_id=o.tenant_id and r.offer_id=o.id and r.revision=o.current_revision where o.tenant_id=$1 and o.legal_entity_id=$2 and o.development_id=$3 and o.property_right_id=$4 and o.id=$5 and ($6::uuid is null or r.id=$6) and r.currency_code=$7 and r.negotiated_price=$8 and o.state in ('Draft','Issued','Accepted')",
                connection, transaction);
            offer.Parameters.AddWithValue(tenant.Value);
            offer.Parameters.AddWithValue(legalEntityId);
            offer.Parameters.AddWithValue(request.DevelopmentId);
            offer.Parameters.AddWithValue(request.PropertyRightId);
            offer.Parameters.AddWithValue(offerId);
            offer.Parameters.AddWithValue((object?)request.OfferRevisionId ?? DBNull.Value);
            offer.Parameters.AddWithValue(currency);
            offer.Parameters.AddWithValue(request.TotalConsideration);
            var offerPartyValue = await offer.ExecuteScalarAsync(ct);
            if (offerPartyValue is null) throw new RealEstateDevelopmentException("realestate.offer_terms_mismatch", 409);
            if (offerPartyValue is Guid offerParty && !parties.Any(party => party.PartyId == offerParty && party.RoleCode is "Buyer" or "CoBuyer"))
                throw new RealEstateDevelopmentException("realestate.offer_buyer_mismatch", 409);
        }

        Guid? reservationClaimId = null;
        Guid? depositPaymentId = null;
        decimal? depositAmount = null;
        string? depositCurrencyCode = null;
        string? depositState = null;
        if (request.ReservationId is { } reservationId)
        {
            await using var reservation = new NpgsqlCommand(
                "select r.claim_id,c.customer_party_id,r.deposit_payment_id,r.deposit_amount,r.deposit_currency_code,r.deposit_state from business_real_estate.reservation r join business_real_estate.property_claim c on c.tenant_id=r.tenant_id and c.legal_entity_id=r.legal_entity_id and c.id=r.claim_id join business_real_estate.claim_atom ca on ca.tenant_id=r.tenant_id and ca.legal_entity_id=r.legal_entity_id and ca.claim_id=r.claim_id join business_real_estate.property_right_atom pa on pa.tenant_id=ca.tenant_id and pa.legal_entity_id=ca.legal_entity_id and pa.development_id=r.development_id and pa.atom_id=ca.atom_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.development_id=$3 and r.id=$4 and r.state='Reserved' and pa.property_right_id=$5",
                connection, transaction);
            reservation.Parameters.AddWithValue(tenant.Value);
            reservation.Parameters.AddWithValue(legalEntityId);
            reservation.Parameters.AddWithValue(request.DevelopmentId);
            reservation.Parameters.AddWithValue(reservationId);
            reservation.Parameters.AddWithValue(request.PropertyRightId);
            await using var reservationReader = await reservation.ExecuteReaderAsync(ct);
            if (!await reservationReader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.reservation_unavailable", 409);
            reservationClaimId = reservationReader.GetGuid(0);
            var reservationParty = reservationReader.IsDBNull(1) ? (Guid?)null : reservationReader.GetGuid(1);
            depositPaymentId = reservationReader.IsDBNull(2) ? null : reservationReader.GetGuid(2);
            depositAmount = reservationReader.IsDBNull(3) ? null : reservationReader.GetDecimal(3);
            depositCurrencyCode = reservationReader.IsDBNull(4) ? null : reservationReader.GetString(4);
            depositState = reservationReader.IsDBNull(5) ? null : reservationReader.GetString(5);
            if (reservationParty is { } partyId && !parties.Any(party => party.PartyId == partyId && party.RoleCode is "Buyer" or "CoBuyer"))
                throw new RealEstateDevelopmentException("realestate.reservation_buyer_mismatch", 409);
        }

        var unitAtomIds = new List<Guid>();
        await using (var atoms = new NpgsqlCommand(
            "select a.id from business_real_estate.property_right_atom m join business_real_estate.right_conflict_atom a on a.tenant_id=m.tenant_id and a.id=m.atom_id where m.tenant_id=$1 and m.legal_entity_id=$2 and m.development_id=$3 and m.property_right_id=$4 order by a.id",
            connection, transaction))
        {
            atoms.Parameters.AddWithValue(tenant.Value);
            atoms.Parameters.AddWithValue(legalEntityId);
            atoms.Parameters.AddWithValue(request.DevelopmentId);
            atoms.Parameters.AddWithValue(request.PropertyRightId);
            await using var reader = await atoms.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) unitAtomIds.Add(reader.GetGuid(0));
        }
        if (unitAtomIds.Count == 0) throw new RealEstateDevelopmentException("realestate.property_right_unavailable", 409);

        await using (var lockAtoms = new NpgsqlCommand("select id from business_real_estate.right_conflict_atom where tenant_id=$1 and id=any($2::uuid[]) order by id for update", connection, transaction))
        {
            lockAtoms.Parameters.AddWithValue(tenant.Value);
            lockAtoms.Parameters.AddWithValue(unitAtomIds.ToArray());
            await using var reader = await lockAtoms.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) { }
        }

        bool occupied;
        await using (var check = new NpgsqlCommand("select exists(select 1 from business_real_estate.active_right_slot where tenant_id=$1 and atom_id=any($2::uuid[]) and ($3::uuid is null or claim_id<>$3))", connection, transaction))
        {
            check.Parameters.AddWithValue(tenant.Value);
            check.Parameters.AddWithValue(unitAtomIds.ToArray());
            check.Parameters.AddWithValue((object?)reservationClaimId ?? DBNull.Value);
            occupied = (bool)(await check.ExecuteScalarAsync(ct) ?? true);
        }

        var contractId = Guid.CreateVersion7();
        var contractState = occupied ? "Disputed" : "Recorded";
        var legalState = occupied || development.AuthorityState != "Verified" ? "Blocked" : "PendingReview";
        await using (var insert = new NpgsqlCommand(
            "insert into business_real_estate.sale_contract(tenant_id,id,legal_entity_id,development_id,contract_number,legal_seller_party_id,property_right_id,reservation_id,offer_id,state,legal_effect_state,finance_effect_state,current_revision,signed_on,evidence_reference,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,'NotRequested',1,$12,$13,$14)",
            connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(contractId);
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(request.DevelopmentId);
            insert.Parameters.AddWithValue(number);
            insert.Parameters.AddWithValue(sellerPartyId);
            insert.Parameters.AddWithValue(request.PropertyRightId);
            insert.Parameters.AddWithValue((object?)request.ReservationId ?? DBNull.Value);
            insert.Parameters.AddWithValue((object?)request.OfferId ?? DBNull.Value);
            insert.Parameters.AddWithValue(contractState);
            insert.Parameters.AddWithValue(legalState);
            insert.Parameters.AddWithValue(request.SignedOn);
            insert.Parameters.AddWithValue(evidence);
            insert.Parameters.AddWithValue(actorId);
            try { await insert.ExecuteNonQueryAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            { throw new RealEstateDevelopmentException("realestate.contract_number_or_reservation_conflict", 409); }
        }

        var commercialSnapshot = JsonSerializer.Serialize(new
        {
            request.PropertyRightId, request.ReservationId, request.OfferId, request.OfferRevisionId,
            request.CurrencyCode, request.TotalConsideration, evidenceReference = evidence,
            commercialTermsReference = request.CommercialTermsReference, state = contractState, legalEffectState = legalState,
            depositPaymentId, depositAmount, depositCurrencyCode, depositState
        });
        var scheduleSnapshot = JsonSerializer.Serialize(schedule);
        await using (var revision = new NpgsqlCommand(
            "insert into business_real_estate.sale_contract_revision(tenant_id,id,legal_entity_id,contract_id,revision,currency_code,total_consideration,commercial_snapshot,schedule_snapshot,source_offer_revision_id,reason,created_by) values($1,$2,$3,$4,1,$5,$6,$7::jsonb,$8::jsonb,$9,$10,$11)",
            connection, transaction))
        {
            revision.Parameters.AddWithValue(tenant.Value);
            revision.Parameters.AddWithValue(Guid.CreateVersion7());
            revision.Parameters.AddWithValue(legalEntityId);
            revision.Parameters.AddWithValue(contractId);
            revision.Parameters.AddWithValue(currency);
            revision.Parameters.AddWithValue(request.TotalConsideration);
            revision.Parameters.AddWithValue(commercialSnapshot);
            revision.Parameters.AddWithValue(scheduleSnapshot);
            revision.Parameters.AddWithValue((object?)request.OfferRevisionId ?? DBNull.Value);
            revision.Parameters.AddWithValue("Original signed contract recording");
            revision.Parameters.AddWithValue(actorId);
            await revision.ExecuteNonQueryAsync(ct);
        }

        foreach (var party in parties)
        {
            await using var insert = new NpgsqlCommand(
                "insert into business_real_estate.contract_party_role(tenant_id,id,legal_entity_id,contract_id,party_id,role_code,ownership_share,liability_basis,authority_reference,party_name_snapshot,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)",
                connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(Guid.CreateVersion7());
            insert.Parameters.AddWithValue(legalEntityId);
            insert.Parameters.AddWithValue(contractId);
            insert.Parameters.AddWithValue(party.PartyId);
            insert.Parameters.AddWithValue(party.RoleCode);
            insert.Parameters.AddWithValue((object?)party.OwnershipShare ?? DBNull.Value);
            insert.Parameters.AddWithValue(party.LiabilityBasis);
            insert.Parameters.AddWithValue((object?)party.AuthorityReference ?? DBNull.Value);
            insert.Parameters.AddWithValue(visibleNames[party.PartyId]);
            insert.Parameters.AddWithValue(actorId);
            await insert.ExecuteNonQueryAsync(ct);
        }

        if (request.ReservationId is { } convertedReservationId && reservationClaimId is { } convertedClaimId)
        {
            await using (var convertRes = new NpgsqlCommand(
                "update business_real_estate.reservation set state='Converted',expected_version=expected_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and state='Reserved'",
                connection, transaction))
            {
                convertRes.Parameters.AddWithValue(tenant.Value);
                convertRes.Parameters.AddWithValue(legalEntityId);
                convertRes.Parameters.AddWithValue(convertedReservationId);
                await convertRes.ExecuteNonQueryAsync(ct);
            }
            await using (var convertClaim = new NpgsqlCommand(
                "update business_real_estate.property_claim set claim_state='Converted',version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and claim_state='Active'",
                connection, transaction))
            {
                convertClaim.Parameters.AddWithValue(tenant.Value);
                convertClaim.Parameters.AddWithValue(legalEntityId);
                convertClaim.Parameters.AddWithValue(convertedClaimId);
                await convertClaim.ExecuteNonQueryAsync(ct);
            }
            await using var eventInsert = new NpgsqlCommand(
                "insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,source_reference,actor_id) values($1,$2,$3,$4,'Converted','Reservation converted to a recorded sale contract',$5,$6)",
                connection, transaction);
            eventInsert.Parameters.AddWithValue(tenant.Value);
            eventInsert.Parameters.AddWithValue(Guid.CreateVersion7());
            eventInsert.Parameters.AddWithValue(legalEntityId);
            eventInsert.Parameters.AddWithValue(convertedClaimId);
            eventInsert.Parameters.AddWithValue(contractId.ToString("D"));
            eventInsert.Parameters.AddWithValue(actorId);
            await eventInsert.ExecuteNonQueryAsync(ct);
        }

        if (!occupied && request.ReservationId is null)
        {
            var claimId = Guid.CreateVersion7();
            await using (var claim = new NpgsqlCommand(
                "insert into business_real_estate.property_claim(tenant_id,id,legal_entity_id,development_id,claim_kind,claim_state,customer_party_id,disputed,source_reference,created_by) values($1,$2,$3,$4,'DisputedBlock','Disputed',$5,true,$6,$7)",
                connection, transaction))
            {
                claim.Parameters.AddWithValue(tenant.Value);
                claim.Parameters.AddWithValue(claimId);
                claim.Parameters.AddWithValue(legalEntityId);
                claim.Parameters.AddWithValue(request.DevelopmentId);
                claim.Parameters.AddWithValue(parties.First(party => party.RoleCode == "Buyer").PartyId);
                claim.Parameters.AddWithValue(contractId.ToString("D"));
                claim.Parameters.AddWithValue(actorId);
                await claim.ExecuteNonQueryAsync(ct);
            }
            await using (var addClaimAtoms = new NpgsqlCommand(
                "insert into business_real_estate.claim_atom(tenant_id,legal_entity_id,development_id,claim_id,atom_id) select $1,$2,$3,$4,unnest($5::uuid[])",
                connection, transaction))
            {
                addClaimAtoms.Parameters.AddWithValue(tenant.Value);
                addClaimAtoms.Parameters.AddWithValue(legalEntityId);
                addClaimAtoms.Parameters.AddWithValue(request.DevelopmentId);
                addClaimAtoms.Parameters.AddWithValue(claimId);
                addClaimAtoms.Parameters.AddWithValue(unitAtomIds.ToArray());
                await addClaimAtoms.ExecuteNonQueryAsync(ct);
            }
            await using (var addSlots = new NpgsqlCommand(
                "insert into business_real_estate.active_right_slot(tenant_id,legal_entity_id,development_id,atom_id,claim_id) select $1,$2,$3,unnest($5::uuid[]),$4",
                connection, transaction))
            {
                addSlots.Parameters.AddWithValue(tenant.Value);
                addSlots.Parameters.AddWithValue(legalEntityId);
                addSlots.Parameters.AddWithValue(request.DevelopmentId);
                addSlots.Parameters.AddWithValue(claimId);
                addSlots.Parameters.AddWithValue(unitAtomIds.ToArray());
                await addSlots.ExecuteNonQueryAsync(ct);
            }
            await using (var eventInsert = new NpgsqlCommand(
                "insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,source_reference,actor_id) values($1,$2,$3,$4,'Disputed','Signed contract recorded pending specialist legal-effect review',$5,$6)",
                connection, transaction))
            {
                eventInsert.Parameters.AddWithValue(tenant.Value);
                eventInsert.Parameters.AddWithValue(Guid.CreateVersion7());
                eventInsert.Parameters.AddWithValue(legalEntityId);
                eventInsert.Parameters.AddWithValue(claimId);
                eventInsert.Parameters.AddWithValue(contractId.ToString("D"));
                eventInsert.Parameters.AddWithValue(actorId);
                await eventInsert.ExecuteNonQueryAsync(ct);
            }
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "sale-contract.record", key, hash, contractId, actorId, correlationId, contractState, ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "sale_contract_recorded", "sale_contract", contractId,
            new { number, state = contractState, legalEffectState = legalState, financeEffect = "NotRequested", request.ReservationId, request.OfferId, request.TotalConsideration, currency }, ct);
        var result = await ReadSaleContractAsync(connection, transaction, tenant, legalEntityId, contractId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<SaleContractDto> GetSaleContractAsync(TenantId tenant, Guid legalEntityId, Guid contractId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await ReadSaleContractAsync(connection, transaction, tenant, legalEntityId, contractId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<InquiryPage> ListInquiriesAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, Guid? customerPartyId,
        string? state, Guid? crmLeadId, Guid? crmOpportunityId, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select id,development_id,customer_party_id,channel_code,state,source_reference,created_at,crm_lead_id,crm_opportunity_id
            from business_real_estate.inquiry
            where tenant_id=$1 and legal_entity_id=$2
              and ($3::uuid is null or development_id=$3)
              and ($4::uuid is null or customer_party_id=$4)
              and ($5::text is null or state=$5)
              and ($6::uuid is null or crm_lead_id=$6)
              and ($7::uuid is null or crm_opportunity_id=$7)
            order by created_at desc, id desc
            offset $8 limit $9
            """;
        var items = new List<InquiryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)crmLeadId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)crmOpportunityId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1),
                    reader.IsDBNull(2) ? null : reader.GetGuid(2),
                    reader.GetString(3), reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetFieldValue<DateTimeOffset>(6),
                    reader.IsDBNull(7) ? null : reader.GetGuid(7),
                    reader.IsDBNull(8) ? null : reader.GetGuid(8)));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<InquiryDto> GetInquiryAsync(TenantId tenant, Guid legalEntityId, Guid inquiryId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, inquiryId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<InquiryDto> QualifyInquiryAsync(
        TenantId tenant, Guid legalEntityId, Guid inquiryId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, Guid? customerPartyId, string? notes, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.qualify", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, inquiryId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.inquiry set state='Qualified', customer_party_id=coalesce($4, customer_party_id), notes=coalesce($5, notes) where tenant_id=$1 and legal_entity_id=$2 and id=$3 and state in ('Open','Qualified') returning id",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(inquiryId);
            update.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            update.Parameters.AddWithValue((object?)notes ?? DBNull.Value);
            if (await update.ExecuteScalarAsync(ct) is null)
                throw new RealEstateDevelopmentException("realestate.inquiry_not_qualifiable", 409);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.qualify", key, hash, inquiryId, actorId, correlationId, "Qualified", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "inquiry_qualified", "inquiry", inquiryId, new { customerPartyId }, ct);
        var result = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, inquiryId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<InquiryDto> CloseInquiryAsync(
        TenantId tenant, Guid legalEntityId, Guid inquiryId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, string reason, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.close", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, inquiryId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        await using (var update = new NpgsqlCommand(
            "update business_real_estate.inquiry set state='Closed' where tenant_id=$1 and legal_entity_id=$2 and id=$3 and state in ('Open','Qualified','Disputed') returning id",
            connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(legalEntityId);
            update.Parameters.AddWithValue(inquiryId);
            if (await update.ExecuteScalarAsync(ct) is null)
                throw new RealEstateDevelopmentException("realestate.inquiry_not_closable", 409);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "inquiry.close", key, hash, inquiryId, actorId, correlationId, "Closed", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "inquiry_closed", "inquiry", inquiryId, new { reason }, ct);
        var result = await ReadInquiryAsync(connection, transaction, tenant, legalEntityId, inquiryId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ReservationPage> ListReservationsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state,
        Guid? customerPartyId, string? depositState, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select r.id, r.claim_id, r.development_id, r.reservation_number, r.state, r.deposit_state,
                   r.deposit_payment_id, r.deposit_amount, r.deposit_currency_code, c.customer_party_id,
                   r.inquiry_id, r.offer_id, r.expected_version, r.created_at
            from business_real_estate.reservation r
            join business_real_estate.property_claim c on c.tenant_id=r.tenant_id and c.legal_entity_id=r.legal_entity_id and c.id=r.claim_id
            where r.tenant_id=$1 and r.legal_entity_id=$2
              and ($3::uuid is null or r.development_id=$3)
              and ($4::text is null or r.state=$4)
              and ($5::uuid is null or c.customer_party_id=$5)
              and ($6::text is null or r.deposit_state=$6)
            order by r.created_at desc, r.id desc
            offset $7 limit $8
            """;
        var items = new List<ReservationSummaryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)customerPartyId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)depositState ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetGuid(6),
                    reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetGuid(9),
                    reader.IsDBNull(10) ? null : reader.GetGuid(10),
                    reader.IsDBNull(11) ? null : reader.GetGuid(11),
                    reader.GetInt64(12), reader.GetFieldValue<DateTimeOffset>(13)));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<ReservationDetailDto> GetReservationAsync(TenantId tenant, Guid legalEntityId, Guid reservationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await ReadReservationDetailAsync(connection, transaction, tenant, legalEntityId, reservationId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PropertyClaimResult> GetClaimAsync(TenantId tenant, Guid legalEntityId, Guid claimId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        var result = await ReadClaimAsync(connection, transaction, tenant, legalEntityId, claimId, false, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ReservationDetailDto> CancelReservationAsync(
        TenantId tenant, Guid legalEntityId, Guid reservationId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, string reason, long expectedVersion, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.cancel", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadReservationDetailAsync(connection, transaction, tenant, legalEntityId, reservationId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        Guid claimId; string resState; long resVersion; Guid? depositPaymentId; bool claimDisputed;
        await using (var lockRes = new NpgsqlCommand(
            "select r.claim_id, r.state, r.expected_version, r.deposit_payment_id, c.disputed from business_real_estate.reservation r join business_real_estate.property_claim c on c.tenant_id=r.tenant_id and c.legal_entity_id=r.legal_entity_id and c.id=r.claim_id where r.tenant_id=$1 and r.legal_entity_id=$2 and r.id=$3 for update of r,c",
            connection, transaction))
        {
            lockRes.Parameters.AddWithValue(tenant.Value);
            lockRes.Parameters.AddWithValue(legalEntityId);
            lockRes.Parameters.AddWithValue(reservationId);
            await using var reader = await lockRes.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.reservation_not_found", 404);
            claimId = reader.GetGuid(0);
            resState = reader.GetString(1);
            resVersion = reader.GetInt64(2);
            depositPaymentId = reader.IsDBNull(3) ? null : reader.GetGuid(3);
            claimDisputed = reader.GetBoolean(4);
        }

        if (resVersion != expectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (resState != "Reserved") throw new RealEstateDevelopmentException("realestate.reservation_not_active", 409);
        if (claimDisputed) throw new RealEstateDevelopmentException("realestate.claim_release_requires_resolution", 409);
        if (depositPaymentId is not null) throw new RealEstateDevelopmentException("realestate.paid_reservation_not_releasable", 409);

        await using (var deleteSlots = new NpgsqlCommand("delete from business_real_estate.active_right_slot where tenant_id=$1 and legal_entity_id=$2 and claim_id=$3", connection, transaction))
        {
            deleteSlots.Parameters.AddWithValue(tenant.Value);
            deleteSlots.Parameters.AddWithValue(legalEntityId);
            deleteSlots.Parameters.AddWithValue(claimId);
            await deleteSlots.ExecuteNonQueryAsync(ct);
        }

        await using (var updateClaim = new NpgsqlCommand("update business_real_estate.property_claim set claim_state='Released', version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            updateClaim.Parameters.AddWithValue(tenant.Value);
            updateClaim.Parameters.AddWithValue(legalEntityId);
            updateClaim.Parameters.AddWithValue(claimId);
            await updateClaim.ExecuteNonQueryAsync(ct);
        }

        await using (var updateRes = new NpgsqlCommand("update business_real_estate.reservation set state='Released', expected_version=expected_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3 and expected_version=$4", connection, transaction))
        {
            updateRes.Parameters.AddWithValue(tenant.Value);
            updateRes.Parameters.AddWithValue(legalEntityId);
            updateRes.Parameters.AddWithValue(reservationId);
            updateRes.Parameters.AddWithValue(expectedVersion);
            if (await updateRes.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await using (var eventInsert = new NpgsqlCommand("insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,actor_id) values($1,$2,$3,$4,'Released',$5,$6)", connection, transaction))
        {
            eventInsert.Parameters.AddWithValue(tenant.Value);
            eventInsert.Parameters.AddWithValue(Guid.CreateVersion7());
            eventInsert.Parameters.AddWithValue(legalEntityId);
            eventInsert.Parameters.AddWithValue(claimId);
            eventInsert.Parameters.AddWithValue(reason);
            eventInsert.Parameters.AddWithValue(actorId);
            await eventInsert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.cancel", key, hash, reservationId, actorId, correlationId, "Released", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "reservation_cancelled", "reservation", reservationId, new { claimId, reason }, ct);
        var result = await ReadReservationDetailAsync(connection, transaction, tenant, legalEntityId, reservationId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ReservationDetailDto> DisputeReservationAsync(
        TenantId tenant, Guid legalEntityId, Guid reservationId, Guid actorId, Guid membershipId, Guid correlationId,
        string key, string hash, string reason, long expectedVersion, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.dispute", key, hash, ct);
        if (replay is not null)
        {
            var prior = await ReadReservationDetailAsync(connection, transaction, tenant, legalEntityId, reservationId, ct);
            await transaction.CommitAsync(ct);
            return prior;
        }

        Guid claimId; string resState; long resVersion;
        await using (var lockRes = new NpgsqlCommand(
            "select claim_id, state, expected_version from business_real_estate.reservation where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update",
            connection, transaction))
        {
            lockRes.Parameters.AddWithValue(tenant.Value);
            lockRes.Parameters.AddWithValue(legalEntityId);
            lockRes.Parameters.AddWithValue(reservationId);
            await using var reader = await lockRes.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.reservation_not_found", 404);
            claimId = reader.GetGuid(0);
            resState = reader.GetString(1);
            resVersion = reader.GetInt64(2);
        }

        if (resVersion != expectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (resState is not ("Reserved" or "Disputed")) throw new RealEstateDevelopmentException("realestate.reservation_not_active", 409);

        await using (var updateRes = new NpgsqlCommand("update business_real_estate.reservation set state='Disputed', expected_version=expected_version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            updateRes.Parameters.AddWithValue(tenant.Value);
            updateRes.Parameters.AddWithValue(legalEntityId);
            updateRes.Parameters.AddWithValue(reservationId);
            await updateRes.ExecuteNonQueryAsync(ct);
        }

        await using (var updateClaim = new NpgsqlCommand("update business_real_estate.property_claim set claim_state='Disputed', disputed=true, version=version+1 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            updateClaim.Parameters.AddWithValue(tenant.Value);
            updateClaim.Parameters.AddWithValue(legalEntityId);
            updateClaim.Parameters.AddWithValue(claimId);
            await updateClaim.ExecuteNonQueryAsync(ct);
        }

        await using (var eventInsert = new NpgsqlCommand("insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,actor_id) values($1,$2,$3,$4,'Disputed',$5,$6)", connection, transaction))
        {
            eventInsert.Parameters.AddWithValue(tenant.Value);
            eventInsert.Parameters.AddWithValue(Guid.CreateVersion7());
            eventInsert.Parameters.AddWithValue(legalEntityId);
            eventInsert.Parameters.AddWithValue(claimId);
            eventInsert.Parameters.AddWithValue(reason);
            eventInsert.Parameters.AddWithValue(actorId);
            await eventInsert.ExecuteNonQueryAsync(ct);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "reservation.dispute", key, hash, reservationId, actorId, correlationId, "Disputed", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "reservation_disputed", "reservation", reservationId, new { claimId, reason }, ct);
        var result = await ReadReservationDetailAsync(connection, transaction, tenant, legalEntityId, reservationId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ExpireHoldsResult> ExpireElapsedHoldsAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid correlationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);

        await using var expireCmd = new NpgsqlCommand("""
            with expired as (
              update business_real_estate.property_claim c set claim_state='Expired', version=version+1
              where c.tenant_id=$1 and c.legal_entity_id=$2 and c.claim_kind='TemporaryHold' and c.claim_state='Active'
                and c.disputed=false and c.deposit_payment_id is null and c.expires_at<=clock_timestamp()
              returning c.id, c.legal_entity_id
            ), released as (
              delete from business_real_estate.active_right_slot s using expired e
              where s.tenant_id=$1 and s.claim_id=e.id
              returning e.legal_entity_id, e.id
            )
            insert into business_real_estate.property_claim_event(tenant_id,id,legal_entity_id,claim_id,event_type,event_reason,actor_id)
            select $1, gen_random_uuid(), e.legal_entity_id, e.id, 'Expired', 'Temporary hold elapsed under authoritative database time', $3
            from expired e
            returning claim_id
            """, connection, transaction);
        expireCmd.Parameters.AddWithValue(tenant.Value);
        expireCmd.Parameters.AddWithValue(legalEntityId);
        expireCmd.Parameters.AddWithValue(actorId);
        var count = 0;
        await using (var reader = await expireCmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct)) count++;
        }

        if (count > 0)
            await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "holds_expired", "property_claim", legalEntityId, new { count }, ct);

        await transaction.CommitAsync(ct);
        return new(count);
    }

    public async Task<SaleContractPage> ListSaleContractsAsync(TenantId tenant, Guid legalEntityId, Guid? developmentId, string? state,
        string? legalEffectState, string? financeEffectState, Guid? propertyRightId, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 100000);
        var s = Math.Clamp(pageSize, 1, 200);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        const string sql = """
            select c.id, c.contract_number, c.development_id, c.property_right_id, c.reservation_id, c.offer_id,
                   c.state, c.legal_effect_state, c.finance_effect_state, c.signed_on, c.effective_on,
                   r.currency_code, r.total_consideration, c.current_revision
            from business_real_estate.sale_contract c
            join business_real_estate.sale_contract_revision r on r.tenant_id=c.tenant_id and r.contract_id=c.id and r.revision=c.current_revision
            where c.tenant_id=$1 and c.legal_entity_id=$2
              and ($3::uuid is null or c.development_id=$3)
              and ($4::text is null or c.state=$4)
              and ($5::text is null or c.legal_effect_state=$5)
              and ($6::text is null or c.finance_effect_state=$6)
              and ($7::uuid is null or c.property_right_id=$7)
            order by c.signed_on desc, c.id desc
            offset $8 limit $9
            """;
        var items = new List<SaleContractSummaryDto>(s + 1);
        await using (var cmd = new NpgsqlCommand(sql, connection, transaction))
        {
            cmd.Parameters.AddWithValue(tenant.Value);
            cmd.Parameters.AddWithValue(legalEntityId);
            cmd.Parameters.AddWithValue((object?)developmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)state ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)legalEffectState ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)financeEffectState ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)propertyRightId ?? DBNull.Value);
            cmd.Parameters.AddWithValue((p - 1) * s);
            cmd.Parameters.AddWithValue(s + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), reader.GetGuid(3),
                    reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetGuid(5),
                    reader.GetString(6), reader.GetString(7), reader.GetString(8),
                    DateOnly.FromDateTime(reader.GetDateTime(9)),
                    reader.IsDBNull(10) ? null : DateOnly.FromDateTime(reader.GetDateTime(10)),
                    reader.GetString(11), reader.GetDecimal(12), reader.GetInt32(13)));
            }
        }
        var hasMore = items.Count > s;
        if (hasMore) items.RemoveAt(items.Count - 1);
        await transaction.CommitAsync(ct);
        return new(items, p, s, hasMore);
    }

    public async Task<ContractInstallmentsDto> GetContractInstallmentsAsync(TenantId tenant, Guid legalEntityId, Guid contractId, CancellationToken ct)
    {
        var contract = await GetSaleContractAsync(tenant, legalEntityId, contractId, ct);
        return new(contract.Id, contract.ContractNumber, contract.Revision, contract.CurrencyCode, contract.TotalConsideration,
            contract.DepositPaymentId, contract.DepositAmount, contract.DepositCurrencyCode, contract.Schedule);
    }

    private static async Task<ReservationDetailDto> ReadReservationDetailAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, Guid reservationId, CancellationToken ct)
    {
        const string sql = """
            select r.id, r.claim_id, r.development_id, r.reservation_number, r.state, r.deposit_state,
                   r.deposit_payment_id, r.deposit_amount, r.deposit_currency_code, c.customer_party_id,
                   r.inquiry_id, r.offer_id, r.expected_version, c.version, r.created_at,
                   array(select distinct pr.property_right_id
                         from business_real_estate.claim_atom ca
                         join business_real_estate.property_right_atom pr on pr.tenant_id=ca.tenant_id and pr.atom_id=ca.atom_id
                         where ca.tenant_id=r.tenant_id and ca.claim_id=r.claim_id
                         order by pr.property_right_id) as right_ids
            from business_real_estate.reservation r
            join business_real_estate.property_claim c on c.tenant_id=r.tenant_id and c.legal_entity_id=r.legal_entity_id and c.id=r.claim_id
            where r.tenant_id=$1 and r.legal_entity_id=$2 and r.id=$3
            """;
        await using var cmd = new NpgsqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue(tenant.Value);
        cmd.Parameters.AddWithValue(legalEntityId);
        cmd.Parameters.AddWithValue(reservationId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.reservation_not_found", 404);
        return new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
            reader.GetString(4), reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetGuid(6),
            reader.IsDBNull(7) ? null : reader.GetDecimal(7),
            reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetGuid(9),
            reader.IsDBNull(10) ? null : reader.GetGuid(10),
            reader.IsDBNull(11) ? null : reader.GetGuid(11),
            reader.GetInt64(12), reader.GetInt64(13),
            reader.GetFieldValue<Guid[]>(15),
            reader.GetFieldValue<DateTimeOffset>(14));
    }

    private static async Task<OfferPreviewResult> CalculateOfferAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        TenantId tenant,
        Guid legalEntityId,
        OfferPreviewRequest request,
        FinancialCalculationContextSnapshotContract context,
        CancellationToken ct)
    {
        const string priceSql = """
            with recursive loc_ancestors as (
                select p.location_id as id, 0 as depth
                from business_real_estate.property_right pr
                join business_real_estate.property_unit p on p.tenant_id=pr.tenant_id and p.id=pr.unit_id
                where pr.tenant_id=$1 and pr.legal_entity_id=$2 and pr.id=$3 and p.location_id is not null
                union all
                select pl.parent_location_id, la.depth + 1
                from business_real_estate.property_location pl
                join loc_ancestors la on pl.id=la.id
                where pl.tenant_id=$1 and pl.legal_entity_id=$2 and pl.parent_location_id is not null
            )
            select r.id,p.id,p.unit_code,p.version,pl.currency_code,pv.revision,r.fixed_price,r.area_rate,r.area_basis,r.included_premium,
                   r.priority, coalesce(la.depth, 0) as loc_depth
            from business_real_estate.property_right pr
            join business_real_estate.property_unit p on p.tenant_id=pr.tenant_id and p.id=pr.unit_id
            join business_real_estate.price_rule r on r.tenant_id=pr.tenant_id
            join business_real_estate.price_list_version pv on pv.tenant_id=r.tenant_id and pv.id=r.price_list_version_id
            join business_real_estate.price_list pl on pl.tenant_id=pv.tenant_id and pl.id=pv.price_list_id
            left join loc_ancestors la on r.scope_kind='Location' and r.scope_reference=la.id
            where pr.tenant_id=$1 and pr.legal_entity_id=$2 and pr.id=$3 and pv.id=$4 and pv.version_state='Published'
              and pv.effective_from <= $5 and (pv.effective_to is null or pv.effective_to >= $5)
              and p.release_state='Released' and p.operational_state='Active'
              and ((r.scope_kind='Development' and r.scope_reference is null)
                or (r.scope_kind='UnitType' and r.unit_type=p.unit_type)
                or (r.scope_kind='Location' and la.id is not null)
                or (r.scope_kind='Unit' and r.scope_reference=p.id))
            order by r.priority desc, loc_depth asc, r.id
            """;
        var candidates = new List<(Guid RuleId, Guid UnitId, string UnitCode, long PropertyVersion, string Currency, int PriceRevision,
            decimal? Fixed, decimal? AreaRate, string? AreaBasis, decimal Premium, short Priority, int LocDepth)>();
        await using (var command = new NpgsqlCommand(priceSql, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(request.PropertyRightId);
            command.Parameters.AddWithValue(request.PriceListVersionId);
            command.Parameters.AddWithValue(request.PriceDate);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                candidates.Add((
                    reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetInt64(3),
                    reader.GetString(4), reader.GetInt32(5),
                    reader.IsDBNull(6) ? null : reader.GetDecimal(6),
                    reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.GetDecimal(9), reader.GetInt16(10), reader.GetInt32(11)));
            }
        }

        if (candidates.Count == 0) throw new RealEstateDevelopmentException("realestate.price_rule_unavailable", 409);
        var selectedPriority = candidates[0].Priority;
        var selectedDepth = candidates[0].LocDepth;
        var selected = candidates.Where(candidate => candidate.Priority == selectedPriority && candidate.LocDepth == selectedDepth).ToArray();
        if (selected.Length != 1) throw new RealEstateDevelopmentException("realestate.price_rule_ambiguous", 409);
        var rule = selected[0];
        if (!StringComparer.Ordinal.Equals(rule.Currency, context.TransactionCurrencyCode))
            throw new RealEstateDevelopmentException("realestate.currency_context_mismatch", 409);

        await using (var occupied = new NpgsqlCommand("select 1 from business_real_estate.active_right_slot s join business_real_estate.property_right_atom m on m.tenant_id=s.tenant_id and m.atom_id=s.atom_id where s.tenant_id=$1 and m.property_right_id=$2 limit 1", connection, transaction))
        {
            occupied.Parameters.AddWithValue(tenant.Value);
            occupied.Parameters.AddWithValue(request.PropertyRightId);
            if (await occupied.ExecuteScalarAsync(ct) is not null) throw new RealEstateDevelopmentException("realestate.property_unavailable", 409);
        }

        var area = rule.AreaBasis switch
        {
            "Measured" => await ReadAreaAsync(connection, transaction, tenant, rule.UnitId, true, ct),
            "Planned" => await ReadAreaAsync(connection, transaction, tenant, rule.UnitId, false, ct),
            _ => 0m
        };
        if (rule.AreaRate is not null && area <= 0) throw new RealEstateDevelopmentException("realestate.pricing_area_unavailable", 409);

        var basePrice = RealEstateCommercialRules.RoundMoney(context, (rule.Fixed ?? 0m) + (rule.AreaRate is { } rate ? rate * area : 0m) + rule.Premium);
        var discount = RealEstateCommercialRules.RoundMoney(context, request.DiscountAmount);
        if (discount > basePrice) throw new RealEstateDevelopmentException("realestate.discount_exceeds_price", 400);
        var total = RealEstateCommercialRules.RoundMoney(context, basePrice - discount);

        var planCurrency = await ReadPlanCurrencyAsync(connection, transaction, tenant, legalEntityId, request.PaymentPlanVersionId, ct);
        if (planCurrency != rule.Currency) throw new RealEstateDevelopmentException("realestate.payment_plan_currency_mismatch", 409);

        var lines = new List<PaymentPlanLineInput>();
        await using (var command = new NpgsqlCommand(
            "select l.sequence,l.allocation_kind,l.amount,l.percentage,l.due_date_basis,l.due_date,l.days_after_basis,l.component_code from business_real_estate.payment_plan_version v join business_real_estate.payment_plan_template t on t.tenant_id=v.tenant_id and t.id=v.plan_template_id join business_real_estate.payment_plan_line l on l.tenant_id=v.tenant_id and l.plan_version_id=v.id where v.tenant_id=$1 and v.legal_entity_id=$2 and v.id=$3 and v.version_state='Published' and t.state='Published' order by l.sequence",
            connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(legalEntityId);
            command.Parameters.AddWithValue(request.PaymentPlanVersionId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                lines.Add(new(
                    reader.GetInt32(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                    reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : DateOnly.FromDateTime(reader.GetDateTime(5)),
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.GetString(7)));
            }
        }

        var schedule = RealEstateCommercialRules.CalculateOfferSchedule(context, rule.Currency, total, request.PriceDate, lines);
        var fingerprint = RealEstateCommercialRules.Hash(new
        {
            request.PropertyRightId, request.PriceListVersionId, request.PaymentPlanVersionId, request.CustomerPartyId,
            request.PriceDate, request.ValidUntil, discount, request.DiscountReason, rule.RuleId, rule.PropertyVersion,
            rule.PriceRevision, context.RoundingPolicy.Id, context.RoundingPolicy.Version, total, schedule
        });
        var planRevision = await ReadPlanRevisionAsync(connection, transaction, tenant, legalEntityId, request.PaymentPlanVersionId, ct);
        return new(request.PropertyRightId, rule.UnitId, rule.UnitCode, request.PriceListVersionId, request.PaymentPlanVersionId,
            basePrice, discount, total, rule.Currency, request.PriceDate, request.ValidUntil, schedule, fingerprint,
            rule.PropertyVersion, rule.PriceRevision, planRevision);
    }

    private static async Task<OfferDto> ReadOfferAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, Guid offerId, CancellationToken ct)
    {
        const string sql = """
            select o.current_revision,o.state,o.created_at,r.commercial_snapshot::text,r.schedule_snapshot::text
            from business_real_estate.offer o
            join business_real_estate.offer_revision r on r.tenant_id=o.tenant_id and r.legal_entity_id=o.legal_entity_id
              and r.offer_id=o.id and r.revision=o.current_revision
            where o.tenant_id=$1 and o.legal_entity_id=$2 and o.id=$3
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(offerId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.offer_not_found", 404);
        var revision = reader.GetInt32(0);
        var state = reader.GetString(1);
        var createdAt = reader.GetFieldValue<DateTimeOffset>(2);
        var snapshot = JsonSerializer.Deserialize<PersistedOfferTerms>(reader.GetString(3), SnapshotJsonOptions);
        var schedule = JsonSerializer.Deserialize<OfferScheduleLine[]>(reader.GetString(4), SnapshotJsonOptions);
        if (snapshot is null || schedule is null)
            throw new RealEstateDevelopmentException("realestate.offer_snapshot_unavailable", 409);
        var terms = new OfferPreviewResult(snapshot.PropertyRightId, snapshot.PropertyUnitId, snapshot.UnitCode,
            snapshot.PriceListVersionId, snapshot.PaymentPlanVersionId, snapshot.BasePrice, snapshot.DiscountAmount,
            snapshot.NegotiatedPrice, snapshot.CurrencyCode, snapshot.PriceDate, snapshot.ValidUntil, schedule,
            snapshot.SnapshotFingerprint, snapshot.PropertyVersion, snapshot.PriceListRevision, snapshot.PaymentPlanRevision);
        return new(offerId, revision, state, terms, createdAt);
    }

    private sealed record PersistedOfferTerms(Guid PropertyRightId, Guid PropertyUnitId, string UnitCode,
        Guid PriceListVersionId, Guid PaymentPlanVersionId, decimal BasePrice, decimal DiscountAmount,
        decimal NegotiatedPrice, string CurrencyCode, DateOnly PriceDate, DateOnly ValidUntil,
        string SnapshotFingerprint, long PropertyVersion, int PriceListRevision, int PaymentPlanRevision);

    private static async Task<SaleContractDto> ReadSaleContractAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        Guid contractId;
        string number;
        Guid developmentId;
        Guid propertyRightId;
        Guid? reservationId;
        Guid? offerId;
        string state;
        string legalState;
        string financeState;
        DateOnly signedOn;
        DateOnly? effectiveOn;
        string currency;
        decimal total;
        int revision;
        string scheduleJson;
        Dictionary<int,DateOnly>? events;
        Guid? depositPaymentId = null;
        decimal? depositAmount = null;
        string? depositCurrencyCode = null;
        await using (var command = new NpgsqlCommand("""
            select c.id,c.contract_number,c.development_id,c.property_right_id,c.reservation_id,c.offer_id,c.state,c.legal_effect_state,
                   c.finance_effect_state,c.signed_on,c.effective_on,r.currency_code,r.total_consideration,c.current_revision,r.schedule_snapshot::text,
                   res.deposit_payment_id, res.deposit_amount, res.deposit_currency_code,
                   (select jsonb_object_agg(e.sequence_no,e.occurrence_date)::text from business_real_estate.schedule_event e
                    where e.tenant_id=c.tenant_id and e.legal_entity_id=c.legal_entity_id and e.contract_id=c.id and e.revision<=c.current_revision)
            from business_real_estate.sale_contract c
            join business_real_estate.sale_contract_revision r on r.tenant_id=c.tenant_id and r.contract_id=c.id and r.revision=c.current_revision
            left join business_real_estate.reservation res on res.tenant_id=c.tenant_id and res.legal_entity_id=c.legal_entity_id and res.id=c.reservation_id
            where c.tenant_id=$1 and c.legal_entity_id=$2 and c.id=$3
            """, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(id);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.sale_contract_not_found", 404);
            contractId = reader.GetGuid(0);
            number = reader.GetString(1);
            developmentId = reader.GetGuid(2);
            propertyRightId = reader.GetGuid(3);
            reservationId = reader.IsDBNull(4) ? null : reader.GetGuid(4);
            offerId = reader.IsDBNull(5) ? null : reader.GetGuid(5);
            state = reader.GetString(6);
            legalState = reader.GetString(7);
            financeState = reader.GetString(8);
            signedOn = DateOnly.FromDateTime(reader.GetDateTime(9));
            effectiveOn = reader.IsDBNull(10) ? null : DateOnly.FromDateTime(reader.GetDateTime(10));
            currency = reader.GetString(11);
            total = reader.GetDecimal(12);
            revision = reader.GetInt32(13);
            scheduleJson = reader.GetString(14);
            depositPaymentId = reader.IsDBNull(15) ? null : reader.GetGuid(15);
            depositAmount = reader.IsDBNull(16) ? null : reader.GetDecimal(16);
            depositCurrencyCode = reader.IsDBNull(17) ? null : reader.GetString(17);
            events = reader.IsDBNull(18) ? null : JsonSerializer.Deserialize<Dictionary<int,DateOnly>>(reader.GetString(18));
        }

        var parties = new List<SaleContractPartyDto>();
        await using (var command = new NpgsqlCommand("select party_id,role_code,ownership_share,liability_basis,party_name_snapshot from business_real_estate.contract_party_role where tenant_id=$1 and legal_entity_id=$2 and contract_id=$3 order by role_code,party_id", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(contractId);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                parties.Add(new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetDecimal(2), reader.GetString(3), reader.GetString(4)));
        }

        var schedule = JsonSerializer.Deserialize<List<ContractScheduleInput>>(scheduleJson, SnapshotJsonOptions)
            ?? throw new RealEstateDevelopmentException("realestate.contract_snapshot_unavailable", 409);
        return new(contractId, number, developmentId, propertyRightId, reservationId, offerId, state, legalState, financeState,
            signedOn, effectiveOn, currency, total, parties,
            schedule.Select(line => line.DueDateBasis == "EventTriggered" && events != null && events.TryGetValue(line.Sequence,out var date)
                ? line with { DueDate = date } : RealEstateCommercialRules.ResolveSignedMaturity(line, signedOn)).ToArray(),
            revision, depositPaymentId, depositAmount, depositCurrencyCode, "NotDelivered");
    }

    private static async Task<int> ReadPropertyRightAtomCountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid legalEntityId, Guid propertyRightId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select count(*) from business_real_estate.property_right_atom where tenant_id=$1 and legal_entity_id=$2 and property_right_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(propertyRightId);
        var count = Convert.ToInt32(await command.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        if (count < 1) throw new RealEstateDevelopmentException("realestate.operation_result_unavailable", 409);
        return count;
    }

    private static async Task<decimal> ReadAreaAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid unitId, bool measured, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand($"select {(measured ? "measured_area" : "planned_area")} from business_real_estate.property_unit where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(unitId);
        var value = await command.ExecuteScalarAsync(ct);
        if (value is null or DBNull) throw new RealEstateDevelopmentException("realestate.pricing_area_unavailable", 409);
        return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    private static async Task<string> ReadPlanCurrencyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entity, Guid versionId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select t.currency_code from business_real_estate.payment_plan_version v join business_real_estate.payment_plan_template t on t.tenant_id=v.tenant_id and t.id=v.plan_template_id where v.tenant_id=$1 and v.legal_entity_id=$2 and v.id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(versionId);
        var value = await command.ExecuteScalarAsync(ct);
        if (value is null) throw new RealEstateDevelopmentException("realestate.payment_plan_version_not_found", 404);
        return (string)value;
    }

    private static async Task<int> ReadPlanRevisionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entity, Guid versionId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select revision from business_real_estate.payment_plan_version where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(versionId);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null ? throw new RealEstateDevelopmentException("realestate.payment_plan_version_not_found", 404) : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static async Task SetScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entity, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true),set_config('app.legal_entity_id',$2,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D"));
        command.Parameters.AddWithValue(entity.ToString("D"));
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task LockEntityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entity, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction);
        command.Parameters.AddWithValue($"{tenant.Value:D}:{entity:D}");
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Guid?> FindOperationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant,
        Guid entity, string operationType, string key, string hash, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select payload_hash,result_reference from business_real_estate.command_operation where tenant_id=$1 and legal_entity_id=$2 and operation_type=$3 and idempotency_key=$4", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(operationType);
        command.Parameters.AddWithValue(key);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        if (reader.GetString(0) != hash) throw new RealEstateDevelopmentException("realestate.idempotency_conflict", 409);
        if (reader.IsDBNull(1)) throw new RealEstateDevelopmentException("realestate.operation_result_unavailable", 409);
        return reader.GetGuid(1);
    }

    private static async Task RecordOperationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant,
        Guid entity, string operationType, string key, string hash, Guid result, Guid actor, Guid correlation, string state, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("insert into business_real_estate.command_operation(tenant_id,id,legal_entity_id,operation_type,idempotency_key,payload_hash,result_reference,result_state,actor_id,correlation_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(Guid.CreateVersion7());
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(operationType);
        command.Parameters.AddWithValue(key);
        command.Parameters.AddWithValue(hash);
        command.Parameters.AddWithValue(result);
        command.Parameters.AddWithValue(state);
        command.Parameters.AddWithValue(actor);
        command.Parameters.AddWithValue(correlation);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<RealEstateDevelopmentDto> GetDevelopmentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "select d.id,d.legal_entity_id,s.project_id,d.legal_seller_party_id,d.development_code,d.display_name,d.jurisdiction_code,d.authority_state,d.state,d.version from business_real_estate.development d join business_real_estate.development_project_scope s on s.tenant_id=d.tenant_id and s.development_id=d.id where d.tenant_id=$1 and d.legal_entity_id=$2 and d.id=$3 order by s.project_id limit 1",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.development_not_found", 404);
        return ReadDevelopment(reader);
    }

    private static RealEstateDevelopmentDto ReadDevelopment(NpgsqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3),
        reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
        reader.GetString(8), reader.GetInt64(9));

    public async Task<PropertyDetailDto> GetPropertyDetailAsync(TenantId tenant, Guid legalEntityId, Guid unitId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);

        var unit = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        var locationPath = new List<PropertyLocationDto>();
        if (unit.LocationId is { } locationId)
        {
            await using var locCmd = new NpgsqlCommand("""
                with recursive tree as (
                    select id,development_id,parent_location_id,location_kind,location_code,display_name,sort_order,version, 0 as depth
                    from business_real_estate.property_location
                    where tenant_id=$1 and legal_entity_id=$2 and id=$3
                    union all
                    select p.id,p.development_id,p.parent_location_id,p.location_kind,p.location_code,p.display_name,p.sort_order,p.version, t.depth + 1
                    from business_real_estate.property_location p
                    join tree t on p.id=t.parent_location_id
                    where p.tenant_id=$1 and p.legal_entity_id=$2
                )
                select id,development_id,parent_location_id,location_kind,location_code,display_name,sort_order,version
                from tree order by depth desc
                """, connection, transaction);
            locCmd.Parameters.AddWithValue(tenant.Value);
            locCmd.Parameters.AddWithValue(legalEntityId);
            locCmd.Parameters.AddWithValue(locationId);
            await using var reader = await locCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) locationPath.Add(ReadPropertyLocation(reader));
        }

        var revisions = await ReadPropertyRevisionsAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        var rights = await ReadPropertyRightsAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return new(unit, locationPath, revisions, rights);
    }

    public async Task<IReadOnlyList<PropertyUnitRevisionDto>> ListPropertyRevisionsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, Guid unitId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        _ = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        var revisions = await ReadPropertyRevisionsAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return revisions;
    }

    public async Task<IReadOnlyList<PropertyRightDetailDto>> ListPropertyRightsAsync(TenantId tenant, Guid legalEntityId, Guid developmentId, Guid unitId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        _ = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        var rights = await ReadPropertyRightsAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return rights;
    }

    public async Task<PropertyUnitDto> RevisePropertySpecificationAsync(
        TenantId tenant,
        Guid legalEntityId,
        Guid developmentId,
        Guid unitId,
        Guid actorId,
        Guid membershipId,
        Guid correlationId,
        string key,
        string hash,
        RevisePropertySpecificationRequest request,
        string specRef,
        string reason,
        CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetScopeAsync(connection, transaction, tenant, legalEntityId, ct);
        await LockEntityAsync(connection, transaction, tenant, legalEntityId, ct);
        var replay = await FindOperationAsync(connection, transaction, tenant, legalEntityId, "property.revise", key, hash, ct);
        if (replay is not null)
        {
            var found = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, replay.Value, ct);
            await transaction.CommitAsync(ct);
            return found;
        }

        long currentVersion;
        string operationalState;
        await using (var lockUnit = new NpgsqlCommand(
            "select version, operational_state from business_real_estate.property_unit where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4 for update",
            connection, transaction))
        {
            lockUnit.Parameters.AddWithValue(tenant.Value);
            lockUnit.Parameters.AddWithValue(legalEntityId);
            lockUnit.Parameters.AddWithValue(developmentId);
            lockUnit.Parameters.AddWithValue(unitId);
            await using var reader = await lockUnit.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.property_not_found", 404);
            currentVersion = reader.GetInt64(0);
            operationalState = reader.GetString(1);
        }

        if (currentVersion != request.ExpectedVersion) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        if (operationalState != "Active") throw new RealEstateDevelopmentException("realestate.property_not_editable", 409);

        int nextRevision;
        await using (var revCmd = new NpgsqlCommand(
            "select coalesce(max(revision), 0) + 1 from business_real_estate.property_unit_revision where tenant_id=$1 and unit_id=$2",
            connection, transaction))
        {
            revCmd.Parameters.AddWithValue(tenant.Value);
            revCmd.Parameters.AddWithValue(unitId);
            nextRevision = Convert.ToInt32(await revCmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }

        await using (var insertRev = new NpgsqlCommand(
            "insert into business_real_estate.property_unit_revision(tenant_id,id,legal_entity_id,development_id,unit_id,revision,specification_reference,attributes,planned_area,measured_area,measurement_basis,expected_delivery_date,reason,created_by) values($1,$2,$3,$4,$5,$6,$7,'{}'::jsonb,$8,$9,$10,$11,$12,$13)",
            connection, transaction))
        {
            insertRev.Parameters.AddWithValue(tenant.Value);
            insertRev.Parameters.AddWithValue(Guid.CreateVersion7());
            insertRev.Parameters.AddWithValue(legalEntityId);
            insertRev.Parameters.AddWithValue(developmentId);
            insertRev.Parameters.AddWithValue(unitId);
            insertRev.Parameters.AddWithValue(nextRevision);
            insertRev.Parameters.AddWithValue(specRef);
            insertRev.Parameters.AddWithValue((object?)request.PlannedArea ?? DBNull.Value);
            insertRev.Parameters.AddWithValue((object?)request.MeasuredArea ?? DBNull.Value);
            insertRev.Parameters.AddWithValue((object?)request.MeasurementBasis ?? DBNull.Value);
            insertRev.Parameters.AddWithValue((object?)request.ExpectedDeliveryDate ?? DBNull.Value);
            insertRev.Parameters.AddWithValue(reason);
            insertRev.Parameters.AddWithValue(actorId);
            await insertRev.ExecuteNonQueryAsync(ct);
        }

        await using (var updateUnit = new NpgsqlCommand(
            "update business_real_estate.property_unit set planned_area=coalesce($5,planned_area), measured_area=coalesce($6,measured_area), area_unit_code=coalesce($7,area_unit_code), measurement_basis=coalesce($8,measurement_basis), expected_delivery_date=coalesce($9,expected_delivery_date), version=version+1, updated_by=$10, updated_at=now() where tenant_id=$1 and legal_entity_id=$2 and development_id=$3 and id=$4 and version=$11",
            connection, transaction))
        {
            updateUnit.Parameters.AddWithValue(tenant.Value);
            updateUnit.Parameters.AddWithValue(legalEntityId);
            updateUnit.Parameters.AddWithValue(developmentId);
            updateUnit.Parameters.AddWithValue(unitId);
            updateUnit.Parameters.AddWithValue((object?)request.PlannedArea ?? DBNull.Value);
            updateUnit.Parameters.AddWithValue((object?)request.MeasuredArea ?? DBNull.Value);
            updateUnit.Parameters.AddWithValue((object?)request.AreaUnitCode ?? DBNull.Value);
            updateUnit.Parameters.AddWithValue((object?)request.MeasurementBasis ?? DBNull.Value);
            updateUnit.Parameters.AddWithValue((object?)request.ExpectedDeliveryDate ?? DBNull.Value);
            updateUnit.Parameters.AddWithValue(actorId);
            updateUnit.Parameters.AddWithValue(request.ExpectedVersion);
            if (await updateUnit.ExecuteNonQueryAsync(ct) != 1) throw new RealEstateDevelopmentException("realestate.stale_version", 409);
        }

        await RecordOperationAsync(connection, transaction, tenant, legalEntityId, "property.revise", key, hash, unitId, actorId, correlationId, $"Rev{nextRevision}", ct);
        await WriteAuditAsync(connection, transaction, tenant, legalEntityId, actorId, membershipId, correlationId, "property_specification_revised", "property_unit", unitId,
            new { developmentId, revision = nextRevision, specRef, reason }, ct);
        var result = await GetPropertyUnitAsync(connection, transaction, tenant, legalEntityId, unitId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private static async Task<IReadOnlyList<PropertyUnitRevisionDto>> ReadPropertyRevisionsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, Guid unitId, CancellationToken ct)
    {
        var items = new List<PropertyUnitRevisionDto>();
        await using var command = new NpgsqlCommand(
            "select id,revision,specification_reference,planned_area,measured_area,measurement_basis,expected_delivery_date,reason,created_at from business_real_estate.property_unit_revision where tenant_id=$1 and legal_entity_id=$2 and unit_id=$3 order by revision desc",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(unitId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new(
                reader.GetGuid(0), reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : DateOnly.FromDateTime(reader.GetDateTime(6)),
                reader.GetString(7), reader.GetFieldValue<DateTimeOffset>(8)));
        }
        return items;
    }

    private static async Task<IReadOnlyList<PropertyRightDetailDto>> ReadPropertyRightsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid legalEntityId, Guid unitId, CancellationToken ct)
    {
        var sql = $"""
            select r.id, r.unit_id, r.right_code, r.right_kind, r.is_exclusive, r.is_independence_verified, r.active,
                   ({AvailabilityStatusExpression}) as availability_status,
                   array(select m.atom_id from business_real_estate.property_right_atom m where m.tenant_id=r.tenant_id and m.property_right_id=r.id order by m.atom_id) as atom_ids
            from business_real_estate.property_right r
            join business_real_estate.property_unit p on p.tenant_id=r.tenant_id and p.id=r.unit_id
            where r.tenant_id=$1 and r.legal_entity_id=$2 and r.unit_id=$3
            order by r.right_code, r.id
            """;
        var items = new List<PropertyRightDetailDto>();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(legalEntityId);
        command.Parameters.AddWithValue(unitId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
                reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6),
                reader.GetString(7), reader.GetFieldValue<Guid[]>(8)));
        }
        return items;
    }

    private static async Task<PropertyUnitDto> GetPropertyUnitAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        var sql = $"""
            select p.id,p.development_id,p.unit_code,p.unit_type,p.purpose,p.planned_area,p.measured_area,p.area_unit_code,p.measurement_basis,
                   p.expected_delivery_date,p.release_state,p.operational_state,p.version,r.id,
                   ({AvailabilityStatusExpression}) as availability_status,
                   r.right_kind, r.right_code, p.location_id
            from business_real_estate.property_unit p
            join business_real_estate.property_right r on r.tenant_id=p.tenant_id and r.unit_id=p.id and r.right_kind in ('Unit','Building','Plot')
            where p.tenant_id=$1 and p.legal_entity_id=$2 and p.id=$3 order by r.id limit 1
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.property_not_found", 404);
        return ReadPropertyUnit(reader);
    }

    private static async Task<PropertyLocationDto> ReadPropertyLocationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select id,development_id,parent_location_id,location_kind,location_code,display_name,sort_order,version from business_real_estate.property_location where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.location_not_found", 404);
        return ReadPropertyLocation(reader);
    }

    private static PropertyLocationDto ReadPropertyLocation(NpgsqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetGuid(1),
        reader.IsDBNull(2) ? null : reader.GetGuid(2),
        reader.GetString(3), reader.GetString(4), reader.GetString(5),
        reader.GetInt32(6), reader.GetInt64(7));

    private static PropertyUnitDto ReadPropertyUnit(NpgsqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetDecimal(5),
        reader.IsDBNull(6) ? null : reader.GetDecimal(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        reader.IsDBNull(8) ? null : reader.GetString(8),
        reader.IsDBNull(9) ? null : DateOnly.FromDateTime(reader.GetDateTime(9)),
        reader.GetString(10), reader.GetString(11), reader.GetInt64(12), reader.GetGuid(13),
        reader.GetString(14), reader.GetString(15), reader.GetString(16),
        reader.IsDBNull(17) ? null : reader.GetGuid(17));

    private static async Task<PropertyClaimResult> ReadClaimAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, bool replayed, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "select c.id,c.claim_kind,c.claim_state,c.expires_at,c.version,(select count(*) from business_real_estate.claim_atom a where a.tenant_id=c.tenant_id and a.claim_id=c.id) from business_real_estate.property_claim c where c.tenant_id=$1 and c.legal_entity_id=$2 and c.id=$3",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.claim_not_found", 404);
        return new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            reader.GetInt32(5), reader.GetInt64(4), replayed);
    }

    private static async Task<InquiryDto> ReadInquiryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        TenantId tenant, Guid entity, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "select id,development_id,customer_party_id,channel_code,state,source_reference,created_at,crm_lead_id,crm_opportunity_id from business_real_estate.inquiry where tenant_id=$1 and legal_entity_id=$2 and id=$3",
            connection, transaction);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(entity);
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new RealEstateDevelopmentException("realestate.inquiry_not_found", 404);
        return new(reader.GetGuid(0), reader.GetGuid(1),
            reader.IsDBNull(2) ? null : reader.GetGuid(2),
            reader.GetString(3), reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.GetFieldValue<DateTimeOffset>(6),
            reader.IsDBNull(7) ? null : reader.GetGuid(7),
            reader.IsDBNull(8) ? null : reader.GetGuid(8));
    }

    private async Task WriteAuditAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, Guid entity,
        Guid actor, Guid membership, Guid correlation, string action, string resourceType, Guid resourceId, object details, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new AuditEntry(Guid.CreateVersion7(), tenant, entity, null, "Human", actor, membership, ModuleId,
            action, resourceType, resourceId, null, JsonSerializer.Serialize(details), null, "api", correlation,
            Activity.Current?.Id, now, null);
        if (auditWriter is NpgsqlAuditWriter) await NpgsqlAuditWriter.WriteAsync(connection, transaction, entry, ct);
        else await auditWriter.WriteAsync(entry, ct);
    }
}
