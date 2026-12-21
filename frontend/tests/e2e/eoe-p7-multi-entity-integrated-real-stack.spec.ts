import { expect, test, type Page } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const baseURL = process.env.PLAYWRIGHT_BASE_URL ?? "http://127.0.0.1:5173";
const tenantId = "c9fea3c8-249d-f150-a53a-84f5a891c82b";
const mainId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const secondaryId = "d8eb39bb-b048-7c5d-bacd-e3a923eee21c";
const mainBranchId = "a6bee03b-acdc-6656-935c-3c88a5d90e61";
const secondaryBranchId = "cc42c13b-01bd-2f50-99ae-355d1d49b1a6";
const artifacts = path.resolve(process.cwd(), "../artifacts/test-results/eoe-p7/p7-04-multi-entity");
const password = process.env.EOE_P7_DEVELOPMENT_PASSWORD ?? process.env.EOE_P5_DEVELOPMENT_PASSWORD;

type Role = { name: string; email: string; id: string; membershipId: string; roleId: string; permissions: string[] };
async function csrf(page: Page): Promise<string> {
  const response = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(response.ok()).toBeTruthy();
  return (await response.json() as { token: string }).token;
}
async function login(page: Page, email: string): Promise<void> {
  const response = await page.request.post(`${baseURL}/api/v1/auth/login`, { data: { email, password }, headers: { "X-CSRF-TOKEN": await csrf(page) } });
  expect(response.status()).toBe(200);
  expect((await response.json() as { authenticated?: boolean }).authenticated).toBe(true);
  const session = await page.request.get(`${baseURL}/api/v1/session`);
  expect(session.status()).toBe(200);
  await page.goto(`${baseURL}/`);
}
function fixtureSql(sql: string): string {
  if (process.env.EOE_P7_ALLOW_DEVELOPMENT_FIXTURES !== "true" || process.env.EOE_P7_DATABASE !== "todir") throw new Error("P7 fixture writes require explicit canonical Development flags.");
  return execFileSync("docker", ["exec", "-i", "compose-postgres-1", "psql", "-U", "postgres", "-d", "todir", "-v", "ON_ERROR_STOP=1", "-Atq"], { encoding: "utf8", input: sql, timeout: 20_000, windowsHide: true }).trim();
}

test("P7-04 separated MAIN responsibilities complete a reversible request to finance read and switch entity", async ({ browser }) => {
  test.setTimeout(180_000);
  if (!password) throw new Error("Set the authorized Development EOE_P7_DEVELOPMENT_PASSWORD through ignored local configuration.");
  const suffix = randomUUID().replaceAll("-", "").slice(0, 12);
  const roles: Role[] = ["requester", "approver", "operator", "supervisor", "finance", "approver2"].map((name) => ({ name, email: `eoe-p7-multi-${name}-${suffix}@atlas.com`, id: randomUUID(), membershipId: randomUUID(), roleId: randomUUID(), permissions: [] }));
  const permissions: Record<string, string[]> = {
    requester: ["platform.organization.read", "purchasing.request.read", "purchasing.request.create"],
    approver: ["platform.organization.read", "purchasing.request.read", "purchasing.request.approve"],
    operator: ["platform.organization.read", "purchasing.request.read", "purchasing.po.read", "purchasing.po.create", "purchasing.po.cancel"],
    supervisor: ["platform.organization.read", "purchasing.request.read"],
    finance: ["platform.organization.read", "purchasing.po.read", "purchasing.price.read", "purchasing.settings.manage", "accounting.owner.read", "planning.budget_control.read"],
    approver2: ["platform.organization.read", "purchasing.request.read", "purchasing.request.approve"]
  };
  for (const role of roles) role.permissions = permissions[role.name]!;
  const byName = (name: string): Role => roles.find((role) => role.name === name)!;
  const values = roles.map((r) => `('${r.id}','${r.membershipId}','${r.roleId}','${r.email}','${r.name}')`).join(",");
  const permissionRows = roles.flatMap(role => role.permissions.map(permission => `('${tenantId}','${role.roleId}','${permission}')`)).join(",");
  const assignmentRows = roles.flatMap(role => (role.name === "finance"
    ? [mainId, secondaryId]
    : [mainId]).map(entityId => `('${tenantId}','${role.membershipId}','${role.roleId}','LegalEntity','${entityId}')`)).join(",");
  const requisitionIdempotency = `p7-requisition-${suffix}`;
  let fixtureAttempted = false;
  let requisitionId = "", purchaseOrderId = "", notificationId = "";
  let selectedBudgetBucketId = "";
  let initialBudget: { currentBudget: number; available: number } | null = null;
  let observedBudgetReservation = false;
  let budgetRestored = false;
  let responsibilityWriteAttempted = false;
  let responsibilityRestored = false;
  let originalResponsibility: { version?: number; assignmentMode?: string; effectiveFrom?: string | null; effectiveTo?: string | null; members?: Array<{ membershipId: string; membershipActive: boolean; eligible: boolean }> } | null = null;
  const screenshots: string[] = [];
  const contexts = await Promise.all(roles.map(() => browser.newContext({ baseURL })));
  try {
    fs.mkdirSync(artifacts, { recursive: true });
    fixtureAttempted = true;
    const fixtureResult = fixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}';
      do $$ begin if current_database()<>'todir' or not exists(select 1 from platform.legal_entity where tenant_id='${tenantId}' and id='${mainId}' and code='MAIN') then raise exception 'wrong Development tenant/entity'; end if; end $$;
      create temporary table p7_roles(identity_id uuid,membership_id uuid,role_id uuid,email text,role_name text) on commit drop;
      insert into p7_roles values ${values};
      insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version)
        select p.identity_id,'${tenantId}',p.email,upper(p.email),'eoe-p7-${suffix}-'||p.role_name,'P7 '||p.role_name,true,i.password_hash,false,'Active',now(),gen_random_uuid(),1 from p7_roles p cross join lateral (select password_hash from platform.identity where tenant_id='${tenantId}' and email='admin@atlas.com' limit 1) i;
      insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version)
        select membership_id,'${tenantId}',identity_id,'P7 '||role_name,'Active','${mainId}','en','UTC',now(),1 from p7_roles;
      insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) select role_id,'${tenantId}','eoe-p7-'||role_name||'-'||left(role_id::text,8),'P7 '||role_name,false,true,1 from p7_roles;
      insert into platform.role_permission(tenant_id,role_id,permission_code) values ${permissionRows};
      insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values ${assignmentRows};
      reset app.tenant_id; reset role; commit; select 'fixture-ready';`);
    expect(fixtureResult).toContain("fixture-ready");

    const pages = await Promise.all(contexts.map((context) => context.newPage()));
    for (let i = 0; i < roles.length; i++) await login(pages[i]!, roles[i]!.email);
    const requester = pages[0]!, approver = pages[1]!, operator = pages[2]!, supervisor = pages[3]!, finance = pages[4]!;

    const sourceResponse = await finance.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders?page=1&pageSize=100`);
    expect(sourceResponse.ok()).toBeTruthy();
    const sourcePage = await sourceResponse.json() as { items: Array<{ id: string }> };
    let source: { id: string; supplierPartyId: string; currencyCode: string; lines: Array<{ productVariantId: string | null; unitOfMeasureId: string | null; unitCode: string | null; description: string; unitPrice: number }> } | undefined;
    for (const order of sourcePage.items) {
      const detail = await finance.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders/${order.id}`);
      if (!detail.ok()) continue;
      const candidate = await detail.json() as typeof source;
      if (candidate?.lines.some(line => line.productVariantId && line.unitOfMeasureId)) { source = candidate; break; }
    }
    expect(source, "Existing owner PO must supply real MAIN supplier/product/UOM facts").toBeTruthy();
    const ownerLine = source!.lines.find(l => l.productVariantId && l.unitOfMeasureId)!;
    const periodStart = new Date();
    periodStart.setUTCDate(1);
    const requestedDate = periodStart.toISOString().slice(0, 10);
    const bucketsResponse = await finance.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${mainId}`);
    expect(bucketsResponse.ok(), await bucketsResponse.text()).toBeTruthy();
    const buckets = await bucketsResponse.json() as Array<{ id: string; metricCode: string; periodStart: string; dimensionKeyJson: string; currencyCode: string; currentBudget: number; available: number }>;
    const budgetBucket = buckets.find(bucket => bucket.metricCode === "OPEX" && bucket.periodStart.slice(0, 10) === requestedDate && JSON.parse(bucket.dimensionKeyJson).projectId && bucket.currencyCode === source!.currencyCode);
    expect(budgetBucket, "Use an existing owner bucket matching the requisition period, project dimension and currency").toBeTruthy();
    selectedBudgetBucketId = budgetBucket!.id;
    const projectId = (JSON.parse(budgetBucket!.dimensionKeyJson) as { projectId: string }).projectId;
    initialBudget = { currentBudget: budgetBucket!.currentBudget, available: budgetBucket!.available };
    const responsibilityRead = await finance.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`);
    expect(responsibilityRead.ok()).toBeTruthy();
    const current = await responsibilityRead.json() as NonNullable<typeof originalResponsibility>;
    originalResponsibility = current;
    responsibilityWriteAttempted = true;
    // Existing owner policy may retain historical members whose identities or
    // memberships were later suspended. They are visible for audit, but cannot
    // be submitted as current approvers under the owner contract.
    const existingEligibleMembershipIds = (current.members ?? []).filter(member => member.membershipActive && member.eligible).map(member => member.membershipId);
    const responsibility = await finance.request.put(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`, {
      headers: { "X-CSRF-TOKEN": await csrf(finance), "X-Legal-Entity-Id": mainId },
      data: { assignmentMode: "Pool", membershipIds: [...new Set([...existingEligibleMembershipIds, byName("approver").membershipId, byName("approver2").membershipId])], effectiveFrom: new Date(Date.now() - 60_000).toISOString(), effectiveTo: null, expectedVersion: current.version ?? null, reason: "P7 temporary Development acceptance responsibility" }
    });
    expect(responsibility.ok(), `temporary pool responsibility update: ${await responsibility.text()}`).toBeTruthy();

    const created = await requester.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions`, {
      headers: { "X-CSRF-TOKEN": await csrf(requester), "X-Legal-Entity-Id": mainId, "Idempotency-Key": requisitionIdempotency },
      data: { legalEntityId: mainId, supplierPartyId: source!.supplierPartyId, currencyCode: source!.currencyCode, requestedDate, approvalRequired: true, projectId, budgetBucketId: budgetBucket!.id, lines: [{ productVariantId: ownerLine.productVariantId, unitOfMeasureId: ownerLine.unitOfMeasureId, unitCode: ownerLine.unitCode, description: ownerLine.description, quantity: 1, unitPrice: ownerLine.unitPrice }] }
    });
    expect(created.status(), `requisition creation response: ${await created.text()}`).toBe(201);
    requisitionId = await created.json() as string;
    expect(requisitionId).toMatch(/^[0-9a-f-]{36}$/i);
    const requestRead = await requester.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}`);
    expect(requestRead.ok()).toBeTruthy();
    const requestRecord = await requestRead.json() as { id: string; version: number; lines: Array<{ id: string; requestedQuantity: number }>; state: string; projectId: string | null; budgetBucketId: string | null };
    expect(requestRecord.id).toBe(requisitionId);
    expect(requestRecord.projectId).toBe(projectId);
    expect(requestRecord.budgetBucketId).toBe(budgetBucket!.id);
    const submit = await requester.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}/submit`, { headers: { "X-CSRF-TOKEN": await csrf(requester) }, data: { version: requestRecord.version, idempotencyKey: randomUUID() } });
    expect(submit.ok()).toBeTruthy();
    let notification: { id: string; ownerEntityId: string } | undefined;
    await expect.poll(async () => {
      const response = await approver.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${mainId}&pageSize=50&unreadOnly=true`);
      if (!response.ok()) return undefined;
      const items = (await response.json() as { items?: Array<Record<string, unknown>> }).items ?? [];
      const item = items.find(candidate => candidate.ownerEntityId === requisitionId);
      if (!item) return undefined;
      const recipientCount = fixtureSql(`select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and notification_id='${String(item.id)}' and membership_id='${byName("approver").membershipId}'`);
      if (recipientCount !== "1") return undefined;
      notification = { id: String(item.id), ownerEntityId: String(item.ownerEntityId) };
      return notification;
    }, { timeout: 90_000 }).toEqual({ id: expect.any(String), ownerEntityId: requisitionId });
    notificationId = notification!.id;
    const secondApprover = pages[5]!;
    await expect.poll(async () => {
      const response = await secondApprover.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${mainId}&pageSize=50&unreadOnly=true`);
      if (!response.ok()) return undefined;
      const items = (await response.json() as { items?: Array<Record<string, unknown>> }).items ?? [];
      const item = items.find(candidate => candidate.ownerEntityId === requisitionId);
      if (!item) return undefined;
      const recipientCount = fixtureSql(`select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and notification_id='${String(item.id)}' and membership_id='${byName("approver2").membershipId}'`);
      if (recipientCount !== "1") return undefined;
      return String(item.id);
    }, { timeout: 90_000 }).toBe(notificationId);
    const approvalWork = await approver.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/my-work/${requisitionId}`);
    expect(approvalWork.status()).toBe(200);
    expect((await approvalWork.json() as { id: string }).id).toBe(requisitionId);
    const pendingResponse = await approver.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}`);
    expect(pendingResponse.ok()).toBeTruthy();
    const pending = await pendingResponse.json() as { version: number; state: string; lines: Array<{ id: string; requestedQuantity: number }> };
    const competingDecisions = await Promise.all([approver, secondApprover].map(async actor => actor.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}/approve`, { headers: { "X-CSRF-TOKEN": await csrf(actor) }, data: { version: pending.version, idempotencyKey: randomUUID(), reason: "P7 eligible pool approval race" } })));
    expect(competingDecisions.map(response => response.status()).sort()).toEqual([200, 409]);
    await Promise.all(competingDecisions.map(response => response.dispose()));
    const approvedResponse = await approver.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}`);
    const approved = await approvedResponse.json() as { version: number; lines: Array<{ id: string; requestedQuantity: number }> };
    const converted = await operator.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}/convert`, { headers: { "X-CSRF-TOKEN": await csrf(operator) }, data: { version: approved.version, idempotencyKey: randomUUID(), orderDate: new Date().toISOString().slice(0, 10), branchId: mainBranchId, lines: approved.lines.map(l => ({ requisitionLineId: l.id, quantity: l.requestedQuantity })) } });
    expect(converted.status()).toBe(201);
    purchaseOrderId = await converted.json() as string;
    expect(purchaseOrderId).toMatch(/^[0-9a-f-]{36}$/i);
    const poRead = await operator.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders/${purchaseOrderId}`);
    expect(poRead.ok()).toBeTruthy();
    const poBody = await poRead.json() as { state: string; version: number; legalEntityId: string; branchId: string | null; projectId?: string | null; budgetBucketId?: string | null };
    expect(poBody.state).toMatch(/draft/i); expect(poBody.legalEntityId).toBe(mainId); expect(poBody.branchId).toBe(mainBranchId);
    expect(poBody.projectId).toBe(projectId);
    expect(poBody.budgetBucketId).toBe(budgetBucket!.id);
    const budgetAfterConversionResponse = await finance.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${mainId}`);
    expect(budgetAfterConversionResponse.ok(), await budgetAfterConversionResponse.text()).toBeTruthy();
    const budgetAfterConversionRows = await budgetAfterConversionResponse.json() as Array<{ id: string; currentBudget: number; available: number }>;
    const budgetAfterConversion = budgetAfterConversionRows.find(bucket => bucket.id === selectedBudgetBucketId);
    expect(budgetAfterConversion).toBeTruthy();
    expect(budgetAfterConversion!.available).toBeLessThan(initialBudget!.available);
    observedBudgetReservation = true;

    const financePage = pages[4]!;
    await financePage.setViewportSize({ width: 1440, height: 1000 });
    await financePage.goto(`${baseURL}/purchasing/orders?open=${encodeURIComponent(purchaseOrderId)}`);
    const orderDialog = financePage.getByRole("dialog");
    await expect(orderDialog).toBeVisible();
    await expect(orderDialog).toContainText(ownerLine.description);
    await expect(orderDialog).toContainText(/draft|مسودة/i);
    screenshots.push(path.join(artifacts, "main-entity-draft-po-finance-view.png"));
    await financePage.screenshot({ path: screenshots.at(-1), fullPage: true });

    const entitySelector = financePage.getByLabel(/Company|الشركة/);
    await expect(entitySelector).toBeVisible();
    await entitySelector.selectOption(secondaryId);
    await expect.poll(() => financePage.evaluate(() => sessionStorage.getItem("erp.current.legalEntityId"))).toBe(secondaryId);
    await expect(orderDialog).toHaveCount(0);
    await expect(financePage.getByText(ownerLine.description, { exact: false })).toHaveCount(0);
    const secondaryOrders = await finance.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${secondaryId}/purchase-orders?page=1&pageSize=50`);
    expect(secondaryOrders.status()).toBe(200);
    expect((await secondaryOrders.json() as { items: Array<{ id: string }> }).items.some(order => order.id === purchaseOrderId)).toBe(false);
    screenshots.push(path.join(artifacts, "secondary-entity-after-switch.png"));
    await financePage.screenshot({ path: screenshots.at(-1), fullPage: true });
    await entitySelector.selectOption(mainId);
    await expect.poll(() => financePage.evaluate(() => sessionStorage.getItem("erp.current.legalEntityId"))).toBe(mainId);

    const supervisorRead = await supervisor.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}`);
    expect(supervisorRead.status()).toBe(200);
    const denied = await supervisor.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-requisitions/${requisitionId}/approve`, { headers: { "X-CSRF-TOKEN": await csrf(supervisor) }, data: { version: approved.version, idempotencyKey: randomUUID(), reason: "must be denied" } });
    expect(denied.status()).toBe(403);

  } finally {
    let cleanupError: unknown;
    try {
      if (fixtureAttempted) {
        try {
          if (purchaseOrderId) {
            const operator = await contexts[2]!.newPage();
            try {
              await login(operator, byName("operator").email);
              const detail = await operator.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders/${purchaseOrderId}`);
              if (detail.ok()) {
                const value = await detail.json() as { version: number; state: string };
                if (/draft/i.test(value.state)) {
                  const cancel = await operator.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders/${purchaseOrderId}/cancel-remaining`, { headers: { "X-CSRF-TOKEN": await csrf(operator) }, data: { version: value.version, idempotencyKey: randomUUID(), reason: "P7 Development acceptance cleanup" } });
                  expect(cancel.ok()).toBeTruthy();
                  const cancelledDetail = await operator.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/purchase-orders/${purchaseOrderId}`);
                  expect((await cancelledDetail.json() as { state: string }).state).toMatch(/cancel/i);
                  const financePage = await contexts[4]!.newPage();
                  try {
                    await login(financePage, byName("finance").email);
                    const restored = await financePage.request.get(`${baseURL}/api/v1/planning/budget/buckets?legalEntityId=${mainId}`);
                    expect(restored.ok(), await restored.text()).toBeTruthy();
                    const finalBudgetRows = await restored.json() as Array<{ id: string; currentBudget: number; available: number }>;
                    const finalBudget = finalBudgetRows.find(bucket => bucket.id === selectedBudgetBucketId);
                    expect(finalBudget).toBeTruthy();
                    budgetRestored = finalBudget!.currentBudget === initialBudget!.currentBudget && finalBudget!.available === initialBudget!.available;
                    expect(budgetRestored, "Cancellation must release only this test PO's reservation and restore the prior budget availability").toBe(true);
                  } finally { await financePage.close(); }
                }
              }
            } finally { await operator.close(); }
          }
        } catch (error) { cleanupError ??= error; }

        try {
          if (responsibilityWriteAttempted) {
            const responsibilityPage = await contexts[4]!.newPage();
            try {
              await login(responsibilityPage, byName("finance").email);
              const latest = await responsibilityPage.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`);
              expect(latest.ok()).toBeTruthy();
              const cfg = await latest.json() as { version?: number; members?: Array<{ membershipId: string }> };
              if (cfg.members?.some(member => member.membershipId === byName("approver").membershipId)) {
                const prior = originalResponsibility;
                const restorableMembershipIds = (prior?.members ?? []).filter(member => member.membershipActive && member.eligible).map(member => member.membershipId);
                if (prior && prior.version !== undefined && prior.assignmentMode && restorableMembershipIds.length) {
                  const restore = await responsibilityPage.request.put(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`, {
                    headers: { "X-CSRF-TOKEN": await csrf(responsibilityPage), "X-Legal-Entity-Id": mainId },
                    data: { assignmentMode: prior.assignmentMode, membershipIds: restorableMembershipIds, effectiveFrom: prior.effectiveFrom ?? new Date(Date.now() - 60_000).toISOString(), effectiveTo: prior.effectiveTo ?? null, expectedVersion: cfg.version, reason: "Restore eligible pre-existing P7 Development responsibility" }
                  });
                  expect(restore.ok(), `restore eligible approval responsibility: ${await restore.text()}`).toBeTruthy();
                  const verifiedRead = await responsibilityPage.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`);
                  expect(verifiedRead.ok()).toBeTruthy();
                  const verified = await verifiedRead.json() as { members?: Array<{ membershipId: string }> };
                  expect((verified.members ?? []).map(member => member.membershipId).sort()).toEqual([...restorableMembershipIds].sort());
                  responsibilityRestored = true;
                } else {
                  const revoke = await responsibilityPage.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility/revoke`, { headers: { "X-CSRF-TOKEN": await csrf(responsibilityPage) }, data: { expectedVersion: cfg.version, reason: "P7 Development acceptance cleanup" } });
                  expect(revoke.ok(), `revoke temporary approval responsibility: ${await revoke.text()}`).toBeTruthy();
                  const verifiedRead = await responsibilityPage.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${mainId}/approval-responsibility`);
                  expect(verifiedRead.ok()).toBeTruthy();
                  const verified = await verifiedRead.json() as { assignmentMode?: string | null; members?: Array<unknown> };
                  expect(verified.assignmentMode).toBeNull();
                  expect(verified.members ?? []).toHaveLength(0);
                  responsibilityRestored = true;
                }
              }
              expect(responsibilityRestored).toBe(true);
            } finally { await responsibilityPage.close(); }
          }
        } catch (error) { cleanupError ??= error; }

        try {
          const fixtureMemberships = roles.map(role => `'${role.membershipId}'`).join(",");
          const fixtureRoles = roles.map(role => `'${role.roleId}'`).join(",");
          const fixtureIdentities = roles.map(role => `'${role.id}'`).join(",");
          // Every fixture membership is newly created by this test, so removing
          // its recipients is exact even when the owner event uses a distinct id.
          const ownedNotificationCleanup = `delete from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and membership_id in (${fixtureMemberships}); ${requisitionId ? `delete from platform.notification_occurrence n where n.tenant_id='${tenantId}' and n.owner_module='purchasing' and n.owner_entity_id='${requisitionId}' and not exists(select 1 from platform.notification_occurrence_recipient r where r.tenant_id=n.tenant_id and r.notification_id=n.id);` : ""}`;
          fixtureSql(`begin; set role erp_owner; set app.tenant_id='${tenantId}'; ${ownedNotificationCleanup} delete from platform.membership_role_assignment where tenant_id='${tenantId}' and membership_id in (${fixtureMemberships}); delete from platform.role_permission where tenant_id='${tenantId}' and role_id in (${fixtureRoles}); delete from platform.role where tenant_id='${tenantId}' and id in (${fixtureRoles}); update platform.membership set status='Suspended',version=version+1 where tenant_id='${tenantId}' and id in (${fixtureMemberships}) and status='Active'; update platform.identity set status='Suspended',version=version+1 where tenant_id='${tenantId}' and id in (${fixtureIdentities}) and status='Active'; reset app.tenant_id; reset role; commit;`);
          const cleanup = fixtureSql(`select concat((select count(*) from platform.membership_role_assignment where tenant_id='${tenantId}' and membership_id in (${fixtureMemberships})),(select count(*) from platform.role where tenant_id='${tenantId}' and id in (${fixtureRoles})),(select count(*) from platform.identity where tenant_id='${tenantId}' and id in (${fixtureIdentities}) and status='Active'),(select count(*) from platform.notification_occurrence_recipient where tenant_id='${tenantId}' and membership_id in (${fixtureMemberships})))`);
          expect(cleanup).toBe("0000");
        } catch (error) { cleanupError ??= error; }
      }
    } finally {
      await Promise.all(contexts.map(context => context.close()));
    }
    if (cleanupError) throw cleanupError;
  }
  fs.writeFileSync(path.join(artifacts, "p7-04-multi-entity-evidence.json"), JSON.stringify({
    gate: "P7-04 integrated Atlas MAIN/SECONDARY journey",
    status: "PASS",
    completedAtUtc: new Date().toISOString(),
    tenantId,
    entities: [mainId, secondaryId],
    branchScopes: [mainBranchId, secondaryBranchId],
    roles: roles.map(role => ({ name: role.name, membershipId: role.membershipId, permissions: role.permissions })),
    requisition: { id: requisitionId, state: "Approved and converted", notificationId, eligibleApprovers: 2, concurrentDecisionStatuses: [200, 409] },
    purchaseOrder: { id: purchaseOrderId, state: "Draft then owner-cancelled", financialReadVerified: observedBudgetReservation, budgetRestored },
    supervisor: { ownerReadAllowed: true, approveActionStatus: 403, note: "Existing P2/P5 team-read evidence remains separately reused." },
    contextSwitch: { mainToSecondary: true, oldDraftDialogRemoved: true, oldPurchaseOrderAbsentFromSecondaryOwnerPage: true },
    screenshots,
    cleanup: { status: "verified", responsibilityRestored, identities: "suspended for retained audit references", temporaryRolesGrantsAssignmentsRecipients: "removed", ownerRequisitionPoHistory: "retained", stockMovementInvoicePosting: "none" }
  }, null, 2));
});
