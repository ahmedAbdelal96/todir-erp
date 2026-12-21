import { expect, test, type Page } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const baseURL = process.env.PLAYWRIGHT_BASE_URL ?? "http://127.0.0.1:5173";
const tenantId = "c9fea3c8-249d-f150-a53a-84f5a891c82b";
const entityId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const artifacts = path.resolve(process.cwd(), "../artifacts/test-results/eoe-p7/p7-03-small-company");
const password = process.env.EOE_P7_DEVELOPMENT_PASSWORD ?? process.env.EOE_P5_DEVELOPMENT_PASSWORD;
function fixtureSql(sql: string): string {
  if (process.env.EOE_P7_ALLOW_DEVELOPMENT_FIXTURES !== "true" || process.env.EOE_P7_DATABASE !== "todir") throw new Error("Explicit canonical Development fixture flags required.");
  return execFileSync("docker", ["exec", "-i", "compose-postgres-1", "psql", "-U", "postgres", "-d", "todir", "-v", "ON_ERROR_STOP=1", "-Atq"], { encoding: "utf8", input: sql, windowsHide: true, timeout: 15_000 }).trim();
}
async function csrf(page: Page): Promise<string> {
  const response = await page.request.get(`${baseURL}/api/v1/auth/csrf`); expect(response.ok()).toBeTruthy();
  return ((await response.json()) as { token: string }).token;
}

test("P7-03 small-company user combines Support, Inventory and Purchasing duties", async ({ page, browser }) => {
  test.setTimeout(120_000);
  if (!password) throw new Error("EOE_P7_DEVELOPMENT_PASSWORD or EOE_P5_DEVELOPMENT_PASSWORD is required.");
  fs.mkdirSync(artifacts, { recursive: true });
  const suffix = randomUUID().replaceAll("-", "").slice(0, 12), identityId = randomUUID(), membershipId = randomUUID();
  const requesterId = randomUUID(), requesterMembershipId = randomUUID();
  const supportRoleId = randomUUID(), inventoryRoleId = randomUUID(), purchasingRoleId = randomUUID(), requesterRoleId = randomUUID(), commandId = randomUUID();
  const email = `eoe-p7-small-${suffix}@atlas.com`, subject = `P7 small-company responsibility ${suffix}`;
  const requesterEmail = `eoe-p7-small-requester-${suffix}@atlas.com`;
  let setupAttempted = false, caseId = "", notificationId = "", requisitionId = "", purchaseOrderId = "", purchasingNotificationId = "";
  let responsibilityWriteAttempted = false;
  let originalResponsibility: { version?: number; assignmentMode?: string; effectiveFrom?: string | null; effectiveTo?: string | null; members?: Array<{ membershipId: string }> } | null = null;
  let budgetBucketId = "", budgetBefore = 0, budgetAfterConversion = 0, budgetRestored = false;
  let persisted: unknown, inventoryCount = 0;
  let securityChecks: Record<string, number> = {};
  const shots: string[] = [];
  const requesterContext = await browser.newContext({ baseURL });
  const requesterPage = await requesterContext.newPage();
  try {
    // Cleanup uses only these freshly generated IDs, even if the fixture
    // transaction commits but the local client fails before receiving its reply.
    setupAttempted = true;
    fixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}';
      do $$ begin if current_database()<>'todir' then raise exception 'Not canonical Development'; end if; end $$;
      insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version)
       select '${identityId}',tenant_id,'${email}',upper('${email}'),'eoe-p7-small-${suffix}','P7 Small Company Acceptance',true,password_hash,false,'Active',now(),gen_random_uuid(),1 from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com';
      insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version) values('${membershipId}','${tenantId}','${identityId}','P7 Small Company Acceptance','Active','${entityId}','ar-EG','Africa/Cairo',now(),1);
      insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version)
       select '${requesterId}',tenant_id,'${requesterEmail}',upper('${requesterEmail}'),'eoe-p7-small-requester-${suffix}','P7 Small Company Requester',true,password_hash,false,'Active',now(),gen_random_uuid(),1 from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com';
      insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version) values('${requesterMembershipId}','${tenantId}','${requesterId}','P7 Small Company Requester','Active','${entityId}','en','UTC',now(),1);
      insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values('${supportRoleId}','${tenantId}','eoe-p7-support-${suffix}','P7 Support Duty',false,true,1),('${inventoryRoleId}','${tenantId}','eoe-p7-inventory-${suffix}','P7 Inventory Duty',false,true,1),('${purchasingRoleId}','${tenantId}','eoe-p7-purchasing-${suffix}','P7 Purchasing Duty',false,true,1),('${requesterRoleId}','${tenantId}','eoe-p7-requester-${suffix}','P7 Requester Duty',false,true,1);
      insert into platform.role_permission(tenant_id,role_id,permission_code) values('${tenantId}','${supportRoleId}','platform.organization.read'),('${tenantId}','${supportRoleId}','support.case.read'),('${tenantId}','${supportRoleId}','support.case.create'),('${tenantId}','${supportRoleId}','support.case.assign'),('${tenantId}','${inventoryRoleId}','platform.organization.read'),('${tenantId}','${inventoryRoleId}','inventory.stock.read'),('${tenantId}','${purchasingRoleId}','platform.organization.read'),('${tenantId}','${purchasingRoleId}','purchasing.request.read'),('${tenantId}','${purchasingRoleId}','purchasing.request.approve'),('${tenantId}','${purchasingRoleId}','purchasing.po.read'),('${tenantId}','${purchasingRoleId}','purchasing.po.create'),('${tenantId}','${purchasingRoleId}','purchasing.po.cancel'),('${tenantId}','${purchasingRoleId}','purchasing.price.read'),('${tenantId}','${purchasingRoleId}','purchasing.settings.manage'),('${tenantId}','${purchasingRoleId}','planning.budget_control.read'),('${tenantId}','${requesterRoleId}','platform.organization.read'),('${tenantId}','${requesterRoleId}','purchasing.request.read'),('${tenantId}','${requesterRoleId}','purchasing.request.create');
      insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values('${tenantId}','${membershipId}','${supportRoleId}','Tenant','${tenantId}'),('${tenantId}','${membershipId}','${inventoryRoleId}','LegalEntity','${entityId}'),('${tenantId}','${membershipId}','${purchasingRoleId}','LegalEntity','${entityId}'),('${tenantId}','${requesterMembershipId}','${requesterRoleId}','LegalEntity','${entityId}'); reset app.tenant_id; reset role; commit;`);
    await page.context().clearCookies();
    const login = await page.request.post(`${baseURL}/api/v1/auth/login`, { data: { email, password }, headers: { "X-CSRF-TOKEN": await csrf(page) } }); expect(login.status()).toBe(200);
    expect((await login.json() as { authenticated?: boolean }).authenticated).toBe(true);
    const session = await page.request.get(`${baseURL}/api/v1/session`); expect(session.status()).toBe(200);
    expect((await session.json() as { tenantId: string }).tenantId).toBe(tenantId);
    const requesterLogin = await requesterPage.request.post(`${baseURL}/api/v1/auth/login`, { data: { email: requesterEmail, password }, headers: { "X-CSRF-TOKEN": await csrf(requesterPage) } }); expect(requesterLogin.status()).toBe(200);
    expect((await requesterLogin.json() as { authenticated?: boolean }).authenticated).toBe(true);
    const setLanguage = async (language: "ar" | "en"): Promise<void> => {
      const response = await page.request.patch(`${baseURL}/api/v1/me/preferences`, { data: { language }, headers: { "X-CSRF-TOKEN": await csrf(page) } });
      expect(response.status()).toBe(204);
    };
    await setLanguage("ar");
    const inventory = await page.request.get(`${baseURL}/api/v1/inventory/legal-entities/${entityId}/balances/page?limit=5`); expect(inventory.status()).toBe(200);
    const inventoryPage = await inventory.json() as { items?: Array<{ productVariantId: string; warehouseId: string; locationId: string }> };
    inventoryCount = inventoryPage.items?.length ?? 0; expect(inventoryCount).toBeGreaterThan(0);
    const secondaryEntityRead = await page.request.get(`${baseURL}/api/v1/inventory/legal-entities/d8eb39bb-b048-7c5d-bacd-e3a923eee21c/balances/summary`);
    expect(secondaryEntityRead.status()).toBe(403);
    const crossTenantRead = await page.request.get(`${baseURL}/api/v1/inventory/legal-entities/bbdcc188-1acc-805e-8721-f43308540a4d/balances/summary`);
    expect([403, 404]).toContain(crossTenantRead.status());
    const position = inventoryPage.items![0]!;
    const adjustment = await page.request.post(`${baseURL}/api/v1/inventory/legal-entities/${entityId}/adjustment-requests`, { data: {
      productVariantId: position.productVariantId, warehouseId: position.warehouseId, locationId: position.locationId,
      enteredUomId: randomUUID(), quantity: 1, direction: "Increase", reason: "CountDifference",
      operationalDate: new Date().toISOString().slice(0, 10), postingDate: new Date().toISOString().slice(0, 10),
      idempotencyKey: `eoe-p7-denied-adjustment-${commandId}`, status: "Available"
    }, headers: { "X-CSRF-TOKEN": await csrf(page) } });
    expect(adjustment.status()).toBe(403);
    securityChecks = { secondaryEntityRead: secondaryEntityRead.status(), crossTenantRead: crossTenantRead.status(), unauthorizedInventoryAction: adjustment.status() };

    const orderList = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders?page=1&pageSize=100`);
    expect(orderList.ok()).toBeTruthy();
    const orderItems = await orderList.json() as { items: Array<{ id: string }> };
    let sourceOrder: { supplierPartyId: string; currencyCode: string; lines: Array<{ productVariantId: string | null; unitOfMeasureId: string | null; unitCode: string | null; description: string; unitPrice: number }> } | undefined;
    for (const order of orderItems.items) {
      const detail = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${order.id}`);
      if (!detail.ok()) continue;
      const candidate = await detail.json() as typeof sourceOrder;
      if (candidate?.lines.some(line => line.productVariantId && line.unitOfMeasureId)) { sourceOrder = candidate; break; }
    }
    expect(sourceOrder).toBeTruthy();
    const requestLine = sourceOrder!.lines.find(line => line.productVariantId && line.unitOfMeasureId)!;
    const periodStart = new Date(); periodStart.setUTCDate(1);
    const requestedDate = periodStart.toISOString().slice(0, 10);
    const bucketResponse = await page.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${entityId}`);
    expect(bucketResponse.ok()).toBeTruthy();
    const buckets = await bucketResponse.json() as Array<{ id: string; metricCode: string; periodStart: string; dimensionKeyJson: string; currencyCode: string; available: number }>;
    const bucket = buckets.find(item => item.metricCode === "OPEX" && item.periodStart.slice(0, 10) === requestedDate && JSON.parse(item.dimensionKeyJson).projectId && item.currencyCode === sourceOrder!.currencyCode);
    expect(bucket).toBeTruthy(); budgetBucketId = bucket!.id; budgetBefore = bucket!.available;
    const projectId = (JSON.parse(bucket!.dimensionKeyJson) as { projectId: string }).projectId;
    const responsibilityRead = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/approval-responsibility`);
    expect(responsibilityRead.ok()).toBeTruthy(); originalResponsibility = await responsibilityRead.json() as NonNullable<typeof originalResponsibility>;
    responsibilityWriteAttempted = true;
    const responsibilityWrite = await page.request.put(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/approval-responsibility`, { headers: { "X-CSRF-TOKEN": await csrf(page), "X-Legal-Entity-Id": entityId }, data: {
      assignmentMode: "Pool", membershipIds: [...new Set([...(originalResponsibility.members ?? []).map(member => member.membershipId), membershipId])],
      effectiveFrom: new Date(Date.now() - 60_000).toISOString(), effectiveTo: null, expectedVersion: originalResponsibility.version ?? null,
      reason: "P7 small-company temporary authorized responsibility"
    } });
    expect(responsibilityWrite.ok()).toBeTruthy();
    const requisitionCreate = await requesterPage.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions`, { headers: {
      "X-CSRF-TOKEN": await csrf(requesterPage), "X-Legal-Entity-Id": entityId, "Idempotency-Key": `eoe-p7-small-request:${commandId}`
    }, data: { legalEntityId: entityId, supplierPartyId: sourceOrder!.supplierPartyId, currencyCode: sourceOrder!.currencyCode, requestedDate,
      approvalRequired: true, projectId, budgetBucketId, lines: [{ productVariantId: requestLine.productVariantId, unitOfMeasureId: requestLine.unitOfMeasureId, unitCode: requestLine.unitCode, description: requestLine.description, quantity: 1, unitPrice: requestLine.unitPrice }] } });
    expect(requisitionCreate.status(), await requisitionCreate.text()).toBe(201);
    requisitionId = await requisitionCreate.json() as string;
    const requisitionBeforeSubmitResponse = await requesterPage.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions/${requisitionId}`);
    expect(requisitionBeforeSubmitResponse.ok()).toBeTruthy();
    const requisitionBeforeSubmit = await requisitionBeforeSubmitResponse.json() as { version: number; projectId: string; budgetBucketId: string };
    expect(requisitionBeforeSubmit.projectId).toBe(projectId); expect(requisitionBeforeSubmit.budgetBucketId).toBe(budgetBucketId);
    const submit = await requesterPage.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions/${requisitionId}/submit`, { headers: { "X-CSRF-TOKEN": await csrf(requesterPage) }, data: { version: requisitionBeforeSubmit.version, idempotencyKey: randomUUID() } });
    expect(submit.ok()).toBeTruthy();
    await expect.poll(async () => {
      const inbox = await page.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${entityId}&pageSize=50&unreadOnly=true`);
      if (!inbox.ok()) return undefined;
      const item = ((await inbox.json()) as { items: Array<Record<string, unknown>> }).items.find(value => value.ownerEntityId === requisitionId);
      if (!item) return undefined;
      const recipient = fixtureSql(`select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and notification_id='${String(item.id)}' and membership_id='${membershipId}'`);
      if (recipient !== "1") return undefined;
      purchasingNotificationId = String(item.id); return purchasingNotificationId;
    }, { timeout: 90_000 }).toBeTruthy();
    const approvalWork = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/my-work/${requisitionId}`);
    expect(approvalWork.status()).toBe(200);
    await page.goto(`${baseURL}/purchasing/my-work?requisition=${encodeURIComponent(requisitionId)}`);
    const approvalDialog = page.getByRole("dialog");
    await expect(approvalDialog).toBeVisible();
    await expect(approvalDialog).toContainText("مراجعة طلب شراء داخلي");
    await approvalDialog.getByRole("textbox", { name: "السبب (مطلوب)" }).fill("اعتماد طلب التشغيل ضمن اختبار الشركة الصغيرة");
    await approvalDialog.getByRole("button", { name: "اعتماد" }).click();
    await expect(approvalDialog).toHaveCount(0);
    const pendingResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions/${requisitionId}`);
    const pending = await pendingResponse.json() as { version: number; lines: Array<{ id: string; requestedQuantity: number }> };
    expect((pending as unknown as { state?: string }).state).toMatch(/approved/i);
    const approvedResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions/${requisitionId}`);
    const approved = await approvedResponse.json() as { version: number; lines: Array<{ id: string; requestedQuantity: number }> };
    const convert = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-requisitions/${requisitionId}/convert`, { headers: { "X-CSRF-TOKEN": await csrf(page) }, data: {
      version: approved.version, idempotencyKey: randomUUID(), orderDate: requestedDate, branchId: null,
      lines: approved.lines.map(line => ({ requisitionLineId: line.id, quantity: line.requestedQuantity }))
    } });
    expect(convert.status(), await convert.text()).toBe(201); purchaseOrderId = await convert.json() as string;
    const convertedOrderResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${purchaseOrderId}`);
    expect(convertedOrderResponse.ok()).toBeTruthy();
    expect((await convertedOrderResponse.json() as { state: string }).state).toMatch(/draft/i);
    const postConversionBuckets = await page.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${entityId}`);
    const postConversionBucketList = await postConversionBuckets.json() as Array<{ id: string; available: number }>;
    budgetAfterConversion = postConversionBucketList.find(item => item.id === budgetBucketId)?.available ?? budgetBefore;
    expect(budgetAfterConversion).toBeLessThan(budgetBefore);

    const supportPayload = { legalEntityId: entityId, customerPartyId: null, requesterContactId: null, subject, description: "P7 temporary Development acceptance case.", channel: "Manual", priority: "Normal", severity: "Normal" };
    const create = await page.request.post(`${baseURL}/api/v1/support/cases`, { data: supportPayload, headers: { "X-CSRF-TOKEN": await csrf(page), "Idempotency-Key": `eoe-p7:${commandId}` } });
    expect(create.status()).toBe(201); caseId = (await create.json()).case.id;
    const replay = await page.request.post(`${baseURL}/api/v1/support/cases`, { data: supportPayload, headers: { "X-CSRF-TOKEN": await csrf(page), "Idempotency-Key": `eoe-p7:${commandId}` } });
    expect(replay.status()).toBe(201); expect((await replay.json()).case.id).toBe(caseId);
    expect(fixtureSql(`select count(*) from business_support.support_case where tenant_id='${tenantId}' and creation_idempotency_key='eoe-p7:${commandId}'`)).toBe("1");
    const assign = await page.request.post(`${baseURL}/api/v1/support/cases/${caseId}/assignment`, { data: { agentId: identityId, reason: "P7 authorized owner operation acceptance" }, headers: { "X-CSRF-TOKEN": await csrf(page) } }); expect(assign.ok()).toBeTruthy();
    const detail = await page.request.get(`${baseURL}/api/v1/support/cases/${caseId}`); expect(detail.ok()).toBeTruthy(); persisted = (await detail.json()).case;
    expect((persisted as { assignedAgentId: string }).assignedAgentId).toBe(identityId);
    let notice: { id: string; ownerEntityId: string } | undefined;
    await expect.poll(async () => {
      const response = await page.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${entityId}&pageSize=50&unreadOnly=true`); if (!response.ok()) return undefined;
      const items = (await response.json() as { items?: Array<Record<string, unknown>> }).items ?? [];
      const item = items.find((x) => x.ownerEntityId === caseId);
      if (!item) return undefined;
      const id = String(item.id);
      const belongsToFixtureMembership = fixtureSql(`select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and notification_id='${id}' and membership_id='${membershipId}'`);
      if (belongsToFixtureMembership !== "1") return undefined;
      notice = { id, ownerEntityId: String(item.ownerEntityId) }; return notice;
    }, { timeout: 90_000 }).toEqual({ id: expect.any(String), ownerEntityId: caseId });
    notificationId = notice!.id;
    await page.setViewportSize({ width: 1365, height: 900 }); await page.goto(`${baseURL}/my-work`);
    await expect(page.getByRole("heading", { name: "أعمالي" })).toBeVisible(); await expect(page.getByText(subject, { exact: false })).toBeVisible();
    const supportedDocument = page.getByRole("article").filter({ hasText: subject }).getByRole("link");
    await expect(supportedDocument).toHaveAttribute("href", `/support/cases/${caseId}`);
    await supportedDocument.click();
    await expect(page).toHaveURL(new RegExp(`/support/cases/${caseId}$`));
    await expect(page.getByText(subject, { exact: false })).toBeVisible();
    await page.goto(`${baseURL}/my-work`);
    await expect(page.getByRole("heading", { name: "أعمالي" })).toBeVisible();
    shots.push(path.join(artifacts, "small-company-ar-rtl-my-work-desktop.png")); await page.screenshot({ path: shots.at(-1), fullPage: true });
    await setLanguage("en"); await page.setViewportSize({ width: 390, height: 844 }); await page.goto(`${baseURL}/my-work`);
    await expect(page.getByRole("heading", { name: "My Work" })).toBeVisible(); await expect(page.getByText(subject, { exact: false })).toBeVisible();
    shots.push(path.join(artifacts, "small-company-en-ltr-my-work-mobile.png")); await page.screenshot({ path: shots.at(-1), fullPage: true });
  } finally {
    if (setupAttempted) {
      if (!caseId) caseId = fixtureSql(`select id::text from business_support.support_case where tenant_id='${tenantId}' and creation_idempotency_key='eoe-p7:${commandId}' limit 1`);
      if (!requisitionId) requisitionId = fixtureSql(`select id::text from business_purchasing.purchase_requisition where tenant_id='${tenantId}' and created_by='${requesterId}' order by created_at desc limit 1`);
      if (!purchaseOrderId && requisitionId) purchaseOrderId = fixtureSql(`select purchase_order_id::text from business_purchasing.purchase_requisition_conversion where tenant_id='${tenantId}' and legal_entity_id='${entityId}' and requisition_id='${requisitionId}' order by created_at desc limit 1`);
      if (!notificationId && caseId) notificationId = fixtureSql(`select n.id::text from platform.notification_occurrence n join platform.notification_occurrence_recipient r on r.tenant_id=n.tenant_id and r.notification_id=n.id where n.tenant_id='${tenantId}' and n.owner_module='support' and n.owner_entity_id='${caseId}' and r.membership_id='${membershipId}' limit 1`);
      if (!purchasingNotificationId && requisitionId) purchasingNotificationId = fixtureSql(`select n.id::text from platform.notification_occurrence n join platform.notification_occurrence_recipient r on r.tenant_id=n.tenant_id and r.notification_id=n.id where n.tenant_id='${tenantId}' and n.owner_module='purchasing' and n.owner_entity_id='${requisitionId}' and r.membership_id='${membershipId}' limit 1`);
      if (purchaseOrderId) {
        const detail = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${purchaseOrderId}`);
        if (detail.ok()) {
          const order = await detail.json() as { state: string; version: number };
          if (/draft/i.test(order.state)) {
            const cancel = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/purchase-orders/${purchaseOrderId}/cancel-remaining`, { headers: { "X-CSRF-TOKEN": await csrf(page) }, data: { version: order.version, idempotencyKey: randomUUID(), reason: "P7 Development acceptance cleanup" } });
            expect(cancel.ok(), await cancel.text()).toBeTruthy();
          }
        }
        const bucketRows = await page.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${entityId}`);
        if (bucketRows.ok() && budgetBucketId) {
          const values = await bucketRows.json() as Array<{ id: string; available: number }>;
          budgetRestored = values.find(item => item.id === budgetBucketId)?.available === budgetBefore;
          expect(budgetRestored, "Cancelled small-company draft must restore its prior budget availability").toBe(true);
        }
      }
      if (responsibilityWriteAttempted) {
        const current = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/approval-responsibility`);
        expect(current.ok()).toBeTruthy();
        const latest = await current.json() as { version?: number; members?: Array<{ membershipId: string }> };
        if (latest.members?.some(member => member.membershipId === membershipId)) {
          if (originalResponsibility?.version !== undefined && originalResponsibility.assignmentMode && originalResponsibility.members?.length) {
            const restore = await page.request.put(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/approval-responsibility`, { headers: { "X-CSRF-TOKEN": await csrf(page), "X-Legal-Entity-Id": entityId }, data: {
              assignmentMode: originalResponsibility.assignmentMode, membershipIds: originalResponsibility.members.map(member => member.membershipId),
              effectiveFrom: originalResponsibility.effectiveFrom ?? new Date(Date.now() - 60_000).toISOString(), effectiveTo: originalResponsibility.effectiveTo ?? null,
              expectedVersion: latest.version, reason: "Restore pre-existing P7 Development responsibility"
            } });
            expect(restore.ok(), await restore.text()).toBeTruthy();
          } else {
            const revoke = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${entityId}/approval-responsibility/revoke`, { headers: { "X-CSRF-TOKEN": await csrf(page) }, data: { expectedVersion: latest.version, reason: "P7 Development acceptance cleanup" } });
            expect(revoke.ok(), await revoke.text()).toBeTruthy();
          }
        }
      }
      const casePredicate = `tenant_id='${tenantId}' and case_id='${caseId || "00000000-0000-0000-0000-000000000000"}'`;
      const caseChildren = `delete from business_support.support_legacy_message_reference where ${casePredicate}; delete from business_support.support_case_relation where tenant_id='${tenantId}' and (source_case_id='${caseId || "00000000-0000-0000-0000-000000000000"}' or target_case_id='${caseId || "00000000-0000-0000-0000-000000000000"}'); ` + ["support_message", "support_conversation", "support_case_assignment", "support_case_state_history", "support_case_reference", "support_phone_interaction", "support_escalation", "support_handoff", "support_case_csat", "support_case_sla_pause", "support_case_sla_event", "support_case_sla", "support_case_routing_decision", "support_case_attachment", "support_case_privacy_control", "support_legacy_case_reference"]
        .map((table) => `delete from business_support.${table} where ${casePredicate};`).join(" ");
      fixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; delete from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and membership_id in ('${membershipId}','${requesterMembershipId}'); ${notificationId ? `delete from platform.notification_occurrence n where n.tenant_id='${tenantId}' and n.id='${notificationId}' and n.owner_module='support' and n.owner_entity_id='${caseId}' and not exists (select 1 from platform.notification_occurrence_recipient r where r.tenant_id=n.tenant_id and r.notification_id=n.id);` : ""} ${purchasingNotificationId && requisitionId ? `delete from platform.notification_occurrence n where n.tenant_id='${tenantId}' and n.id='${purchasingNotificationId}' and n.owner_module='purchasing' and n.owner_entity_id='${requisitionId}' and not exists (select 1 from platform.notification_occurrence_recipient r where r.tenant_id=n.tenant_id and r.notification_id=n.id);` : ""} ${caseChildren} ${caseId ? `delete from business_support.support_case where tenant_id='${tenantId}' and id='${caseId}' and legal_entity_id='${entityId}';` : ""} delete from platform.membership_role_assignment where tenant_id='${tenantId}' and membership_id in ('${membershipId}','${requesterMembershipId}') and role_id in ('${supportRoleId}','${inventoryRoleId}','${purchasingRoleId}','${requesterRoleId}'); delete from platform.role_permission where tenant_id='${tenantId}' and role_id in ('${supportRoleId}','${inventoryRoleId}','${purchasingRoleId}','${requesterRoleId}'); delete from platform.role where tenant_id='${tenantId}' and id in ('${supportRoleId}','${inventoryRoleId}','${purchasingRoleId}','${requesterRoleId}'); update platform.membership set status='Suspended',version=version+1 where tenant_id='${tenantId}' and id in ('${membershipId}','${requesterMembershipId}') and status='Active'; update platform.identity set status='Suspended',version=version+1 where tenant_id='${tenantId}' and id in ('${identityId}','${requesterId}') and status='Active'; reset app.tenant_id; reset role; commit;`);
      const remaining = fixtureSql(`select concat((select count(*) from platform.identity where tenant_id='${tenantId}' and id in ('${identityId}','${requesterId}') and status='Active'),(select count(*) from platform.membership_role_assignment where tenant_id='${tenantId}' and membership_id in ('${membershipId}','${requesterMembershipId}')),(select count(*) from platform.role where tenant_id='${tenantId}' and id in ('${supportRoleId}','${inventoryRoleId}','${purchasingRoleId}','${requesterRoleId}')),(select count(*) from business_support.support_case where tenant_id='${tenantId}' and id='${caseId || "00000000-0000-0000-0000-000000000000"}'),(select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and membership_id in ('${membershipId}','${requesterMembershipId}')))`);
      expect(remaining).toBe("00000");
    }
    await requesterContext.close();
  }
  fs.writeFileSync(path.join(artifacts, "p7-03-small-company-evidence.json"), JSON.stringify({
    gate: "P7-03 small-company operating journey",
    status: "PASS",
    completedAtUtc: new Date().toISOString(),
    tenantId,
    entityId,
    employee: { email, membershipId, duties: ["Support read/create/assign", "Inventory stock read", "Purchasing approval and draft conversion"] },
    requester: { email: requesterEmail, membershipId: requesterMembershipId, role: "purchase requisition create/read" },
    supportOwnerOperation: { caseId, persisted, sameCommandReplayId: caseId, singlePersistedCase: true },
    purchasingJourney: { requisitionId, approved: true, notificationId: purchasingNotificationId, purchaseOrderId, state: "Draft then owner-cancelled", budgetBucketId, budgetBefore, budgetAfterConversion, budgetRestored },
    notification: { id: notificationId, recipientMembershipId: membershipId },
    inventoryItems: inventoryCount,
    securityChecks,
    screenshots: shots,
    cleanup: "Temporary roles, memberships and recipients removed; identities suspended because retained requisition/approval/order audit records reference their actors; exact Support case removed; draft PO cancelled; prior responsibility and budget availability restored; no receipt, invoice or posting created.",
    reusedEvidence: "P1/P2/P6 registered race, revocation, context and cross-tab oracles remain applicable."
  }, null, 2));
});
