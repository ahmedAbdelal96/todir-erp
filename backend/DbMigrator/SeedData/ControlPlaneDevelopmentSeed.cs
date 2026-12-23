using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Identity;
using Npgsql;

namespace DbMigrator.SeedData;

public sealed record ControlPlaneDevelopmentSeedSummary(Guid? OperatorIdentityId, int InquiryCount, int CustomerCount, string? OneTimePassword);

public static class ControlPlaneDevelopmentSeed
{
    private static readonly DateTimeOffset AsOf = DateTimeOffset.UtcNow;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string[] OperatorPermissions =
    [
        "control_plane.dashboard.read", "control_plane.inquiry.read", "control_plane.inquiry.manage",
        "control_plane.customer.read", "control_plane.customer.create", "control_plane.customer.manage", "control_plane.customer.assign",
        "control_plane.plan.read", "control_plane.plan.manage", "control_plane.plan.publish", "control_plane.trial.manage",
        "control_plane.subscription.read", "control_plane.subscription.manage", "control_plane.collection.read", "control_plane.collection.manage",
        "control_plane.collection.correct", "control_plane.access.restrict", "control_plane.access.restore",
        "control_plane.provisioning.create", "control_plane.provisioning.read", "control_plane.provisioning.retry",
        "control_plane.support.read", "control_plane.operator.manage", "control_plane.operations.read"
    ];

    public static async Task<ControlPlaneDevelopmentSeedSummary> RunAsync(NpgsqlConnection connection, CancellationToken cancellationToken = default)
    {
        DevelopmentSeedEnvironment.RequireSupported();
        var configuredPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD");
        if (!string.IsNullOrWhiteSpace(configuredPassword) && !PasswordPolicy.IsValid(configuredPassword)) throw new InvalidOperationException("SEED_DEFAULT_PASSWORD must satisfy the existing password policy for the Control Plane development operator.");
        var oneTimePassword = string.IsNullOrWhiteSpace(configuredPassword) ? GenerateTemporaryPassword() : null;
        var password = oneTimePassword ?? configuredPassword!;
        var tenant = PlatformSeed.Tenants.Single(item => item.Id == SeedIds.AtlasTenant);
        var operatorId = SeedIds.Stable("control-plane:development:operator");
        var workerAcceptanceOperatorId = SeedIds.Stable("control-plane:development:worker-acceptance-operator");
        var commercialOnlyOperatorId = SeedIds.Stable("control-plane:development:commercial-only-operator");
        var customerIds = new[]
        {
            SeedIds.Stable("control-plane:development:customer:website-demo"),
            SeedIds.Stable("control-plane:development:customer:website-trial"),
            SeedIds.Stable("control-plane:development:customer:referral-prospect"),
            SeedIds.Stable("control-plane:development:customer:former-customer")
        };
        await using var context = await SeedContext.OpenAsync(connection, tenant, AsOf, cancellationToken);
        try
        {
            Guid? seededOperatorId = null;
            {
                await context.ExecuteAsync("insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version) values($1,$2,'control-plane-operator@atlas.com','CONTROL-PLANE-OPERATOR@ATLAS.COM','control-plane-operator','Control Plane Development Operator',true,$3,true,'Active',$4,$5,1) on conflict(id) do nothing", cancellationToken, operatorId, tenant.Id, IdentityConventions.HashPassword(password), AsOf, SeedIds.Stable($"{operatorId:D}:security"));
                if (oneTimePassword is not null || !string.IsNullOrWhiteSpace(configuredPassword))
                {
                    await context.ExecuteAsync("update platform.identity set normalized_email='CONTROL-PLANE-OPERATOR@ATLAS.COM',password_hash=$2,must_change_password=true,mfa_enabled=false,mfa_secret_protected=null,security_stamp=gen_random_uuid(),version=version+1 where id=$1", cancellationToken, operatorId, IdentityConventions.HashPassword(password));
                    await context.ExecuteAsync("delete from platform.mfa_recovery_code where identity_id=$1", cancellationToken, operatorId);
                }
                await context.ExecuteAsync("insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,default_branch_id,locale,timezone,created_at,version) values($1,$2,$3,'Control Plane Development Operator','Active',$4,$5,'ar-EG','Africa/Cairo',$6,1) on conflict(id) do nothing", cancellationToken, SeedIds.Membership(tenant.Id, "control-plane-operator"), tenant.Id, operatorId, context.EntityId, context.BranchId, AsOf);
                var created = await context.ScalarAsync<bool>("with inserted as (insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason) values($1,$2,'Active',1,$1,'Development Seed Control Plane operator') on conflict(identity_id) do nothing returning 1) select exists(select 1 from inserted)", cancellationToken, operatorId, tenant.Id);
                await context.ExecuteAsync("insert into platform.control_plane_operator_permission(identity_id,permission_code,granted_by) select $1,permission,$1 from unnest($2::text[]) permission on conflict do nothing", cancellationToken, operatorId, OperatorPermissions);
                if (created)
                    await context.ExecuteAsync("insert into platform.control_plane_operator_audit(id,actor_identity_id,target_identity_id,action,after_json,reason) values($1,$2,$2,'Granted',jsonb_build_object('status','Active','permissions',to_jsonb($3::text[]),'version',1),'Development Seed Control Plane operator') on conflict(id) do nothing", cancellationToken, SeedIds.Stable("control-plane:development:operator:bootstrap-audit"), operatorId, OperatorPermissions);
                seededOperatorId = operatorId;
            }

            await context.ExecuteAsync("insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,mfa_enabled,status,created_at,security_stamp,version) values($1,$2,'control-plane-worker-acceptance@atlas.com','CONTROL-PLANE-WORKER-ACCEPTANCE@ATLAS.COM','control-plane-worker-acceptance','Control Plane Worker Acceptance Operator',true,$3,true,false,'Active',$4,$5,1) on conflict(id) do update set password_hash=excluded.password_hash,must_change_password=true,mfa_enabled=false,mfa_secret_protected=null,status='Active',security_stamp=gen_random_uuid(),version=platform.identity.version+1", cancellationToken, workerAcceptanceOperatorId, tenant.Id, IdentityConventions.HashPassword(password), AsOf, SeedIds.Stable($"{workerAcceptanceOperatorId:D}:security"));
            await context.ExecuteAsync("delete from platform.mfa_recovery_code where identity_id=$1", cancellationToken, workerAcceptanceOperatorId);
            await context.ExecuteAsync("insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,default_branch_id,locale,timezone,created_at,version) values($1,$2,$3,'Control Plane Worker Acceptance Operator','Active',$4,$5,'ar-EG','Africa/Cairo',$6,1) on conflict(id) do nothing", cancellationToken, SeedIds.Membership(tenant.Id, "control-plane-worker-acceptance-operator"), tenant.Id, workerAcceptanceOperatorId, context.EntityId, context.BranchId, AsOf);
            var acceptanceOperatorCreated = await context.ScalarAsync<bool>("with inserted as (insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason) values($1,$2,'Active',1,$1,'Dedicated Development Worker acceptance operator') on conflict(identity_id) do nothing returning 1) select exists(select 1 from inserted)", cancellationToken, workerAcceptanceOperatorId, tenant.Id);
            await context.ExecuteAsync("insert into platform.control_plane_operator_permission(identity_id,permission_code,granted_by) select $1,permission,$1 from unnest($2::text[]) permission on conflict do nothing", cancellationToken, workerAcceptanceOperatorId, OperatorPermissions);
            if (acceptanceOperatorCreated)
                await context.ExecuteAsync("insert into platform.control_plane_operator_audit(id,actor_identity_id,target_identity_id,action,after_json,reason) values($1,$2,$2,'Granted',jsonb_build_object('status','Active','permissions',to_jsonb($3::text[]),'version',1),'Dedicated Development Worker acceptance operator') on conflict(id) do nothing", cancellationToken, SeedIds.Stable("control-plane:development:worker-acceptance-operator:bootstrap-audit"), workerAcceptanceOperatorId, OperatorPermissions);

            await context.ExecuteAsync("insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,mfa_enabled,status,created_at,security_stamp,version) values($1,$2,'control-plane-commercial-only@atlas.com','CONTROL-PLANE-COMMERCIAL-ONLY@ATLAS.COM','control-plane-commercial-only','Control Plane Commercial-Only Acceptance Operator',true,$3,true,false,'Active',$4,$5,1) on conflict(id) do update set password_hash=excluded.password_hash,must_change_password=true,mfa_enabled=false,mfa_secret_protected=null,status='Active',security_stamp=gen_random_uuid(),version=platform.identity.version+1", cancellationToken, commercialOnlyOperatorId, tenant.Id, IdentityConventions.HashPassword(password), AsOf, SeedIds.Stable($"{commercialOnlyOperatorId:D}:security"));
            await context.ExecuteAsync("delete from platform.mfa_recovery_code where identity_id=$1", cancellationToken, commercialOnlyOperatorId);
            await context.ExecuteAsync("insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,default_branch_id,locale,timezone,created_at,version) values($1,$2,$3,'Control Plane Commercial-Only Acceptance Operator','Active',$4,$5,'ar-EG','Africa/Cairo',$6,1) on conflict(id) do nothing", cancellationToken, SeedIds.Membership(tenant.Id, "control-plane-commercial-only-operator"), tenant.Id, commercialOnlyOperatorId, context.EntityId, context.BranchId, AsOf);
            await context.ExecuteAsync("insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason) values($1,$2,'Active',1,$1,'Dedicated Development commercial-only boundary operator') on conflict(identity_id) do update set status='Active',permission_version=platform.control_plane_operator.permission_version+1,changed_by=excluded.changed_by,changed_at=now(),reason=excluded.reason", cancellationToken, commercialOnlyOperatorId, tenant.Id);
            await context.ExecuteAsync("delete from platform.control_plane_operator_permission where identity_id=$1", cancellationToken, commercialOnlyOperatorId);
            await context.ExecuteAsync("insert into platform.control_plane_operator_permission(identity_id,permission_code,granted_by) values($1,'control_plane.customer.read',$1)", cancellationToken, commercialOnlyOperatorId);

            await InsertCustomerAsync(context, customerIds[0], "Mona Hassan", "Nile Manufacturing", "mona@nile.example", "+201000000001", "Website", "New", "Prospect", cancellationToken);
            await InsertCustomerAsync(context, customerIds[1], "Omar Saleh", "Delta Retail Group", "omar@delta-retail.example", "+201000000002", "Website", "FollowingUp", "Prospect", cancellationToken);
            await InsertCustomerAsync(context, customerIds[2], "Salma Nabil", "Cedar Services", "salma@cedar.example", "+201000000003", "Referral", "Negotiating", "Prospect", cancellationToken);
            await InsertCustomerAsync(context, customerIds[3], "Hany Farid", "East Warehouse", "hany@east-warehouse.example", "+201000000004", "Referral", "ClosedLost", "FormerCustomer", cancellationToken);
            await InsertInquiryAsync(context, customerIds[0], "dev-control-plane-inquiry-demo", "Mona Hassan", "Nile Manufacturing", "mona@nile.example", "+201000000001", "Demo", "Interested in sales and inventory workflows", cancellationToken);
            await InsertInquiryAsync(context, customerIds[1], "dev-control-plane-inquiry-trial", "Omar Saleh", "Delta Retail Group", "omar@delta-retail.example", "+201000000002", "Trial", "Please contact me about a trial", cancellationToken);
            if (seededOperatorId is null)
            {
                await using var existingOperator = new NpgsqlCommand("select identity_id from platform.control_plane_operator where status='Active' order by created_at,identity_id limit 1", context.Connection, context.Transaction);
                if (await existingOperator.ExecuteScalarAsync(cancellationToken) is Guid existingIdentityId) seededOperatorId = existingIdentityId;
            }
            await context.CommitAsync(cancellationToken);
            return new(seededOperatorId, 2, 4, oneTimePassword);
        }
        catch
        {
            await context.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static Task<int> InsertCustomerAsync(SeedContext context, Guid id, string contact, string company, string email, string phone, string source, string stage, string status, CancellationToken cancellationToken) =>
        context.ExecuteAsync("insert into platform.control_plane_customer(id,contact_name,company_name,email,normalized_email,phone,normalized_phone,acquisition_source,stage,status,created_at,updated_at) values($1,$2,$3,$4,$4,$5,$5,$6,$7,$8,$9,$9) on conflict(id) do nothing", cancellationToken, id, contact, company, email, phone, source, stage, status, AsOf);

    private static async Task InsertInquiryAsync(SeedContext context, Guid customerId, string key, string contact, string company, string email, string phone, string requestType, string note, CancellationToken cancellationToken)
    {
        var normalized = new SeedInquiry(key, contact, company, email, phone, requestType, note);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized, JsonOptions))));
        var inquiryId = SeedIds.Stable($"control-plane:development:inquiry:{key}");
        await context.ExecuteAsync("insert into platform.control_plane_inquiry(id,customer_id,request_type,note,request_digest,idempotency_key,source,contact_name_snapshot,company_name_snapshot,email_snapshot,phone_snapshot,created_at) values($1,$2,$3,$4,$5,$6,'Website',$7,$8,$9,$10,$11) on conflict(idempotency_key) do nothing", cancellationToken, inquiryId, customerId, requestType, note, digest, key, contact, company, email, phone, AsOf);
        await context.ExecuteAsync("insert into platform.control_plane_operator_alert(id,operator_identity_id,alert_type,subject_id) select gen_random_uuid(),o.identity_id,'NewInquiry',$1 from platform.control_plane_operator o join platform.control_plane_operator_permission p using(identity_id) where o.status='Active' and p.permission_code='control_plane.inquiry.read' on conflict(operator_identity_id,alert_type,subject_id) do nothing", cancellationToken, inquiryId);
    }

    private static string GenerateTemporaryPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "aA7";

    private sealed record SeedInquiry(string IdempotencyKey, string ContactName, string? CompanyName, string? Email, string? Phone, string RequestType, string? Note);
}
