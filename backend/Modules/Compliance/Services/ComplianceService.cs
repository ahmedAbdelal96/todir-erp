using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Modules.Compliance.Contracts;
using Npgsql;
using Core.Services;
using Shared.Contracts.Invoicing;
using Shared.Primitives.Identifiers;

namespace Modules.Compliance.Services;

public sealed class ComplianceService(NpgsqlDataSource dataSource, IInvoiceComplianceSnapshotCapability invoices,
    IComplianceDocumentSigner signer, IComplianceSecretResolver secrets, IComplianceAdapterRegistry adapters, TimeProvider clock)
{
    private static readonly string[] CancellationStates = ["Submitted", "PendingValidation", "Valid"];
    private static readonly string[] ReconciliationStates = ["Submitted", "PendingValidation", "Valid", "Invalid", "Rejected", "CancelPending", "Unknown", "Cancelled"];
    public async Task<ComplianceConfigurationView> ConfigureSandboxAsync(TenantId tenantId, Guid actorId, Guid membershipId,
        ComplianceConfigurationRequest request, Guid correlationId, CancellationToken cancellationToken = default)
    {
        if (request.CountryCode != "EG" || request.ProviderCode != "eta-einvoicing" || request.Environment != "Sandbox")
            throw new ComplianceException("compliance.provider_scope_invalid", "Only the Egyptian ETA sandbox can be configured in this release.");
        if (string.IsNullOrWhiteSpace(request.ClientId) || string.IsNullOrWhiteSpace(request.ClientSecretReference) || string.IsNullOrWhiteSpace(request.SigningCertificateReference))
            throw new ComplianceException("compliance.provider_configuration_incomplete", "Client and signing certificate references are required.");
        if (request.Enabled)
        {
            if (!signer.IsAvailable) throw new ComplianceException("compliance.signer_not_configured", "The approved ETA signing provider is not configured.");
            var legalEntity = new LegalEntityId(request.LegalEntityId);
            _ = await secrets.ResolveAsync(tenantId, legalEntity, request.ClientSecretReference, cancellationToken);
            _ = await secrets.ResolveAsync(tenantId, legalEntity, request.SigningCertificateReference, cancellationToken);
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("""
            insert into business_compliance.provider_configuration(tenant_id,id,legal_entity_id,country_code,provider_code,environment,client_id,client_secret_ref,signing_certificate_ref,status,created_by,updated_by)
            values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$11)
            on conflict(tenant_id,legal_entity_id,country_code,provider_code,environment) do update set client_id=excluded.client_id,client_secret_ref=excluded.client_secret_ref,signing_certificate_ref=excluded.signing_certificate_ref,status=excluded.status,version=business_compliance.provider_configuration.version+1,updated_by=excluded.updated_by,updated_at=now()
            returning id,version,status
            """, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(id); command.Parameters.AddWithValue(request.LegalEntityId); command.Parameters.AddWithValue(request.CountryCode); command.Parameters.AddWithValue(request.ProviderCode); command.Parameters.AddWithValue(request.Environment); command.Parameters.AddWithValue(request.ClientId.Trim()); command.Parameters.AddWithValue(request.ClientSecretReference.Trim()); command.Parameters.AddWithValue(request.SigningCertificateReference.Trim()); command.Parameters.AddWithValue(request.Enabled ? "Enabled" : "Disabled"); command.Parameters.AddWithValue(actorId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var configuredId = reader.GetGuid(0); var version = reader.GetInt64(1); var status = reader.GetString(2);
        await reader.CloseAsync();
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, new(Guid.CreateVersion7(), tenantId, request.LegalEntityId, null, "User", actorId, membershipId,
            "compliance", "provider.configuration.changed", "provider_configuration", configuredId, null,
            JsonSerializer.Serialize(new { countryCode = request.CountryCode, providerCode = request.ProviderCode, environment = request.Environment, status, version }), null, "api", correlationId, null, clock.GetUtcNow(), null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(configuredId, request.LegalEntityId, request.CountryCode, request.ProviderCode, request.Environment, status, version);
    }
    public async Task<ComplianceSubmissionView> PrepareAndSubmitAsync(TenantId tenantId, Guid legalEntityId, Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await invoices.GetInvoiceComplianceSnapshotAsync(tenantId, legalEntityId, invoiceId, cancellationToken)
            ?? throw new ComplianceException("compliance.invoice_snapshot_missing", "The finalized invoice snapshot was not found.");
        if (snapshot.LegalEntityId != legalEntityId || snapshot.InvoiceId != invoiceId)
            throw new ComplianceException("compliance.invoice_snapshot_scope_mismatch", "The invoice snapshot does not match the requested legal entity.");

        string? correctionExternalDocumentId = null;
        if (snapshot.CorrectionSourceInvoiceId is { } originalInvoiceId)
        {
            var original = await FindAsync(tenantId, legalEntityId, originalInvoiceId, "Invoice", cancellationToken)
                ?? await FindAsync(tenantId, legalEntityId, originalInvoiceId, "DebitNote", cancellationToken);
            if (original?.State != ComplianceDocumentState.Valid || string.IsNullOrWhiteSpace(original.Value.View.ExternalDocumentId))
                throw new ComplianceException("compliance.correction_source_not_valid", "A correction can be submitted only after its original authority document is valid and identified.");
            correctionExternalDocumentId = original.Value.View.ExternalDocumentId;
        }
        var adapter = adapters.Resolve("EG", "eta-einvoicing");
        var document = adapter.TransformAndValidate(snapshot, correctionExternalDocumentId);
        if (document.Issues.Count > 0)
            throw new ComplianceException(document.Issues[0].Code, document.Issues[0].Message);
        var idempotency = $"{tenantId.Value:N}:{legalEntityId:N}:{invoiceId:N}:{document.DocumentType}:{document.SnapshotHash}";
        var existing = await FindAsync(tenantId, legalEntityId, invoiceId, document.DocumentType, cancellationToken);
        if (existing is not null)
        {
            if (existing.Value.SnapshotHash != document.SnapshotHash || existing.Value.PayloadHash != document.PayloadHash)
                throw new ComplianceException("compliance.immutable_snapshot_conflict", "A different payload already exists for this finalized invoice.");
            if (existing.Value.State is ComplianceDocumentState.Submitted or ComplianceDocumentState.PendingValidation or ComplianceDocumentState.Valid or ComplianceDocumentState.Invalid or ComplianceDocumentState.Rejected or ComplianceDocumentState.Cancelled or ComplianceDocumentState.Unknown)
                return existing.Value.View;
        }

        var credentials = await GetProviderCredentialsAsync(tenantId, legalEntityId, cancellationToken);
        var signature = await signer.SignCadesBesAsync(tenantId, new LegalEntityId(legalEntityId), Encoding.UTF8.GetBytes(document.CanonicalContent),
            credentials.SigningCertificateReference, cancellationToken);
        var id = existing?.Id ?? Guid.CreateVersion7();
        var lease = Guid.CreateVersion7();
        var correlationId = Guid.CreateVersion7();
        var attemptNumber = await ClaimAsync(tenantId, legalEntityId, invoiceId, id, document, idempotency, lease, correlationId, cancellationToken);
        if (attemptNumber is null)
            return await GetRequiredAsync(tenantId, legalEntityId, invoiceId, document.DocumentType, cancellationToken);

        ComplianceExternalResult result;
        try { result = await adapter.SubmitAsync(document, signature, idempotency, credentials, cancellationToken); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        { result = new(ComplianceDocumentState.Unknown, SafeCode: "compliance.provider_outcome_unknown", SafeMessage: "The provider outcome could not be confirmed. Reconciliation is required before retrying."); }
        await CompleteAsync(tenantId, id, lease, attemptNumber.Value, correlationId, result, cancellationToken);
        return await GetRequiredAsync(tenantId, legalEntityId, invoiceId, document.DocumentType, cancellationToken);
    }

    public async Task<ComplianceSubmissionView> GetAsync(TenantId tenantId, Guid legalEntityId, Guid invoiceId, CancellationToken cancellationToken = default)
    {
        var existing = await GetByInvoiceAsync(tenantId, legalEntityId, invoiceId, cancellationToken);
        if (existing is not null) return existing;
        var configured = await HasEnabledProviderConfigurationAsync(tenantId, legalEntityId, cancellationToken);
        return new(invoiceId, legalEntityId, "eta-einvoicing", "Invoice",
            configured ? ComplianceDocumentState.NotSubmitted : ComplianceDocumentState.NotConfigured,
            null, null, null, null, clock.GetUtcNow());
    }

    private async Task<bool> HasEnabledProviderConfigurationAsync(TenantId tenant, Guid legalEntityId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("select exists(select 1 from business_compliance.provider_configuration where tenant_id=$1 and legal_entity_id=$2 and country_code='EG' and provider_code='eta-einvoicing' and environment='Sandbox' and status='Enabled')", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId);
        var configured = (bool)(await command.ExecuteScalarAsync(ct) ?? false);
        await transaction.CommitAsync(ct);
        return configured;
    }

    public async Task<ComplianceSubmissionView> ReconcileAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        Guid invoiceId, Guid correlationId, CancellationToken cancellationToken = default)
    {
        var snapshot = await invoices.GetInvoiceComplianceSnapshotAsync(tenantId, legalEntityId, invoiceId, cancellationToken)
            ?? throw new ComplianceException("compliance.invoice_snapshot_missing", "The finalized invoice snapshot was not found.");
        var current = await FindAsync(tenantId, legalEntityId, invoiceId, snapshot.DocumentType, cancellationToken)
            ?? throw new ComplianceException("compliance.submission_not_found", "The compliance submission was not found.");
        if (current.State is ComplianceDocumentState.NotSubmitted or ComplianceDocumentState.Ready or ComplianceDocumentState.FailedRetryable)
            throw new ComplianceException("compliance.reconciliation_not_available", "This document has no authority submission to reconcile.");
        var credentials = await GetProviderCredentialsAsync(tenantId, legalEntityId, cancellationToken);
        var lease = Guid.CreateVersion7();
        var attemptNumber = await ClaimOperationAsync(tenantId, actorId, membershipId, current.Id, "Reconcile", current.State, lease, correlationId, cancellationToken);
        if (attemptNumber is null) return (await FindAsync(tenantId, legalEntityId, invoiceId, snapshot.DocumentType, cancellationToken))!.Value.View;

        ComplianceExternalResult result;
        try
        {
            result = await adapters.Resolve("EG", "eta-einvoicing").ReconcileAsync(snapshot.DocumentNumber, snapshot.DocumentDate,
                current.View.ExternalSubmissionId, current.View.ExternalDocumentId, credentials, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        { result = new(ComplianceDocumentState.Unknown, SafeCode: "compliance.reconciliation_outcome_unknown", SafeMessage: "The authority status could not be confirmed. Reconciliation remains required."); }
        await CompleteOperationAsync(tenantId, current.Id, lease, attemptNumber.Value, correlationId, current.State, result, cancellationToken);
        return (await FindAsync(tenantId, legalEntityId, invoiceId, snapshot.DocumentType, cancellationToken))!.Value.View;
    }

    public async Task<ComplianceSubmissionView> CancelAsync(TenantId tenantId, Guid actorId, Guid membershipId, Guid legalEntityId,
        Guid invoiceId, string reason, Guid correlationId, CancellationToken cancellationToken = default)
    {
        var current = await GetByInvoiceAsync(tenantId, legalEntityId, invoiceId, cancellationToken)
            ?? throw new ComplianceException("compliance.submission_not_found", "The compliance submission was not found.");
        if (current.State is not (ComplianceDocumentState.Submitted or ComplianceDocumentState.PendingValidation or ComplianceDocumentState.Valid) ||
            string.IsNullOrWhiteSpace(current.ExternalDocumentId))
            throw new ComplianceException("compliance.cancellation_not_available", "The submitted authority document cannot be cancelled in its current state.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3 || reason.Length > 500)
            throw new ComplianceException("compliance.cancellation_reason_required", "A clear cancellation reason is required.");
        var existing = await FindAsync(tenantId, legalEntityId, invoiceId, current.DocumentType, cancellationToken)
            ?? throw new ComplianceException("compliance.submission_not_found", "The compliance submission was not found.");
        var credentials = await GetProviderCredentialsAsync(tenantId, legalEntityId, cancellationToken);
        var lease = Guid.CreateVersion7();
        var attemptNumber = await ClaimOperationAsync(tenantId, actorId, membershipId, existing.Id, "Cancel", existing.State, lease, correlationId, cancellationToken);
        if (attemptNumber is null) return (await FindAsync(tenantId, legalEntityId, invoiceId, current.DocumentType, cancellationToken))!.Value.View;

        ComplianceExternalResult result;
        try { result = await adapters.Resolve("EG", "eta-einvoicing").CancelAsync(current.ExternalDocumentId, reason.Trim(), credentials, cancellationToken); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        { result = new(ComplianceDocumentState.Unknown, current.ExternalSubmissionId, current.ExternalDocumentId, SafeCode: "eta.cancellation_outcome_unknown", SafeMessage: "The cancellation outcome is unknown. Reconcile before retrying."); }
        if (result.State == ComplianceDocumentState.Rejected) result = result with { State = existing.State };
        await CompleteOperationAsync(tenantId, existing.Id, lease, attemptNumber.Value, correlationId, existing.State, result, cancellationToken);
        return (await FindAsync(tenantId, legalEntityId, invoiceId, current.DocumentType, cancellationToken))!.Value.View;
    }

    private async Task<int?> ClaimOperationAsync(TenantId tenant, Guid actorId, Guid membershipId, Guid submissionId, string operation,
        ComplianceDocumentState previousState, Guid lease, Guid correlationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        var requestHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{operation}:{submissionId:N}:{previousState}")));
        await using var claim = new NpgsqlCommand("update business_compliance.document_submission set state=case when $4='Cancel' then 'CancelPending' else state end,attempt_count=attempt_count+1,operation_lease_id=$3,operation_lease_until=$5,active_operation=$4,updated_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and state=any($6) and (operation_lease_until is null or operation_lease_until < now()) returning attempt_count", connection, transaction);
        claim.Parameters.AddWithValue(tenant.Value); claim.Parameters.AddWithValue(submissionId); claim.Parameters.AddWithValue(lease); claim.Parameters.AddWithValue(operation);
        claim.Parameters.AddWithValue(clock.GetUtcNow().AddMinutes(2));
        claim.Parameters.AddWithValue(operation == "Cancel" ? CancellationStates : ReconciliationStates);
        var rawAttempt = await claim.ExecuteScalarAsync(ct);
        if (rawAttempt is null or DBNull) { await transaction.CommitAsync(ct); return null; }
        var attemptNumber = Convert.ToInt32(rawAttempt, System.Globalization.CultureInfo.InvariantCulture);
        await using (var attempt = new NpgsqlCommand("insert into business_compliance.submission_attempt(tenant_id,id,submission_id,attempt_number,operation,request_hash,result_class,started_at,correlation_id) values($1,$2,$3,$4,$5,$6,'Started',$7,$8)", connection, transaction))
        {
            attempt.Parameters.AddWithValue(tenant.Value); attempt.Parameters.AddWithValue(Guid.CreateVersion7()); attempt.Parameters.AddWithValue(submissionId);
            attempt.Parameters.AddWithValue(attemptNumber); attempt.Parameters.AddWithValue(operation); attempt.Parameters.AddWithValue(requestHash);
            attempt.Parameters.AddWithValue(clock.GetUtcNow()); attempt.Parameters.AddWithValue(correlationId); await attempt.ExecuteNonQueryAsync(ct);
        }
        await using (var history = new NpgsqlCommand("insert into business_compliance.regulatory_state_history(tenant_id,id,submission_id,from_state,to_state,actor_kind,actor_id,reason_code,occurred_at,correlation_id) values($1,$2,$3,$4,$5,'User',$6,$7,$8,$9)", connection, transaction))
        {
            history.Parameters.AddWithValue(tenant.Value); history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(submissionId);
            history.Parameters.AddWithValue(previousState.ToString()); history.Parameters.AddWithValue(operation == "Cancel" ? "CancelPending" : previousState.ToString());
            history.Parameters.AddWithValue(actorId); history.Parameters.AddWithValue($"compliance.{operation.ToLowerInvariant()}.requested");
            history.Parameters.AddWithValue(clock.GetUtcNow()); history.Parameters.AddWithValue(correlationId); await history.ExecuteNonQueryAsync(ct);
        }
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, new(Guid.CreateVersion7(), tenant, null, null, "User", actorId, membershipId,
            "compliance", $"document.{operation.ToLowerInvariant()}.requested", "document_submission", submissionId, null,
            JsonSerializer.Serialize(new { operation, previousState = previousState.ToString() }), null, "api", correlationId, null, clock.GetUtcNow(), null), ct);
        await transaction.CommitAsync(ct);
        return attemptNumber;
    }

    private async Task CompleteOperationAsync(TenantId tenant, Guid id, Guid lease, int attemptNumber, Guid correlationId,
        ComplianceDocumentState previousState, ComplianceExternalResult result, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await using var update = new NpgsqlCommand("update business_compliance.document_submission set state=$4,external_submission_id=coalesce($5,external_submission_id),external_document_id=coalesce($6,external_document_id),external_long_id=coalesce($7,external_long_id),cancelled_at=case when $4='Cancelled' then coalesce(cancelled_at,$8) else cancelled_at end,last_safe_error_code=$9,last_safe_error_message=$10,operation_lease_id=null,operation_lease_until=null,active_operation=null,updated_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and operation_lease_id=$3", connection, transaction);
        update.Parameters.AddWithValue(tenant.Value); update.Parameters.AddWithValue(id); update.Parameters.AddWithValue(lease); update.Parameters.AddWithValue(result.State.ToString());
        update.Parameters.AddWithValue((object?)result.SubmissionId ?? DBNull.Value); update.Parameters.AddWithValue((object?)result.DocumentId ?? DBNull.Value);
        update.Parameters.AddWithValue((object?)result.LongId ?? DBNull.Value); update.Parameters.AddWithValue((object?)result.OccurredAt?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime);
        update.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value); update.Parameters.AddWithValue((object?)result.SafeMessage ?? DBNull.Value);
        if (await update.ExecuteNonQueryAsync(ct) != 1)
            throw new ComplianceException("compliance.operation_lease_lost", "The regulatory operation lost its lease before completion.");
        var resultClass = result.State switch
        {
            ComplianceDocumentState.Unknown => "Unknown",
            ComplianceDocumentState.Rejected or ComplianceDocumentState.Invalid => "Rejected",
            ComplianceDocumentState.FailedRetryable => "Retryable",
            ComplianceDocumentState.Cancelled => "Cancelled",
            _ => "Reconciled"
        };
        await using (var attempt = new NpgsqlCommand("update business_compliance.submission_attempt set result_class=$4,completed_at=$5,safe_error_code=$6 where tenant_id=$1 and submission_id=$2 and attempt_number=$3", connection, transaction))
        {
            attempt.Parameters.AddWithValue(tenant.Value); attempt.Parameters.AddWithValue(id); attempt.Parameters.AddWithValue(attemptNumber);
            attempt.Parameters.AddWithValue(resultClass); attempt.Parameters.AddWithValue(clock.GetUtcNow()); attempt.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value);
            await attempt.ExecuteNonQueryAsync(ct);
        }
        await using (var history = new NpgsqlCommand("insert into business_compliance.regulatory_state_history(tenant_id,id,submission_id,from_state,to_state,actor_kind,reason_code,occurred_at,correlation_id) values($1,$2,$3,$4,$5,'Worker',$6,$7,$8)", connection, transaction))
        {
            history.Parameters.AddWithValue(tenant.Value); history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(id);
            history.Parameters.AddWithValue(previousState.ToString()); history.Parameters.AddWithValue(result.State.ToString());
            history.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value); history.Parameters.AddWithValue(clock.GetUtcNow());
            history.Parameters.AddWithValue(correlationId); await history.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<(Guid Id, string SnapshotHash, string PayloadHash, ComplianceDocumentState State, ComplianceSubmissionView View)?> FindAsync(TenantId tenant, Guid legalEntityId, Guid invoiceId, string type, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("select id,snapshot_hash,prepared_payload_hash,state,external_submission_id,external_document_id,last_safe_error_code,last_safe_error_message,updated_at,provider_code from business_compliance.document_submission where tenant_id=$1 and legal_entity_id=$2 and invoice_id=$3 and document_type=$4", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(legalEntityId); command.Parameters.AddWithValue(invoiceId); command.Parameters.AddWithValue(type);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); return null; }
        var state = Enum.Parse<ComplianceDocumentState>(reader.GetString(3));
        var view = new ComplianceSubmissionView(invoiceId, legalEntityId, reader.GetString(9), type, state, reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetFieldValue<DateTimeOffset>(8));
        var value = (reader.GetGuid(0), reader.GetString(1), reader.GetString(2), state, view);
        await reader.CloseAsync(); await transaction.CommitAsync(ct); return value;
    }

    private async Task<int?> ClaimAsync(TenantId tenant, Guid legalEntityId, Guid invoiceId, Guid id, PreparedComplianceDocument document, string key, Guid lease, Guid correlationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("""
            insert into business_compliance.document_submission(tenant_id,id,legal_entity_id,invoice_id,country_code,provider_code,document_type,snapshot_schema_version,snapshot_hash,prepared_payload_hash,internal_document_id,idempotency_key,correction_source_invoice_id,correction_source_external_document_id,state,attempt_count,lease_id,lease_until)
            values($1,$2,$3,$4,'EG','eta-einvoicing',$5,$6,$7,$8,$9,$10,$11,$12,'Submitting',1,$13,$14)
            on conflict(tenant_id,legal_entity_id,invoice_id,provider_code,document_type) do update
            set state='Submitting',attempt_count=business_compliance.document_submission.attempt_count+1,lease_id=excluded.lease_id,lease_until=excluded.lease_until,updated_at=now(),row_version=business_compliance.document_submission.row_version+1
            where business_compliance.document_submission.snapshot_hash=excluded.snapshot_hash and business_compliance.document_submission.prepared_payload_hash=excluded.prepared_payload_hash and business_compliance.document_submission.state in ('Ready','FailedRetryable')
              and (business_compliance.document_submission.lease_until is null or business_compliance.document_submission.lease_until < now())
            returning id,attempt_count
            """, connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(id); command.Parameters.AddWithValue(legalEntityId); command.Parameters.AddWithValue(invoiceId);
        command.Parameters.AddWithValue(document.DocumentType); command.Parameters.AddWithValue(document.SnapshotSchemaVersion); command.Parameters.AddWithValue(document.SnapshotHash); command.Parameters.AddWithValue(document.PayloadHash); command.Parameters.AddWithValue(document.InternalDocumentId); command.Parameters.AddWithValue(key); command.Parameters.AddWithValue((object?)document.CorrectionSourceInvoiceId ?? DBNull.Value); command.Parameters.AddWithValue((object?)document.CorrectionSourceExternalDocumentId ?? DBNull.Value); command.Parameters.AddWithValue(lease); command.Parameters.AddWithValue(clock.GetUtcNow().AddMinutes(2));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); return null; }
        var attemptNumber = reader.GetInt32(1);
        await reader.CloseAsync();
        await using (var attempt = new NpgsqlCommand("insert into business_compliance.submission_attempt(tenant_id,id,submission_id,attempt_number,operation,request_hash,result_class,started_at,correlation_id) values($1,$2,$3,$4,'Submit',$5,'Started',$6,$7)", connection, transaction))
        {
            attempt.Parameters.AddWithValue(tenant.Value); attempt.Parameters.AddWithValue(Guid.CreateVersion7()); attempt.Parameters.AddWithValue(id); attempt.Parameters.AddWithValue(attemptNumber); attempt.Parameters.AddWithValue(document.PayloadHash); attempt.Parameters.AddWithValue(clock.GetUtcNow()); attempt.Parameters.AddWithValue(correlationId);
            await attempt.ExecuteNonQueryAsync(ct);
        }
        await using (var history = new NpgsqlCommand("insert into business_compliance.regulatory_state_history(tenant_id,id,submission_id,from_state,to_state,actor_kind,occurred_at,correlation_id) values($1,$2,$3,null,'Submitting','Worker',$4,$5)", connection, transaction))
        {
            history.Parameters.AddWithValue(tenant.Value); history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(id); history.Parameters.AddWithValue(clock.GetUtcNow()); history.Parameters.AddWithValue(correlationId);
            await history.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return attemptNumber;
    }

    private async Task CompleteAsync(TenantId tenant, Guid id, Guid lease, int attemptNumber, Guid correlationId, ComplianceExternalResult result, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("update business_compliance.document_submission set state=$4,external_submission_id=coalesce($5,external_submission_id),external_document_id=coalesce($6,external_document_id),external_long_id=coalesce($7,external_long_id),accepted_at=case when $4 in ('Submitted','PendingValidation','Valid') then coalesce(accepted_at,$8) else accepted_at end,valid_at=case when $4='Valid' then coalesce(valid_at,$8) else valid_at end,last_safe_error_code=$9,last_safe_error_message=$10,lease_id=null,lease_until=null,updated_at=now(),row_version=row_version+1 where tenant_id=$1 and id=$2 and lease_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(id); command.Parameters.AddWithValue(lease); command.Parameters.AddWithValue(result.State.ToString());
        command.Parameters.AddWithValue((object?)result.SubmissionId ?? DBNull.Value); command.Parameters.AddWithValue((object?)result.DocumentId ?? DBNull.Value); command.Parameters.AddWithValue((object?)result.LongId ?? DBNull.Value); command.Parameters.AddWithValue((object?)result.OccurredAt?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime); command.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value); command.Parameters.AddWithValue((object?)result.SafeMessage ?? DBNull.Value);
        if (await command.ExecuteNonQueryAsync(ct) != 1)
            throw new ComplianceException("compliance.dispatch_lease_lost", "The submission attempt lost its dispatch lease before completion.");
        var resultClass = result.State switch
        {
            ComplianceDocumentState.Unknown => "Unknown",
            ComplianceDocumentState.Rejected or ComplianceDocumentState.Invalid => "Rejected",
            ComplianceDocumentState.FailedRetryable => "Retryable",
            ComplianceDocumentState.Cancelled => "Cancelled",
            _ => "Accepted"
        };
        await using (var attempt = new NpgsqlCommand("update business_compliance.submission_attempt set result_class=$4,completed_at=$5,safe_error_code=$6 where tenant_id=$1 and submission_id=$2 and attempt_number=$3", connection, transaction))
        {
            attempt.Parameters.AddWithValue(tenant.Value); attempt.Parameters.AddWithValue(id); attempt.Parameters.AddWithValue(attemptNumber); attempt.Parameters.AddWithValue(resultClass); attempt.Parameters.AddWithValue(clock.GetUtcNow()); attempt.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value);
            await attempt.ExecuteNonQueryAsync(ct);
        }
        await using (var history = new NpgsqlCommand("insert into business_compliance.regulatory_state_history(tenant_id,id,submission_id,from_state,to_state,actor_kind,reason_code,occurred_at,correlation_id) values($1,$2,$3,'Submitting',$4,'Worker',$5,$6,$7)", connection, transaction))
        {
            history.Parameters.AddWithValue(tenant.Value); history.Parameters.AddWithValue(Guid.CreateVersion7()); history.Parameters.AddWithValue(id); history.Parameters.AddWithValue(result.State.ToString()); history.Parameters.AddWithValue((object?)result.SafeCode ?? DBNull.Value); history.Parameters.AddWithValue(clock.GetUtcNow()); history.Parameters.AddWithValue(correlationId);
            await history.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<EtaProviderCredentials> GetProviderCredentialsAsync(TenantId tenant, Guid entity, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct); await SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("select client_id,client_secret_ref,signing_certificate_ref,environment from business_compliance.provider_configuration where tenant_id=$1 and legal_entity_id=$2 and country_code='EG' and provider_code='eta-einvoicing' and status='Enabled' and environment='Sandbox'", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entity);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) { await reader.CloseAsync(); await transaction.CommitAsync(ct); throw new ComplianceException("compliance.provider_not_configured", "An enabled ETA sandbox configuration is required."); }
        var clientId = reader.GetString(0); var secretReference = reader.GetString(1); var certificateReference = reader.GetString(2); var environment = reader.GetString(3);
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        var clientSecret = await secrets.ResolveAsync(tenant, new LegalEntityId(entity), secretReference, ct);
        return new(clientId, clientSecret, certificateReference, environment);
    }

    private async Task<ComplianceSubmissionView?> GetByInvoiceAsync(TenantId tenant, Guid entity, Guid invoice, CancellationToken ct)
    {
        foreach (var type in new[] { "Invoice", "CreditNote", "DebitNote" })
        {
            var found = await FindAsync(tenant, entity, invoice, type, ct);
            if (found is not null) return found.Value.View;
        }
        return null;
    }
    private async Task<ComplianceSubmissionView> GetRequiredAsync(TenantId tenant, Guid entity, Guid invoice, string type, CancellationToken ct) =>
        (await FindAsync(tenant, entity, invoice, type, ct))?.View ?? throw new ComplianceException("compliance.submission_not_found", "The compliance submission was not found.");
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant, CancellationToken ct)
    { await using var config = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); config.Parameters.AddWithValue(tenant.Value.ToString("D")); await config.ExecuteNonQueryAsync(ct); }
}
