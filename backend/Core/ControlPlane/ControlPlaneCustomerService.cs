using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneCustomerSummary(Guid Id, string ContactName, string? CompanyName, string? Email, string? Phone, string AcquisitionSource, string Stage, string Status, Guid? AssignedOperatorId, DateTimeOffset UpdatedAt, long Version, string? AssignedOperatorName = null);
public sealed record ControlPlaneCustomerPage(IReadOnlyList<ControlPlaneCustomerSummary> Items, int TotalCount, int Page, int PageSize);
public sealed record ControlPlaneCustomerActivity(Guid Id, Guid ActorIdentityId, string Type, string? Note, DateTimeOffset? FollowUpAt, string? FromValue, string? ToValue, DateTimeOffset CreatedAt);
public sealed record ControlPlaneCustomerProvisioningSummary(Guid OperationId, Guid TenantId, Guid LegalEntityId, Guid BranchId, string Status, string? FailureCode, long Version, DateTimeOffset UpdatedAt);
public sealed record ControlPlaneCustomerProfile(ControlPlaneCustomerSummary Customer, IReadOnlyList<ControlPlaneCustomerActivity> Activities, int InquiryCount, IReadOnlyList<ControlPlaneTrial> Trials, IReadOnlyList<ControlPlaneSubscription> Subscriptions, ControlPlaneCustomerProvisioningSummary? Provisioning = null);
public sealed record CreateControlPlaneCustomerRequest(string ContactName, string? CompanyName, string? Email, string? Phone, string AcquisitionSource, string? Note);
public sealed record UpdateControlPlaneTenantContactRequest(long ExpectedVersion, string ContactName, string? Email, string? Phone);
public sealed record ControlPlaneCustomerOffboardingRequest(long ExpectedVersion, Guid TenantId, string Reason);
public sealed record ControlPlaneSupportAccessRequest(string Reason, DateTimeOffset ExpiresAt);

public interface IControlPlaneCustomerService
{
    Task<ControlPlaneCustomerPage> ListAsync(string? search, string? stage, string? status, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerProfile?> LoadAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> CreateAsync(Guid actorId, CreateControlPlaneCustomerRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> ChangeStageAsync(Guid actorId, Guid customerId, long expectedVersion, string stage, string? note, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> AssignAsync(Guid actorId, Guid customerId, long expectedVersion, Guid? assignedOperatorId, string? note, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> AddActivityAsync(Guid actorId, Guid customerId, long expectedVersion, string activityType, string? note, DateTimeOffset? followUpAt, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> ConvertAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> ReactivateAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> TerminateAsync(Guid actorId, Guid customerId, ControlPlaneCustomerOffboardingRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> LoadTenantContactAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<ControlPlaneCustomerSummary> UpdateTenantContactAsync(Guid actorId, Guid tenantId, UpdateControlPlaneTenantContactRequest request, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneCustomerService(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneCustomerService
{
    private static readonly string[] Stages = ["New", "FollowingUp", "Interested", "Negotiating", "Agreed", "FollowUpLater", "ClosedLost"];
    private static readonly string[] ActivityTypes = ["Note", "Call", "DemoScheduled", "FollowUpScheduled"];

    public async Task<ControlPlaneCustomerPage> ListAsync(string? search, string? stage, string? status, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 100_000 || pageSize is < 1 or > 100) throw new ControlPlaneInquiryException("platform.pagination_invalid");
        if (stage is not null && !Stages.Contains(stage, StringComparer.Ordinal)) throw new ControlPlaneInquiryException("control_plane.stage_invalid");
        if (status is not null && status is not ("Prospect" or "Customer" or "FormerCustomer")) throw new ControlPlaneInquiryException("control_plane.status_invalid");
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term?.Length > 160) throw new ControlPlaneInquiryException("control_plane.search_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        if (actorId != Guid.Empty)
        {
            await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',tenant_id::text,true) from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction);
            scope.Parameters.AddWithValue(actorId);
            if (await scope.ExecuteScalarAsync(cancellationToken) is null) throw new ControlPlaneInquiryException("control_plane.operator_authority_required");
        }
        const string filters = "($1::text is null or contact_name ilike '%'||$1||'%' or coalesce(company_name,'') ilike '%'||$1||'%' or coalesce(email,'') ilike '%'||$1||'%' or coalesce(phone,'') ilike '%'||$1||'%') and ($2::text is null or stage=$2) and ($3::text is null or status=$3) and ($4::uuid is null or assigned_operator_id=$4)";
        await using var count = new NpgsqlCommand($"select count(*) from platform.control_plane_customer where {filters}", connection, transaction);
        count.Parameters.AddWithValue((object?)term ?? DBNull.Value); count.Parameters.AddWithValue((object?)stage ?? DBNull.Value); count.Parameters.AddWithValue((object?)status ?? DBNull.Value); count.Parameters.AddWithValue((object?)assignedOperatorId ?? DBNull.Value);
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        await using var command = new NpgsqlCommand($"select id,contact_name,company_name,email,phone,acquisition_source,stage,status,assigned_operator_id,updated_at,version,(select i.name from platform.identity i where i.id=assigned_operator_id) from platform.control_plane_customer where {filters} order by updated_at desc,id desc limit $5 offset $6", connection, transaction);
        command.Parameters.AddWithValue((object?)term ?? DBNull.Value); command.Parameters.AddWithValue((object?)stage ?? DBNull.Value); command.Parameters.AddWithValue((object?)status ?? DBNull.Value); command.Parameters.AddWithValue((object?)assignedOperatorId ?? DBNull.Value); command.Parameters.AddWithValue(pageSize); command.Parameters.AddWithValue((page - 1) * pageSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneCustomerSummary>(); while (await reader.ReadAsync(cancellationToken)) items.Add(ReadCustomer(reader));
        await reader.DisposeAsync(); await transaction.CommitAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    public async Task<ControlPlaneCustomerProfile?> LoadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        await using var command = new NpgsqlCommand("select id,contact_name,company_name,email,phone,acquisition_source,stage,status,assigned_operator_id,updated_at,version from platform.control_plane_customer where id=$1", connection, transaction);
        command.Parameters.AddWithValue(id); await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var customer = ReadCustomer(reader); await reader.DisposeAsync();
        var activities = new List<ControlPlaneCustomerActivity>();
        await using (var history = new NpgsqlCommand("select id,actor_identity_id,activity_type,note,follow_up_at,from_value,to_value,created_at from platform.control_plane_customer_activity where customer_id=$1 order by created_at desc,id desc limit 100", connection, transaction))
        {
            history.Parameters.AddWithValue(id); await using var historyReader = await history.ExecuteReaderAsync(cancellationToken);
            while (await historyReader.ReadAsync(cancellationToken)) activities.Add(new(historyReader.GetGuid(0), historyReader.GetGuid(1), historyReader.GetString(2), historyReader.IsDBNull(3) ? null : historyReader.GetString(3), historyReader.IsDBNull(4) ? null : historyReader.GetFieldValue<DateTimeOffset>(4), historyReader.IsDBNull(5) ? null : historyReader.GetString(5), historyReader.IsDBNull(6) ? null : historyReader.GetString(6), historyReader.GetFieldValue<DateTimeOffset>(7)));
        }
        int inquiries; await using (var inquiryCount = new NpgsqlCommand("select count(*) from platform.control_plane_inquiry where customer_id=$1", connection, transaction))
        { inquiryCount.Parameters.AddWithValue(id); inquiries = Convert.ToInt32(await inquiryCount.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture); }
        var trials = new List<ControlPlaneTrial>();
        await using (var trialQuery = new NpgsqlCommand("select t.id,t.customer_id,t.tenant_id,t.plan_id,t.plan_version,t.starts_at,t.expires_at,t.status,t.version,v.name,v.name_ar from platform.control_plane_trial t left join platform.control_plane_plan_version v on v.plan_id=t.plan_id and v.version=t.plan_version where t.customer_id=$1 order by t.created_at desc,t.id desc limit 100", connection, transaction))
        { trialQuery.Parameters.AddWithValue(id); await using var trialReader = await trialQuery.ExecuteReaderAsync(cancellationToken); while (await trialReader.ReadAsync(cancellationToken)) trials.Add(new(trialReader.GetGuid(0),trialReader.GetGuid(1),trialReader.GetGuid(2),trialReader.GetGuid(3),trialReader.GetInt32(4),trialReader.GetFieldValue<DateTimeOffset>(5),trialReader.GetFieldValue<DateTimeOffset>(6),trialReader.GetString(7),trialReader.GetInt64(8),null,trialReader.IsDBNull(9)?null:trialReader.GetString(9),trialReader.IsDBNull(10)?null:trialReader.GetString(10))); }
        var subscriptions = new List<ControlPlaneSubscription>();
        await using (var subscriptionQuery = new NpgsqlCommand("select s.id,s.customer_id,s.tenant_id,s.plan_id,s.plan_version,s.starts_at,s.valid_until,s.agreed_amount,s.currency_code,s.status,s.version,v.name,v.name_ar,r.starts_at,r.valid_until from platform.control_plane_subscription s left join platform.control_plane_plan_version v on v.plan_id=s.plan_id and v.version=s.plan_version left join lateral (select starts_at,valid_until from platform.control_plane_subscription_renewal where subscription_id=s.id and status='Scheduled' order by starts_at desc limit 1) r on true where s.customer_id=$1 order by s.created_at desc,s.id desc limit 100", connection, transaction))
        { subscriptionQuery.Parameters.AddWithValue(id); await using var subscriptionReader = await subscriptionQuery.ExecuteReaderAsync(cancellationToken); while (await subscriptionReader.ReadAsync(cancellationToken)) subscriptions.Add(new(subscriptionReader.GetGuid(0),subscriptionReader.GetGuid(1),subscriptionReader.GetGuid(2),subscriptionReader.GetGuid(3),subscriptionReader.GetInt32(4),subscriptionReader.GetFieldValue<DateTimeOffset>(5),subscriptionReader.GetFieldValue<DateTimeOffset>(6),subscriptionReader.GetDecimal(7),subscriptionReader.GetString(8).Trim(),subscriptionReader.GetString(9),subscriptionReader.GetInt64(10),subscriptionReader.IsDBNull(13)?null:subscriptionReader.GetFieldValue<DateTimeOffset>(13),subscriptionReader.IsDBNull(14)?null:subscriptionReader.GetFieldValue<DateTimeOffset>(14),null,subscriptionReader.IsDBNull(11)?null:subscriptionReader.GetString(11),subscriptionReader.IsDBNull(12)?null:subscriptionReader.GetString(12))); }
        ControlPlaneCustomerProvisioningSummary? provisioning = null;
        await using (var provQuery = new NpgsqlCommand("select id,tenant_id,legal_entity_id,branch_id,status,failure_code,version,updated_at from platform.control_plane_provisioning where customer_id=$1 order by created_at desc,id desc limit 1", connection, transaction))
        {
            provQuery.Parameters.AddWithValue(id);
            await using var provReader = await provQuery.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (await provReader.ReadAsync(cancellationToken))
                provisioning = new(provReader.GetGuid(0), provReader.GetGuid(1), provReader.GetGuid(2), provReader.GetGuid(3), provReader.GetString(4), provReader.IsDBNull(5) ? null : provReader.GetString(5), provReader.GetInt64(6), provReader.GetFieldValue<DateTimeOffset>(7));
        }
        await transaction.CommitAsync(cancellationToken);
        return new(customer, activities, inquiries, trials, subscriptions, provisioning);
    }

    public async Task<ControlPlaneCustomerSummary> LoadTenantContactAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var id = await FindCustomerIdForTenantAsync(tenantId, cancellationToken);
        return await LoadSummaryAsync(id, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    public async Task<ControlPlaneCustomerSummary> UpdateTenantContactAsync(Guid actorId, Guid tenantId, UpdateControlPlaneTenantContactRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || tenantId == Guid.Empty || request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.ContactName) || request.ContactName.Trim().Length > 200)
            throw new ControlPlaneInquiryException("control_plane.customer_request_invalid");
        var email = NormalizeEmail(request.Email); var phone = NormalizePhone(request.Phone);
        if (email is null && phone is null) throw new ControlPlaneInquiryException("control_plane.customer_contact_required");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        Guid customerId;
        await using (var find = new NpgsqlCommand("select coalesce((select customer_id from platform.control_plane_subscription where tenant_id=$1 order by created_at desc,id desc limit 1),(select customer_id from platform.control_plane_trial where tenant_id=$1 order by created_at desc,id desc limit 1))", connection, transaction))
        { find.Parameters.AddWithValue(tenantId); var value = await find.ExecuteScalarAsync(cancellationToken); if (value is not Guid found) throw new ControlPlaneInquiryException("control_plane.customer_not_found"); customerId = found; }
        var customer = await LockAsync(connection, transaction, customerId, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
        if (customer.Version != request.ExpectedVersion) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        var contactName = request.ContactName.Trim();
        if (customer.ContactName == contactName && customer.Email == email && customer.Phone == phone) { await transaction.CommitAsync(cancellationToken); return customer; }
        var now = clock.GetUtcNow();
        try
        {
            await using (var update = new NpgsqlCommand("update platform.control_plane_customer set contact_name=$3,email=$4,normalized_email=$4,phone=$5,normalized_phone=$5,updated_at=$6,version=version+1 where id=$1 and version=$2", connection, transaction))
            { update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(contactName); update.Parameters.AddWithValue((object?)email ?? DBNull.Value); update.Parameters.AddWithValue((object?)phone ?? DBNull.Value); update.Parameters.AddWithValue(now); if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true); }
            await InsertActivityAsync(connection, transaction, customerId, actorId, "Note", "Company contact details updated", null, System.Text.Json.JsonSerializer.Serialize(new { customer.ContactName, customer.Email, customer.Phone }), System.Text.Json.JsonSerializer.Serialize(new { ContactName = contactName, Email = email, Phone = phone }), now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation) { throw new ControlPlaneInquiryException("control_plane.customer_contact_conflict", true); }
        return await LoadSummaryAsync(customerId, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    public async Task<ControlPlaneCustomerSummary> CreateAsync(Guid actorId, CreateControlPlaneCustomerRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || string.IsNullOrWhiteSpace(request.ContactName) || request.ContactName.Trim().Length > 200 || request.CompanyName?.Trim().Length > 240 || request.Note?.Trim().Length > 1000 || string.IsNullOrWhiteSpace(request.AcquisitionSource) || request.AcquisitionSource.Trim().Length > 80)
            throw new ControlPlaneInquiryException("control_plane.customer_request_invalid");
        var email = NormalizeEmail(request.Email); var phone = NormalizePhone(request.Phone);
        if (email is null && phone is null) throw new ControlPlaneInquiryException("control_plane.customer_contact_required");
        var id = Guid.CreateVersion7(); var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var insert = new NpgsqlCommand("insert into platform.control_plane_customer(id,contact_name,company_name,email,normalized_email,phone,normalized_phone,acquisition_source,stage,status,assigned_operator_id,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,$8,'New','Prospect',null,$9,$9)", connection, transaction))
        {
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(request.ContactName.Trim()); insert.Parameters.AddWithValue((object?)request.CompanyName?.Trim() ?? DBNull.Value); insert.Parameters.AddWithValue((object?)email ?? DBNull.Value); insert.Parameters.AddWithValue((object?)email ?? DBNull.Value); insert.Parameters.AddWithValue((object?)phone ?? DBNull.Value); insert.Parameters.AddWithValue((object?)phone ?? DBNull.Value); insert.Parameters.AddWithValue(request.AcquisitionSource.Trim()); insert.Parameters.AddWithValue(now); await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        if (!string.IsNullOrWhiteSpace(request.Note)) await InsertActivityAsync(connection, transaction, id, actorId, "Note", request.Note.Trim(), null, null, null, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await LoadSummaryAsync(id, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    public Task<ControlPlaneCustomerSummary> ChangeStageAsync(Guid actorId, Guid customerId, long expectedVersion, string stage, string? note, CancellationToken cancellationToken = default)
    {
        if (!Stages.Contains(stage, StringComparer.Ordinal)) throw new ControlPlaneInquiryException("control_plane.stage_invalid");
        return ChangeAsync(actorId, customerId, expectedVersion, "stage", stage, "StageChanged", note, cancellationToken);
    }

    public Task<ControlPlaneCustomerSummary> AssignAsync(Guid actorId, Guid customerId, long expectedVersion, Guid? assignedOperatorId, string? note, CancellationToken cancellationToken = default)
    {
        return ChangeAsync(actorId, customerId, expectedVersion, "assignment", assignedOperatorId?.ToString("D"), "AssignmentChanged", note, cancellationToken);
    }

    public async Task<ControlPlaneCustomerSummary> AddActivityAsync(Guid actorId, Guid customerId, long expectedVersion, string activityType, string? note, DateTimeOffset? followUpAt, CancellationToken cancellationToken = default)
    {
        if (!ActivityTypes.Contains(activityType, StringComparer.Ordinal) || note?.Trim().Length > 2000 || (activityType == "FollowUpScheduled" && followUpAt is null)) throw new ControlPlaneInquiryException("control_plane.activity_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var customer = await LockAsync(connection, transaction, customerId, cancellationToken);
        if (customer is null) throw new ControlPlaneInquiryException("control_plane.customer_not_found");
        if (customer.Version != expectedVersion) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        await InsertActivityAsync(connection, transaction, customerId, actorId, activityType, note?.Trim(), followUpAt, null, null, clock.GetUtcNow(), cancellationToken);
        await using (var update = new NpgsqlCommand("update platform.control_plane_customer set updated_at=$3,version=version+1 where id=$1 and version=$2", connection, transaction))
        { update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(expectedVersion); update.Parameters.AddWithValue(clock.GetUtcNow()); if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true); }
        await transaction.CommitAsync(cancellationToken); return await LoadSummaryAsync(customerId, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    public Task<ControlPlaneCustomerSummary> ConvertAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default) => LifecycleAsync(actorId, customerId, expectedVersion, "Customer", "Agreed", "Converted", cancellationToken);
    public Task<ControlPlaneCustomerSummary> ReactivateAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default) => LifecycleAsync(actorId, customerId, expectedVersion, "Customer", "FollowingUp", "Reactivated", cancellationToken);

    public async Task<ControlPlaneCustomerSummary> TerminateAsync(Guid actorId, Guid customerId, ControlPlaneCustomerOffboardingRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.TenantId == Guid.Empty || request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new ControlPlaneInquiryException("control_plane.offboarding_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // Serialize against commercial issuance and restriction changes before locking the customer.
        await using (var issuance = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            issuance.Parameters.AddWithValue($"subscription-tenant:{request.TenantId:D}");
            await issuance.ExecuteNonQueryAsync(cancellationToken);
        }
        await NpgsqlControlPlaneAccessRestrictionService.LockTenantAsync(connection, transaction, request.TenantId, cancellationToken);
        var customer = await LockAsync(connection, transaction, customerId, cancellationToken)
            ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
        await using (var replay = new NpgsqlCommand("select reason from platform.control_plane_offboarding where customer_id=$1 and tenant_id=$2 and request_version=$3", connection, transaction))
        {
            replay.Parameters.AddWithValue(customerId); replay.Parameters.AddWithValue(request.TenantId); replay.Parameters.AddWithValue(request.ExpectedVersion);
            if (await replay.ExecuteScalarAsync(cancellationToken) is string priorReason)
            {
                if (!string.Equals(priorReason, request.Reason.Trim(), StringComparison.Ordinal)) throw new ControlPlaneInquiryException("control_plane.idempotency_conflict", true);
                await transaction.CommitAsync(cancellationToken);
                return customer;
            }
        }
        if (customer.Version != request.ExpectedVersion) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        await using (var linked = new NpgsqlCommand("select exists(select 1 from platform.control_plane_subscription where customer_id=$1 and tenant_id=$2 union all select 1 from platform.control_plane_trial where customer_id=$1 and tenant_id=$2)", connection, transaction))
        {
            linked.Parameters.AddWithValue(customerId); linked.Parameters.AddWithValue(request.TenantId);
            if (await linked.ExecuteScalarAsync(cancellationToken) is not true) throw new ControlPlaneInquiryException("control_plane.customer_tenant_mismatch");
        }
        await using (var pending = new NpgsqlCommand("select exists(select 1 from platform.control_plane_offboarding where tenant_id=$1 and status='Pending')", connection, transaction))
        {
            pending.Parameters.AddWithValue(request.TenantId);
            if (await pending.ExecuteScalarAsync(cancellationToken) is true) throw new ControlPlaneInquiryException("control_plane.offboarding_pending", true);
        }
        var now = clock.GetUtcNow();
        await NpgsqlControlPlaneAccessRestrictionService.SetWithinTransactionAsync(connection, transaction, actorId, request.TenantId, new(-1, true, request.Reason), now, cancellationToken);
        // Preserve all prior contractual amounts and historical records, but terminate
        // current/future access and cancel future renewal intent for this tenant.
        const string endTrials = """
            with ended as (
              update platform.control_plane_trial set status='Ended',version=version+1
              where customer_id=$1 and tenant_id=$2 and status in ('Active','Scheduled') returning id,expires_at
            ) insert into platform.control_plane_trial_audit(id,trial_id,actor_identity_id,action,from_expires_at,to_expires_at,reason)
              select gen_random_uuid(),id,$3,'Ended',expires_at,expires_at,$4 from ended
            """;
        const string endSubscriptions = """
            with ended as (
              update platform.control_plane_subscription set status='Ended',version=version+1
              where customer_id=$1 and tenant_id=$2 and status in ('Active','Scheduled','Suspended') returning id
            ) insert into platform.control_plane_subscription_audit(id,subscription_id,actor_identity_id,action,reason)
              select gen_random_uuid(),id,$3,'Ended',$4 from ended
            """;
        foreach (var sql in new[] { endTrials, endSubscriptions })
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(customerId); command.Parameters.AddWithValue(request.TenantId); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(request.Reason.Trim());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var cancel = new NpgsqlCommand("update platform.control_plane_subscription_renewal r set status='Cancelled' from platform.control_plane_subscription s where s.id=r.subscription_id and s.customer_id=$1 and s.tenant_id=$2 and r.status='Scheduled'", connection, transaction))
        {
            cancel.Parameters.AddWithValue(customerId); cancel.Parameters.AddWithValue(request.TenantId);
            await cancel.ExecuteNonQueryAsync(cancellationToken);
        }
        bool hasOtherTerms;
        await using (var others = new NpgsqlCommand("select exists(select 1 from platform.control_plane_subscription where customer_id=$1 and tenant_id<>$2 and status in ('Active','Scheduled','Suspended') union all select 1 from platform.control_plane_trial where customer_id=$1 and tenant_id<>$2 and status in ('Active','Scheduled'))", connection, transaction))
        {
            others.Parameters.AddWithValue(customerId); others.Parameters.AddWithValue(request.TenantId);
            hasOtherTerms = await others.ExecuteScalarAsync(cancellationToken) is true;
        }
        var status = hasOtherTerms ? customer.Status : "FormerCustomer";
        var stage = hasOtherTerms ? customer.Stage : "ClosedLost";
        await using (var update = new NpgsqlCommand("update platform.control_plane_customer set status=$3,stage=$4,updated_at=$5,version=version+1 where id=$1 and version=$2", connection, transaction))
        {
            update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(status); update.Parameters.AddWithValue(stage); update.Parameters.AddWithValue(now);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        }
        await InsertActivityAsync(connection, transaction, customerId, actorId, "Note", $"Commercial termination and safe offboarding: {request.Reason.Trim()}", null, customer.Status, status, now, cancellationToken);
        await using (var intent = new NpgsqlCommand("insert into platform.control_plane_offboarding(customer_id,tenant_id,request_version,requested_by,reason) values($1,$2,$3,$4,$5)", connection, transaction))
        {
            intent.Parameters.AddWithValue(customerId); intent.Parameters.AddWithValue(request.TenantId); intent.Parameters.AddWithValue(request.ExpectedVersion); intent.Parameters.AddWithValue(actorId); intent.Parameters.AddWithValue(request.Reason.Trim());
            await intent.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return customer with { Status = status, Stage = stage, UpdatedAt = now, Version = customer.Version + 1 };
    }

    private async Task<ControlPlaneCustomerSummary> ChangeAsync(Guid actorId, Guid customerId, long expectedVersion, string field, string? value, string activityType, string? note, CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty || expectedVersion < 1 || note?.Trim().Length > 2000) throw new ControlPlaneInquiryException("control_plane.customer_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var customer = await LockAsync(connection, transaction, customerId, cancellationToken); if (customer is null) throw new ControlPlaneInquiryException("control_plane.customer_not_found");
        if (customer.Version != expectedVersion) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        if (field == "assignment" && value is not null && Guid.TryParse(value, out var selectedOperator))
        {
            await using var validateOperator = new NpgsqlCommand("select exists(select 1 from platform.control_plane_operator where identity_id=$1 and status='Active')", connection, transaction);
            validateOperator.Parameters.AddWithValue(selectedOperator);
            if (!(bool)(await validateOperator.ExecuteScalarAsync(cancellationToken) ?? false)) throw new ControlPlaneInquiryException("control_plane.operator_not_found");
        }
        string? from; string sql;
        if (field == "stage") { from = customer.Stage; sql = "update platform.control_plane_customer set stage=$3,updated_at=$4,version=version+1 where id=$1 and version=$2"; }
        else { from = customer.AssignedOperatorId?.ToString("D"); sql = "update platform.control_plane_customer set assigned_operator_id=$3::uuid,updated_at=$4,version=version+1 where id=$1 and version=$2"; }
        await using (var update = new NpgsqlCommand(sql, connection, transaction))
        { update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(expectedVersion); update.Parameters.AddWithValue((object?)value ?? DBNull.Value); update.Parameters.AddWithValue(clock.GetUtcNow()); if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true); }
        await InsertActivityAsync(connection, transaction, customerId, actorId, activityType, note?.Trim(), null, from, value, clock.GetUtcNow(), cancellationToken);
        await transaction.CommitAsync(cancellationToken); return await LoadSummaryAsync(customerId, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    private async Task<ControlPlaneCustomerSummary> LifecycleAsync(Guid actorId, Guid customerId, long expectedVersion, string status, string stage, string activityType, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var customer = await LockAsync(connection, transaction, customerId, cancellationToken); if (customer is null) throw new ControlPlaneInquiryException("control_plane.customer_not_found");
        if (customer.Version != expectedVersion) throw new ControlPlaneInquiryException("control_plane.customer_version_conflict", true);
        if (activityType == "Reactivated" && customer.Status != "FormerCustomer") throw new ControlPlaneInquiryException("control_plane.customer_not_former");
        if (activityType == "Converted" && customer.Status != "Prospect") throw new ControlPlaneInquiryException("control_plane.customer_not_prospect");
        await using (var update = new NpgsqlCommand("update platform.control_plane_customer set status=$3,stage=$4,updated_at=$5,version=version+1 where id=$1 and version=$2", connection, transaction))
        { update.Parameters.AddWithValue(customerId); update.Parameters.AddWithValue(expectedVersion); update.Parameters.AddWithValue(status); update.Parameters.AddWithValue(stage); update.Parameters.AddWithValue(clock.GetUtcNow()); await update.ExecuteNonQueryAsync(cancellationToken); }
        await InsertActivityAsync(connection, transaction, customerId, actorId, activityType, null, null, customer.Status, status, clock.GetUtcNow(), cancellationToken);
        await transaction.CommitAsync(cancellationToken); return await LoadSummaryAsync(customerId, cancellationToken) ?? throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    private static async Task<ControlPlaneCustomerSummary?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select id,contact_name,company_name,email,phone,acquisition_source,stage,status,assigned_operator_id,updated_at,version from platform.control_plane_customer where id=$1 for update", connection, transaction);
        command.Parameters.AddWithValue(id); await using var reader = await command.ExecuteReaderAsync(cancellationToken); return await reader.ReadAsync(cancellationToken) ? ReadCustomer(reader) : null;
    }

    private async Task<ControlPlaneCustomerSummary?> LoadSummaryAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select id,contact_name,company_name,email,phone,acquisition_source,stage,status,assigned_operator_id,updated_at,version from platform.control_plane_customer where id=$1", connection);
        command.Parameters.AddWithValue(id); await using var reader = await command.ExecuteReaderAsync(cancellationToken); return await reader.ReadAsync(cancellationToken) ? ReadCustomer(reader) : null;
    }

    private async Task<Guid> FindCustomerIdForTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select coalesce((select customer_id from platform.control_plane_subscription where tenant_id=$1 order by created_at desc,id desc limit 1),(select customer_id from platform.control_plane_trial where tenant_id=$1 order by created_at desc,id desc limit 1))", connection);
        command.Parameters.AddWithValue(tenantId); var value = await command.ExecuteScalarAsync(cancellationToken); return value is Guid id ? id : throw new ControlPlaneInquiryException("control_plane.customer_not_found");
    }

    private static ControlPlaneCustomerSummary ReadCustomer(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9), reader.GetInt64(10), reader.FieldCount > 11 && !reader.IsDBNull(11) ? reader.GetString(11) : null);

    private static async Task InsertActivityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid customerId, Guid actorId, string type, string? note, DateTimeOffset? followUpAt, string? from, string? to, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("insert into platform.control_plane_customer_activity(id,customer_id,actor_identity_id,activity_type,note,follow_up_at,from_value,to_value,created_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", connection, transaction);
        command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(customerId); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(type); command.Parameters.AddWithValue((object?)note ?? DBNull.Value); command.Parameters.AddWithValue((object?)followUpAt ?? DBNull.Value); command.Parameters.AddWithValue((object?)from ?? DBNull.Value); command.Parameters.AddWithValue((object?)to ?? DBNull.Value); command.Parameters.AddWithValue(at); await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        try { return new System.Net.Mail.MailAddress(email.Trim()).Address.ToLowerInvariant(); }
        catch (FormatException) { throw new ControlPlaneInquiryException("public.inquiry.email_invalid"); }
    }

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var trimmed = phone.Trim(); if (trimmed.Any(character => !(char.IsAsciiDigit(character) || character is '+' or ' ' or '-' or '(' or ')'))) throw new ControlPlaneInquiryException("public.inquiry.phone_invalid");
        var result = new string(trimmed.Where(character => char.IsAsciiDigit(character) || character == '+').ToArray());
        if (result.Length is < 7 or > 24 || result.Count(character => character == '+') > 1 || (result.Contains('+') && result[0] != '+')) throw new ControlPlaneInquiryException("public.inquiry.phone_invalid");
        return result;
    }
}

public sealed class UnavailableControlPlaneCustomerService : IControlPlaneCustomerService
{
    private static ControlPlaneInquiryException Error() => new("control_plane.customer_unavailable");
    public Task<ControlPlaneCustomerPage> ListAsync(string? search, string? stage, string? status, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerProfile?> LoadAsync(Guid id, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> CreateAsync(Guid actorId, CreateControlPlaneCustomerRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> ChangeStageAsync(Guid actorId, Guid customerId, long expectedVersion, string stage, string? note, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> AssignAsync(Guid actorId, Guid customerId, long expectedVersion, Guid? assignedOperatorId, string? note, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> AddActivityAsync(Guid actorId, Guid customerId, long expectedVersion, string activityType, string? note, DateTimeOffset? followUpAt, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> ConvertAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> ReactivateAsync(Guid actorId, Guid customerId, long expectedVersion, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> TerminateAsync(Guid actorId, Guid customerId, ControlPlaneCustomerOffboardingRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> LoadTenantContactAsync(Guid tenantId, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCustomerSummary> UpdateTenantContactAsync(Guid actorId, Guid tenantId, UpdateControlPlaneTenantContactRequest request, CancellationToken cancellationToken = default) => throw Error();
}
