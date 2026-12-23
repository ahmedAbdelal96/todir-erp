using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneOverdueByCurrency(string CurrencyCode, decimal OutstandingAmount);
public sealed record ControlPlaneDashboardSnapshot(DateTimeOffset AsOf, int OpenProspects, int NewInquiries30Days, int ActiveTrials, int ActiveSubscriptions, IReadOnlyList<ControlPlaneOverdueByCurrency> OverdueByCurrency, int BlockedTenants, int ProvisioningNeedsAttention);
public interface IControlPlaneDashboard { Task<ControlPlaneDashboardSnapshot> LoadAsync(CancellationToken cancellationToken = default); }

public sealed class NpgsqlControlPlaneDashboard(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneDashboard
{
    public async Task<ControlPlaneDashboardSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string sql = "select (select count(*)::int from platform.control_plane_customer where status='Prospect'),(select count(*)::int from platform.control_plane_inquiry where created_at>=now()-interval '30 days'),(select count(*)::int from platform.control_plane_trial where status='Active' and expires_at>now()),(select count(*)::int from platform.control_plane_subscription where status='Active' and valid_until>now()),(select count(*)::int from platform.control_plane_access_restriction where status='Blocked'),(select count(*)::int from platform.control_plane_provisioning where status='FailedRecoverable')";
        await using var command = new NpgsqlCommand(sql, connection); await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("control_plane.dashboard_unavailable");
        var prospects = reader.GetInt32(0); var inquiries = reader.GetInt32(1); var trials = reader.GetInt32(2); var subscriptions = reader.GetInt32(3); var blocked = reader.GetInt32(4); var provisioning = reader.GetInt32(5);
        await reader.DisposeAsync();
        var overdueByCurrency = new List<ControlPlaneOverdueByCurrency>();
        await using (var overdue = new NpgsqlCommand("select s.currency_code,coalesce(sum(i.amount-i.paid_amount),0) from platform.control_plane_collection_installment i join platform.control_plane_subscription s on s.id=i.subscription_id where i.due_at<now() and i.paid_amount<i.amount group by s.currency_code order by s.currency_code", connection))
        await using (var overdueReader = await overdue.ExecuteReaderAsync(cancellationToken))
            while (await overdueReader.ReadAsync(cancellationToken)) overdueByCurrency.Add(new(overdueReader.GetString(0), overdueReader.GetDecimal(1)));
        return new(clock.GetUtcNow(), prospects, inquiries, trials, subscriptions, overdueByCurrency, blocked, provisioning);
    }
}

public sealed class UnavailableControlPlaneDashboard : IControlPlaneDashboard
{
    public Task<ControlPlaneDashboardSnapshot> LoadAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.dashboard_unavailable");
}
