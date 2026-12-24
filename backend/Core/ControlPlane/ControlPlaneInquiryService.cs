using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Core.ControlPlane;

public sealed record PublicControlPlaneInquiryRequest(string ContactName, string? CompanyName, string? Email, string? Phone, string RequestType, string? Note);
public sealed record ControlPlaneInquirySummary(Guid Id, Guid CustomerId, string ContactName, string? CompanyName, string? Email, string? Phone, string RequestType, string? Note, string Stage, Guid? AssignedOperatorId, int DuplicateCandidateCount, DateTimeOffset CreatedAt, string? AssignedOperatorName = null);
public sealed record ControlPlaneInquiryPage(IReadOnlyList<ControlPlaneInquirySummary> Items, int TotalCount, int Page, int PageSize);
public sealed class ControlPlaneInquiryException(string code, bool conflict = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool Conflict { get; } = conflict;
}

public interface IControlPlaneInquiryService
{
    Task SubmitPublicAsync(string idempotencyKey, PublicControlPlaneInquiryRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneInquiryPage> ListAsync(string? search, string? requestType, string? stage, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default);
}

public sealed class NpgsqlControlPlaneInquiryService(NpgsqlDataSource dataSource, TimeProvider clock) : IControlPlaneInquiryService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SubmitPublicAsync(string idempotencyKey, PublicControlPlaneInquiryRequest request, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(idempotencyKey, request);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized, JsonOptions))));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var requestLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtext($1))", connection, transaction))
        { requestLock.Parameters.AddWithValue(normalized.IdempotencyKey); await requestLock.ExecuteNonQueryAsync(cancellationToken); }
        await using (var replay = new NpgsqlCommand("select request_digest from platform.control_plane_inquiry where idempotency_key=$1", connection, transaction))
        {
            replay.Parameters.AddWithValue(normalized.IdempotencyKey);
            var existingDigest = (string?)await replay.ExecuteScalarAsync(cancellationToken);
            if (existingDigest is not null)
            {
                if (!string.Equals(existingDigest, digest, StringComparison.Ordinal)) throw new ControlPlaneInquiryException("public.inquiry.idempotency_conflict", true);
                await transaction.CommitAsync(cancellationToken);
                return;
            }
        }
        // Separate request keys for the same contact must see each other's committed customer.
        // Sort lock keys to avoid inversions when a request contains both contact methods.
        var contactKeys = new[] { normalized.Email is null ? null : $"email:{normalized.Email}", normalized.Phone is null ? null : $"phone:{normalized.Phone}" }
            .OfType<string>().OrderBy(value => value, StringComparer.Ordinal);
        foreach (var contactKey in contactKeys)
        {
            await using var contactLock = new NpgsqlCommand("select pg_advisory_xact_lock(73601, hashtext($1))", connection, transaction);
            contactLock.Parameters.AddWithValue(contactKey);
            await contactLock.ExecuteNonQueryAsync(cancellationToken);
        }
        var candidates = new List<(Guid Id, bool Email, bool Phone, bool SameContact)>();
        await using (var find = new NpgsqlCommand("select id, coalesce(normalized_email=$1,false), coalesce(normalized_phone=$2,false), lower(btrim(contact_name))=lower($3) and lower(coalesce(btrim(company_name),''))=lower(coalesce($4::text,'')) from platform.control_plane_customer where ($1::text is not null and normalized_email=$1) or ($2::text is not null and normalized_phone=$2) order by id limit 101", connection, transaction))
        {
            find.Parameters.AddWithValue((object?)normalized.Email ?? DBNull.Value); find.Parameters.AddWithValue((object?)normalized.Phone ?? DBNull.Value);
            find.Parameters.AddWithValue(normalized.ContactName); find.Parameters.AddWithValue((object?)normalized.CompanyName ?? DBNull.Value);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) candidates.Add((reader.GetGuid(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3)));
        }
        var exactContacts = candidates.Where(candidate => candidate.SameContact).ToArray();
        var reuseCustomer = exactContacts.Length == 1 && candidates.Count < 101;
        var customerId = reuseCustomer ? exactContacts[0].Id : Guid.CreateVersion7();
        if (!reuseCustomer)
        {
            await using var customer = new NpgsqlCommand("insert into platform.control_plane_customer(id,contact_name,company_name,email,normalized_email,phone,normalized_phone,acquisition_source,stage,status,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,'Website','New','Prospect',$8,$8)", connection, transaction);
            customer.Parameters.AddWithValue(customerId); customer.Parameters.AddWithValue(normalized.ContactName); customer.Parameters.AddWithValue((object?)normalized.CompanyName ?? DBNull.Value);
            customer.Parameters.AddWithValue((object?)normalized.Email ?? DBNull.Value); customer.Parameters.AddWithValue((object?)normalized.Email ?? DBNull.Value);
            customer.Parameters.AddWithValue((object?)normalized.Phone ?? DBNull.Value); customer.Parameters.AddWithValue((object?)normalized.Phone ?? DBNull.Value); customer.Parameters.AddWithValue(clock.GetUtcNow());
            await customer.ExecuteNonQueryAsync(cancellationToken);
        }
        var inquiryId = Guid.CreateVersion7();
        await using (var inquiry = new NpgsqlCommand("insert into platform.control_plane_inquiry(id,customer_id,request_type,note,request_digest,idempotency_key,source,contact_name_snapshot,company_name_snapshot,email_snapshot,phone_snapshot) values($1,$2,$3,$4,$5,$6,'Website',$7,$8,$9,$10)", connection, transaction))
        {
            inquiry.Parameters.AddWithValue(inquiryId); inquiry.Parameters.AddWithValue(customerId); inquiry.Parameters.AddWithValue(normalized.RequestType); inquiry.Parameters.AddWithValue((object?)normalized.Note ?? DBNull.Value);
            inquiry.Parameters.AddWithValue(digest); inquiry.Parameters.AddWithValue(normalized.IdempotencyKey); inquiry.Parameters.AddWithValue(normalized.ContactName);
            inquiry.Parameters.AddWithValue((object?)normalized.CompanyName ?? DBNull.Value); inquiry.Parameters.AddWithValue((object?)normalized.Email ?? DBNull.Value); inquiry.Parameters.AddWithValue((object?)normalized.Phone ?? DBNull.Value);
            await inquiry.ExecuteNonQueryAsync(cancellationToken);
        }
        foreach (var candidate in candidates.Where(candidate => candidate.Id != customerId))
        {
            if (candidate.Email) await InsertDuplicateCandidateAsync(connection, transaction, inquiryId, candidate.Id, "Email", cancellationToken);
            if (candidate.Phone) await InsertDuplicateCandidateAsync(connection, transaction, inquiryId, candidate.Id, "Phone", cancellationToken);
        }
        await using (var alert = new NpgsqlCommand("insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,'NewInquiry',$1 from platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.status='Active' and p.permission_code='control_plane.inquiry.read' on conflict (operator_identity_id,alert_type,subject_id) do nothing", connection, transaction))
        { alert.Parameters.AddWithValue(inquiryId); await alert.ExecuteNonQueryAsync(cancellationToken); }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<ControlPlaneInquiryPage> ListAsync(string? search, string? requestType, string? stage, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > 100_000 || pageSize is < 1 or > 100) throw new ControlPlaneInquiryException("platform.pagination_invalid");
        if (requestType is not null && requestType is not ("Contact" or "Demo" or "Trial")) throw new ControlPlaneInquiryException("public.inquiry.request_type_invalid");
        if (stage is not null && stage is not ("New" or "FollowingUp" or "Interested" or "Negotiating" or "Agreed" or "FollowUpLater" or "ClosedLost")) throw new ControlPlaneInquiryException("control_plane.stage_invalid");
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term?.Length > 160) throw new ControlPlaneInquiryException("control_plane.search_invalid");
        const string from = " from platform.control_plane_inquiry i join platform.control_plane_customer c on c.id=i.customer_id where i.source='Website' and ($1::text is null or i.request_type=$1) and ($2::text is null or c.stage=$2) and ($3::uuid is null or c.assigned_operator_id=$3) and ($4::text is null or i.contact_name_snapshot ilike '%'||$4||'%' or coalesce(i.company_name_snapshot,'') ilike '%'||$4||'%' or coalesce(i.email_snapshot,'') ilike '%'||$4||'%' or coalesce(i.phone_snapshot,'') ilike '%'||$4||'%')";
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        if (actorId != Guid.Empty)
        {
            await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',tenant_id::text,true) from platform.control_plane_operator where identity_id=$1 and status='Active'", connection, transaction);
            scope.Parameters.AddWithValue(actorId);
            if (await scope.ExecuteScalarAsync(cancellationToken) is null) throw new ControlPlaneInquiryException("control_plane.operator_authority_required");
        }
        await using var count = new NpgsqlCommand("select count(*)" + from, connection, transaction);
        count.Parameters.AddWithValue((object?)requestType ?? DBNull.Value); count.Parameters.AddWithValue((object?)stage ?? DBNull.Value); count.Parameters.AddWithValue((object?)assignedOperatorId ?? DBNull.Value); count.Parameters.AddWithValue((object?)term ?? DBNull.Value);
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        await using var command = new NpgsqlCommand("select i.id,i.customer_id,i.contact_name_snapshot,i.company_name_snapshot,i.email_snapshot,i.phone_snapshot,i.request_type,i.note,c.stage,c.assigned_operator_id,(select count(distinct d.customer_id) from platform.control_plane_inquiry_duplicate_candidate d where d.inquiry_id=i.id),i.created_at,(select actor.name from platform.identity actor where actor.id=c.assigned_operator_id)" + from + " order by i.created_at desc,i.id desc limit $5 offset $6", connection, transaction);
        command.Parameters.AddWithValue((object?)requestType ?? DBNull.Value); command.Parameters.AddWithValue((object?)stage ?? DBNull.Value); command.Parameters.AddWithValue((object?)assignedOperatorId ?? DBNull.Value); command.Parameters.AddWithValue((object?)term ?? DBNull.Value); command.Parameters.AddWithValue(pageSize); command.Parameters.AddWithValue((page - 1) * pageSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<ControlPlaneInquirySummary>();
        while (await reader.ReadAsync(cancellationToken)) items.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.GetInt32(10), reader.GetFieldValue<DateTimeOffset>(11), reader.IsDBNull(12) ? null : reader.GetString(12)));
        await reader.DisposeAsync(); await transaction.CommitAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    private static async Task InsertDuplicateCandidateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid inquiryId, Guid customerId, string matchedOn, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("insert into platform.control_plane_inquiry_duplicate_candidate(inquiry_id,customer_id,matched_on) values($1,$2,$3) on conflict do nothing", connection, transaction);
        command.Parameters.AddWithValue(inquiryId); command.Parameters.AddWithValue(customerId); command.Parameters.AddWithValue(matchedOn); await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NormalizedInquiry Normalize(string key, PublicControlPlaneInquiryRequest request)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Trim().Length is < 8 or > 160) throw new ControlPlaneInquiryException("public.inquiry.idempotency_key_invalid");
        var name = request.ContactName?.Trim(); var company = request.CompanyName?.Trim(); var note = request.Note?.Trim();
        var email = request.Email?.Trim(); var phone = NormalizePhone(request.Phone);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || company?.Length > 240 || note?.Length > 1000 || (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(phone)))
            throw new ControlPlaneInquiryException("public.inquiry.request_invalid");
        if (!string.IsNullOrWhiteSpace(email))
        {
            try { email = new MailAddress(email).Address.ToLowerInvariant(); }
            catch (FormatException) { throw new ControlPlaneInquiryException("public.inquiry.email_invalid"); }
            if (email.Length > 254) throw new ControlPlaneInquiryException("public.inquiry.email_invalid");
        }
        if (phone is { Length: > 24 } || request.RequestType is not ("Contact" or "Demo" or "Trial")) throw new ControlPlaneInquiryException("public.inquiry.request_invalid");
        return new(key.Trim(), name, string.IsNullOrWhiteSpace(company) ? null : company, email, phone, request.RequestType, string.IsNullOrWhiteSpace(note) ? null : note);
    }

    private static string? NormalizePhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Any(character => !(char.IsAsciiDigit(character) || character is '+' or ' ' or '-' or '(' or ')')))
            throw new ControlPlaneInquiryException("public.inquiry.phone_invalid");
        var normalized = new string(trimmed.Where(character => char.IsAsciiDigit(character) || character == '+').ToArray());
        if (normalized.Count(char.IsAsciiDigit) is < 7 or > 24 || normalized.Count(character => character == '+') > 1 || (normalized.Contains('+') && normalized[0] != '+') || normalized.Any(character => !(char.IsAsciiDigit(character) || character == '+')))
            throw new ControlPlaneInquiryException("public.inquiry.phone_invalid");
        return normalized;
    }

    private sealed record NormalizedInquiry(string IdempotencyKey, string ContactName, string? CompanyName, string? Email, string? Phone, string RequestType, string? Note);
}

public sealed class UnavailableControlPlaneInquiryService : IControlPlaneInquiryService
{
    public Task SubmitPublicAsync(string idempotencyKey, PublicControlPlaneInquiryRequest request, CancellationToken cancellationToken = default) => throw new ControlPlaneInquiryException("public.inquiry.unavailable");
    public Task<ControlPlaneInquiryPage> ListAsync(string? search, string? requestType, string? stage, Guid? assignedOperatorId, int page, int pageSize, Guid actorId = default, CancellationToken cancellationToken = default) => throw new ControlPlaneInquiryException("public.inquiry.unavailable");
}
