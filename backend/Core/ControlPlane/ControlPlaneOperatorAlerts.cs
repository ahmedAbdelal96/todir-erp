using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneOperatorAlert(Guid Id, string Type, Guid SubjectId, string MessageKey, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
public sealed record ControlPlaneOperatorAlertPage(IReadOnlyList<ControlPlaneOperatorAlert> Items, int UnreadCount, int Page, int PageSize);

public interface IControlPlaneOperatorAlerts
{
    Task<ControlPlaneOperatorAlertPage> ListAsync(Guid operatorIdentityId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<bool> MarkReadAsync(Guid operatorIdentityId, Guid alertId, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneOperatorAlerts(NpgsqlDataSource dataSource) : IControlPlaneOperatorAlerts
{
    public async Task<ControlPlaneOperatorAlertPage> ListAsync(Guid operatorIdentityId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (operatorIdentityId == Guid.Empty || page < 1 || page > 100_000 || pageSize is < 1 or > 100) throw new ControlPlaneInquiryException("platform.pagination_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        await using var unread = new NpgsqlCommand("select count(*) from platform.control_plane_operator_alert where operator_identity_id=$1 and read_at is null", connection, transaction);
        unread.Parameters.AddWithValue(operatorIdentityId);
        var unreadCount = Convert.ToInt32(await unread.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        await using var command = new NpgsqlCommand("select id,alert_type,subject_id,created_at,read_at from platform.control_plane_operator_alert where operator_identity_id=$1 order by created_at desc,id desc limit $2 offset $3", connection, transaction);
        command.Parameters.AddWithValue(operatorIdentityId); command.Parameters.AddWithValue(pageSize); command.Parameters.AddWithValue((page - 1) * pageSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneOperatorAlert>();
        while (await reader.ReadAsync(cancellationToken)) items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), MessageKey(reader.GetString(1)), reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4)));
        await reader.DisposeAsync(); await transaction.CommitAsync(cancellationToken);
        return new(items, unreadCount, page, pageSize);
    }

    public async Task<bool> MarkReadAsync(Guid operatorIdentityId, Guid alertId, CancellationToken cancellationToken = default)
    {
        if (operatorIdentityId == Guid.Empty || alertId == Guid.Empty) return false;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("update platform.control_plane_operator_alert set read_at=coalesce(read_at,now()) where id=$1 and operator_identity_id=$2", connection);
        command.Parameters.AddWithValue(alertId); command.Parameters.AddWithValue(operatorIdentityId);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static string MessageKey(string type) => type switch
    {
        "NewInquiry" => "control_plane.alert.new_inquiry",
        _ when type.StartsWith("CollectionReminder:", StringComparison.Ordinal) => "control_plane.alert.collection_reminder",
        _ when type.StartsWith("TrialExpiring:", StringComparison.Ordinal) => "control_plane.alert.trial_expiring",
        _ when type.StartsWith("SubscriptionExpiring:", StringComparison.Ordinal) => "control_plane.alert.subscription_expiring",
        "TrialExpired" => "control_plane.alert.trial_expired",
        "SubscriptionExpired" => "control_plane.alert.subscription_expired",
        _ when type.StartsWith("FollowUpReminder:", StringComparison.Ordinal) => "control_plane.alert.customer_follow_up_due",
        _ => "control_plane.alert.action_required"
    };
}

public sealed class UnavailableControlPlaneOperatorAlerts : IControlPlaneOperatorAlerts
{
    public Task<ControlPlaneOperatorAlertPage> ListAsync(Guid operatorIdentityId, int page, int pageSize, CancellationToken cancellationToken = default) => throw new ControlPlaneInquiryException("control_plane.alerts_unavailable");
    public Task<bool> MarkReadAsync(Guid operatorIdentityId, Guid alertId, CancellationToken cancellationToken = default) => throw new ControlPlaneInquiryException("control_plane.alerts_unavailable");
}
