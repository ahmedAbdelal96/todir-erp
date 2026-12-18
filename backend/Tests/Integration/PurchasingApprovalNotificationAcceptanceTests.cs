using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.Services;
using Core.Messaging;
using Core.Transactions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Purchasing.DTOs;
using Npgsql;
using RabbitMQ.Client;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

public sealed partial class ProjectsCrossModuleAcceptanceTests
{
    private static readonly JsonSerializerOptions PerformanceReportJsonOptions = new() { WriteIndented = true };
    private static readonly string[] ApprovalSecurityRlsTables =
    [
        "approval_request", "approval_responsibility_policy", "approval_responsibility_member",
        "approval_responsibility_history", "notification_occurrence", "notification_occurrence_recipient"
    ];

    [Fact(DisplayName = "EOE-P1-01 purchasing requisition flows through API, PostgreSQL, RabbitMQ Worker, notification, My Work and approval")]
    public async Task PurchasingApprovalNotificationAndMyWorkCompleteRealVerticalJourney()
    {
        var connectionString = RequireConnection();
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for Purchasing acceptance.");
        var brokerHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? throw new InvalidOperationException("RabbitMQ acceptance host is required.");
        var brokerPort = int.Parse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT")!, System.Globalization.CultureInfo.InvariantCulture);
        var brokerUser = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER")!;
        var brokerPassword = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD")!;
        var brokerVHost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST")!;
        var brokerContainer = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_CONTAINER")
            ?? throw new InvalidOperationException("The owned RabbitMQ acceptance container is required for interruption proof.");
        var requester = await FindAdminActorMembershipAsync(connectionString, AtlasTenant);
        var approver = await FindPermissionActorMembershipAsync(connectionString, AtlasTenant, requester.ActorId,
            AtlasEntity, "purchasing.request.approve");
        var supplier = await FindPartyAsync(connectionString, AtlasTenant, "Supplier");
        var periodStart = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var budgetPolicyId = Guid.CreateVersion7();
        var budgetBucketId = Guid.CreateVersion7();
        var planVersionId = (Guid)(await ScalarAsync(connectionString,
            "select id from business_planning.plan_version where tenant_id=$1 and state='Published' order by id limit 1", AtlasTenant.Value))!;
        await ExecuteAdminAsync(adminConnectionString,
            "insert into business_planning.budget_control_policy(tenant_id,id,legal_entity_id,name,mode,basis,threshold_percent,active,control_horizon,carryforward_mode,negative_budget_allowed,shadow_mode,opening_reconciled,effective_from) values($1,$2,$3,$4,'Warn','ActualOpenCommitmentProposed',100,true,'Monthly','None',false,false,true,$5)",
            AtlasTenant.Value, budgetPolicyId, AtlasEntity, $"EOE-P1 approval {Guid.CreateVersion7():N}", periodStart);
        await ExecuteAdminAsync(adminConnectionString,
            "insert into business_planning.budget_control_bucket(tenant_id,id,policy_id,plan_version_id,legal_entity_id,period_start,metric_code,dimension_key,original_budget,currency_code) values($1,$2,$3,$4,$5,$6,'OPEX','{}'::jsonb,1000000,'EGP')",
            AtlasTenant.Value, budgetBucketId, budgetPolicyId, planVersionId, AtlasEntity, periodStart);
        var correlation = Guid.CreateVersion7();
        var requisitionPath = $"/api/v1/purchasing/legal-entities/{AtlasEntity:D}/purchase-requisitions";
        var workPath = $"/api/v1/purchasing/legal-entities/{AtlasEntity:D}/my-work";
        var responsibilityPath = $"/api/v1/purchasing/legal-entities/{AtlasEntity:D}/approval-responsibility";
        await using (var runtimeRoleCheck = new NpgsqlConnection(connectionString))
        {
            await runtimeRoleCheck.OpenAsync();
            await using (var clearTenant = new NpgsqlCommand("select set_config('app.tenant_id','',false)", runtimeRoleCheck))
                await clearTenant.ExecuteScalarAsync();
            await using var role = new NpgsqlCommand("""
                select current_user, r.rolsuper, r.rolbypassrls,
                    (select bool_and(c.relrowsecurity and c.relforcerowsecurity)
                     from pg_class c join pg_namespace n on n.oid=c.relnamespace
                     where n.nspname='platform' and c.relname=any($1::text[])),
                    (select count(*) from platform.approval_request),
                    (select count(*) from platform.approval_responsibility_policy),
                    (select count(*) from platform.notification_occurrence),
                    (select count(*) from platform.notification_occurrence_recipient)
                from pg_roles r where r.rolname=current_user
                """, runtimeRoleCheck);
            role.Parameters.AddWithValue(ApprovalSecurityRlsTables);
            await using var reader = await role.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("erp_app", reader.GetString(0));
            Assert.False(reader.GetBoolean(1));
            Assert.False(reader.GetBoolean(2));
            Assert.True(reader.GetBoolean(3), "Approval and notification tables must enforce tenant RLS for the application role.");
            Assert.Equal(0L, reader.GetInt64(4));
            Assert.Equal(0L, reader.GetInt64(5));
            Assert.Equal(0L, reader.GetInt64(6));
            Assert.Equal(0L, reader.GetInt64(7));
        }
        Process? worker = null;

        using var factory = CreateFactory(connectionString);
        using var requesterClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await ResetAndLoginAsync(adminConnectionString, requesterClient, "admin@atlas.com");
        using (var sessionContext = await requesterClient.GetAsync("/api/v1/session/context"))
        {
            Assert.Equal(HttpStatusCode.OK, sessionContext.StatusCode);
            var activeSession = await ReadJsonAsync(sessionContext);
            Assert.Equal(requester.ActorId, activeSession.GetProperty("identityId").GetGuid());
            Assert.Equal(requester.MembershipId, activeSession.GetProperty("membershipId").GetGuid());
        }

        using (var responsibilityRead = await requesterClient.GetAsync(responsibilityPath))
        {
            Assert.Equal(HttpStatusCode.OK, responsibilityRead.StatusCode);
            var current = await ReadJsonAsync(responsibilityRead);
            var ineligibleMembershipId = (Guid)(await ScalarAsync(connectionString, """
                select m.id
                from platform.membership m
                join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                where m.tenant_id=$1 and m.status='Active' and m.id<>$2
                  and not exists(select 1 from platform.membership_role_assignment a
                    join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
                    join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id
                      and p.permission_code='purchasing.request.approve'
                    where a.tenant_id=m.tenant_id and a.membership_id=m.id
                      and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$3)))
                order by m.id limit 1
                """, AtlasTenant.Value, requester.MembershipId, AtlasEntity))!;
            var responsibilityCapability = factory.Services.GetRequiredService<IPlatformApprovalResponsibilityCapability>();
            var ineligibleAssignment = await Assert.ThrowsAsync<InvalidOperationException>(() => responsibilityCapability.SaveAsync(
                AtlasTenant, requester.ActorId, requester.MembershipId, AtlasEntity, "purchasing", "purchase_requisition",
                new("Individual", [ineligibleMembershipId], DateTimeOffset.UtcNow.AddMinutes(-1), null,
                    current.GetProperty("version").GetInt64(), "رفض مسؤول غير مخول")));
            Assert.Equal("platform.approval_responsibility_membership_ineligible", ineligibleAssignment.Message);
            var unchangedAfterInvalidAssignment = await responsibilityCapability.GetAsync(
                AtlasTenant, AtlasEntity, "purchasing", "purchase_requisition");
            Assert.Equal(current.GetProperty("version").GetInt64(), unchangedAfterInvalidAssignment.Version);

            using var save = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
            {
                AssignmentMode = "Individual", MembershipIds = new[] { approver.MembershipId },
                EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-2), EffectiveTo = (DateTimeOffset?)null,
                ExpectedVersion = current.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number ? version.GetInt64() : (long?)null,
                Reason = "تهيئة مسؤولية اعتماد طلبات الشراء للاختبار"
            });
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
            var saved = await ReadJsonAsync(save);
            Assert.Equal("Configured", saved.GetProperty("routingStatus").GetString());
        }

        var legacyRequisitionId = Guid.CreateVersion7();
        const long legacyVersion = 4;
        await ExecuteAdminAsync(adminConnectionString, """
            insert into business_purchasing.purchase_requisition
                (tenant_id,legal_entity_id,id,supplier_party_id,currency_code,requested_date,state,approval_state,
                 total_amount,row_version,created_by)
            values($1,$2,$3,$4,'EGP',current_date,'PendingApproval','Pending',1250,4,$5)
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId, supplier, requester.ActorId);
        await ExecuteAdminAsync(adminConnectionString, """
            insert into business_purchasing.purchase_requisition_line
                (tenant_id,legal_entity_id,requisition_id,id,sequence,unit_code,description,requested_quantity,unit_price)
            values($1,$2,$3,$4,1,'EA','Legacy approval recovery acceptance',1,1250)
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId, Guid.CreateVersion7());
        await ExecuteAdminAsync(adminConnectionString, """
            insert into business_purchasing.purchase_requisition_state_history
                (tenant_id,legal_entity_id,requisition_id,id,from_state,to_state,reason,actor_id)
            values($1,$2,$3,$4,'Draft','PendingApproval','Historical pending request', $5)
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId, Guid.CreateVersion7(), requester.ActorId);

        using (var legacyList = await requesterClient.GetAsync($"{responsibilityPath}/legacy-pending?page=1&pageSize=10"))
        {
            Assert.Equal(HttpStatusCode.OK, legacyList.StatusCode);
            var page = await ReadJsonAsync(legacyList);
            var item = Assert.Single(page.GetProperty("items").EnumerateArray(),
                value => value.GetProperty("id").GetGuid() == legacyRequisitionId);
            Assert.Equal(legacyVersion, item.GetProperty("version").GetInt64());
            Assert.Equal(1, item.GetProperty("lineCount").GetInt32());
        }
        using (var unauthorizedRecoveryClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true }))
        {
            await ResetAndLoginAsync(adminConnectionString, unauthorizedRecoveryClient, approver.Email);
            using var denied = await SendWithCsrfAsync(unauthorizedRecoveryClient, HttpMethod.Post,
                $"{responsibilityPath}/legacy-pending/{legacyRequisitionId:D}/recover",
                new { Version = legacyVersion, IdempotencyKey = $"legacy-denied:{legacyRequisitionId:D}", Reason = "محاولة غير مخولة" });
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        var recoveryCommand = new { Version = legacyVersion, IdempotencyKey = $"legacy-recovery:{legacyRequisitionId:D}", Reason = "استعادة طلب تاريخي معلق بعد التحقق من بياناته" };
        using (var recovered = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
            $"{responsibilityPath}/legacy-pending/{legacyRequisitionId:D}/recover", recoveryCommand))
        {
            Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
            Assert.Equal(legacyVersion + 1, await recovered.Content.ReadFromJsonAsync<long>());
        }
        using (var replay = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
            $"{responsibilityPath}/legacy-pending/{legacyRequisitionId:D}/recover", recoveryCommand))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal(legacyVersion + 1, await replay.Content.ReadFromJsonAsync<long>());
        }
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
            select count(*) from business_purchasing.purchase_requisition
            where tenant_id=$1 and legal_entity_id=$2 and id=$3 and state='PendingApproval'
              and approval_state='Pending' and row_version=$4 and created_by=$5 and approval_request_id is null
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId, legacyVersion + 1, requester.ActorId),
            System.Globalization.CultureInfo.InvariantCulture));
        var recoveredApproval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
            .GetAsync(AtlasTenant, (Guid)(await ScalarAsync(adminConnectionString, """
                select approval_request_id from business_purchasing.purchase_requisition
                where tenant_id=$1 and legal_entity_id=$2 and id=$3
                """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId))!, CancellationToken.None);
        Assert.NotNull(recoveredApproval);
        Assert.Equal(requester.ActorId, recoveredApproval!.RequestedBy);
        Assert.Equal(legacyVersion + 1, recoveredApproval.ResourceVersion);
        Assert.Equal("Pending", recoveredApproval.State);
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
            select count(*) from business_purchasing.purchase_requisition_state_history
            where tenant_id=$1 and legal_entity_id=$2 and requisition_id=$3 and actor_id=$4
              and to_state='PendingApproval' and reason like 'Approval binding recovered:%'
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId, requester.ActorId), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
            select count(*) from business_purchasing.purchase_requisition_command
            where tenant_id=$1 and legal_entity_id=$2 and requisition_id=$3 and command_type='RecoverApprovalBinding'
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId), System.Globalization.CultureInfo.InvariantCulture));
        await factory.Services.GetRequiredService<Modules.Purchasing.Services.PurchasingService>()
            .DecideRequisitionAsync(AtlasTenant, approver.ActorId, approver.MembershipId, AtlasEntity,
                legacyRequisitionId, new(legacyVersion + 1, $"legacy-recovery-close:{legacyRequisitionId:D}",
                    "إغلاق سيناريو الاستعادة بعد التحقق"), "Rejected", CancellationToken.None);
        Assert.Equal("Draft|Rejected", ((string)(await ScalarAsync(adminConnectionString, """
            select state || '|' || approval_state from business_purchasing.purchase_requisition
            where tenant_id=$1 and legal_entity_id=$2 and id=$3
            """, AtlasTenant.Value, AtlasEntity, legacyRequisitionId))!).Trim());

        worker = await StartProjectsWorkerAsync(connectionString, brokerHost, brokerPort, brokerUser, brokerPassword, brokerVHost);
        try
        {
            var inbox = factory.Services.GetRequiredService<IInboxStore>();
            var fencedMessageId = Guid.CreateVersion7();
            const string purchasingConsumer = "purchasing-approval-notification-worker";
            var firstClaim = await inbox.TryClaimFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant);
            Assert.Equal(InboxClaimStatus.Acquired, firstClaim.Status);
            Assert.NotNull(firstClaim.Generation);
            Assert.Equal(InboxClaimStatus.LeaseHeld,
                (await inbox.TryClaimFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant)).Status);
            await using (var expireClaim = new NpgsqlConnection(connectionString))
            {
                await expireClaim.OpenAsync();
                await SetTenantAsync(expireClaim, AtlasTenant);
                await using var expire = new NpgsqlCommand("update platform.inbox_message set lease_until=now()-interval '1 second' where tenant_id=$1 and consumer_endpoint=$2 and message_id=$3", expireClaim);
                expire.Parameters.AddWithValue(AtlasTenant.Value);
                expire.Parameters.AddWithValue(purchasingConsumer);
                expire.Parameters.AddWithValue(fencedMessageId);
                Assert.Equal(1, await expire.ExecuteNonQueryAsync());
            }
            var recoveredClaim = await inbox.TryClaimFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant);
            Assert.Equal(InboxClaimStatus.Acquired, recoveredClaim.Status);
            Assert.True(recoveredClaim.Generation!.Value > firstClaim.Generation!.Value);
            Assert.False(await inbox.MarkProcessedFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant, firstClaim.Generation.Value));
            Assert.False(await inbox.AbandonFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant, firstClaim.Generation.Value));
            Assert.True(await inbox.MarkProcessedFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant, recoveredClaim.Generation!.Value));
            Assert.Equal(InboxClaimStatus.AlreadyProcessed,
                (await inbox.TryClaimFencedAsync(purchasingConsumer, fencedMessageId, AtlasTenant)).Status);

            using var create = await PostWithCsrfAsync(requesterClient, requisitionPath, new
            {
                LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP",
                RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), ApprovalRequired = true,
                Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null,
                    UnitCode = "EA", Description = "EOE approval acceptance item", Quantity = 2m, UnitPrice = 175m } }
            });
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var requisitionId = Guid.Parse((await ReadJsonAsync(create)).GetString()!);
            using var draftRead = await requesterClient.GetAsync($"{requisitionPath}/{requisitionId:D}");
            Assert.Equal(HttpStatusCode.OK, draftRead.StatusCode);
            var draft = await ReadJsonAsync(draftRead);
            Assert.Equal("Draft", draft.GetProperty("state").GetString());
            using var submit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                $"{requisitionPath}/{requisitionId:D}/submit",
                new { Version = draft.GetProperty("version").GetInt64(), IdempotencyKey = $"eoe-submit:{requisitionId:D}" }, correlation);
            Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
            var submittedVersion = (await submit.Content.ReadFromJsonAsync<long>())!;

            using var approverClient = factory.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await ResetAndLoginAsync(adminConnectionString, approverClient, approver.Email);

            JsonElement recipientPage = default;
            var notificationArrived = await EventuallyAsync(async () =>
            {
                using var page = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50&unreadOnly=true");
                if (page.StatusCode != HttpStatusCode.OK) return false;
                recipientPage = await ReadJsonAsync(page);
                return recipientPage.GetProperty("items").EnumerateArray().Any(item => item.GetProperty("ownerEntityId").GetGuid() == requisitionId);
            }, TimeSpan.FromSeconds(90));
            Assert.True(notificationArrived, "The RabbitMQ Worker did not create the authorized approver's durable notification within 90 seconds.");
            var notification = recipientPage.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("ownerEntityId").GetGuid() == requisitionId);
            var notificationId = notification.GetProperty("id").GetGuid();
            Assert.True(recipientPage.GetProperty("unreadCount").GetInt64() > 0);

            // Drain seeded outbox history first, then prove the owner's committed requisition and outbox survive a real broker app outage.
            var interruptionId = Guid.Empty;
            await SetOwnedRabbitContainerAsync(brokerContainer, running: false);
            try
            {
                using var interruptedCreate = await PostWithCsrfAsync(requesterClient, requisitionPath, new
                {
                    LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP",
                    RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), ApprovalRequired = true,
                    Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null,
                        UnitCode = "EA", Description = "EOE broker recovery acceptance", Quantity = 1m, UnitPrice = 50m } }
                });
                Assert.Equal(HttpStatusCode.Created, interruptedCreate.StatusCode);
                interruptionId = Guid.Parse((await ReadJsonAsync(interruptedCreate)).GetString()!);
                using var interruptedDraftResponse = await requesterClient.GetAsync($"{requisitionPath}/{interruptionId:D}");
                var interruptedDraft = await ReadJsonAsync(interruptedDraftResponse);
                using var interruptedSubmit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                    $"{requisitionPath}/{interruptionId:D}/submit",
                    new { Version = interruptedDraft.GetProperty("version").GetInt64(), IdempotencyKey = $"eoe-broker-recovery:{interruptionId:D}" }, correlation);
                Assert.Equal(HttpStatusCode.OK, interruptedSubmit.StatusCode);
                await Task.Delay(TimeSpan.FromSeconds(2));
                Assert.Equal("Pending", Convert.ToString(await ScalarAsync(connectionString, """
                    select status from platform.outbox_message
                    where tenant_id=$1 and message_type='PurchaseRequisitionApprovalRequestedV1'
                      and causation_id=(select approval_request_id from business_purchasing.purchase_requisition
                                        where tenant_id=$1 and id=$2)
                    order by occurred_at desc limit 1
                    """, AtlasTenant.Value, interruptionId), System.Globalization.CultureInfo.InvariantCulture));
            }
            finally
            {
                await SetOwnedRabbitContainerAsync(brokerContainer, running: true);
            }

            var interruptedNotificationArrived = await EventuallyAsync(async () =>
            {
                using var page = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50&unreadOnly=true");
                if (page.StatusCode != HttpStatusCode.OK) return false;
                return (await ReadJsonAsync(page)).GetProperty("items").EnumerateArray()
                    .Any(item => item.GetProperty("ownerEntityId").GetGuid() == interruptionId);
            }, TimeSpan.FromSeconds(90));
            Assert.True(interruptedNotificationArrived, "The outbox event committed during broker interruption was not delivered after broker restoration.");
            using (var recoveryWorkPage = await approverClient.GetAsync($"/api/v1/purchasing/legal-entities/{AtlasEntity:D}/my-work?pageSize=50"))
            {
                Assert.Equal(HttpStatusCode.OK, recoveryWorkPage.StatusCode);
                var recoveryWorkItem = (await ReadJsonAsync(recoveryWorkPage)).GetProperty("items").EnumerateArray()
                    .Single(item => item.GetProperty("id").GetGuid() == interruptionId);
                using var completeInterruptionWork = await SendWithCsrfAsync(approverClient, HttpMethod.Post,
                    $"{requisitionPath}/{interruptionId:D}/approve",
                    new { Version = recoveryWorkItem.GetProperty("version").GetInt64(), IdempotencyKey = $"eoe-broker-recovery-decision:{interruptionId:D}", Reason = "Broker recovery acceptance" }, correlation);
                Assert.Equal(HttpStatusCode.OK, completeInterruptionWork.StatusCode);
            }

            using (var managerConfigurationResponse = await requesterClient.GetAsync(responsibilityPath))
            {
                var managerConfiguration = await ReadJsonAsync(managerConfigurationResponse);
                var expectedVersion = managerConfiguration.GetProperty("version").GetInt64();
                var expectedPolicyId = managerConfiguration.GetProperty("policyVersionId").GetGuid();
                using (var deniedRead = await approverClient.GetAsync(responsibilityPath))
                    Assert.Equal(HttpStatusCode.Forbidden, deniedRead.StatusCode);
                using (var deniedSave = await SendWithCsrfAsync(approverClient, HttpMethod.Put, responsibilityPath, new
                       {
                           AssignmentMode = "Individual", MembershipIds = new[] { approver.MembershipId },
                           EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-1), EffectiveTo = (DateTimeOffset?)null,
                           ExpectedVersion = expectedVersion, Reason = "محاولة تغيير غير مصرح بها"
                       }))
                    Assert.Equal(HttpStatusCode.Forbidden, deniedSave.StatusCode);
                using (var deniedRevoke = await SendWithCsrfAsync(approverClient, HttpMethod.Post,
                           $"{responsibilityPath}/revoke", new { ExpectedVersion = expectedVersion, Reason = "محاولة إلغاء غير مصرح بها" }))
                    Assert.Equal(HttpStatusCode.Forbidden, deniedRevoke.StatusCode);
                using var unchangedResponse = await requesterClient.GetAsync(responsibilityPath);
                var unchanged = await ReadJsonAsync(unchangedResponse);
                Assert.Equal(expectedVersion, unchanged.GetProperty("version").GetInt64());
                Assert.Equal(expectedPolicyId, unchanged.GetProperty("policyVersionId").GetGuid());
            }

            var otherEntityId = (Guid)(await ScalarAsync(connectionString,
                "select id from platform.legal_entity where tenant_id=$1 and id<>$2 order by id limit 1",
                AtlasTenant.Value, AtlasEntity))!;
            var entityScopedApprover = await FindSecondPermissionActorMembershipAsync(connectionString, AtlasTenant,
                requester.ActorId, approver.ActorId, AtlasEntity, "purchasing.request.approve");
            var originalApprovalScopes = await RestrictApprovalPermissionToEntityAsync(adminConnectionString,
                AtlasTenant.Value, entityScopedApprover.MembershipId, AtlasEntity);
            try
            {
                using var entityScopedClient = factory.CreateClient(new WebApplicationFactoryClientOptions
                    { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
                await ResetAndLoginAsync(adminConnectionString, entityScopedClient, entityScopedApprover.Email);
                using (var otherEntityWork = await entityScopedClient.GetAsync($"/api/v1/purchasing/legal-entities/{otherEntityId:D}/my-work"))
                    Assert.Equal(HttpStatusCode.Forbidden, otherEntityWork.StatusCode);
                using (var otherEntityInbox = await entityScopedClient.GetAsync($"/api/v1/notifications?legalEntityId={otherEntityId:D}&pageSize=50"))
                    Assert.Equal(HttpStatusCode.Forbidden, otherEntityInbox.StatusCode);
                using (var otherEntityRead = await SendWithCsrfAsync(entityScopedClient, HttpMethod.Post,
                           $"/api/v1/notifications/{notificationId:D}/read?legalEntityId={otherEntityId:D}", new { }))
                    Assert.Equal(HttpStatusCode.Forbidden, otherEntityRead.StatusCode);
            }
            finally
            {
                await RestoreApprovalPermissionScopesAsync(adminConnectionString, AtlasTenant.Value, originalApprovalScopes);
            }

            using (var foreignTenantClient = factory.CreateClient(new WebApplicationFactoryClientOptions
                       { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true }))
            {
                await ResetAndLoginAsync(adminConnectionString, foreignTenantClient, "admin@delta.com");
                using var foreignWork = await foreignTenantClient.GetAsync(workPath);
                Assert.Equal(HttpStatusCode.Forbidden, foreignWork.StatusCode);
                using var foreignInbox = await foreignTenantClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50");
                Assert.Equal(HttpStatusCode.OK, foreignInbox.StatusCode);
                var page = await ReadJsonAsync(foreignInbox);
                Assert.Equal(0L, page.GetProperty("unreadCount").GetInt64());
                Assert.Empty(page.GetProperty("items").EnumerateArray());
                using var foreignRead = await SendWithCsrfAsync(foreignTenantClient, HttpMethod.Post,
                    $"/api/v1/notifications/{notificationId:D}/read?legalEntityId={AtlasEntity:D}", new { });
                Assert.Equal(HttpStatusCode.NotFound, foreignRead.StatusCode);
            }

            using var initialWorkResponse = await approverClient.GetAsync(workPath);
            Assert.Equal(HttpStatusCode.OK, initialWorkResponse.StatusCode);
            var initialWorkItem = (await ReadJsonAsync(initialWorkResponse)).GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("id").GetGuid() == requisitionId);
            Assert.Equal("EOE approval acceptance item", initialWorkItem.GetProperty("summary").GetString());
            var approvalRequestId = initialWorkItem.GetProperty("approvalRequestId").GetGuid();
            await VerifyApprovalDecisionWaitsForResponsibilityBeforeLockingApprovalRowAsync(
                connectionString, adminConnectionString, factory.Services.GetRequiredService<ITransactionalPlatformApprovalCapability>(),
                AtlasTenant, AtlasEntity, approver.ActorId, approver.MembershipId, approvalRequestId);
            await using (var runtimeIsolation = new NpgsqlConnection(connectionString))
            {
                await runtimeIsolation.OpenAsync();
                await using (var setAtlas = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", runtimeIsolation))
                {
                    setAtlas.Parameters.AddWithValue(AtlasTenant.Value.ToString("D"));
                    await setAtlas.ExecuteScalarAsync();
                }
                Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(runtimeIsolation,
                    "select count(*) from platform.approval_request where id=$1", approvalRequestId), System.Globalization.CultureInfo.InvariantCulture));
                await using (var setOtherTenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", runtimeIsolation))
                {
                    setOtherTenant.Parameters.AddWithValue("3f93b180-d6a9-3e50-9c92-6be0607e96eb");
                    await setOtherTenant.ExecuteScalarAsync();
                }
                Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(runtimeIsolation,
                    "select count(*) from platform.approval_request where id=$1", approvalRequestId), System.Globalization.CultureInfo.InvariantCulture));
                await using var resetTenant = new NpgsqlCommand("reset app.tenant_id", runtimeIsolation);
                await resetTenant.ExecuteNonQueryAsync();
            }
            var occurrenceWriter = factory.Services.GetRequiredService<IPlatformNotificationOccurrenceWriter>();
            await occurrenceWriter.CreateAsync(new(AtlasTenant, AtlasEntity, "purchasing", "purchase_requisition",
                requisitionId, notification.GetProperty("resourceVersion").GetInt64(), notification.GetProperty("policyVersionId").GetGuid(),
                $"approval-requested:{approvalRequestId:D}", notification.GetProperty("titleKey").GetString()!,
                notification.GetProperty("summaryKey").GetString()!, DateTimeOffset.UtcNow, correlation.ToString("D")),
                [approver.MembershipId]);
            var replayOccurrence = new PlatformNotificationOccurrence(AtlasTenant, AtlasEntity, "purchasing", "purchase_requisition",
                requisitionId, notification.GetProperty("resourceVersion").GetInt64(), notification.GetProperty("policyVersionId").GetGuid(),
                $"approval-requested:{approvalRequestId:D}", notification.GetProperty("titleKey").GetString()!,
                notification.GetProperty("summaryKey").GetString()!, DateTimeOffset.UtcNow, correlation.ToString("D"));
            await Task.WhenAll(
                occurrenceWriter.CreateAsync(replayOccurrence, [approver.MembershipId]),
                occurrenceWriter.CreateAsync(replayOccurrence, [approver.MembershipId]));
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connectionString, """
                select count(*) from platform.notification_occurrence
                where tenant_id=$1 and semantic_key=$2
                """, AtlasTenant.Value, replayOccurrence.SemanticKey), System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connectionString, """
                select count(*) from platform.notification_occurrence_recipient nr
                join platform.notification_occurrence no on no.tenant_id=nr.tenant_id and no.id=nr.notification_id
                where nr.tenant_id=$1 and no.semantic_key=$2 and nr.membership_id=$3
                """, AtlasTenant.Value, replayOccurrence.SemanticKey, approver.MembershipId), System.Globalization.CultureInfo.InvariantCulture));
            using (var duplicateOccurrenceRead = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50&unreadOnly=true"))
            {
                Assert.Equal(HttpStatusCode.OK, duplicateOccurrenceRead.StatusCode);
                var duplicateItems = (await ReadJsonAsync(duplicateOccurrenceRead)).GetProperty("items").EnumerateArray()
                    .Where(item => item.GetProperty("ownerEntityId").GetGuid() == requisitionId).ToArray();
                Assert.Single(duplicateItems);
                Assert.Equal(notificationId, duplicateItems[0].GetProperty("id").GetGuid());
            }
            var rejectedRecipient = await Assert.ThrowsAsync<InvalidOperationException>(() => occurrenceWriter.CreateAsync(
                new PlatformNotificationOccurrence(AtlasTenant, AtlasEntity, "purchasing", "purchase_requisition", requisitionId,
                    notification.GetProperty("resourceVersion").GetInt64(), notification.GetProperty("policyVersionId").GetGuid(),
                    "eoe-unauthorized-recipient", notification.GetProperty("titleKey").GetString()!,
                    notification.GetProperty("summaryKey").GetString()!, DateTimeOffset.UtcNow),
                [Guid.CreateVersion7()]));
            Assert.Equal("platform.notification_recipient_not_currently_authorized", rejectedRecipient.Message);
            var mixedFanOutKey = $"eoe-partial-fanout:{Guid.CreateVersion7():D}";
            var rejectedFanOut = await Assert.ThrowsAsync<InvalidOperationException>(() => occurrenceWriter.CreateAsync(
                new PlatformNotificationOccurrence(AtlasTenant, AtlasEntity, "purchasing", "purchase_requisition", requisitionId,
                    notification.GetProperty("resourceVersion").GetInt64(), notification.GetProperty("policyVersionId").GetGuid(),
                    mixedFanOutKey, notification.GetProperty("titleKey").GetString()!,
                    notification.GetProperty("summaryKey").GetString()!, DateTimeOffset.UtcNow),
                [approver.MembershipId, requester.MembershipId]));
            Assert.Equal("platform.notification_recipient_not_currently_authorized", rejectedFanOut.Message);
            Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(connectionString,
                "select count(*) from platform.notification_occurrence where tenant_id=$1 and semantic_key=$2",
                AtlasTenant.Value, mixedFanOutKey), System.Globalization.CultureInfo.InvariantCulture));

            await ExecuteAdminAsync(adminConnectionString,
                "update platform.approval_responsibility_policy set effective_to=now() where tenant_id=$1 and id=$2",
                AtlasTenant.Value, notification.GetProperty("policyVersionId").GetGuid());
            using (var expiredConfiguration = await requesterClient.GetAsync(responsibilityPath))
            {
                Assert.Equal(HttpStatusCode.OK, expiredConfiguration.StatusCode);
                var recovery = await ReadJsonAsync(expiredConfiguration);
                Assert.True(recovery.GetProperty("unroutedPendingCount").GetInt64() >= 1,
                    "Expired approval responsibility must expose its orphaned pending work to an authorized manager.");
            }

            var successor = await FindSecondPermissionActorMembershipAsync(connectionString, AtlasTenant,
                requester.ActorId, approver.ActorId, AtlasEntity, "purchasing.request.approve");
            using (var responsibilityRead = await requesterClient.GetAsync(responsibilityPath))
            {
                var current = await ReadJsonAsync(responsibilityRead);
                using var save = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
                {
                    AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                    EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-2), EffectiveTo = (DateTimeOffset?)null,
                    ExpectedVersion = current.GetProperty("version").GetInt64(),
                    Reason = "استعادة مسؤولية طلبات الشراء"
                });
                Assert.Equal(HttpStatusCode.OK, save.StatusCode);
            }
            using (var oldRecipientPage = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50"))
            {
                Assert.Equal(HttpStatusCode.OK, oldRecipientPage.StatusCode);
                var items = (await ReadJsonAsync(oldRecipientPage)).GetProperty("items").EnumerateArray();
                Assert.DoesNotContain(items, item => item.GetProperty("id").GetGuid() == notificationId);
            }
            using (var revokedRead = await SendWithCsrfAsync(approverClient, HttpMethod.Post,
                       $"/api/v1/notifications/{notificationId:D}/read?legalEntityId={AtlasEntity:D}", new { }))
                Assert.Equal(HttpStatusCode.NotFound, revokedRead.StatusCode);
            using (var oversizedBatch = await SendWithCsrfAsync(approverClient, HttpMethod.Post,
                       $"/api/v1/notifications/read?legalEntityId={AtlasEntity:D}", new
                       { NotificationIds = Enumerable.Range(0, 51).Select(_ => Guid.CreateVersion7()).ToArray() }))
            {
                Assert.Equal(HttpStatusCode.BadRequest, oversizedBatch.StatusCode);
                Assert.Equal("platform.notification_batch_invalid",
                    (await ReadJsonAsync(oversizedBatch)).GetProperty("code").GetString());
            }

            using var successorClient = factory.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
            await ResetAndLoginAsync(adminConnectionString, successorClient, successor.Email);
            JsonElement successorPage = default;
            var successorNotificationArrived = await EventuallyAsync(async () =>
            {
                using var page = await successorClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50&unreadOnly=true");
                if (page.StatusCode != HttpStatusCode.OK) return false;
                successorPage = await ReadJsonAsync(page);
                return successorPage.GetProperty("items").EnumerateArray().Any(item => item.GetProperty("ownerEntityId").GetGuid() == requisitionId);
            }, TimeSpan.FromSeconds(90));
            Assert.True(successorNotificationArrived, "The newly authorized approver did not receive a notification after responsibility changed.");
            var successorNotification = successorPage.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("ownerEntityId").GetGuid() == requisitionId);
            var notificationIdForDecision = successorNotification.GetProperty("id").GetGuid();

            using var workResponse = await successorClient.GetAsync(workPath);
            Assert.Equal(HttpStatusCode.OK, workResponse.StatusCode);
            var workPage = await ReadJsonAsync(workResponse);
            var workItem = workPage.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("id").GetGuid() == requisitionId);
            var approvalId = workItem.GetProperty("approvalRequestId").GetGuid();
            using var detail = await successorClient.GetAsync($"{workPath}/{requisitionId:D}");
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            Assert.Equal(approvalId, (await ReadJsonAsync(detail)).GetProperty("approvalRequestId").GetGuid());

            using var decide = await SendWithCsrfAsync(successorClient, HttpMethod.Post,
                $"{requisitionPath}/{requisitionId:D}/approve",
                new { Version = submittedVersion, IdempotencyKey = $"eoe-approve:{requisitionId:D}" });
            var decisionContent = await decide.Content.ReadAsStringAsync();
            Assert.True(decide.StatusCode == HttpStatusCode.OK, $"Approval API returned {(int)decide.StatusCode}: {decisionContent}");
            using var finalRead = await requesterClient.GetAsync($"{requisitionPath}/{requisitionId:D}");
            Assert.Equal(HttpStatusCode.OK, finalRead.StatusCode);
            Assert.Equal("Approved", (await ReadJsonAsync(finalRead)).GetProperty("approvalState").GetString());
            var approval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, approvalId, CancellationToken.None);
            Assert.NotNull(approval);
            Assert.Equal("Approved", approval!.State);
            Assert.Equal(successor.ActorId, approval.DecidedBy);

            using var noLongerActionable = await successorClient.GetAsync($"{workPath}/{requisitionId:D}");
            Assert.Equal(HttpStatusCode.NotFound, noLongerActionable.StatusCode);
            using var historyBeforeRead = await successorClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50");
            Assert.Equal(HttpStatusCode.OK, historyBeforeRead.StatusCode);
            var history = await ReadJsonAsync(historyBeforeRead);
            var retained = history.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == notificationIdForDecision);
            Assert.Equal(JsonValueKind.Null, retained.GetProperty("readAt").ValueKind);
            Assert.True(history.GetProperty("unreadCount").GetInt64() > 0);
            using var markRead = await SendWithCsrfAsync(successorClient, HttpMethod.Post,
                $"/api/v1/notifications/{notificationIdForDecision:D}/read?legalEntityId={AtlasEntity:D}", new { });
            Assert.Equal(HttpStatusCode.NoContent, markRead.StatusCode);
            using var historyAfterRead = await successorClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50");
            Assert.Equal(HttpStatusCode.OK, historyAfterRead.StatusCode);
            var readItem = (await ReadJsonAsync(historyAfterRead)).GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("id").GetGuid() == notificationIdForDecision);
            Assert.NotEqual(JsonValueKind.Null, readItem.GetProperty("readAt").ValueKind);

            await using var database = new NpgsqlConnection(connectionString);
            await database.OpenAsync();
            await SetTenantAsync(database, AtlasTenant);
            await using var audit = new NpgsqlCommand("select count(*) from platform.outbox_message where tenant_id=$1 and message_type='PurchaseRequisitionApprovalRequestedV1' and correlation_id=$2 and payload->>'purchaseRequisitionId'=$3", database);
            // Approval identity is the correlation root for the durable approval event.
            audit.Parameters.AddWithValue(AtlasTenant.Value); audit.Parameters.AddWithValue(approvalId);
            audit.Parameters.AddWithValue(requisitionId.ToString("D"));
            Assert.Equal(1L, Convert.ToInt64(await audit.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));

            // Keep one real pending orphan in the disposable database for the subsequent browser recovery journey.
            using var recoveryCreate = await PostWithCsrfAsync(requesterClient, requisitionPath, new
            {
                LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP",
                RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), ApprovalRequired = true,
                Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null,
                    UnitCode = "EA", Description = "مستلزمات تشغيل للمكتب", Quantity = 1m, UnitPrice = 90m } }
            });
            Assert.Equal(HttpStatusCode.Created, recoveryCreate.StatusCode);
            var recoveryRequisitionId = Guid.Parse((await ReadJsonAsync(recoveryCreate)).GetString()!);
            using var recoveryDraftResponse = await requesterClient.GetAsync($"{requisitionPath}/{recoveryRequisitionId:D}");
            var recoveryDraft = await ReadJsonAsync(recoveryDraftResponse);
            using var recoverySubmit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                $"{requisitionPath}/{recoveryRequisitionId:D}/submit",
                new { Version = recoveryDraft.GetProperty("version").GetInt64(), IdempotencyKey = $"eoe-browser-submit:{recoveryRequisitionId:D}" });
            Assert.Equal(HttpStatusCode.OK, recoverySubmit.StatusCode);

            using var additionalCreate = await PostWithCsrfAsync(requesterClient, requisitionPath, new
            {
                LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP",
                RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), ApprovalRequired = true,
                Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null,
                    UnitCode = "EA", Description = "EOE multiple pending acceptance item", Quantity = 1m, UnitPrice = 80m } }
            });
            Assert.Equal(HttpStatusCode.Created, additionalCreate.StatusCode);
            var additionalRequisitionId = Guid.Parse((await ReadJsonAsync(additionalCreate)).GetString()!);
            using var additionalDraftResponse = await requesterClient.GetAsync($"{requisitionPath}/{additionalRequisitionId:D}");
            Assert.Equal(HttpStatusCode.OK, additionalDraftResponse.StatusCode);
            var additionalDraft = await ReadJsonAsync(additionalDraftResponse);
            using var additionalSubmit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                $"{requisitionPath}/{additionalRequisitionId:D}/submit",
                new { Version = additionalDraft.GetProperty("version").GetInt64(),
                    IdempotencyKey = $"eoe-multiple-submit:{additionalRequisitionId:D}" });
            Assert.Equal(HttpStatusCode.OK, additionalSubmit.StatusCode);
            var additionalSubmittedVersion = await additionalSubmit.Content.ReadFromJsonAsync<long>();
            using var currentResponsibility = await requesterClient.GetAsync(responsibilityPath);
            var currentPolicy = await ReadJsonAsync(currentResponsibility);
            var approvalRequestIdForTransition = (Guid)(await ScalarAsync(connectionString,
                "select id from platform.approval_request where tenant_id=$1 and owner_entity_id=$2 and state='Pending'", AtlasTenant.Value, recoveryRequisitionId))!;
            var additionalApprovalRequestId = (Guid)(await ScalarAsync(connectionString,
                "select id from platform.approval_request where tenant_id=$1 and owner_entity_id=$2 and state='Pending'", AtlasTenant.Value, additionalRequisitionId))!;
            var supersededStart = DateTimeOffset.UtcNow.AddSeconds(18);
            using (var scheduleSuperseded = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
            {
                AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                EffectiveFrom = supersededStart, EffectiveTo = (DateTimeOffset?)null,
                ExpectedVersion = currentPolicy.GetProperty("version").GetInt64(),
                Reason = "جدولة مسؤولية مستقبلية سيتم استبدالها"
            }))
                Assert.Equal(HttpStatusCode.OK, scheduleSuperseded.StatusCode);
            using var afterSupersededSchedule = await requesterClient.GetAsync(responsibilityPath);
            var supersededSchedule = await ReadJsonAsync(afterSupersededSchedule);
            var supersededPolicyId = (Guid)(await ScalarAsync(connectionString,
                "select id from platform.approval_responsibility_policy where tenant_id=$1 and version=$2", AtlasTenant.Value,
                supersededSchedule.GetProperty("version").GetInt64()))!;

            var effectiveStart = DateTimeOffset.UtcNow.AddSeconds(5);
            using (var scheduleCurrent = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
            {
                AssignmentMode = "Individual", MembershipIds = new[] { approver.MembershipId },
                EffectiveFrom = effectiveStart, EffectiveTo = (DateTimeOffset?)null,
                ExpectedVersion = supersededSchedule.GetProperty("version").GetInt64(),
                Reason = "تقديم بدء المسؤولية الجديدة"
            }))
                Assert.Equal(HttpStatusCode.OK, scheduleCurrent.StatusCode);
            // The active responsibility remains the prior policy until the scheduled instant.
            var beforeEffectiveStart = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, approvalRequestIdForTransition, CancellationToken.None);
            Assert.Equal(currentPolicy.GetProperty("policyVersionId").GetGuid(), beforeEffectiveStart?.PolicyVersionId);
            var beforeSecondEffectiveStart = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, additionalApprovalRequestId, CancellationToken.None);
            Assert.Equal(currentPolicy.GetProperty("policyVersionId").GetGuid(), beforeSecondEffectiveStart?.PolicyVersionId);
            using var afterCurrentSchedule = await requesterClient.GetAsync(responsibilityPath);
            var currentSchedule = await ReadJsonAsync(afterCurrentSchedule);
            var currentScheduledPolicyId = (Guid)(await ScalarAsync(connectionString,
                "select id from platform.approval_responsibility_policy where tenant_id=$1 and version=$2", AtlasTenant.Value,
                currentSchedule.GetProperty("version").GetInt64()))!;
            var transitionApplied = await EventuallyAsync(async () =>
            {
                var approval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                    .GetAsync(AtlasTenant, approvalRequestIdForTransition, CancellationToken.None);
                return approval?.PolicyVersionId == currentScheduledPolicyId;
            }, TimeSpan.FromSeconds(90));
            Assert.True(transitionApplied, "The effective-start route event did not rebind the pending approval to the current policy.");
            var secondTransitionApplied = await EventuallyAsync(async () =>
            {
                var approval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                    .GetAsync(AtlasTenant, additionalApprovalRequestId, CancellationToken.None);
                return approval?.PolicyVersionId == currentScheduledPolicyId;
            }, TimeSpan.FromSeconds(90));
            Assert.True(secondTransitionApplied, "The effective-start policy did not rebind every pending approval.");
            Assert.Equal(2L, Convert.ToInt64(await ScalarAsync(connectionString,
                "select count(*) from platform.approval_request where tenant_id=$1 and owner_module='purchasing' and owner_entity_type='purchase_requisition' and id=any($2) and state='Pending' and policy_version_id=$3",
                AtlasTenant.Value, new[] { approvalRequestIdForTransition, additionalApprovalRequestId }, currentScheduledPolicyId), System.Globalization.CultureInfo.InvariantCulture));

            JsonElement transitionedNotifications = default;
            var newRecipientNotified = await EventuallyAsync(async () =>
            {
                using var page = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50&unreadOnly=true");
                if (page.StatusCode != HttpStatusCode.OK) return false;
                transitionedNotifications = await ReadJsonAsync(page);
                var notifiedOwners = transitionedNotifications.GetProperty("items").EnumerateArray().Where(item =>
                    item.GetProperty("policyVersionId").GetGuid() == currentScheduledPolicyId)
                    .Select(item => item.GetProperty("ownerEntityId").GetGuid()).ToHashSet();
                return notifiedOwners.Contains(recoveryRequisitionId) && notifiedOwners.Contains(additionalRequisitionId);
            }, TimeSpan.FromSeconds(90));
            Assert.True(newRecipientNotified, "The newly entitled recipient did not receive notifications for all pending requests after effective start.");
            var additionalRecipientNotified = transitionedNotifications.GetProperty("items").EnumerateArray().Any(item =>
                item.GetProperty("ownerEntityId").GetGuid() == additionalRequisitionId &&
                item.GetProperty("policyVersionId").GetGuid() == currentScheduledPolicyId);
            Assert.True(additionalRecipientNotified, "The newly entitled recipient did not receive the second pending approval notification.");

            var permissionRoleIds = new List<Guid>();
            await using (var roleLookup = new NpgsqlConnection(adminConnectionString))
            {
                await roleLookup.OpenAsync();
                await SetTenantAsync(roleLookup, AtlasTenant);
                await using var roles = new NpgsqlCommand("select distinct a.role_id from platform.membership_role_assignment a join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id where a.tenant_id=$1 and a.membership_id=$2 and p.permission_code='purchasing.request.approve' and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$3))", roleLookup);
                roles.Parameters.AddWithValue(AtlasTenant.Value);
                roles.Parameters.AddWithValue(approver.MembershipId);
                roles.Parameters.AddWithValue(AtlasEntity);
                await using var reader = await roles.ExecuteReaderAsync();
                while (await reader.ReadAsync()) permissionRoleIds.Add(reader.GetGuid(0));
            }
            Assert.NotEmpty(permissionRoleIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from platform.role_permission where tenant_id=$1 and role_id=any($2) and permission_code='purchasing.request.approve'",
                AtlasTenant.Value, permissionRoleIds.ToArray());
            try
            {
                using var revokedWork = await approverClient.GetAsync(workPath);
                Assert.Equal(HttpStatusCode.Forbidden, revokedWork.StatusCode);
                using var revokedInbox = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50");
                Assert.Equal(HttpStatusCode.OK, revokedInbox.StatusCode);
                var revokedItems = (await ReadJsonAsync(revokedInbox)).GetProperty("items").EnumerateArray();
                var newlyEntitledNotification = transitionedNotifications.GetProperty("items").EnumerateArray().Single(item =>
                    item.GetProperty("ownerEntityId").GetGuid() == recoveryRequisitionId &&
                    item.GetProperty("policyVersionId").GetGuid() == currentScheduledPolicyId);
                Assert.DoesNotContain(revokedItems, item => item.GetProperty("id").GetGuid() == newlyEntitledNotification.GetProperty("id").GetGuid());
                using var revokedRead = await SendWithCsrfAsync(approverClient, HttpMethod.Post,
                    $"/api/v1/notifications/{newlyEntitledNotification.GetProperty("id").GetGuid():D}/read?legalEntityId={AtlasEntity:D}", new { });
                Assert.Equal(HttpStatusCode.NotFound, revokedRead.StatusCode);
            }
            finally
            {
                await ExecuteAdminAsync(adminConnectionString,
                    "insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,role_id,'purchasing.request.approve' from unnest($2::uuid[]) as role_id on conflict(tenant_id,role_id,permission_code) do nothing",
                    AtlasTenant.Value, permissionRoleIds.ToArray());
            }
            await ResetAndLoginAsync(adminConnectionString, approverClient, approver.Email);

            var membershipStatus = (string?)await ScalarAsync(adminConnectionString,
                "select status from platform.membership where tenant_id=$1 and id=$2", AtlasTenant.Value, approver.MembershipId);
            var activeMembershipStatus = membershipStatus ?? throw new InvalidOperationException("The acceptance approver membership was not found.");
            Assert.Equal("Active", activeMembershipStatus);
            var membershipLifecycle = factory.Services.GetRequiredService<IPlatformMembershipLifecycleCapability>();
            Assert.True(await membershipLifecycle.DeactivateMembershipAsync(AtlasTenant, approver.MembershipId,
                "EOE_ACCEPTANCE_OFFBOARDING", CancellationToken.None));
            try
            {
                using var suspendedWork = await approverClient.GetAsync(workPath);
                Assert.Equal(HttpStatusCode.Unauthorized, suspendedWork.StatusCode);
                using var suspendedInbox = await approverClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50");
                Assert.Equal(HttpStatusCode.Unauthorized, suspendedInbox.StatusCode);
                Assert.Equal("Pending", (await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                    .GetAsync(AtlasTenant, approvalRequestIdForTransition, CancellationToken.None))?.State);
            }
            finally
            {
                await ExecuteAdminAsync(adminConnectionString,
                    "update platform.membership set status=$3,version=version+1 where tenant_id=$1 and id=$2",
                    AtlasTenant.Value, approver.MembershipId, activeMembershipStatus);
            }
            await ResetAndLoginAsync(adminConnectionString, approverClient, approver.Email);

            var supersededTransitionElapsed = await EventuallyAsync(async () =>
                DateTimeOffset.UtcNow >= supersededStart.AddSeconds(2), TimeSpan.FromSeconds(30));
            Assert.True(supersededTransitionElapsed);
            var afterStaleEvent = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, approvalRequestIdForTransition, CancellationToken.None);
            Assert.Equal(currentScheduledPolicyId, afterStaleEvent?.PolicyVersionId);
            var supersededEventProcessed = await EventuallyAsync(async () => Convert.ToInt64(await ScalarAsync(connectionString, """
                select count(*)
                from platform.outbox_message o
                join platform.inbox_message i on i.tenant_id=o.tenant_id and i.message_id=o.id
                  and i.consumer_endpoint='purchasing-approval-notification-worker' and i.processed_at is not null
                where o.tenant_id=$1 and o.message_type='PlatformApprovalRoutedV1'
                  and o.payload->>'approvalRequestId'=$2 and o.payload->>'policyVersionId'=$3 and o.status='Published'
                """, AtlasTenant.Value, approvalRequestIdForTransition.ToString("D"), supersededPolicyId.ToString("D")), System.Globalization.CultureInfo.InvariantCulture) == 1,
                TimeSpan.FromSeconds(90));
            Assert.True(supersededEventProcessed, "The superseded scheduled route event was not processed by the Worker.");
            using (var staleRecipientPage = await successorClient.GetAsync($"/api/v1/notifications?legalEntityId={AtlasEntity:D}&pageSize=50"))
            {
                Assert.Equal(HttpStatusCode.OK, staleRecipientPage.StatusCode);
                var items = (await ReadJsonAsync(staleRecipientPage)).GetProperty("items").EnumerateArray();
                Assert.DoesNotContain(items, item => item.GetProperty("ownerEntityId").GetGuid() == recoveryRequisitionId &&
                    item.GetProperty("policyVersionId").GetGuid() == supersededPolicyId);
                Assert.DoesNotContain(items, item => item.GetProperty("ownerEntityId").GetGuid() == additionalRequisitionId &&
                    item.GetProperty("policyVersionId").GetGuid() == supersededPolicyId);
            }

            using var activeResponsibility = await requesterClient.GetAsync(responsibilityPath);
            var activePolicy = await ReadJsonAsync(activeResponsibility);
            using (var restoreBrowserRecipient = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
            {
                AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-2), EffectiveTo = (DateTimeOffset?)null,
                ExpectedVersion = activePolicy.GetProperty("version").GetInt64(),
                Reason = "استعادة مسؤولية طلبات الشراء"
            }))
                Assert.Equal(HttpStatusCode.OK, restoreBrowserRecipient.StatusCode);
            using var restoredResponsibility = await requesterClient.GetAsync(responsibilityPath);
            activePolicy = await ReadJsonAsync(restoredResponsibility);

            var multiplePendingRouted = await EventuallyAsync(async () =>
            {
                using var response = await successorClient.GetAsync(workPath);
                if (response.StatusCode != HttpStatusCode.OK) return false;
                var items = (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray();
                return items.Any(item => item.GetProperty("id").GetGuid() == recoveryRequisitionId) &&
                    items.Any(item => item.GetProperty("id").GetGuid() == additionalRequisitionId);
            }, TimeSpan.FromSeconds(30));
            Assert.True(multiplePendingRouted, "Both pending requests must remain actionable after responsibility recovery.");
            using (var decideAdditional = await SendWithCsrfAsync(successorClient, HttpMethod.Post,
                $"{requisitionPath}/{additionalRequisitionId:D}/approve",
                new { Version = additionalSubmittedVersion, IdempotencyKey = $"eoe-approve-additional:{additionalRequisitionId:D}" }))
                Assert.Equal(HttpStatusCode.OK, decideAdditional.StatusCode);
            var additionalApproval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, additionalApprovalRequestId, CancellationToken.None);
            Assert.Equal("Approved", additionalApproval?.State);
            using (var decidedAdditionalWork = await successorClient.GetAsync($"{workPath}/{additionalRequisitionId:D}"))
                Assert.Equal(HttpStatusCode.NotFound, decidedAdditionalWork.StatusCode);

            var endBoundary = DateTimeOffset.UtcNow.AddSeconds(10);
            endBoundary = new DateTimeOffset(endBoundary.Ticks - endBoundary.Ticks % 10, TimeSpan.Zero);
            Guid boundaryPolicyVersionId;
            using (var boundaryPolicyRead = await requesterClient.GetAsync(responsibilityPath))
            {
                var boundaryCurrent = await ReadJsonAsync(boundaryPolicyRead);
                using var boundaryPolicy = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
                {
                    AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                    EffectiveFrom = DateTimeOffset.UtcNow.AddSeconds(-2), EffectiveTo = endBoundary,
                    ExpectedVersion = boundaryCurrent.GetProperty("version").GetInt64(),
                    Reason = "اختبار انتهاء مسؤولية الاعتماد"
                });
                Assert.Equal(HttpStatusCode.OK, boundaryPolicy.StatusCode);
                boundaryPolicyVersionId = (await ReadJsonAsync(boundaryPolicy)).GetProperty("policyVersionId").GetGuid();
            }
            var boundaryPolicyApplied = await EventuallyAsync(async () =>
            {
                var approval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                    .GetAsync(AtlasTenant, approvalRequestIdForTransition, CancellationToken.None);
                return approval?.PolicyVersionId == boundaryPolicyVersionId;
            }, TimeSpan.FromSeconds(30));
            Assert.True(boundaryPolicyApplied, "The pending request must bind to the effective-end policy before testing its exact boundary.");
            await using (var boundaryDataSource = NpgsqlDataSource.Create(connectionString))
            {
                var immediatelyBeforeEnd = new NpgsqlPlatformApprovalResponsibilityCapability(boundaryDataSource,
                    // PostgreSQL timestamps resolve to microseconds; a 100 ns .NET tick can persist as the end instant.
                    new FixedUtcTimeProvider(endBoundary.AddMicroseconds(-1)));
                var atEnd = new NpgsqlPlatformApprovalResponsibilityCapability(boundaryDataSource,
                    new FixedUtcTimeProvider(endBoundary));
                var beforeBoundaryWork = await immediatelyBeforeEnd.GetEligiblePendingAsync(AtlasTenant,
                    successor.ActorId, successor.MembershipId, AtlasEntity, 25, null, null, recoveryRequisitionId);
                Assert.Contains(beforeBoundaryWork.Items, item => item.OwnerEntityId == recoveryRequisitionId);
                var atBoundaryWork = await atEnd.GetEligiblePendingAsync(AtlasTenant,
                    successor.ActorId, successor.MembershipId, AtlasEntity, 25, null, null, recoveryRequisitionId);
                Assert.DoesNotContain(atBoundaryWork.Items, item => item.OwnerEntityId == recoveryRequisitionId);
            }
            var boundedWorkAppeared = await EventuallyAsync(async () =>
            {
                using var response = await successorClient.GetAsync(workPath);
                if (response.StatusCode != HttpStatusCode.OK) return false;
                return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()
                    .Any(item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
            }, TimeSpan.FromSeconds(10));
            Assert.True(boundedWorkAppeared, "Pending work must remain actionable before its responsibility effective-end boundary.");
            var beforeBoundaryDelay = endBoundary.AddSeconds(-2) - DateTimeOffset.UtcNow;
            if (beforeBoundaryDelay > TimeSpan.Zero) await Task.Delay(beforeBoundaryDelay);
            using (var beforeEffectiveEnd = await successorClient.GetAsync(workPath))
            {
                Assert.Equal(HttpStatusCode.OK, beforeEffectiveEnd.StatusCode);
                Assert.Contains((await ReadJsonAsync(beforeEffectiveEnd)).GetProperty("items").EnumerateArray(),
                    item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
            }
            var afterBoundaryDelay = endBoundary.AddMilliseconds(150) - DateTimeOffset.UtcNow;
            if (afterBoundaryDelay > TimeSpan.Zero) await Task.Delay(afterBoundaryDelay);
            using (var afterEffectiveEnd = await successorClient.GetAsync(workPath))
            {
                Assert.Equal(HttpStatusCode.OK, afterEffectiveEnd.StatusCode);
                Assert.DoesNotContain((await ReadJsonAsync(afterEffectiveEnd)).GetProperty("items").EnumerateArray(),
                    item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
            }
            using (var endedPolicyRecovery = await requesterClient.GetAsync(responsibilityPath))
            {
                var ended = await ReadJsonAsync(endedPolicyRecovery);
                Assert.Equal("Missing", ended.GetProperty("routingStatus").GetString());
                Assert.Equal(1L, ended.GetProperty("unroutedPendingCount").GetInt64());
                using var routeAgain = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
                {
                    AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                    EffectiveFrom = DateTimeOffset.UtcNow.AddSeconds(-2), EffectiveTo = (DateTimeOffset?)null,
                    ExpectedVersion = ended.GetProperty("version").GetInt64(),
                    Reason = "استعادة العمل بعد انتهاء فترة المسؤولية"
                });
                Assert.Equal(HttpStatusCode.OK, routeAgain.StatusCode);
            }
            var routedAfterEnd = await EventuallyAsync(async () =>
            {
                using var response = await successorClient.GetAsync(workPath);
                if (response.StatusCode != HttpStatusCode.OK) return false;
                return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()
                    .Any(item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
            }, TimeSpan.FromSeconds(30));
            Assert.True(routedAfterEnd, "The pending requisition must reappear after authorized recovery from the effective-end boundary.");

            using (var ambiguityBaseline = await requesterClient.GetAsync(responsibilityPath))
            {
                var current = await ReadJsonAsync(ambiguityBaseline);
                var ambiguousPolicyOne = Guid.CreateVersion7();
                var ambiguousPolicyTwo = Guid.CreateVersion7();
                await ExecuteAdminAsync(adminConnectionString, """
                    insert into platform.approval_responsibility_policy
                        (tenant_id,id,legal_entity_id,owner_module,owner_entity_type,assignment_mode,effective_from,effective_to,status,version,created_by,changed_by,created_at,changed_at)
                    values
                        ($1,$2,$3,'purchasing','purchase_requisition','Individual',now()-interval '1 minute',null,'Active',$4,$5,$5,now(),now()),
                        ($1,$6,$3,'purchasing','purchase_requisition','Individual',now()-interval '1 minute',null,'Active',$4+1,$5,$5,now(),now())
                    """, AtlasTenant.Value, ambiguousPolicyOne, AtlasEntity, current.GetProperty("version").GetInt64() + 1,
                    requester.ActorId, ambiguousPolicyTwo);
                using var ambiguousRead = await requesterClient.GetAsync(responsibilityPath);
                var ambiguous = await ReadJsonAsync(ambiguousRead);
                Assert.Equal("Ambiguous", ambiguous.GetProperty("routingStatus").GetString());
                Assert.Equal(1L, ambiguous.GetProperty("unroutedPendingCount").GetInt64());
                using (var stillUnrouted = await successorClient.GetAsync(workPath))
                {
                    Assert.Equal(HttpStatusCode.OK, stillUnrouted.StatusCode);
                    Assert.DoesNotContain((await ReadJsonAsync(stillUnrouted)).GetProperty("items").EnumerateArray(),
                        item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
                }

                using var repairSave = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
                {
                    AssignmentMode = "Individual", MembershipIds = new[] { successor.MembershipId },
                    EffectiveFrom = DateTimeOffset.UtcNow.AddSeconds(-2), EffectiveTo = (DateTimeOffset?)null,
                    ExpectedVersion = ambiguous.GetProperty("version").GetInt64(),
                    Reason = "استعادة العمل بعد تعارض بيانات المسؤولية"
                });
                Assert.Equal(HttpStatusCode.OK, repairSave.StatusCode);
            }
            var routedAfterAmbiguityRepair = await EventuallyAsync(async () =>
            {
                using var response = await successorClient.GetAsync(workPath);
                if (response.StatusCode != HttpStatusCode.OK) return false;
                return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()
                    .Any(item => item.GetProperty("id").GetGuid() == recoveryRequisitionId);
            }, TimeSpan.FromSeconds(30));
            Assert.True(routedAfterAmbiguityRepair, "The pending requisition must return after an authorized manager repairs ambiguous routing.");

            await VerifyMyWorkProjectionSerializesResponsibilityChangesAsync(
                adminConnectionString, factory.Services.GetRequiredService<IPlatformApprovalResponsibilityCapability>(),
                factory.Services.GetRequiredService<IPlatformApprovalWorkEligibilityCapability>(),
                factory.Services.GetRequiredService<Modules.Purchasing.Repositories.PurchasingRepository>(),
                factory.Services.GetRequiredService<IPlatformApprovalCapability>(), AtlasTenant, AtlasEntity,
                requester.ActorId, requester.MembershipId, successor.ActorId, successor.MembershipId,
                approver.MembershipId, recoveryRequisitionId, approvalRequestIdForTransition);

            await VerifyPoolAndSelfApprovalExclusionAsync(adminConnectionString,
                factory.Services.GetRequiredService<IPlatformApprovalResponsibilityCapability>(),
                factory.Services.GetRequiredService<IPlatformApprovalWorkEligibilityCapability>(),
                factory.Services.GetRequiredService<IPlatformApprovalCapability>(),
                factory.Services.GetRequiredService<IPlatformNotificationInboxCapability>(), AtlasTenant, AtlasEntity,
                requester.ActorId, requester.MembershipId, successor.ActorId, successor.MembershipId,
                recoveryRequisitionId, approvalRequestIdForTransition);

            await VerifyNotificationWriterSerializesResponsibilityChangesAsync(
                adminConnectionString,
                factory.Services.GetRequiredService<IPlatformApprovalResponsibilityCapability>(),
                factory.Services.GetRequiredService<IPlatformApprovalCapability>(),
                factory.Services.GetRequiredService<IPlatformNotificationOccurrenceWriter>(),
                factory.Services.GetRequiredService<IPlatformNotificationInboxCapability>(),
                AtlasTenant, AtlasEntity, requester.ActorId, requester.MembershipId,
                successor.ActorId, successor.MembershipId, approver.ActorId, approver.MembershipId,
                recoveryRequisitionId, approvalRequestIdForTransition);

            await VerifyApprovalDelegationEffectiveWindowAsync(adminConnectionString,
                factory.Services.GetRequiredService<IPlatformApprovalWorkEligibilityCapability>(),
                factory.Services.GetRequiredService<IPlatformApprovalCapability>(), AtlasTenant, AtlasEntity,
                successor.ActorId, approver.ActorId, approver.MembershipId,
                recoveryRequisitionId, approvalRequestIdForTransition);

            using (var poolResponsibilityResponse = await requesterClient.GetAsync(responsibilityPath))
            {
                var current = await ReadJsonAsync(poolResponsibilityResponse);
                using var pool = await SendWithCsrfAsync(requesterClient, HttpMethod.Put, responsibilityPath, new
                {
                    AssignmentMode = "Pool", MembershipIds = new[] { approver.MembershipId, successor.MembershipId },
                    EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-1), EffectiveTo = (DateTimeOffset?)null,
                    ExpectedVersion = current.GetProperty("version").GetInt64(),
                    Reason = "تهيئة مجموعة لاختبار تنافس قرار الاعتماد"
                });
                Assert.Equal(HttpStatusCode.OK, pool.StatusCode);
            }
            var raceCreate = await SendWithCsrfAsync(requesterClient, HttpMethod.Post, requisitionPath, new
            {
                LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP", RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow),
                ApprovalRequired = true,
                Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null, UnitCode = "EA", Description = "تنافس مسؤولين مؤهلين", Quantity = 1m, UnitPrice = 410m } }
            });
            Assert.Equal(HttpStatusCode.Created, raceCreate.StatusCode);
            var raceRequisitionId = Guid.Parse((await ReadJsonAsync(raceCreate)).GetString()!);
            using var raceDraftResponse = await requesterClient.GetAsync($"{requisitionPath}/{raceRequisitionId:D}");
            var raceDraft = await ReadJsonAsync(raceDraftResponse);
            using var raceSubmit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                $"{requisitionPath}/{raceRequisitionId:D}/submit",
                new { Version = raceDraft.GetProperty("version").GetInt64(), IdempotencyKey = $"decision-race-submit:{raceRequisitionId:D}" });
            Assert.Equal(HttpStatusCode.OK, raceSubmit.StatusCode);
            var raceVersion = await raceSubmit.Content.ReadFromJsonAsync<long>();
            async Task<HttpResponseMessage> DecideRaceAsync(HttpClient client, string decision, string key) =>
                await SendWithCsrfAsync(client, HttpMethod.Post, $"{requisitionPath}/{raceRequisitionId:D}/{decision}",
                    new { Version = raceVersion, IdempotencyKey = key, Reason = "قرار متزامن بإصدار الطلب نفسه" });
            var competingDecisions = await Task.WhenAll(
                DecideRaceAsync(approverClient, "approve", $"decision-race-approve:{raceRequisitionId:D}"),
                DecideRaceAsync(successorClient, "reject", $"decision-race-reject:{raceRequisitionId:D}"));
            Assert.Single(competingDecisions, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Single(competingDecisions, response => response.StatusCode == HttpStatusCode.Conflict);
            foreach (var response in competingDecisions) response.Dispose();
            var raceResult = await factory.Services.GetRequiredService<Modules.Purchasing.Services.PurchasingService>()
                .GetRequisitionAsync(AtlasTenant, AtlasEntity, raceRequisitionId, CancellationToken.None);
            Assert.NotNull(raceResult);
            Assert.True(raceResult!.ApprovalState is "Approved" or "Rejected");
            Assert.NotNull(raceResult.ApprovalRequestId);
            var raceApproval = await factory.Services.GetRequiredService<IPlatformApprovalCapability>()
                .GetAsync(AtlasTenant, raceResult.ApprovalRequestId!.Value, CancellationToken.None);
            Assert.NotNull(raceApproval);
            Assert.Equal(raceResult.ApprovalState, raceApproval!.State);
            Assert.Equal(requester.ActorId, raceApproval.RequestedBy);
            Assert.True(raceApproval.DecidedBy == approver.ActorId || raceApproval.DecidedBy == successor.ActorId);
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                select count(*) from business_purchasing.purchase_requisition_command
                where tenant_id=$1 and legal_entity_id=$2 and requisition_id=$3 and command_type like 'Decision:%'
                """, AtlasTenant.Value, AtlasEntity, raceRequisitionId), System.Globalization.CultureInfo.InvariantCulture));

            await RunPurchasing500ItemPerformanceAcceptanceAsync(adminConnectionString, approverClient,
                AtlasTenant, AtlasEntity, requester.ActorId, approver.MembershipId,
                approver.ActorId, successor.MembershipId, successor.ActorId);

            var crashRequisitionId = Guid.CreateVersion7();
            var crashTriggerSuffix = Guid.CreateVersion7().ToString("N");
            var crashTriggerName = $"eoe_crash_{crashTriggerSuffix}";
            var crashFunctionName = $"eoe_crash_{crashTriggerSuffix}";
            await StopProjectsWorkerAsync(worker);
            worker = null;
            try
            {
                var crashCreate = await SendWithCsrfAsync(requesterClient, HttpMethod.Post, requisitionPath, new
                {
                    LegalEntityId = AtlasEntity, SupplierPartyId = supplier, CurrencyCode = "EGP",
                    RequestedDate = DateOnly.FromDateTime(DateTime.UtcNow), ApprovalRequired = true,
                    Lines = new[] { new { ProductVariantId = (Guid?)null, UnitOfMeasureId = (Guid?)null, UnitCode = "EA", Description = "استعادة العامل بعد توقف مفاجئ", Quantity = 1m, UnitPrice = 990m } }
                });
                Assert.Equal(HttpStatusCode.Created, crashCreate.StatusCode);
                crashRequisitionId = Guid.Parse((await ReadJsonAsync(crashCreate)).GetString()!);
                using var crashDraftResponse = await requesterClient.GetAsync($"{requisitionPath}/{crashRequisitionId:D}");
                var crashDraft = await ReadJsonAsync(crashDraftResponse);
                using var crashSubmit = await SendWithCsrfAsync(requesterClient, HttpMethod.Post,
                    $"{requisitionPath}/{crashRequisitionId:D}/submit",
                    new { Version = crashDraft.GetProperty("version").GetInt64(), IdempotencyKey = $"worker-crash-submit:{crashRequisitionId:D}" });
                Assert.Equal(HttpStatusCode.OK, crashSubmit.StatusCode);
                var crashApprovalId = (Guid)(await ScalarAsync(adminConnectionString, """
                    select approval_request_id from business_purchasing.purchase_requisition
                    where tenant_id=$1 and legal_entity_id=$2 and id=$3
                    """, AtlasTenant.Value, AtlasEntity, crashRequisitionId))!;
                var crashMessageId = (Guid)(await ScalarAsync(adminConnectionString, """
                    select id from platform.outbox_message where tenant_id=$1 and message_type='PurchaseRequisitionApprovalRequestedV1'
                      and causation_id=$2 order by occurred_at desc limit 1
                    """, AtlasTenant.Value, crashApprovalId))!;
                await ExecuteAdminAsync(adminConnectionString, $"""
                    create function public.{crashFunctionName}() returns trigger language plpgsql as $eoe$
                    begin
                        if new.owner_entity_id = '{crashRequisitionId:D}'::uuid then perform pg_sleep(15); end if;
                        return new;
                    end;
                    $eoe$;
                    create trigger {crashTriggerName} before insert on platform.notification_occurrence
                    for each row execute function public.{crashFunctionName}();
                    """);
                worker = await StartProjectsWorkerAsync(connectionString, brokerHost, brokerPort, brokerUser, brokerPassword, brokerVHost);
                var claimAndBlockedWrite = await EventuallyAsync(async () =>
                    Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                        select exists(select 1 from platform.inbox_message
                            where tenant_id=$1 and consumer_endpoint='purchasing-approval-notification-worker'
                              and message_id=$2 and processed_at is null and lease_until > now())
                        and exists(select 1 from pg_stat_activity
                            where wait_event='PgSleep' and state='active'
                              and query ilike '%insert into platform.notification_occurrence%')
                        """, AtlasTenant.Value, crashMessageId), System.Globalization.CultureInfo.InvariantCulture),
                    TimeSpan.FromSeconds(90));
                Assert.True(claimAndBlockedWrite, "The live Purchasing consumer must commit its Inbox lease before blocking at the notification side effect.");

                var crashedAt = Stopwatch.StartNew();
                await StopProjectsWorkerAsync(worker);
                worker = null;
                Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                    select count(*) from platform.notification_occurrence
                    where tenant_id=$1 and owner_entity_id=$2
                    """, AtlasTenant.Value, crashRequisitionId), System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                    select exists(select 1 from platform.inbox_message where tenant_id=$1
                      and consumer_endpoint='purchasing-approval-notification-worker' and message_id=$2
                      and processed_at is null and lease_until > now())
                    """, AtlasTenant.Value, crashMessageId), System.Globalization.CultureInfo.InvariantCulture));

                var failedSideEffectRolledBack = await EventuallyAsync(async () =>
                    !Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                        select exists(select 1 from pg_stat_activity where wait_event='PgSleep' and state='active'
                          and query ilike '%insert into platform.notification_occurrence%')
                        """), System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromSeconds(30));
                Assert.True(failedSideEffectRolledBack,
                    "The killed consumer's in-flight notification transaction must end before retry; the Inbox lease remains untouched.");
                Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                    select count(*) from platform.notification_occurrence
                    where tenant_id=$1 and owner_entity_id=$2
                    """, AtlasTenant.Value, crashRequisitionId), System.Globalization.CultureInfo.InvariantCulture));

                await ExecuteAdminAsync(adminConnectionString, $"drop trigger if exists {crashTriggerName} on platform.notification_occurrence");
                await ExecuteAdminAsync(adminConnectionString, $"drop function if exists public.{crashFunctionName}()");
                var leaseHeldObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                worker = await StartProjectsWorkerAsync(connectionString, brokerHost, brokerPort, brokerUser, brokerPassword, brokerVHost,
                    line =>
                    {
                        if (line.Contains($"Inbox message {crashMessageId:D}", StringComparison.Ordinal) &&
                            line.Contains("currently leased", StringComparison.Ordinal))
                            leaseHeldObserved.TrySetResult(true);
                    });
                await leaseHeldObserved.Task.WaitAsync(TimeSpan.FromSeconds(30));
                await StopProjectsWorkerAsync(worker);
                worker = null;
                var naturalLeaseExpired = await EventuallyAsync(async () =>
                    Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                        select exists(select 1 from platform.inbox_message where tenant_id=$1
                          and consumer_endpoint='purchasing-approval-notification-worker' and message_id=$2
                          and processed_at is null and lease_until <= now())
                        """, AtlasTenant.Value, crashMessageId), System.Globalization.CultureInfo.InvariantCulture),
                    TimeSpan.FromMinutes(6));
                Assert.True(naturalLeaseExpired, "The crash recovery proof must leave the committed Inbox lease untouched until its real expiry.");

                var rabbitFactory = new ConnectionFactory
                {
                    HostName = brokerHost,
                    Port = brokerPort,
                    UserName = brokerUser,
                    Password = brokerPassword,
                    VirtualHost = brokerVHost
                };
                await using (var rabbitConnection = await rabbitFactory.CreateConnectionAsync())
                await using (var recoveryChannel = await rabbitConnection.CreateChannelAsync())
                {
                    BasicGetResult? redelivery = null;
                    Assert.True(await EventuallyAsync(async () =>
                    {
                        redelivery = await recoveryChannel.BasicGetAsync("purchasing-approval-notification-worker", autoAck: false);
                        return redelivery is not null;
                    }, TimeSpan.FromSeconds(15)), "RabbitMQ did not redeliver the crashed Purchasing notification message.");
                    Assert.True(redelivery!.Redelivered, "RabbitMQ must mark the recovered Purchasing delivery as a redelivery.");
                    Assert.Equal(crashMessageId.ToString("D"), redelivery.BasicProperties.MessageId);
                    await recoveryChannel.BasicNackAsync(redelivery.DeliveryTag, multiple: false, requeue: true);
                }

                worker = await StartProjectsWorkerAsync(connectionString, brokerHost, brokerPort, brokerUser, brokerPassword, brokerVHost);
                var crashRecovered = await EventuallyAsync(async () =>
                    Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                        select exists(select 1 from platform.inbox_message where tenant_id=$1
                            and consumer_endpoint='purchasing-approval-notification-worker' and message_id=$2
                            and processed_at is not null and attempts >= 2)
                        and (select count(*) from platform.notification_occurrence
                            where tenant_id=$1 and owner_entity_id=$3)=1
                        and (select count(*) from platform.notification_occurrence_recipient r
                            join platform.notification_occurrence o on o.tenant_id=r.tenant_id and o.id=r.notification_id
                            where o.tenant_id=$1 and o.owner_entity_id=$3)=2
                        """, AtlasTenant.Value, crashMessageId, crashRequisitionId), System.Globalization.CultureInfo.InvariantCulture),
                    TimeSpan.FromSeconds(45));
                Assert.True(crashRecovered, "RabbitMQ redelivery after the Worker crash must wait for the committed Inbox lease to expire naturally, then commit one notification occurrence.");
                crashedAt.Stop();
                Assert.True(crashedAt.Elapsed >= TimeSpan.FromMinutes(4), "The proof must observe recovery after the natural five-minute lease window.");
                Console.WriteLine($"[eoe-p101-worker-crash] message={crashMessageId:D} recoveredLagMs={crashedAt.ElapsedMilliseconds}");
            }
            finally
            {
                await ExecuteAdminAsync(adminConnectionString, $"drop trigger if exists {crashTriggerName} on platform.notification_occurrence");
                await ExecuteAdminAsync(adminConnectionString, $"drop function if exists public.{crashFunctionName}()");
            }

            using var finalResponsibility = await requesterClient.GetAsync(responsibilityPath);
            var finalPolicyBeforeExpiry = await ReadJsonAsync(finalResponsibility);
            var finalPolicyId = finalPolicyBeforeExpiry.GetProperty("policyVersionId").GetGuid();
            await ExecuteAdminAsync(adminConnectionString,
                "update platform.approval_responsibility_policy set effective_to=now() where tenant_id=$1 and id=$2",
                AtlasTenant.Value, finalPolicyId);
            using var recoveryConfiguration = await requesterClient.GetAsync(responsibilityPath);
            var recoveryState = await ReadJsonAsync(recoveryConfiguration);
            Assert.Equal(2L, recoveryState.GetProperty("unroutedPendingCount").GetInt64());
            var browserLegacyRecoveryId = Guid.CreateVersion7();
            await ExecuteAdminAsync(adminConnectionString, """
                insert into business_purchasing.purchase_requisition
                    (tenant_id,legal_entity_id,id,supplier_party_id,currency_code,requested_date,state,approval_state,
                     total_amount,row_version,created_by)
                values($1,$2,$3,$4,'EGP',current_date,'PendingApproval','Pending',875,1,$5)
                """, AtlasTenant.Value, AtlasEntity, browserLegacyRecoveryId, supplier, requester.ActorId);
            await ExecuteAdminAsync(adminConnectionString, """
                insert into business_purchasing.purchase_requisition_line
                    (tenant_id,legal_entity_id,requisition_id,id,sequence,unit_code,description,requested_quantity,unit_price)
                values($1,$2,$3,$4,1,'EA','طلب تاريخي لاستعادة الاعتماد',1,875)
                """, AtlasTenant.Value, AtlasEntity, browserLegacyRecoveryId, Guid.CreateVersion7());
            await ExecuteAdminAsync(adminConnectionString, """
                insert into business_purchasing.purchase_requisition_state_history
                    (tenant_id,legal_entity_id,requisition_id,id,from_state,to_state,reason,actor_id)
                values($1,$2,$3,$4,'Draft','PendingApproval','Historical pending request', $5)
                """, AtlasTenant.Value, AtlasEntity, browserLegacyRecoveryId, Guid.CreateVersion7(), requester.ActorId);
            var alternateLegalEntityId = (Guid)(await ScalarAsync(connectionString, """
                select id from platform.legal_entity
                where tenant_id=$1 and code='SECONDARY' and status='Active'
                order by id limit 1
                """, AtlasTenant.Value))!;
            await ExecuteAdminAsync(adminConnectionString, """
                insert into platform.membership_role_assignment
                    (tenant_id,membership_id,role_id,scope_type,scope_id,id)
                select distinct source.tenant_id,source.membership_id,source.role_id,'LegalEntity',$3,gen_random_uuid()
                from platform.membership_role_assignment source
                where source.tenant_id=$1 and source.membership_id=$2
                  and (source.scope_type='Tenant' or (source.scope_type='LegalEntity' and source.scope_id=$4))
                  and not exists(select 1 from platform.membership_role_assignment existing
                    where existing.tenant_id=source.tenant_id and existing.membership_id=source.membership_id
                      and existing.role_id=source.role_id and existing.scope_type='LegalEntity' and existing.scope_id=$3)
                """, AtlasTenant.Value, requester.MembershipId, alternateLegalEntityId, AtlasEntity);
            Assert.True(Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                select count(*) from platform.membership_role_assignment assignment
                where assignment.tenant_id=$1 and assignment.membership_id=$2 and assignment.scope_type='LegalEntity'
                  and assignment.scope_id=$3
                """, AtlasTenant.Value, requester.MembershipId, alternateLegalEntityId), System.Globalization.CultureInfo.InvariantCulture) > 0,
                "The context-switch acceptance entity must grant the signed-in owner only role scopes they already hold in the tenant or current entity.");
            using var browserResponsibilityResponse = await requesterClient.GetAsync(responsibilityPath);
            var browserResponsibility = await ReadJsonAsync(browserResponsibilityResponse);
            var browserContextPath = Environment.GetEnvironmentVariable("TODIR_EOE_BROWSER_CONTEXT_PATH");
            if (!string.IsNullOrWhiteSpace(browserContextPath))
            {
                var context = JsonSerializer.Serialize(new
                {
                    legalEntityId = AtlasEntity,
                    alternateLegalEntityId,
                    adminEmail = "admin@atlas.com",
                    approverEmail = successor.Email,
                    recoveryRequisitionId,
                    browserLegacyRecoveryId,
                    unroutedPendingCount = browserResponsibility.GetProperty("unroutedPendingCount").GetInt64(),
                    recoveryApproverDisplayName = finalPolicyBeforeExpiry.GetProperty("members").EnumerateArray()
                        .First(member => member.GetProperty("eligible").GetBoolean()).GetProperty("displayName").GetString()
                });
                await File.WriteAllTextAsync(browserContextPath, context);
            }
        }
        finally
        {
            if (worker is not null) await StopProjectsWorkerAsync(worker);
        }
    }

    private static async Task VerifyApprovalDecisionWaitsForResponsibilityBeforeLockingApprovalRowAsync(
        string runtimeConnectionString, string adminConnectionString, ITransactionalPlatformApprovalCapability approvals,
        TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid approvalRequestId)
    {
        await using var lockConnection = new NpgsqlConnection(runtimeConnectionString);
        await lockConnection.OpenAsync();
        await using var lockTransaction = await lockConnection.BeginTransactionAsync();
        await SetTenantAsync(lockConnection, tenant);
        await using (var responsibilityLock = new NpgsqlCommand(
                         "select pg_advisory_xact_lock(hashtextextended($1,0))", lockConnection, lockTransaction))
        {
            responsibilityLock.Parameters.AddWithValue(
                $"approval-responsibility:{tenant.Value:D}:{legalEntityId:D}:purchasing:purchase_requisition");
            await responsibilityLock.ExecuteNonQueryAsync();
        }

        var decisionConnectionString = new NpgsqlConnectionStringBuilder(runtimeConnectionString)
        {
            ApplicationName = "eoe-p101-decision-lock-oracle"
        }.ConnectionString;
        await using var decisionConnection = new NpgsqlConnection(decisionConnectionString);
        await decisionConnection.OpenAsync();
        await using var decisionTransaction = await decisionConnection.BeginTransactionAsync();
        await SetTenantAsync(decisionConnection, tenant);
        Task<PlatformApprovalRequestResult>? decision = null;
        var lockReleased = false;
        try
        {
            decision = approvals.DecideAsync(new ExistingTransactionContext(decisionConnection, decisionTransaction),
                tenant, actorId, membershipId, approvalRequestId, "Approved", "تحقق ترتيب أقفال الاعتماد");
            var waitedBeforeRowLock = await EventuallyAsync(async () =>
                Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                    select exists(select 1 from pg_stat_activity
                    where application_name=$1 and wait_event_type='Lock')
                    """, "eoe-p101-decision-lock-oracle"), System.Globalization.CultureInfo.InvariantCulture),
                TimeSpan.FromSeconds(10));
            Assert.True(waitedBeforeRowLock, "The real approval decision must wait for the held responsibility serialization lock.");

            await using (var probeConnection = new NpgsqlConnection(adminConnectionString))
            {
                await probeConnection.OpenAsync();
                await SetTenantAsync(probeConnection, tenant);
                await using var probeTransaction = await probeConnection.BeginTransactionAsync();
                await using var rowProbe = new NpgsqlCommand(
                    "select id from platform.approval_request where tenant_id=$1 and id=$2 for update nowait",
                    probeConnection, probeTransaction);
                rowProbe.Parameters.AddWithValue(tenant.Value);
                rowProbe.Parameters.AddWithValue(approvalRequestId);
                Assert.Equal(approvalRequestId, (Guid)(await rowProbe.ExecuteScalarAsync())!);
                await probeTransaction.CommitAsync();
            }

            await lockTransaction.CommitAsync();
            lockReleased = true;
            var result = await decision.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("Approved", result.State);
        }
        finally
        {
            if (!lockReleased) await lockTransaction.RollbackAsync();
            if (decision is not null)
            {
                try { await decision.WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (Exception) { }
            }
            await decisionTransaction.RollbackAsync();
        }
    }

    private static async Task SetOwnedRabbitContainerAsync(string containerName, bool running)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(containerName, "^accept-[a-z0-9][a-z0-9-]{2,47}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new InvalidOperationException("The RabbitMQ container name is outside the acceptance namespace.");
        using var inspect = Process.Start(new ProcessStartInfo("docker", $"inspect --format \"{{{{json .}}}}\" {containerName}")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Could not inspect the RabbitMQ acceptance container.");
        var detailsJson = await inspect.StandardOutput.ReadToEndAsync();
        var inspectError = await inspect.StandardError.ReadToEndAsync();
        await inspect.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        if (inspect.ExitCode != 0) throw new InvalidOperationException($"RabbitMQ container ownership inspection failed: {inspectError}");
        using var details = JsonDocument.Parse(detailsJson);
        var root = details.RootElement;
        if (root.GetProperty("Name").GetString() != $"/{containerName}" ||
            root.GetProperty("Config").GetProperty("Labels").GetProperty("todir.acceptance.disposable").GetString() != "true" ||
            root.GetProperty("Config").GetProperty("Labels").GetProperty("todir.acceptance.test").GetString() !=
            Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_TEST_ID"))
            throw new InvalidOperationException("Refusing to control a RabbitMQ container not owned by this acceptance run.");

        var action = running ? "start_app" : "stop_app";
        using var control = Process.Start(new ProcessStartInfo("docker", $"exec {containerName} rabbitmqctl {action}")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        }) ?? throw new InvalidOperationException($"Could not execute RabbitMQ application action {action}.");
        var controlError = await control.StandardError.ReadToEndAsync();
        await control.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        if (control.ExitCode != 0) throw new InvalidOperationException($"Could not {action} the owned RabbitMQ application: {controlError}");
        if (!running) return;

        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var ping = Process.Start(new ProcessStartInfo("docker", $"exec {containerName} rabbitmq-diagnostics -q check_running")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            });
            if (ping is not null)
            {
                await ping.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                if (ping.ExitCode == 0) return;
            }
            await Task.Delay(250);
        }
        throw new TimeoutException($"Owned RabbitMQ application did not recover after {action}.");
    }

    private static async Task<IReadOnlyList<(Guid Id, string ScopeType, Guid? ScopeId)>> RestrictApprovalPermissionToEntityAsync(
        string adminConnectionString, Guid tenantId, Guid membershipId, Guid legalEntityId)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync();
        const string sql = """
            select distinct a.id, a.scope_type, a.scope_id
            from platform.membership_role_assignment a
            join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
            join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id
            where a.tenant_id=$1 and a.membership_id=$2 and p.permission_code='purchasing.request.approve'
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(tenantId);
        command.Parameters.AddWithValue(membershipId);
        await using var reader = await command.ExecuteReaderAsync();
        var original = new List<(Guid Id, string ScopeType, Guid? ScopeId)>();
        while (await reader.ReadAsync())
            original.Add((reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2)));
        await reader.CloseAsync();
        Assert.NotEmpty(original);
        foreach (var scope in original)
            await ExecuteAdminAsync(adminConnectionString,
                "update platform.membership_role_assignment set scope_type='LegalEntity',scope_id=$3 where tenant_id=$1 and id=$2",
                tenantId, scope.Id, legalEntityId);
        return original;
    }

    private static async Task VerifyMyWorkProjectionSerializesResponsibilityChangesAsync(
        string adminConnectionString, IPlatformApprovalResponsibilityCapability responsibilities,
        IPlatformApprovalWorkEligibilityCapability eligibility,
        Modules.Purchasing.Repositories.PurchasingRepository purchasing,
        IPlatformApprovalCapability approvals, TenantId tenant, Guid legalEntityId,
        Guid managerActorId, Guid managerMembershipId, Guid currentActorId, Guid currentMembershipId,
        Guid replacementMembershipId, Guid requisitionId, Guid approvalRequestId)
    {
        var current = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
        Assert.Contains(current.Members, member => member.MembershipId == currentMembershipId && member.Eligible);
        Task<ApprovalResponsibilityConfiguration>? reassignment = null;
        try
        {
            var readScope = await eligibility.AcquirePendingWorkReadScopeAsync(tenant, legalEntityId);
            try
            {
                var eligible = await eligibility.GetEligiblePendingAsync(tenant, currentActorId, currentMembershipId,
                    legalEntityId, 25, null, null, requisitionId);
                Assert.Contains(eligible.Items, item => item.OwnerEntityId == requisitionId);
                reassignment = responsibilities.SaveAsync(tenant, managerActorId, managerMembershipId, legalEntityId,
                    "purchasing", "purchase_requisition",
                    new("Individual", [replacementMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                        current.Version, "تحقق تزامن قراءة أعمال الاعتماد"), "eoe-p101-my-work-read-race");

                var reassignmentWaited = await EventuallyAsync(async () => Convert.ToBoolean(await ScalarAsync(
                    adminConnectionString, """
                        select exists(
                            select 1 from pg_stat_activity
                            where wait_event_type='Lock'
                              and query like '%pg_advisory_xact_lock(hashtextextended%'
                        )
                        """), System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromSeconds(10));
                Assert.True(reassignmentWaited,
                    "Responsibility reassignment must wait while the former assignee's eligible projection is in progress.");

                var projection = await purchasing.ListMyWorkAsync(tenant, legalEntityId, eligible, CancellationToken.None);
                Assert.Contains(projection.Items, item => item.Id == requisitionId);
            }
            finally
            {
                await readScope.DisposeAsync();
            }

            var changed = await reassignment!.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains(changed.Members, member => member.MembershipId == replacementMembershipId && member.Eligible);
            var removedActorWork = await eligibility.GetEligiblePendingAsync(tenant, currentActorId, currentMembershipId,
                legalEntityId, 25, null, null, requisitionId);
            Assert.DoesNotContain(removedActorWork.Items, item => item.OwnerEntityId == requisitionId);
        }
        finally
        {
            if (reassignment is not null)
            {
                try { await reassignment.WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (Exception) { }
            }

            var latest = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
            if (!latest.Members.Any(member => member.MembershipId == currentMembershipId && member.Eligible))
            {
                var restored = await responsibilities.SaveAsync(tenant, managerActorId, managerMembershipId, legalEntityId,
                    "purchasing", "purchase_requisition",
                    new("Individual", [currentMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                        latest.Version, "استعادة مسؤولية الاعتماد بعد اختبار التزامن"), "eoe-p101-my-work-read-restore");
                var rebound = await EventuallyAsync(async () =>
                {
                    var approval = await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None);
                    return approval?.PolicyVersionId == restored.PolicyVersionId;
                }, TimeSpan.FromSeconds(30));
                Assert.True(rebound, "The original assignee's pending work must rebind after concurrency recovery.");
            }
        }

        var restoredWork = await eligibility.GetEligiblePendingAsync(tenant, currentActorId, currentMembershipId,
            legalEntityId, 25, null, null, requisitionId);
        Assert.Contains(restoredWork.Items, item => item.OwnerEntityId == requisitionId);
    }

    private static async Task VerifyNotificationWriterSerializesResponsibilityChangesAsync(
        string adminConnectionString, IPlatformApprovalResponsibilityCapability responsibilities,
        IPlatformApprovalCapability approvals, IPlatformNotificationOccurrenceWriter writer,
        IPlatformNotificationInboxCapability inbox, TenantId tenant, Guid legalEntityId,
        Guid managerActorId, Guid managerMembershipId, Guid currentActorId, Guid currentMembershipId,
        Guid replacementActorId, Guid replacementMembershipId, Guid requisitionId, Guid approvalRequestId)
    {
        var current = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
        Assert.Contains(current.Members, member => member.MembershipId == currentMembershipId && member.Eligible);
        var approval = await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None);
        Assert.NotNull(approval);
        Assert.Equal("Pending", approval.State);
        var semanticKey = $"eoe-notification-policy-race:{Guid.CreateVersion7():D}";
        var occurrence = new PlatformNotificationOccurrence(tenant, legalEntityId, "purchasing", "purchase_requisition",
            requisitionId, approval.ResourceVersion, current.PolicyVersionId!.Value, semanticKey,
            "purchasing.approval.requested.title", "purchasing.approval.requested.summary", DateTimeOffset.UtcNow);
        var readSeed = occurrence with { SemanticKey = $"{semanticKey}:mark-read-seed" };
        await writer.CreateAsync(readSeed, [currentMembershipId], CancellationToken.None);
        var preexistingPage = await inbox.GetAsync(tenant, currentActorId, currentMembershipId,
            legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
        var existingNotification = preexistingPage.Items.FirstOrDefault(item => item.OwnerEntityId == requisitionId);
        Assert.NotNull(existingNotification);

        await using var blockerConnection = new NpgsqlConnection(adminConnectionString);
        await blockerConnection.OpenAsync();
        await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
        var lockKey = $"approval-responsibility:{tenant.Value:D}:{legalEntityId:D}:purchasing:purchase_requisition";
        await using (var blocker = new NpgsqlCommand(
            "select pg_advisory_xact_lock(hashtextextended($1,0))", blockerConnection, blockerTransaction))
        {
            blocker.Parameters.AddWithValue(lockKey);
            await blocker.ExecuteNonQueryAsync();
        }

        Task? notificationWrite = null;
        Task<PlatformNotificationPage> inboxRead = Task.FromResult(preexistingPage);
        Task<string?> markRead = Task.FromResult<string?>(null);
        Task<ApprovalResponsibilityConfiguration>? reassignment = null;
        var lockReleased = false;
        try
        {
            inboxRead = inbox.GetAsync(tenant, currentActorId, currentMembershipId,
                legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
            var inboxReadWaited = await EventuallyAsync(async () => Convert.ToInt32(await ScalarAsync(
                adminConnectionString,
                "select count(*) from pg_stat_activity where wait_event_type='Lock' and query like '%pg_advisory_xact_lock_shared%'"),
                System.Globalization.CultureInfo.InvariantCulture) >= 1, TimeSpan.FromSeconds(10));
            Assert.True(inboxReadWaited, "Notification list and unread-count reads must take the shared responsibility scope lock.");

            markRead = CaptureMarkReadAsync();
            var markReadWaited = await EventuallyAsync(async () => Convert.ToInt32(await ScalarAsync(
                adminConnectionString,
                "select count(*) from pg_stat_activity where wait_event_type='Lock' and query like '%pg_advisory_xact_lock_shared%'"),
                System.Globalization.CultureInfo.InvariantCulture) >= 2, TimeSpan.FromSeconds(10));
            Assert.True(markReadWaited, "Mark-read must take the shared responsibility scope lock before changing recipient state.");

            notificationWrite = writer.CreateAsync(occurrence, [currentMembershipId]);
            var writerWaited = await EventuallyAsync(async () => Convert.ToInt32(await ScalarAsync(
                adminConnectionString,
                "select count(*) from pg_stat_activity where wait_event_type='Lock' and query like '%pg_advisory_xact_lock_shared%'"),
                System.Globalization.CultureInfo.InvariantCulture) >= 3, TimeSpan.FromSeconds(10));
            Assert.True(writerWaited, "Notification validation and persistence must wait on the shared responsibility scope lock.");

            reassignment = responsibilities.SaveAsync(tenant, managerActorId, managerMembershipId, legalEntityId,
                "purchasing", "purchase_requisition",
                new("Individual", [replacementMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                    current.Version, "اختبار تزامن توجيه الإشعار"), "eoe-p101-notification-writer-race");
            var reassignmentWaited = await EventuallyAsync(async () => Convert.ToBoolean(await ScalarAsync(
                adminConnectionString,
                "select exists(select 1 from pg_stat_activity where wait_event_type='Lock' and query like '%pg_advisory_xact_lock(hashtextextended%')"),
                System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromSeconds(10));
            Assert.True(reassignmentWaited, "Responsibility changes must wait for an in-flight notification write on the same scope lock.");

            await blockerTransaction.RollbackAsync();
            lockReleased = true;
            _ = await inboxRead.WaitAsync(TimeSpan.FromSeconds(10));
            var markReadFailure = await markRead.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(markReadFailure is null or "platform.notification_not_found",
                "A mark-read racing with responsibility removal must either linearize before it or fail after it.");
            await notificationWrite.WaitAsync(TimeSpan.FromSeconds(10));
            var changed = await reassignment.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains(changed.Members, member => member.MembershipId == replacementMembershipId && member.Eligible);
            var rebound = await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None);
            Assert.Equal(changed.PolicyVersionId, rebound?.PolicyVersionId);

            var storedNotificationId = await ScalarAsync(adminConnectionString,
                "select id from platform.notification_occurrence where tenant_id=$1 and semantic_key=$2",
                tenant.Value, semanticKey);
            if (storedNotificationId is Guid notificationId)
            {
                var formerRecipient = await inbox.GetAsync(tenant, currentActorId, currentMembershipId,
                    legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
                Assert.DoesNotContain(formerRecipient.Items, item => item.Id == notificationId);
            }

            var replacementReceivedCurrentOccurrence = await EventuallyAsync(async () =>
            {
                var page = await inbox.GetAsync(tenant, replacementActorId, replacementMembershipId,
                    legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
                return page.Items.Any(item => item.OwnerEntityId == requisitionId && item.PolicyVersionId == changed.PolicyVersionId);
            }, TimeSpan.FromSeconds(60));
            Assert.True(replacementReceivedCurrentOccurrence,
                "The currently entitled recipient must receive a notification for pending work after reassignment.");
        }
        finally
        {
            if (!lockReleased)
            {
                try { await blockerTransaction.RollbackAsync(); } catch { }
            }
            try { await inboxRead.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception) { }
            try { await markRead.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception) { }
            if (notificationWrite is not null)
            {
                try { await notificationWrite.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception) { }
            }
            if (reassignment is not null)
            {
                try { await reassignment.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception) { }
            }

            var latest = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
            if (!latest.Members.Any(member => member.MembershipId == currentMembershipId && member.Eligible))
                await responsibilities.SaveAsync(tenant, managerActorId, managerMembershipId, legalEntityId,
                    "purchasing", "purchase_requisition",
                    new("Individual", [currentMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                        latest.Version, "استعادة مسؤولية الاعتماد بعد اختبار الإشعارات"), "eoe-p101-notification-writer-restore");
        }

        async Task<string?> CaptureMarkReadAsync()
        {
            try
            {
                await inbox.MarkReadAsync(tenant, currentActorId, currentMembershipId, legalEntityId,
                    existingNotification.Id, CancellationToken.None);
                return null;
            }
            catch (InvalidOperationException exception)
            {
                return exception.Message;
            }
        }
    }

    private static async Task VerifyPoolAndSelfApprovalExclusionAsync(
        string adminConnectionString, IPlatformApprovalResponsibilityCapability responsibilities,
        IPlatformApprovalWorkEligibilityCapability eligibility, IPlatformApprovalCapability approvals,
        IPlatformNotificationInboxCapability inbox,
        TenantId tenant, Guid legalEntityId, Guid requesterActorId, Guid requesterMembershipId,
        Guid currentActorId, Guid currentMembershipId, Guid requisitionId, Guid approvalRequestId)
    {
        var initial = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
        Assert.Contains(initial.Members, member => member.MembershipId == currentMembershipId && member.Eligible);
        var approverRoleId = (Guid)(await ScalarAsync(adminConnectionString, """
            select a.role_id
            from platform.membership_role_assignment a
            join platform.role_permission p on p.tenant_id=a.tenant_id and p.role_id=a.role_id
              and p.permission_code='purchasing.request.approve'
            where a.tenant_id=$1 and a.membership_id=$2
              and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$3))
            order by a.role_id limit 1
            """, tenant.Value, currentMembershipId, legalEntityId))!;
        var temporaryAssignmentId = Guid.CreateVersion7();
        await ExecuteAdminAsync(adminConnectionString, """
            insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id,id)
            values($1,$2,$3,'LegalEntity',$4,$5)
            """, tenant.Value, requesterMembershipId, approverRoleId, legalEntityId, temporaryAssignmentId);

        try
        {
            var pool = await responsibilities.SaveAsync(tenant, requesterActorId, requesterMembershipId, legalEntityId,
                "purchasing", "purchase_requisition",
                new("Pool", [requesterMembershipId, currentMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                    initial.Version, "اختبار مجموعة مسؤولي الاعتماد ومنع الاعتماد الذاتي"),
                "eoe-p101-pool-self-approval");
            Assert.Equal("Configured", pool.RoutingStatus);
            Assert.Equal("Pool", pool.AssignmentMode);
            Assert.Contains(pool.Members, member => member.MembershipId == requesterMembershipId && member.Eligible);
            Assert.Contains(pool.Members, member => member.MembershipId == currentMembershipId && member.Eligible);

            var requesterWork = await eligibility.GetEligiblePendingAsync(tenant, requesterActorId,
                requesterMembershipId, legalEntityId, 25, null, null, requisitionId);
            Assert.DoesNotContain(requesterWork.Items, item => item.OwnerEntityId == requisitionId);
            var poolPeerWork = await eligibility.GetEligiblePendingAsync(tenant, currentActorId,
                currentMembershipId, legalEntityId, 25, null, null, requisitionId);
            Assert.Contains(poolPeerWork.Items, item => item.OwnerEntityId == requisitionId);

            var requesterNotifications = await inbox.GetAsync(tenant, requesterActorId, requesterMembershipId,
                legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
            Assert.DoesNotContain(requesterNotifications.Items, item => item.OwnerEntityId == requisitionId &&
                item.PolicyVersionId == pool.PolicyVersionId);
            var peerReceivedPoolNotification = await EventuallyAsync(async () =>
            {
                var page = await inbox.GetAsync(tenant, currentActorId, currentMembershipId,
                    legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
                return page.Items.Any(item => item.OwnerEntityId == requisitionId && item.PolicyVersionId == pool.PolicyVersionId);
            }, TimeSpan.FromSeconds(90));
            Assert.True(peerReceivedPoolNotification,
                "The other active pool member must receive the work notification while the requester does not.");
            var requesterInboxAfterDelivery = await inbox.GetAsync(tenant, requesterActorId, requesterMembershipId,
                legalEntityId, null, null, 50, cancellationToken: CancellationToken.None);
            Assert.DoesNotContain(requesterInboxAfterDelivery.Items, item => item.OwnerEntityId == requisitionId &&
                item.PolicyVersionId == pool.PolicyVersionId);

            var selfApproval = await Assert.ThrowsAsync<InvalidOperationException>(() => approvals.DecideAsync(
                tenant, requesterActorId, requesterMembershipId, approvalRequestId,
                "Approved", "محاولة اعتماد طلب مقدم من الشخص نفسه", CancellationToken.None));
            Assert.Equal("platform.approval_self_decision_denied", selfApproval.Message);
            var afterSelfAttempt = await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None);
            Assert.Equal("Pending", afterSelfAttempt?.State);
        }
        finally
        {
            var latest = await responsibilities.GetAsync(tenant, legalEntityId, "purchasing", "purchase_requisition");
            if (!latest.Members.Any(member => member.MembershipId == currentMembershipId && member.Eligible) ||
                latest.AssignmentMode != "Individual" || latest.Members.Count != 1)
                await responsibilities.SaveAsync(tenant, requesterActorId, requesterMembershipId, legalEntityId,
                    "purchasing", "purchase_requisition",
                    new("Individual", [currentMembershipId], DateTimeOffset.UtcNow.AddMinutes(-2), null,
                        latest.Version, "استعادة مسؤول اعتماد طلبات الشراء"), "eoe-p101-pool-restore");
            await ExecuteAdminAsync(adminConnectionString,
                "delete from platform.membership_role_assignment where tenant_id=$1 and id=$2",
                tenant.Value, temporaryAssignmentId);
        }
    }

    private static async Task RunPurchasing500ItemPerformanceAcceptanceAsync(string adminConnectionString,
        HttpClient approverClient, TenantId tenant, Guid legalEntityId, Guid requesterId,
        Guid firstApproverMembershipId, Guid firstApproverActorId, Guid secondApproverMembershipId, Guid secondApproverActorId)
    {
        const int workloadSize = 500;
        const int sampleCount = 50;
        var requisitionIds = Enumerable.Range(0, workloadSize).Select(_ => Guid.CreateVersion7()).ToArray();
        var policyId = (Guid)(await ScalarAsync(adminConnectionString, """
            select id from platform.approval_responsibility_policy
            where tenant_id=$1 and legal_entity_id=$2 and owner_module='purchasing'
              and owner_entity_type='purchase_requisition' and status='Active'
              and effective_from<=now() and (effective_to is null or effective_to>now())
            """, tenant.Value, legalEntityId))!;
        var repositoryRoot = Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? Directory.GetCurrentDirectory();
        var reportPath = Path.Combine(repositoryRoot, "artifacts", "performance", "eoe-p101",
            Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_TEST_ID") ?? "local", "purchasing-500-item.json");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        try
        {
            await ExecuteAdminAsync(adminConnectionString, """
                insert into business_purchasing.purchase_requisition
                    (tenant_id,legal_entity_id,id,supplier_party_id,currency_code,requested_date,state,approval_state,
                     total_amount,row_version,created_by)
                select $1,$2,id,$4,'EGP',current_date,'PendingApproval','Pending',series + 1000,1,$5
                from unnest($3::uuid[]) with ordinality as item(id,series)
                """, tenant.Value, legalEntityId, requisitionIds,
                (Guid)(await ScalarAsync(adminConnectionString, "select id from foundation_directory.party where tenant_id=$1 order by id limit 1", tenant.Value))!, requesterId);
            await ExecuteAdminAsync(adminConnectionString, """
                insert into platform.approval_request
                    (tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,
                     policy_version_id,state,requested_by,request_reason,created_at)
                select $1,gen_random_uuid(),$2,'purchasing','purchase_requisition',r.id,1,$3,'Pending',$4,
                       'EOE representative 500 item workload',now() - (row_number() over(order by r.id) * interval '1 millisecond')
                from business_purchasing.purchase_requisition r
                where r.tenant_id=$1 and r.legal_entity_id=$2 and r.id=any($5::uuid[])
                """, tenant.Value, legalEntityId, policyId, requesterId, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString, """
                update business_purchasing.purchase_requisition r
                set approval_request_id=a.id
                from platform.approval_request a
                where a.tenant_id=$1 and a.legal_entity_id=$2 and a.owner_entity_id=any($3::uuid[])
                  and a.owner_module='purchasing' and a.owner_entity_type='purchase_requisition'
                  and r.tenant_id=a.tenant_id and r.legal_entity_id=a.legal_entity_id and r.id=a.owner_entity_id
                """, tenant.Value, legalEntityId, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString, """
                with inserted as (
                    insert into platform.notification_occurrence
                        (tenant_id,id,legal_entity_id,owner_module,owner_entity_type,owner_entity_id,resource_version,
                         policy_version_id,semantic_key,title_key,summary_key,created_at)
                    select $1,gen_random_uuid(),$2,'purchasing','purchase_requisition',a.owner_entity_id,1,$3,
                           'eoe-perf-' || a.owner_entity_id::text,'purchasing.approval.title','purchasing.approval.summary',a.created_at
                    from platform.approval_request a
                    where a.tenant_id=$1 and a.legal_entity_id=$2 and a.owner_entity_id=any($4::uuid[])
                      and a.owner_module='purchasing' and a.owner_entity_type='purchase_requisition'
                    returning id
                )
                insert into platform.notification_occurrence_recipient(tenant_id,notification_id,membership_id)
                select $1,inserted.id,recipient.membership_id
                from inserted cross join unnest($5::uuid[]) recipient(membership_id)
                """, tenant.Value, legalEntityId, policyId, requisitionIds,
                new[] { firstApproverMembershipId, secondApproverMembershipId });

            var inboxPath = $"/api/v1/notifications?legalEntityId={legalEntityId:D}&pageSize=50&unreadOnly=true";
            var workPath = $"/api/v1/purchasing/legal-entities/{legalEntityId:D}/my-work?pageSize=50";
            for (var i = 0; i < 5; i++)
            {
                using var inboxWarmup = await approverClient.GetAsync(inboxPath);
                using var workWarmup = await approverClient.GetAsync(workPath);
                Assert.Equal(HttpStatusCode.OK, inboxWarmup.StatusCode);
                Assert.Equal(HttpStatusCode.OK, workWarmup.StatusCode);
            }
            using (var measuredInbox = await approverClient.GetAsync(inboxPath))
            using (var measuredWork = await approverClient.GetAsync(workPath))
            {
                var inboxPayload = await ReadJsonAsync(measuredInbox);
                var workPayload = await ReadJsonAsync(measuredWork);
                Assert.True(inboxPayload.GetProperty("unreadCount").GetInt64() >= workloadSize,
                    "The measured inbox must contain at least 500 currently eligible unread notifications.");
                Assert.Equal(50, workPayload.GetProperty("items").GetArrayLength());
            }
            var inboxSamples = new List<double>(sampleCount);
            var workSamples = new List<double>(sampleCount);
            var inboxQueryCounts = new List<int>();
            var workQueryCounts = new List<int>();
            for (var i = 0; i < sampleCount; i++)
            {
                var watch = Stopwatch.StartNew();
                using var inboxResponse = await approverClient.GetAsync(inboxPath);
                watch.Stop();
                Assert.Equal(HttpStatusCode.OK, inboxResponse.StatusCode);
                inboxSamples.Add(watch.Elapsed.TotalMilliseconds);
                if (inboxResponse.Headers.TryGetValues("X-Todir-Db-Commands", out var inboxCounts) &&
                    int.TryParse(inboxCounts.FirstOrDefault(), out var inboxCount)) inboxQueryCounts.Add(inboxCount);

                watch.Restart();
                using var workResponse = await approverClient.GetAsync(workPath);
                watch.Stop();
                Assert.Equal(HttpStatusCode.OK, workResponse.StatusCode);
                workSamples.Add(watch.Elapsed.TotalMilliseconds);
                if (workResponse.Headers.TryGetValues("X-Todir-Db-Commands", out var workCounts) &&
                    int.TryParse(workCounts.FirstOrDefault(), out var workCount)) workQueryCounts.Add(workCount);
            }
            Assert.Equal(sampleCount, inboxQueryCounts.Count);
            Assert.Equal(sampleCount, workQueryCounts.Count);

            var csrf = await approverClient.GetAsync("/api/v1/auth/csrf");
            csrf.EnsureSuccessStatusCode();
            var csrfToken = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
            var actionSamples = new List<double>(sampleCount);
            var actionQueryCounts = new List<int>();
            for (var i = 0; i < sampleCount; i++)
            {
                var request = new HttpRequestMessage(HttpMethod.Post,
                    $"/api/v1/purchasing/legal-entities/{legalEntityId:D}/purchase-requisitions/{requisitionIds[i]:D}/approve")
                {
                    Content = JsonContent.Create(new
                    {
                        Version = 1L,
                        IdempotencyKey = $"eoe-p1-performance:{requisitionIds[i]:D}",
                        Reason = "قرار اعتماد لأغراض قياس مجموعة القبول"
                    })
                };
                request.Headers.Add("X-CSRF-TOKEN", csrfToken);
                var watch = Stopwatch.StartNew();
                using var response = await approverClient.SendAsync(request);
                watch.Stop();
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                actionSamples.Add(watch.Elapsed.TotalMilliseconds);
                if (response.Headers.TryGetValues("X-Todir-Db-Commands", out var counts) &&
                    int.TryParse(counts.FirstOrDefault(), out var count)) actionQueryCounts.Add(count);
            }
            Assert.Equal(sampleCount, actionQueryCounts.Count);

            var notificationPlan = await ReadExplainPlanAsync(adminConnectionString, tenant, """
                explain (analyze,buffers,format text)
                select count(*) from platform.notification_occurrence_recipient r
                join platform.notification_occurrence n on n.tenant_id=r.tenant_id and n.id=r.notification_id
                where r.tenant_id=$1 and r.membership_id=$2 and r.read_at is null
                  and ($3::uuid is null or n.legal_entity_id=$3) and (n.expires_at is null or n.expires_at>$4)
                  and exists(select 1 from platform.approval_responsibility_policy p
                    join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
                    join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
                    join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
                    where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
                      and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
                      and p.status='Active' and p.effective_from<=$4 and (p.effective_to is null or p.effective_to>$4)
                      and (select count(*) from platform.approval_responsibility_policy cp where cp.tenant_id=p.tenant_id
                        and cp.legal_entity_id=p.legal_entity_id and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                        and cp.status='Active' and cp.effective_from<=$4 and (cp.effective_to is null or cp.effective_to>$4))=1
                      and exists(select 1 from platform.membership_role_assignment ra join platform.role role
                        on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                        join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                          and rp.permission_code='purchasing.request.approve'
                        where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                          and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id))))
                """, tenant.Value, firstApproverMembershipId, legalEntityId, DateTimeOffset.UtcNow);
            var notificationPagePlan = await ReadExplainPlanAsync(adminConnectionString, tenant, """
                explain (analyze,buffers,format text)
                select n.id,n.legal_entity_id,n.owner_module,n.owner_entity_type,n.owner_entity_id,
                       n.resource_version,n.policy_version_id,n.title_key,n.summary_key,n.created_at,r.read_at
                from platform.notification_occurrence_recipient r join platform.notification_occurrence n
                  on n.tenant_id=r.tenant_id and n.id=r.notification_id
                where r.tenant_id=$1 and r.membership_id=$2 and ($3::uuid is null or n.legal_entity_id=$3)
                  and (n.expires_at is null or n.expires_at>$4) and (not $5::boolean or r.read_at is null)
                  and ($6::timestamptz is null or (n.created_at,n.id)<($6,$7))
                  and exists(select 1 from platform.approval_responsibility_policy p
                    join platform.approval_responsibility_member rm on rm.tenant_id=p.tenant_id and rm.policy_id=p.id and rm.membership_id=r.membership_id
                    join platform.membership eligible on eligible.tenant_id=rm.tenant_id and eligible.id=rm.membership_id and eligible.status='Active'
                    join platform.identity eligible_identity on eligible_identity.tenant_id=eligible.tenant_id and eligible_identity.id=eligible.identity_id and eligible_identity.status='Active'
                    where p.tenant_id=n.tenant_id and p.id=n.policy_version_id and p.legal_entity_id=n.legal_entity_id
                      and p.owner_module=n.owner_module and p.owner_entity_type=n.owner_entity_type
                      and p.status='Active' and p.effective_from<=$4 and (p.effective_to is null or p.effective_to>$4)
                      and (select count(*) from platform.approval_responsibility_policy cp where cp.tenant_id=p.tenant_id
                        and cp.legal_entity_id=p.legal_entity_id and cp.owner_module=p.owner_module and cp.owner_entity_type=p.owner_entity_type
                        and cp.status='Active' and cp.effective_from<=$4 and (cp.effective_to is null or cp.effective_to>$4))=1
                      and exists(select 1 from platform.membership_role_assignment ra join platform.role role
                        on role.tenant_id=ra.tenant_id and role.id=ra.role_id and role.is_active
                        join platform.role_permission rp on rp.tenant_id=role.tenant_id and rp.role_id=role.id
                          and rp.permission_code='purchasing.request.approve'
                        where ra.tenant_id=eligible.tenant_id and ra.membership_id=eligible.id
                          and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=n.legal_entity_id))))
                order by n.created_at desc,n.id desc limit $8
                """, tenant.Value, firstApproverMembershipId, legalEntityId, DateTimeOffset.UtcNow,
                true, DBNull.Value, DBNull.Value, 51);
            var workPlan = await ReadExplainPlanAsync(adminConnectionString, tenant, """
                explain (analyze,buffers,format text)
                with current_actor as (
                    select m.id,m.identity_id from platform.membership m join platform.identity i
                      on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                    where m.tenant_id=$1 and m.id=$2 and m.identity_id=$3 and m.status='Active'
                ), active_policies as (
                    select p.id,p.assignment_mode,(select count(*) from platform.approval_responsibility_member cm
                      where cm.tenant_id=p.tenant_id and cm.policy_id=p.id) member_count
                    from platform.approval_responsibility_policy p where p.tenant_id=$1 and p.legal_entity_id=$4
                      and p.owner_module='purchasing' and p.owner_entity_type='purchase_requisition' and p.status='Active'
                      and p.effective_from<=$5 and (p.effective_to is null or p.effective_to>$5)
                ), current_policy as (
                    select id,assignment_mode,member_count from active_policies where (select count(*) from active_policies)=1
                )
                select a.id,a.owner_entity_id,a.resource_version from platform.approval_request a
                join current_policy p on p.id=a.policy_version_id
                join platform.approval_responsibility_member assigned on assigned.tenant_id=a.tenant_id and assigned.policy_id=p.id
                join platform.membership am on am.tenant_id=assigned.tenant_id and am.id=assigned.membership_id and am.status='Active'
                join platform.identity ai on ai.tenant_id=am.tenant_id and ai.id=am.identity_id and ai.status='Active'
                cross join current_actor actor
                where a.tenant_id=$1 and a.legal_entity_id=$4 and a.owner_module='purchasing'
                  and a.owner_entity_type='purchase_requisition' and a.state='Pending' and a.requested_by<>actor.identity_id
                  and ($10::uuid is null or a.owner_entity_id=$10)
                  and ((p.assignment_mode='Individual' and p.member_count=1) or (p.assignment_mode='Pool' and p.member_count>0))
                  and ($6::timestamptz is null or (a.created_at,a.id)<($6,$7))
                  and exists(select 1 from platform.membership_role_assignment ra join platform.role r
                    on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active join platform.role_permission rp
                    on rp.tenant_id=r.tenant_id and rp.role_id=r.id and rp.permission_code=$8
                    where ra.tenant_id=$1 and ra.membership_id=am.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$4)))
                  and (am.id=actor.id or exists(select 1 from platform.approval_delegation d
                    where d.tenant_id=$1 and d.legal_entity_id=$4 and d.delegator_id=ai.id and d.delegate_id=actor.identity_id
                      and d.permission_code=$8 and d.status='Active' and d.effective_from<=$5 and d.effective_to>$5))
                  and exists(select 1 from platform.membership_role_assignment ra join platform.role r
                    on r.tenant_id=ra.tenant_id and r.id=ra.role_id and r.is_active join platform.role_permission rp
                    on rp.tenant_id=r.tenant_id and rp.role_id=r.id and rp.permission_code=$8
                    where ra.tenant_id=$1 and ra.membership_id=actor.id
                      and (ra.scope_type='Tenant' or (ra.scope_type='LegalEntity' and ra.scope_id=$4)))
                order by a.created_at desc,a.id desc limit $9
                """, tenant.Value, firstApproverMembershipId, firstApproverActorId, legalEntityId,
                DateTimeOffset.UtcNow, DBNull.Value, DBNull.Value, "purchasing.request.approve", 51, DBNull.Value);
            var report = new
            {
                createdAtUtc = DateTimeOffset.UtcNow,
                workloadItems = workloadSize,
                notifications = workloadSize,
                actionSamples = actionSamples.Count,
                budgetsMilliseconds = new { unreadP95 = 500, myWorkP95 = 1500, decisionP95 = 2000 },
                measurements = new
                {
                    unread = PercentileSummary(inboxSamples), myWork = PercentileSummary(workSamples),
                    decision = PercentileSummary(actionSamples)
                },
                databaseCommandHeader = new
                {
                    unread = QueryCountSummary(inboxQueryCounts), myWork = QueryCountSummary(workQueryCounts),
                    decision = QueryCountSummary(actionQueryCounts)
                },
                queryPlans = new { unreadCount = notificationPlan, notificationPage = notificationPagePlan, myWork = workPlan },
                decisionApproverActor = secondApproverActorId
            };
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report, PerformanceReportJsonOptions));
            Assert.True(PercentileSummary(inboxSamples).P95 <= 500, $"Unread p95 exceeded 500ms: {PercentileSummary(inboxSamples).P95}ms");
            Assert.True(PercentileSummary(workSamples).P95 <= 1500, $"My Work p95 exceeded 1500ms: {PercentileSummary(workSamples).P95}ms");
            Assert.True(PercentileSummary(actionSamples).P95 <= 2000, $"Decision p95 exceeded 2000ms: {PercentileSummary(actionSamples).P95}ms");
            Console.WriteLine($"[eoe-p101-performance] report={reportPath} unreadP95={PercentileSummary(inboxSamples).P95}ms myWorkP95={PercentileSummary(workSamples).P95}ms decisionP95={PercentileSummary(actionSamples).P95}ms");
        }
        finally
        {
            await ExecuteAdminAsync(adminConnectionString, """
                delete from platform.notification_occurrence_recipient r using platform.notification_occurrence n
                where r.tenant_id=n.tenant_id and r.notification_id=n.id and n.tenant_id=$1
                  and n.owner_entity_id=any($2::uuid[]) and n.semantic_key like 'eoe-perf-%'
                """, tenant.Value, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from platform.notification_occurrence where tenant_id=$1 and owner_entity_id=any($2::uuid[]) and semantic_key like 'eoe-perf-%'",
                tenant.Value, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from business_purchasing.purchase_requisition_command where tenant_id=$1 and requisition_id=any($2::uuid[])",
                tenant.Value, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from business_purchasing.purchase_requisition_approval where tenant_id=$1 and requisition_id=any($2::uuid[])",
                tenant.Value, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from business_purchasing.purchase_requisition_state_history where tenant_id=$1 and legal_entity_id=$2 and requisition_id=any($3::uuid[])",
                tenant.Value, legalEntityId, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from platform.approval_request where tenant_id=$1 and owner_entity_id=any($2::uuid[]) and owner_module='purchasing' and owner_entity_type='purchase_requisition'",
                tenant.Value, requisitionIds);
            await ExecuteAdminAsync(adminConnectionString,
                "delete from business_purchasing.purchase_requisition where tenant_id=$1 and legal_entity_id=$2 and id=any($3::uuid[])",
                tenant.Value, legalEntityId, requisitionIds);
        }
    }

    private sealed record PercentileResult(double P50, double P95, double P99);

    private static PercentileResult PercentileSummary(IReadOnlyCollection<double> values)
    {
        var sorted = values.Order().ToArray();
        double At(double percentile) => sorted[Math.Clamp((int)Math.Ceiling(percentile * sorted.Length) - 1, 0, sorted.Length - 1)];
        return new(Math.Round(At(.50), 2), Math.Round(At(.95), 2), Math.Round(At(.99), 2));
    }

    private static object QueryCountSummary(List<int> values) => new
    {
        samples = values.Count,
        p50 = values.Count == 0 ? (int?)null : values.Order().ElementAt((int)Math.Ceiling(.50 * values.Count) - 1),
        p95 = values.Count == 0 ? (int?)null : values.Order().ElementAt((int)Math.Ceiling(.95 * values.Count) - 1),
        p99 = values.Count == 0 ? (int?)null : values.Order().ElementAt((int)Math.Ceiling(.99 * values.Count) - 1)
    };

    private static async Task<string> ReadExplainPlanAsync(string connectionString, TenantId tenantId,
        string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, tenantId);
        await using (var role = new NpgsqlCommand("set local role erp_app", connection, transaction))
            await role.ExecuteNonQueryAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        var lines = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) lines.Add(reader.GetString(0));
        await transaction.CommitAsync();
        return string.Join(Environment.NewLine, lines);
    }

    private static async Task VerifyApprovalDelegationEffectiveWindowAsync(
        string adminConnectionString, IPlatformApprovalWorkEligibilityCapability eligibility,
        IPlatformApprovalCapability approvals, TenantId tenant, Guid legalEntityId,
        Guid delegatorActorId, Guid delegateActorId, Guid delegateMembershipId,
        Guid requisitionId, Guid approvalRequestId)
    {
        var delegationId = Guid.CreateVersion7();
        await ExecuteAdminAsync(adminConnectionString, """
            insert into platform.approval_delegation
                (tenant_id,id,legal_entity_id,delegator_id,delegate_id,permission_code,effective_from,effective_to,status,reason,created_by)
            values($1,$2,$3,$4,$5,'purchasing.request.approve',now()-interval '2 hours',now()-interval '1 hour','Active',
                'اختبار انتهاء تفويض اعتماد طلبات الشراء',$6)
            """, tenant.Value, delegationId, legalEntityId, delegatorActorId, delegateActorId, delegatorActorId);
        try
        {
            var expiredWork = await eligibility.GetEligiblePendingAsync(tenant, delegateActorId,
                delegateMembershipId, legalEntityId, 25, null, null, requisitionId);
            Assert.DoesNotContain(expiredWork.Items, item => item.OwnerEntityId == requisitionId);
            var expiredDecision = await Assert.ThrowsAsync<InvalidOperationException>(() => approvals.DecideAsync(
                tenant, delegateActorId, delegateMembershipId, approvalRequestId,
                "Approved", "محاولة اعتماد بعد انتهاء التفويض", CancellationToken.None));
            Assert.Equal("platform.approval_not_responsible", expiredDecision.Message);
            Assert.Equal("Pending", (await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None))?.State);

            await ExecuteAdminAsync(adminConnectionString, """
                update platform.approval_delegation
                set effective_from=now()-interval '1 minute',effective_to=now()+interval '5 minutes'
                where tenant_id=$1 and id=$2
                """, tenant.Value, delegationId);
            var delegatedWork = await eligibility.GetEligiblePendingAsync(tenant, delegateActorId,
                delegateMembershipId, legalEntityId, 25, null, null, requisitionId);
            Assert.Contains(delegatedWork.Items, item => item.OwnerEntityId == requisitionId);

            await ExecuteAdminAsync(adminConnectionString, """
                update platform.approval_delegation set effective_to=now()-interval '1 second'
                where tenant_id=$1 and id=$2
                """, tenant.Value, delegationId);
            var workAfterExpiry = await eligibility.GetEligiblePendingAsync(tenant, delegateActorId,
                delegateMembershipId, legalEntityId, 25, null, null, requisitionId);
            Assert.DoesNotContain(workAfterExpiry.Items, item => item.OwnerEntityId == requisitionId);
            var decisionAfterExpiry = await Assert.ThrowsAsync<InvalidOperationException>(() => approvals.DecideAsync(
                tenant, delegateActorId, delegateMembershipId, approvalRequestId,
                "Approved", "محاولة اعتماد بعد انتهاء التفويض", CancellationToken.None));
            Assert.Equal("platform.approval_not_responsible", decisionAfterExpiry.Message);
            Assert.Equal("Pending", (await approvals.GetAsync(tenant, approvalRequestId, CancellationToken.None))?.State);
        }
        finally
        {
            await ExecuteAdminAsync(adminConnectionString,
                "delete from platform.approval_delegation where tenant_id=$1 and id=$2",
                tenant.Value, delegationId);
        }
    }

    private static async Task RestoreApprovalPermissionScopesAsync(string adminConnectionString, Guid tenantId,
        IReadOnlyList<(Guid Id, string ScopeType, Guid? ScopeId)> originalScopes)
    {
        foreach (var scope in originalScopes)
            await ExecuteAdminAsync(adminConnectionString,
                "update platform.membership_role_assignment set scope_type=$3,scope_id=$4 where tenant_id=$1 and id=$2",
                tenantId, scope.Id, scope.ScopeType, (object?)scope.ScopeId ?? DBNull.Value);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, HttpMethod method, string path,
        object body, Guid? correlationId = null)
    {
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await csrf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        if (correlationId is { } correlation) request.Headers.Add("X-Correlation-ID", correlation.ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<(Guid ActorId, Guid MembershipId, string Email)> FindSecondPermissionActorMembershipAsync(
        string connectionString, TenantId tenant, Guid excludedActor, Guid secondExcludedActor, Guid legalEntityId, string permission)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await SetTenantAsync(connection, tenant);
        const string sql = """
            select i.id,m.id,i.email
            from platform.identity i
            join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id
            join platform.membership_role_assignment a on a.tenant_id=m.tenant_id and a.membership_id=m.id
            join platform.role r on r.tenant_id=a.tenant_id and r.id=a.role_id and r.is_active
            join platform.role_permission p on p.tenant_id=r.tenant_id and p.role_id=r.id
            where i.tenant_id=$1 and i.id not in ($2,$3) and i.status='Active' and m.status='Active'
              and p.permission_code=$4 and (a.scope_type='Tenant' or (a.scope_type='LegalEntity' and a.scope_id=$5))
            order by i.email limit 1
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(tenant.Value);
        command.Parameters.AddWithValue(excludedActor);
        command.Parameters.AddWithValue(secondExcludedActor);
        command.Parameters.AddWithValue(permission);
        command.Parameters.AddWithValue(legalEntityId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"A third active Atlas membership with {permission} is required.");
        return (reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2));
    }
}

internal sealed class FixedUtcTimeProvider(DateTimeOffset instant) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => instant;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
