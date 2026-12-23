using Npgsql;
using Quartz;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Core.Entitlements;
using Core.ControlPlane;

namespace Worker;

/// <summary>Durably advances commercial validity states and creates one seller alert per expiring contract.</summary>
[DisallowConcurrentExecution]
public sealed class ControlPlaneExpiryJob(NpgsqlDataSource dataSource, ILogger<ControlPlaneExpiryJob> logger, IConfiguration configuration) : IJob
{
    private static readonly Action<ILogger, DateTimeOffset, Exception?> ScanCompleted = LoggerMessage.Define<DateTimeOffset>(LogLevel.Information, new EventId(7420, "ControlPlaneExpiryScanCompleted"), "Control Plane expiry scan completed at {ScannedAt}.");
    private static readonly Action<ILogger, Exception?> FailureStatusWriteFailed = LoggerMessage.Define(LogLevel.Error, new EventId(7421, "ControlPlaneExpiryStatusWriteFailed"), "Could not persist the Control Plane expiry job failure status.");
    public static readonly JobKey Key = new("control-plane-expiry", "control-plane");
    public static readonly TriggerKey Trigger = new("control-plane-expiry-daily", "control-plane");

    public async Task Execute(IJobExecutionContext context)
    {
        await RecordJobStartAsync(context.CancellationToken);
        try
        {
            await ExecuteCoreAsync(context);
            await RecordJobCompletionAsync(true, CancellationToken.None);
        }
        catch
        {
            try { await RecordJobCompletionAsync(false, CancellationToken.None); }
            catch (Exception statusException) { FailureStatusWriteFailed(logger, statusException); }
            throw;
        }
    }

    private async Task ExecuteCoreAsync(IJobExecutionContext context)
    {
        await using var connection = await dataSource.OpenConnectionAsync(context.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(context.CancellationToken);
        const string expireTrials = "with expired as (update platform.control_plane_trial set status='Expired',version=version+1 where status in ('Scheduled','Active') and expires_at<=now() returning id) insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,'TrialExpired',expired.id from expired cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.status='Active' and p.permission_code='control_plane.operations.read' on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        const string expireSubscriptions = "with expired as (update platform.control_plane_subscription set status='Expired',version=version+1 where status in ('Scheduled','Active','Suspended') and valid_until<=now() returning id) insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,'SubscriptionExpired',expired.id from expired cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.status='Active' and p.permission_code='control_plane.operations.read' on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        await ActivateScheduledTrialsAsync(connection, transaction, context.CancellationToken);
        await ActivateScheduledSubscriptionsAsync(connection, transaction, context.CancellationToken);
        await using (var command = new NpgsqlCommand(expireTrials, connection, transaction)) await command.ExecuteNonQueryAsync(context.CancellationToken);
        await ApplyScheduledRenewalsAsync(connection, transaction, context.CancellationToken);
        await using (var command = new NpgsqlCommand(expireSubscriptions, connection, transaction)) await command.ExecuteNonQueryAsync(context.CancellationToken);
        await using (var updateCollections = new NpgsqlCommand("update platform.control_plane_collection_installment set status='Overdue',version=version+1 where status in ('Due','PartiallyPaid') and due_at<now()", connection, transaction)) await updateCollections.ExecuteNonQueryAsync(context.CancellationToken);
        await CreateCollectionRemindersAsync(connection, transaction, context.CancellationToken);
        await CreateLifecycleRemindersAsync(connection, transaction, context.CancellationToken);
        await transaction.CommitAsync(context.CancellationToken);
        ScanCompleted(logger, DateTimeOffset.UtcNow, null);
    }

    private async Task RecordJobStartAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("insert into platform.control_plane_job_status(job_key,status,last_started_at) values('control-plane-expiry','Running',now()) on conflict(job_key) do update set status='Running',last_started_at=now(),version=platform.control_plane_job_status.version+1,updated_at=now()", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task RecordJobCompletionAsync(bool succeeded, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string success = "update platform.control_plane_job_status set status='Succeeded',last_completed_at=now(),last_succeeded_at=now(),consecutive_failures=0,last_failure_code=null,version=version+1,updated_at=now() where job_key='control-plane-expiry'";
        const string failure = "update platform.control_plane_job_status set status='Failed',last_completed_at=now(),consecutive_failures=consecutive_failures+1,last_failure_code='control_plane.expiry_job_failed',version=version+1,updated_at=now() where job_key='control-plane-expiry'";
        await using var command = new NpgsqlCommand(succeeded ? success : failure, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task ActivateScheduledTrialsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select id,tenant_id,expires_at from platform.control_plane_trial where status='Scheduled' and starts_at<=now() and expires_at>now() order by starts_at,id for update skip locked limit 100", connection, transaction);
        var rows = new List<(Guid Id, Guid Tenant, DateTimeOffset Ends)>(); await using (var reader = await command.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetFieldValue<DateTimeOffset>(2)));
        if (rows.Count == 0) return;
        var key = GetSigningKey(configuration);
        foreach (var row in rows)
        {
            var grants = await LoadGrantsAsync(connection, transaction, "select grant_type,grant_key,limit_value from platform.control_plane_trial_grant where trial_id=$1", row.Id, cancellationToken);
            await using var update = new NpgsqlCommand("update platform.control_plane_trial set status='Active',version=version+1 where id=$1 and status='Scheduled'", connection, transaction); update.Parameters.AddWithValue(row.Id); await update.ExecuteNonQueryAsync(cancellationToken);
            await IssueSnapshotAsync(connection, transaction, row.Tenant, grants, row.Ends, key, cancellationToken);
        }
    }

    private async Task ActivateScheduledSubscriptionsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select id,tenant_id,valid_until from platform.control_plane_subscription where status='Scheduled' and starts_at<=now() and valid_until>now() order by starts_at,id for update skip locked limit 100", connection, transaction);
        var rows = new List<(Guid Id, Guid Tenant, DateTimeOffset Ends)>(); await using (var reader = await command.ExecuteReaderAsync(cancellationToken)) while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetGuid(0),reader.GetGuid(1),reader.GetFieldValue<DateTimeOffset>(2)));
        if (rows.Count == 0) return;
        var key = GetSigningKey(configuration);
        foreach (var row in rows)
        {
            var grants = await LoadGrantsAsync(connection, transaction, "select grant_type,grant_key,limit_value from platform.control_plane_subscription_grant where subscription_id=$1", row.Id, cancellationToken);
            await using var update = new NpgsqlCommand("update platform.control_plane_subscription set status='Active',version=version+1 where id=$1 and status='Scheduled'", connection, transaction); update.Parameters.AddWithValue(row.Id); await update.ExecuteNonQueryAsync(cancellationToken);
            await IssueSnapshotAsync(connection, transaction, row.Tenant, grants, row.Ends, key, cancellationToken);
        }
    }

    private async Task ApplyScheduledRenewalsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select r.subscription_id,r.idempotency_key,r.starts_at,r.valid_until,r.agreed_amount,r.currency_code,r.period_unit,r.period_count,s.tenant_id,s.status,(r.valid_until>now()) from platform.control_plane_subscription_renewal r join platform.control_plane_subscription s on s.id=r.subscription_id where r.status='Scheduled' and r.starts_at<=now() and s.status in ('Active','Expired','Suspended') order by r.starts_at,r.subscription_id for update of r,s skip locked limit 100", connection, transaction);
        var rows = new List<(Guid Subscription, string Key, DateTimeOffset Starts, DateTimeOffset Ends, decimal Amount, string Currency, string Unit, int Count, Guid Tenant, string Status, bool IsValid)>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetDecimal(4), reader.GetString(5).Trim(), reader.GetString(6), reader.GetInt32(7), reader.GetGuid(8), reader.GetString(9), reader.GetBoolean(10)));
        if (rows.Count == 0) return;
        var key = GetSigningKey(configuration);
        foreach (var row in rows)
        {
            var status = row.Status == "Suspended" ? "Suspended" : row.IsValid ? "Active" : "Expired";
            await using (var update = new NpgsqlCommand("update platform.control_plane_subscription set starts_at=$2,valid_until=$3,agreed_amount=$4,currency_code=$5,period_unit=$6,period_count=$7,status=$8,agreement_snapshot=agreement_snapshot || jsonb_build_object('renewal',jsonb_build_object('startsAt',$2,'validUntil',$3,'agreedAmount',$4,'currencyCode',$5,'periodUnit',$6,'periodCount',$7)),version=version+1 where id=$1", connection, transaction))
            { update.Parameters.AddWithValue(row.Subscription); update.Parameters.AddWithValue(row.Starts); update.Parameters.AddWithValue(row.Ends); update.Parameters.AddWithValue(row.Amount); update.Parameters.AddWithValue(row.Currency); update.Parameters.AddWithValue(row.Unit); update.Parameters.AddWithValue(row.Count); update.Parameters.AddWithValue(status); await update.ExecuteNonQueryAsync(cancellationToken); }
            await using (var applied = new NpgsqlCommand("update platform.control_plane_subscription_renewal set status='Applied' where subscription_id=$1 and idempotency_key=$2 and status='Scheduled'", connection, transaction))
            { applied.Parameters.AddWithValue(row.Subscription); applied.Parameters.AddWithValue(row.Key); await applied.ExecuteNonQueryAsync(cancellationToken); }
            if (status == "Active")
            {
                var grants = await LoadGrantsAsync(connection, transaction, "select grant_type,grant_key,limit_value from platform.control_plane_subscription_grant where subscription_id=$1", row.Subscription, cancellationToken);
                await IssueSnapshotAsync(connection, transaction, row.Tenant, grants, row.Ends, key, cancellationToken);
            }
        }
    }

    private static async Task CreateCollectionRemindersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        int[] days = [0]; Guid[] recipients = [];
        await using (var policy = new NpgsqlCommand("select reminder_days_before_due,recipient_operator_ids from platform.control_plane_collection_reminder_policy where singleton", connection, transaction))
        { await using var reader = await policy.ExecuteReaderAsync(cancellationToken); if (await reader.ReadAsync(cancellationToken)) { days = reader.GetFieldValue<int[]>(0); recipients = reader.GetFieldValue<Guid[]>(1); } }
        const string sql = "insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,$1,i.id from platform.control_plane_collection_installment i cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where i.status in ('Due','PartiallyPaid','Overdue') and (($2=0 and i.due_at::date<=current_date) or i.due_at::date between current_date and current_date+$2) and i.paid_amount<i.amount and o.status='Active' and p.permission_code='control_plane.collection.read' and (cardinality($3::uuid[])=0 or o.identity_id=any($3::uuid[])) on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        foreach (var day in days)
        {
            await using var insert = new NpgsqlCommand(sql, connection, transaction);
            insert.Parameters.AddWithValue($"CollectionReminder:{day}"); insert.Parameters.AddWithValue(day); insert.Parameters.AddWithValue(recipients);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task CreateLifecycleRemindersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        int[] days = [0]; Guid[] recipients = [];
        await using (var policy = new NpgsqlCommand("select reminder_days_before_due,recipient_operator_ids from platform.control_plane_collection_reminder_policy where singleton", connection, transaction))
        { await using var reader = await policy.ExecuteReaderAsync(cancellationToken); if (await reader.ReadAsync(cancellationToken)) { days = reader.GetFieldValue<int[]>(0); recipients = reader.GetFieldValue<Guid[]>(1); } }

        const string trials = "insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,$1,t.id from platform.control_plane_trial t cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where t.status in ('Scheduled','Active') and (($2=0 and t.expires_at::date<=current_date) or t.expires_at::date=current_date+$2) and o.status='Active' and p.permission_code='control_plane.operations.read' and (cardinality($3::uuid[])=0 or o.identity_id=any($3::uuid[])) on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        const string subscriptions = "insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,$1,s.id from platform.control_plane_subscription s cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where s.status in ('Scheduled','Active') and (($2=0 and s.valid_until::date<=current_date) or s.valid_until::date=current_date+$2) and o.status='Active' and p.permission_code='control_plane.operations.read' and (cardinality($3::uuid[])=0 or o.identity_id=any($3::uuid[])) on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        const string followUps = "insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,$1,a.id from platform.control_plane_customer_activity a cross join platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where a.activity_type='FollowUpScheduled' and a.follow_up_at is not null and (($2=0 and a.follow_up_at::date<=current_date) or a.follow_up_at::date=current_date+$2) and o.status='Active' and p.permission_code='control_plane.customer.manage' and (cardinality($3::uuid[])=0 or o.identity_id=any($3::uuid[])) on conflict (operator_identity_id,alert_type,subject_id) do nothing";
        foreach (var day in days)
        {
            await InsertAsync(trials, $"TrialExpiring:{day}", day);
            await InsertAsync(subscriptions, $"SubscriptionExpiring:{day}", day);
            await InsertAsync(followUps, $"FollowUpReminder:{day}", day);
        }

        async Task InsertAsync(string sql, string alertType, int day)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(alertType); command.Parameters.AddWithValue(day); command.Parameters.AddWithValue(recipients);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<List<ControlPlaneGrant>> LoadGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Guid contractId, CancellationToken cancellationToken)
    { await using var command = new NpgsqlCommand(sql, connection, transaction); command.Parameters.AddWithValue(contractId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); var grants = new List<ControlPlaneGrant>(); while (await reader.ReadAsync(cancellationToken)) grants.Add(new(reader.GetString(0),reader.GetString(1),reader.IsDBNull(2)?null:reader.GetInt64(2))); return grants; }

    private static async Task IssueSnapshotAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, IReadOnlyList<ControlPlaneGrant> grants, DateTimeOffset validUntil, byte[] signingKey, CancellationToken cancellationToken)
    {
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction)) { context.Parameters.AddWithValue(tenantId.ToString("D")); await context.ExecuteNonQueryAsync(cancellationToken); }
        await using (var lockTenant = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction)) { lockTenant.Parameters.AddWithValue($"entitlement-snapshot:{tenantId:D}"); await lockTenant.ExecuteNonQueryAsync(cancellationToken); }
        await using var next = new NpgsqlCommand("select coalesce(max(snapshot_version),0)+1 from platform.entitlement_snapshot where tenant_id=$1", connection, transaction); next.Parameters.AddWithValue(tenantId); var version = Convert.ToInt64(await next.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        var issuedAt = DateTimeOffset.UtcNow; var modules = grants.Where(item => item.Type == "Module").Select(item => item.Key).ToHashSet(StringComparer.Ordinal); var features = grants.Where(item => item.Type == "Feature").Select(item => item.Key).ToHashSet(StringComparer.Ordinal); var limits = grants.Where(item => item.Type == "Limit").ToDictionary(item => item.Key, item => item.Limit!.Value, StringComparer.Ordinal);
        var canonical = JsonSerializer.Serialize(new { tenant = tenantId, snapshot = version, issued = issuedAt, valid = validUntil, modules = modules.OrderBy(value => value, StringComparer.Ordinal), features = features.OrderBy(value => value, StringComparer.Ordinal), limits = limits.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) });
        var signature = Convert.ToBase64String(HMACSHA256.HashData(signingKey, Encoding.UTF8.GetBytes(canonical)));
        await using var insert = new NpgsqlCommand("insert into platform.entitlement_snapshot(tenant_id,snapshot_version,issued_at,valid_until,key_id,modules,features,limits,scopes,signature) values($1,$2,$3,$4,'current',$5::jsonb,$6::jsonb,$7::jsonb,'{}'::jsonb,$8)", connection, transaction);
        insert.Parameters.AddWithValue(tenantId); insert.Parameters.AddWithValue(version); insert.Parameters.AddWithValue(issuedAt); insert.Parameters.AddWithValue(validUntil);
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(modules.Order(StringComparer.Ordinal)) });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(features.Order(StringComparer.Ordinal)) });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(limits) });
        insert.Parameters.AddWithValue(signature); await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    private static byte[] GetSigningKey(IConfiguration configuration)
    {
        var value = configuration["TODIR_ENTITLEMENT_HMAC_KEY"]?.Trim();
        var environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"];
        if (string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase)) return Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(value) ? DevelopmentEntitlementSigning.SigningKey : value);
        if (value is null || value.Length != 64 || value.Any(character => !Uri.IsHexDigit(character))) throw new InvalidOperationException("platform.entitlement_hmac_key_invalid");
        return Convert.FromHexString(value);
    }
}
