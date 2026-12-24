using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Entitlements;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.ControlPlane;

public sealed record ControlPlaneGrant(string Type, string Key, long? Limit = null);
public sealed record ControlPlanePlanVersion(Guid PlanId, int Version, string Name, string Visibility, decimal Price, string CurrencyCode, string PeriodUnit, int PeriodCount, string Status, IReadOnlyList<ControlPlaneGrant> Grants, DateTimeOffset CreatedAt, Guid CreatedBy, string? NameAr = null, string? DescriptionEn = null, string? DescriptionAr = null, int DisplayOrder = 0);
public sealed record ControlPlanePlan(Guid Id, string Code, string Name, string Visibility, bool Active, int? PublishedVersion, decimal? Price, string? CurrencyCode, string? PeriodUnit, int? PeriodCount, long Version, string? NameAr = null, string? DescriptionEn = null, string? DescriptionAr = null, int DisplayOrder = 0, IReadOnlyList<ControlPlaneGrant>? Grants = null);
public sealed record SaveControlPlanePlanRequest(string Code, string Name, string Visibility, bool Active, decimal Price, string CurrencyCode, string PeriodUnit, int PeriodCount, IReadOnlyList<ControlPlaneGrant> Grants, long ExpectedVersion, string? NameAr = null, string? DescriptionEn = null, string? DescriptionAr = null, int DisplayOrder = 0);
public sealed record ControlPlaneTrial(Guid Id, Guid CustomerId, Guid TenantId, Guid PlanId, int PlanVersion, DateTimeOffset StartsAt, DateTimeOffset ExpiresAt, string Status, long Version, string? CustomerName = null, string? PlanName = null, string? PlanNameAr = null);
public sealed record ControlPlaneTrialSettings(int DefaultDurationDays, long Version, Guid ChangedBy, DateTimeOffset ChangedAt);
public sealed record SetControlPlaneTrialSettingsRequest(int DefaultDurationDays, long ExpectedVersion);
public sealed record ExtendControlPlaneTrialRequest(long ExpectedVersion, DateTimeOffset ExpiresAt, string Reason);
public sealed record EndControlPlaneTrialRequest(long ExpectedVersion, string Reason);
public sealed record ConvertControlPlaneTrialRequest(long ExpectedVersion, IssueControlPlaneSubscriptionRequest Subscription);
public sealed record ControlPlaneSubscription(Guid Id, Guid CustomerId, Guid TenantId, Guid PlanId, int PlanVersion, DateTimeOffset StartsAt, DateTimeOffset ValidUntil, decimal AgreedAmount, string CurrencyCode, string Status, long Version, DateTimeOffset? NextRenewalStartsAt = null, DateTimeOffset? NextRenewalValidUntil = null, string? CustomerName = null, string? PlanName = null, string? PlanNameAr = null);
public sealed record ControlPlaneTenantCommercialSummary(string Kind, string Status, string PlanName, string? PlanNameAr, DateTimeOffset StartsAt, DateTimeOffset ValidUntil, decimal? AgreedAmount, string? CurrencyCode, Guid? TenantId = null);
public sealed record IssueControlPlaneTrialRequest(Guid CustomerId, Guid TenantId, Guid PlanId, int PlanVersion, DateTimeOffset StartsAt, DateTimeOffset ExpiresAt, IReadOnlyList<ControlPlaneGrant>? OverrideGrants, string IdempotencyKey);
public sealed record IssueControlPlaneSubscriptionRequest(Guid CustomerId, Guid TenantId, Guid PlanId, int PlanVersion, DateTimeOffset StartsAt, DateTimeOffset ValidUntil, decimal AgreedAmount, string CurrencyCode, string PeriodUnit, int PeriodCount, string IdempotencyKey);
public sealed record TransitionControlPlaneSubscriptionRequest(long ExpectedVersion, string Reason);
public sealed record RenewControlPlaneSubscriptionRequest(long ExpectedVersion, DateTimeOffset StartsAt, DateTimeOffset ValidUntil, decimal AgreedAmount, string CurrencyCode, string PeriodUnit, int PeriodCount, string IdempotencyKey, string Reason);
public sealed record AmendControlPlaneSubscriptionRequest(long ExpectedVersion, Guid PlanId, int PlanVersion, decimal AgreedAmount, string CurrencyCode, string PeriodUnit, int PeriodCount, string Reason);
public sealed class ControlPlaneCommercialException(string code, bool conflict = false) : Exception(code) { public string Code { get; } = code; public bool Conflict { get; } = conflict; }

public interface IControlPlaneCommercialService
{
    Task<IReadOnlyList<ControlPlanePlan>> ListPlansAsync(bool includePrivate, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ControlPlanePlan>> ListAdminPlansAsync(bool? active, string? visibility, bool? publishedOnly, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlanePlan?> LoadPlanAsync(Guid planId, CancellationToken cancellationToken = default);
    Task<ControlPlanePlanVersion?> LoadPlanVersionAsync(Guid planId, int version, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ControlPlaneTrial>> ListTrialsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneTrialSettings?> LoadTrialSettingsAsync(CancellationToken cancellationToken = default);
    Task<ControlPlaneTrialSettings> SetTrialSettingsAsync(Guid actorId, SetControlPlaneTrialSettingsRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneTrial> ExtendTrialAsync(Guid actorId, Guid trialId, ExtendControlPlaneTrialRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneTrial> EndTrialAsync(Guid actorId, Guid trialId, EndControlPlaneTrialRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription> ConvertTrialAsync(Guid actorId, Guid trialId, ConvertControlPlaneTrialRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ControlPlaneSubscription>> ListSubscriptionsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription?> GetSubscriptionAsync(Guid subscriptionId, CancellationToken cancellationToken = default);
    Task<ControlPlaneTenantCommercialSummary?> LoadTenantSummaryAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<ControlPlanePlan> SavePlanAsync(Guid actorId, Guid? planId, SaveControlPlanePlanRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlanePlanVersion> PublishPlanAsync(Guid actorId, Guid planId, long expectedVersion, CancellationToken cancellationToken = default);
    Task<ControlPlaneTrial> IssueTrialAsync(Guid actorId, IssueControlPlaneTrialRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription> IssueSubscriptionAsync(Guid actorId, IssueControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription> TransitionSubscriptionAsync(Guid actorId, Guid subscriptionId, long expectedVersion, string targetStatus, string reason, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription> RenewSubscriptionAsync(Guid actorId, Guid subscriptionId, RenewControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneSubscription> AmendSubscriptionAsync(Guid actorId, Guid subscriptionId, AmendControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Seller-owned catalog and contract records publish signed snapshots through the existing Platform entitlement table.</summary>
public sealed class NpgsqlControlPlaneCommercialService(NpgsqlDataSource dataSource, TimeProvider clock, IConfiguration configuration, Core.Modules.IModuleRegistry? moduleRegistry = null, Microsoft.Extensions.Hosting.IHostEnvironment? hostEnvironment = null) : IControlPlaneCommercialService
{
    private readonly byte[]? signingKey = DecodeKey(configuration["TODIR_ENTITLEMENT_HMAC_KEY"], hostEnvironment is not null ? string.Equals(hostEnvironment.EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase) : string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase));
    private readonly string keyId = "current";

    public async Task<IReadOnlyList<ControlPlanePlan>> ListPlansAsync(bool includePrivate, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select p.id,p.code,v.name,p.visibility,p.active,p.published_version,v.price,v.currency_code,v.period_unit,v.period_count,p.version,v.name_ar,v.description_en,v.description_ar,v.display_order from platform.control_plane_plan p join platform.control_plane_plan_version v on v.plan_id=p.id and v.version=p.published_version where p.active and v.status='Published' and ($1 or (p.visibility='Public' and v.visibility='Public')) order by v.display_order,v.name,p.id", connection);
        command.Parameters.AddWithValue(includePrivate);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<ControlPlanePlan>();
        while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.IsDBNull(6) ? null : reader.GetDecimal(6), reader.IsDBNull(7) ? null : reader.GetString(7).Trim(), reader.IsDBNull(8) ? null : reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetInt32(9), reader.GetInt64(10), reader.IsDBNull(11) ? null : reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12), reader.IsDBNull(13) ? null : reader.GetString(13), reader.GetInt32(14)));
        return result;
    }

    public async Task<IReadOnlyList<ControlPlanePlan>> ListAdminPlansAsync(bool? active, string? visibility, bool? publishedOnly, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 100_000 || pageSize is < 1 or > 100 || visibility is not null and not ("Public" or "Private"))
            throw new ControlPlaneCommercialException("control_plane.plan_filter_invalid");
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term?.Length > 160)
            throw new ControlPlaneCommercialException("control_plane.plan_filter_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string sql = "select id,code,name,visibility,active,published_version,draft_price,draft_currency_code,draft_period_unit,draft_period_count,version,name_ar,description_en,description_ar,display_order from platform.control_plane_plan where ($1::boolean is null or active=$1) and ($2::text is null or visibility=$2) and ($3::boolean is null or ($3 and published_version is not null) or (not $3 and published_version is null)) and ($4::text is null or code ilike '%'||$4||'%' or name ilike '%'||$4||'%' or coalesce(name_ar,'') ilike '%'||$4||'%') order by display_order,name,id limit $5 offset $6";
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue((object?)active ?? DBNull.Value);
        command.Parameters.AddWithValue((object?)visibility ?? DBNull.Value);
        command.Parameters.AddWithValue((object?)publishedOnly ?? DBNull.Value);
        command.Parameters.AddWithValue((object?)term ?? DBNull.Value);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue((page - 1) * pageSize);
        var rows = new List<ControlPlanePlan>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.GetDecimal(6), reader.GetString(7).Trim(), reader.GetString(8), reader.GetInt32(9), reader.GetInt64(10), reader.IsDBNull(11) ? null : reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12), reader.IsDBNull(13) ? null : reader.GetString(13), reader.GetInt32(14)));
        }
        if (rows.Count == 0) return rows;
        var grantsByPlan = await LoadBatchPlanGrantsAsync(connection, rows.Select(r => r.Id).ToArray(), cancellationToken);
        return rows.Select(row => row with { Grants = grantsByPlan.GetValueOrDefault(row.Id, []) }).ToArray();
    }

    public async Task<ControlPlanePlan?> LoadPlanAsync(Guid planId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select id,code,name,visibility,active,published_version,draft_price,draft_currency_code,draft_period_unit,draft_period_count,version,name_ar,description_en,description_ar,display_order from platform.control_plane_plan where id=$1", connection);
        command.Parameters.AddWithValue(planId);
        ControlPlanePlan? plan = null;
        await using (var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
                plan = new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.GetDecimal(6), reader.GetString(7).Trim(), reader.GetString(8), reader.GetInt32(9), reader.GetInt64(10), reader.IsDBNull(11) ? null : reader.GetString(11), reader.IsDBNull(12) ? null : reader.GetString(12), reader.IsDBNull(13) ? null : reader.GetString(13), reader.GetInt32(14));
        }
        if (plan is null) return null;
        var grantsByPlan = await LoadBatchPlanGrantsAsync(connection, [planId], cancellationToken);
        return plan with { Grants = grantsByPlan.GetValueOrDefault(planId, []) };
    }

    public async Task<ControlPlaneTenantCommercialSummary?> LoadTenantSummaryAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var subscription = new NpgsqlCommand("select s.status,v.name,v.name_ar,s.starts_at,s.valid_until,s.agreed_amount,s.currency_code from platform.control_plane_subscription s join platform.control_plane_plan_version v on v.plan_id=s.plan_id and v.version=s.plan_version where s.tenant_id=$1 order by s.created_at desc,s.id desc limit 1", connection))
        {
            subscription.Parameters.AddWithValue(tenantId); await using var reader = await subscription.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (await reader.ReadAsync(cancellationToken)) return new("Subscription", reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetFieldValue<DateTimeOffset>(4), reader.GetDecimal(5), reader.GetString(6).Trim());
        }
        await using var trial = new NpgsqlCommand("select t.status,v.name,v.name_ar,t.starts_at,t.expires_at from platform.control_plane_trial t join platform.control_plane_plan_version v on v.plan_id=t.plan_id and v.version=t.plan_version where t.tenant_id=$1 order by t.created_at desc,t.id desc limit 1", connection);
        trial.Parameters.AddWithValue(tenantId); await using var trialReader = await trial.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        return await trialReader.ReadAsync(cancellationToken) ? new("Trial", trialReader.GetString(0), trialReader.GetString(1), trialReader.IsDBNull(2) ? null : trialReader.GetString(2), trialReader.GetFieldValue<DateTimeOffset>(3), trialReader.GetFieldValue<DateTimeOffset>(4), null, null) : null;
    }

    public async Task<ControlPlanePlanVersion?> LoadPlanVersionAsync(Guid planId, int version, CancellationToken cancellationToken = default)
    {
        if (version < 1) throw new ControlPlaneCommercialException("control_plane.plan_version_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select name,visibility,price,currency_code,period_unit,period_count,status,created_by,created_at,name_ar,description_en,description_ar,display_order from platform.control_plane_plan_version where plan_id=$1 and version=$2", connection, transaction);
        command.Parameters.AddWithValue(planId); command.Parameters.AddWithValue(version); await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var name = reader.GetString(0); var visibility = reader.GetString(1); var price = reader.GetDecimal(2); var currency = reader.GetString(3).Trim(); var period = reader.GetString(4); var count = reader.GetInt32(5); var status = reader.GetString(6); var actor = reader.GetGuid(7); var createdAt = reader.GetFieldValue<DateTimeOffset>(8); var nameAr = reader.IsDBNull(9) ? null : reader.GetString(9); var descriptionEn = reader.IsDBNull(10) ? null : reader.GetString(10); var descriptionAr = reader.IsDBNull(11) ? null : reader.GetString(11); var displayOrder = reader.GetInt32(12); await reader.DisposeAsync();
        var grants = await LoadPlanVersionGrantsAsync(connection, transaction, planId, version, cancellationToken); await transaction.CommitAsync(cancellationToken);
        return new(planId, version, name, visibility, price, currency, period, count, status, grants, createdAt, actor, nameAr, descriptionEn, descriptionAr, displayOrder);
    }

    public Task<IReadOnlyList<ControlPlaneTrial>> ListTrialsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        ListContractsAsync<ControlPlaneTrial>("trial", status, customerId, page, pageSize, cancellationToken);

    public async Task<ControlPlaneTrialSettings?> LoadTrialSettingsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select default_duration_days,version,changed_by,changed_at from platform.control_plane_trial_settings where singleton", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(reader.GetInt32(0),reader.GetInt64(1),reader.GetGuid(2),reader.GetFieldValue<DateTimeOffset>(3)) : null;
    }

    public async Task<ControlPlaneTrialSettings> SetTrialSettingsAsync(Guid actorId, SetControlPlaneTrialSettingsRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.DefaultDurationDays is < 1 or > 3650 || request.ExpectedVersion < 0) throw new ControlPlaneCommercialException("control_plane.trial_settings_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var now = clock.GetUtcNow();
        await using var command = new NpgsqlCommand("insert into platform.control_plane_trial_settings(singleton,default_duration_days,version,changed_by,changed_at) values(true,$1,1,$2,$3) on conflict(singleton) do update set default_duration_days=excluded.default_duration_days,version=platform.control_plane_trial_settings.version+1,changed_by=excluded.changed_by,changed_at=excluded.changed_at where platform.control_plane_trial_settings.version=$4 returning version", connection, transaction);
        command.Parameters.AddWithValue(request.DefaultDurationDays); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(now); command.Parameters.AddWithValue(request.ExpectedVersion);
        if (await command.ExecuteScalarAsync(cancellationToken) is not long version) throw new ControlPlaneCommercialException("control_plane.trial_settings_version_conflict", true);
        await transaction.CommitAsync(cancellationToken); return new(request.DefaultDurationDays, version, actorId, now);
    }

    public async Task<ControlPlaneTrial> ExtendTrialAsync(Guid actorId, Guid trialId, ExtendControlPlaneTrialRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500) throw new ControlPlaneCommercialException("control_plane.trial_extension_invalid");
        EnsureSigningReady(); await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        DateTimeOffset previousExpiry;
        await using (var current = new NpgsqlCommand("select expires_at from platform.control_plane_trial where id=$1 and version=$2 and status in ('Active','Scheduled') for update", connection, transaction))
        {
            current.Parameters.AddWithValue(trialId); current.Parameters.AddWithValue(request.ExpectedVersion);
            await using var currentReader = await current.ExecuteReaderAsync(cancellationToken);
            if (!await currentReader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.trial_version_conflict", true);
            previousExpiry = currentReader.GetFieldValue<DateTimeOffset>(0);
        }
        if (request.ExpiresAt <= previousExpiry) throw new ControlPlaneCommercialException("control_plane.trial_extension_invalid");
        await using var update = new NpgsqlCommand("update platform.control_plane_trial set expires_at=$3,status=case when starts_at<=now() then 'Active' else 'Scheduled' end,version=version+1 where id=$1 and version=$2 and status in ('Active','Scheduled') and $3>expires_at returning customer_id,tenant_id,plan_id,plan_version,starts_at,expires_at,status,version", connection, transaction);
        update.Parameters.AddWithValue(trialId); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(request.ExpiresAt);
        await using var reader = await update.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.trial_version_conflict", true);
        var trial = new ControlPlaneTrial(trialId,reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetInt32(3),reader.GetFieldValue<DateTimeOffset>(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetString(6),reader.GetInt64(7)); await reader.DisposeAsync();
        var grants = await LoadTrialGrantsAsync(connection, transaction, trialId, cancellationToken);
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_trial_audit(id,trial_id,actor_identity_id,action,from_expires_at,to_expires_at,reason) values($1,$2,$3,'Extended',$4,$5,$6)", connection, transaction))
        { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(trialId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(previousExpiry); audit.Parameters.AddWithValue(request.ExpiresAt); audit.Parameters.AddWithValue(request.Reason.Trim()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await IssueSnapshotAsync(connection, transaction, new(trial.TenantId), grants, trial.ExpiresAt, cancellationToken);
        await transaction.CommitAsync(cancellationToken); return trial;
    }

    public async Task<ControlPlaneTrial> EndTrialAsync(Guid actorId, Guid trialId, EndControlPlaneTrialRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500) throw new ControlPlaneCommercialException("control_plane.trial_end_invalid");
        EnsureSigningReady(); await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var update = new NpgsqlCommand("update platform.control_plane_trial set status='Ended',version=version+1 where id=$1 and version=$2 and status in ('Active','Scheduled') returning customer_id,tenant_id,plan_id,plan_version,starts_at,expires_at,status,version", connection, transaction);
        update.Parameters.AddWithValue(trialId); update.Parameters.AddWithValue(request.ExpectedVersion);
        await using var reader = await update.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.trial_version_conflict", true);
        var trial = new ControlPlaneTrial(trialId,reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetInt32(3),reader.GetFieldValue<DateTimeOffset>(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetString(6),reader.GetInt64(7)); await reader.DisposeAsync();
        IReadOnlyList<ControlPlaneGrant> grants = []; var validUntil = clock.GetUtcNow().AddDays(1);
        await using (var currentSubscription = new NpgsqlCommand("select id,valid_until from platform.control_plane_subscription where tenant_id=$1 and status='Active' and starts_at<=now() and valid_until>now() order by valid_until desc limit 1", connection, transaction))
        { currentSubscription.Parameters.AddWithValue(trial.TenantId); await using var subscriptionReader = await currentSubscription.ExecuteReaderAsync(cancellationToken); if (await subscriptionReader.ReadAsync(cancellationToken)) { var subscriptionId = subscriptionReader.GetGuid(0); validUntil = subscriptionReader.GetFieldValue<DateTimeOffset>(1); await subscriptionReader.DisposeAsync(); grants = await LoadSubscriptionGrantsAsync(connection, transaction, subscriptionId, cancellationToken); } }
        if (trial.StartsAt <= clock.GetUtcNow()) await IssueSnapshotAsync(connection, transaction, new(trial.TenantId), grants, validUntil, cancellationToken);
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_trial_audit(id,trial_id,actor_identity_id,action,from_expires_at,to_expires_at,reason) values($1,$2,$3,'Ended',$4,$5,$6)", connection, transaction))
        { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(trialId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(trial.ExpiresAt); audit.Parameters.AddWithValue(trial.ExpiresAt); audit.Parameters.AddWithValue(request.Reason.Trim()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken); return trial;
    }

    public async Task<ControlPlaneSubscription> ConvertTrialAsync(Guid actorId, Guid trialId, ConvertControlPlaneTrialRequest request, CancellationToken cancellationToken = default)
    {
        var contract = request.Subscription;
        if (actorId == Guid.Empty || request.ExpectedVersion < 1 || contract is null || contract.AgreedAmount < 0 || string.IsNullOrWhiteSpace(contract.CurrencyCode) || contract.CurrencyCode.Length != 3 || contract.CurrencyCode.Any(character => !char.IsAsciiLetter(character)) || contract.PeriodUnit is not ("Day" or "Month" or "Year") || contract.PeriodCount is < 1 or > 120) throw new ControlPlaneCommercialException("control_plane.trial_conversion_invalid");
        ValidateIdentity(actorId, contract.CustomerId, contract.TenantId, contract.StartsAt, contract.ValidUntil, contract.IdempotencyKey); EnsureSigningReady();
        var grants = await RequirePublishedPlanAsync(contract.PlanId, contract.PlanVersion, cancellationToken);
        var hash = RequestHash($"{contract.CustomerId}|{contract.TenantId}|{contract.PlanId}|{contract.PlanVersion}|{contract.StartsAt:O}|{contract.ValidUntil:O}|{contract.AgreedAmount}|{contract.CurrencyCode.ToUpperInvariant()}|{contract.PeriodUnit}|{contract.PeriodCount}");
        var subscriptionId = DeterministicId("subscription", contract.TenantId, contract.IdempotencyKey);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"trial-conversion:{trialId:D}:{contract.IdempotencyKey}", cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"subscription:{contract.TenantId:D}:{contract.IdempotencyKey}", cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"subscription-tenant:{contract.TenantId:D}", cancellationToken);
        var prior = await FindSubscriptionAsync(connection, transaction, contract.TenantId, contract.IdempotencyKey, cancellationToken);
        if (prior is not null)
        {
            if (prior.Value.Item is null || prior.Value.RequestHash != hash) throw new ControlPlaneCommercialException("control_plane.idempotency_conflict", true);
            await using var priorTrial = new NpgsqlCommand("select status,converted_subscription_id from platform.control_plane_trial where id=$1", connection, transaction); priorTrial.Parameters.AddWithValue(trialId); await using var priorReader = await priorTrial.ExecuteReaderAsync(cancellationToken);
            if (!await priorReader.ReadAsync(cancellationToken) || priorReader.GetString(0) != "Converted" || priorReader.IsDBNull(1) || priorReader.GetGuid(1) != prior.Value.Item.Id) throw new ControlPlaneCommercialException("control_plane.trial_conversion_conflict", true);
            await priorReader.DisposeAsync(); await transaction.CommitAsync(cancellationToken); return prior.Value.Item;
        }
        await using var trialLock = new NpgsqlCommand("select customer_id,tenant_id,status,version from platform.control_plane_trial where id=$1 for update", connection, transaction); trialLock.Parameters.AddWithValue(trialId); await using var trialReader = await trialLock.ExecuteReaderAsync(cancellationToken);
        if (!await trialReader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.trial_not_found");
        var trialCustomer = trialReader.GetGuid(0); var trialTenant = trialReader.GetGuid(1); var trialStatus = trialReader.GetString(2); var trialVersion = trialReader.GetInt64(3); await trialReader.DisposeAsync();
        if (trialCustomer != contract.CustomerId || trialTenant != contract.TenantId || trialStatus != "Active" || trialVersion != request.ExpectedVersion) throw new ControlPlaneCommercialException("control_plane.trial_conversion_conflict", true);
        await EnsureNoCurrentSubscriptionAsync(connection, transaction, contract.TenantId, cancellationToken);
        await ValidateCustomerTenantAsync(connection, transaction, contract.CustomerId, contract.TenantId, cancellationToken);
        await using (var insert = new NpgsqlCommand("insert into platform.control_plane_subscription(id,customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,period_unit,period_count,status,agreement_snapshot,idempotency_key,request_hash,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,case when $6<=now() then 'Active' else 'Scheduled' end,$12::jsonb,$13,$14,$15)", connection, transaction))
        { insert.Parameters.AddWithValue(subscriptionId); insert.Parameters.AddWithValue(contract.CustomerId); insert.Parameters.AddWithValue(contract.TenantId); insert.Parameters.AddWithValue(contract.PlanId); insert.Parameters.AddWithValue(contract.PlanVersion); insert.Parameters.AddWithValue(contract.StartsAt); insert.Parameters.AddWithValue(contract.ValidUntil); insert.Parameters.AddWithValue(contract.AgreedAmount); insert.Parameters.AddWithValue(contract.CurrencyCode.ToUpperInvariant()); insert.Parameters.AddWithValue(contract.PeriodUnit); insert.Parameters.AddWithValue(contract.PeriodCount); AddJsonbParameter(insert, JsonSerializer.Serialize(new { contract.PlanId, contract.PlanVersion, contract.AgreedAmount, currency = contract.CurrencyCode.ToUpperInvariant(), contract.PeriodUnit, contract.PeriodCount })); insert.Parameters.AddWithValue(contract.IdempotencyKey); insert.Parameters.AddWithValue(hash); insert.Parameters.AddWithValue(actorId); await insert.ExecuteNonQueryAsync(cancellationToken); }
        await CopyGrantsAsync(connection, transaction, "subscription", subscriptionId, grants, cancellationToken);
        if (contract.StartsAt <= clock.GetUtcNow()) await IssueSnapshotAsync(connection, transaction, new(contract.TenantId), grants, contract.ValidUntil, cancellationToken);
        await using (var convert = new NpgsqlCommand("update platform.control_plane_trial set status='Converted',converted_subscription_id=$3,version=version+1 where id=$1 and version=$2 and status='Active'", connection, transaction)) { convert.Parameters.AddWithValue(trialId); convert.Parameters.AddWithValue(request.ExpectedVersion); convert.Parameters.AddWithValue(subscriptionId); if (await convert.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCommercialException("control_plane.trial_conversion_conflict", true); }
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_trial_audit(id,trial_id,actor_identity_id,action,from_expires_at,to_expires_at,reason) values($1,$2,$3,'Converted',null,null,'Converted to paid subscription')", connection, transaction)) { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(trialId); audit.Parameters.AddWithValue(actorId); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken);
        return new(subscriptionId,contract.CustomerId,contract.TenantId,contract.PlanId,contract.PlanVersion,contract.StartsAt,contract.ValidUntil,contract.AgreedAmount,contract.CurrencyCode.ToUpperInvariant(),contract.StartsAt<=clock.GetUtcNow()?"Active":"Scheduled",1);
    }

    public Task<IReadOnlyList<ControlPlaneSubscription>> ListSubscriptionsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        ListContractsAsync<ControlPlaneSubscription>("subscription", status, customerId, page, pageSize, cancellationToken);

    public async Task<ControlPlaneSubscription?> GetSubscriptionAsync(Guid subscriptionId, CancellationToken cancellationToken = default)
    {
        if (subscriptionId == Guid.Empty) return null;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string sql = """
            select t.id, t.customer_id, t.tenant_id, t.plan_id, t.plan_version, t.starts_at, t.valid_until,
                   t.agreed_amount, t.currency_code, t.status, t.version,
                   coalesce(nullif(btrim(c.company_name), ''), c.contact_name) as customer_name,
                   v.name as plan_name, v.name_ar as plan_name_ar, renewal.starts_at, renewal.valid_until
            from platform.control_plane_subscription t
            left join platform.control_plane_customer c on c.id = t.customer_id
            left join platform.control_plane_plan_version v on v.plan_id = t.plan_id and v.version = t.plan_version
            left join lateral (select r.starts_at,r.valid_until from platform.control_plane_subscription_renewal r where r.subscription_id=t.id and r.status='Scheduled' order by r.starts_at desc limit 1) renewal on true
            where t.id = $1
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(subscriptionId);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ControlPlaneSubscription(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetInt32(4),
                reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
                reader.GetDecimal(7), reader.GetString(8).Trim(), reader.GetString(9), reader.GetInt64(10),
                reader.IsDBNull(14) ? null : reader.GetFieldValue<DateTimeOffset>(14),
                reader.IsDBNull(15) ? null : reader.GetFieldValue<DateTimeOffset>(15),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.IsDBNull(12) ? null : reader.GetString(12),
                reader.IsDBNull(13) ? null : reader.GetString(13))
            : null;
    }

    private async Task<IReadOnlyList<T>> ListContractsAsync<T>(string kind, string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var allowed = kind == "trial" ? new[] { "Scheduled", "Active", "Expired", "Converted", "Ended" } : new[] { "Scheduled", "Active", "Expired", "Suspended", "Ended" };
        if (status is not null && !allowed.Contains(status, StringComparer.Ordinal) || page < 1 || pageSize is < 1 or > 100) throw new ControlPlaneCommercialException("control_plane.contract_filter_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var table = kind == "trial" ? "control_plane_trial" : "control_plane_subscription";
        var end = kind == "trial" ? "expires_at" : "valid_until";
        var sql = kind == "trial"
            ? $"select t.id,t.customer_id,t.tenant_id,t.plan_id,t.plan_version,t.starts_at,t.{end},t.status,t.version,coalesce(nullif(btrim(c.company_name), ''), c.contact_name),v.name,v.name_ar from platform.{table} t left join platform.control_plane_customer c on c.id=t.customer_id left join platform.control_plane_plan_version v on v.plan_id=t.plan_id and v.version=t.plan_version where ($1::text is null or t.status=$1) and ($2::uuid is null or t.customer_id=$2) order by t.{end},t.id limit $3 offset $4"
            : $"select t.id,t.customer_id,t.tenant_id,t.plan_id,t.plan_version,t.starts_at,t.{end},t.agreed_amount,t.currency_code,t.status,t.version,coalesce(nullif(btrim(c.company_name), ''), c.contact_name),v.name,v.name_ar,renewal.starts_at,renewal.valid_until from platform.{table} t left join platform.control_plane_customer c on c.id=t.customer_id left join platform.control_plane_plan_version v on v.plan_id=t.plan_id and v.version=t.plan_version left join lateral (select r.starts_at,r.valid_until from platform.control_plane_subscription_renewal r where r.subscription_id=t.id and r.status='Scheduled' order by r.starts_at desc limit 1) renewal on true where ($1::text is null or t.status=$1) and ($2::uuid is null or t.customer_id=$2) order by t.{end},t.id limit $3 offset $4";
        await using var command = new NpgsqlCommand(sql, connection); command.Parameters.AddWithValue((object?)status ?? DBNull.Value); command.Parameters.AddWithValue((object?)customerId ?? DBNull.Value); command.Parameters.AddWithValue(pageSize); command.Parameters.AddWithValue((page - 1) * pageSize); await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (kind == "trial")
        {
            var items = new List<ControlPlaneTrial>();
            while (await reader.ReadAsync(cancellationToken))
            {
                items.Add(new ControlPlaneTrial(
                    reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetInt32(4),
                    reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
                    reader.GetString(7), reader.GetInt64(8),
                    reader.IsDBNull(9) ? null : reader.GetString(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11)));
            }
            return (IReadOnlyList<T>)(object)items;
        }
        var subscriptions = new List<ControlPlaneSubscription>();
        while (await reader.ReadAsync(cancellationToken))
        {
            subscriptions.Add(new ControlPlaneSubscription(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetInt32(4),
                reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
                reader.GetDecimal(7), reader.GetString(8).Trim(), reader.GetString(9), reader.GetInt64(10),
                reader.IsDBNull(14) ? null : reader.GetFieldValue<DateTimeOffset>(14),
                reader.IsDBNull(15) ? null : reader.GetFieldValue<DateTimeOffset>(15),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.IsDBNull(12) ? null : reader.GetString(12),
                reader.IsDBNull(13) ? null : reader.GetString(13)));
        }
        return (IReadOnlyList<T>)(object)subscriptions;
    }

    public async Task<ControlPlanePlan> SavePlanAsync(Guid actorId, Guid? planId, SaveControlPlanePlanRequest request, CancellationToken cancellationToken = default)
    {
        ValidatePlan(actorId, request);
        var id = planId ?? Guid.CreateVersion7();
        var code = request.Code.Trim().ToLowerInvariant(); var name = request.Name.Trim(); var visibility = request.Visibility; var currency = request.CurrencyCode.Trim().ToUpperInvariant();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        int? publishedVersion = null;
        long nextVersion = 1;
        if (planId is null)
        {
            if (request.ExpectedVersion != 0) throw new ControlPlaneCommercialException("control_plane.plan_version_conflict", true);
            await using var insert = new NpgsqlCommand("insert into platform.control_plane_plan(id,code,name,visibility,active,draft_price,draft_currency_code,draft_period_unit,draft_period_count,version,name_ar,description_en,description_ar,display_order) values($1,$2,$3,$4,$5,$6,$7,$8,$9,1,$10,$11,$12,$13)", connection, transaction);
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(code); insert.Parameters.AddWithValue(name); insert.Parameters.AddWithValue(visibility); insert.Parameters.AddWithValue(request.Active); insert.Parameters.AddWithValue(request.Price); insert.Parameters.AddWithValue(currency); insert.Parameters.AddWithValue(request.PeriodUnit); insert.Parameters.AddWithValue(request.PeriodCount); insert.Parameters.AddWithValue((object?)request.NameAr?.Trim() ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.DescriptionEn?.Trim() ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.DescriptionAr?.Trim() ?? DBNull.Value); insert.Parameters.AddWithValue(request.DisplayOrder);
            try { await insert.ExecuteNonQueryAsync(cancellationToken); } catch (PostgresException exception) when (exception.SqlState == "23505") { throw new ControlPlaneCommercialException("control_plane.plan_code_exists", true); }
        }
        else
        {
            await using var update = new NpgsqlCommand("update platform.control_plane_plan set code=$3,name=$4,visibility=$5,active=$6,draft_price=$7,draft_currency_code=$8,draft_period_unit=$9,draft_period_count=$10,name_ar=$11,description_en=$12,description_ar=$13,display_order=$14,updated_at=now(),version=version+1 where id=$1 and version=$2 returning version,published_version", connection, transaction);
            update.Parameters.AddWithValue(id); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(code); update.Parameters.AddWithValue(name); update.Parameters.AddWithValue(visibility); update.Parameters.AddWithValue(request.Active); update.Parameters.AddWithValue(request.Price); update.Parameters.AddWithValue(currency); update.Parameters.AddWithValue(request.PeriodUnit); update.Parameters.AddWithValue(request.PeriodCount); update.Parameters.AddWithValue((object?)request.NameAr?.Trim() ?? DBNull.Value); update.Parameters.AddWithValue((object?)request.DescriptionEn?.Trim() ?? DBNull.Value); update.Parameters.AddWithValue((object?)request.DescriptionAr?.Trim() ?? DBNull.Value); update.Parameters.AddWithValue(request.DisplayOrder);
            await using var updateReader = await update.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (!await updateReader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.plan_version_conflict", true);
            nextVersion = updateReader.GetInt64(0);
            publishedVersion = updateReader.IsDBNull(1) ? null : updateReader.GetInt32(1);
        }
        await using (var clearGrants = new NpgsqlCommand("delete from platform.control_plane_plan_grant where plan_id=$1", connection, transaction))
        { clearGrants.Parameters.AddWithValue(id); await clearGrants.ExecuteNonQueryAsync(cancellationToken); }
        var validatedGrants = ValidateGrants(request.Grants);
        foreach (var grant in validatedGrants)
        {
            await using var addGrant = new NpgsqlCommand("insert into platform.control_plane_plan_grant(plan_id,grant_type,grant_key,limit_value) values($1,$2,$3,$4)", connection, transaction);
            addGrant.Parameters.AddWithValue(id); addGrant.Parameters.AddWithValue(grant.Type); addGrant.Parameters.AddWithValue(grant.Key); addGrant.Parameters.AddWithValue((object?)grant.Limit ?? DBNull.Value); await addGrant.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(id, code, name, visibility, request.Active, publishedVersion, request.Price, currency, request.PeriodUnit, request.PeriodCount, nextVersion, request.NameAr?.Trim(), request.DescriptionEn?.Trim(), request.DescriptionAr?.Trim(), request.DisplayOrder, validatedGrants);
    }

    public async Task<ControlPlanePlanVersion> PublishPlanAsync(Guid actorId, Guid planId, long expectedVersion, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || expectedVersion < 1) throw new ControlPlaneCommercialException("control_plane.plan_request_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var lockPlan = new NpgsqlCommand("select code,name,visibility,version,draft_price,draft_currency_code,draft_period_unit,draft_period_count,name_ar,description_en,description_ar,display_order from platform.control_plane_plan where id=$1 and active for update", connection, transaction);
        lockPlan.Parameters.AddWithValue(planId); await using var plan = await lockPlan.ExecuteReaderAsync(cancellationToken);
        if (!await plan.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.plan_not_found");
        var code = plan.GetString(0); var name = plan.GetString(1); var visibility = plan.GetString(2); var version = plan.GetInt64(3); var price = plan.GetDecimal(4); var currency = plan.GetString(5).Trim(); var periodUnit = plan.GetString(6); var periodCount = plan.GetInt32(7); var nameAr = plan.IsDBNull(8) ? null : plan.GetString(8); var descriptionEn = plan.IsDBNull(9) ? null : plan.GetString(9); var descriptionAr = plan.IsDBNull(10) ? null : plan.GetString(10); var displayOrder = plan.GetInt32(11); await plan.DisposeAsync();
        if (version != expectedVersion) throw new ControlPlaneCommercialException("control_plane.plan_version_conflict", true);
        var grants = await LoadPlanGrantsAsync(connection, transaction, planId, cancellationToken);
        if (grants.Count == 0) throw new ControlPlaneCommercialException("control_plane.plan_grants_required");
        int nextVersion;
        await using (var insertVersion = new NpgsqlCommand("insert into platform.control_plane_plan_version(plan_id,version,name,visibility,price,currency_code,period_unit,period_count,status,created_by,name_ar,description_en,description_ar,display_order) values($1,coalesce((select max(version)+1 from platform.control_plane_plan_version where plan_id=$1),1),$2,$3,$4,$5,$6,$7,'Published',$8,$9,$10,$11,$12) returning version", connection, transaction))
        { insertVersion.Parameters.AddWithValue(planId); insertVersion.Parameters.AddWithValue(name); insertVersion.Parameters.AddWithValue(visibility); insertVersion.Parameters.AddWithValue(price); insertVersion.Parameters.AddWithValue(currency); insertVersion.Parameters.AddWithValue(periodUnit); insertVersion.Parameters.AddWithValue(periodCount); insertVersion.Parameters.AddWithValue(actorId); insertVersion.Parameters.AddWithValue((object?)nameAr ?? DBNull.Value); insertVersion.Parameters.AddWithValue((object?)descriptionEn ?? DBNull.Value); insertVersion.Parameters.AddWithValue((object?)descriptionAr ?? DBNull.Value); insertVersion.Parameters.AddWithValue(displayOrder); nextVersion = Convert.ToInt32(await insertVersion.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture); }
        await using (var insertGrant = new NpgsqlCommand("insert into platform.control_plane_plan_version_grant(plan_id,plan_version,grant_type,grant_key,limit_value) select $1,$2,grant_type,grant_key,limit_value from platform.control_plane_plan_grant where plan_id=$1", connection, transaction))
        { insertGrant.Parameters.AddWithValue(planId); insertGrant.Parameters.AddWithValue(nextVersion); await insertGrant.ExecuteNonQueryAsync(cancellationToken); }
        await using (var updatePlan = new NpgsqlCommand("update platform.control_plane_plan set published_version=$2,updated_at=now(),version=version+1 where id=$1", connection, transaction))
        { updatePlan.Parameters.AddWithValue(planId); updatePlan.Parameters.AddWithValue(nextVersion); await updatePlan.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken);
        return new(planId, nextVersion, name, visibility, price, currency, periodUnit, periodCount, "Published", grants, clock.GetUtcNow(), actorId, nameAr, descriptionEn, descriptionAr, displayOrder);
    }

    public Task<ControlPlaneTrial> IssueTrialAsync(Guid actorId, IssueControlPlaneTrialRequest request, CancellationToken cancellationToken = default) =>
        IssueAsync(actorId, request.CustomerId, request.TenantId, request.PlanId, request.PlanVersion, request.StartsAt, request.ExpiresAt, request.OverrideGrants, request.IdempotencyKey, cancellationToken);

    public async Task<ControlPlaneSubscription> IssueSubscriptionAsync(Guid actorId, IssueControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        if (request.AgreedAmount < 0 || string.IsNullOrWhiteSpace(request.CurrencyCode) || request.CurrencyCode.Length != 3 || request.CurrencyCode.Any(character => !char.IsAsciiLetter(character)) || request.PeriodCount is < 1 or > 120 || request.PeriodUnit is not ("Day" or "Month" or "Year")) throw new ControlPlaneCommercialException("control_plane.subscription_request_invalid");
        ValidateIdentity(actorId, request.CustomerId, request.TenantId, request.StartsAt, request.ValidUntil, request.IdempotencyKey);
        EnsureSigningReady();
        var grants = await RequirePublishedPlanAsync(request.PlanId, request.PlanVersion, cancellationToken);
        var id = DeterministicId("subscription", request.TenantId, request.IdempotencyKey);
        var subscriptionHash = RequestHash($"{request.CustomerId}|{request.TenantId}|{request.PlanId}|{request.PlanVersion}|{request.StartsAt:O}|{request.ValidUntil:O}|{request.AgreedAmount}|{request.CurrencyCode}|{request.PeriodUnit}|{request.PeriodCount}");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"subscription:{request.TenantId:D}:{request.IdempotencyKey}", cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"subscription-tenant:{request.TenantId:D}", cancellationToken);
        var prior = await FindSubscriptionAsync(connection, transaction, request.TenantId, request.IdempotencyKey, cancellationToken);
        if (prior.HasValue && prior.Value.Item1 is { } existing)
        {
            if (!string.Equals(prior.Value.Item2, subscriptionHash, StringComparison.Ordinal)) throw new ControlPlaneCommercialException("control_plane.idempotency_conflict", true);
            await transaction.CommitAsync(cancellationToken); return existing;
        }
        await EnsureNoCurrentSubscriptionAsync(connection, transaction, request.TenantId, cancellationToken);
        await ValidateCustomerTenantAsync(connection, transaction, request.CustomerId, request.TenantId, cancellationToken);
        await using (var insert = new NpgsqlCommand("insert into platform.control_plane_subscription(id,customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,period_unit,period_count,status,agreement_snapshot,idempotency_key,request_hash,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,case when $6<=now() then 'Active' else 'Scheduled' end,$12::jsonb,$13,$14,$15)", connection, transaction))
        {
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(request.CustomerId); insert.Parameters.AddWithValue(request.TenantId); insert.Parameters.AddWithValue(request.PlanId); insert.Parameters.AddWithValue(request.PlanVersion); insert.Parameters.AddWithValue(request.StartsAt); insert.Parameters.AddWithValue(request.ValidUntil); insert.Parameters.AddWithValue(request.AgreedAmount); insert.Parameters.AddWithValue(request.CurrencyCode.ToUpperInvariant()); insert.Parameters.AddWithValue(request.PeriodUnit); insert.Parameters.AddWithValue(request.PeriodCount); AddJsonbParameter(insert, JsonSerializer.Serialize(new { request.PlanId, request.PlanVersion, request.AgreedAmount, currency = request.CurrencyCode.ToUpperInvariant(), request.PeriodUnit, request.PeriodCount })); insert.Parameters.AddWithValue(request.IdempotencyKey); insert.Parameters.AddWithValue(subscriptionHash); insert.Parameters.AddWithValue(actorId); await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        await CopyGrantsAsync(connection, transaction, "subscription", id, grants, cancellationToken);
        if (request.StartsAt <= clock.GetUtcNow()) await IssueSnapshotAsync(connection, transaction, new TenantId(request.TenantId), grants, request.ValidUntil, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(id, request.CustomerId, request.TenantId, request.PlanId, request.PlanVersion, request.StartsAt, request.ValidUntil, request.AgreedAmount, request.CurrencyCode.ToUpperInvariant(), request.StartsAt <= clock.GetUtcNow() ? "Active" : "Scheduled", 1);
    }

    public async Task<ControlPlaneSubscription> TransitionSubscriptionAsync(Guid actorId, Guid subscriptionId, long expectedVersion, string targetStatus, string reason, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || expectedVersion < 1 || targetStatus is not ("Suspended" or "Active" or "Ended") || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500) throw new ControlPlaneCommercialException("control_plane.subscription_transition_invalid");
        EnsureSigningReady(); await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var update = new NpgsqlCommand("update platform.control_plane_subscription set status=$3,version=version+1 where id=$1 and version=$2 and (($3='Suspended' and status in ('Active','Scheduled')) or ($3='Active' and status='Suspended' and valid_until>now() and starts_at<=now()) or ($3='Ended' and status in ('Active','Scheduled','Suspended'))) returning customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,status,version", connection, transaction);
        update.Parameters.AddWithValue(subscriptionId); update.Parameters.AddWithValue(expectedVersion); update.Parameters.AddWithValue(targetStatus);
        await using var reader = await update.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.subscription_version_conflict", true);
        var subscription = new ControlPlaneSubscription(subscriptionId,reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetInt32(3),reader.GetFieldValue<DateTimeOffset>(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetDecimal(6),reader.GetString(7).Trim(),reader.GetString(8),reader.GetInt64(9)); await reader.DisposeAsync();
        IReadOnlyList<ControlPlaneGrant> grants = targetStatus == "Active" ? await LoadSubscriptionGrantsAsync(connection, transaction, subscriptionId, cancellationToken) : [];
        var validUntil = targetStatus == "Active" ? subscription.ValidUntil : clock.GetUtcNow().AddDays(1);
        await IssueSnapshotAsync(connection, transaction, new(subscription.TenantId), grants, validUntil, cancellationToken);
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_subscription_audit(id,subscription_id,actor_identity_id,action,reason,created_at) values($1,$2,$3,$4,$5,$6)", connection, transaction)) { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(subscriptionId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(targetStatus); audit.Parameters.AddWithValue(reason.Trim()); audit.Parameters.AddWithValue(clock.GetUtcNow()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken); return subscription;
    }

    public async Task<ControlPlaneSubscription> RenewSubscriptionAsync(Guid actorId, Guid subscriptionId, RenewControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ValidateCommercialTerms(actorId, request.StartsAt, request.ValidUntil, request.AgreedAmount, request.CurrencyCode, request.PeriodUnit, request.PeriodCount, request.IdempotencyKey, request.Reason);
        EnsureSigningReady();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"subscription-renewal:{subscriptionId:D}:{request.IdempotencyKey}", cancellationToken);
        await using (var replay = new NpgsqlCommand("select request_hash,result_snapshot::text from platform.control_plane_subscription_renewal where subscription_id=$1 and idempotency_key=$2", connection, transaction))
        {
            replay.Parameters.AddWithValue(subscriptionId); replay.Parameters.AddWithValue(request.IdempotencyKey);
            await using var reader = await replay.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var storedHash = reader.GetString(0); var storedSnapshot = reader.GetString(1); await reader.DisposeAsync();
                var hash = RequestHash($"{request.ExpectedVersion}|{request.StartsAt:O}|{request.ValidUntil:O}|{request.AgreedAmount}|{request.CurrencyCode.ToUpperInvariant()}|{request.PeriodUnit}|{request.PeriodCount}|{request.Reason.Trim()}");
                if (!string.Equals(storedHash, hash, StringComparison.Ordinal)) throw new ControlPlaneCommercialException("control_plane.idempotency_conflict", true);
                var existing = JsonSerializer.Deserialize<ControlPlaneSubscription>(storedSnapshot);
                if (existing is null) throw new ControlPlaneCommercialException("control_plane.idempotency_result_unavailable");
                await transaction.CommitAsync(cancellationToken); return existing;
            }
        }
        var current = await LoadSubscriptionForUpdateAsync(connection, transaction, subscriptionId, cancellationToken) ?? throw new ControlPlaneCommercialException("control_plane.subscription_not_found");
        if (current.Version != request.ExpectedVersion || current.Status is not ("Expired" or "Active") || request.StartsAt < current.ValidUntil || request.ValidUntil <= request.StartsAt)
            throw new ControlPlaneCommercialException("control_plane.subscription_renewal_conflict", true);
        // A pending renewal is the next commercial term. A second command with a fresh
        // idempotency key must not queue an overlapping term while it still exists.
        await using (var pending = new NpgsqlCommand("select exists(select 1 from platform.control_plane_subscription_renewal where subscription_id=$1 and status='Scheduled')", connection, transaction))
        {
            pending.Parameters.AddWithValue(subscriptionId);
            if (await pending.ExecuteScalarAsync(cancellationToken) is true)
                throw new ControlPlaneCommercialException("control_plane.subscription_renewal_conflict", true);
        }
        var previous = current;
        string previousPeriodUnit; int previousPeriodCount;
        await using (var priorTerms = new NpgsqlCommand("select period_unit,period_count from platform.control_plane_subscription where id=$1", connection, transaction))
        { priorTerms.Parameters.AddWithValue(subscriptionId); await using var reader = await priorTerms.ExecuteReaderAsync(cancellationToken); if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.subscription_not_found"); previousPeriodUnit = reader.GetString(0); previousPeriodCount = reader.GetInt32(1); }
        var hashValue = RequestHash($"{request.ExpectedVersion}|{request.StartsAt:O}|{request.ValidUntil:O}|{request.AgreedAmount}|{request.CurrencyCode.ToUpperInvariant()}|{request.PeriodUnit}|{request.PeriodCount}|{request.Reason.Trim()}");
        var now = clock.GetUtcNow(); var applyNow = request.StartsAt <= now; var nextStatus = applyNow ? "Active" : "Scheduled";
        if (!applyNow)
        {
            await using var bump = new NpgsqlCommand("update platform.control_plane_subscription set version=version+1 where id=$1 and version=$2", connection, transaction);
            bump.Parameters.AddWithValue(subscriptionId); bump.Parameters.AddWithValue(request.ExpectedVersion);
            if (await bump.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCommercialException("control_plane.subscription_renewal_conflict", true);
            current = previous with { Version = previous.Version + 1, NextRenewalStartsAt = request.StartsAt, NextRenewalValidUntil = request.ValidUntil };
        }
        else
        {
            await using var update = new NpgsqlCommand("update platform.control_plane_subscription set starts_at=$3,valid_until=$4,agreed_amount=$5,currency_code=$6,period_unit=$7,period_count=$8,status='Active',agreement_snapshot=agreement_snapshot || jsonb_build_object('renewal',jsonb_build_object('startsAt',$3,'validUntil',$4,'agreedAmount',$5,'currencyCode',$6,'periodUnit',$7,'periodCount',$8)),version=version+1 where id=$1 and version=$2 returning customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,status,version", connection, transaction);
            update.Parameters.AddWithValue(subscriptionId); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(request.StartsAt); update.Parameters.AddWithValue(request.ValidUntil); update.Parameters.AddWithValue(request.AgreedAmount); update.Parameters.AddWithValue(request.CurrencyCode.ToUpperInvariant()); update.Parameters.AddWithValue(request.PeriodUnit); update.Parameters.AddWithValue(request.PeriodCount);
            await using var reader = await update.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.subscription_renewal_conflict", true);
            current = ReadSubscription(subscriptionId, reader);
        }
        await using (var renewal = new NpgsqlCommand("insert into platform.control_plane_subscription_renewal(subscription_id,idempotency_key,request_hash,previous_version,result_version,starts_at,valid_until,agreed_amount,currency_code,period_unit,period_count,previous_starts_at,previous_valid_until,previous_agreed_amount,previous_currency_code,previous_period_unit,previous_period_count,result_snapshot,actor_identity_id,reason,status) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18::jsonb,$19,$20,$21)", connection, transaction))
        { renewal.Parameters.AddWithValue(subscriptionId); renewal.Parameters.AddWithValue(request.IdempotencyKey); renewal.Parameters.AddWithValue(hashValue); renewal.Parameters.AddWithValue(request.ExpectedVersion); renewal.Parameters.AddWithValue(current.Version); renewal.Parameters.AddWithValue(request.StartsAt); renewal.Parameters.AddWithValue(request.ValidUntil); renewal.Parameters.AddWithValue(request.AgreedAmount); renewal.Parameters.AddWithValue(request.CurrencyCode.ToUpperInvariant()); renewal.Parameters.AddWithValue(request.PeriodUnit); renewal.Parameters.AddWithValue(request.PeriodCount); renewal.Parameters.AddWithValue(previous.StartsAt); renewal.Parameters.AddWithValue(previous.ValidUntil); renewal.Parameters.AddWithValue(previous.AgreedAmount); renewal.Parameters.AddWithValue(previous.CurrencyCode); renewal.Parameters.AddWithValue(previousPeriodUnit); renewal.Parameters.AddWithValue(previousPeriodCount); AddJsonbParameter(renewal, JsonSerializer.Serialize(current)); renewal.Parameters.AddWithValue(actorId); renewal.Parameters.AddWithValue(request.Reason.Trim()); renewal.Parameters.AddWithValue(nextStatus == "Scheduled" ? "Scheduled" : "Applied"); await renewal.ExecuteNonQueryAsync(cancellationToken); }
        if (applyNow)
        {
            var grants = await LoadSubscriptionGrantsAsync(connection, transaction, subscriptionId, cancellationToken);
            await IssueSnapshotAsync(connection, transaction, new(current.TenantId), grants, request.ValidUntil, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken); return current;
    }

    public async Task<ControlPlaneSubscription> AmendSubscriptionAsync(Guid actorId, Guid subscriptionId, AmendControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.ExpectedVersion < 1 || request.PlanVersion < 1 || request.AgreedAmount < 0 || request.CurrencyCode.Length != 3 || request.CurrencyCode.Any(character => !char.IsAsciiLetter(character)) || request.PeriodUnit is not ("Day" or "Month" or "Year") || request.PeriodCount is < 1 or > 120 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500) throw new ControlPlaneCommercialException("control_plane.subscription_amendment_invalid");
        EnsureSigningReady(); var grants = await RequirePublishedPlanAsync(request.PlanId, request.PlanVersion, cancellationToken);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var current = await LoadSubscriptionForUpdateAsync(connection, transaction, subscriptionId, cancellationToken) ?? throw new ControlPlaneCommercialException("control_plane.subscription_not_found");
        if (current.Version != request.ExpectedVersion || current.Status is "Ended" or "Expired") throw new ControlPlaneCommercialException("control_plane.subscription_amendment_conflict", true);
        var priorGrants = await LoadSubscriptionGrantsAsync(connection, transaction, subscriptionId, cancellationToken);
        await using (var history = new NpgsqlCommand("insert into platform.control_plane_subscription_amendment(id,subscription_id,previous_version,plan_id,plan_version,agreed_amount,currency_code,previous_agreement,actor_identity_id,reason) select $1,$2,$3,$4,$5,$6,$7,jsonb_build_object('agreement',s.agreement_snapshot,'grants',$8::jsonb),$9,$10 from platform.control_plane_subscription s where s.id=$2", connection, transaction))
        { history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(subscriptionId); history.Parameters.AddWithValue(current.Version); history.Parameters.AddWithValue(current.PlanId); history.Parameters.AddWithValue(current.PlanVersion); history.Parameters.AddWithValue(current.AgreedAmount); history.Parameters.AddWithValue(current.CurrencyCode); AddJsonbParameter(history, JsonSerializer.Serialize(priorGrants)); history.Parameters.AddWithValue(actorId); history.Parameters.AddWithValue(request.Reason.Trim()); if (await history.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCommercialException("control_plane.subscription_amendment_conflict", true); }
        await using (var update = new NpgsqlCommand("update platform.control_plane_subscription set plan_id=$3,plan_version=$4,agreed_amount=$5,currency_code=$6,period_unit=$7,period_count=$8,agreement_snapshot=agreement_snapshot || jsonb_build_object('amendment',jsonb_build_object('planId',$3,'planVersion',$4,'agreedAmount',$5,'currencyCode',$6,'periodUnit',$7,'periodCount',$8)),version=version+1 where id=$1 and version=$2", connection, transaction))
        { update.Parameters.AddWithValue(subscriptionId); update.Parameters.AddWithValue(request.ExpectedVersion); update.Parameters.AddWithValue(request.PlanId); update.Parameters.AddWithValue(request.PlanVersion); update.Parameters.AddWithValue(request.AgreedAmount); update.Parameters.AddWithValue(request.CurrencyCode.ToUpperInvariant()); update.Parameters.AddWithValue(request.PeriodUnit); update.Parameters.AddWithValue(request.PeriodCount); if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCommercialException("control_plane.subscription_amendment_conflict", true); }
        await using (var clear = new NpgsqlCommand("delete from platform.control_plane_subscription_grant where subscription_id=$1", connection, transaction)) { clear.Parameters.AddWithValue(subscriptionId); await clear.ExecuteNonQueryAsync(cancellationToken); }
        await CopyGrantsAsync(connection, transaction, "subscription", subscriptionId, grants, cancellationToken);
        var updated = current with { PlanId = request.PlanId, PlanVersion = request.PlanVersion, AgreedAmount = request.AgreedAmount, CurrencyCode = request.CurrencyCode.ToUpperInvariant(), Version = current.Version + 1 };
        if (updated.Status == "Active") await IssueSnapshotAsync(connection, transaction, new(updated.TenantId), grants, updated.ValidUntil, cancellationToken);
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_subscription_audit(id,subscription_id,actor_identity_id,action,reason,created_at) values($1,$2,$3,'Amended',$4,$5)", connection, transaction)) { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(subscriptionId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(request.Reason.Trim()); audit.Parameters.AddWithValue(clock.GetUtcNow()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken); return updated;
    }

    private static void ValidateCommercialTerms(Guid actorId, DateTimeOffset startsAt, DateTimeOffset validUntil, decimal amount, string currency, string periodUnit, int periodCount, string idempotencyKey, string reason)
    { if (actorId == Guid.Empty || validUntil <= startsAt || amount < 0 || string.IsNullOrWhiteSpace(currency) || currency.Length != 3 || currency.Any(character => !char.IsAsciiLetter(character)) || periodUnit is not ("Day" or "Month" or "Year") || periodCount is < 1 or > 120 || string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length is < 8 or > 128 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500) throw new ControlPlaneCommercialException("control_plane.subscription_renewal_invalid"); }

    private static async Task<ControlPlaneSubscription?> LoadSubscriptionForUpdateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,status,version from platform.control_plane_subscription where id=$1 for update", connection, transaction); command.Parameters.AddWithValue(id); await using var reader = await command.ExecuteReaderAsync(cancellationToken); return await reader.ReadAsync(cancellationToken) ? ReadSubscription(id, reader) : null; }

    private static ControlPlaneSubscription ReadSubscription(Guid id, NpgsqlDataReader reader) => new(id,reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetInt32(3),reader.GetFieldValue<DateTimeOffset>(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetDecimal(6),reader.GetString(7).Trim(),reader.GetString(8),reader.GetInt64(9));

    private async Task<ControlPlaneTrial> IssueAsync(Guid actorId, Guid customerId, Guid tenantId, Guid planId, int planVersion, DateTimeOffset startsAt, DateTimeOffset expiresAt, IReadOnlyList<ControlPlaneGrant>? overrides, string key, CancellationToken cancellationToken)
    {
        ValidateIdentity(actorId, customerId, tenantId, startsAt, expiresAt, key); EnsureSigningReady();
        var publishedGrants = await RequirePublishedPlanAsync(planId, planVersion, cancellationToken);
        var grants = overrides is { Count: > 0 } ? ValidateEntitlementGrants(overrides) : publishedGrants;
        var id = DeterministicId("trial", tenantId, key);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockIdempotencyAsync(connection, transaction, $"trial:{tenantId:D}:{key}", cancellationToken);
        // All first commercial links to a tenant share one lock, including direct sale
        // and trial conversion, so two different customers cannot both become its owner.
        await LockIdempotencyAsync(connection, transaction, $"subscription-tenant:{tenantId:D}", cancellationToken);
        await ValidateCustomerTenantAsync(connection, transaction, customerId, tenantId, cancellationToken);
        var requestHash = RequestHash($"{customerId}|{tenantId}|{planId}|{planVersion}|{startsAt:O}|{expiresAt:O}|{JsonSerializer.Serialize(grants)}");
        await using (var prior = new NpgsqlCommand("select id,customer_id,tenant_id,plan_id,plan_version,starts_at,expires_at,status,version,request_hash from platform.control_plane_trial where tenant_id=$1 and idempotency_key=$2 for update", connection, transaction))
        {
            prior.Parameters.AddWithValue(tenantId); prior.Parameters.AddWithValue(key); await using var reader = await prior.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken)) { var existing = ReadTrial(reader); var previousHash = reader.GetString(9); await reader.DisposeAsync(); if (!string.Equals(previousHash, requestHash, StringComparison.Ordinal)) throw new ControlPlaneCommercialException("control_plane.idempotency_conflict", true); await transaction.CommitAsync(cancellationToken); return existing; }
        }
        await using (var insert = new NpgsqlCommand("insert into platform.control_plane_trial(id,customer_id,tenant_id,plan_id,plan_version,starts_at,expires_at,status,idempotency_key,request_hash,created_by) values($1,$2,$3,$4,$5,$6,$7,case when $6<=now() then 'Active' else 'Scheduled' end,$8,$9,$10)", connection, transaction))
        { insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(customerId); insert.Parameters.AddWithValue(tenantId); insert.Parameters.AddWithValue(planId); insert.Parameters.AddWithValue(planVersion); insert.Parameters.AddWithValue(startsAt); insert.Parameters.AddWithValue(expiresAt); insert.Parameters.AddWithValue(key); insert.Parameters.AddWithValue(requestHash); insert.Parameters.AddWithValue(actorId); await insert.ExecuteNonQueryAsync(cancellationToken); }
        await CopyGrantsAsync(connection, transaction, "trial", id, grants, cancellationToken);
        if (startsAt <= clock.GetUtcNow()) await IssueSnapshotAsync(connection, transaction, new TenantId(tenantId), grants, expiresAt, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(id, customerId, tenantId, planId, planVersion, startsAt, expiresAt, startsAt <= clock.GetUtcNow() ? "Active" : "Scheduled", 1);
    }

    private async Task IssueSnapshotAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, IReadOnlyList<ControlPlaneGrant> grants, DateTimeOffset validUntil, CancellationToken cancellationToken)
    {
        await using (var setTenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        { setTenant.Parameters.AddWithValue(tenant.Value.ToString("D")); await setTenant.ExecuteNonQueryAsync(cancellationToken); }
        await LockIdempotencyAsync(connection, transaction, $"entitlement-snapshot:{tenant.Value:D}", cancellationToken);
        await using var next = new NpgsqlCommand("select coalesce(max(snapshot_version),0)+1 from platform.entitlement_snapshot where tenant_id=$1", connection, transaction);
        next.Parameters.AddWithValue(tenant.Value); var version = Convert.ToInt64(await next.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        var now = clock.GetUtcNow();
        await using (var timestampRoundTrip = new NpgsqlCommand("select $1::timestamptz,$2::timestamptz", connection, transaction))
        {
            timestampRoundTrip.Parameters.AddWithValue(now);
            timestampRoundTrip.Parameters.AddWithValue(validUntil);
            await using var timestampReader = await timestampRoundTrip.ExecuteReaderAsync(cancellationToken);
            if (!await timestampReader.ReadAsync(cancellationToken)) throw new ControlPlaneCommercialException("control_plane.entitlement_timestamp_unavailable");
            now = timestampReader.GetFieldValue<DateTimeOffset>(0);
            validUntil = timestampReader.GetFieldValue<DateTimeOffset>(1);
        }
        var modules = grants.Where(grant => grant.Type == "Module").Select(grant => grant.Key).ToHashSet(StringComparer.Ordinal); var features = grants.Where(grant => grant.Type == "Feature").Select(grant => grant.Key).ToHashSet(StringComparer.Ordinal); var limits = grants.Where(grant => grant.Type == "Limit").ToDictionary(grant => grant.Key, grant => grant.Limit!.Value, StringComparer.Ordinal);
        var canonical = JsonSerializer.Serialize(new { tenant = tenant.Value, snapshot = version, issued = now, valid = validUntil, modules = modules.OrderBy(value => value, StringComparer.Ordinal), features = features.OrderBy(value => value, StringComparer.Ordinal), limits = limits.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) });
        var signature = Convert.ToBase64String(HMACSHA256.HashData(signingKey!, Encoding.UTF8.GetBytes(canonical)));
        await using var insert = new NpgsqlCommand("insert into platform.entitlement_snapshot(tenant_id,snapshot_version,issued_at,valid_until,key_id,modules,features,limits,scopes,signature) values($1,$2,$3,$4,$5,$6::jsonb,$7::jsonb,$8::jsonb,$9::jsonb,$10)", connection, transaction);
        insert.Parameters.AddWithValue(tenant.Value); insert.Parameters.AddWithValue(version); insert.Parameters.AddWithValue(now); insert.Parameters.AddWithValue(validUntil); insert.Parameters.AddWithValue(keyId); AddJsonbParameter(insert, JsonSerializer.Serialize(modules.Order(StringComparer.Ordinal))); AddJsonbParameter(insert, JsonSerializer.Serialize(features.Order(StringComparer.Ordinal))); AddJsonbParameter(insert, JsonSerializer.Serialize(limits)); AddJsonbParameter(insert, "{}"); insert.Parameters.AddWithValue(signature); await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ControlPlaneGrant>> RequirePublishedPlanAsync(Guid planId, int version, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var check = new NpgsqlCommand("select exists(select 1 from platform.control_plane_plan_version where plan_id=$1 and version=$2 and status='Published')", connection, transaction))
        { check.Parameters.AddWithValue(planId); check.Parameters.AddWithValue(version); if (!(bool)(await check.ExecuteScalarAsync(cancellationToken) ?? false)) throw new ControlPlaneCommercialException("control_plane.plan_version_unavailable"); }
        var grants = await LoadPlanVersionGrantsAsync(connection, transaction, planId, version, cancellationToken); await transaction.CommitAsync(cancellationToken); return grants;
    }

    private static async Task<Dictionary<Guid, IReadOnlyList<ControlPlaneGrant>>> LoadBatchPlanGrantsAsync(NpgsqlConnection connection, Guid[] planIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, List<ControlPlaneGrant>>();
        await using var command = new NpgsqlCommand("select plan_id,grant_type,grant_key,limit_value from platform.control_plane_plan_grant where plan_id=any($1::uuid[]) order by plan_id,grant_type,grant_key", connection);
        command.Parameters.AddWithValue(planIds);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            if (!map.TryGetValue(id, out var list)) { list = []; map[id] = list; }
            list.Add(new(reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetInt64(3)));
        }
        return map.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<ControlPlaneGrant>)kvp.Value);
    }

    private static async Task<List<ControlPlaneGrant>> LoadPlanGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid planId, CancellationToken cancellationToken) => await LoadGrantsAsync(connection, transaction, "select grant_type,grant_key,limit_value from platform.control_plane_plan_grant where plan_id=$1 order by grant_type,grant_key", planId, null, cancellationToken);
    private static async Task<List<ControlPlaneGrant>> LoadTrialGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid trialId, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select grant_type,grant_key,limit_value from platform.control_plane_trial_grant where trial_id=$1 order by grant_type,grant_key", connection, transaction); command.Parameters.AddWithValue(trialId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); var result = new List<ControlPlaneGrant>(); while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetString(0),reader.GetString(1),reader.IsDBNull(2) ? null : reader.GetInt64(2))); return result; }
    private static async Task<List<ControlPlaneGrant>> LoadSubscriptionGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid subscriptionId, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select grant_type,grant_key,limit_value from platform.control_plane_subscription_grant where subscription_id=$1 order by grant_type,grant_key", connection, transaction); command.Parameters.AddWithValue(subscriptionId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); var result = new List<ControlPlaneGrant>(); while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetString(0),reader.GetString(1),reader.IsDBNull(2) ? null : reader.GetInt64(2))); return result; }
    private static async Task<IReadOnlyList<ControlPlaneGrant>> LoadPlanVersionGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid planId, int version, CancellationToken cancellationToken) => await LoadGrantsAsync(connection, transaction, "select grant_type,grant_key,limit_value from platform.control_plane_plan_version_grant where plan_id=$1 and plan_version=$2 order by grant_type,grant_key", planId, version, cancellationToken);
    private static async Task<List<ControlPlaneGrant>> LoadGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Guid planId, int? version, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand(sql, connection, transaction); command.Parameters.AddWithValue(planId); if (version is not null) command.Parameters.AddWithValue(version.Value); await using var reader = await command.ExecuteReaderAsync(cancellationToken); var result = new List<ControlPlaneGrant>(); while (await reader.ReadAsync(cancellationToken)) result.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt64(2))); return result; }

    private static async Task CopyGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string kind, Guid id, IReadOnlyList<ControlPlaneGrant> grants, CancellationToken cancellationToken)
    { foreach (var grant in grants) { var table = kind == "trial" ? "control_plane_trial_grant" : "control_plane_subscription_grant"; var fk = kind == "trial" ? "trial_id" : "subscription_id"; await using var insert = new NpgsqlCommand($"insert into platform.{table}({fk},grant_type,grant_key,limit_value) values($1,$2,$3,$4)", connection, transaction); insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(grant.Type); insert.Parameters.AddWithValue(grant.Key); insert.Parameters.AddWithValue((object?)grant.Limit ?? DBNull.Value); await insert.ExecuteNonQueryAsync(cancellationToken); } }
    private static async Task ValidateCustomerTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid customerId, Guid tenantId, CancellationToken cancellationToken)
    {
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(tenantId.ToString());
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }
        await using var check = new NpgsqlCommand("select exists(select 1 from platform.control_plane_customer c join platform.tenant t on t.id=$2 where c.id=$1 and c.status in ('Prospect','Customer','FormerCustomer') and t.status in ('Provisioning','Active') and not exists(select 1 from platform.control_plane_provisioning p where p.tenant_id=t.id and p.customer_id is not null and p.customer_id<>c.id) and not exists(select 1 from platform.control_plane_trial r where r.tenant_id=t.id and r.customer_id<>c.id) and not exists(select 1 from platform.control_plane_subscription s where s.tenant_id=t.id and s.customer_id<>c.id))", connection, transaction);
        check.Parameters.AddWithValue(customerId);
        check.Parameters.AddWithValue(tenantId);
        if (!(bool)(await check.ExecuteScalarAsync(cancellationToken) ?? false)) throw new ControlPlaneCommercialException("control_plane.customer_tenant_invalid");
    }
    private static void AddJsonbParameter(NpgsqlCommand command, string value) => command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb, Value = value });
    private static async Task<(ControlPlaneSubscription? Item, string? RequestHash)?> FindSubscriptionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, string key, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select id,customer_id,tenant_id,plan_id,plan_version,starts_at,valid_until,agreed_amount,currency_code,status,version,request_hash from platform.control_plane_subscription where tenant_id=$1 and idempotency_key=$2 for update", connection, transaction); command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(key); await using var reader = await command.ExecuteReaderAsync(cancellationToken); return await reader.ReadAsync(cancellationToken) ? (new(reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetGuid(3),reader.GetInt32(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetFieldValue<DateTimeOffset>(6),reader.GetDecimal(7),reader.GetString(8),reader.GetString(9),reader.GetInt64(10)), reader.GetString(11)) : null; }
    private static ControlPlaneTrial ReadTrial(NpgsqlDataReader reader) => new(reader.GetGuid(0),reader.GetGuid(1),reader.GetGuid(2),reader.GetGuid(3),reader.GetInt32(4),reader.GetFieldValue<DateTimeOffset>(5),reader.GetFieldValue<DateTimeOffset>(6),reader.GetString(7),reader.GetInt64(8));
    private static async Task EnsureNoCurrentSubscriptionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select exists(select 1 from platform.control_plane_subscription where tenant_id=$1 and status in ('Scheduled','Active','Suspended'))", connection, transaction); command.Parameters.AddWithValue(tenantId); if ((bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false)) throw new ControlPlaneCommercialException("control_plane.subscription_already_current", true); }
    private static async Task LockIdempotencyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string key, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction); command.Parameters.AddWithValue(key); await command.ExecuteNonQueryAsync(cancellationToken); }
    private static void ValidateIdentity(Guid actor, Guid customer, Guid tenant, DateTimeOffset start, DateTimeOffset end, string key)
    { if (actor == Guid.Empty || customer == Guid.Empty || tenant == Guid.Empty || end <= start || string.IsNullOrWhiteSpace(key) || key.Length is < 8 or > 128 || key.Any(char.IsControl)) throw new ControlPlaneCommercialException("control_plane.contract_request_invalid"); }
    private void EnsureSigningReady() { if (signingKey is not { Length: >= 32 }) throw new ControlPlaneCommercialException("control_plane.entitlement_signing_unavailable"); }
    private static byte[]? DecodeKey(string? key, bool development)
    {
        if (string.IsNullOrWhiteSpace(key)) return development ? Encoding.UTF8.GetBytes(DevelopmentEntitlementSigning.SigningKey) : null;
        if (development) return Encoding.UTF8.GetBytes(key.Trim());
        try { return key.Length == 64 && key.All(Uri.IsHexDigit) ? Convert.FromHexString(key) : null; } catch (FormatException) { return null; }
    }
    private static Guid DeterministicId(string kind, Guid tenant, string key) { var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"control-plane:{kind}:{tenant:D}:{key}"))[..16]; bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50); bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80); return new Guid(bytes); }
    private static string RequestHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private void ValidatePlan(Guid actor, SaveControlPlanePlanRequest request)
    {
        if (actor == Guid.Empty || request.ExpectedVersion < 0 || string.IsNullOrWhiteSpace(request.Code) || request.Code.Length is < 2 or > 64 || request.Code.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')) || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 160 || request.NameAr is not null && request.NameAr.Trim().Length is < 2 or > 160 || request.DescriptionEn?.Length > 2000 || request.DescriptionAr?.Length > 2000 || request.DisplayOrder < 0 || request.Visibility is not ("Public" or "Private") || request.Price < 0 || string.IsNullOrWhiteSpace(request.CurrencyCode) || request.CurrencyCode.Length != 3 || request.CurrencyCode.Any(character => !char.IsAsciiLetter(character)) || request.PeriodUnit is not ("Day" or "Month" or "Year") || request.PeriodCount is < 1 or > 120 || request.Grants is null || request.Grants.Count == 0) throw new ControlPlaneCommercialException("control_plane.plan_request_invalid");
        _ = ValidateEntitlementGrants(request.Grants);
    }

    private List<ControlPlaneGrant> ValidateEntitlementGrants(IReadOnlyList<ControlPlaneGrant> requested)
    {
        var grants = ValidateGrants(requested);
        if (moduleRegistry is null) return grants;
        var modules = grants.Where(grant => grant.Type == "Module").Select(grant => grant.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var moduleId in modules)
        {
            Core.Modules.ModuleManifest manifest;
            try { manifest = moduleRegistry.Find(moduleId); } catch (KeyNotFoundException) { throw new ControlPlaneCommercialException("control_plane.plan_module_unknown"); }
            if (!manifest.Purchasable || manifest.Scope != "tenant") throw new ControlPlaneCommercialException("control_plane.plan_module_not_purchasable");
            if (moduleRegistry.GetHardDependencies(moduleId).Any(dependency => moduleRegistry.Find(dependency).Purchasable && !modules.Contains(dependency))) throw new ControlPlaneCommercialException("control_plane.plan_dependency_missing");
        }
        return grants;
    }
    private static List<ControlPlaneGrant> ValidateGrants(IReadOnlyList<ControlPlaneGrant> grants)
    {
        if (grants.Count is < 1 or > 500 || grants.Any(grant => grant is null || string.IsNullOrWhiteSpace(grant.Type) || string.IsNullOrWhiteSpace(grant.Key))) throw new ControlPlaneCommercialException("control_plane.grants_invalid");
        var allowed = new[] { "Module", "Feature", "Limit" };
        var result = grants.Select(grant => new ControlPlaneGrant(grant.Type, grant.Key.Trim(), grant.Limit)).ToList();
        if (result.Any(grant => !allowed.Contains(grant.Type, StringComparer.Ordinal) || grant.Key.Length is < 1 or > 160 || (grant.Type == "Limit" ? grant.Limit is null or < 0 : grant.Limit is not null)) || result.Select(grant => $"{grant.Type}:{grant.Key}").Distinct(StringComparer.Ordinal).Count() != result.Count) throw new ControlPlaneCommercialException("control_plane.grants_invalid");
        if (result.Any(grant => grant.Type == "Limit" && grant.Key != "users")) throw new ControlPlaneCommercialException("control_plane.limit_not_supported");
        return result;
    }
}

public sealed class UnavailableControlPlaneCommercialService : IControlPlaneCommercialService
{
    private static ControlPlaneCommercialException Error() => new("control_plane.commercial_unavailable");
    public Task<IReadOnlyList<ControlPlanePlan>> ListPlansAsync(bool includePrivate, CancellationToken cancellationToken = default) => throw Error();
    public Task<IReadOnlyList<ControlPlanePlan>> ListAdminPlansAsync(bool? active, string? visibility, bool? publishedOnly, string? search, int page, int pageSize, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlanePlan?> LoadPlanAsync(Guid planId, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlanePlanVersion?> LoadPlanVersionAsync(Guid planId, int version, CancellationToken cancellationToken = default) => throw Error();
    public Task<IReadOnlyList<ControlPlaneTrial>> ListTrialsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTrialSettings?> LoadTrialSettingsAsync(CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTrialSettings> SetTrialSettingsAsync(Guid actorId, SetControlPlaneTrialSettingsRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTrial> ExtendTrialAsync(Guid actorId, Guid trialId, ExtendControlPlaneTrialRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTrial> EndTrialAsync(Guid actorId, Guid trialId, EndControlPlaneTrialRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription> ConvertTrialAsync(Guid actorId, Guid trialId, ConvertControlPlaneTrialRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<IReadOnlyList<ControlPlaneSubscription>> ListSubscriptionsAsync(string? status, Guid? customerId, int page, int pageSize, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription?> GetSubscriptionAsync(Guid subscriptionId, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTenantCommercialSummary?> LoadTenantSummaryAsync(Guid tenantId, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlanePlan> SavePlanAsync(Guid actorId, Guid? planId, SaveControlPlanePlanRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlanePlanVersion> PublishPlanAsync(Guid actorId, Guid planId, long expectedVersion, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneTrial> IssueTrialAsync(Guid actorId, IssueControlPlaneTrialRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription> IssueSubscriptionAsync(Guid actorId, IssueControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription> TransitionSubscriptionAsync(Guid actorId, Guid subscriptionId, long expectedVersion, string targetStatus, string reason, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription> RenewSubscriptionAsync(Guid actorId, Guid subscriptionId, RenewControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneSubscription> AmendSubscriptionAsync(Guid actorId, Guid subscriptionId, AmendControlPlaneSubscriptionRequest request, CancellationToken cancellationToken = default) => throw Error();
}
