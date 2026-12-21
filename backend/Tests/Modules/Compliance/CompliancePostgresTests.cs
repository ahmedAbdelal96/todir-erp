using Npgsql;
using Xunit;

namespace Tests.Modules.Compliance;

public sealed class CompliancePostgresTests
{
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost", "::1"];
    [Fact]
    public async Task CanonicalDevelopmentDatabaseEnforcesForceRlsAndPersistsOwnedComplianceFacts()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_COMPLIANCE_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString), "TODIR_COMPLIANCE_TEST_CONNECTION must target canonical local todir as erp_app.");
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.Equal("todir", builder.Database, ignoreCase: true);
        Assert.Equal("erp_app", builder.Username, ignoreCase: true);
        Assert.Contains(builder.Host, LoopbackHosts, StringComparer.OrdinalIgnoreCase);

        var tenant = Guid.CreateVersion7();
        var otherTenant = Guid.CreateVersion7();
        var entity = Guid.CreateVersion7();
        var otherEntity = Guid.CreateVersion7();
        var submissionId = Guid.CreateVersion7();
        var attemptId = Guid.CreateVersion7();
        var historyId = Guid.CreateVersion7();
        var invoiceId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var correlationId = Guid.CreateVersion7();
        var hash = new string('a', 64);
        await using var dataSource = NpgsqlDataSource.Create(builder.ConnectionString);
        try
        {
            await using (var connection = await dataSource.OpenConnectionAsync())
            {
                await using var command = new NpgsqlCommand("select relrowsecurity,relforcerowsecurity from pg_class where oid='business_compliance.provider_configuration'::regclass", connection);
                await using var reader = await command.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.True(reader.GetBoolean(0));
                Assert.True(reader.GetBoolean(1));
            }

            await using (var connection = await dataSource.OpenConnectionAsync())
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await SetTenantAsync(connection, transaction, tenant);
                await using (var submission = new NpgsqlCommand("insert into business_compliance.document_submission(tenant_id,id,legal_entity_id,invoice_id,country_code,provider_code,document_type,snapshot_schema_version,snapshot_hash,prepared_payload_hash,internal_document_id,idempotency_key,state,attempt_count) values($1,$2,$3,$4,'EG','eta-einvoicing','Invoice',3,$5,$5,'COMPLIANCE-PG-TEST','compliance-pg-test-key','Unknown',1)", connection, transaction))
                {
                    submission.Parameters.AddWithValue(tenant); submission.Parameters.AddWithValue(submissionId); submission.Parameters.AddWithValue(entity); submission.Parameters.AddWithValue(invoiceId); submission.Parameters.AddWithValue(hash);
                    Assert.Equal(1, await submission.ExecuteNonQueryAsync());
                }
                await using (var attempt = new NpgsqlCommand("insert into business_compliance.submission_attempt(tenant_id,id,submission_id,attempt_number,operation,request_hash,result_class,started_at,completed_at,correlation_id) values($1,$2,$3,1,'Submit',$4,'Unknown',now(),now(),$5)", connection, transaction))
                {
                    attempt.Parameters.AddWithValue(tenant); attempt.Parameters.AddWithValue(attemptId); attempt.Parameters.AddWithValue(submissionId); attempt.Parameters.AddWithValue(hash); attempt.Parameters.AddWithValue(correlationId);
                    Assert.Equal(1, await attempt.ExecuteNonQueryAsync());
                }
                await using (var history = new NpgsqlCommand("insert into business_compliance.regulatory_state_history(tenant_id,id,submission_id,from_state,to_state,actor_kind,actor_id,reason_code,correlation_id) values($1,$2,$3,'Submitting','Unknown','Worker',$4,'test-double-outcome-unknown',$5)", connection, transaction))
                {
                    history.Parameters.AddWithValue(tenant); history.Parameters.AddWithValue(historyId); history.Parameters.AddWithValue(submissionId); history.Parameters.AddWithValue(actorId); history.Parameters.AddWithValue(correlationId);
                    Assert.Equal(1, await history.ExecuteNonQueryAsync());
                }
                await transaction.CommitAsync();
            }

            await using (var connection = await dataSource.OpenConnectionAsync())
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await SetTenantAsync(connection, transaction, tenant);
                Assert.Equal(1L, await CountAsync(connection, transaction, "select count(*) from business_compliance.document_submission where tenant_id=$1 and legal_entity_id=$2", tenant, entity));
                Assert.Equal(0L, await CountAsync(connection, transaction, "select count(*) from business_compliance.document_submission where tenant_id=$1 and legal_entity_id=$2", tenant, otherEntity));
                Assert.Equal(1L, await CountAsync(connection, transaction, "select count(*) from business_compliance.submission_attempt where tenant_id=$1 and submission_id=$2", tenant, submissionId));
                Assert.Equal(1L, await CountAsync(connection, transaction, "select count(*) from business_compliance.regulatory_state_history where tenant_id=$1 and submission_id=$2", tenant, submissionId));
                await transaction.CommitAsync();
            }
            await using (var connection = await dataSource.OpenConnectionAsync())
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await SetTenantAsync(connection, transaction, otherTenant);
                Assert.Equal(0L, await CountAsync(connection, transaction, "select count(*) from business_compliance.document_submission where tenant_id=$1 and id=$2", tenant, submissionId));
                await transaction.CommitAsync();
            }
        }
        finally
        {
            await using var connection = await dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await SetTenantAsync(connection, transaction, tenant);
            await transaction.CommitAsync();
        }
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenant)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.ToString("D")); await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Guid tenant, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenant); command.Parameters.AddWithValue(id);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
