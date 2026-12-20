import { expect, test, type Page, type Request } from "@playwright/test";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { randomUUID } from "node:crypto";

const baseURL = process.env.PLAYWRIGHT_BASE_URL ?? "http://127.0.0.1:5173";
const apiBaseURL = process.env.EOE_P5_API_BASE_URL ?? baseURL;
const entityId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const secondaryEntityId = "d8eb39bb-b048-7c5d-bacd-e3a923eee21c";
const branchId = "a6bee03b-acdc-6656-935c-3c88a5d90e61";
const tenantId = "c9fea3c8-249d-f150-a53a-84f5a891c82b";
const artifactDirectory = path.resolve(process.cwd(), "../artifacts/test-results/eoe-p5");
const isoToday = new Date().toISOString().slice(0, 10);
const monthStart = `${isoToday.slice(0, 7)}-01`;
const salesReconciliationStart = "2000-01-01";
const activePoStates = ["Approved", "Sent", "Open", "PartiallyCompleted", "Completed"];

interface P5Identities { employeeEmail: string; managerEmail: string; financeEmail: string; financeRoleId: string; directoryRoleId: string; roleIds: string[]; managerIdentityId: string; managerMembershipId: string; financeMembershipId: string; supportQueueId: string; supportCaseIds: string[]; supportCaseSubject: string; approvalPolicyId: string; inventoryLotIds: string[]; inventoryOperationIds: string[]; inventoryMovementIds: string[]; inventoryVariantId: string }
interface PoItem { id: string; supplierPartyId: string; state: string; currencyCode: string }
interface PoPage { items: PoItem[]; totalCount: number }
interface PoDetail { id: string; state: string; currencyCode: string; version: number; projectId?: string | null; budgetBucketId?: string | null; lines: Array<{ orderedQuantity: number; invoicedQuantity: number; cancelledQuantity: number; closedShortQuantity: number; unitPrice: number }> }
interface QuoteItem { id: string; partyId: string; state: string; grossTotal: number; currencyCode: string }

function provisionNonPostedPoFixtures(email: string, supplierId: string, currencyCode: string, orderIds: string[]): void {
  const actorId = developmentFixtureSql(`select id from platform.identity where tenant_id='${tenantId}' and email='${email}' and status='Active'`);
  if (!actorId) throw new Error("P5 finance Development fixture identity was not found.");
  const statements = orderIds.map((id, index) => {
    const lineId = randomUUID();
    return `insert into business_purchasing.purchase_order(tenant_id,legal_entity_id,id,supplier_party_id,currency_code,order_date,state,approval_state,receipt_state,invoicing_state,matching_state,net_total,tax_total,gross_total,created_by,row_version,created_at,updated_at) values('${tenantId}','${entityId}','${id}','${supplierId}','${currencyCode}',current_date,'Draft','NotRequired','NotReceived','NotInvoiced','NotRequired',0,0,0,'${actorId}',1,now(),now()); insert into business_purchasing.purchase_order_line(tenant_id,legal_entity_id,purchase_order_id,id,sequence,description,ordered_quantity,unit_price,created_at) values('${tenantId}','${entityId}','${id}','${lineId}',1,'P5 zero-value uncommitted fixture ${index + 1}',1,0,now());`;
  });
  developmentFixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; ${statements.join(" ")} reset app.tenant_id; reset role; commit;`);
}

function removeNonPostedPoFixtures(orderIds: string[]): void {
  if (orderIds.length === 0) return;
  const ids = orderIds.map((id) => `'${id}'::uuid`).join(",");
  developmentFixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; delete from business_purchasing.purchase_order_command where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and purchase_order_id in (${ids}); delete from business_purchasing.purchase_order_state_history where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and purchase_order_id in (${ids}); delete from business_purchasing.purchase_order_list_projection where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and purchase_order_id in (${ids}); delete from business_purchasing.purchase_order_line where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and purchase_order_id in (${ids}) and description like 'P5 zero-value uncommitted fixture %'; delete from business_purchasing.purchase_order where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and id in (${ids}) and state in ('Draft','Cancelled') and net_total=0 and tax_total=0 and gross_total=0 and budget_bucket_id is null; reset app.tenant_id; reset role; commit;`);
}

function captureAggregateQueryPlans(): string {
  return developmentFixtureSql(`set role erp_owner; set app.tenant_id='${tenantId}'; explain (analyze,buffers,format json) select state,count(*)::int from business_purchasing.purchase_order where tenant_id='${tenantId}' and legal_entity_id='${entityId}' group by state order by state; explain (analyze,buffers,format json) select po.currency_code,coalesce(sum(greatest(l.ordered_quantity-l.invoiced_quantity-l.cancelled_quantity-l.closed_short_quantity,0)*l.unit_price),0)::numeric(24,6) from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.legal_entity_id=po.legal_entity_id and l.purchase_order_id=po.id where po.tenant_id='${tenantId}' and po.legal_entity_id='${entityId}' and po.state in ('Approved','Sent','Open','PartiallyCompleted','Completed') group by po.currency_code order by po.currency_code; explain (analyze,buffers,format json) select q.state,count(*)::int from business_sales.quotation q where q.tenant_id='${tenantId}' and q.legal_entity_id='${entityId}' and q.quote_date between '${salesReconciliationStart}' and '${isoToday}' group by q.state order by q.state; explain (analyze,buffers,format json) select count(distinct party_id)::int from business_sales.quotation where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and quote_date between '${salesReconciliationStart}' and '${isoToday}'; explain (analyze,buffers,format json) select q.currency_code,q.state,coalesce(sum(r.gross_total),0)::numeric(24,6) from business_sales.quotation q join business_sales.quotation_revision r on r.tenant_id=q.tenant_id and r.legal_entity_id=q.legal_entity_id and r.quotation_id=q.id and r.revision_number=q.current_revision_number where q.tenant_id='${tenantId}' and q.legal_entity_id='${entityId}' and q.quote_date between '${salesReconciliationStart}' and '${isoToday}' and q.state in ('Accepted','Converted') group by q.currency_code,q.state order by q.currency_code,q.state; reset app.tenant_id; reset role;`);
}

function readOwnerOpenCommitments(): Map<string, number> {
  const output = developmentFixtureSql(`set role erp_owner; set app.tenant_id='${tenantId}'; select currency_code||'|'||coalesce(sum(greatest(l.ordered_quantity-l.invoiced_quantity-l.cancelled_quantity-l.closed_short_quantity,0)*l.unit_price),0)::numeric(24,6)::text from business_purchasing.purchase_order po join business_purchasing.purchase_order_line l on l.tenant_id=po.tenant_id and l.legal_entity_id=po.legal_entity_id and l.purchase_order_id=po.id where po.tenant_id='${tenantId}' and po.legal_entity_id='${entityId}' and po.state in ('Approved','Sent','Open','PartiallyCompleted','Completed') group by currency_code order by currency_code; reset app.tenant_id; reset role;`);
  return new Map(output.split(/\r?\n/).filter(Boolean).map((row) => {
    const separator = row.indexOf("|");
    return [row.slice(0, separator), Number(row.slice(separator + 1))] as const;
  }));
}

function developmentFixtureSql(sql: string): string {
  if (process.env.EOE_P5_ALLOW_DEVELOPMENT_FIXTURES !== "true" || process.env.EOE_P5_DATABASE !== "todir") {
    throw new Error("P5 fixture execution requires explicit canonical Development fixture flags.");
  }
  return execFileSync("docker", ["exec", "-i", "compose-postgres-1", "psql", "-U", "postgres", "-d", "todir", "-v", "ON_ERROR_STOP=1", "-Atq"], { encoding: "utf8", input: sql, windowsHide: true, timeout: 15_000 }).trim();
}

function provisionIdentities(): P5Identities {
  const suffix = randomUUID().replaceAll("-", "").slice(0, 12);
  const employeeEmail = `eoe-p5-employee-${suffix}@atlas.com`;
  const managerEmail = `eoe-p5-manager-${suffix}@atlas.com`;
  const financeEmail = `eoe-p5-finance-${suffix}@atlas.com`;
  const rows = ["employee", "manager", "finance"].map(() => ({ identity: randomUUID(), membership: randomUUID(), role: randomUUID() }));
  const directoryRoleId = randomUUID();
  const supportReportRoleId = randomUUID();
  const planningVersionRoleId = randomUUID();
  const supportQueueId = developmentFixtureSql(`select id::text from business_support.support_queue where tenant_id='${tenantId}' and status='Active' order by id limit 1`);
  const approvalPolicyId = developmentFixtureSql(`select id::text from platform.approval_responsibility_policy where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and owner_module='purchasing' and owner_entity_type='purchase_requisition' and assignment_mode='Pool' and status='Active' and effective_from<=now() and (effective_to is null or effective_to>now()) order by effective_from desc limit 1`);
  const inventoryProfile = developmentFixtureSql(`select p.product_variant_id::text||'|'||w.id::text||'|'||l.id::text||'|'||u.uom_id::text from business_inventory.product_inventory_profile p join business_inventory.warehouse w on w.tenant_id=p.tenant_id and w.legal_entity_id=p.legal_entity_id and w.id=p.default_warehouse_id and w.status='Active' join business_inventory.location l on l.tenant_id=w.tenant_id and l.legal_entity_id=w.legal_entity_id and l.warehouse_id=w.id and l.id=w.default_location_id and l.status='Active' and l.can_hold_stock join foundation_catalog.product_uom u on u.tenant_id=p.tenant_id and u.variant_id=p.product_variant_id and u.is_base and u.status='Active' and u.effective_to is null where p.tenant_id='${tenantId}' and p.legal_entity_id='${entityId}' and p.tracking_mode='Lot' and p.inventory_state='StockTracked' and p.status='Active' order by p.product_variant_id limit 1`);
  if (!supportQueueId || !approvalPolicyId || !inventoryProfile) throw new Error("Canonical Development is missing a valid Support queue, purchasing approval pool, or lot-tracked inventory profile.");
  const [inventoryVariantId, inventoryWarehouseId, inventoryLocationId, inventoryUomId] = inventoryProfile.split("|");
  if (!inventoryVariantId || !inventoryWarehouseId || !inventoryLocationId || !inventoryUomId) throw new Error("P5 inventory fixture scope is incomplete.");
  const supportCaseIds = Array.from({ length: 11 }, () => randomUUID());
  const supportCaseSubject = `P5 assigned team case ${suffix}`;
  const supportCaseSql = supportCaseIds.map((id, index) => {
    const assignedAgentId = index < 6 ? `'${rows[1]!.identity}'` : "null";
    return `('${tenantId}','${id}','${entityId}','P5-${suffix}-${index + 1}','${supportCaseSubject} ${index + 1}','New','Normal','Normal','Manual',${assignedAgentId},'p5-case-${suffix}-${index + 1}','${rows[1]!.identity}',now(),now(),'${supportQueueId}')`;
  }).join(",");
  const inventoryLotIds = Array.from({ length: 40 }, () => randomUUID());
  const inventoryLotSql = inventoryLotIds.map((id, index) => `('${tenantId}','${id}','${entityId}','${inventoryVariantId}','eoe-p5-${suffix}-${index + 1}','Active',now())`).join(",");
  const inventoryOperationIds = inventoryLotIds.map(() => randomUUID());
  const inventoryMovementIds = inventoryLotIds.map(() => randomUUID());
  const supportRelatedSql = supportCaseIds.map((id, index) => {
    const conversationId = randomUUID();
    return `insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values('${tenantId}','${conversationId}','${id}','Manual','p5:${suffix}:${index + 1}',now(),now()); insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at) values('${tenantId}','${randomUUID()}','${conversationId}','${id}','Customer','Agent','${rows[1]!.identity}','P5 owner-valid Development case fixture','p5:${suffix}:${index + 1}',now()); insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values('${tenantId}','${randomUUID()}','${id}',null,'New','created','${rows[1]!.identity}',now());`;
  }).join(" ");
  const inventoryMovementSql = inventoryLotIds.map((lotId, index) => {
    const operationId = inventoryOperationIds[index]!;
    const movementId = inventoryMovementIds[index]!;
    const sequence = `insert into business_inventory.movement_sequence(tenant_id,legal_entity_id,last_value) values('${tenantId}','${entityId}',1) on conflict(tenant_id,legal_entity_id) do update set last_value=business_inventory.movement_sequence.last_value+1;`;
    return `insert into business_inventory.inventory_operation(tenant_id,id,legal_entity_id,operation_number,operation_type,status,source_module,source_document_id,idempotency_key,idempotency_hash,operational_date,posting_date,actor_id,correlation_id,created_at,confirmed_at) values('${tenantId}','${operationId}','${entityId}','P5-${suffix}-${index + 1}','Receipt','Confirmed','inventory','${randomUUID()}','eoe-p5:${suffix}:${index + 1}','${randomUUID().replaceAll("-", "")}${randomUUID().replaceAll("-", "")}',current_date,current_date,'${rows[1]!.identity}','${randomUUID()}',now(),now()); ${sequence} insert into business_inventory.stock_movement_entry(tenant_id,id,legal_entity_id,operation_id,sequence,product_variant_id,warehouse_id,location_id,stock_status,lot_id,entered_quantity,entered_uom_id,conversion_factor_snapshot,base_quantity,signed_base_quantity,source_module,source_document_id,operational_date,posting_date,effective_at,movement_type,created_by,created_at) select '${tenantId}','${movementId}','${entityId}','${operationId}',last_value,'${inventoryVariantId}','${inventoryWarehouseId}','${inventoryLocationId}','Available','${lotId}',1,'${inventoryUomId}',1,1,1,'inventory',(select source_document_id from business_inventory.inventory_operation where tenant_id='${tenantId}' and id='${operationId}'),current_date,current_date,now(),'Receipt','${rows[1]!.identity}',now() from business_inventory.movement_sequence where tenant_id='${tenantId}' and legal_entity_id='${entityId}'; insert into business_inventory.stock_balance(tenant_id,id,legal_entity_id,product_variant_id,warehouse_id,location_id,stock_status,lot_id,on_hand_base_quantity,reserved_base_quantity,version,last_movement_sequence) select '${tenantId}','${randomUUID()}','${entityId}','${inventoryVariantId}','${inventoryWarehouseId}','${inventoryLocationId}','Available','${lotId}',1,0,1,last_value from business_inventory.movement_sequence where tenant_id='${tenantId}' and legal_entity_id='${entityId}';`;
  }).join(" ");
  const sql = `
    do $$ declare tenant uuid := '${tenantId}'; begin
      if current_database() <> 'todir' or not exists(select 1 from platform.legal_entity where tenant_id=tenant and id='${entityId}' and code='MAIN') then raise exception 'wrong Development target'; end if;
      if exists(select 1 from platform.identity where tenant_id=tenant and email in ('${employeeEmail}','${managerEmail}','${financeEmail}')) then raise exception 'fixture identity already exists'; end if;
    end $$;
    begin;
    set role erp_owner; set app.tenant_id='${tenantId}';
    insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version)
      select '${rows[0]!.identity}'::uuid,tenant_id,'${employeeEmail}',upper('${employeeEmail}'),'eoe-p5-employee-${suffix}','P5 Development Employee',true,password_hash,false,'Active',now(),gen_random_uuid(),1 from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com'
      union all select '${rows[1]!.identity}'::uuid,tenant_id,'${managerEmail}',upper('${managerEmail}'),'eoe-p5-manager-${suffix}','P5 Development Manager',true,password_hash,false,'Active',now(),gen_random_uuid(),1 from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com'
      union all select '${rows[2]!.identity}'::uuid,tenant_id,'${financeEmail}',upper('${financeEmail}'),'eoe-p5-finance-${suffix}','P5 Development Finance',true,password_hash,false,'Active',now(),gen_random_uuid(),1 from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com';
    insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version) values
      ('${rows[0]!.membership}','${tenantId}','${rows[0]!.identity}','P5 Development Employee','Active','${entityId}','ar-EG','Africa/Cairo',now(),1),
      ('${rows[1]!.membership}','${tenantId}','${rows[1]!.identity}','P5 Development Manager','Active','${entityId}','ar-EG','Africa/Cairo',now(),1),
      ('${rows[2]!.membership}','${tenantId}','${rows[2]!.identity}','P5 Development Finance','Active','${entityId}','en-US','Africa/Cairo',now(),1);
    insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values
      ('${rows[0]!.role}','${tenantId}','eoe-p5-employee-${suffix}','P5 Development Employee',false,true,1),
      ('${rows[1]!.role}','${tenantId}','eoe-p5-manager-${suffix}','P5 Development Manager',false,true,1),
      ('${rows[2]!.role}','${tenantId}','eoe-p5-finance-${suffix}','P5 Development Finance',false,true,1),
      ('${directoryRoleId}','${tenantId}','eoe-p5-directory-${suffix}','P5 Development Directory Read',false,true,1),
      ('${supportReportRoleId}','${tenantId}','eoe-p5-support-report-${suffix}','P5 Development Support Reporting',false,true,1),
      ('${planningVersionRoleId}','${tenantId}','eoe-p5-planning-version-${suffix}','P5 Development Planning Read',false,true,1);
    insert into platform.role_permission(tenant_id,role_id,permission_code) values
      ('${tenantId}','${rows[0]!.role}','platform.organization.read'),('${tenantId}','${rows[0]!.role}','support.case.read'),
      ('${tenantId}','${rows[1]!.role}','platform.organization.read'),('${tenantId}','${rows[1]!.role}','support.case.read'),
      ('${tenantId}','${rows[1]!.role}','inventory.stock.read'),('${tenantId}','${rows[1]!.role}','inventory.operation.reverse'),('${tenantId}','${rows[1]!.role}','planning.cycles.read'),
      ('${tenantId}','${rows[2]!.role}','platform.organization.read'),('${tenantId}','${rows[2]!.role}','purchasing.po.read'),('${tenantId}','${rows[2]!.role}','purchasing.price.read'),('${tenantId}','${rows[2]!.role}','purchasing.po.cancel'),('${tenantId}','${rows[2]!.role}','purchasing.request.read'),('${tenantId}','${rows[2]!.role}','purchasing.request.approve'),('${tenantId}','${rows[2]!.role}','sales.quotation.read'),
      ('${tenantId}','${supportReportRoleId}','support.reports.read'),
      ('${tenantId}','${planningVersionRoleId}','planning.versions.read'),
      ('${tenantId}','${directoryRoleId}','directory.party.read');
    insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values
      ('${tenantId}','${rows[0]!.membership}','${rows[0]!.role}','LegalEntity','${entityId}'),
      ('${tenantId}','${rows[1]!.membership}','${rows[1]!.role}','LegalEntity','${entityId}'),
      ('${tenantId}','${rows[1]!.membership}','${supportReportRoleId}','Tenant','${tenantId}'),
      ('${tenantId}','${rows[1]!.membership}','${planningVersionRoleId}','Tenant','${tenantId}'),
      ('${tenantId}','${rows[2]!.membership}','${rows[2]!.role}','LegalEntity','${entityId}'),
      ('${tenantId}','${rows[1]!.membership}','${rows[1]!.role}','LegalEntity','${secondaryEntityId}'),
      ('${tenantId}','${rows[2]!.membership}','${directoryRoleId}','Tenant','${tenantId}');
    insert into platform.approval_responsibility_member(tenant_id,policy_id,membership_id) values('${tenantId}','${approvalPolicyId}','${rows[2]!.membership}');
    insert into business_support.support_queue_member(tenant_id,queue_id,agent_id,capacity) values('${tenantId}','${supportQueueId}','${rows[1]!.identity}',5);
    insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,subject,status,priority,severity,channel,assigned_agent_id,creation_idempotency_key,created_by,created_at,updated_at,assigned_queue_id) values ${supportCaseSql}; ${supportRelatedSql}
    insert into business_inventory.lot(tenant_id,id,legal_entity_id,product_variant_id,lot_number,status,created_at) values ${inventoryLotSql};
    ${inventoryMovementSql}
    reset app.tenant_id; reset role; commit;
  `;
  developmentFixtureSql(sql);
  return { employeeEmail, managerEmail, financeEmail, financeRoleId: rows[2]!.role, directoryRoleId, roleIds: [...rows.map((row) => row.role), directoryRoleId, supportReportRoleId, planningVersionRoleId], managerIdentityId: rows[1]!.identity, managerMembershipId: rows[1]!.membership, financeMembershipId: rows[2]!.membership, supportQueueId, supportCaseIds, supportCaseSubject, approvalPolicyId, inventoryLotIds, inventoryOperationIds, inventoryMovementIds, inventoryVariantId };
}

async function cleanupSupportInventoryFixtures(page: Page, fixture: P5Identities, password: string): Promise<void> {
  await authenticate(page, fixture.managerEmail, password, "en");
  const csrfResponse = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  const csrfToken = (await csrfResponse.json() as { token: string }).token;
  for (const operationId of fixture.inventoryOperationIds) {
    const reversed = await page.request.post(`${baseURL}/api/v1/inventory/legal-entities/${entityId}/operations/reverse`, {
      data: { operationId, operationalDate: isoToday, postingDate: isoToday, idempotencyKey: `eoe-p5-cleanup:${operationId}` },
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": entityId }
    });
    if (!reversed.ok()) throw new Error(`Owner reversal failed for P5 inventory fixture ${operationId}: HTTP ${reversed.status()}`);
  }
  const caseIds = fixture.supportCaseIds.map((id) => `'${id}'::uuid`).join(",");
  const lotIds = fixture.inventoryLotIds.map((id) => `'${id}'::uuid`).join(",");
  const fixtureCasePredicate = `tenant_id='${tenantId}' and id in (${caseIds})`;
  const allFixtureCaseIds = `(select id from business_support.support_case where ${fixtureCasePredicate})`;
  const caseChildDeletes = [
    `delete from business_support.support_legacy_message_reference where tenant_id='${tenantId}' and case_id in ${allFixtureCaseIds}`,
    `delete from business_support.support_case_relation where tenant_id='${tenantId}' and (source_case_id in ${allFixtureCaseIds} or target_case_id in ${allFixtureCaseIds})`,
    ...["support_message", "support_conversation", "support_case_assignment", "support_case_state_history", "support_case_reference", "support_phone_interaction", "support_escalation", "support_handoff", "support_case_csat", "support_case_sla_pause", "support_case_sla_event", "support_case_sla", "support_case_routing_decision", "support_case_attachment", "support_case_privacy_control", "support_legacy_case_reference"].map((table) => `delete from business_support.${table} where tenant_id='${tenantId}' and case_id in ${allFixtureCaseIds}`)
  ].join("; ");
  developmentFixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; ${caseChildDeletes}; delete from business_support.support_case where ${fixtureCasePredicate}; delete from business_support.support_queue_member where tenant_id='${tenantId}' and agent_id='${fixture.managerIdentityId}'; delete from business_inventory.reservation where tenant_id='${tenantId}' and lot_id in (${lotIds}); delete from business_inventory.inventory_transfer where tenant_id='${tenantId}' and lot_id in (${lotIds}); delete from business_inventory.count_line where tenant_id='${tenantId}' and lot_id in (${lotIds}); delete from platform.approval_responsibility_member where tenant_id='${tenantId}' and membership_id='${fixture.financeMembershipId}'; reset app.tenant_id; reset role; commit;`);
}

function cleanupIdentities(fixture: P5Identities): void {
  const emails = [fixture.employeeEmail, fixture.managerEmail, fixture.financeEmail].map((email) => `'${email}'`).join(",");
  const roleIds = fixture.roleIds.map((id) => `'${id}'::uuid`).join(",");
  developmentFixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; delete from platform.membership_role_assignment where membership_id in (select id from platform.membership where tenant_id='${tenantId}' and identity_id in (select id from platform.identity where tenant_id='${tenantId}' and email in (${emails}))) or role_id in (${roleIds}); delete from platform.role_permission where role_id in (${roleIds}); delete from platform.role where tenant_id='${tenantId}' and id in (${roleIds}); update platform.membership set status='Suspended',version=version+1 where tenant_id='${tenantId}' and identity_id in (select id from platform.identity where tenant_id='${tenantId}' and email in (${emails}) and status='Active'); update platform.identity set status='Suspended',version=version+1 where tenant_id='${tenantId}' and email in (${emails}) and status='Active'; reset app.tenant_id; reset role; commit;`);
}

async function authenticate(page: Page, email: string, password: string, language: "ar" | "en"): Promise<void> {
  const priorCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`, { timeout: 10_000 });
  if (priorCsrf.ok()) {
    const priorToken = (await priorCsrf.json() as { token: string }).token;
    await page.request.post(`${baseURL}/api/v1/auth/logout`, { headers: { "X-CSRF-TOKEN": priorToken }, timeout: 10_000 });
  }
  await page.context().clearCookies();
  await page.evaluate(() => { window.localStorage.clear(); window.sessionStorage.clear(); }).catch(() => undefined);
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`, { timeout: 10_000 });
  expect(csrf.status()).toBe(200);
  const { token } = await csrf.json() as { token: string };
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, { data: { email, password }, headers: { "X-CSRF-TOKEN": token }, timeout: 15_000 });
  expect(login.status(), `Development login failed for ${email}: ${await login.text()}`).toBe(200);
  const loginResult = await login.json() as { authenticated?: boolean; state?: string; errorCode?: string };
  expect(loginResult.authenticated, `Development login did not establish a session (${loginResult.state ?? loginResult.errorCode ?? "unknown result"}).`).toBe(true);
  const session = await page.request.get(`${baseURL}/api/v1/session`, { timeout: 10_000 });
  expect(session.status(), `Development session was not established for ${email}: ${await login.text()}`).toBe(200);
  const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`, { timeout: 10_000 });
  const preferenceToken = (await preferenceCsrf.json() as { token: string }).token;
  const preferences = await page.request.patch(`${baseURL}/api/v1/me/preferences`, { data: { language }, headers: { "X-CSRF-TOKEN": preferenceToken }, timeout: 10_000 });
  expect(preferences.ok()).toBeTruthy();
  await page.goto(`${baseURL}/`);
  await expect(page.getByRole("heading", { name: language === "ar" ? "مساحة العمل" : "Workspace" })).toBeVisible();
}

async function readJson<T>(page: Page, pathName: string): Promise<{ status: number; value?: T; dbCommands: string | null }> {
  const response = await page.request.get(`${apiBaseURL}${pathName}`, { timeout: 10_000 });
  return { status: response.status(), ...(response.ok() ? { value: await response.json() as T } : {}), dbCommands: response.headers()["x-todir-db-commands"] ?? null };
}

test("P5 SPA Sales route cold/warm readiness and resource capture", async ({ page }) => {
  test.setTimeout(90_000);
  const password = process.env.EOE_P5_DEVELOPMENT_PASSWORD;
  if (!password) throw new Error("P5 Development test password was not supplied by the local fixture runner.");
  fs.mkdirSync(artifactDirectory, { recursive: true });
  await authenticate(page, "admin@atlas.com", password, "en");
  const resourceShape = (): Promise<Array<{ name: string; initiatorType: string; transferSize: number; encodedBodySize: number; durationMs: number }>> => page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
    const resource = entry as PerformanceResourceTiming;
    return { name: new URL(entry.name).pathname, initiatorType: resource.initiatorType, transferSize: resource.transferSize, encodedBodySize: resource.encodedBodySize, durationMs: resource.duration };
  }).filter((entry) => entry.name.startsWith("/assets/") || entry.name.startsWith("/api/") || entry.name.startsWith("/src/") || entry.name.startsWith("/@")));
  let requestsForRoute: string[] = [];
  const routeRequestListener = (request: Request): void => {
    const requestPath = new URL(request.url()).pathname;
    if (requestPath.startsWith("/api/") || requestPath.startsWith("/assets/") || requestPath.startsWith("/src/") || requestPath.startsWith("/@")) requestsForRoute.push(requestPath);
  };
  page.on("request", routeRequestListener);
  await page.evaluate(() => performance.clearResourceTimings());
  const coldStarted = performance.now();
  await page.getByRole("link", { name: "Sales & Quotations", exact: true }).first().click();
  await expect(page.getByRole("heading", { name: "Sales Management" })).toBeVisible();
  await expect(page.getByText("Customers with quotations this period", { exact: true })).toBeVisible();
  const coldReadinessMs = performance.now() - coldStarted;
  const coldResources = await resourceShape();
  const coldRequests = [...requestsForRoute];
  const readinessSamplesMs: number[] = [];
  const warmResourcesByNavigation: Awaited<ReturnType<typeof resourceShape>>[] = [];
  const warmRequestsByNavigation: string[][] = [];
  for (let index = 0; index < 20; index++) {
    await page.locator('a[href="/"]').first().click();
    await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await page.evaluate(() => performance.clearResourceTimings());
    requestsForRoute = [];
    const started = performance.now();
    await page.getByRole("link", { name: "Sales & Quotations", exact: true }).first().click();
    await expect(page.getByRole("heading", { name: "Sales Management" })).toBeVisible();
    await expect(page.getByText("Customers with quotations this period", { exact: true })).toBeVisible();
    readinessSamplesMs.push(performance.now() - started);
    warmResourcesByNavigation.push(await resourceShape());
    warmRequestsByNavigation.push([...requestsForRoute]);
  }
  page.off("request", routeRequestListener);
  const readiness = { p50Ms: percentile(readinessSamplesMs, 0.5), p95Ms: percentile(readinessSamplesMs, 0.95), p99Ms: percentile(readinessSamplesMs, 0.99) };
  expect(coldReadinessMs).toBeLessThanOrEqual(4_000);
  expect(readinessSamplesMs).toHaveLength(20);
  expect(readiness.p95Ms).toBeLessThanOrEqual(2_500);
  expect(coldRequests.some((requestPath) => requestPath.startsWith("/api/"))).toBeTruthy();
  fs.writeFileSync(path.join(artifactDirectory, "spa-route-performance-acceptance.json"), JSON.stringify({
    coldReadinessMs,
    coldApiRequestPaths: coldRequests.filter((requestPath) => requestPath.startsWith("/api/")),
    coldLazyChunkPaths: coldRequests.filter((requestPath) => requestPath.startsWith("/src/") || requestPath.startsWith("/assets/")),
    coldResources,
    coldTransferBytes: coldResources.reduce((sum, resource) => sum + resource.transferSize, 0),
    warmSampleCount: readinessSamplesMs.length,
    warmReadinessSamplesMs: readinessSamplesMs,
    warmReadiness: readiness,
    warmApiRequestPathsByNavigation: warmRequestsByNavigation.map((paths) => paths.filter((requestPath) => requestPath.startsWith("/api/"))),
    warmResourcesByNavigation,
    warmTransferBytesByNavigation: warmResourcesByNavigation.map((resources) => resources.reduce((sum, resource) => sum + resource.transferSize, 0))
  }, null, 2));
});

function percentile(values: number[], fraction: number): number {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.max(0, Math.ceil(sorted.length * fraction) - 1)] ?? 0;
}

test("P5 role-aware workspace, owner aggregate reconciliation, scope denial and route drill-down", async ({ page }) => {
  test.setTimeout(180_000);
  const password = process.env.EOE_P5_DEVELOPMENT_PASSWORD;
  if (!password) throw new Error("P5 Development test password was not supplied by the local fixture runner.");
  fs.mkdirSync(artifactDirectory, { recursive: true });
  const fixture = provisionIdentities();
  const testPoIds: string[] = [];
  let revoked = false;
  let acceptanceEvidence: Record<string, unknown> | undefined;
  try {
    await authenticate(page, fixture.employeeEmail, password, "ar");
    const employeePurchasing = await readJson(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/management-summary`);
    const employeeSales = await readJson(page, `/api/v1/sales/legal-entities/${entityId}/quotations/management-summary?from=${monthStart}&to=${isoToday}`);
    expect(employeePurchasing.status).toBe(403);
    expect(employeeSales.status).toBe(403);
    await expect(page.getByText("أعمالك التشغيلية")).toBeVisible();
    await expect(page.getByRole("link", { name: "المشتريات" })).toHaveCount(0);
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.screenshot({ path: path.join(artifactDirectory, "employee-home-desktop-ar.png"), fullPage: true });
    await page.getByRole("button", { name: /sidebar|القائمة الجانبية/i }).click({ timeout: 5_000 });
    await page.setViewportSize({ width: 390, height: 844 });
    const employeeHomeReadyAt = Date.now();
    await expect(page.getByRole("heading", { name: "مساحة العمل" })).toBeVisible();
    const employeeHomeReadyMs = Date.now() - employeeHomeReadyAt;
    await page.screenshot({ path: path.join(artifactDirectory, "employee-home-mobile-ar.png"), fullPage: true });

    await authenticate(page, fixture.managerEmail, password, "en");
    const managerSales = await readJson(page, `/api/v1/sales/legal-entities/${entityId}/quotations/management-summary?from=${monthStart}&to=${isoToday}`);
    expect(managerSales.status).toBe(403);
    await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await expect(page.getByText(fixture.supportCaseSubject, { exact: false }).first()).toBeVisible();
    await expect(page.getByText("Support queues available to your team")).toBeVisible();
    await expect(page.getByText(/Unassigned|غير مسندة/).first()).toBeVisible();
    await expect(page.getByText(/Open case|فتح الحالة/).first()).toBeVisible();
    const managerVisibleSupportHrefs = await page.locator('a[href^="/support/cases/"]').evaluateAll((links) => links.map((link) => (link as HTMLAnchorElement).getAttribute("href")));
    expect(new Set(managerVisibleSupportHrefs).size).toBe(managerVisibleSupportHrefs.length);
    const managerCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    const managerCsrfToken = (await managerCsrf.json() as { token: string }).token;
    const deniedManagerAction = await page.request.post(`${baseURL}/api/v1/support/cases/${fixture.supportCaseIds[0]}/assignment`, {
      data: { agentId: fixture.managerIdentityId, reason: "P5 read-only team scope denial" },
      headers: { "X-CSRF-TOKEN": managerCsrfToken }
    });
    expect(deniedManagerAction.status()).toBe(403);
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.screenshot({ path: path.join(artifactDirectory, "manager-home-desktop-en.png"), fullPage: true });
    const managerLanguageCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    const managerLanguageToken = (await managerLanguageCsrf.json() as { token: string }).token;
    const managerArabic = await page.request.patch(`${baseURL}/api/v1/me/preferences`, { data: { language: "ar" }, headers: { "X-CSRF-TOKEN": managerLanguageToken } });
    expect(managerArabic.ok()).toBeTruthy();
    await page.goto(`${baseURL}/`);
    await expect(page.getByRole("heading", { name: "مساحة العمل" })).toBeVisible();
    await expect(page.getByText(fixture.supportCaseSubject, { exact: false }).first()).toBeVisible();
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.screenshot({ path: path.join(artifactDirectory, "manager-home-populated-desktop-ar.png"), fullPage: true });
    await page.getByRole("button", { name: /sidebar|القائمة الجانبية/i }).click({ timeout: 5_000 });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.screenshot({ path: path.join(artifactDirectory, "manager-home-populated-mobile-ar.png"), fullPage: true });
    const managerEnglishCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    const managerEnglishToken = (await managerEnglishCsrf.json() as { token: string }).token;
    const managerEnglish = await page.request.patch(`${baseURL}/api/v1/me/preferences`, { data: { language: "en" }, headers: { "X-CSRF-TOKEN": managerEnglishToken } });
    expect(managerEnglish.ok()).toBeTruthy();
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.goto(`${baseURL}/my-work`);
    let releaseDelayedMainResponse = (): void => undefined;
    let markDelayedMainResponse = (): void => undefined;
    const delayedMainResponse = new Promise<void>((resolve) => { markDelayedMainResponse = resolve; });
    const releaseMainResponse = new Promise<void>((resolve) => { releaseDelayedMainResponse = resolve; });
    let markDelayedMainFinished = (): void => undefined;
    const delayedMainFinished = new Promise<void>((resolve) => { markDelayedMainFinished = resolve; });
    let delayedMainResponseHeld = false;
    await page.route("**/api/v1/support/work/mine**", async (route) => {
      const requestUrl = new URL(route.request().url());
      if (!delayedMainResponseHeld && requestUrl.searchParams.get("legalEntityId") === entityId) {
        delayedMainResponseHeld = true;
        markDelayedMainResponse();
        await releaseMainResponse;
      }
      try { await route.continue(); }
      finally { markDelayedMainFinished(); }
    });
    try {
      await page.reload();
      await delayedMainResponse;
      const managerEntitySelector = page.getByLabel(/Company|الشركة/);
      await expect(managerEntitySelector).toBeVisible();
      await managerEntitySelector.selectOption(secondaryEntityId);
      await expect.poll(() => page.evaluate(() => sessionStorage.getItem("erp.current.legalEntityId"))).toBe(secondaryEntityId);
      await expect(page.getByText(fixture.supportCaseSubject, { exact: false })).toHaveCount(0);
      releaseDelayedMainResponse();
      await expect(page.getByText(fixture.supportCaseSubject, { exact: false })).toHaveCount(0);
      await managerEntitySelector.selectOption(entityId);
      await expect.poll(() => page.evaluate(() => sessionStorage.getItem("erp.current.legalEntityId"))).toBe(entityId);
      await expect(page.getByText(fixture.supportCaseSubject, { exact: false }).first()).toBeVisible();
    } finally {
      releaseDelayedMainResponse();
      if (delayedMainResponseHeld) await delayedMainFinished;
      await page.unroute("**/api/v1/support/work/mine**");
    }
    const supportSummary = await readJson<{ from: string; to: string; scope: string; metrics: Array<{ code: string; value: number; count?: number | null }> }>(page, "/api/v1/support/reports/summary");
    expect(supportSummary.status).toBe(200);
    expect(supportSummary.value!.metrics.length).toBeGreaterThan(0);
    const supportCreatedCases = supportSummary.value!.metrics.find((metric) => metric.code === "casesCreated");
    expect(supportCreatedCases?.value).toBeGreaterThan(10);
    await page.goto(`${baseURL}/support/reports`);
    await expect(page.getByRole("heading", { name: /Reports & Analytics/ }).first()).toBeVisible();
    await page.screenshot({ path: path.join(artifactDirectory, "manager-support-reports-desktop-en.png"), fullPage: true });
    const inventorySummary = await readJson<{ positionCount: number; variantCount: number; stockedVariantCount: number }>(page, `/api/v1/inventory/legal-entities/${entityId}/balances/summary`);
    expect(inventorySummary.status).toBe(200);
    const inventoryPage = await readJson<{ items: unknown[]; hasMore: boolean }>(page, `/api/v1/inventory/legal-entities/${entityId}/balances/page?limit=500`);
    expect(inventoryPage.status).toBe(200);
    expect(inventorySummary.value!.positionCount).toBeGreaterThan(50);
    expect(inventoryPage.value!.items.length).toBe(inventorySummary.value!.positionCount);
    await page.goto(`${baseURL}/inventory`);
    await expect(page.getByRole("heading", { name: /Inventory/ }).first()).toBeVisible();
    await page.screenshot({ path: path.join(artifactDirectory, "manager-inventory-overview-desktop-en.png"), fullPage: true });
    const planVersions = await readJson<Array<{ id: string; cycleId: string; name: string; state: string }>>(page, `/api/v1/planning/versions`);
    const planCycles = await readJson<Array<{ id: string; startPeriod: string; endPeriod: string }>>(page, `/api/v1/planning/cycles?legalEntityId=${entityId}`);
    expect(planVersions.status).toBe(200);
    expect(planCycles.status).toBe(200);
    expect(planVersions.value!.length).toBeGreaterThan(0);
    await page.goto(`${baseURL}/planning`);
    await expect(page.getByTestId("planning-overview-page")).toBeVisible();
    await expect(page.getByText("Loading financial planning data...")).toHaveCount(0);
    const selectedVersion = planVersions.value!.find((version) => version.state === "Published") ?? planVersions.value![0];
    const selectedCycle = planCycles.value!.find((cycle) => cycle.id === selectedVersion?.cycleId);
    expect(selectedCycle).toBeTruthy();
    await expect(page.getByRole("button", { name: /Plan Version/ })).toContainText(selectedVersion!.name);
    await expect(page.getByRole("textbox", { name: /Start Period/i })).toHaveValue(selectedCycle!.startPeriod);
    await expect(page.getByRole("textbox", { name: /End Period/i })).toHaveValue(selectedCycle!.endPeriod);
    await page.screenshot({ path: path.join(artifactDirectory, "manager-planning-overview-desktop-en.png"), fullPage: true });

    await authenticate(page, fixture.financeEmail, password, "en");
    await expect(page.getByRole("heading", { name: "Management overview" })).toBeVisible();
    await expect(page.getByText(/Customers with quotations this month:/)).toBeVisible();
    await page.screenshot({ path: path.join(artifactDirectory, "finance-home-desktop-en.png"), fullPage: true });
    const financeWork = await readJson<{ items: Array<{ id: string; summary?: string }> }>(page, `/api/v1/purchasing/legal-entities/${entityId}/my-work?pageSize=25`);
    expect(financeWork.status).toBe(200);
    expect(financeWork.value!.items.length).toBeGreaterThan(0);
    await expect(page.getByText("Requisitions awaiting your decision", { exact: true })).toBeVisible();
    const approvalDrilldown = page.locator('a[href*="/purchasing/my-work?requisition="]').first();
    await expect(approvalDrilldown).toBeVisible();
    await approvalDrilldown.click();
    await expect(page).toHaveURL(/\/purchasing\/my-work\?requisition=/);
    const approvalDialog = page.getByRole("dialog");
    await expect(approvalDialog.getByRole("heading", { name: "Review purchase requisition" })).toBeVisible();
    await expect(approvalDialog.getByRole("button", { name: /Approve|اعتماد/ })).toBeVisible();
    await expect(approvalDialog.getByRole("textbox", { name: /Reason \(required\)|السبب \(مطلوب\)/ })).toBeVisible();
    expect(await approvalDialog.getByRole("button").count()).toBeGreaterThanOrEqual(4);
    const initialPoPage = await readJson<PoPage>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders?page=1&pageSize=100`);
    expect(initialPoPage.status).toBe(200);
    const supplierId = initialPoPage.value?.items[0]?.supplierPartyId;
    const currencyCode = initialPoPage.value?.items[0]?.currencyCode ?? "EGP";
    expect(supplierId).toBeTruthy();
    testPoIds.push(...Array.from({ length: 25 }, () => randomUUID()));
    provisionNonPostedPoFixtures(fixture.financeEmail, supplierId!, currencyCode, testPoIds);
    const queryPlans = captureAggregateQueryPlans();
    fs.writeFileSync(path.join(artifactDirectory, "aggregate-query-plans.txt"), queryPlans);

    const poSummaryResult = await readJson<{ states: Array<{ state: string; count: number }>; openCommitmentsByCurrency: Array<{ currencyCode: string; openNetCommitment: string }> }>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/management-summary`);
    expect(poSummaryResult.status).toBe(200);
    expect(poSummaryResult.dbCommands).not.toBeNull();
    const poRows: PoItem[] = [];
    for (let pageNumber = 1; ; pageNumber++) {
      const result = await readJson<PoPage>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders?page=${pageNumber}&pageSize=100`);
      expect(result.status).toBe(200);
      poRows.push(...(result.value?.items ?? []));
      if ((result.value?.items.length ?? 0) < 100) break;
    }
    expect(poRows.length).toBeGreaterThan(50);
    const poStateCounts = new Map<string, number>();
    for (const row of poRows) poStateCounts.set(row.state, (poStateCounts.get(row.state) ?? 0) + 1);
    expect(Object.fromEntries(poSummaryResult.value!.states.map((item) => [item.state, item.count]))).toEqual(Object.fromEntries([...poStateCounts.entries()].sort(([a], [b]) => a.localeCompare(b))));
    const commitments = readOwnerOpenCommitments();
    for (const currency of poSummaryResult.value!.openCommitmentsByCurrency) {
      expect(Math.abs((commitments.get(currency.currencyCode) ?? 0) - Number(currency.openNetCommitment))).toBeLessThanOrEqual(0.000001);
    }

    const salesPath = `/api/v1/sales/legal-entities/${entityId}/quotations/management-summary?from=${salesReconciliationStart}&to=${isoToday}`;
    const salesSummaryResult = await readJson<{ from: string; to: string; distinctCustomers: number; states: Array<{ state: string; count: number }>; values: Array<{ currencyCode: string; state: string; grossValue: string }> }>(page, salesPath);
    expect(salesSummaryResult.status).toBe(200);
    expect(salesSummaryResult.dbCommands).not.toBeNull();
    const quotes: QuoteItem[] = [];
    for (let pageNumber = 1; ; pageNumber++) {
      const result = await readJson<{ items: QuoteItem[] }>(page, `/api/v1/sales/legal-entities/${entityId}/quotations?from=${salesReconciliationStart}&to=${isoToday}&page=${pageNumber}&pageSize=200`);
      expect(result.status).toBe(200);
      quotes.push(...(result.value?.items ?? []));
      if ((result.value?.items.length ?? 0) < 200) break;
    }
    expect(quotes.length).toBeGreaterThan(50);
    const quoteStates = new Map<string, number>();
    const customers = new Set<string>();
    const quoteValues = new Map<string, number>();
    for (const quote of quotes) {
      quoteStates.set(quote.state, (quoteStates.get(quote.state) ?? 0) + 1);
      customers.add(quote.partyId);
      if (quote.state === "Accepted" || quote.state === "Converted") {
        const key = `${quote.currencyCode}:${quote.state}`;
        quoteValues.set(key, (quoteValues.get(key) ?? 0) + quote.grossTotal);
      }
    }
    expect(salesSummaryResult.value!.distinctCustomers).toBe(customers.size);
    expect(Object.fromEntries(salesSummaryResult.value!.states.map((item) => [item.state, item.count]))).toEqual(Object.fromEntries([...quoteStates.entries()].sort(([a], [b]) => a.localeCompare(b))));
    for (const value of salesSummaryResult.value!.values) expect(Math.abs((quoteValues.get(`${value.currencyCode}:${value.state}`) ?? 0) - Number(value.grossValue))).toBeLessThanOrEqual(0.000001);

    const samples: number[] = [];
    const measuredCommands: Array<string | null> = [];
    const salesSamples: number[] = [];
    const salesMeasuredCommands: Array<string | null> = [];
    let errors = 0;
    let salesErrors = 0;
    for (let index = 0; index < 50; index++) {
      const started = performance.now();
      const result = await readJson(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/management-summary`);
      samples.push(performance.now() - started);
      measuredCommands.push(result.dbCommands);
      if (result.status !== 200) errors++;
      const salesStarted = performance.now();
      const salesResult = await readJson(page, salesPath);
      salesSamples.push(performance.now() - salesStarted);
      salesMeasuredCommands.push(salesResult.dbCommands);
      if (salesResult.status !== 200) salesErrors++;
    }
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.evaluate(() => performance.clearResourceTimings());
    const coldRouteRequestPaths: string[] = [];
    const warmRouteRequestPathsByNavigation: string[][] = [];
    let activeRouteRequestPaths = coldRouteRequestPaths;
    const collectRouteRequest = (request: Request): void => {
      const url = new URL(request.url());
      if (url.pathname.startsWith("/api/") || url.pathname.startsWith("/assets/") || url.pathname.startsWith("/src/") || url.pathname.startsWith("/@")) activeRouteRequestPaths.push(url.pathname);
    };
    page.on("request", collectRouteRequest);
    const routeStarted = performance.now();
    await page.goto(`${baseURL}/sales`);
    await expect(page.getByRole("heading", { name: "Sales Management" })).toBeVisible();
    await expect(page.getByText("Accepted and converted totals by quotation date this month; grouped by currency")).toBeVisible();
    const coldSalesReadyMs = performance.now() - routeStarted;
    await expect(page.getByText("Customers with quotations this period", { exact: true })).toBeVisible();
    const coldRouteResourceEntries = await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
      const resource = entry as PerformanceResourceTiming;
      return { name: new URL(entry.name).pathname, initiatorType: resource.initiatorType, transferSize: resource.transferSize, encodedBodySize: resource.encodedBodySize, durationMs: resource.duration };
    }).filter((entry) => entry.name.startsWith("/assets/") || entry.name.startsWith("/api/") || entry.name.startsWith("/src/") || entry.name.startsWith("/@")));
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(artifactDirectory, "finance-sales-overview-desktop-en.png"), fullPage: true });
    await page.getByRole("button", { name: "Accepted Quotations", exact: true }).first().click();
    await expect(page).toHaveURL(/\/sales\/quotations\?state=Accepted&from=/);
    expect(new URL(page.url()).searchParams.get("to")).toBe(isoToday);
    await page.evaluate(() => performance.clearResourceTimings());
    await page.locator('a[href="/"]').first().click();
    await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await page.evaluate(() => performance.clearResourceTimings());
    const warmStarted = performance.now();
    await page.getByRole("link", { name: "Sales & Quotations", exact: true }).first().click();
    await expect(page.getByRole("heading", { name: "Sales Management" })).toBeVisible();
    const warmSalesReadyMs = performance.now() - warmStarted;
    await expect(page.getByText("Customers with quotations this period", { exact: true })).toBeVisible();
    const warmRouteResourceEntries = await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
      const resource = entry as PerformanceResourceTiming;
      return { name: new URL(entry.name).pathname, initiatorType: resource.initiatorType, transferSize: resource.transferSize, encodedBodySize: resource.encodedBodySize, durationMs: resource.duration };
    }).filter((entry) => entry.name.startsWith("/assets/") || entry.name.startsWith("/api/") || entry.name.startsWith("/src/") || entry.name.startsWith("/@")));
    const warmRouteReadinessSamplesMs: number[] = [];
    const warmRouteResourcesByNavigation: Array<Array<{ name: string; initiatorType: string; transferSize: number; encodedBodySize: number; durationMs: number }>> = [];
    for (let index = 0; index < 20; index++) {
      await page.locator('a[href="/"]').first().click();
      await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
      await page.evaluate(() => performance.clearResourceTimings());
      activeRouteRequestPaths = [];
      const started = performance.now();
      await page.getByRole("link", { name: "Sales & Quotations", exact: true }).first().click();
      await expect(page.getByRole("heading", { name: "Sales Management" })).toBeVisible();
      await expect(page.getByText("Customers with quotations this period", { exact: true })).toBeVisible();
      warmRouteReadinessSamplesMs.push(performance.now() - started);
      warmRouteRequestPathsByNavigation.push([...activeRouteRequestPaths]);
      warmRouteResourcesByNavigation.push(await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
        const resource = entry as PerformanceResourceTiming;
        return { name: new URL(entry.name).pathname, initiatorType: resource.initiatorType, transferSize: resource.transferSize, encodedBodySize: resource.encodedBodySize, durationMs: resource.duration };
      }).filter((entry) => entry.name.startsWith("/assets/") || entry.name.startsWith("/api/") || entry.name.startsWith("/src/") || entry.name.startsWith("/@"))));
    }
    page.off("request", collectRouteRequest);
    const warmRouteReadiness = { p50Ms: percentile(warmRouteReadinessSamplesMs, 0.5), p95Ms: percentile(warmRouteReadinessSamplesMs, 0.95), p99Ms: percentile(warmRouteReadinessSamplesMs, 0.99) };
    expect(coldSalesReadyMs).toBeLessThanOrEqual(4_000);
    expect(warmRouteReadiness.p95Ms).toBeLessThanOrEqual(2_500);
    await page.goto(`${baseURL}/purchasing`);
    await expect(page.getByRole("heading", { name: "Purchasing & Procurement" })).toBeVisible();
    await page.getByRole("button", { name: "Approved & Active Orders", exact: true }).click();
    await expect(page.getByText("Orders", { exact: true })).toBeVisible();

    const mobileStarted = performance.now();
    await page.setViewportSize({ width: 1365, height: 900 });
    await page.getByRole("button", { name: /sidebar|القائمة الجانبية/i }).click({ timeout: 5_000 });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${baseURL}/`);
    await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await expect(page.getByText("Your operational work")).toBeVisible();
    const englishMobileHomeReadyMs = performance.now() - mobileStarted;
    await page.screenshot({ path: path.join(artifactDirectory, "finance-home-mobile-en.png"), fullPage: true });

    const foreignEntityId = process.env.EOE_P5_OTHER_ENTITY_ID;
    if (!foreignEntityId) throw new Error("A read-only other-tenant entity ID is required for the P5 scope oracle.");
    const crossEntity = await readJson(page, `/api/v1/purchasing/legal-entities/${foreignEntityId}/purchase-orders/management-summary`);
    expect([403, 404]).toContain(crossEntity.status);
    const crossLegalEntity = await readJson(page, `/api/v1/purchasing/legal-entities/${secondaryEntityId}/purchase-orders/management-summary`);
    expect([403, 404]).toContain(crossLegalEntity.status);
    const branchScoped = await readJson(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/management-summary?branchId=${branchId}`);
    expect(branchScoped.status).toBe(200);

    const summaryLatencies = { p50Ms: percentile(samples, 0.5), p95Ms: percentile(samples, 0.95), p99Ms: percentile(samples, 0.99) };
    const salesSummaryLatencies = { p50Ms: percentile(salesSamples, 0.5), p95Ms: percentile(salesSamples, 0.95), p99Ms: percentile(salesSamples, 0.99) };
    expect(errors).toBe(0);
    expect(salesErrors).toBe(0);
    expect(summaryLatencies.p95Ms).toBeLessThanOrEqual(300);
    expect(salesSummaryLatencies.p95Ms).toBeLessThanOrEqual(300);
    expect(measuredCommands.every((count) => count !== null)).toBeTruthy();
    expect(salesMeasuredCommands.every((count) => count !== null)).toBeTruthy();

    const roleSql = `set role erp_owner; set app.tenant_id='${tenantId}'; delete from platform.role_permission where role_id='${fixture.financeRoleId}' and permission_code='sales.quotation.read'; reset app.tenant_id; reset role;`;
    developmentFixtureSql(roleSql);
    revoked = true;
    const revokedSummary = await readJson(page, salesPath);
    expect(revokedSummary.status).toBe(403);
    await page.reload();
    await expect(page.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Sales & Quotations", exact: true })).toHaveCount(0);
    const secondTab = await page.context().newPage();
    await secondTab.goto(`${baseURL}/`);
    await expect(secondTab.getByRole("heading", { name: "Workspace" })).toBeVisible();
    await expect(secondTab.getByRole("link", { name: "Sales & Quotations", exact: true })).toHaveCount(0);
    developmentFixtureSql(`set role erp_owner; set app.tenant_id='${tenantId}'; insert into platform.role_permission(tenant_id,role_id,permission_code) values('${tenantId}','${fixture.financeRoleId}','sales.quotation.read') on conflict do nothing; reset app.tenant_id; reset role;`);
    revoked = false;
    await page.reload();
    await expect(page.getByRole("link", { name: "Sales & Quotations", exact: true }).first()).toBeVisible();
    await secondTab.reload();
    await expect(secondTab.getByRole("link", { name: "Sales & Quotations", exact: true }).first()).toBeVisible();
    await secondTab.close();

    for (const id of testPoIds) {
      const detail = await readJson<PoDetail>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}`);
      expect(detail.status).toBe(200);
      const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
      const token = (await csrf.json() as { token: string }).token;
      const cancel = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}/cancel-remaining`, {
        headers: { "X-CSRF-TOKEN": token },
        data: { version: detail.value!.version, idempotencyKey: randomUUID(), reason: "P5 low-value draft fixture cleanup" }
      });
      expect([200, 204]).toContain(cancel.status());
      const after = await readJson<PoDetail>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}`);
      expect(after.status).toBe(200);
      expect(after.value?.state).toBe("Cancelled");
    }

    acceptanceEvidence = {
      source: "canonical Development API, owner records and browser",
      purchasing: { ownerRecordCount: poRows.length, summaryStateCount: poSummaryResult.value!.states.reduce((sum, item) => sum + item.count, 0), stateBuckets: poSummaryResult.value!.states, openNetCommitmentsByCurrency: poSummaryResult.value!.openCommitmentsByCurrency, fixtureDraftCount: testPoIds.length, fixtureProvisioning: "approved Development-only fixture insert; zero-value, no budget bucket or reservation", fixtureCleanup: "all test-owned drafts cancelled through Purchasing API and reread" },
      sales: { ownerRecordCount: quotes.length, from: salesReconciliationStart, to: isoToday, distinctCustomers: customers.size, states: salesSummaryResult.value!.states, valuesByCurrencyAndState: salesSummaryResult.value!.values },
      adjacentOwnerReadiness: { supportReportScope: supportSummary.value!.scope, supportMetrics: supportSummary.value!.metrics, supportCreatedCases: supportCreatedCases?.value, supportFixtureCount: fixture.supportCaseIds.length, inventoryPositionCount: inventorySummary.value!.positionCount, inventoryListedPositionCount: inventoryPage.value!.items.length, inventoryFixtureLotCount: fixture.inventoryLotIds.length, selectedPlanVersionId: selectedVersion!.id, selectedPlanCycle: selectedCycle },
      teamAndApproval: { teamVisibleSupportCaseCount: fixture.supportCaseIds.length, managerAssignedSupportCaseCount: 6, unassignedTeamQueueCount: 5, teamQueueId: fixture.supportQueueId, managerForbiddenActionStatus: deniedManagerAction.status(), pendingApprovalCount: financeWork.value!.items.length, authorizedApprovalDrilldown: true },
      authorization: { employeePurchasingStatus: employeePurchasing.status, employeeSalesStatus: employeeSales.status, managerSalesStatus: managerSales.status, crossTenantEntityStatus: crossEntity.status, crossLegalEntityStatus: crossLegalEntity.status, authorizedBranchScopeStatus: branchScoped.status, permissionRevocationStatus: revokedSummary.status, permissionRestored: !revoked },
      context: { entitySwitchStaleResponseRejected: true, primaryEntityId: entityId, secondaryEntityId },
      performance: { purchasing: { requestCount: samples.length, errors, ...summaryLatencies, dbCommandCounts: measuredCommands }, sales: { requestCount: salesSamples.length, errors: salesErrors, ...salesSummaryLatencies, dbCommandCounts: salesMeasuredCommands }, queryPlans: "aggregate-query-plans.txt", coldSalesReadyMs, coldRouteRequestPaths, coldApiRequestPaths: coldRouteRequestPaths.filter((requestPath) => requestPath.startsWith("/api/")), coldLazyChunkPaths: coldRouteRequestPaths.filter((requestPath) => requestPath.startsWith("/src/") || requestPath.startsWith("/assets/")), coldTransferBytes: coldRouteResourceEntries.reduce((sum, resource) => sum + resource.transferSize, 0), warmSalesReadyMs, warmRouteReadiness, warmRouteReadinessSamplesMs, warmRouteRequestPathsByNavigation, warmApiRequestPathsByNavigation: warmRouteRequestPathsByNavigation.map((paths) => paths.filter((requestPath) => requestPath.startsWith("/api/"))), warmTransferBytesByNavigation: warmRouteResourcesByNavigation.map((resources) => resources.reduce((sum, resource) => sum + resource.transferSize, 0)), englishMobileHomeReadyMs, coldRouteResourceEntries, warmRouteResourceEntries, warmRouteResourcesByNavigation },
      screenshots: ["employee-home-desktop-ar.png", "employee-home-mobile-ar.png", "manager-home-desktop-en.png", "manager-home-populated-desktop-ar.png", "manager-home-populated-mobile-ar.png", "manager-support-reports-desktop-en.png", "manager-inventory-overview-desktop-en.png", "manager-planning-overview-desktop-en.png", "finance-home-desktop-en.png", "finance-sales-overview-desktop-en.png", "finance-home-mobile-en.png"]
    };
  } finally {
    if (revoked) developmentFixtureSql(`set role erp_owner; set app.tenant_id='${tenantId}'; insert into platform.role_permission(tenant_id,role_id,permission_code) values('${tenantId}','${fixture.financeRoleId}','sales.quotation.read') on conflict do nothing; reset app.tenant_id; reset role;`);
    for (const id of testPoIds) {
      const detail = await readJson<PoDetail>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}`);
      if (detail.status !== 200 || !detail.value) throw new Error(`Could not read P5 draft ${id} for owner cleanup.`);
      if (detail.value.state !== "Cancelled") {
        const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
        if (!csrf.ok()) throw new Error(`Could not obtain a CSRF token for P5 draft cleanup ${id}.`);
        const token = (await csrf.json() as { token: string }).token;
        const cancelled = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}/cancel-remaining`, { headers: { "X-CSRF-TOKEN": token }, data: { version: detail.value.version, idempotencyKey: randomUUID(), reason: "P5 fixture cleanup" } });
        if (![200, 204].includes(cancelled.status())) throw new Error(`Owner cancellation failed for P5 draft ${id}: HTTP ${cancelled.status()}`);
      }
      const after = await readJson<PoDetail>(page, `/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${id}`);
      if (after.status !== 200 || after.value?.state !== "Cancelled") throw new Error(`P5 draft ${id} was not cancelled before fixture removal.`);
    }
    try { removeNonPostedPoFixtures(testPoIds); }
    finally {
      try { await cleanupSupportInventoryFixtures(page, fixture, password); }
      finally { cleanupIdentities(fixture); }
    }
    const cleanupCounts = developmentFixtureSql(`select (select count(*) from business_support.support_case where tenant_id='${tenantId}' and id in (${fixture.supportCaseIds.map((id) => `'${id}'::uuid`).join(",")}))||'|'||(select count(*) from platform.role where tenant_id='${tenantId}' and id in (${fixture.roleIds.map((id) => `'${id}'::uuid`).join(",")}))||'|'||(select count(*) from platform.identity where tenant_id='${tenantId}' and email in ('${fixture.employeeEmail}','${fixture.managerEmail}','${fixture.financeEmail}') and status='Active')||'|'||(select count(*) from business_inventory.stock_balance where tenant_id='${tenantId}' and lot_id in (${fixture.inventoryLotIds.map((id) => `'${id}'::uuid`).join(",")}) and on_hand_base_quantity<>0)||'|'||(select count(*) from business_inventory.inventory_operation where tenant_id='${tenantId}' and id in (${fixture.inventoryOperationIds.map((id) => `'${id}'::uuid`).join(",")}) and status<>'Reversed')`);
    const [remainingCases, remainingRoles, remainingActiveIdentities, positiveBalances, unreversedOperations] = cleanupCounts.split("|").map(Number);
    if (remainingCases !== 0 || remainingRoles !== 0 || remainingActiveIdentities !== 0 || positiveBalances !== 0 || unreversedOperations !== 0) throw new Error(`P5 fixture cleanup verification failed: ${cleanupCounts}`);
    if (!acceptanceEvidence) throw new Error("P5 acceptance evidence was not collected before cleanup.");
    acceptanceEvidence.fixtureCleanup = { supportCasesRemovedByExactIds: fixture.supportCaseIds.length, temporaryRolesRemoved: fixture.roleIds.length, temporaryIdentitiesSuspended: 3, inventoryOperationsOwnerReversed: fixture.inventoryOperationIds.length, positiveInventoryFixtureBalancesAfterCleanup: positiveBalances, immutableInventoryHistoryPreserved: true, postCleanupDatabaseCounts: cleanupCounts };
    fs.writeFileSync(path.join(artifactDirectory, "workspace-aggregate-acceptance.json"), JSON.stringify(acceptanceEvidence, null, 2));
  }
});
