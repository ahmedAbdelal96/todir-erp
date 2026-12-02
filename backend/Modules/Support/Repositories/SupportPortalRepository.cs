using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Core.Services;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Modules.Support.Repositories;

/// <summary>Applies portal scope to Support facts after the platform authentication boundary has identified the external principal.</summary>
public sealed class SupportPortalRepository(
    NpgsqlDataSource dataSource,
    IPlatformFileReferenceCapability files,
    TimeProvider clock,
    IPlatformFileUploadCapability? fileUploads = null)
{
    public async Task<Guid?> ResolvePortalIdentityAsync(TenantId tenantId, Guid? actorId, string? email, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("""
            select id from business_support.support_external_identity
            where tenant_id=$1 and channel='Portal' and verification_state='Verified'
              and (($2::text is not null and provider_identity_ref=$2)
                or ($3::text is not null and lower(normalized_address)=lower($3)))
            order by created_at asc limit 1
            """, connection, transaction);
        Add(command, tenantId.Value, actorId is { } id && id != Guid.Empty ? id.ToString("D") : null, string.IsNullOrWhiteSpace(email) ? null : email.Trim());
        var found = await command.ExecuteScalarAsync(ct);
        await transaction.CommitAsync(ct);
        return found is Guid resolved ? resolved : null;
    }

    public async Task<PortalSessionContextView> GetPortalContextAsync(TenantId tenantId, Guid externalIdentityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var displayName = await ScalarStringAsync(connection, transaction, "select coalesce(display_name, normalized_address) from business_support.support_external_identity where tenant_id=$1 and id=$2", ct, tenantId.Value, externalIdentityId) ?? "Customer";
        var defaultLegalEntityId = await ScalarGuidAsync(connection, transaction, "select id from platform.legal_entity where tenant_id=$1 and status='Active' order by id asc limit 1", ct, tenantId.Value) ?? throw new SupportException("support.legal_entity_not_found");
        await using var scopesCommand = new NpgsqlCommand("""
            select s.id,s.party_id,coalesce(p.display_name,s.party_id::text),s.role,s.site_id
            from business_support.support_portal_access_scope s
            left join foundation_directory.party p on p.tenant_id=s.tenant_id and p.id=s.party_id
            where s.tenant_id=$1 and s.external_identity_id=$2 and s.active=true
            order by s.granted_at asc, s.id asc
            """, connection, transaction);
        Add(scopesCommand, tenantId.Value, externalIdentityId);
        var scopes = new List<PortalScopeContextView>();
        await using var reader = await scopesCommand.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            scopes.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4)));
        }
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return new(externalIdentityId, displayName, defaultLegalEntityId, scopes);
    }

    public async Task<PortalCaseSummary[]> ListCasesAsync(TenantId tenantId, Guid externalIdentityId, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        const string sql = """
            select c.id,c.case_number,c.customer_party_id,c.site_id,c.subject,c.status,c.created_at,c.updated_at
            from business_support.support_case c
            where c.tenant_id=$1 and (
                c.requester_external_identity_id=$2
                or exists (select 1 from business_support.support_portal_access_scope s
                    where s.tenant_id=c.tenant_id and s.external_identity_id=$2 and s.active
                      and s.role='AccountAdmin' and s.party_id=c.customer_party_id
                      and (s.site_id is null or s.site_id=c.site_id)))
            order by c.updated_at desc,c.id desc offset $3 limit $4
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        Add(command, tenantId.Value, externalIdentityId, (page - 1) * pageSize, pageSize);
        var result = new List<PortalCaseSummary>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(ReadSummary(reader));
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return result.ToArray();
    }

    public async Task<PortalCaseDetails?> GetCaseAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var summary = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct);
        if (summary is null) { await transaction.CommitAsync(ct); return null; }
        var messages = await ReadMessagesAsync(connection, transaction, tenantId, caseId, ct);
        var attachments = await ReadAttachmentsAsync(connection, transaction, tenantId, caseId, ct);
        await transaction.CommitAsync(ct);
        return new(summary, messages, attachments);
    }

    public async Task<PortalCaseDetails> CreateCaseAsync(TenantId tenantId, Guid externalIdentityId, CreatePortalCaseRequest request, string idempotencyKey, CancellationToken ct)
    {
        ValidateText(request.Subject, 240, "support.portal_subject_required");
        ValidateText(request.Description, 20000, "support.portal_description_required");
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new SupportException("support.idempotency_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var partyId = await ResolvePartyAsync(connection, transaction, tenantId, externalIdentityId, request.CustomerPartyId, request.SiteId, ct);
        var effectiveEntityId = request.LegalEntityId == Guid.Empty
            ? await ScalarGuidAsync(connection, transaction, "select id from platform.legal_entity where tenant_id=$1 and status='Active' order by id asc limit 1", ct, tenantId.Value) ?? throw new SupportException("support.legal_entity_not_found")
            : request.LegalEntityId;
        await EnsureLegalEntityAsync(connection, transaction, tenantId, effectiveEntityId, ct);
        var existing = await ScalarGuidAsync(connection, transaction, "select id from business_support.support_case where tenant_id=$1 and creation_idempotency_key=$2", ct, tenantId.Value, $"portal:{externalIdentityId:D}:{idempotencyKey.Trim()}");
        if (existing is { } duplicate)
        {
            var duplicateSummary = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, duplicate, ct) ?? throw new SupportException("support.portal_case_not_found");
            var duplicateMessages = await ReadMessagesAsync(connection, transaction, tenantId, duplicate, ct);
            var duplicateAttachments = await ReadAttachmentsAsync(connection, transaction, tenantId, duplicate, ct);
            await transaction.CommitAsync(ct);
            return new(duplicateSummary, duplicateMessages, duplicateAttachments);
        }
        var caseId = Guid.CreateVersion7(); var conversationId = Guid.CreateVersion7(); var messageId = Guid.CreateVersion7(); var now = clock.GetUtcNow(); var number = $"SUP-{caseId.ToString("N")[..12].ToUpperInvariant()}";
        await using (var insert = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,subject,status,priority,severity,channel,creation_idempotency_key,created_by,created_at,updated_at,site_id,requester_external_identity_id) values($1,$2,$3,$4,$5,$6,'Open','Normal','Normal','Portal',$7,$8,$9,$9,$10,$11)", connection, transaction))
        { Add(insert, tenantId.Value, caseId, effectiveEntityId, number, partyId, request.Subject.Trim(), $"portal:{externalIdentityId:D}:{idempotencyKey.Trim()}", externalIdentityId, now, (object?)request.SiteId ?? DBNull.Value, externalIdentityId); await insert.ExecuteNonQueryAsync(ct); }
        await using (var conversation = new NpgsqlCommand("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,'Portal',$4,$5,$5)", connection, transaction)) { Add(conversation, tenantId.Value, conversationId, caseId, $"portal:{externalIdentityId:D}:{caseId:D}", now); await conversation.ExecuteNonQueryAsync(ct); }
        await using (var message = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at,channel) values($1,$2,$3,$4,'Customer','Customer',null,$5,$6,$7,'Portal')", connection, transaction)) { Add(message, tenantId.Value, messageId, conversationId, caseId, request.Description.Trim(), $"portal-case:{externalIdentityId:D}:{idempotencyKey.Trim()}", now); await message.ExecuteNonQueryAsync(ct); }
        await using (var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,null,'Open','portal_created',$4,$5)", connection, transaction)) { Add(history, tenantId.Value, Guid.CreateVersion7(), caseId, externalIdentityId, now); await history.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
        return await GetCaseAsync(tenantId, externalIdentityId, caseId, ct) ?? throw new SupportException("support.portal_case_not_found");
    }

    public async Task<PortalMessageView> ReplyAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, string text, string idempotencyKey, CancellationToken ct)
    {
        ValidateText(text, 20000, "support.message_required");
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new SupportException("support.idempotency_required");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var authorized = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct) ?? throw new SupportException("support.portal_case_not_found");
        var key = $"portal-reply:{externalIdentityId:D}:{idempotencyKey.Trim()}";
        await using var duplicate = new NpgsqlCommand("select id,text_body,created_at from business_support.support_message where tenant_id=$1 and idempotency_key=$2", connection, transaction); Add(duplicate, tenantId.Value, key);
        await using var duplicateReader = await duplicate.ExecuteReaderAsync(ct);
        if (await duplicateReader.ReadAsync(ct)) { var result = new PortalMessageView(duplicateReader.GetGuid(0), duplicateReader.GetString(1), duplicateReader.GetFieldValue<DateTimeOffset>(2)); await duplicateReader.CloseAsync(); await transaction.CommitAsync(ct); return result; }
        await duplicateReader.CloseAsync();
        var conversationId = await ScalarGuidAsync(connection, transaction, "select id from business_support.support_conversation where tenant_id=$1 and case_id=$2 order by last_activity_at desc,id desc limit 1", ct, tenantId.Value, caseId) ?? throw new SupportException("support.portal_case_not_found");
        var messageId = Guid.CreateVersion7(); var now = clock.GetUtcNow();
        await using (var insert = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at,channel) values($1,$2,$3,$4,'Customer','Customer',null,$5,$6,$7,'Portal')", connection, transaction)) { Add(insert, tenantId.Value, messageId, conversationId, caseId, text.Trim(), key, now); await insert.ExecuteNonQueryAsync(ct); }
        await using (var touch = new NpgsqlCommand("update business_support.support_case set status=case when status in ('Resolved','Closed') then 'Open' else status end,updated_at=$1 where tenant_id=$2 and id=$3", connection, transaction)) { Add(touch, now, tenantId.Value, caseId); await touch.ExecuteNonQueryAsync(ct); }
        await using (var conversation = new NpgsqlCommand("update business_support.support_conversation set last_activity_at=$1 where tenant_id=$2 and id=$3", connection, transaction)) { Add(conversation, now, tenantId.Value, conversationId); await conversation.ExecuteNonQueryAsync(ct); }
        await transaction.CommitAsync(ct);
        return new(messageId, text.Trim(), now);
    }

    public async Task<PortalAttachmentView> AttachReadyFileAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, AttachPortalFileRequest request, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var authorizedCase = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct);
        if (authorizedCase is null) throw new SupportException("support.portal_case_not_found");
        var file = await files.VerifyReadyReferenceAsync(tenantId, request.FileId, "support", "case", caseId, ct) ?? throw new SupportException("support.portal_attachment_not_ready");
        await using var insert = new NpgsqlCommand("insert into business_support.support_case_attachment(tenant_id,id,case_id,file_id,visibility,created_by) values($1,$2,$3,$4,'Customer',$5) on conflict(tenant_id,file_id) do nothing", connection, transaction);
        Add(insert, tenantId.Value, Guid.CreateVersion7(), caseId, file.FileRef, externalIdentityId);
        await insert.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return new(file.FileRef, string.Empty, file.ContentType, file.SizeBytes, file.Classification, clock.GetUtcNow(), null, null);
    }

    public async Task<PortalAttachmentView> UploadAttachmentAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, string originalName, string contentType, byte[] content, CancellationToken ct)
    {
        if (fileUploads is null) throw new SupportException("support.portal_attachment_unavailable");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var authorizedCase = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct);
        if (authorizedCase is null) throw new SupportException("support.portal_case_not_found");
        var uploaded = await fileUploads.UploadDirectAsync(tenantId, externalIdentityId, externalIdentityId, "support", "case", caseId, originalName, contentType, content, "internal", ct);
        await using var insert = new NpgsqlCommand("insert into business_support.support_case_attachment(tenant_id,id,case_id,file_id,visibility,created_by) values($1,$2,$3,$4,'Customer',$5) on conflict(tenant_id,file_id) do nothing", connection, transaction);
        Add(insert, tenantId.Value, Guid.CreateVersion7(), caseId, uploaded.FileRef, externalIdentityId);
        await insert.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return new(uploaded.FileRef, originalName, uploaded.ContentType, uploaded.SizeBytes, uploaded.Classification, clock.GetUtcNow(), null, null);
    }

    public async Task<(byte[] Content, string ContentType, string OriginalName)?> DownloadAttachmentAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, Guid fileId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct);
        var authorizedCase = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct);
        if (authorizedCase is null) throw new SupportException("support.portal_case_not_found");
        await using var check = new NpgsqlCommand("select 1 from business_support.support_case_attachment a left join business_support.support_message m on m.tenant_id=a.tenant_id and m.id=a.message_id where a.tenant_id=$1 and a.case_id=$2 and a.file_id=$3 and a.visibility='Customer' and (a.message_id is null or m.visibility='Customer')", connection, transaction);
        Add(check, tenantId.Value, caseId, fileId);
        var exists = await check.ExecuteScalarAsync(ct) is not null;
        await transaction.CommitAsync(ct);
        if (!exists) return null;
        return await files.ReadReadyContentAsync(tenantId, fileId, "support", "case", caseId, ct);
    }

    public async Task<IReadOnlyCollection<KnowledgeArticleView>> SearchPublicKnowledgeAsync(TenantId tenantId, string query, string? locale, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await using var command = new NpgsqlCommand("select id,slug,title,locale,category_id,ts_rank(to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')),plainto_tsquery('simple',$2)) from business_support.support_knowledge_article where tenant_id=$1 and status='Published' and audience in ('CustomerPortal','Public') and ($3='' or locale=$3) and ($2='' or to_tsvector('simple',coalesce(title,'') || ' ' || coalesce(body,'')) @@ plainto_tsquery('simple',$2)) order by 6 desc,id limit 50", connection, transaction); Add(command, tenantId.Value, query.Trim(), locale?.Trim() ?? ""); var result = new List<KnowledgeArticleView>(); await using var reader = await command.ExecuteReaderAsync(ct); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetDouble(5))); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<PortalCsatView> SubmitCsatAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, PortalCsatRequest request, CancellationToken ct)
    {
        if (request.Score is < 1 or > 5) throw new SupportException("support.csat_score_invalid");
        if (request.Comment is { Length: > 4000 }) throw new SupportException("support.csat_comment_too_long");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct); var authorizedCase = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct); if (authorizedCase is null) throw new SupportException("support.portal_case_not_found");
        await using var command = new NpgsqlCommand("insert into business_support.support_case_csat(tenant_id,id,case_id,score,comment,channel,external_identity_id) values($1,$2,$3,$4,$5,'Portal',$6) on conflict(tenant_id,case_id) do nothing returning id,score,comment,submitted_at", connection, transaction);
        Add(command, tenantId.Value, Guid.CreateVersion7(), caseId, request.Score, (object?)request.Comment?.Trim() ?? DBNull.Value, externalIdentityId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        PortalCsatView result;
        if (await reader.ReadAsync(ct))
        {
            result = new(reader.GetGuid(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3));
        }
        else
        {
            await reader.CloseAsync();
            await using var prior = new NpgsqlCommand("select id,score,comment,submitted_at from business_support.support_case_csat where tenant_id=$1 and case_id=$2", connection, transaction);
            Add(prior, tenantId.Value, caseId);
            await using var priorReader = await prior.ExecuteReaderAsync(ct);
            if (!await priorReader.ReadAsync(ct)) throw new SupportException("support.csat_not_found");
            result = new(priorReader.GetGuid(0), priorReader.GetInt32(1), priorReader.IsDBNull(2) ? null : priorReader.GetString(2), priorReader.GetFieldValue<DateTimeOffset>(3));
            await priorReader.CloseAsync();
        }
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<PortalAttachmentView?> GetAttachmentAsync(TenantId tenantId, Guid externalIdentityId, Guid caseId, Guid fileId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsurePrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct); var authorizedCase = await ReadAuthorizedCaseAsync(connection, transaction, tenantId, externalIdentityId, caseId, ct); if (authorizedCase is null) throw new SupportException("support.portal_case_not_found");
        await using var command = new NpgsqlCommand("select f.original_name,f.content_type,f.size,f.classification,a.created_at from business_support.support_case_attachment a join platform.file_record f on f.tenant_id=a.tenant_id and f.id=a.file_id left join business_support.support_message m on m.tenant_id=a.tenant_id and m.id=a.message_id where a.tenant_id=$1 and a.case_id=$2 and a.file_id=$3 and a.visibility='Customer' and (a.message_id is null or m.visibility='Customer') and f.owner_module='support' and f.owner_entity_type='case' and f.owner_entity_id=$2 and f.status='Ready'", connection, transaction); Add(command, tenantId.Value, caseId, fileId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); return null; } var name = reader.GetString(0); var contentType = reader.GetString(1); var size = reader.GetInt64(2); var classification = reader.GetString(3); var createdAt = reader.GetFieldValue<DateTimeOffset>(4); await reader.CloseAsync(); await transaction.CommitAsync(ct);
        var download = await files.CreateReadyDownloadAsync(tenantId, fileId, "support", "case", caseId, TimeSpan.FromMinutes(5), ct);
        return new(fileId, name, contentType, size, classification, createdAt, download?.Url, download?.ExpiresAt);
    }

    public async Task<PortalAccessScopeView> GrantAccessScopeAsync(TenantId tenantId, Guid actorId, GrantPortalAccessScopeRequest request, CancellationToken ct)
    {
        if (request.Role is not ("Requester" or "AccountAdmin") || (request.Role == "Requester" && request.SiteId is not null) || string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.portal_scope_invalid");
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct);
        await EnsurePrincipalIdentityAsync(connection, transaction, tenantId, request.ExternalIdentityId, ct); await EnsurePartyAsync(connection, transaction, tenantId, request.PartyId, ct);
        await using var command = new NpgsqlCommand("insert into business_support.support_portal_access_scope(tenant_id,id,external_identity_id,party_id,role,site_id,reason,granted_by) values($1,$2,$3,$4,$5,$6,$7,$8) on conflict do nothing returning id,external_identity_id,party_id,role,site_id,active,granted_at", connection, transaction); Add(command, tenantId.Value, Guid.CreateVersion7(), request.ExternalIdentityId, request.PartyId, request.Role, (object?)request.SiteId ?? DBNull.Value, request.Reason.Trim(), actorId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) throw new SupportException("support.portal_scope_exists"); var result = new PortalAccessScopeView(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetBoolean(5), reader.GetFieldValue<DateTimeOffset>(6)); await reader.CloseAsync(); await transaction.CommitAsync(ct); return result;
    }

    public async Task<PortalCaseExport?> ExportCaseAsync(TenantId tenantId, Guid actorId, Guid caseId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); var summary = await ReadInternalSummaryAsync(connection, transaction, tenantId, caseId, ct); if (summary is null) { await transaction.CommitAsync(ct); return null; } var messages = await ReadMessagesAsync(connection, transaction, tenantId, caseId, ct); var attachments = await ReadAttachmentsAsync(connection, transaction, tenantId, caseId, ct); var control = await ReadPrivacyAsync(connection, transaction, tenantId, caseId, ct); var now = clock.GetUtcNow(); await using var mark = new NpgsqlCommand("insert into business_support.support_case_privacy_control(tenant_id,case_id,last_exported_at) values($1,$2,$3) on conflict(tenant_id,case_id) do update set last_exported_at=excluded.last_exported_at", connection, transaction); Add(mark, tenantId.Value, caseId, now); await mark.ExecuteNonQueryAsync(ct); await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", actorId, null, "support", "support.case.exported", "support_case", caseId, null, JsonSerializer.Serialize(new { audience = "internal_export", messageCount = messages.Count, attachmentCount = attachments.Count, redacted = control.RedactedAt is not null }), "privacy_export", "support-privacy", Guid.CreateVersion7(), Activity.Current?.TraceId.ToString(), now, null), ct); await transaction.CommitAsync(ct); return new(new(summary, messages, attachments), now, control.RedactedAt is not null, control.LegalHold);
    }

    public async Task SetLegalHoldAsync(TenantId tenantId, Guid actorId, Guid caseId, SupportLegalHoldRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.privacy_reason_required"); await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseExistsAsync(connection, transaction, tenantId, caseId, ct); var now = clock.GetUtcNow(); await using var command = new NpgsqlCommand("insert into business_support.support_case_privacy_control(tenant_id,case_id,legal_hold,legal_hold_reason,legal_hold_set_by,legal_hold_set_at) values($1,$2,$3,$4,$5,$6) on conflict(tenant_id,case_id) do update set legal_hold=excluded.legal_hold,legal_hold_reason=excluded.legal_hold_reason,legal_hold_set_by=excluded.legal_hold_set_by,legal_hold_set_at=excluded.legal_hold_set_at", connection, transaction); Add(command, tenantId.Value, caseId, request.Enabled, request.Reason.Trim(), actorId, now); await command.ExecuteNonQueryAsync(ct); await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", actorId, null, "support", request.Enabled ? "support.case.legal_hold.enabled" : "support.case.legal_hold.disabled", "support_case", caseId, null, JsonSerializer.Serialize(new { request.Enabled }), request.Reason.Trim(), "support-privacy", Guid.CreateVersion7(), Activity.Current?.TraceId.ToString(), now, null), ct); await transaction.CommitAsync(ct);
    }

    public async Task RedactAsync(TenantId tenantId, Guid actorId, Guid caseId, SupportRedactionRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new SupportException("support.privacy_reason_required"); await using var connection = await dataSource.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenantId, ct); await EnsureCaseExistsAsync(connection, transaction, tenantId, caseId, ct); var privacy = await ReadPrivacyAsync(connection, transaction, tenantId, caseId, ct); if (privacy.LegalHold) throw new SupportException("support.privacy_legal_hold_active"); var now = clock.GetUtcNow(); const string redacted = "[Content redacted under Support privacy policy]"; await using (var message = new NpgsqlCommand("update business_support.support_message set text_body=$1,original_text_body=null,translated_text_body=null where tenant_id=$2 and case_id=$3", connection, transaction)) { Add(message, redacted, tenantId.Value, caseId); await message.ExecuteNonQueryAsync(ct); } await using (var update = new NpgsqlCommand("insert into business_support.support_case_privacy_control(tenant_id,case_id,redacted_at,redacted_by,redaction_reason) values($1,$2,$3,$4,$5) on conflict(tenant_id,case_id) do update set redacted_at=excluded.redacted_at,redacted_by=excluded.redacted_by,redaction_reason=excluded.redaction_reason", connection, transaction)) { Add(update, tenantId.Value, caseId, now, actorId, request.Reason.Trim()); await update.ExecuteNonQueryAsync(ct); } await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", actorId, null, "support", "support.case.redacted", "support_case", caseId, null, JsonSerializer.Serialize(new { reason = request.Reason.Trim() }), request.Reason.Trim(), "support-privacy", Guid.CreateVersion7(), Activity.Current?.TraceId.ToString(), now, null), ct); await transaction.CommitAsync(ct);
    }

    private static async Task<PortalCaseSummary?> ReadAuthorizedCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid externalIdentityId, Guid caseId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select c.id,c.case_number,c.customer_party_id,c.site_id,c.subject,c.status,c.created_at,c.updated_at from business_support.support_case c where c.tenant_id=$1 and c.id=$2 and (c.requester_external_identity_id=$3 or exists(select 1 from business_support.support_portal_access_scope s where s.tenant_id=c.tenant_id and s.external_identity_id=$3 and s.active and s.role='AccountAdmin' and s.party_id=c.customer_party_id and (s.site_id is null or s.site_id=c.site_id)))", connection, transaction); Add(command, tenantId.Value, caseId, externalIdentityId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null; var result = ReadSummary(reader); await reader.CloseAsync(); return result;
    }

    private static async Task<IReadOnlyCollection<PortalMessageView>> ReadMessagesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select id,text_body,created_at from business_support.support_message where tenant_id=$1 and case_id=$2 and visibility='Customer' order by created_at,id limit 500", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<PortalMessageView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2))); await reader.CloseAsync(); return result; }

    private static async Task<IReadOnlyCollection<PortalAttachmentView>> ReadAttachmentsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select a.file_id,f.original_name,f.content_type,f.size,f.classification,a.created_at from business_support.support_case_attachment a join platform.file_record f on f.tenant_id=a.tenant_id and f.id=a.file_id left join business_support.support_message m on m.tenant_id=a.tenant_id and m.id=a.message_id where a.tenant_id=$1 and a.case_id=$2 and a.visibility='Customer' and (a.message_id is null or m.visibility='Customer') and f.owner_module='support' and f.owner_entity_type='case' and f.owner_entity_id=$2 and f.status='Ready' order by a.created_at,a.id limit 100", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); var result = new List<PortalAttachmentView>(); while (await reader.ReadAsync(ct)) result.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5), null, null)); await reader.CloseAsync(); return result; }

    private static async Task<PortalCaseSummary?> ReadInternalSummaryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select id,case_number,customer_party_id,site_id,subject,status,created_at,updated_at from business_support.support_case where tenant_id=$1 and id=$2", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return null; var result = ReadSummary(reader); await reader.CloseAsync(); return result; }

    private static async Task<(bool LegalHold, DateTimeOffset? RedactedAt)> ReadPrivacyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid caseId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select legal_hold,redacted_at from business_support.support_case_privacy_control where tenant_id=$1 and case_id=$2", connection, transaction); Add(command, tenantId.Value, caseId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct)) return (false, null); DateTimeOffset? redactedAt = reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1); var result = (reader.GetBoolean(0), redactedAt); await reader.CloseAsync(); return result; }

    private static async Task<(Guid PartyId, string[] Roles)> ReadPrincipalAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid externalIdentityId, CancellationToken ct)
    { await using var command = new NpgsqlCommand("select i.linked_party_id,coalesce(array_agg(s.role) filter(where s.active),'{}') from business_support.support_external_identity i left join business_support.support_portal_access_scope s on s.tenant_id=i.tenant_id and s.external_identity_id=i.id where i.tenant_id=$1 and i.id=$2 and i.verification_state='Verified' group by i.linked_party_id", connection, transaction); Add(command, tenantId.Value, externalIdentityId); await using var reader = await command.ExecuteReaderAsync(ct); if (!await reader.ReadAsync(ct) || reader.IsDBNull(0)) { await reader.CloseAsync(); return default; } var result = (reader.GetGuid(0), reader.GetFieldValue<string[]>(1)); await reader.CloseAsync(); return result; }
    private static async Task EnsurePrincipalAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid externalIdentityId, CancellationToken ct) { var principal = await ReadPrincipalAsync(connection, transaction, tenantId, externalIdentityId, ct); if (principal == default || principal.Roles.Length == 0) throw new SupportException("support.portal_identity_not_authorized"); }
    private static async Task EnsurePrincipalIdentityAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid id, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select 1 from business_support.support_external_identity where tenant_id=$1 and id=$2 and verification_state='Verified'", c, t); Add(cmd, tenant.Value, id); if (await cmd.ExecuteScalarAsync(ct) is null) throw new SupportException("support.portal_identity_not_found"); }
    private static async Task<Guid> ResolvePartyAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid identity, Guid? requestedParty, Guid? site, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select coalesce($3::uuid,i.linked_party_id) from business_support.support_external_identity i where i.tenant_id=$1 and i.id=$2 and i.verification_state='Verified' and (i.linked_party_id is not null or exists(select 1 from business_support.support_portal_access_scope s where s.tenant_id=i.tenant_id and s.external_identity_id=i.id and s.active and s.role='AccountAdmin' and ($3::uuid is null or s.party_id=$3) and ($4::uuid is null or s.site_id is null or s.site_id=$4)) )", c, t); Add(cmd, tenant.Value, identity, (object?)requestedParty ?? DBNull.Value, (object?)site ?? DBNull.Value); var value = await cmd.ExecuteScalarAsync(ct); if (value is not Guid party) throw new SupportException("support.portal_scope_denied"); await using var check = new NpgsqlCommand("select exists(select 1 from business_support.support_portal_access_scope where tenant_id=$1 and external_identity_id=$2 and active and ((role='Requester' and party_id=$3 and site_id is null) or (role='AccountAdmin' and party_id=$3 and (site_id is null or site_id=$4))) )", c, t); Add(check, tenant.Value, identity, party, (object?)site ?? DBNull.Value); if (!Convert.ToBoolean(await check.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture)) throw new SupportException("support.portal_scope_denied"); return party; }
    private static async Task EnsurePartyAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid id, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select 1 from foundation_directory.party where tenant_id=$1 and id=$2", c, t); Add(cmd, tenant.Value, id); if (await cmd.ExecuteScalarAsync(ct) is null) throw new SupportException("support.party_not_found"); }
    private static async Task EnsureLegalEntityAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid id, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select 1 from platform.legal_entity where tenant_id=$1 and id=$2 and status='Active'", c, t); Add(cmd, tenant.Value, id); if (await cmd.ExecuteScalarAsync(ct) is null) throw new SupportException("support.legal_entity_not_found"); }
    private static async Task EnsureCaseExistsAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, Guid id, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select 1 from business_support.support_case where tenant_id=$1 and id=$2", c, t); Add(cmd, tenant.Value, id); if (await cmd.ExecuteScalarAsync(ct) is null) throw new SupportException("support.case_not_found"); }
    private static async Task<Guid?> ScalarGuidAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql, CancellationToken ct, params object?[] values) { await using var cmd = new NpgsqlCommand(sql, c, t); Add(cmd, values); var value = await cmd.ExecuteScalarAsync(ct); return value is Guid id ? id : null; }
    private static async Task<string?> ScalarStringAsync(NpgsqlConnection c, NpgsqlTransaction t, string sql, CancellationToken ct, params object?[] values) { await using var cmd = new NpgsqlCommand(sql, c, t); Add(cmd, values); var value = await cmd.ExecuteScalarAsync(ct); return value is string s ? s : null; }
    private static PortalCaseSummary ReadSummary(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.GetString(4), Enum.Parse<SupportCaseStatus>(r.GetString(5)), r.GetFieldValue<DateTimeOffset>(6), r.GetFieldValue<DateTimeOffset>(7));
    private static void ValidateText(string? value, int max, string code) { if (string.IsNullOrWhiteSpace(value) || value.Length > max) throw new SupportException(code); }
    private static async Task SetTenantAsync(NpgsqlConnection c, NpgsqlTransaction t, TenantId tenant, CancellationToken ct) { await using var cmd = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", c, t); Add(cmd, tenant.Value.ToString("D")); await cmd.ExecuteNonQueryAsync(ct); }
    private static void Add(NpgsqlCommand c, params object?[] values) { foreach (var value in values) c.Parameters.AddWithValue(value ?? DBNull.Value); }
}
