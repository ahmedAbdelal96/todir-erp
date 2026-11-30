namespace DbMigrator.SeedData;

public static class SupportSeed
{
    public static async Task<SupportSeedSummary> SeedAsync(SeedContext context, CancellationToken ct)
    {
        var cases = new[]
        {
            (1, "استفسار عن موعد التسليم", "Open", "Normal", "Normal", "Manual"),
            (2, "توقف جهاز العميل", "InProgress", "High", "Major", "Phone"),
            (3, "طلب مستند الفاتورة", "Waiting", "Normal", "Minor", "Email"),
            (4, "حل مشكلة الدخول", "Resolved", "High", "Major", "WhatsApp"),
            (5, "استفسار مغلق", "Closed", "Low", "Minor", "Portal")
        };
        foreach (var item in cases)
        {
            var caseId = SeedIds.SupportCase(context.Tenant.Id, item.Item1);
            var conversationId = SeedIds.SupportConversation(context.Tenant.Id, item.Item1);
            var messageId = SeedIds.SupportMessage(context.Tenant.Id, item.Item1);
            var number = $"SUP-SEED-{item.Item1:00}";
            await context.ExecuteAsync("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,subject,status,priority,severity,channel,creation_idempotency_key,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$13) on conflict(tenant_id,id) do update set status=excluded.status,priority=excluded.priority,severity=excluded.severity,updated_at=excluded.updated_at", ct, context.Tenant.Id, caseId, context.EntityId, number, SeedIds.Party(context.Tenant.Id, 1), item.Item2, item.Item3, item.Item4, item.Item5, item.Item6, $"seed-support-case-{item.Item1}", context.AdministratorId, context.AsOf);
            await context.ExecuteAsync("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$6) on conflict(tenant_id,id) do update set channel=excluded.channel,last_activity_at=excluded.last_activity_at", ct, context.Tenant.Id, conversationId, caseId, item.Item6, $"seed-support-thread-{item.Item1}", context.AsOf);
            await context.ExecuteAsync("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values($1,$2,$3,$4,'Customer','Agent',$5,$6,$7,$8) on conflict(tenant_id,id) do update set text_body=excluded.text_body", ct, context.Tenant.Id, messageId, conversationId, caseId, context.AdministratorId, item.Item2, $"seed-support-message-{item.Item1}", context.AsOf);
        }
        return new(cases.Length, cases.Length, cases.Length, true);
    }
}

public sealed record SupportSeedSummary(int Cases, int Conversations, int Messages, bool NoProviderScenario);
