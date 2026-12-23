using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneJobStatus(string JobKey, string Status, DateTimeOffset? LastStartedAt, DateTimeOffset? LastCompletedAt, DateTimeOffset? LastSucceededAt, int ConsecutiveFailures, string? LastFailureCode, long Version);

public interface IControlPlaneOperations
{
    Task<ControlPlaneJobStatus?> LoadJobStatusAsync(string jobKey, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneOperations(NpgsqlDataSource dataSource) : IControlPlaneOperations
{
    public async Task<ControlPlaneJobStatus?> LoadJobStatusAsync(string jobKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jobKey) || jobKey.Length > 120) throw new ArgumentException("control_plane.job_key_invalid", nameof(jobKey));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select job_key,status,last_started_at,last_completed_at,last_succeeded_at,consecutive_failures,last_failure_code,version from platform.control_plane_job_status where job_key=$1", connection);
        command.Parameters.AddWithValue(jobKey);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4), reader.GetInt32(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetInt64(7))
            : null;
    }
}

public sealed class UnavailableControlPlaneOperations : IControlPlaneOperations
{
    public Task<ControlPlaneJobStatus?> LoadJobStatusAsync(string jobKey, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operations_unavailable");
}
