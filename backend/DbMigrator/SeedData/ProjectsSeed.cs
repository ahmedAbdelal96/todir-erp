namespace DbMigrator.SeedData;

public static class ProjectsSeed
{
    public static async Task<ProjectsSeedSummary> SeedAsync(SeedContext context, CancellationToken ct)
    {
        var customer = SeedIds.Child(context.Tenant.Id, "project-customer", 1);
        var internalProject = SeedIds.Child(context.Tenant.Id, "project-internal", 2);
        var capital = SeedIds.Child(context.Tenant.Id, "project-capital", 3);
        var fixedPrice = SeedIds.Child(context.Tenant.Id, "project-fixed-price", 4);
        var employee = SeedIds.Stable($"{context.Tenant.Id:D}:hr:employee:0001");
        var customerParty = SeedIds.Party(context.Tenant.Id, 1);
        await context.ExecuteAsync("insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,description,project_type,customer_party_id,manager_employee_id,start_date,target_end_date,lifecycle_state,execution_health,billing_model,currency_code,created_by,created_at,updated_at) values($1,$2,$3,'PRJ-0000001','تنفيذ منصة العملاء','مشروع خدمات مهنية للعميل مع تكلفة وفوترة منفصلة.','CustomerProject',$4,$5,'2026-09-01','2027-01-31','Active','OnTrack','TimeAndMaterials','EGP',$6,$7,$7) on conflict(tenant_id,id) do update set lifecycle_state='Active',updated_at=excluded.updated_at", ct, context.Tenant.Id, customer, context.EntityId, customerParty, employee, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,description,project_type,manager_employee_id,start_date,target_end_date,lifecycle_state,execution_health,billing_model,currency_code,created_by,created_at,updated_at) values($1,$2,$3,'PRJ-0000002','ترقية داخلية للنظام','مشروع داخلي بلا عميل أو فوترة.','InternalProject',$4,'2026-09-15','2026-12-31','ExecutionCompleted','OnTrack','NonBillable','EGP',$5,$6,$6) on conflict(tenant_id,id) do update set lifecycle_state='ExecutionCompleted',updated_at=excluded.updated_at", ct, context.Tenant.Id, internalProject, context.EntityId, employee, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,description,project_type,manager_employee_id,start_date,target_end_date,lifecycle_state,execution_health,billing_model,currency_code,created_by,created_at,updated_at) values($1,$2,$3,'PRJ-0000003','تجهيز خط إنتاج','مشروع رأسمالي يرسل التكاليف المؤهلة إلى الأصول الثابتة.','CapitalProject',$4,'2026-10-01','2027-06-30','Active','AtRisk','NonBillable','EGP',$5,$6,$6) on conflict(tenant_id,id) do update set lifecycle_state='Active',updated_at=excluded.updated_at", ct, context.Tenant.Id, capital, context.EntityId, employee, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,description,project_type,customer_party_id,manager_employee_id,start_date,target_end_date,lifecycle_state,execution_health,billing_model,currency_code,created_by,created_at,updated_at) values($1,$2,$3,'PRJ-0000004','تطبيق ثابت السعر','تنفيذ نطاق متفق عليه بقيمة عقد ثابتة.','CustomerProject',$4,$5,'2026-10-15','2027-02-15','Draft','NotAssessed','FixedPrice','EGP',$6,$7,$7) on conflict(tenant_id,id) do update set lifecycle_state='Draft',billing_model='FixedPrice',updated_at=excluded.updated_at", ct, context.Tenant.Id, fixedPrice, context.EntityId, customerParty, employee, context.AdministratorId, context.AsOf);

        var task = SeedIds.Child(context.Tenant.Id, "project-task", 1);
        await context.ExecuteAsync("insert into business_projects.project_task(tenant_id,id,project_id,title,description,status,priority,assigned_employee_id,planned_start,planned_end,progress_percent,sequence_no,created_by,created_at,updated_at) values($1,$2,$3,'تحليل المتطلبات','جلسات تحليل واعتماد نطاق العمل.','InProgress','High',$4,'2026-09-01','2026-09-20',55,1,$5,$6,$6) on conflict(tenant_id,id) do update set status=excluded.status,progress_percent=excluded.progress_percent,updated_at=excluded.updated_at", ct, context.Tenant.Id, task, customer, employee, context.AdministratorId, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project_milestone(tenant_id,id,project_id,task_id,name,due_date,reached_at,status) values($1,$2,$3,$4,'اعتماد التحليل','2026-09-20',$5,'Reached') on conflict(tenant_id,id) do update set status='Reached',reached_at=excluded.reached_at", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-milestone", 1), customer, task, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project_team_member(tenant_id,id,project_id,employee_id,role_code,allocation_percent,active_from,is_manager) values($1,$2,$3,$4,'PROJECT_MANAGER',100,'2026-09-01',true) on conflict(tenant_id,project_id,employee_id,role_code) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-team", 1), customer, employee);
        var rateCard = SeedIds.Child(context.Tenant.Id, "project-rate-card", 1);
        await context.ExecuteAsync("insert into business_projects.project_rate_card(tenant_id,id,legal_entity_id,code,name,currency_code,effective_from,status) values($1,$2,$3,'PS-EGY-2026','خدمات مهنية 2026','EGP','2026-01-01','Active') on conflict(tenant_id,id) do update set status='Active',currency_code='EGP'", ct, context.Tenant.Id, rateCard, context.EntityId);
        await context.ExecuteAsync("insert into business_projects.project_rate_card_line(tenant_id,id,rate_card_id,role_code,employee_id,cost_rate,billing_rate) values($1,$2,$3,'PROJECT_MANAGER',$4,250,700) on conflict(tenant_id,id) do update set cost_rate=excluded.cost_rate,billing_rate=excluded.billing_rate", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-rate-card-line", 1), rateCard, employee);
        var timeId = SeedIds.Child(context.Tenant.Id, "project-time", 1);
        await context.ExecuteAsync("insert into business_projects.project_time_entry(tenant_id,id,project_id,task_id,employee_id,work_date,duration_minutes,description,billable,state,cost_rate,cost_currency,cost_amount,billing_rate,billing_currency,billing_amount,finalized_at,idempotency_key,created_by,created_at) values($1,$2,$3,$4,$5,'2026-09-03',240,'تحليل وتوثيق المتطلبات',true,'Finalized',250,'EGP',1000,700,'EGP',2800,$6,'seed-project-time-1',$7,$6) on conflict(tenant_id,id) do update set state='Finalized',cost_amount=excluded.cost_amount,billing_amount=excluded.billing_amount", ct, context.Tenant.Id, timeId, customer, task, employee, context.AsOf, context.AdministratorId);
        await context.ExecuteAsync("insert into business_projects.project_time_approval(tenant_id,id,time_entry_id,action,actor_id,reason,occurred_at) values($1,$2,$3,'Finalized',$4,'development_seed',$5) on conflict(tenant_id,id) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-time-approval", 1), timeId, context.AdministratorId, context.AsOf);
        var budget = SeedIds.Child(context.Tenant.Id, "project-budget", 1); var budgetVersion = SeedIds.Child(context.Tenant.Id, "project-budget-version", 1);
        await context.ExecuteAsync("insert into business_projects.project_budget(tenant_id,id,project_id,name,currency_code,control_mode) values($1,$2,$3,'ميزانية التنفيذ','EGP','Warn') on conflict(tenant_id,project_id,name) do nothing", ct, context.Tenant.Id, budget, customer);
        await context.ExecuteAsync("insert into business_projects.project_budget_version(tenant_id,id,budget_id,version_no,state,original_amount,current_amount,approved_by,approved_at,created_by) values($1,$2,$3,1,'Approved',120000,120000,$4,$5,$4) on conflict(tenant_id,budget_id,version_no) do nothing", ct, context.Tenant.Id, budgetVersion, budget, context.AdministratorId, context.AsOf);
        var factId = SeedIds.Child(context.Tenant.Id, "project-cost-fact", 1);
        await context.ExecuteAsync("insert into business_projects.project_cost_fact(tenant_id,id,project_id,source_module,source_type,source_id,cost_category,original_currency,original_amount,base_currency,base_amount,fact_date,idempotency_key,created_at) values($1,$2,$3,'expenses','ExpenseFinalized',$4,'Travel','EGP',320,'EGP',320,'2026-09-04','seed-project-expense-1',$5) on conflict(tenant_id,idempotency_key) do nothing", ct, context.Tenant.Id, factId, customer, SeedIds.Child(context.Tenant.Id, "expenses-finalized", 3), context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project_commitment(tenant_id,id,project_id,source_module,source_id,commitment_date,currency_code,committed_amount,actualized_amount,open_amount,state,idempotency_key,created_at,updated_at) values($1,$2,$3,'purchasing','purchase-order-5','2026-09-05','EGP',750,0,750,'Open','seed-project-po-5',$4,$4) on conflict(tenant_id,idempotency_key) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-commitment", 1), customer, context.AsOf);
        await context.ExecuteAsync("insert into business_projects.project_forecast(tenant_id,id,project_id,version_no,state,actual_amount,open_commitment_amount,etc_amount,eac_amount,includes_open_commitments,assumptions,created_by,created_at) values($1,$2,$3,1,'Approved',320,750,900,1970,true,'ETC includes future work but not open commitments; open commitments are shown separately.',$4,$5) on conflict(tenant_id,project_id,version_no) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-forecast", 1), customer, context.AdministratorId, context.AsOf);
        var rule = SeedIds.Child(context.Tenant.Id, "project-billing-rule", 1);
        await context.ExecuteAsync("insert into business_projects.project_billing_rule(tenant_id,id,project_id,version_no,model,status,contract_value,currency_code,effective_from) values($1,$2,$3,1,'TimeAndMaterials','Active',250000,'EGP','2026-09-01') on conflict(tenant_id,project_id,version_no) do nothing", ct, context.Tenant.Id, rule, customer);
        await context.ExecuteAsync("insert into business_projects.project_billable_charge(tenant_id,id,project_id,source_type,source_id,charge_date,description,currency_code,cost_amount,billable_amount,state,idempotency_key,created_at) values($1,$2,$3,'TimeEntry',$4,'2026-09-03','وقت معتمد قابل للفوترة','EGP',1000,2800,'Eligible','seed-project-charge-1',$5) on conflict(tenant_id,idempotency_key) do nothing", ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-charge", 1), customer, timeId, context.AsOf);
        var constructionProjects = await SeedConstructionProjectsAsync(context, ct);
        return new(4 + constructionProjects, 1, 1, 1, 1);
    }

    private static async Task<int> SeedConstructionProjectsAsync(SeedContext context, CancellationToken ct)
    {
        if (context.Tenant.Id != SeedIds.AtlasTenant) return 0;
        var projects = new[]
        {
            ("PRJ-C01", "أعمال حفر الحي الأول", context.EntityId, 2),
            ("PRJ-C02", "إنشاء مبنى الخدمات", context.EntityId, 4),
            ("PRJ-C03", "الإشراف على أعمال التشطيب", context.EntityId, 6),
            ("PRJ-C04", "توسعة قائمة قيد التنفيذ", context.EntityId, 8),
            ("PRJ-C05", "مشروع الشركة الثانية", SeedIds.TenantSecondaryEntity(context.Tenant.Id), 10)
        };
        for (var index = 0; index < projects.Length; index++)
        {
            var (number, name, entity, customer) = projects[index];
            await context.ExecuteAsync("""
                insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,project_type,
                  customer_party_id,start_date,lifecycle_state,execution_health,billing_model,currency_code,created_by,created_at,updated_at)
                values($1,$2,$3,$4,$5,'CustomerProject',$6,'2026-09-01','Active','OnTrack','FixedPrice','EGP',$7,$8,$8)
                on conflict(tenant_id,id) do nothing
                """, ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "construction-project", index + 1), entity,
                number, name, SeedIds.Party(context.Tenant.Id, customer), context.AdministratorId, context.AsOf);
        }
        if (context.Tenant.Id == SeedIds.AtlasTenant)
        {
            // Projects owns its commitment projections of the approved Purchasing
            // sources. Seed the same facts normally delivered by the approval event.
            for (var index = 1; index <= 3; index++)
            {
                var project = SeedIds.Child(context.Tenant.Id, "construction-project", index == 1 ? 1 : 2);
                var order = SeedIds.Child(context.Tenant.Id, "purchase-order-construction", index);
                await context.ExecuteAsync("""
                    insert into business_projects.project_commitment(tenant_id,id,project_id,source_module,source_id,
                      commitment_date,currency_code,committed_amount,actualized_amount,open_amount,state,idempotency_key,created_at,updated_at)
                    values($1,$2,$3,'purchasing',$4,$5,$6,42000,0,42000,'Open',$7,$8,$8)
                    on conflict(tenant_id,source_module,source_id) do nothing
                    """, ct, context.Tenant.Id, SeedIds.Child(context.Tenant.Id, "project-commitment-construction", index),
                    project, order.ToString("D"), DateOnly.FromDateTime(context.AsOf.UtcDateTime).AddDays(-7), context.Tenant.BaseCurrency,
                    $"seed-construction-commitment-{index}", context.AsOf);
            }
        }
        return projects.Length;
    }
}

public sealed record ProjectsSeedSummary(int Projects, int Tasks, int TimeEntries, int CostFacts, int BillableCharges);
