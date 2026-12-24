using Npgsql;

namespace Core.ControlPlane;

public sealed record ControlPlaneOperatorSummary(Guid IdentityId, string Name, string Email, string OperatorStatus, string IdentityStatus, long PermissionVersion, IReadOnlyList<string> PermissionCodes);
public sealed record ControlPlaneOperatorCandidate(Guid IdentityId, string Name, string Email);
public sealed record ControlPlaneOperatorCandidatePage(IReadOnlyList<ControlPlaneOperatorCandidate> Items, int Page, int PageSize, long TotalCount);
public sealed record ControlPlaneOperatorAssignee(Guid IdentityId, string Name);
public sealed record ControlPlaneOperatorAssigneePage(IReadOnlyList<ControlPlaneOperatorAssignee> Items, int Page, int PageSize, long TotalCount);
public sealed record ControlPlaneOperatorPage(IReadOnlyList<ControlPlaneOperatorSummary> Items, int Page, int PageSize, long TotalCount);
public sealed record ControlPlaneOperatorHistoryItem(Guid Id, string Action, string ActorName, string TargetName, DateTimeOffset OccurredAt, string Reason, string? BeforeStatus, string? AfterStatus, IReadOnlyList<string> BeforePermissions, IReadOnlyList<string> AfterPermissions);
public sealed record ControlPlaneOperatorHistoryPage(IReadOnlyList<ControlPlaneOperatorHistoryItem> Items, int Page, int PageSize, long TotalCount);

public interface IControlPlaneOperatorDirectory
{
    Task<ControlPlaneOperatorCandidatePage> ListCandidatesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorPage> ListAsync(Guid actorIdentityId, string? search, string? status, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorAssigneePage> ListAssigneesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorAssignee?> GetAssigneeAsync(Guid actorIdentityId, Guid identityId, CancellationToken cancellationToken = default);
    Task<ControlPlaneOperatorHistoryPage> ListHistoryAsync(Guid actorIdentityId, Guid? targetIdentityId, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneOperatorDirectory(NpgsqlDataSource dataSource) : IControlPlaneOperatorDirectory
{
    // Explicit linking is limited to active, unassigned identities in the seller workspace.
    // It is not a claim that every candidate came from a failed creation attempt.
    public async Task<ControlPlaneOperatorCandidatePage> ListCandidatesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || search?.Length > 120 || page > int.MaxValue / pageSize)
            throw new ArgumentOutOfRangeException(nameof(page));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        Guid sellerTenantId;
        await using (var scope = new NpgsqlCommand("select tenant_id from platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.identity_id=$1 and o.status='Active' and p.permission_code='control_plane.operator.manage'", connection, transaction))
        {
            scope.Parameters.AddWithValue(actorIdentityId);
            sellerTenantId = (Guid?)await scope.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("control_plane.operator_authority_required");
        }
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            scope.Parameters.AddWithValue(sellerTenantId.ToString("D"));
            await scope.ExecuteNonQueryAsync(cancellationToken);
        }
        const string source = " from platform.identity i where i.tenant_id=$1 and i.status='Active' and exists(select 1 from platform.membership m where m.identity_id=i.id and m.tenant_id=i.tenant_id and m.status='Active') and not exists(select 1 from platform.control_plane_operator o where o.identity_id=i.id) and ($2::text is null or i.name ilike '%'||$2||'%' or i.email ilike '%'||$2||'%')";
        await using var count = new NpgsqlCommand("select count(*)" + source, connection, transaction);
        count.Parameters.AddWithValue(sellerTenantId);
        count.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        var total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        await using var command = new NpgsqlCommand("select i.id,i.name,i.email" + source + " order by i.name,i.id limit $3 offset $4", connection, transaction);
        command.Parameters.AddWithValue(sellerTenantId);
        command.Parameters.AddWithValue((object?)search?.Trim() ?? DBNull.Value);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue(checked((page - 1) * pageSize));
        var items = new List<ControlPlaneOperatorCandidate>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
                items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)));
        await transaction.CommitAsync(cancellationToken);
        return new(items, page, pageSize, total);
    }

    public async Task<ControlPlaneOperatorHistoryPage> ListHistoryAsync(Guid actorIdentityId, Guid? targetIdentityId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || page > int.MaxValue / pageSize || targetIdentityId == Guid.Empty)
            throw new ArgumentOutOfRangeException(nameof(page));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        Guid sellerTenantId;
        await using (var scope = new NpgsqlCommand("select tenant_id from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction))
        {
            scope.Parameters.AddWithValue(actorIdentityId);
            sellerTenantId = (Guid?)await scope.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("control_plane.operator_authority_required");
        }
        await using (var setScope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            setScope.Parameters.AddWithValue(sellerTenantId.ToString());
            await setScope.ExecuteNonQueryAsync(cancellationToken);
        }
        const string source = " from platform.control_plane_operator_audit a join platform.control_plane_operator target on target.identity_id=a.target_identity_id and target.tenant_id=$1";
        const string filter = " where ($2::uuid is null or a.target_identity_id=$2)";
        await using var count = new NpgsqlCommand("select count(*)" + source + filter, connection, transaction);
        count.Parameters.AddWithValue(sellerTenantId);
        count.Parameters.AddWithValue((object?)targetIdentityId ?? DBNull.Value);
        var total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        const string projection = "select a.id,a.action,coalesce(actor.name,'Former operator'),coalesce(target_identity.name,'Former operator'),a.occurred_at,a.reason,a.before_json->>'status',a.after_json->>'status',coalesce(array(select jsonb_array_elements_text(a.before_json->'permissions')),array[]::text[]),coalesce(array(select jsonb_array_elements_text(a.after_json->'permissions')),array[]::text[])";
        await using var command = new NpgsqlCommand(projection + source + " left join platform.identity actor on actor.id=a.actor_identity_id and actor.tenant_id=$1 left join platform.identity target_identity on target_identity.id=a.target_identity_id and target_identity.tenant_id=$1" + filter + " order by a.occurred_at desc,a.id desc limit $3 offset $4", connection, transaction);
        command.Parameters.AddWithValue(sellerTenantId);
        command.Parameters.AddWithValue((object?)targetIdentityId ?? DBNull.Value);
        command.Parameters.AddWithValue(pageSize);
        command.Parameters.AddWithValue(checked((page - 1) * pageSize));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneOperatorHistoryItem>();
        while (await reader.ReadAsync(cancellationToken))
            items.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetFieldValue<string[]>(8), reader.GetFieldValue<string[]>(9)));
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return new(items, page, pageSize, total);
    }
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
    public Task<ControlPlaneOperatorCandidatePage> ListCandidatesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorHistoryPage> ListHistoryAsync(Guid actorIdentityId, Guid? targetIdentityId, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorPage> ListAsync(Guid actorIdentityId, string? search, string? status, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorAssigneePage> ListAssigneesAsync(Guid actorIdentityId, string? search, int page, int pageSize, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
    public Task<ControlPlaneOperatorAssignee?> GetAssigneeAsync(Guid actorIdentityId, Guid identityId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("control_plane.operator_directory_unavailable");
}
