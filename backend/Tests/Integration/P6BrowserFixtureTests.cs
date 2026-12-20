using Core.Identity;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class P6BrowserFixtureTests
{
    [Fact]
    public async Task ProvisionAuthorizedNotificationBrowserIdentity()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the P6 Development fixture.");
        var tenantId = RequiredGuid("TODIR_P6_TEST_TENANT_ID"); var entityId = RequiredGuid("TODIR_P6_TEST_ENTITY_ID");
        var identityId = RequiredGuid("TODIR_P6_BROWSER_IDENTITY_ID"); var membershipId = RequiredGuid("TODIR_P6_BROWSER_MEMBERSHIP_ID"); var roleId = RequiredGuid("TODIR_P6_BROWSER_ROLE_ID"); var accountId = RequiredGuid("TODIR_P6_BROWSER_ACCOUNT_ID"); var metaAccountId = RequiredGuid("TODIR_P6_BROWSER_META_ACCOUNT_ID");
        var password = Environment.GetEnvironmentVariable("TODIR_P6_BROWSER_PASSWORD") ?? throw new InvalidOperationException("TODIR_P6_BROWSER_PASSWORD must come from ignored Development configuration.");
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        var domain = (string?)await new NpgsqlCommand("select login_domain from platform.tenant where id=$1 and status='Active'", connection) { Parameters = { new NpgsqlParameter { Value = tenantId } } }.ExecuteScalarAsync();
        if (string.IsNullOrWhiteSpace(domain)) throw new InvalidOperationException("The Development test tenant is unavailable.");
        var prefix = $"p6-browser-{identityId:N}"; var email = $"{prefix}@{domain}"; var name = "P6 Notification Acceptance";
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var supportCase = await ReadSupportCaseAsync(connection, transaction, tenantId, entityId);
            await ExecuteAsync(connection, transaction, "insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version) values($1,$2,$3,upper($3),$4,$5,true,$6,false,'Active',now(),$7,1)", identityId, tenantId, email, prefix, name, IdentityConventions.HashPassword(password), Guid.CreateVersion7());
            await ExecuteAsync(connection, transaction, "insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version) values($1,$2,$3,$4,'Active',$5,'ar','Africa/Cairo',now(),1)", membershipId, tenantId, identityId, name, entityId);
            await ExecuteAsync(connection, transaction, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,$3,$4,false,true,1)", roleId, tenantId, prefix, "P6 Notification Acceptance");
            await ExecuteAsync(connection, transaction, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'platform.organization.read'),($1,$2,'support.case.read')", tenantId, roleId);
            await ExecuteAsync(connection, transaction, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,'LegalEntity',$4)", tenantId, membershipId, roleId, entityId);
            await ExecuteAsync(connection, transaction, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,legal_entity_id,usage_module,usage_key) values($1,$2,'Email','Email','P6 browser controlled account','p6-acceptance@example.test','p6-browser-relay',1,true,$3,'support','case-update')", tenantId, accountId, entityId);
            await ExecuteAsync(connection, transaction, "insert into platform.communication_account(tenant_id,id,channel,provider,display_name,sender_reference,credential_reference,capabilities,enabled,legal_entity_id,usage_module,usage_key) values($1,$2,'WhatsApp','MetaWhatsApp','P6 webhook acceptance account','15550000006','p6-browser-webhook',1,true,$3,'support','case-update')", tenantId, metaAccountId, entityId);
            await ExecuteAsync(connection, transaction, "insert into platform.notification_occurrence(tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,policy_version_id,semantic_key,title_key,summary_key) values($1,$2,$3,'support','support_case',$4,$5,$6,$7,'support.notifications.caseAssigned','support.notifications.caseAssignedSummary')", tenantId, identityId, entityId, supportCase.CaseId, supportCase.RowVersion, roleId, $"p6-browser-{identityId:N}");
            await ExecuteAsync(connection, transaction, "insert into platform.notification_occurrence_recipient(tenant_id,notification_id,membership_id) values($1,$2,$3)", tenantId, identityId, membershipId);
            await ExecuteAsync(connection, transaction, "insert into platform.communication_outbound_operation(tenant_id,id,account_id,channel,provider,idempotency_key,recipient,text_body,status,provider_reference,created_at,sent_at,legal_entity_id,usage_module,usage_key,notification_id,recipient_membership_id) values($1,$2,$3,'Email','Email',$4,'p6-recipient@example.test','P6 controlled acceptance status','Sent','p6-browser-accepted-fixture',now(),now(),$5,'support','case-update',$6,$7)", tenantId, accountId, accountId, $"p6-browser-delivery-{identityId:N}", entityId, identityId, membershipId);
            await transaction.CommitAsync();
            Assert.Equal(email, (string?)await new NpgsqlCommand("select email from platform.identity where tenant_id=$1 and id=$2 and status='Active'", connection) { Parameters = { new NpgsqlParameter { Value = tenantId }, new NpgsqlParameter { Value = identityId } } }.ExecuteScalarAsync());
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    [Fact]
    public async Task RemoveAuthorizedNotificationBrowserIdentity()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION") ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for the P6 Development fixture cleanup.");
        var tenantId = RequiredGuid("TODIR_P6_TEST_TENANT_ID"); var identityId = RequiredGuid("TODIR_P6_BROWSER_IDENTITY_ID");
        var membershipId = RequiredGuid("TODIR_P6_BROWSER_MEMBERSHIP_ID"); var roleId = RequiredGuid("TODIR_P6_BROWSER_ROLE_ID"); var accountId = RequiredGuid("TODIR_P6_BROWSER_ACCOUNT_ID"); var metaAccountId = RequiredGuid("TODIR_P6_BROWSER_META_ACCOUNT_ID");
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, "delete from platform.communication_outbound_operation where tenant_id=$1 and notification_id=$2 and recipient_membership_id=$3", tenantId, identityId, membershipId);
        await ExecuteAsync(connection, transaction, "delete from platform.notification_occurrence_recipient where tenant_id=$1 and notification_id=$2 and membership_id=$3", tenantId, identityId, membershipId);
        await ExecuteAsync(connection, transaction, "delete from platform.notification_occurrence where tenant_id=$1 and id=$2", tenantId, identityId);
        await ExecuteAsync(connection, transaction, "delete from platform.notification_device where tenant_id=$1 and identity_id=$2", tenantId, identityId);
        await ExecuteAsync(connection, transaction, "delete from platform.mobile_session where tenant_id=$1 and identity_id=$2", tenantId, identityId);
        await ExecuteAsync(connection, transaction, "delete from platform.notification_channel_preference where tenant_id=$1 and membership_id=$2", tenantId, membershipId);
        await ExecuteAsync(connection, transaction, "delete from platform.communication_account where tenant_id=$1 and id=$2 and display_name='P6 browser controlled account'", tenantId, accountId);
        await ExecuteAsync(connection, transaction, "delete from platform.communication_account where tenant_id=$1 and id=$2 and display_name='P6 webhook acceptance account'", tenantId, metaAccountId);
        await ExecuteAsync(connection, transaction, "delete from platform.membership_role_assignment where tenant_id=$1 and membership_id=$2 and role_id=$3", tenantId, membershipId, roleId);
        await ExecuteAsync(connection, transaction, "delete from platform.role_permission where tenant_id=$1 and role_id=$2", tenantId, roleId);
        await ExecuteAsync(connection, transaction, "delete from platform.role where tenant_id=$1 and id=$2 and code like 'p6-browser-%' and is_system_template=false", tenantId, roleId);
        await ExecuteAsync(connection, transaction, "delete from platform.membership where tenant_id=$1 and id=$2 and identity_id=$3", tenantId, membershipId, identityId);
        await ExecuteAsync(connection, transaction, "delete from platform.identity where tenant_id=$1 and id=$2 and login_prefix like 'p6-browser-%'", tenantId, identityId);
        await transaction.CommitAsync();
    }

    private static async Task<(Guid CaseId, long RowVersion)> ReadSupportCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, Guid entityId)
    {
        await using var command = new NpgsqlCommand("select id,row_version from business_support.support_case where tenant_id=$1 and legal_entity_id=$2 order by created_at desc limit 1", connection, transaction);
        command.Parameters.AddWithValue(tenantId); command.Parameters.AddWithValue(entityId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("An owner-valid Development Support case is required for the notification browser fixture.");
        return (reader.GetGuid(0), reader.GetInt64(1));
    }

    private static Guid RequiredGuid(string name) => Guid.Parse(Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is required."));
    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        await command.ExecuteNonQueryAsync();
    }
}
