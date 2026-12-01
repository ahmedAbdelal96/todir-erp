namespace DbMigrator.SeedData;

public static class SupportSeed
{
    public static async Task<SupportSeedSummary> SeedAsync(SeedContext context, CancellationToken ct)
    {
        var calendarId = SeedIds.Child(context.Tenant.Id, "support-calendar", 1);
        var policyId = SeedIds.Child(context.Tenant.Id, "support-sla-policy", 1);
        var defaultPolicyId = SeedIds.Child(context.Tenant.Id, "support-sla-policy", 2);
        var teamId = SeedIds.Child(context.Tenant.Id, "support-team", 1);
        var queueId = SeedIds.Child(context.Tenant.Id, "support-queue", 1);
        var routingRuleId = SeedIds.Child(context.Tenant.Id, "support-routing-rule", 1);
        var categoryId = SeedIds.Child(context.Tenant.Id, "support-category", 1);
        var articleEnId = SeedIds.Child(context.Tenant.Id, "support-article", 1);
        var articleArId = SeedIds.Child(context.Tenant.Id, "support-article", 2);
        var templateEnId = SeedIds.Child(context.Tenant.Id, "support-template", 1);
        var templateArId = SeedIds.Child(context.Tenant.Id, "support-template", 2);
        var knownIssueId = SeedIds.Child(context.Tenant.Id, "support-known-issue", 1);
        var requesterIdentityId = SeedIds.SupportExternalIdentity(context.Tenant.Id, "requester");
        var adminIdentityId = SeedIds.SupportExternalIdentity(context.Tenant.Id, "admin");
        var requesterScopeId = SeedIds.SupportPortalScope(context.Tenant.Id, "requester");
        var adminScopeId = SeedIds.SupportPortalScope(context.Tenant.Id, "admin");
        var portalSiteId = SeedIds.SupportPortalSite(context.Tenant.Id);
        await context.ExecuteAsync("insert into business_support.support_business_calendar(tenant_id,id,name,time_zone,working_days,daily_start,daily_end,holidays) values($1,$2,'Atlas Egypt business hours','Africa/Cairo','[1,2,3,4,5]'::jsonb,'08:00','17:00','[]'::jsonb) on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, calendarId);
        await context.ExecuteAsync("insert into business_support.support_sla_policy_version(tenant_id,id,legal_entity_id,name,priority,severity,channel,business_calendar_id,first_response_target_seconds,resolution_target_seconds,pause_policy,effective_from,created_by) values($1,$2,$3,'Standard support policy','Normal','Normal',null,$4,3600,28800,'WaitingCustomer',$5,$6) on conflict(tenant_id,id) do update set resolution_target_seconds=excluded.resolution_target_seconds", ct, context.Tenant.Id, policyId, context.EntityId, calendarId, context.AsOf, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_sla_policy_version(tenant_id,id,legal_entity_id,name,priority,severity,channel,business_calendar_id,first_response_target_seconds,resolution_target_seconds,pause_policy,effective_from,created_by) values($1,$2,$3,'Default support policy',null,null,null,$4,7200,43200,'WaitingCustomer',$5,$6) on conflict(tenant_id,id) do update set resolution_target_seconds=excluded.resolution_target_seconds", ct, context.Tenant.Id, defaultPolicyId, context.EntityId, calendarId, context.AsOf, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_team(tenant_id,id,name) values($1,$2,'Customer Care') on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, teamId);
        await context.ExecuteAsync("insert into business_support.support_queue(tenant_id,id,team_id,name) values($1,$2,$3,'New / Unassigned') on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, queueId, teamId);
        await context.ExecuteAsync("insert into business_support.support_routing_rule_version(tenant_id,id,name,priority,conditions,target_queue_id,assignment_mode,effective_from,created_by) values($1,$2,'Default intake queue',100,'{}'::jsonb,$3,'QueueOnly',$4,$5) on conflict(tenant_id,id) do update set target_queue_id=excluded.target_queue_id,status='Active'", ct, context.Tenant.Id, routingRuleId, queueId, context.AsOf, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_category(tenant_id,id,code,name_ar,name_en) values($1,$2,'TECHNICAL','مشكلة تقنية','Technical Issue') on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, categoryId);
        await context.ExecuteAsync("insert into business_support.support_knowledge_article(tenant_id,id,slug,title,locale,body,category_id,status,audience,created_by,published_at) values($1,$2,'delivery-delay','Delivery delay guidance','en','Check the delivery status and confirm the latest promised date with the customer.',$3,'Published','CustomerPortal',$4,$5) on conflict(tenant_id,slug,locale) do update set status='Published',audience='CustomerPortal',body=excluded.body", ct, context.Tenant.Id, articleEnId, categoryId, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_support.support_knowledge_article(tenant_id,id,slug,title,locale,body,category_id,status,audience,created_by,published_at) values($1,$2,'delivery-delay','إرشادات تأخر التسليم','ar','تحقق من حالة التسليم وأكد أحدث موعد متوقع مع العميل.',$3,'Published','CustomerPortal',$4,$5) on conflict(tenant_id,slug,locale) do update set status='Published',audience='CustomerPortal',body=excluded.body", ct, context.Tenant.Id, articleArId, categoryId, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_support.support_external_identity(tenant_id,id,channel,normalized_address,display_name,provider_identity_ref,verification_state,linked_party_id) values($1,$2,'Portal','seed-requester','Portal requester',$3,'Verified',$4) on conflict(tenant_id,id) do update set provider_identity_ref=excluded.provider_identity_ref,verification_state='Verified',linked_party_id=excluded.linked_party_id", ct, context.Tenant.Id, requesterIdentityId, SeedIds.Identity(context.Tenant.Id, "portal-requester").ToString("D"), SeedIds.Party(context.Tenant.Id, 1));
        await context.ExecuteAsync("insert into business_support.support_external_identity(tenant_id,id,channel,normalized_address,display_name,provider_identity_ref,verification_state,linked_party_id) values($1,$2,'Portal','seed-account-admin','Portal account administrator',$3,'Verified',$4) on conflict(tenant_id,id) do update set provider_identity_ref=excluded.provider_identity_ref,verification_state='Verified',linked_party_id=excluded.linked_party_id", ct, context.Tenant.Id, adminIdentityId, SeedIds.Identity(context.Tenant.Id, "portal-account-admin").ToString("D"), SeedIds.Party(context.Tenant.Id, 1));
        await context.ExecuteAsync("insert into business_support.support_portal_access_scope(tenant_id,id,external_identity_id,party_id,role,reason,granted_by) values($1,$2,$3,$4,'Requester','Development portal requester scenario',$5) on conflict do nothing", ct, context.Tenant.Id, requesterScopeId, requesterIdentityId, SeedIds.Party(context.Tenant.Id, 1), context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_portal_access_scope(tenant_id,id,external_identity_id,party_id,role,site_id,reason,granted_by) values($1,$2,$3,$4,'AccountAdmin',$5,'Development selected-site account administrator scenario',$6) on conflict do nothing", ct, context.Tenant.Id, adminScopeId, adminIdentityId, SeedIds.Party(context.Tenant.Id, 1), portalSiteId, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_reply_template(tenant_id,id,code,locale,name,body,status,created_by) values($1,$2,'acknowledgement','en','Acknowledgement','Hello {{CustomerName}}, we are reviewing case {{CaseNumber}}.','Active',$3) on conflict(tenant_id,code,locale) do update set status='Active',body=excluded.body", ct, context.Tenant.Id, templateEnId, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_reply_template(tenant_id,id,code,locale,name,body,status,created_by) values($1,$2,'acknowledgement','ar','إقرار استلام الطلب','مرحباً {{CustomerName}}، نراجع الحالة {{CaseNumber}}.','Active',$3) on conflict(tenant_id,code,locale) do update set status='Active',body=excluded.body", ct, context.Tenant.Id, templateArId, context.AdministratorId);
        await context.ExecuteAsync("insert into business_support.support_known_issue(tenant_id,id,code,title,description,status,workaround,created_by) values($1,$2,'KNOWN-DELIVERY-01','Delivery status delay','Provider status can remain pending during handoff.','Mitigated','Confirm the carrier reference before promising a new date.',$3) on conflict(tenant_id,code) do update set status='Mitigated',workaround=excluded.workaround", ct, context.Tenant.Id, knownIssueId, context.AdministratorId);
        var cases = new[]
        {
            (1, "استفسار عن موعد التسليم", "Open", "Normal", "Normal", "Manual"),
            (2, "توقف جهاز العميل", "Open", "High", "Major", "Phone"),
            (3, "طلب مستند الفاتورة", "Open", "Normal", "Minor", "Email"),
            (4, "حل مشكلة الدخول", "Resolved", "High", "Major", "WhatsApp"),
            (5, "استفسار مغلق", "Closed", "Low", "Minor", "Portal")
        };
        foreach (var item in cases)
        {
            var caseId = SeedIds.SupportCase(context.Tenant.Id, item.Item1);
            var conversationId = SeedIds.SupportConversation(context.Tenant.Id, item.Item1);
            var messageId = SeedIds.SupportMessage(context.Tenant.Id, item.Item1);
            var number = $"SUP-SEED-{item.Item1:00}";
            var portalRequester = item.Item1 == 5 ? requesterIdentityId : (Guid?)null;
            var portalSite = item.Item1 == 5 ? portalSiteId : (Guid?)null;
            await context.ExecuteAsync("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,subject,status,priority,severity,channel,creation_idempotency_key,created_by,created_at,updated_at,site_id,requester_external_identity_id) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$13,$14,$15) on conflict(tenant_id,id) do update set status=excluded.status,priority=excluded.priority,severity=excluded.severity,updated_at=excluded.updated_at,site_id=excluded.site_id,requester_external_identity_id=excluded.requester_external_identity_id", ct, context.Tenant.Id, caseId, context.EntityId, number, SeedIds.Party(context.Tenant.Id, 1), item.Item2, item.Item3, item.Item4, item.Item5, item.Item6, $"seed-support-case-{item.Item1}", context.AdministratorId, context.AsOf, (object?)portalSite ?? DBNull.Value, (object?)portalRequester ?? DBNull.Value);
            await context.ExecuteAsync("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$6) on conflict(tenant_id,id) do update set channel=excluded.channel,last_activity_at=excluded.last_activity_at", ct, context.Tenant.Id, conversationId, caseId, item.Item6, $"seed-support-thread-{item.Item1}", context.AsOf);
            await context.ExecuteAsync("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values($1,$2,$3,$4,'Customer','Agent',$5,$6,$7,$8) on conflict(tenant_id,id) do update set text_body=excluded.text_body", ct, context.Tenant.Id, messageId, conversationId, caseId, context.AdministratorId, item.Item2, $"seed-support-message-{item.Item1}", context.AsOf);
        }
        return new(cases.Length, cases.Length, cases.Length, true);
    }
}

public sealed record SupportSeedSummary(int Cases, int Conversations, int Messages, bool NoProviderScenario);
