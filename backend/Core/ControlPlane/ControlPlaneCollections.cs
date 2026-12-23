using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Core.ControlPlane;

public sealed record CollectionInstallmentRequest(DateTimeOffset DueAt, decimal Amount);
public sealed record AmendCollectionScheduleRequest(long ExpectedVersion, IReadOnlyList<CollectionInstallmentRequest> Installments, string Reason);
public sealed record CollectionReceiptAllocation(Guid InstallmentId, decimal Amount);
public sealed record RecordCollectionReceiptRequest(decimal Amount, string CurrencyCode, DateTimeOffset ReceivedAt, string PaymentMethod, string? Reference, string? Note, IReadOnlyList<CollectionReceiptAllocation> Allocations, string IdempotencyKey);
public sealed record CollectionInstallment(Guid Id, int Sequence, DateTimeOffset DueAt, decimal Amount, decimal PaidAmount, string Status);
public sealed record CollectionReceipt(Guid Id, Guid SubscriptionId, decimal Amount, string CurrencyCode, DateTimeOffset ReceivedAt, string PaymentMethod, string? Reference, string Status, long Version);
public sealed record ControlPlaneCollectionSummary(Guid SubscriptionId, Guid CustomerId, string CustomerName, string PlanName, string CurrencyCode, decimal AgreedAmount, decimal CollectedAmount, decimal OutstandingAmount, DateTimeOffset? DueAt, string Status, IReadOnlyList<CollectionInstallment> Installments);
public sealed record ControlPlaneCollectionDetail(Guid SubscriptionId, IReadOnlyList<CollectionInstallment> Installments, IReadOnlyList<CollectionReceipt> Receipts);
public sealed class ControlPlaneCollectionException(string code, bool conflict = false) : Exception(code) { public string Code { get; } = code; public bool Conflict { get; } = conflict; }

public interface IControlPlaneCollections
{
    Task<IReadOnlyList<ControlPlaneCollectionSummary>> ListAsync(string? status, DateTimeOffset? dueBefore, string? currencyCode, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ControlPlaneCollectionDetail?> LoadAsync(Guid subscriptionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CollectionInstallment>> CreateScheduleAsync(Guid actorId, Guid subscriptionId, IReadOnlyList<CollectionInstallmentRequest> schedule, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CollectionInstallment>> AmendScheduleAsync(Guid actorId, Guid subscriptionId, AmendCollectionScheduleRequest request, CancellationToken cancellationToken = default);
    Task<CollectionReceipt> RecordReceiptAsync(Guid actorId, Guid subscriptionId, RecordCollectionReceiptRequest request, CancellationToken cancellationToken = default);
    Task ReverseReceiptAsync(Guid actorId, Guid receiptId, long expectedVersion, string reason, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneCollections(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneCollections
{
    public async Task<IReadOnlyList<ControlPlaneCollectionSummary>> ListAsync(string? status, DateTimeOffset? dueBefore, string? currencyCode, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || status is not null and not ("Due" or "PartiallyPaid" or "Paid" or "Overdue") || currencyCode is not null && (currencyCode.Length != 3 || currencyCode.Any(character => !char.IsAsciiLetter(character)))) throw new ControlPlaneCollectionException("control_plane.collection_filter_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string statusExpr = "case when count(i.id)>0 and coalesce(sum(i.amount-i.paid_amount),0)=0 then 'Paid' when bool_or(i.due_at<now() and i.paid_amount<i.amount) then 'Overdue' when coalesce(sum(i.paid_amount),0)>0 and coalesce(sum(i.amount-i.paid_amount),s.agreed_amount)>0 then 'PartiallyPaid' else 'Due' end";
        const string nextDueExpr = "coalesce(min(i.due_at) filter (where i.paid_amount<i.amount), case when count(i.id)=0 then s.valid_until else null end)";
        var sql = $"select s.id,s.customer_id,c.contact_name,p.name,s.currency_code,s.agreed_amount,coalesce(sum(i.paid_amount),0),coalesce(sum(i.amount-i.paid_amount),s.agreed_amount),{nextDueExpr},{statusExpr} from platform.control_plane_subscription s join platform.control_plane_customer c on c.id=s.customer_id join platform.control_plane_plan p on p.id=s.plan_id left join platform.control_plane_collection_installment i on i.subscription_id=s.id where s.status in ('Active','Scheduled','Expired') and ($2::timestamptz is null or exists(select 1 from platform.control_plane_collection_installment x where x.subscription_id=s.id and x.due_at<=$2 and x.paid_amount<x.amount)) and ($3::text is null or s.currency_code=$3) group by s.id,s.customer_id,c.contact_name,p.name,s.currency_code,s.agreed_amount,s.valid_until having ($1::text is null or $1={statusExpr}) order by {nextDueExpr} nulls last,s.id limit $4 offset $5";
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue((object?)status ?? DBNull.Value); command.Parameters.AddWithValue((object?)dueBefore ?? DBNull.Value); command.Parameters.AddWithValue((object?)currencyCode?.ToUpperInvariant() ?? DBNull.Value); command.Parameters.AddWithValue(pageSize); command.Parameters.AddWithValue((page - 1) * pageSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var results = new List<ControlPlaneCollectionSummary>();
        while (await reader.ReadAsync(cancellationToken)) results.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4).Trim(), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8), reader.GetString(9), []));
        return results;
    }

    public async Task<ControlPlaneCollectionDetail?> LoadAsync(Guid subscriptionId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var exists = new NpgsqlCommand("select exists(select 1 from platform.control_plane_subscription where id=$1)", connection)) { exists.Parameters.AddWithValue(subscriptionId); if (!(bool)(await exists.ExecuteScalarAsync(cancellationToken) ?? false)) return null; }
        var installments = new List<CollectionInstallment>();
        await using (var command = new NpgsqlCommand("select id,sequence_number,due_at,amount,paid_amount,status from platform.control_plane_collection_installment where subscription_id=$1 order by sequence_number", connection)) { command.Parameters.AddWithValue(subscriptionId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); while (await reader.ReadAsync(cancellationToken)) installments.Add(new(reader.GetGuid(0),reader.GetInt32(1),reader.GetFieldValue<DateTimeOffset>(2),reader.GetDecimal(3),reader.GetDecimal(4),reader.GetString(5))); }
        var receipts = new List<CollectionReceipt>();
        await using (var command = new NpgsqlCommand("select id,subscription_id,amount,currency_code,received_at,payment_method,reference,status,version from platform.control_plane_collection_receipt where subscription_id=$1 order by received_at desc,id desc limit 500", connection)) { command.Parameters.AddWithValue(subscriptionId); await using var reader = await command.ExecuteReaderAsync(cancellationToken); while (await reader.ReadAsync(cancellationToken)) receipts.Add(new(reader.GetGuid(0),reader.GetGuid(1),reader.GetDecimal(2),reader.GetString(3).Trim(),reader.GetFieldValue<DateTimeOffset>(4),reader.GetString(5),reader.IsDBNull(6) ? null : reader.GetString(6),reader.GetString(7),reader.GetInt64(8))); }
        return new(subscriptionId, installments, receipts);
    }

    public async Task<IReadOnlyList<CollectionInstallment>> CreateScheduleAsync(Guid actorId, Guid subscriptionId, IReadOnlyList<CollectionInstallmentRequest> schedule, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || schedule is null || schedule.Count is < 1 or > 120 || schedule.Any(item => item.Amount <= 0) || schedule.Sum(item => item.Amount) <= 0 || schedule.Zip(schedule.Skip(1), (left, right) => left.DueAt < right.DueAt).Any(isOrdered => !isOrdered)) throw new ControlPlaneCollectionException("control_plane.installment_schedule_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var contract = new NpgsqlCommand("select agreed_amount from platform.control_plane_subscription where id=$1 for update", connection, transaction); contract.Parameters.AddWithValue(subscriptionId);
        var amount = await contract.ExecuteScalarAsync(cancellationToken) as decimal? ?? throw new ControlPlaneCollectionException("control_plane.subscription_not_found");
        if (schedule.Sum(item => item.Amount) != amount) throw new ControlPlaneCollectionException("control_plane.installment_sum_must_match_agreement");
        await using (var count = new NpgsqlCommand("select count(*) from platform.control_plane_collection_installment where subscription_id=$1", connection, transaction)) { count.Parameters.AddWithValue(subscriptionId); if (Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) != 0) throw new ControlPlaneCollectionException("control_plane.installment_schedule_exists", true); }
        var result = new List<CollectionInstallment>();
        for (var index = 0; index < schedule.Count; index++)
        {
            var item = schedule[index]; var id = Guid.CreateVersion7();
            await using var insert = new NpgsqlCommand("insert into platform.control_plane_collection_installment(id,subscription_id,sequence_number,due_at,amount,status,created_by) values($1,$2,$3,$4,$5,case when $4<now() then 'Overdue' else 'Due' end,$6)", connection, transaction);
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(subscriptionId); insert.Parameters.AddWithValue(index + 1); insert.Parameters.AddWithValue(item.DueAt); insert.Parameters.AddWithValue(item.Amount); insert.Parameters.AddWithValue(actorId); await insert.ExecuteNonQueryAsync(cancellationToken);
            result.Add(new(id, index + 1, item.DueAt, item.Amount, 0, item.DueAt < clock.GetUtcNow() ? "Overdue" : "Due"));
        }
        await transaction.CommitAsync(cancellationToken); return result;
    }

    public async Task<IReadOnlyList<CollectionInstallment>> AmendScheduleAsync(Guid actorId, Guid subscriptionId, AmendCollectionScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var schedule = request.Installments;
        if (actorId == Guid.Empty || request.ExpectedVersion < 1 || schedule is null || schedule.Count is < 1 or > 120 || schedule.Any(item => item.Amount <= 0) || schedule.Zip(schedule.Skip(1), (left, right) => left.DueAt < right.DueAt).Any(isOrdered => !isOrdered) || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            throw new ControlPlaneCollectionException("control_plane.installment_amendment_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var contract = new NpgsqlCommand("select agreed_amount from platform.control_plane_subscription where id=$1 and version=$2 for update", connection, transaction);
        contract.Parameters.AddWithValue(subscriptionId); contract.Parameters.AddWithValue(request.ExpectedVersion);
        if (await contract.ExecuteScalarAsync(cancellationToken) is not decimal agreedAmount) throw new ControlPlaneCollectionException("control_plane.subscription_version_conflict", true);
        var current = new List<CollectionInstallment>();
        await using (var rows = new NpgsqlCommand("select id,sequence_number,due_at,amount,paid_amount,status from platform.control_plane_collection_installment where subscription_id=$1 order by sequence_number for update", connection, transaction))
        { rows.Parameters.AddWithValue(subscriptionId); await using var reader = await rows.ExecuteReaderAsync(cancellationToken); while (await reader.ReadAsync(cancellationToken)) current.Add(new(reader.GetGuid(0), reader.GetInt32(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetString(5))); }
        if (current.Count == 0) throw new ControlPlaneCollectionException("control_plane.installment_schedule_not_found");
        var immutablePaid = current.Where(item => item.PaidAmount == item.Amount).ToArray();
        var adjustable = current.Where(item => item.PaidAmount < item.Amount).ToArray();
        if (immutablePaid.Length > 0 && schedule[0].DueAt <= immutablePaid[^1].DueAt) throw new ControlPlaneCollectionException("control_plane.installment_due_order_invalid");
        if (schedule.Count != adjustable.Length) throw new ControlPlaneCollectionException("control_plane.installment_amendment_shape_invalid");
        var remaining = agreedAmount - current.Sum(item => item.PaidAmount);
        if (remaining < 0 || schedule.Sum(item => item.Amount) != remaining)
            throw new ControlPlaneCollectionException("control_plane.installment_amendment_total_invalid");
        var prior = System.Text.Json.JsonSerializer.Serialize(current);
        await using (var history = new NpgsqlCommand("insert into platform.control_plane_collection_schedule_amendment(id,subscription_id,subscription_version,previous_schedule,actor_identity_id,reason) values($1,$2,$3,$4::jsonb,$5,$6)", connection, transaction))
        { history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(subscriptionId); history.Parameters.AddWithValue(request.ExpectedVersion); history.Parameters.AddWithValue(prior); history.Parameters.AddWithValue(actorId); history.Parameters.AddWithValue(request.Reason.Trim()); await history.ExecuteNonQueryAsync(cancellationToken); }
        for (var index = 0; index < adjustable.Length; index++)
        {
            var old = adjustable[index]; var next = schedule[index]; var status = next.DueAt < clock.GetUtcNow() ? "Overdue" : old.PaidAmount > 0 ? "PartiallyPaid" : "Due";
            var amendedTotal = old.PaidAmount + next.Amount;
            await using var update = new NpgsqlCommand("update platform.control_plane_collection_installment set due_at=$3,amount=$4,status=$5,version=version+1 where id=$1 and subscription_id=$2", connection, transaction);
            update.Parameters.AddWithValue(old.Id); update.Parameters.AddWithValue(subscriptionId); update.Parameters.AddWithValue(next.DueAt); update.Parameters.AddWithValue(amendedTotal); update.Parameters.AddWithValue(status); await update.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var bump = new NpgsqlCommand("update platform.control_plane_subscription set version=version+1 where id=$1 and version=$2", connection, transaction))
        { bump.Parameters.AddWithValue(subscriptionId); bump.Parameters.AddWithValue(request.ExpectedVersion); if (await bump.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCollectionException("control_plane.subscription_version_conflict", true); }
        await transaction.CommitAsync(cancellationToken);
        var results = new List<CollectionInstallment>(immutablePaid);
        for (var index = 0; index < adjustable.Length; index++) { var old = adjustable[index]; var next = schedule[index]; results.Add(new(old.Id, old.Sequence, next.DueAt, old.PaidAmount + next.Amount, old.PaidAmount, next.Amount == 0 ? "Paid" : next.DueAt < clock.GetUtcNow() ? "Overdue" : old.PaidAmount > 0 ? "PartiallyPaid" : "Due")); }
        return results.OrderBy(item => item.Sequence).ToArray();
    }

    public async Task<CollectionReceipt> RecordReceiptAsync(Guid actorId, Guid subscriptionId, RecordCollectionReceiptRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request.Amount <= 0 || request.CurrencyCode.Length != 3 || request.CurrencyCode.Any(character => !char.IsAsciiLetter(character)) || request.PaymentMethod is not ("Cash" or "BankTransfer" or "Card" or "Other") || request.Reference?.Length > 160 || request.Note?.Length > 1000 || request.Allocations is null || request.Allocations.Count > 120 || request.Allocations.Any(item => item.Amount <= 0) || request.Allocations.Sum(item => item.Amount) > request.Amount || string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length is < 8 or > 128) throw new ControlPlaneCollectionException("control_plane.receipt_invalid");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{request.Amount}|{request.CurrencyCode.ToUpperInvariant()}|{request.ReceivedAt:O}|{request.PaymentMethod}|{request.Reference}|{request.Note}|{string.Join(',', request.Allocations.OrderBy(item => item.InstallmentId).Select(item => $"{item.InstallmentId}:{item.Amount}"))}"))).ToLowerInvariant();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var acquire = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction)) { acquire.Parameters.AddWithValue($"receipt:{subscriptionId:D}:{request.IdempotencyKey}"); await acquire.ExecuteNonQueryAsync(cancellationToken); }
        await using (var prior = new NpgsqlCommand("select id,amount,currency_code,received_at,payment_method,reference,status,version,request_hash from platform.control_plane_collection_receipt where subscription_id=$1 and idempotency_key=$2 for update", connection, transaction))
        {
            prior.Parameters.AddWithValue(subscriptionId); prior.Parameters.AddWithValue(request.IdempotencyKey); await using var reader = await prior.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken)) { var existing = new CollectionReceipt(reader.GetGuid(0), subscriptionId, reader.GetDecimal(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6), reader.GetInt64(7)); var oldHash = reader.GetString(8); await reader.DisposeAsync(); if (oldHash != hash) throw new ControlPlaneCollectionException("control_plane.idempotency_conflict", true); await transaction.CommitAsync(cancellationToken); return existing; }
        }
        await using (var contract = new NpgsqlCommand("select currency_code,status from platform.control_plane_subscription where id=$1 for update", connection, transaction)) { contract.Parameters.AddWithValue(subscriptionId); await using var reader = await contract.ExecuteReaderAsync(cancellationToken); if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneCollectionException("control_plane.subscription_not_found"); if (!string.Equals(reader.GetString(0).Trim(), request.CurrencyCode, StringComparison.OrdinalIgnoreCase) || reader.GetString(1) is "Ended" or "Suspended") throw new ControlPlaneCollectionException("control_plane.receipt_currency_or_status_invalid"); }
        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into platform.control_plane_collection_receipt(id,subscription_id,amount,currency_code,received_at,payment_method,reference,note,idempotency_key,request_hash,status,created_by) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'Received',$11)", connection, transaction)) { insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(subscriptionId); insert.Parameters.AddWithValue(request.Amount); insert.Parameters.AddWithValue(request.CurrencyCode.ToUpperInvariant()); insert.Parameters.AddWithValue(request.ReceivedAt); insert.Parameters.AddWithValue(request.PaymentMethod); insert.Parameters.AddWithValue((object?)request.Reference ?? DBNull.Value); insert.Parameters.AddWithValue((object?)request.Note ?? DBNull.Value); insert.Parameters.AddWithValue(request.IdempotencyKey); insert.Parameters.AddWithValue(hash); insert.Parameters.AddWithValue(actorId); await insert.ExecuteNonQueryAsync(cancellationToken); }
        foreach (var allocation in request.Allocations)
        {
            await using var update = new NpgsqlCommand("update platform.control_plane_collection_installment set paid_amount=paid_amount+$3,status=case when paid_amount+$3=amount then 'Paid' when due_at<now() then 'Overdue' else 'PartiallyPaid' end,version=version+1 where id=$1 and subscription_id=$2 and paid_amount+$3<=amount", connection, transaction);
            update.Parameters.AddWithValue(allocation.InstallmentId); update.Parameters.AddWithValue(subscriptionId); update.Parameters.AddWithValue(allocation.Amount);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneCollectionException("control_plane.installment_allocation_conflict", true);
            await using var link = new NpgsqlCommand("insert into platform.control_plane_collection_allocation(receipt_id,installment_id,amount) values($1,$2,$3)", connection, transaction); link.Parameters.AddWithValue(id); link.Parameters.AddWithValue(allocation.InstallmentId); link.Parameters.AddWithValue(allocation.Amount); await link.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken); return new(id, subscriptionId, request.Amount, request.CurrencyCode.ToUpperInvariant(), request.ReceivedAt, request.PaymentMethod, request.Reference, "Received", 1);
    }

    public async Task ReverseReceiptAsync(Guid actorId, Guid receiptId, long expectedVersion, string reason, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || expectedVersion < 1 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500) throw new ControlPlaneCollectionException("control_plane.receipt_correction_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken); await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var update = new NpgsqlCommand("update platform.control_plane_collection_receipt set status='Reversed',version=version+1 where id=$1 and status='Received' and version=$2 returning id", connection, transaction); update.Parameters.AddWithValue(receiptId); update.Parameters.AddWithValue(expectedVersion);
        if (await update.ExecuteScalarAsync(cancellationToken) is null) throw new ControlPlaneCollectionException("control_plane.receipt_version_conflict", true);
        await using (var allocations = new NpgsqlCommand("update platform.control_plane_collection_installment i set paid_amount=i.paid_amount-a.amount,version=i.version+1,status=case when i.paid_amount-a.amount=0 and i.due_at<now() then 'Overdue' when i.paid_amount-a.amount=0 then 'Due' else 'PartiallyPaid' end from platform.control_plane_collection_allocation a where a.receipt_id=$1 and i.id=a.installment_id", connection, transaction)) { allocations.Parameters.AddWithValue(receiptId); await allocations.ExecuteNonQueryAsync(cancellationToken); }
        await using (var audit = new NpgsqlCommand("insert into platform.control_plane_collection_correction(id,receipt_id,actor_identity_id,correction_type,reason) values($1,$2,$3,'Reversed',$4)", connection, transaction)) { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(receiptId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(reason.Trim()); await audit.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class UnavailableControlPlaneCollections : IControlPlaneCollections
{
    private static ControlPlaneCollectionException Error() => new("control_plane.collections_unavailable");
    public Task<IReadOnlyList<ControlPlaneCollectionSummary>> ListAsync(string? status, DateTimeOffset? dueBefore, string? currencyCode, int page, int pageSize, CancellationToken cancellationToken = default) => throw Error();
    public Task<ControlPlaneCollectionDetail?> LoadAsync(Guid subscriptionId, CancellationToken cancellationToken = default) => throw Error();
    public Task<IReadOnlyList<CollectionInstallment>> CreateScheduleAsync(Guid actorId, Guid subscriptionId, IReadOnlyList<CollectionInstallmentRequest> schedule, CancellationToken cancellationToken = default) => throw Error();
    public Task<IReadOnlyList<CollectionInstallment>> AmendScheduleAsync(Guid actorId, Guid subscriptionId, AmendCollectionScheduleRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task<CollectionReceipt> RecordReceiptAsync(Guid actorId, Guid subscriptionId, RecordCollectionReceiptRequest request, CancellationToken cancellationToken = default) => throw Error();
    public Task ReverseReceiptAsync(Guid actorId, Guid receiptId, long expectedVersion, string reason, CancellationToken cancellationToken = default) => throw Error();
}
