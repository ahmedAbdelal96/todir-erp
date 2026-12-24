using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneOperatorSummary(Guid IdentityId, string Name, string Email, string OperatorStatus, string IdentityStatus, long PermissionVersion, IReadOnlyList<string> PermissionCodes);
public sealed record ControlPlaneOperatorAssignee(Guid IdentityId, string Name);
public sealed record ControlPlaneOperatorAssigneePage(IReadOnlyList<ControlPlaneOperatorAssignee> Items, int Page, int PageSize, long TotalCount);
public sealed record ControlPlaneOperatorPage(IReadOnlyList<ControlPlaneOperatorSummary> Items, int Page, int PageSize, long TotalCount);

public interface IControlPlaneOperatorDirectory
{
    Task<ControlPlaneOperatorPage> ListAsync(Guid actorIdentityId, string? search, string? status, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorAssigneePage> ListAssigneesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorAssignee?> GetAssigneeAsync(Guid actorIdentityId, Guid identityId, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneOperatorDirectory(NpgsqlDataSource dataSource) : IControlPlaneOperatorDirectory
{
    public async Task<ControlPlaneOperatorPage> ListAsync(Guid actorIdentityId, string? search, string? status, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || search?.Length > 120 || status is not (null or "Active" or "Suspended" or "Revoked"))
            throw new ArgumentOutOfRangeException(nameof(page));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',tenant_id::text,true) from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction))
        {
            scope.Parameters.AddWithValue(actorIdentityId);
            if (await scope.ExecuteScalarAsync(cancellationToken) is null)
                throw new InvalidOperationException("control_plane.operator_authority_required");
        }
        const string countSql = "select count(*) from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where ($1::text is null or o.status=$1) and ($2::text is null or i.name ilike '%'||$2||'%' or i.email ilike '%'||$2||'%')";
        await using var countCommand = new NpgsqlCommand(countSql, connection, transaction);
        countCommand.Parameters.AddWithValue((object?)status ?? DBNull.Value);
        countCommand.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        var total = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        const string sql = "select o.identity_id,i.name,i.email,o.status,i.status,o.permission_version,coalesce((select array_agg(p.permission_code order by p.permission_code) from platform.control_plane_operator_permission p where p.identity_id=o.identity_id),array[]::text[]) from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where ($1::text is null or o.status=$1) and ($2::text is null or i.name ilike '%'||$2||'%' or i.email ilike '%'||$2||'%') order by i.name,o.identity_id limit $3 offset $4";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue((object?)status ?? DBNull.Value);
        command.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue(checked((page - 1) * pageSize));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneOperatorSummary>();
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt64(5), reader.GetFieldValue<string[]>(6)));
        }
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return new(items, page, pageSize, total);
    }

    public async Task<ControlPlaneOperatorAssigneePage> ListAssigneesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || search?.Length > 120)
            throw new ArgumentOutOfRangeException(nameof(search));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',tenant_id::text,true) from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction))
        {
            scope.Parameters.AddWithValue(actorIdentityId);
            if (await scope.ExecuteScalarAsync(cancellationToken) is null)
                throw new InvalidOperationException("control_plane.operator_authority_required");
        }
        const string countSql = "select count(*) from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where o.status='Active' and i.status='Active' and ($1::text is null or i.name ilike '%'||$1||'%' or i.email ilike '%'||$1||'%')";
        await using var countCommand = new NpgsqlCommand(countSql, connection, transaction);
        countCommand.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        var total = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        const string sql = "select o.identity_id,i.name from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where o.status='Active' and i.status='Active' and ($1::text is null or i.name ilike '%'||$1||'%' or i.email ilike '%'||$1||'%') order by i.name,o.identity_id limit $2 offset $3";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue(checked((page - 1) * pageSize));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneOperatorAssignee>();
        while (await reader.ReadAsync(cancellationToken))
            items.Add(new(reader.GetGuid(0), reader.GetString(1)));
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return new(items, page, pageSize, total);
    }

    public async Task<ControlPlaneOperatorAssignee?> GetAssigneeAsync(Guid actorIdentityId, Guid identityId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',tenant_id::text,true) from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction))
        {
            scope.Parameters.AddWithValue(actorIdentityId);
            if (await scope.ExecuteScalarAsync(cancellationToken) is null)
                throw new InvalidOperationException("control_plane.operator_authority_required");
        }
        await using var command = new NpgsqlCommand("select o.identity_id,i.name from platform.control_plane_operator o join platform.identity i on i.id=o.identity_id and i.tenant_id=o.tenant_id where o.identity_id=$1", connection, transaction);
        command.Parameters.AddWithValue(identityId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = await reader.ReadAsync(cancellationToken) ? new ControlPlaneOperatorAssignee(reader.GetGuid(0), reader.GetString(1)) : null;
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}

public sealed class UnavailableControlPlaneOperatorDirectory : IControlPlaneOperatorDirectory
{
    public Task<ControlPlaneOperatorPage> ListAsync(Guid actorIdentityId, string? search, string? status, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorAssigneePage> ListAssigneesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorAssignee?> GetAssigneeAsync(Guid actorIdentityId, Guid identityId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
}
