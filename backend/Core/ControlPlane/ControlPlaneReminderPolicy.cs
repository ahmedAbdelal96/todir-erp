using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneReminderPolicy(int[] ReminderDaysBeforeDue, IReadOnlyList<Guid> RecipientOperatorIds, long Version, Guid ChangedBy, DateTimeOffset ChangedAt);
public sealed record SetControlPlaneReminderPolicyRequest(long ExpectedVersion, int[] ReminderDaysBeforeDue, Guid[] RecipientOperatorIds, string Reason);

public interface IControlPlaneReminderPolicy
{
    Task<ControlPlaneReminderPolicy?> LoadAsync(CancellationToken cancellationToken = default);
    Task<ControlPlaneReminderPolicy> SaveAsync(Guid actorId, SetControlPlaneReminderPolicyRequest request, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneReminderPolicy(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneReminderPolicy
{
    public async Task<ControlPlaneReminderPolicy?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select reminder_days_before_due,recipient_operator_ids,version,changed_by,changed_at from platform.control_plane_collection_reminder_policy where singleton", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new(reader.GetFieldValue<int[]>(0), reader.GetFieldValue<Guid[]>(1), reader.GetInt64(2), reader.GetGuid(3), reader.GetFieldValue<DateTimeOffset>(4))
            : null;
    }

    public async Task<ControlPlaneReminderPolicy> SaveAsync(Guid actorId, SetControlPlaneReminderPolicyRequest request, CancellationToken cancellationToken = default)
    {
        var days = request.ReminderDaysBeforeDue?.Distinct().Order().ToArray() ?? [];
        var recipients = request.RecipientOperatorIds?.Distinct().Order().ToArray() ?? [];
        if (actorId == Guid.Empty || request.ExpectedVersion < 0 || days.Length is < 1 or > 10 || days.Any(day => day is < 0 or > 365) || recipients.Length > 100 || recipients.Any(id => id == Guid.Empty) || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new ControlPlaneCollectionException("control_plane.reminder_policy_invalid");
        var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (recipients.Length > 0)
        {
            await using var validate = new NpgsqlCommand("select count(distinct o.identity_id) from platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.identity_id=any($1::uuid[]) and o.status='Active' and p.permission_code in ('control_plane.collection.read','control_plane.operations.read','control_plane.customer.manage')", connection, transaction);
            validate.Parameters.AddWithValue(recipients);
            if (Convert.ToInt32(await validate.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) != recipients.Length) throw new ControlPlaneCollectionException("control_plane.reminder_recipient_invalid");
        }
        await using var command = new NpgsqlCommand("insert into platform.control_plane_collection_reminder_policy(singleton,reminder_days_before_due,recipient_operator_ids,version,changed_by,changed_at,reason) values(true,$1,$2,1,$3,$4,$5) on conflict(singleton) do update set reminder_days_before_due=excluded.reminder_days_before_due,recipient_operator_ids=excluded.recipient_operator_ids,version=platform.control_plane_collection_reminder_policy.version+1,changed_by=excluded.changed_by,changed_at=excluded.changed_at,reason=excluded.reason where platform.control_plane_collection_reminder_policy.version=$6 returning version", connection, transaction);
        command.Parameters.AddWithValue(days); command.Parameters.AddWithValue(recipients); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(now); command.Parameters.AddWithValue(request.Reason.Trim()); command.Parameters.AddWithValue(request.ExpectedVersion);
        if (await command.ExecuteScalarAsync(cancellationToken) is not long version) throw new ControlPlaneCollectionException("control_plane.reminder_policy_version_conflict", true);
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_collection_reminder_policy_audit(id,policy_version,actor_identity_id,reminder_days_before_due,recipient_operator_ids,reason,changed_at) values($1,$2,$3,$4,$5,$6,$7)", connection, transaction))
        { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(version); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(days); audit.Parameters.AddWithValue(recipients); audit.Parameters.AddWithValue(request.Reason.Trim()); audit.Parameters.AddWithValue(now); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken);
        return new(days, recipients, version, actorId, now);
    }
}

public sealed class UnavailableControlPlaneReminderPolicy : IControlPlaneReminderPolicy
{
    public Task<ControlPlaneReminderPolicy?> LoadAsync(CancellationToken cancellationToken = default) => throw new ControlPlaneCollectionException("control_plane.reminder_policy_unavailable");
    public Task<ControlPlaneReminderPolicy> SaveAsync(Guid actorId, SetControlPlaneReminderPolicyRequest request, CancellationToken cancellationToken = default) => throw new ControlPlaneCollectionException("control_plane.reminder_policy_unavailable");
}
