import { test, expect, type Page } from "@playwright/test";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const entityId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const api = "/api/v1/construction/legal-entities/" + entityId;
const artifacts = process.env.TEST_ARTIFACTS_DIR || path.resolve("artifacts/construction-acceptance/real-stack");

async function login(page: Page, language: "ar" | "en", email = "admin@atlas.com") {
  const password = process.env.ERP_DEV_PASSWORD || process.env.SEED_DEFAULT_PASSWORD;
  if (!password) throw new Error("Set ERP_DEV_PASSWORD or SEED_DEFAULT_PASSWORD for real-stack acceptance.");
  // Account preferences are server-owned. Override only language for this isolated browser context.
  await page.route("**/api/v1/me/preferences", async route => {
    if (route.request().method() !== "GET") return route.continue();
    const response = await route.fetch();
    if (!response.ok()) return route.fulfill({ response });
    const preferences = await response.json();
    return route.fulfill({ response, json: { ...preferences, language } });
  });
  await page.addInitScript(lang => localStorage.setItem("todir.ui.language", lang), language);
  const csrf = await page.request.get("/api/v1/auth/csrf");
  const { token } = await csrf.json();
  const response = await page.request.post("/api/v1/auth/login", {
    data: { email, password }, headers: { "X-CSRF-TOKEN": token }
  });
  expect(response.status()).toBe(200);
}

async function getCsrfToken(page: Page): Promise<string> {
  const response = await page.request.get("/api/v1/auth/csrf");
  const { token } = await response.json() as { token: string };
  return token;
}

function executeAcceptanceAdminSql(sql: string): string {
  const connection = process.env.TODIR_P04_ADMIN_CONNECTION;
  const container = process.env.TODIR_ACCEPTANCE_TEST_CONTAINER;
  const database = process.env.TODIR_ACCEPTANCE_DATABASE;
  const password = connection?.match(/(?:^|;)Password=([^;]*)/i)?.[1];
  if (!connection || !container || !database || !password) throw new Error("The isolated W3 acceptance callback must provide its PostgreSQL admin connection and container identity.");
  return execFileSync("docker", ["exec", "-e", `PGPASSWORD=${password}`, container, "psql", "-U", "postgres", "-d", database,
    "-v", "ON_ERROR_STOP=1", "-Atqc", sql], { encoding: "utf8", windowsHide: true }).trim();
}

function provisionW3Role(email: string, permissions: readonly string[], tenantPermissions: readonly string[] = []): string {
  const identityId = crypto.randomUUID();
  const membershipId = crypto.randomUUID();
  const roleId = crypto.randomUUID();
  const roleCode = `w3-${crypto.randomUUID().replaceAll("-", "")}`;
  const tenantRoleId = crypto.randomUUID();
  const tenantRoleCode = tenantPermissions.length ? `${roleCode}-tenant` : "";
  const loginPrefix = email.slice(0, email.indexOf("@"));
  const tenantId = "c9fea3c8-249d-f150-a53a-84f5a891c82b";
  const permissionRows = permissions.map(permission => `('${tenantId}','${roleId}','${permission}')`).join(",");
  const tenantPermissionRows = tenantPermissions.map(permission => `('${tenantId}','${tenantRoleId}','${permission}')`).join(",");
  const sql = `
    insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,must_change_password,status,created_at,security_stamp,version)
      select '${identityId}',tenant_id,'${email}','${email.toUpperCase()}','${loginPrefix}','W3 acceptance operator',true,password_hash,false,'Active',now(),gen_random_uuid(),1
      from platform.identity where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and email='admin@atlas.com';
    insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,locale,timezone,created_at,version)
      values('${membershipId}','c9fea3c8-249d-f150-a53a-84f5a891c82b','${identityId}','W3 acceptance operator','Active','${entityId}','en-US','Africa/Cairo',now(),1);
    insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version)
      values('${roleId}','c9fea3c8-249d-f150-a53a-84f5a891c82b','${roleCode}','W3 acceptance operator',false,true,1);
    insert into platform.role_permission(tenant_id,role_id,permission_code) values ${permissionRows};
    insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
      values('c9fea3c8-249d-f150-a53a-84f5a891c82b','${membershipId}','${roleId}','LegalEntity','${entityId}');
    ${tenantPermissions.length ? `insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values('${tenantRoleId}','${tenantId}','${tenantRoleCode}','W3 tenant project access',false,true,1);
    insert into platform.role_permission(tenant_id,role_id,permission_code) values ${tenantPermissionRows};
    insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type) values('${tenantId}','${membershipId}','${tenantRoleId}','Tenant');` : ""}
    select '${roleCode}';`;
  const created = executeAcceptanceAdminSql(sql);
  if (!created.includes(roleCode)) throw new Error("The isolated W3 restricted role was not created.");
  return tenantRoleCode ? `${roleCode},${tenantRoleCode}` : roleCode;
}

function revokeW3Permission(roleCode: string, permission: string): void {
  const primaryRoleCode = roleCode.split(",")[0]!;
  const removed = executeAcceptanceAdminSql(`with revoked as (delete from platform.role_permission where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and role_id=(select id from platform.role where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and code='${primaryRoleCode}') and permission_code='${permission}' returning 1) select count(*) from revoked;`);
  if (removed !== "1") throw new Error("Expected to revoke one isolated role permission, received " + removed + ".");
}

function removeW3Role(email: string, roleCode: string): void {
  const roleCodes = roleCode.split(",").map(value => `'${value}'`).join(",");
  executeAcceptanceAdminSql(`
    delete from platform.membership_role_assignment where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and role_id in (select id from platform.role where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and code in (${roleCodes}));
    delete from platform.role_permission where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and role_id in (select id from platform.role where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and code in (${roleCodes}));
    delete from platform.role where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and code in (${roleCodes});
    -- Keep the isolated identity row: a site created by this operator durably references its creator.
    -- Removing the role assignments above revokes all access while preserving that audit identity.
    select '${email}';`);
}

async function screenshot(page: Page, name: string) {
  fs.mkdirSync(artifacts, { recursive: true });
  await page.screenshot({ path: path.join(artifacts, name), fullPage: false });
}

test.describe("Construction real stack", () => {
  test.setTimeout(120_000);
  test.afterEach(async ({ page }) => {
    await page.unrouteAll({ behavior: "ignoreErrors" });
  });

  test("anonymous access is denied", async ({ request }) => {
    for (const endpoint of ["/portfolio", "/sites", "/statements"]) {
      const response = await request.get(api + endpoint);
      expect([401, 403]).toContain(response.status());
    }
  });

  test("expense detail explains a closed posting period and preserves a missing-receipt exception", async ({ page }) => {
    const expenseApi = "/api/v1/expenses/legal-entities/" + entityId;
    const ledgerApi = "/api/v1/ledger/legal-entities/" + entityId;
    const merchant = `W3 U13 ${Date.now()}`;
    await login(page, "en");
    const csrf = (await page.request.get("/api/v1/auth/csrf").then(response => response.json())).token as string;
    const categoriesResponse = await page.request.get(expenseApi + "/categories");
    expect(categoriesResponse.ok(), await categoriesResponse.text()).toBeTruthy();
    const categories = await categoriesResponse.json() as Array<{ publishedVersionId?: string | null }>;
    const categoryVersionId = categories.find(item => item.publishedVersionId)?.publishedVersionId;
    expect(categoryVersionId).toBeTruthy();
    const createdResponse = await page.request.post(expenseApi, {
      headers: { "X-CSRF-TOKEN": csrf },
      data: { legalEntityId: entityId, merchantName: merchant, expenseDate: "2026-11-10", amount: 137,
        currencyCode: "EGP", paymentSource: "CompanyPaid", categoryVersionId,
        businessPurpose: "Late site expense with missing receipt" }
    });
    expect(createdResponse.status(), await createdResponse.text()).toBe(201);
    const expense = await createdResponse.json() as { id: string; version: number; expenseDate: string };
    const declarationResponse = await page.request.post(`${expenseApi}/${expense.id}/missing-receipt`, {
      headers: { "X-CSRF-TOKEN": csrf }, data: { reason: "Supplier receipt is still being requested" }
    });
    expect(declarationResponse.ok(), await declarationResponse.text()).toBeTruthy();
    const submitResponse = await page.request.post(`${expenseApi}/${expense.id}/submit`, {
      headers: { "X-CSRF-TOKEN": csrf }, data: { version: expense.version }
    });
    expect(submitResponse.ok(), await submitResponse.text()).toBeTruthy();

    const periodId = executeAcceptanceAdminSql(`select id from finance_ledger.accounting_period where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and legal_entity_id='${entityId}' and start_date='2026-11-01'`);
    expect(periodId).toMatch(/^[0-9a-f-]{36}$/i);
    const closeResponse = await page.request.post(`${ledgerApi}/periods/${periodId}/close`, { headers: { "X-CSRF-TOKEN": csrf } });
    expect(closeResponse.ok(), await closeResponse.text()).toBeTruthy();
    try {
      await page.goto("/expenses/review");
      const search = page.getByRole("textbox", { name: "Search by merchant name or business purpose..." });
      await search.fill(merchant);
      await expect(page.getByText(merchant, { exact: true }).first()).toBeVisible({ timeout: 15000 });
      await page.getByText(merchant, { exact: true }).first().click();
      const drawer = page.getByRole("dialog").first();
      await expect(drawer).toBeVisible();
      await drawer.getByRole("button", { name: "Receipts & Documents" }).click();
      await expect(drawer.getByText("A missing receipt declaration has been submitted for this expense with authorized justification.")).toBeVisible();
      await drawer.getByRole("button", { name: "Overview" }).click();
      await drawer.getByRole("button", { name: "Finalize to Ledger" }).click();
      await expect(drawer.getByRole("alert").filter({ hasText: "The accounting period for this expense date is closed or locked." })).toBeVisible();
      const currentResponse = await page.request.get(`${expenseApi}/${expense.id}`);
      const current = await currentResponse.json() as { expenseDate: string; expenseState: string; accountingState: string };
      expect(current.expenseDate).toContain("2026-11-10");
      expect(current.expenseState).toBe("Submitted");
      expect(current.accountingState).not.toBe("Posted");
      await screenshot(page, "23-closed-period-missing-receipt-en.png");
    } finally {
      executeAcceptanceAdminSql(`update finance_ledger.accounting_period set status='Open' where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and legal_entity_id='${entityId}' and id='${periodId}' and status='Closed'`);
    }
  });

  test("narrow receipt role stays discoverable and revoked site writes fail closed", async ({ page }) => {
    test.setTimeout(120_000);
    const seed = Date.now().toString(36);
    const receiptEmail = `w3-receipt-${seed}@atlas.com`;
    const editorEmail = `w3-editor-${seed}@atlas.com`;
    const receiptRole = provisionW3Role(receiptEmail, [
      "platform.organization.read", "projects.read", "construction.site.read", "inventory.stock.read",
      "inventory.receipt.confirm", "catalog.product.read"
    ], ["projects.read"]);
    const editorRole = provisionW3Role(editorEmail, [
      "platform.organization.read", "projects.read", "construction.site.read", "construction.site.create", "expenses.create"
    ], ["projects.read"]);
    try {
      await login(page, "en", receiptEmail);
      const sitesResponse = await page.request.get(api + "/sites");
      expect(sitesResponse.ok()).toBeTruthy();
      const sites = await sitesResponse.json() as Array<{ id: string; projectId: string; siteCode: string; displayName: string }>;
      expect(sites.length).toBeGreaterThan(0);
      const site = sites[0]!;
      const accessResponse = await page.request.get("/api/v1/authorization/effective-access?legalEntityId=" + entityId);
      expect(accessResponse.ok()).toBeTruthy();
      const access = await accessResponse.json() as { permissions: string[] };
      expect(access.permissions).toContain("inventory.receipt.confirm");
      expect(access.permissions).not.toContain("inventory.issue.confirm");
      expect(access.permissions).not.toContain("inventory.cost.read");
      expect(access.permissions).not.toContain("construction.site.create");
      await page.goto("/construction/sites/" + site.id);
      await expect(page.getByRole("link", { name: "Receive site materials", exact: true })).toBeVisible();
      await expect(page.getByRole("link", { name: "Issue materials to site work", exact: true })).toHaveCount(0);
      await expect(page.getByRole("link", { name: "Record site expense", exact: true })).toHaveCount(0);
      await expect(page.getByText("Loading", { exact: true })).toHaveCount(0);
      await screenshot(page, "11-receipt-only-site-actions-en.png");
      await page.goto("/construction/activities");
      await expect(page.locator('[data-testid="permission-denied-view"]')).toBeVisible();
      await page.goto("/construction/statements");
      await expect(page.locator('[data-testid="permission-denied-view"]')).toBeVisible();
      const deniedSiteCreate = await page.request.post(api + "/sites", {
        data: { projectId: site.projectId, siteCode: "DENY-" + seed, displayName: "Must remain denied" },
        headers: { "X-CSRF-TOKEN": (await page.request.get("/api/v1/auth/csrf").then(response => response.json())).token }
      });
      expect(deniedSiteCreate.status()).toBe(403);

      await login(page, "en", editorEmail);
      const projectListResponse = await page.request.get("/api/v1/projects/legal-entities/" + entityId + "?page=1&pageSize=20");
      expect(projectListResponse.ok(), await projectListResponse.text()).toBeTruthy();
      const projectList = await projectListResponse.json() as { items: Array<{ id: string; projectNumber: string; name: string }> };
      const project = projectList.items.find(item => item.projectNumber === "PRJ-C01");
      expect(project).toBeTruthy();
      await page.goto("/construction/sites/new");
      await expect(page.getByRole("heading", { name: "Add Site", exact: true })).toBeVisible();

      // Reach the required fields using tab navigation only, then save by keyboard.
      const nameField = page.getByLabel("Name", { exact: true });
      for (let index = 0; index < 80; index++) {
        if (await nameField.evaluate(element => element === document.activeElement)) break;
        await page.keyboard.press("Tab");
      }
      expect(await nameField.evaluate(element => element === document.activeElement)).toBe(true);
      const keyboardSiteName = "Keyboard site " + seed;
      await page.keyboard.type(keyboardSiteName);
      await page.keyboard.press("Tab");
      await page.keyboard.type("KB-" + seed.slice(-8).toUpperCase());
      await page.keyboard.press("Tab");
      await page.keyboard.type(project!.name);
      const projectOption = page.getByRole("option").filter({ hasText: project!.name }).first();
      await expect(projectOption).toBeVisible();
      await page.keyboard.press("ArrowDown");
      await page.keyboard.press("Enter");
      const createResponse = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/sites"));
      for (let index = 0; index < 15; index++) {
        if (await page.getByRole("button", { name: "Save", exact: true }).evaluate(element => element === document.activeElement)) break;
        await page.keyboard.press("Tab");
      }
      expect(await page.getByRole("button", { name: "Save", exact: true }).evaluate(element => element === document.activeElement)).toBe(true);
      await page.keyboard.press("Enter");
      const createdHttp = await createResponse;
      expect(createdHttp.status(), await createdHttp.text()).toBe(201);
      const createdSiteId = String((await createdHttp.json() as { id: string }).id);
      const createdSiteResponse = await page.request.get(api + "/sites");
      expect(createdSiteResponse.ok()).toBeTruthy();
      const createdSite = (await createdSiteResponse.json() as Array<{ id: string; projectId: string; displayName: string }>).find(item => item.id === createdSiteId);
      expect(createdSite).toMatchObject({ id: createdSiteId, projectId: project!.id, displayName: keyboardSiteName });

      const siteListForSwitch = await (await page.request.get(api + "/sites")).json() as Array<{ id: string; projectId: string; siteCode: string; displayName: string }>;
      const otherSite = siteListForSwitch.find(item => item.projectId === project!.id && item.siteCode === "SITE-C01" && item.id !== createdSiteId);
      expect(otherSite).toBeTruthy();
      await page.goto("/construction/sites/" + createdSiteId);
      await page.getByRole("link", { name: "Record site expense", exact: true }).click();
      const firstExpenseDialog = page.getByRole("dialog");
      await expect(firstExpenseDialog.getByText("Expense context: " + keyboardSiteName, { exact: true })).toBeVisible();
      await firstExpenseDialog.getByLabel("Merchant or Provider Name", { exact: true }).fill("Unsaved site A detail");
      await firstExpenseDialog.getByLabel("Amount", { exact: true }).fill("21.00");
      const constructionNavigation = page.getByRole("link", { name: "Construction", exact: true });
      let switchBlockedByDraft = false;
      try {
        await constructionNavigation.click({ timeout: 2_000 });
      } catch {
        switchBlockedByDraft = true;
      }
      if (switchBlockedByDraft) {
        await expect(page).toHaveURL(/\/expenses(?:\/self-service)?(?:\?|$)/);
        await expect(firstExpenseDialog.getByText("Expense context: " + keyboardSiteName, { exact: true })).toBeVisible();
        await firstExpenseDialog.getByRole("button", { name: "Close dialog", exact: true }).click();
        await constructionNavigation.click();
      }
      await expect(page).toHaveURL(/\/construction\/?$/);
      await expect(page.getByRole("dialog")).toHaveCount(0);
      await page.goto("/construction/sites/" + otherSite!.id);
      await expect(page.getByRole("heading", { name: otherSite!.displayName, exact: true })).toBeVisible();
      await page.getByRole("link", { name: "Record site expense", exact: true }).click();
      const secondExpenseDialog = page.getByRole("dialog");
      await expect(secondExpenseDialog.getByText("Expense context: " + otherSite!.displayName, { exact: true })).toBeVisible();
      await expect(secondExpenseDialog.getByLabel("Merchant or Provider Name", { exact: true })).toHaveValue("");
      await expect(page.getByText("Unsaved site A detail", { exact: true })).toHaveCount(0);
      await screenshot(page, "12-site-expense-context-switched-en.png");
      await secondExpenseDialog.getByRole("button", { name: "Close dialog", exact: true }).click();

      await page.goto("/construction/sites/new?projectId=" + project!.id);
      await page.getByLabel("Name", { exact: true }).fill("Revoked site " + seed);
      await page.getByLabel("Site code", { exact: true }).fill("RV-" + seed.slice(-8).toUpperCase());
      await expect(page.getByRole("combobox", { name: "Project*" })).toHaveValue(project!.name);
      revokeW3Permission(editorRole, "construction.site.create");
      const deniedAfterRevoke = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/sites"));
      await page.getByRole("button", { name: "Save", exact: true }).click();
      expect((await deniedAfterRevoke).status()).toBe(403);
      const afterRevoke = await page.request.get(api + "/sites");
      expect(afterRevoke.ok()).toBeTruthy();
      expect((await afterRevoke.json() as Array<{ displayName: string }>).some(item => item.displayName === "Revoked site " + seed)).toBe(false);
    } finally {
      removeW3Role(receiptEmail, receiptRole);
      removeW3Role(editorEmail, editorRole);
    }
  });

  test("statement loading, empty, error, restricted and stale states stay truthful", async ({ page }) => {
    test.setTimeout(300_000);
    await login(page, "en");
    const suffix = Date.now().toString(36);
    const csrfToken = async () => (await (await page.request.get("/api/v1/auth/csrf")).json() as { token: string }).token;
    const newProjectResponse = await page.request.post("/api/v1/projects/legal-entities/" + entityId, {
      data: { legalEntityId: entityId, name: "Empty statement acceptance " + suffix, projectType: "InternalProject",
        customerPartyId: null, projectManagerEmployeeId: null, startDate: new Date().toISOString().slice(0, 10),
        targetEndDate: null, billingModel: "NonBillable", currencyCode: "EGP" },
      headers: { "X-CSRF-TOKEN": await csrfToken() }
    });
    expect(newProjectResponse.status(), await newProjectResponse.text()).toBe(201);
    const emptyProject = await newProjectResponse.json() as { id: string; version: number };
    const emptyProjectId = emptyProject.id;
    const activationCsrf = await csrfToken();
    const activatedProject = await page.request.post("/api/v1/projects/" + emptyProjectId + "/state/Active", {
      data: { version: emptyProject.version }, headers: { "X-CSRF-TOKEN": activationCsrf }
    });
    expect(activatedProject.status(), await activatedProject.text()).toBe(200);

    const statementRoute = "**/api/v1/construction/legal-entities/*/statements?*";
    await page.route(statementRoute, async route => {
      await new Promise(resolve => setTimeout(resolve, 900));
      await route.continue();
    });
    await page.goto("/construction/statements?projectId=" + emptyProjectId);
    await expect(page.getByRole("status").filter({ hasText: "Loading" })).toBeVisible();
    await expect(page.getByText("No source values are available for this project.", { exact: true })).toBeVisible({ timeout: 30_000 });
    await page.unroute(statementRoute);

    await page.route(statementRoute, route => route.fulfill({ status: 503, contentType: "application/problem+json", body: JSON.stringify({ title: "Unavailable" }) }));
    await page.reload();
    await expect(page.getByRole("alert").filter({ hasText: "Unable to load the data. Please try again." })).toBeVisible();
    await page.unroute(statementRoute);
    await page.getByRole("button", { name: "Retry", exact: true }).click();
    await expect(page.getByText("No source values are available for this project.", { exact: true })).toBeVisible({ timeout: 30_000 });

    const statementRoleEmail = `w3-statement-${suffix}@atlas.com`;
    const statementRole = provisionW3Role(statementRoleEmail, ["platform.organization.read", "projects.read", "construction.statement.read"]);
    try {
      await login(page, "en", statementRoleEmail);
      const actualProjectResponse = await page.request.get(api + "/references/projects");
      expect(actualProjectResponse.ok()).toBeTruthy();
      const actualProject = (await actualProjectResponse.json() as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
      expect(actualProject).toBeTruthy();
      await page.goto("/construction/statements?projectId=" + actualProject!.id);
      await expect(page.getByRole("status").getByText("Financial figures are restricted for your role.", { exact: true })).toBeVisible();
      await expect(page.getByText("Restricted", { exact: true }).first()).toBeVisible();
      const statementDataResponse = await page.request.get(api + "/statements?projectId=" + actualProject!.id + "&refresh=true");
      expect(statementDataResponse.ok()).toBeTruthy();
      const restrictedStatement = await statementDataResponse.json() as { coverage: string; issues: string[]; values: Array<{ kind: string }> };
      expect(restrictedStatement.coverage).toBe("Restricted");
      expect(restrictedStatement.issues).toContain("FinancialFiguresRestricted");
      expect(restrictedStatement.values.every(value => value.kind === "ActivityCount")).toBe(true);
      const deniedSources = await page.request.get(api + "/statement-sources?projectId=" + actualProject!.id +
        "&kind=ActualCost&category=Materials&currencyCode=EGP&page=1&pageSize=25");
      expect(deniedSources.status()).toBe(403);
      const secondaryEntity = executeAcceptanceAdminSql("select id::text from platform.legal_entity where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and id<>'" + entityId + "' order by id limit 1");
      const foreignTenantEntity = executeAcceptanceAdminSql("select e.id::text from platform.legal_entity e join platform.tenant t on t.id=e.tenant_id where e.tenant_id<>'c9fea3c8-249d-f150-a53a-84f5a891c82b' order by e.id limit 1");
      expect(secondaryEntity).not.toBe("");
      expect(foreignTenantEntity).not.toBe("");
      expect((await page.request.get("/api/v1/construction/legal-entities/" + secondaryEntity + "/statements?projectId=" + actualProject!.id)).status()).toBe(403);
      expect((await page.request.get("/api/v1/construction/legal-entities/" + foreignTenantEntity + "/statements?projectId=" + actualProject!.id)).status()).toBe(403);

    } finally {
      removeW3Role(statementRoleEmail, statementRole);
    }

    await login(page, "en");
    await page.goto("/construction/statements?projectId=" + emptyProjectId);
    await expect(page.getByText("No source values are available for this project.", { exact: true })).toBeVisible({ timeout: 30_000 });
    await page.waitForTimeout(121_000);
    await page.reload();
    await expect(page.getByRole("status").filter({ hasText: "This statement may be out of date. Refresh to check the latest sources." })).toBeVisible({ timeout: 30_000 });
    await screenshot(page, "10-statement-stale-en.png");
  });

  test("eligible billing statement drilldown returns the Projects-owned charge", async ({ page }) => {
    const sourceId = "w3-statement-source-drilldown-acceptance";
    await login(page, "en");
    const projectListResponse = await page.request.get(api + "/references/projects");
    expect(projectListResponse.ok(), await projectListResponse.text()).toBeTruthy();
    const projectList = await projectListResponse.json() as Array<{ id: string; code: string }>;
    const project = projectList.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const csrf = (await page.request.get("/api/v1/auth/csrf").then(response => response.json())).token as string;
    const chargeResponse = await page.request.post("/api/v1/projects/" + project!.id + "/charges", {
      headers: { "X-CSRF-TOKEN": csrf },
      data: { projectId: project!.id, sourceType: "W3StatementAcceptance", sourceId,
        chargeDate: new Date().toISOString().slice(0, 10), description: "Statement source drilldown acceptance",
        currencyCode: "EGP", costAmount: 8_321, billableAmount: 12_345,
        idempotencyKey: "w3-statement-billing-acceptance" }
    });
    expect(chargeResponse.status(), await chargeResponse.text()).toBe(201);
    const charge = await chargeResponse.json() as { id: string };

    const refreshed = await page.request.get(api + "/statements?projectId=" + project!.id + "&refresh=true");
    expect(refreshed.ok(), await refreshed.text()).toBeTruthy();
    const statement = await refreshed.json() as { values: Array<{ kind: string; category: string; amount: number; currencyCode: string | null }> };
    const billingSummary = statement.values.find(value => value.kind === "BillingEligible" && value.category === "Eligible" && value.currencyCode === "EGP");
    expect(billingSummary?.amount).toBeGreaterThanOrEqual(12_345);
    const sourceResponse = await page.request.get(api + "/statement-sources?projectId=" + project!.id +
      "&kind=BillingEligible&category=Eligible&currencyCode=EGP&page=1&pageSize=25");
    expect(sourceResponse.ok(), await sourceResponse.text()).toBeTruthy();
    const sourcePage = await sourceResponse.json() as { items: Array<{ id: string; amount: number; sourceType: string }> };
    expect(sourcePage.items).toContainEqual(expect.objectContaining({ id: charge.id, amount: 12_345, sourceType: "BillableCharge" }));
    await page.goto("/construction/statements?projectId=" + project!.id);
    await page.getByRole("button", { name: "Refresh", exact: true }).click();
    const billingRow = page.getByRole("row").filter({ hasText: "Eligible billing" }).first();
    await expect(billingRow).toBeVisible({ timeout: 30_000 });
    await billingRow.getByRole("button", { name: "View sources", exact: true }).click();
    const sourceDialog = page.getByRole("dialog");
    const billableSourceRow = sourceDialog.getByRole("row").filter({ hasText: "Billable charge" }).filter({ hasText: "12,345" }).first();
    await expect(billableSourceRow).toBeVisible();
    await expect(billableSourceRow.getByText("Eligible", { exact: true }).first()).toBeVisible();
    await screenshot(page, "24-eligible-billing-source-drilldown-en.png");
  });

  test("portfolio, statement refresh and Arabic mobile layout", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page, "ar");
    await page.goto("/construction/portfolio");
    await expect(page.locator("h1")).toHaveText("محفظة المقاولات");
    const portfolio = await page.request.get(api + "/portfolio");
    expect(portfolio.ok()).toBeTruthy();
    const projects = (await portfolio.json() as { items: Array<{ projectId: string; number: string; name: string }> }).items;
    expect(projects.length).toBeGreaterThan(0);
    const project = projects.find(p => p.number === "PRJ-C01");
    expect(project).toBeTruthy();
    await expect(page.getByText(project!.name, { exact: true }).first()).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await screenshot(page, "01-portfolio-ar.png");
    await page.goto("/construction/statements?projectId=" + project!.projectId);
    await expect(page.locator("h1")).toHaveText("كشوف الحساب والمتابعة");
    const refresh = page.getByRole("button", { name: "تحديث", exact: true });
    await expect(refresh).toBeVisible();
    const refreshed = page.waitForResponse(r => r.url().includes("/statements?") && r.url().includes("refresh=true"));
    await refresh.click();
    expect((await refreshed).ok()).toBeTruthy();
    const statementTable = page.getByRole("table", { name: "كشوف الحساب والمتابعة" });
    const sourceAction = statementTable.getByRole("button", { name: "عرض المصادر", exact: true }).first();
    await expect(sourceAction).toBeVisible();
    const sourceResponse = page.waitForResponse(response => response.request().method() === "GET" && response.url().includes("/statement-sources?"));
    await sourceAction.click();
    expect((await sourceResponse).ok()).toBeTruthy();
    await expect(page.getByRole("dialog", { name: "سجلات مصادر الكشف" })).toBeVisible();
    await expect(page.getByRole("table", { name: "سجلات مصادر الكشف" })).toBeVisible();
    await screenshot(page, "02-statement-sources-ar.png");
    await page.getByRole("button", { name: "إغلاق النافذة" }).click();
    await screenshot(page, "02-statement-ar.png");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.locator("h1")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBeTruthy();
    const statementTableWidth = await statementTable.evaluate(table => table.getBoundingClientRect().width);
    const statementCellTextFlow = await statementTable.locator("tbody td").first().evaluate(cell => getComputedStyle(cell).whiteSpace);
    expect(statementTableWidth).toBeGreaterThanOrEqual(760);
    expect(statementCellTextFlow).toBe("nowrap");
    await screenshot(page, "03-statement-mobile-ar.png");
  });

  test("scoped statement filters reconcile and print the authorized report", async ({ page }) => {
    await login(page, "en");
    const projectResponse = await page.request.get(api + "/references/projects");
    expect(projectResponse.ok(), await projectResponse.text()).toBeTruthy();
    const projects = await projectResponse.json() as Array<{ id: string; code: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const siteResponse = await page.request.get(api + "/sites");
    expect(siteResponse.ok(), await siteResponse.text()).toBeTruthy();
    const sites = await siteResponse.json() as Array<{ id: string; projectId: string; displayName: string }>;
    const site = sites.find(item => item.projectId === project!.id);
    expect(site).toBeTruthy();
    const contractsResponse = await page.request.get(api + "/references/contracts?projectId=" + project!.id);
    expect(contractsResponse.ok(), await contractsResponse.text()).toBeTruthy();
    const contracts = await contractsResponse.json() as Array<{ id: string }>;
    const contract = contracts[0];
    expect(contract).toBeTruthy();
    const contractResponse = await page.request.get(api + "/contracts/" + contract!.id);
    expect(contractResponse.ok(), await contractResponse.text()).toBeTruthy();
    const contractDetails = await contractResponse.json() as { details?: { partyId?: string } };
    expect(contractDetails.details?.partyId).toBeTruthy();
    const params = new URLSearchParams({ projectId: project!.id, siteId: site!.id, contractId: contract!.id,
      partyId: contractDetails.details!.partyId!, fromDate: "2026-01-01", toDate: "2026-12-31", currencyCode: "EGP", state: "Certified" });
    const scoped = await page.request.get(api + "/statements?" + params.toString());
    expect(scoped.ok(), await scoped.text()).toBeTruthy();
    const statement = await scoped.json() as { coverage: string; issues: string[]; values: Array<{ currencyCode?: string | null }>; categoryCoverage?: Array<{ category: string; status: string }> };
    expect(["Complete", "Partial"]).toContain(statement.coverage);
    expect(statement.values.every(value => value.currencyCode == null || value.currencyCode === "EGP")).toBe(true);
    expect(statement.categoryCoverage?.map(item => item.category)).toEqual(expect.arrayContaining(["projectCosts", "customerInvoices", "supplierInvoices", "inventory"]));
    params.set("search", project!.code);
    const portfolioResponse = await page.request.get(api + "/portfolio?" + params.toString());
    expect(portfolioResponse.ok(), await portfolioResponse.text()).toBeTruthy();
    const portfolio = await portfolioResponse.json() as { items: Array<{ projectId: string; statementValues: Array<{ kind: string; category: string; currencyCode?: string | null; amount: number; sourceCount: number }> }> };
    const portfolioProject = portfolio.items.find(item => item.projectId === project!.id);
    expect(portfolioProject).toBeTruthy();
    expect(portfolioProject!.statementValues).toEqual(statement.values);
    await page.goto("/construction/statements?" + params.toString());
    await expect(page.getByRole("heading", { name: "Statements and follow-up", exact: true })).toBeVisible();
    await expect(page.getByRole("combobox", { name: "Site", exact: true })).toHaveValue(site!.displayName);
    await expect(page.getByRole("combobox", { name: "Contract", exact: true })).toBeVisible();
    await expect(page.getByRole("combobox", { name: "Counterparty", exact: true })).toBeVisible();
    await expect(page.getByPlaceholder("2026-01-01").nth(0)).toHaveValue("2026-01-01");
    await expect(page.getByPlaceholder("2026-01-01").nth(1)).toHaveValue("2026-12-31");
    await expect(page.getByRole("textbox").nth(2)).toHaveValue("EGP");
    await expect(page.getByRole("button", { name: "Certified Construction record status", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Print this statement", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Export this page", exact: true })).toBeVisible();
    const statementDownload = page.waitForEvent("download");
    await page.getByRole("button", { name: "Export this page", exact: true }).click();
    expect((await statementDownload).suggestedFilename()).toBe("construction-statement.csv");
    await screenshot(page, "w3-scoped-statement-en.png");
    await login(page, "ar");
    await page.goto("/construction/statements?" + params.toString());
    await expect(page.getByRole("combobox", { name: "الموقع", exact: true })).toHaveValue(site!.displayName);
    await expect(page.getByRole("combobox", { name: "العقد", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "معتمد حالة سجل المقاولات", exact: true })).toBeVisible();
    await expect(page.getByPlaceholder("2026-01-01").nth(0)).toHaveValue("2026-01-01");
    await screenshot(page, "w3-scoped-statement-ar.png");
  });

  test("English site creation and completion persist", async ({ page }) => {
    await login(page, "en");
    await page.goto("/construction/sites/new");
    await expect(page.locator("h1")).toHaveText("Add Site", { timeout: 30_000 });
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projectChoices = await projectsResponse.json() as Array<{ id: string; code: string; name: string }>;
    const chosenProject = projectChoices.find(item => item.code === "PRJ-C01");
    expect(chosenProject).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const name = "Construction acceptance " + suffix;
    await page.getByLabel("Name", { exact: true }).fill(name);
    await page.getByLabel("Site code", { exact: true }).fill("E2E-" + suffix);
    await page.getByRole("button", { name: /Select an option.*Project/ }).click();
    const projectOption = page.getByRole("option").filter({ hasText: chosenProject!.name }).first();
    await expect(projectOption).toBeVisible();
    await projectOption.click();
    await screenshot(page, "04-site-editor-en.png");
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await expect(page.locator("h1")).toHaveText(name);
    const id = new URL(page.url()).pathname.split("/").pop();
    expect(id).toBeTruthy();

    const siteBefore = await page.request.get(api + "/sites/" + id);
    expect(siteBefore.ok()).toBeTruthy();
    const projectId = (await siteBefore.json()).projectId as string;
    expect(projectId).toBeTruthy();
    await page.getByRole("link", { name: "Record site expense", exact: true }).click();
    await expect(page).toHaveURL(/\/expenses\/self-service\?/);
    const expenseDialog = page.getByRole("dialog");
    await expect(expenseDialog.getByText("Expense context: " + name, { exact: true })).toBeVisible();
    await expenseDialog.getByLabel("Merchant or Provider Name", { exact: true }).fill("Site handover materials");
    await expenseDialog.getByLabel("Amount", { exact: true }).fill("120.00");
    await screenshot(page, "06-site-expense-context-en.png");
    const createdExpenseResponse = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().includes("/api/v1/expenses/my/expenses"));
    const siteLinkResponse = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().includes("/expense-links"));
    await expenseDialog.getByRole("button", { name: "Record Expense", exact: true }).click();
    const expenseResponse = await createdExpenseResponse;
    expect((await siteLinkResponse).status()).toBe(201);
    expect(expenseResponse.ok()).toBeTruthy();
    const createdExpense = await expenseResponse.json() as { id: string; projectId?: string | null };
    expect(createdExpense.projectId).toBe(projectId);
    const myExpenses = await page.request.get("/api/v1/expenses/my/expenses?legalEntityId=" + entityId);
    expect(myExpenses.ok()).toBeTruthy();
    const expenseRows = await myExpenses.json() as { items: Array<{ id: string; projectId?: string | null }> };
    expect(expenseRows.items.filter(item => item.id === createdExpense.id && item.projectId === projectId)).toHaveLength(1);
    const linkUrl = api + "/sites/" + id + "/expense-links";
    const linksBeforeReload = await page.request.get(linkUrl);
    expect(linksBeforeReload.ok()).toBeTruthy();
    expect(await linksBeforeReload.json()).toEqual([expect.objectContaining({
      siteId: id, projectId, expenseId: createdExpense.id, merchantName: "Site handover materials", amount: 120, currencyCode: "EGP"
    })]);
    const replayCsrf = await page.request.get("/api/v1/auth/csrf");
    const { token: replayCsrfToken } = await replayCsrf.json() as { token: string };
    const replay = await page.request.post(linkUrl, {
      data: { expenseId: createdExpense.id, idempotencyKey: "construction-expense-" + createdExpense.id },
      headers: { "X-CSRF-TOKEN": replayCsrfToken }
    });
    expect(replay.ok(), await replay.text()).toBeTruthy();
    expect(await (await page.request.get(linkUrl)).json()).toHaveLength(1);

    await page.goto("/construction/sites/" + id);
    await expect(page.getByRole("heading", { name: "Expenses recorded for this site", exact: true })).toBeVisible();
    await expect(page.getByRole("row").filter({ hasText: "Site handover materials" })).toBeVisible({ timeout: 30_000 });
    await page.getByRole("button", { name: "Complete", exact: true }).click();
    const handoverDialog = page.getByRole("dialog");
    await handoverDialog.getByLabel("Handover date", { exact: true }).fill(new Date().toISOString().slice(0, 10));
    await handoverDialog.getByRole("textbox", { name: "Handed-over scope", exact: true }).fill("Completed foundation and structural work");
    await handoverDialog.getByLabel("Recipient", { exact: true }).fill("Client site representative");
    await handoverDialog.getByRole("textbox", { name: "Unresolved items", exact: true }).fill("Final paint inspection");
    await handoverDialog.getByRole("textbox", { name: "Outstanding contractual obligations", exact: true }).fill("Retention release remains subject to contract");
    await handoverDialog.getByLabel("Handover documents", { exact: true }).setInputFiles({
      name: "handover-record.txt", mimeType: "text/plain", buffer: Buffer.from("Synthetic development handover evidence")
    });
    await handoverDialog.getByRole("button", { name: "Complete", exact: true }).click();
    await expect(page.getByText("Completed", { exact: true })).toBeVisible();
    await expect(page.locator("dd").filter({ hasText: "Retention release remains subject to contract" })).toBeVisible();
    await expect(page.locator("dd").filter({ hasText: "Final paint inspection" })).toBeVisible();
    await expect(page.getByText("Owner financial obligations", { exact: true })).toBeVisible();
    await expect(page.getByText("Complete", { exact: true })).toBeVisible();
    await expect(page.getByText("No linked owner invoice balance was found for this site.", { exact: true })).toBeVisible();
    await page.locator("dd").filter({ hasText: "No linked owner invoice balance was found for this site." }).scrollIntoViewIfNeeded();
    await screenshot(page, "17-site-retention-obligation-visible-en.png");
    await expect(page.getByRole("link", { name: "Record site expense", exact: true })).toHaveCount(0);
    const saved = await page.request.get(api + "/sites/" + id);
    expect(saved.ok()).toBeTruthy();
    const savedSite = await saved.json() as { state: string; handover?: { handedOverOn: string; recipient: string; workScope: string; evidenceFileRefs: string[]; unresolvedItems: string[]; outstandingContractualObligations: string[]; financialObligations?: unknown[]; financialObligationCoverage?: string } };
    expect(savedSite.state).toBe("Completed");
    expect(savedSite.handover?.recipient).toBe("Client site representative");
    expect(savedSite.handover?.workScope).toBe("Completed foundation and structural work");
    expect(savedSite.handover?.evidenceFileRefs).toHaveLength(1);
    expect(savedSite.handover?.unresolvedItems).toContain("Final paint inspection");
    expect(savedSite.handover?.outstandingContractualObligations).toContain("Retention release remains subject to contract");
    expect(savedSite.handover?.financialObligationCoverage).toBe("Complete");
    expect(savedSite.handover?.financialObligations).toEqual([]);
    const evidenceDownload = await page.request.get(api + "/sites/" + id + "/handover-evidence/" + savedSite.handover!.evidenceFileRefs[0] + "/download");
    expect(evidenceDownload.ok()).toBeTruthy();
    expect(await evidenceDownload.text()).toContain("Synthetic development handover evidence");
    await page.getByRole("button", { name: "Correct handover details", exact: true }).click();
    const correctionDialog = page.getByRole("dialog");
    await correctionDialog.getByRole("textbox", { name: "Reason", exact: true }).fill("Clarified scope after joint inspection");
    await correctionDialog.getByRole("textbox", { name: "Handed-over scope", exact: true }).fill("Completed foundation, structural work and stair core");
    await correctionDialog.getByRole("textbox", { name: "Unresolved items", exact: true }).fill("Final paint inspection\nAs-built drawings pending");
    const correctionResponse = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().includes("/actions/correct-handover"));
    await correctionDialog.getByRole("button", { name: "Correct handover details", exact: true }).click();
    expect((await correctionResponse).ok()).toBeTruthy();
    await expect(correctionDialog).toBeHidden();
    const corrected = await page.request.get(api + "/sites/" + id);
    expect(corrected.ok()).toBeTruthy();
    const correctedSite = await corrected.json() as { state: string; handover?: { revision: number; workScope: string; evidenceFileRefs: string[]; unresolvedItems: string[]; correctionReason?: string; commercialRetentionSources?: Array<{ outstandingAmount: number }> } };
    expect(correctedSite.state).toBe("Completed");
    expect(correctedSite.handover?.revision).toBe(2);
    expect(correctedSite.handover?.workScope).toBe("Completed foundation, structural work and stair core");
    expect(correctedSite.handover?.evidenceFileRefs).toEqual(savedSite.handover!.evidenceFileRefs);
    expect(correctedSite.handover?.unresolvedItems).toContain("As-built drawings pending");
    expect(correctedSite.handover?.correctionReason).toBe("Clarified scope after joint inspection");
    expect(correctedSite.handover?.commercialRetentionSources).toEqual([]);
    await screenshot(page, "05-site-completed-en.png");

    const secondName = "Construction acceptance second " + suffix;
    const secondCsrf = await page.request.get("/api/v1/auth/csrf");
    const { token: secondCsrfToken } = await secondCsrf.json() as { token: string };
    const secondSiteResponse = await page.request.post(api + "/sites", {
      data: { projectId, siteCode: "E2B-" + suffix, displayName: secondName },
      headers: { "X-CSRF-TOKEN": secondCsrfToken, "Idempotency-Key": "construction-second-site-" + suffix }
    });
    expect(secondSiteResponse.status()).toBe(201);
    const createdSecondSite = await secondSiteResponse.json() as { id: string };
    const secondId = createdSecondSite.id;
    await page.goto("/construction/sites/" + secondId);
    await expect(page.locator("h1")).toHaveText(secondName);
    const secondSite = await page.request.get(api + "/sites/" + secondId);
    expect(secondSite.ok()).toBeTruthy();
    expect((await secondSite.json()).projectId).toBe(projectId);
    await page.getByRole("link", { name: "Record site expense", exact: true }).click();
    const secondDialog = page.getByRole("dialog");
    await secondDialog.getByLabel("Merchant or Provider Name", { exact: true }).fill("Separate site expense");
    await secondDialog.getByLabel("Amount", { exact: true }).fill("80.00");
    const secondCreatedResponse = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().includes("/api/v1/expenses/my/expenses"));
    const secondSiteLinkResponse = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().includes("/expense-links"));
    await secondDialog.getByRole("button", { name: "Record Expense", exact: true }).click();
    const secondExpense = await (await secondCreatedResponse).json() as { id: string; projectId?: string | null };
    expect((await secondSiteLinkResponse).status()).toBe(201);
    expect(secondExpense.projectId).toBe(projectId);
    const firstSiteLinks = await page.request.get(linkUrl);
    const secondSiteLinks = await page.request.get(api + "/sites/" + secondId + "/expense-links");
    expect(await firstSiteLinks.json()).toEqual([expect.objectContaining({ expenseId: createdExpense.id, siteId: id })]);
    expect(await secondSiteLinks.json()).toEqual([expect.objectContaining({ expenseId: secondExpense.id, siteId: secondId })]);
    const refreshedStatement = await page.request.get(api + "/statements?projectId=" + projectId + "&refresh=true");
    expect(refreshedStatement.ok()).toBeTruthy();
    const statement = await refreshedStatement.json() as { siteExpenses?: Array<{ siteId: string; expenseId: string }>; values: Array<{ kind: string; category: string; amount: number; sourceCount: number; sourceModule: string }> };
    expect(statement.siteExpenses).toEqual(expect.arrayContaining([
      expect.objectContaining({ siteId: id, expenseId: createdExpense.id }),
      expect.objectContaining({ siteId: secondId, expenseId: secondExpense.id })
    ]));
    await page.goto("/construction/statements?projectId=" + projectId);
    await expect(page.getByRole("heading", { name: "Expenses recorded for this site", exact: true })).toBeVisible();
    const siteExpenseSection = page.getByRole("region", { name: "Expenses recorded for this site", exact: true });
    await expect(siteExpenseSection.getByRole("row").filter({ hasText: name }).filter({ hasText: "Site handover materials" })).toBeVisible();
    await expect(siteExpenseSection.getByRole("row").filter({ hasText: secondName }).filter({ hasText: "Separate site expense" })).toBeVisible();
    await page.reload();
    await page.goto("/construction/sites/" + secondId);
    await expect(page.getByRole("row").filter({ hasText: "Separate site expense" })).toBeVisible();
  });

  test("an owner creates a new internal project and its first construction site", async ({ page }) => {
    await login(page, "en");
    const suffix = Date.now().toString().slice(-8);
    const projectName = "New construction project " + suffix;
    await page.goto("/projects");
    await page.getByTestId("btn-new-project").click();
    const dialog = page.getByRole("dialog");
    await dialog.getByRole("textbox").first().fill(projectName);
    await dialog.getByRole("combobox").first().selectOption("InternalProject");
    const projectResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      new URL(response.url()).pathname === "/api/v1/projects/legal-entities/" + entityId);
    await dialog.getByTestId("btn-save-project").click();
    const createdProjectResponse = await projectResponse;
    expect(createdProjectResponse.status(), await createdProjectResponse.text()).toBe(201);
    const project = await createdProjectResponse.json() as { id: string; name: string };
    expect(project.name).toBe(projectName);

    await page.goto("/projects/" + project.id);
    const startProject = page.getByRole("button", { name: "Start / Activate", exact: true });
    await expect(startProject).toBeVisible();
    const activated = page.waitForResponse(response => response.request().method() === "POST" &&
      new URL(response.url()).pathname === "/api/v1/projects/" + project.id + "/state/Active");
    await startProject.click();
    expect((await activated).ok()).toBeTruthy();
    const activeProject = await page.request.get("/api/v1/projects/" + project.id);
    expect(activeProject.ok()).toBeTruthy();
    expect((await activeProject.json()).lifecycleState).toBe("Active");

    await page.goto("/construction/sites/new?projectId=" + project.id);
    await expect(page.locator("h1")).toHaveText("Add Site", { timeout: 30_000 });
    await expect(page.getByRole("combobox", { name: "Project*" })).toHaveValue(project.name);
    const siteName = "First site " + suffix;
    await page.getByLabel("Name", { exact: true }).fill(siteName);
    await page.getByLabel("Site code", { exact: true }).fill("FIRST-" + suffix);
    const siteResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/sites"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    expect((await siteResponse).status()).toBe(201);
    await expect(page.locator("h1")).toHaveText(siteName);
    const siteId = new URL(page.url()).pathname.split("/").pop();
    const createdSite = await page.request.get(api + "/sites/" + siteId);
    expect(createdSite.ok()).toBeTruthy();
    expect(await createdSite.json()).toMatchObject({ projectId: project.id, displayName: siteName });
    await screenshot(page, "19-new-project-first-construction-site-en.png");
  });

  test("site creation retries a lost response without creating a duplicate", async ({ page }) => {
    await login(page, "en");
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projects = await projectsResponse.json() as Array<{ id: string; code: string; name: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const name = "Lost response recovery " + suffix;
    const siteCode = "LR-" + suffix;
    await page.goto("/construction/sites/new?projectId=" + encodeURIComponent(project!.id));
    await page.getByLabel("Name", { exact: true }).fill(name);
    await page.getByLabel("Site code", { exact: true }).fill(siteCode);
    await expect(page.getByRole("combobox", { name: "Project*" })).toHaveValue(project!.name);

    let interruptedFirstResponse = false;
    let committedSiteId = "";
    await page.route("**/api/v1/construction/legal-entities/" + entityId + "/sites", async route => {
      if (route.request().method() === "POST" && !interruptedFirstResponse) {
        interruptedFirstResponse = true;
        const response = await route.fetch();
        expect(response.status()).toBe(201);
        committedSiteId = String((await response.json() as { id: string }).id);
        await route.abort("connectionreset");
        return;
      }
      await route.continue();
    });

    await page.getByRole("button", { name: "Save", exact: true }).click();
    await expect(page.getByRole("alert").filter({ hasText: "The operation could not be confirmed. Retry to check the result." })).toBeVisible();
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await expect(page.getByRole("heading", { name, exact: true })).toBeVisible();
    expect(interruptedFirstResponse).toBe(true);
    expect(committedSiteId).not.toBe("");
    expect(new URL(page.url()).pathname).toBe("/construction/sites/" + committedSiteId);

    const persisted = await page.request.get(api + "/sites");
    expect(persisted.ok()).toBeTruthy();
    const matches = (await persisted.json() as Array<{ id: string; projectId: string; siteCode: string; displayName: string }>)
      .filter(site => site.siteCode === siteCode || site.displayName === name);
    expect(matches).toHaveLength(1);
    expect(matches[0]).toMatchObject({ id: committedSiteId, projectId: project!.id, siteCode, displayName: name });
    await screenshot(page, "13-lost-response-replay-en.png");
  });

  test("a lost tender estimate is issued and cancelled without project cost or commitment", async ({ page }) => {
    await login(page, "en");
    const suffix = Date.now().toString().slice(-8);
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const project = (await projectsResponse.json() as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const customersResponse = await page.request.get(api + "/references/parties?role=Customer");
    const unitsResponse = await page.request.get(api + "/references/units?search=m3");
    expect(customersResponse.ok()).toBeTruthy();
    expect(unitsResponse.ok()).toBeTruthy();
    const customer = (await customersResponse.json() as Array<{ id: string; name: string }>)[0];
    const unit = (await unitsResponse.json() as Array<{ id: string; name: string }>)[0];
    expect(customer).toBeTruthy();
    expect(unit).toBeTruthy();

    await page.goto("/construction/estimates/new?projectId=" + project!.id);
    const estimateName = "Lost tender estimate " + suffix;
    await page.getByLabel("Name", { exact: true }).fill(estimateName);
    const customerPicker = page.getByRole("combobox", { name: /Counterparty/ });
    const searchedCustomer = page.waitForResponse(response => response.request().method() === "GET" &&
      new URL(response.url()).pathname.endsWith("/references/parties") &&
      new URL(response.url()).searchParams.get("search") === customer!.name);
    await customerPicker.fill(customer!.name);
    expect((await searchedCustomer).ok()).toBeTruthy();
    await customerPicker.press("ArrowDown");
    await page.getByRole("option").filter({ hasText: customer!.name }).first().click();
    await page.getByRole("textbox", { name: /Currency/ }).fill("EGP");
    const unitPicker = page.getByRole("combobox", { name: /Unit/ });
    const searchedUnit = page.waitForResponse(response => response.request().method() === "GET" &&
      new URL(response.url()).pathname.endsWith("/references/units") &&
      new URL(response.url()).searchParams.get("search") === unit!.name);
    await unitPicker.fill(unit!.name);
    expect((await searchedUnit).ok()).toBeTruthy();
    await unitPicker.press("ArrowDown");
    await page.getByRole("option").filter({ hasText: unit!.name }).first().click();
    await page.getByLabel("Description", { exact: true }).fill("Proposed excavation");
    await page.getByLabel("Quantity", { exact: true }).fill("10");
    for (const [label, value] of [["Material rate", "80"], ["Labor rate", "40"], ["Equipment rate", "10"],
      ["Subcontract rate", "20"], ["Overhead rate", "5"], ["Selling rate", "220"]] as const) {
      await page.getByLabel(label, { exact: true }).fill(value);
    }
    const createdEstimateResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/estimates"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const createdResponse = await createdEstimateResponse;
    expect(createdResponse.status(), await createdResponse.text()).toBe(201);
    const estimate = await createdResponse.json() as { id: string; projectId: string; state: string; details: { lines: Array<{ estimatedCost: number; sellingAmount: number }> } };
    expect(estimate).toMatchObject({ projectId: project!.id, state: "Draft" });
    expect(estimate.details.lines[0]).toMatchObject({ estimatedCost: 1550, sellingAmount: 2200 });
    await page.getByRole("button", { name: "Issue", exact: true }).click();
    const issueDialog = page.getByRole("dialog");
    const issuedResponse = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/actions/issue"));
    await issueDialog.getByRole("button", { name: "Issue", exact: true }).click();
    expect((await issuedResponse).ok()).toBeTruthy();
    await expect(page.getByText("Issued", { exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Cancel record", exact: true }).click();
    const cancelDialog = page.getByRole("dialog");
    await cancelDialog.getByRole("textbox", { name: "Reason", exact: true }).fill("Customer awarded the tender elsewhere");
    const cancelledResponse = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/actions/cancel"));
    await cancelDialog.getByRole("button", { name: "Cancel record", exact: true }).click();
    expect((await cancelledResponse).ok()).toBeTruthy();
    await expect(page.getByText("Cancelled", { exact: true })).toBeVisible();
    const cancelled = await page.request.get(api + "/estimates/" + estimate.id);
    expect(cancelled.ok()).toBeTruthy();
    expect((await cancelled.json()).state).toBe("Cancelled");
    await screenshot(page, "20-lost-tender-estimate-cancelled-en.png");
  });

  test("fee-only certificate selects exact eligible managed spend without posting finance", async ({ page }) => {
    test.setTimeout(150_000);
    await login(page, "en");
    async function csrfToken(): Promise<string> {
      const response = await page.request.get("/api/v1/auth/csrf");
      expect(response.ok()).toBeTruthy();
      return String((await response.json() as { token: string }).token);
    }
    async function createDocument(kind: "contracts" | "funding", body: object, key: string) {
      return page.request.post(api + "/" + kind, {
        data: body,
        headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": key }
      });
    }

    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const project = (await projectsResponse.json() as Array<{ id: string; code: string; name: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const partiesResponse = await page.request.get(api + "/references/parties?role=Customer");
    expect(partiesResponse.ok()).toBeTruthy();
    const customer = (await partiesResponse.json() as Array<{ id: string }>)[0];
    expect(customer).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const contractName = "Fee basis acceptance " + suffix;
    const date = new Date().toISOString().slice(0, 10);
    const contractResponse = await createDocument("contracts", {
      name: contractName,
      projectId: project!.id,
      details: { direction: "Customer", partyId: customer!.id, currencyCode: "EGP", effectiveOn: date, signedOn: date,
        lines: [{ description: "Management fee", basis: "FeeOnly", materialResponsibility: "NotApplicable", feePercent: 5 }] }
    }, "fee-basis-contract-" + suffix);
    expect(contractResponse.status(), await contractResponse.text()).toBe(201);
    const contract = await contractResponse.json() as { id: string; version: number; details: { lines: Array<{ id: string }> } };
    const agreementResponse = await page.request.post(api + "/contracts/" + contract.id + "/actions/agree", {
      data: { version: contract.version },
      headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": "fee-basis-agree-" + suffix }
    });
    expect(agreementResponse.ok(), await agreementResponse.text()).toBeTruthy();
    const activeContractsResponse = await page.request.get(api + "/references/contracts?projectId=" + encodeURIComponent(project!.id));
    expect(activeContractsResponse.ok()).toBeTruthy();
    expect((await activeContractsResponse.json() as Array<{ id: string; name: string }>).some(item => item.id === contract.id && item.name === contractName)).toBe(true);

    const expenseApi = "/api/v1/expenses/legal-entities/" + entityId;
    const categoryResponse = await page.request.post(expenseApi + "/categories", {
      data: { legalEntityId: entityId, code: "FEE-" + suffix, name: "Fee basis service " + suffix, requiresReceipt: false },
      headers: { "X-CSRF-TOKEN": await csrfToken() }
    });
    expect(categoryResponse.status(), await categoryResponse.text()).toBe(201);
    const category = await categoryResponse.json() as { id: string };
    const categoryVersionResponse = await page.request.post(expenseApi + "/categories/" + category.id + "/versions", {
      data: { requiresReceipt: false, effectiveFrom: date, effectiveTo: null },
      headers: { "X-CSRF-TOKEN": await csrfToken() }
    });
    expect(categoryVersionResponse.status(), await categoryVersionResponse.text()).toBe(201);
    const categoryVersion = await categoryVersionResponse.json() as { id: string };
    const categoryPublishResponse = await page.request.post(expenseApi + "/category-versions/" + categoryVersion.id + "/publish", {
      data: {}, headers: { "X-CSRF-TOKEN": await csrfToken() }
    });
    expect(categoryPublishResponse.ok(), await categoryPublishResponse.text()).toBeTruthy();
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "FEE-" + suffix, displayName: "Fee reversal source " + suffix },
      headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": "fee-reversal-site-" + suffix }
    });
    expect(siteResponse.status(), await siteResponse.text()).toBe(201);
    const site = await siteResponse.json() as { id: string };
    const factsUrl = api + "/references/project-cost-facts?projectId=" + encodeURIComponent(project!.id);
    const beforeFactsResponse = await page.request.get(factsUrl);
    expect(beforeFactsResponse.ok(), await beforeFactsResponse.text()).toBeTruthy();
    const beforeFactIds = new Set((await beforeFactsResponse.json() as Array<{ id: string }>).map(item => item.id));
    async function createExpensePurchase(label: string) {
      const key = "fee-owner-purchase-" + label + "-" + suffix;
      const response = await page.request.post(api + "/sites/" + site.id + "/cash-purchases", {
        data: { purchaseKind: "ServiceExpense", projectId: project!.id, categoryVersionId: categoryVersion.id,
          merchantName: "Verified fee basis service " + label + " " + suffix, expenseDate: date, amount: 10000,
          currencyCode: "EGP", paymentSource: "PettyCash", businessPurpose: "Owner-backed project fee basis",
          idempotencyKey: key },
        headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": key }
      });
      expect(response.status(), await response.text()).toBe(200);
      const purchase = await response.json() as { expenseId: string; state: string; amount: number; currencyCode: string };
      expect(purchase).toMatchObject({ state: "Finalized", amount: 10000, currencyCode: "EGP" });
      let fact: { id: string; name: string } | undefined;
      for (let attempt = 0; attempt < 40; attempt++) {
        const factsResponse = await page.request.get(factsUrl);
        expect(factsResponse.ok(), await factsResponse.text()).toBeTruthy();
        fact = (await factsResponse.json() as Array<{ id: string; name: string }>)
          .find(item => !beforeFactIds.has(item.id) && item.name.includes("ExpenseFinalizedV1") && item.name.includes("10000 EGP"));
        if (fact) break;
        await page.waitForTimeout(500);
      }
      expect(fact, "Owner expense did not reach the authorized Projects source picker").toBeTruthy();
      beforeFactIds.add(fact!.id);
      return { ...purchase, factId: fact!.id };
    }
    const firstOwnerPurchase = await createExpensePurchase("first");
    const remainingOwnerPurchase = await createExpensePurchase("remaining");
    const eligibleName = "Eligible owner expense " + suffix;
    const remainingName = "Remaining owner expense " + suffix;
    const eligibleResponse = await createDocument("funding", {
      name: eligibleName, projectId: project!.id, contractId: contract.id,
      details: { kind: "ManagedSpend", amount: 10000, currencyCode: "EGP", occurredOn: date, reference: firstOwnerPurchase.expenseId, projectCostFactId: firstOwnerPurchase.factId }
    }, "fee-basis-first-" + suffix);
    expect(eligibleResponse.status(), await eligibleResponse.text()).toBe(201);
    const eligible = await eligibleResponse.json() as { id: string };
    const remainingResponse = await createDocument("funding", {
      name: remainingName, projectId: project!.id, contractId: contract.id,
      details: { kind: "ManagedSpend", amount: 10000, currencyCode: "EGP", occurredOn: date, reference: remainingOwnerPurchase.expenseId, projectCostFactId: remainingOwnerPurchase.factId }
    }, "fee-basis-remaining-" + suffix);
    expect(remainingResponse.status(), await remainingResponse.text()).toBe(201);
    const remaining = await remainingResponse.json() as { id: string };

    await page.goto("/construction/certificates/new?projectId=" + encodeURIComponent(project!.id));
    await page.getByLabel("Name", { exact: true }).fill("Fee certificate " + suffix);
    const contractPicker = page.getByRole("combobox", { name: "Contract*" });
    const searchedContracts = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const url = new URL(response.url());
      return url.pathname.endsWith("/references/contracts") && url.searchParams.get("search") === contractName;
    });
    await contractPicker.fill(contractName);
    const searchedContractsResponse = await searchedContracts;
    expect(searchedContractsResponse.ok()).toBeTruthy();
    expect((await searchedContractsResponse.json() as Array<{ id: string }>).some(item => item.id === contract.id)).toBe(true);
    const contractLinesResponse = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const url = new URL(response.url());
      return url.pathname.endsWith("/references/contract-lines") && url.searchParams.get("contractId") === contract.id;
    });
    await contractPicker.press("ArrowDown");
    await page.getByRole("option", { name: new RegExp(contractName) }).click();
    const contractLines = await contractLinesResponse;
    expect(contractLines.ok()).toBeTruthy();
    expect((await contractLines.json() as Array<{ name: string }>).some(item => item.name === "Management fee")).toBe(true);
    const contractLinePicker = page.getByRole("combobox", { name: /Contract line/ });
    await contractLinePicker.click();
    await contractLinePicker.press("ArrowDown");
    await page.getByRole("option", { name: /^Management fee(?:\s|$)/ }).click();
    await expect(page.getByText("Eligible managed cost sources", { exact: true })).toBeVisible();
    const eligibleSource = page.getByRole("checkbox", { name: new RegExp(eligibleName) });
    const remainingSource = page.getByRole("checkbox", { name: new RegExp(remainingName) });
    await expect(eligibleSource).toBeVisible();
    await expect(remainingSource).toBeVisible();
    await expect(page.getByLabel("Requested quantity", { exact: true })).toHaveCount(0);
    await expect(page.getByLabel("Accepted quantity", { exact: true })).toHaveCount(0);
    await screenshot(page, "14-fee-basis-sources-en.png");
    await eligibleSource.focus();
    await eligibleSource.press("Space");
    await expect(eligibleSource).toBeChecked();
    await remainingSource.focus();
    await remainingSource.press("Space");
    await expect(remainingSource).toBeChecked();
    await page.getByLabel("Period start", { exact: true }).fill(date);
    await page.getByLabel("Period end", { exact: true }).fill(date);
    const saveResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      new URL(response.url()).pathname.endsWith("/certificates"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const savedCertificate = await saveResponse;
    expect(savedCertificate.status(), await savedCertificate.text()).toBe(201);
    await expect(page.getByRole("heading", { name: /Certificate/ })).toBeVisible();
    const createdCertificate = await savedCertificate.json() as { id: string };
    const certificateId = createdCertificate.id;
    await page.waitForURL(url => url.pathname.endsWith("/certificates/" + certificateId));
    const draftResponse = await page.request.get(api + "/certificates/" + certificateId);
    expect(draftResponse.ok(), `${draftResponse.status()} ${await draftResponse.text()}`).toBeTruthy();
    const draft = await draftResponse.json() as { version: number; state: string; details: { grossAmount: number; lines: Array<{ eligibleFundingIds?: string[] }> } };
    expect(draft.state).toBe("Draft");
    expect(draft.details.grossAmount).toBe(1000);
    expect(draft.details.lines[0]?.eligibleFundingIds).toEqual(expect.arrayContaining([eligible.id, remaining.id]));
    await page.getByRole("button", { name: "Certify", exact: true }).click();
    const certifyDialog = page.getByRole("dialog", { name: "Certify" });
    await certifyDialog.getByRole("button", { name: "Certify", exact: true }).click();
    await expect(page.getByText("Certified", { exact: true })).toBeVisible();
    const certifiedResponse = await page.request.get(api + "/certificates/" + certificateId);
    expect(certifiedResponse.ok()).toBeTruthy();
    const certified = await certifiedResponse.json() as { state: string; details: { grossAmount: number; ownerInvoiceId?: string | null } };
    expect(certified.state).toBe("Certified");
    expect(certified.details.grossAmount).toBe(1000);
    expect(certified.details.ownerInvoiceId ?? null).toBeNull();

    const expenseDetailResponse = await page.request.get(expenseApi + "/" + firstOwnerPurchase.expenseId);
    expect(expenseDetailResponse.ok(), await expenseDetailResponse.text()).toBeTruthy();
    const expenseDetail = await expenseDetailResponse.json() as { version: number; expenseState: string; accountingState: string };
    expect(expenseDetail).toMatchObject({ expenseState: "Finalized", accountingState: "Posted" });
    const noReverseEmail = "fin05-no-reverse-" + suffix + "@atlas.com";
    const noReverseRole = provisionW3Role(noReverseEmail, ["expenses.read"]);
    const browser = page.context().browser();
    expect(browser).toBeTruthy();
    const restrictedContext = await browser!.newContext({ baseURL: process.env.PLAYWRIGHT_BASE_URL });
    try {
      const restrictedPage = await restrictedContext.newPage();
      await login(restrictedPage, "en", noReverseEmail);
      const deniedReverse = await restrictedPage.request.post(expenseApi + "/" + remainingOwnerPurchase.expenseId + "/reverse", {
        data: { version: 1, reason: "Permission boundary acceptance" }, headers: { "X-CSRF-TOKEN": await getCsrfToken(restrictedPage) }
      });
      expect(deniedReverse.status()).toBe(403);
    } finally {
      await restrictedContext.close();
      removeW3Role(noReverseEmail, noReverseRole);
    }
    const reverseRequest = { version: expenseDetail.version, reason: "Owner confirmed the EGP 10,000 supplier cost reversal" };
    const reverseHeaders = { "X-CSRF-TOKEN": await csrfToken() };
    const reverseResponse = await page.request.post(expenseApi + "/" + firstOwnerPurchase.expenseId + "/reverse", {
      data: reverseRequest, headers: reverseHeaders
    });
    expect(reverseResponse.ok(), await reverseResponse.text()).toBeTruthy();
    const reversedExpense = await reverseResponse.json() as { id: string; version: number; expenseState: string; accountingState: string };
    expect(reversedExpense).toMatchObject({ id: firstOwnerPurchase.expenseId, expenseState: "Reversed", accountingState: "Reversed" });
    const replayResponse = await page.request.post(expenseApi + "/" + firstOwnerPurchase.expenseId + "/reverse", {
      data: { ...reverseRequest, version: reversedExpense.version }, headers: reverseHeaders
    });
    expect(replayResponse.ok(), await replayResponse.text()).toBeTruthy();
    expect((await replayResponse.json() as { id: string }).id).toBe(firstOwnerPurchase.expenseId);
    expect(executeAcceptanceAdminSql(`select count(*) from platform.outbox_message where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and causation_id='${firstOwnerPurchase.expenseId}' and message_type='ExpenseReversedV1';`)).toBe("1");
    let correctedSources: Array<{ id: string; name: string }> = [];
    for (let attempt = 0; attempt < 40; attempt++) {
      const response = await page.request.get(factsUrl);
      expect(response.ok(), await response.text()).toBeTruthy();
      correctedSources = await response.json() as Array<{ id: string; name: string }>;
      if (correctedSources.some(item => item.id === remainingOwnerPurchase.factId)
        && !correctedSources.some(item => item.id === firstOwnerPurchase.factId)) break;
      await page.waitForTimeout(500);
    }
    expect(correctedSources.some(item => item.id === remainingOwnerPurchase.factId)).toBeTruthy();
    expect(correctedSources.some(item => item.id === firstOwnerPurchase.factId)).toBeFalsy();

    await page.getByRole("button", { name: "Record correction", exact: true }).click();
    await expect(page).toHaveURL(new RegExp("/construction/certificates/" + certificateId + "/edit\\?action=correct"));
    await page.getByRole("textbox", { name: "Reason", exact: true }).fill("Projects confirmed the EGP 10,000 source reversal; reduce the eligible basis by that amount");
    const originalSource = page.getByRole("checkbox", { name: new RegExp(eligibleName) });
    await expect(originalSource).toBeVisible();
    const correctedSource = page.getByRole("checkbox", { name: new RegExp(remainingName) });
    await expect(correctedSource).toBeVisible();
    if (await originalSource.isChecked()) {
      await originalSource.focus();
      await originalSource.press("Space");
    }
    if (!(await correctedSource.isChecked())) {
      await correctedSource.focus();
      await correctedSource.press("Space");
    }
    await expect(originalSource).not.toBeChecked();
    await expect(correctedSource).toBeChecked();
    const correctionSaveResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      new URL(response.url()).pathname.endsWith("/certificates/" + certificateId + "/actions/correct"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const correctionSaved = await correctionSaveResponse;
    expect(correctionSaved.status(), await correctionSaved.text()).toBe(200);
    const correctionDraft = await correctionSaved.json() as { id: string; correctionOfId: string; details: { netAmount: number } };
    expect(correctionDraft.correctionOfId).toBe(certificateId);
    expect(correctionDraft.details.netAmount).toBe(500);
    await page.waitForURL(url => url.pathname.endsWith("/certificates/" + correctionDraft.id));
    await page.getByRole("button", { name: "Certify", exact: true }).click();
    const correctionConfirm = page.getByRole("dialog", { name: "Certify" });
    await correctionConfirm.getByRole("button", { name: "Certify", exact: true }).click();
    await expect(page.getByText("Certified", { exact: true })).toBeVisible();
    const correctedResponse = await page.request.get(api + "/certificates/" + correctionDraft.id);
    expect(correctedResponse.ok()).toBeTruthy();
    const correctedCertificate = await correctedResponse.json() as { correctionOfId: string; state: string; details: { netAmount: number } };
    expect(correctedCertificate).toMatchObject({ correctionOfId: certificateId, state: "Certified", details: { netAmount: 500 } });
    expect(correctedCertificate.details.netAmount - certified.details.grossAmount).toBe(-500);
    expect(correctedCertificate.details.ownerInvoiceId ?? null).toBeNull();
    await screenshot(page, "30-fee-correction-negative-500-en.png");
  });

  test("small contractor records an awarded subcontract and paper certificate without tender or portal", async ({ page }) => {
    test.setTimeout(90_000);
    await login(page, "en");
    const suffix = Date.now().toString().slice(-8);
    const today = new Date().toISOString().slice(0, 10);
    const projectResponse = await page.request.get(api + "/references/projects");
    expect(projectResponse.ok()).toBeTruthy();
    const project = (await projectResponse.json() as Array<{ id: string; code: string; name: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suppliersResponse = await page.request.get(api + "/references/parties?role=Supplier");
    expect(suppliersResponse.ok()).toBeTruthy();
    const supplier = (await suppliersResponse.json() as Array<{ id: string; name: string }>)[0];
    expect(supplier).toBeTruthy();

    const contractName = "Paper subcontract " + suffix;
    await page.goto("/construction/contracts/new?projectId=" + project!.id);
    await page.getByLabel("Name", { exact: true }).fill(contractName);
    await page.getByRole("button", { name: /Contract direction/ }).click();
    await page.getByRole("option", { name: "Subcontractor", exact: true }).click();
    const supplierPicker = page.getByRole("combobox", { name: /Counterparty/ });
    const supplierSearch = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const url = new URL(response.url());
      return url.pathname.endsWith("/references/parties") && url.searchParams.get("search") === supplier!.name;
    });
    await supplierPicker.fill(supplier!.name);
    const supplierResults = await supplierSearch;
    expect(supplierResults.ok(), await supplierResults.text()).toBeTruthy();
    await supplierPicker.press("ArrowDown");
    await page.getByRole("option").filter({ hasText: supplier!.name }).first().click();
    await page.getByLabel("Currency", { exact: true }).fill("EGP");
    await page.getByLabel("Reference", { exact: true }).fill("Signed paper subcontract " + suffix);
    await page.getByLabel("Signed date", { exact: true }).fill(today);
    await page.getByLabel("Effective date", { exact: true }).fill(today);
    await page.getByLabel("Description", { exact: true }).fill("Paper-certified foundation work");
    await page.getByRole("button", { name: /Pricing basis/ }).click();
    await page.getByRole("option", { name: "Fixed price", exact: true }).click();
    await page.getByLabel("Fixed amount", { exact: true }).fill("42000");
    const savedContractResponse = page.waitForResponse(response => response.request().method() === "POST" && new URL(response.url()).pathname.endsWith("/contracts"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const savedContract = await savedContractResponse;
    expect(savedContract.status(), await savedContract.text()).toBe(201);
    const contract = await savedContract.json() as { id: string; state: string };
    await page.waitForURL(url => url.pathname.endsWith("/contracts/" + contract.id));
    const agreementResponse = page.waitForResponse(response => response.request().method() === "POST" && response.url().includes("/actions/agree"));
    await page.getByRole("button", { name: "Record agreement", exact: true }).click();
    await page.getByRole("dialog", { name: "Record agreement" }).getByRole("button", { name: "Record agreement", exact: true }).click();
    expect((await agreementResponse).ok()).toBeTruthy();
    await expect(page.getByText("Active", { exact: true })).toBeVisible();

    await page.goto("/construction/certificates/new?projectId=" + project!.id);
    await page.getByLabel("Name", { exact: true }).fill("Paper certificate " + suffix);
    const contractPicker = page.getByRole("combobox", { name: "Contract*" });
    const contractSearch = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const url = new URL(response.url());
      return url.pathname.endsWith("/references/contracts") && url.searchParams.get("search") === contractName;
    });
    await contractPicker.fill(contractName);
    expect((await contractSearch).ok()).toBeTruthy();
    await contractPicker.press("ArrowDown");
    await page.getByRole("option").filter({ hasText: contractName }).first().click();
    const linePicker = page.getByRole("combobox", { name: /Contract line/ });
    await linePicker.click();
    await linePicker.press("ArrowDown");
    await page.getByRole("option").filter({ hasText: "Paper-certified foundation work" }).first().click();
    await page.getByLabel("Requested amount", { exact: true }).fill("12000");
    await page.getByLabel("Accepted amount", { exact: true }).fill("12000");
    await page.getByLabel("External certificate reference", { exact: true }).fill("Paper certificate " + suffix);
    await page.getByLabel("Evidence reference", { exact: true }).fill("Original paper certificate reviewed by the owner");
    await page.getByLabel("Period start", { exact: true }).fill(today);
    await page.getByLabel("Period end", { exact: true }).fill(today);
    const certificateResponse = page.waitForResponse(response => response.request().method() === "POST" && new URL(response.url()).pathname.endsWith("/certificates"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const savedCertificate = await certificateResponse;
    expect(savedCertificate.status(), await savedCertificate.text()).toBe(201);
    const certificate = await savedCertificate.json() as { id: string; details: { grossAmount: number; externalReference?: string | null } };
    expect(certificate.details.grossAmount).toBe(12000);
    expect(certificate.details.externalReference).toBe("Paper certificate " + suffix);
    const contractDetail = await page.request.get(api + "/contracts/" + contract.id);
    expect(contractDetail.ok()).toBeTruthy();
    expect((await contractDetail.json()).details.reference).toBe("Signed paper subcontract " + suffix);
    await page.waitForURL(url => url.pathname.endsWith("/certificates/" + certificate.id));
    await page.getByRole("button", { name: "Certify", exact: true }).click();
    const certifyDialog = page.getByRole("dialog", { name: "Certify" });
    const certifyResponse = page.waitForResponse(response => response.request().method() === "POST" && response.url().includes("/actions/certify"));
    await certifyDialog.getByRole("button", { name: "Certify", exact: true }).click();
    const certifiedResponse = await certifyResponse;
    expect(certifiedResponse.ok(), await certifiedResponse.text()).toBeTruthy();
    await expect(page.getByText("Certified", { exact: true })).toBeVisible();
    await expect(page.getByText("EGP 12,000.00", { exact: false }).first()).toBeVisible();
    await screenshot(page, "18-small-subcontract-paper-certificate-en.png");
  });

  test("measured excavation preserves self and subcontract quantities and independent certificate rates", async ({ page }) => {
    test.setTimeout(120_000);
    await login(page, "en");
    const csrfToken = async () => String((await (await page.request.get("/api/v1/auth/csrf")).json() as { token: string }).token);
    const suffix = Date.now().toString().slice(-8);
    const today = new Date().toISOString().slice(0, 10);
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const project = (await projectsResponse.json() as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const sitesResponse = await page.request.get(api + "/sites");
    expect(sitesResponse.ok()).toBeTruthy();
    const site = ((await sitesResponse.json()) as Array<{ id: string; projectId: string; displayName: string }>).find(item => item.projectId === project!.id);
    expect(site).toBeTruthy();
    const customersResponse = await page.request.get(api + "/references/parties?role=Customer");
    const suppliersResponse = await page.request.get(api + "/references/parties?role=Supplier");
    const unitsResponse = await page.request.get(api + "/references/units?search=m3");
    expect(customersResponse.ok()).toBeTruthy();
    expect(suppliersResponse.ok()).toBeTruthy();
    expect(unitsResponse.ok()).toBeTruthy();
    const customer = (await customersResponse.json() as Array<{ id: string }>)[0];
    const supplier = (await suppliersResponse.json() as Array<{ id: string }>)[0];
    const cubicUnit = (await unitsResponse.json() as Array<{ id: string; name: string }>)[0];
    expect(customer).toBeTruthy();
    expect(supplier).toBeTruthy();
    expect(cubicUnit).toBeTruthy();
    async function createDocument(kind: "contracts" | "work-packages", body: object, key: string) {
      return page.request.post(api + "/" + kind, {
        data: body,
        headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": key }
      });
    }
    async function createContract(direction: "Customer" | "Subcontract", name: string, rate: number, quantity: number) {
      const response = await createDocument("contracts", {
        name, projectId: project!.id,
        details: { direction, partyId: direction === "Customer" ? customer!.id : supplier!.id, currencyCode: "EGP",
          effectiveOn: today, signedOn: today,
          lines: [{ description: "Excavation", basis: "UnitRate", materialResponsibility: "Company", unitId: cubicUnit!.id, quantity, rate }] }
      }, "measured-contract-" + name);
      expect(response.status(), await response.text()).toBe(201);
      const draft = await response.json() as { id: string; version: number; details: { lines: Array<{ id: string }> } };
      const agreed = await page.request.post(api + "/contracts/" + draft.id + "/actions/agree", {
        data: { version: draft.version },
        headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": "measured-agree-" + name }
      });
      expect(agreed.ok(), await agreed.text()).toBeTruthy();
      return { id: draft.id, lineId: draft.details.lines[0]!.id, name };
    }
    const main = await createContract("Customer", "Main excavation " + suffix, 200, 1000);
    const subcontractA = await createContract("Subcontract", "Excavation subcontract A " + suffix, 130, 350);
    const subcontractB = await createContract("Subcontract", "Excavation subcontract B " + suffix, 145, 250);
    const workPackages = [
      { name: "Self excavation " + suffix, quantity: 400, subcontract: null },
      { name: "Subcontract excavation A " + suffix, quantity: 350, subcontract: subcontractA },
      { name: "Subcontract excavation B " + suffix, quantity: 250, subcontract: subcontractB }
    ];
    for (const item of workPackages) {
      const details = item.subcontract
        ? { contractLineId: main.lineId, assignment: "Subcontract", subcontractId: item.subcontract.id, subcontractLineId: item.subcontract.lineId, quantity: item.quantity }
        : { contractLineId: main.lineId, assignment: "Self", quantity: item.quantity };
      const response = await createDocument("work-packages", {
        name: item.name, projectId: project!.id, siteId: site!.id, contractId: main.id, details
      }, "measured-package-" + suffix + "-" + item.quantity);
      expect(response.status(), await response.text()).toBe(201);
      const created = await response.json() as { projectId: string; siteId: string; details: { quantity: number; assignment: string } };
      expect(created).toMatchObject({ projectId: project!.id, siteId: site!.id });
      expect(created.details).toMatchObject({ quantity: item.quantity, assignment: item.subcontract ? "Subcontract" : "Self" });
    }
    const activityIds: string[] = [];
    for (const item of workPackages) {
      const workPackageResponse = await page.request.get(api + "/references/work-packages?projectId=" + project!.id + "&siteId=" + site!.id + "&search=" + encodeURIComponent(item.name));
      expect(workPackageResponse.ok()).toBeTruthy();
      const workPackage = (await workPackageResponse.json() as Array<{ id: string; name: string }>).find(entry => entry.name === item.name);
      expect(workPackage).toBeTruthy();
      await page.goto("/construction/activities/new?projectId=" + project!.id + "&siteId=" + site!.id);
      await page.getByLabel("Name", { exact: true }).fill("Measured excavation " + item.quantity + " " + suffix);
      const workPackagePicker = page.getByRole("combobox", { name: /Work package/ });
      const searchedWorkPackages = page.waitForResponse(response => {
        if (response.request().method() !== "GET") return false;
        const url = new URL(response.url());
        return url.pathname.endsWith("/references/work-packages") && url.searchParams.get("search") === item.name;
      });
      await workPackagePicker.fill(item.name);
      const workPackageOptions = await searchedWorkPackages;
      expect(workPackageOptions.ok(), await workPackageOptions.text()).toBeTruthy();
      await workPackagePicker.press("ArrowDown");
      await page.getByRole("option").filter({ hasText: item.name }).first().click();
      await page.getByRole("button", { name: /Type/ }).click();
      await page.getByRole("option", { name: "Work measurement", exact: true }).click();
      await page.getByRole("textbox", { name: /Date/ }).fill(today);
      await page.getByRole("textbox", { name: /Quantity/ }).fill(String(item.quantity));
      const unitPicker = page.getByRole("combobox", { name: "Unit", exact: true });
      await unitPicker.fill(cubicUnit!.name);
      await page.getByRole("option").filter({ hasText: cubicUnit!.name }).first().click();
      const activityResponse = page.waitForResponse(response => response.request().method() === "POST" &&
        response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/activities"), { timeout: 10_000 });
      await page.getByRole("button", { name: "Save", exact: true }).click();
      const saved = await activityResponse;
      expect(saved.status(), await saved.text()).toBe(201);
      const activity = await saved.json() as { id: string; projectId: string; siteId: string; details: { quantity: number; kind: string } };
      expect(activity).toMatchObject({ projectId: project!.id, siteId: site!.id, details: { quantity: item.quantity, kind: "Measurement" } });
      activityIds.push(activity.id);
    }
    const activityListResponse = await page.request.get(api + "/activities?page=1&pageSize=100");
    expect(activityListResponse.ok()).toBeTruthy();
    const activityList = await activityListResponse.json() as { items: Array<{ id: string; details: { quantity: number } }> };
    expect(activityList.items.filter(item => activityIds.includes(item.id)).map(item => item.details.quantity).sort((a, b) => a - b)).toEqual([250, 350, 400]);
    async function certify(contract: { id: string; lineId: string; name: string }, accepted: number, rate: number) {
      const name = "Excavation certificate " + accepted + " " + suffix;
      await page.goto("/construction/certificates/new?projectId=" + project!.id);
      await page.getByLabel("Name", { exact: true }).fill(name);
      const contractPicker = page.getByRole("combobox", { name: "Contract*" });
      const searchedContract = page.waitForResponse(response => {
        if (response.request().method() !== "GET") return false;
        const url = new URL(response.url());
        return url.pathname.endsWith("/references/contracts") && url.searchParams.get("search") === contract.name;
      });
      await contractPicker.fill(contract.name);
      const contractOptions = await searchedContract;
      expect(contractOptions.ok(), await contractOptions.text()).toBeTruthy();
      const searchedLine = page.waitForResponse(response => {
        if (response.request().method() !== "GET") return false;
        const url = new URL(response.url());
        return url.pathname.endsWith("/references/contract-lines") && url.searchParams.get("contractId") === contract.id;
      });
      await contractPicker.press("ArrowDown");
      await page.getByRole("option").filter({ hasText: contract.name }).first().click();
      const linePicker = page.getByRole("combobox", { name: /Contract line/ });
      const lineOptions = await searchedLine;
      expect(lineOptions.ok(), await lineOptions.text()).toBeTruthy();
      await linePicker.click();
      await linePicker.press("ArrowDown");
      await page.getByRole("option").filter({ hasText: "Excavation" }).first().click();
      await page.getByRole("textbox", { name: /Requested quantity/ }).fill(String(accepted));
      await page.getByRole("textbox", { name: /Accepted quantity/ }).fill(String(accepted));
      await page.getByLabel("Period start", { exact: true }).fill(today);
      await page.getByLabel("Period end", { exact: true }).fill(today);
      const responsePromise = page.waitForResponse(response => response.request().method() === "POST" && new URL(response.url()).pathname.endsWith("/certificates"));
      await page.getByRole("button", { name: "Save", exact: true }).click();
      const response = await responsePromise;
      expect(response.status(), await response.text()).toBe(201);
      const certificate = await response.json() as { id: string; details: { grossAmount: number } };
      await page.waitForURL(url => url.pathname.endsWith("/certificates/" + certificate.id));
      expect(certificate.details.grossAmount).toBe(accepted * rate);
      await page.getByRole("button", { name: "Certify", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: "Certify" });
      await dialog.getByRole("button", { name: "Certify", exact: true }).click();
      await expect(page.getByText("Certified", { exact: true })).toBeVisible();
      const formattedAmount = (accepted * rate).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
      await expect(page.getByText("EGP " + formattedAmount, { exact: false }).first()).toBeVisible();
      return certificate.details.grossAmount;
    }
    const upstream = await certify(main, 350, 200);
    const downstreamA = await certify(subcontractA, 200, 130);
    const downstreamB = await certify(subcontractB, 100, 145);
    expect(upstream).toBe(70_000);
    expect(downstreamA + downstreamB).toBe(40_500);
    await screenshot(page, "15-measured-work-independent-rates-en.png");
  });

  test("site-scoped work package picker keeps project contracts visible and warns on excess quantity", async ({ page }) => {
    await login(page, "en");
    const suffix = Date.now().toString().slice(-8);
    const today = new Date().toISOString().slice(0, 10);
    const projects = await page.request.get(api + "/references/projects");
    const project = ((await projects.json()) as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const sitesResponse = await page.request.get(api + "/sites");
    const site = ((await sitesResponse.json()) as Array<{ id: string; projectId: string; displayName: string }>).find(item => item.projectId === project!.id);
    expect(site).toBeTruthy();
    const customersResponse = await page.request.get(api + "/references/parties?role=Customer");
    const customer = (await customersResponse.json() as Array<{ id: string }>)[0];
    const unitsResponse = await page.request.get(api + "/references/units?search=m3");
    const unit = (await unitsResponse.json() as Array<{ id: string }>)[0];
    expect(customer).toBeTruthy();
    expect(unit).toBeTruthy();
    const csrf = String((await (await page.request.get("/api/v1/auth/csrf")).json() as { token: string }).token);
    const contractName = "UX04 capacity " + suffix;
    const contractResponse = await page.request.post(api + "/contracts", {
      data: { name: contractName, projectId: project!.id,
        details: { direction: "Customer", partyId: customer!.id, currencyCode: "EGP", effectiveOn: today, signedOn: today,
          lines: [{ description: "UX04 capacity work", basis: "UnitRate", materialResponsibility: "Company", unitId: unit!.id, quantity: 10, rate: 100 }] } },
      headers: { "X-CSRF-TOKEN": csrf, "Idempotency-Key": "ux04-contract-" + suffix }
    });
    expect(contractResponse.status(), await contractResponse.text()).toBe(201);
    const contract = await contractResponse.json() as { id: string; version: number; details: { lines: Array<{ id: string }> } };
    const agreed = await page.request.post(api + "/contracts/" + contract.id + "/actions/agree", {
      data: { version: contract.version }, headers: { "X-CSRF-TOKEN": csrf, "Idempotency-Key": "ux04-agree-" + suffix }
    });
    expect(agreed.ok(), await agreed.text()).toBeTruthy();
    const existingAssignment = await page.request.post(api + "/work-packages", {
      data: { name: "UX04 existing allocation " + suffix, projectId: project!.id, siteId: site!.id, contractId: contract.id,
        details: { contractLineId: contract.details.lines[0]!.id, assignment: "Self", quantity: 8 } },
      headers: { "X-CSRF-TOKEN": csrf, "Idempotency-Key": "ux04-assignment-" + suffix }
    });
    expect(existingAssignment.status(), await existingAssignment.text()).toBe(201);

    await page.goto("/construction/work-packages/new?projectId=" + project!.id + "&siteId=" + site!.id);
    await expect(page.getByRole("combobox", { name: "Site*" })).toHaveValue(site!.displayName);
    await page.getByLabel("Name", { exact: true }).fill("UX04 proposed allocation " + suffix);
    const contractPicker = page.getByRole("combobox", { name: "Contract*" });
    const contractSearch = page.waitForResponse(response => response.request().method() === "GET" &&
      new URL(response.url()).pathname.endsWith("/references/contracts") && new URL(response.url()).searchParams.get("search") === contractName);
    await contractPicker.fill(contractName);
    const contractReferenceResponse = await contractSearch;
    expect(contractReferenceResponse.ok()).toBeTruthy();
    const contractReferences = await contractReferenceResponse.json() as Array<{ id: string; name: string }>;
    expect(contractReferences.some(item => item.id === contract.id)).toBeTruthy();
    await contractPicker.press("ArrowDown");
    await expect(page.getByRole("option").filter({ hasText: contractName }).first()).toBeVisible();
    const lineSearch = page.waitForResponse(response => response.request().method() === "GET" &&
      new URL(response.url()).pathname.endsWith("/references/contract-lines") && new URL(response.url()).searchParams.get("contractId") === contract.id);
    await page.getByRole("option").filter({ hasText: contractName }).first().click();
    const linePicker = page.getByRole("combobox", { name: /Contract line/ });
    await expect(linePicker).toBeEnabled();
    const lineReferenceResponse = await lineSearch;
    expect(lineReferenceResponse.ok()).toBeTruthy();
    expect((await lineReferenceResponse.json() as Array<{ id: string }>).some(item => item.id === contract.details.lines[0]!.id)).toBeTruthy();
    await linePicker.click();
    await expect(page.getByRole("option").filter({ hasText: "UX04 capacity work" })).toBeVisible();
    await page.getByRole("option").filter({ hasText: "UX04 capacity work" }).click();
    await expect(linePicker).toHaveValue("UX04 capacity work");
    await expect(page.getByText(/Assigned quantity plus this assignment/)).toContainText("8 + 0 / 10");
    await page.getByRole("textbox", { name: /Quantity/ }).fill("3");
    await expect(page.getByRole("alert").filter({ hasText: /exceeds the contract line quantity/ })).toContainText("8 + 3 / 10");
    await expect(page.getByLabel(/Loading/)).toHaveCount(0);
    await screenshot(page, "21-work-package-capacity-warning-en.png");
  });

  test("cash service purchase persists one Expenses owner source and safely replays", async ({ page }) => {
    await login(page, "en");
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projects = await projectsResponse.json() as Array<{ id: string; code: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const categoryResponse = await page.request.post("/api/v1/expenses/legal-entities/" + entityId + "/categories", {
      data: { legalEntityId: entityId, code: "UX10-SVC-" + suffix, name: "Cash service " + suffix, requiresReceipt: false },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(categoryResponse.status(), await categoryResponse.text()).toBe(201);
    const expenseCategory = await categoryResponse.json() as { id: string };
    const versionResponse = await page.request.post("/api/v1/expenses/legal-entities/" + entityId + "/categories/" + expenseCategory.id + "/versions", {
      data: { requiresReceipt: false, receiptThreshold: null, effectiveFrom: new Date().toISOString().slice(0, 10), effectiveTo: null },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(versionResponse.status(), await versionResponse.text()).toBe(201);
    const version = await versionResponse.json() as { id: string };
    const publishResponse = await page.request.post("/api/v1/expenses/legal-entities/" + entityId + "/category-versions/" + version.id + "/publish", {
      data: {}, headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(publishResponse.ok(), await publishResponse.text()).toBeTruthy();
    const publishedCategoriesResponse = await page.request.get("/api/v1/expenses/legal-entities/" + entityId + "/categories");
    expect(publishedCategoriesResponse.ok(), await publishedCategoriesResponse.text()).toBeTruthy();
    const publishedCategories = await publishedCategoriesResponse.json() as Array<{ id: string; publishedVersionId?: string | null }>;
    expect(publishedCategories).toContainEqual(expect.objectContaining({ id: expenseCategory.id, publishedVersionId: version.id }));
    const csrf = await page.request.get("/api/v1/auth/csrf");
    const { token } = await csrf.json() as { token: string };
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "CSP-" + suffix, displayName: "Cash service acceptance " + suffix },
      headers: { "X-CSRF-TOKEN": token, "Idempotency-Key": "cash-service-site-" + suffix }
    });
    expect(siteResponse.status()).toBe(201);
    const site = await siteResponse.json() as { id: string; projectId: string };

    await page.goto("/construction/sites/" + site.id + "/cash-purchase");
    await page.getByRole("button", { name: "Goods purchase Purchase type", exact: true }).click();
    await page.getByRole("option", { name: "Non-stock service", exact: true }).click();
    await page.getByLabel("Merchant or provider", { exact: true }).fill("Concrete testing service");
    await page.getByLabel("Date", { exact: true }).fill(new Date().toISOString().slice(0, 10));
    await page.getByLabel("Amount", { exact: true }).fill("25");
    await page.getByLabel("Currency", { exact: true }).fill("EGP");
    const categorySelect = page.locator(".ui-select").filter({ hasText: /^Category/ }).locator("select");
    await expect.poll(() => categorySelect.locator("option[value='" + version.id + "']").count()).toBe(1);
    await categorySelect.selectOption(version.id);
    await page.getByRole("textbox", { name: "Purchase purpose", exact: true }).fill("Independent concrete quality testing");
    const submit = page.getByRole("button", { name: "Record site purchase", exact: true });
    await expect(submit).toBeEnabled();
    await page.getByRole("textbox", { name: "Merchant or provider Merchant or provider", exact: true }).scrollIntoViewIfNeeded();
    await screenshot(page, "25-cash-service-purchase-en.png");
    const operationRoute = "**/sites/" + site.id + "/cash-purchases";
    let firstRequest: Record<string, unknown> | undefined;
    let committedOwnerResult: { state: string; expenseId: string; siteExpenseLinkId: string } | undefined;
    await page.route(operationRoute, async route => {
      firstRequest = route.request().postDataJSON() as Record<string, unknown>;
      const ownerResponse = await route.fetch();
      expect(ownerResponse.status()).toBe(200);
      committedOwnerResult = await ownerResponse.json() as { state: string; expenseId: string; siteExpenseLinkId: string };
      await route.abort("failed");
    });
    await submit.click();
    await expect(page.getByRole("alert")).toContainText("The purchase could not be confirmed");
    await page.unroute(operationRoute);
    const responseWait = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/sites/" + site.id + "/cash-purchases"));
    await submit.click();
    const response = await responseWait;
    expect(response.status()).toBe(200);
    const request = response.request().postDataJSON() as Record<string, unknown>;
    const created = await response.json() as { idempotencyKey: string; state: string; expenseId: string; siteExpenseLinkId: string; amount: number; currencyCode: string; expenseState: string };
    expect(created).toMatchObject({ state: "Finalized", expenseState: "Finalized", amount: 25, currencyCode: "EGP" });
    expect(created.state).not.toBe("Paid");
    expect(firstRequest).toMatchObject({ idempotencyKey: created.idempotencyKey });
    expect(committedOwnerResult).toMatchObject({ state: "Finalized", expenseId: created.expenseId, siteExpenseLinkId: created.siteExpenseLinkId });

    const linksResponse = await page.request.get(api + "/sites/" + site.id + "/expense-links");
    expect(linksResponse.ok()).toBeTruthy();
    const links = await linksResponse.json() as Array<{ expenseId: string; projectId: string; amount: number; currencyCode: string }>;
    expect(links.filter(item => item.expenseId === created.expenseId)).toEqual([
      expect.objectContaining({ expenseId: created.expenseId, projectId: site.projectId, amount: 25, currencyCode: "EGP" })
    ]);
    const replayCsrf = await page.request.get("/api/v1/auth/csrf");
    const { token: replayToken } = await replayCsrf.json() as { token: string };
    const replay = await page.request.post(api + "/sites/" + site.id + "/cash-purchases", {
      data: request, headers: { "X-CSRF-TOKEN": replayToken }
    });
    expect(replay.ok(), await replay.text()).toBeTruthy();
    expect(await replay.json()).toMatchObject({ state: "Finalized", expenseId: created.expenseId, siteExpenseLinkId: created.siteExpenseLinkId });
    const outcome = page.locator('section[aria-live="polite"]');
    await expect(outcome).toContainText("Finalized");
    await screenshot(page, "25-cash-service-purchase-complete-en.png");
  });

  test("cash goods purchase completes receipt, supplier invoice and payment in the site workflow", async ({ page }) => {
    test.setTimeout(180_000);
    await login(page, "en");
    const csrfTokenValue = await getCsrfToken(page);
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projects = await projectsResponse.json() as Array<{ id: string; code: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suppliersResponse = await page.request.get(api + "/references/parties?role=Supplier");
    expect(suppliersResponse.ok()).toBeTruthy();
    const suppliers = await suppliersResponse.json() as Array<{ id: string; name: string }>;
    expect(suppliers.length).toBeGreaterThan(0);
    const productResponse = await page.request.get("/api/v1/catalog/products?search=EG-2-0001&page=1&pageSize=10");
    expect(productResponse.ok()).toBeTruthy();
    const products = await productResponse.json() as { items: Array<{ id: string; defaultVariantId: string; sku: string }> };
    const product = products.items.find(item => item.sku === "EG-2-0001");
    expect(product).toBeTruthy();
    const uomResponse = await page.request.get("/api/v1/catalog/variants/" + product!.defaultVariantId + "/uoms");
    expect(uomResponse.ok()).toBeTruthy();
    const uoms = await uomResponse.json() as Array<{ uomId: string; unitCode: string; isBase: boolean; status: string }>;
    const uom = uoms.find(item => item.isBase && item.status === "Active");
    expect(uom).toBeTruthy();
    const priceListsResponse = await page.request.get("/api/v1/pricing/price-lists?legalEntityId=" + entityId);
    expect(priceListsResponse.ok()).toBeTruthy();
    const buyingPriceList = ((await priceListsResponse.json()) as Array<{ id: string; code: string }>).find(item => item.code === "PURCHASE");
    expect(buyingPriceList).toBeTruthy();
    const warehouseResponse = await page.request.get("/api/v1/inventory/legal-entities/" + entityId + "/warehouses");
    expect(warehouseResponse.ok()).toBeTruthy();
    const warehouses = await warehouseResponse.json() as Array<{ id: string; name: string; status: string; defaultLocationId?: string }>;
    const warehouse = warehouses.find(item => item.status === "Active");
    expect(warehouse).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "CGS-" + suffix, displayName: "Cash goods acceptance " + suffix },
      headers: { "X-CSRF-TOKEN": csrfTokenValue, "Idempotency-Key": "cash-goods-site-" + suffix }
    });
    expect(siteResponse.status()).toBe(201);
    const site = await siteResponse.json() as { id: string; projectId: string };
    const orderResponse = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders", {
      data: { legalEntityId: entityId, branchId: null, supplierPartyId: suppliers[0]!.id, currencyCode: "EGP",
        orderDate: new Date().toISOString().slice(0, 10), priceListId: buyingPriceList!.id, approvalRequired: false,
        lines: [{ productVariantId: product!.defaultVariantId, productTemplateId: product!.id, unitOfMeasureId: uom!.uomId, unitCode: uom!.unitCode,
          description: "Construction cash materials " + suffix, quantity: 1 }], projectId: site.projectId },
      headers: { "X-CSRF-TOKEN": csrfTokenValue, "Idempotency-Key": "cash-goods-po-" + suffix }
    });
    expect(orderResponse.status(), await orderResponse.text()).toBe(201);
    const orderId = await orderResponse.json() as string;
    let orderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId);
    expect(orderDetailResponse.ok()).toBeTruthy();
    let order = await orderDetailResponse.json() as { id: string; version: number; state: string; netTotal: number; lines: Array<{ id: string; orderedQuantity: number }> };
    expect(order.lines).toHaveLength(1);
    if (order.state !== "Approved") {
      const approve = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId + "/approve", {
        data: { version: order.version, idempotencyKey: "cash-goods-approve-" + suffix }, headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
      });
      expect(approve.ok(), await approve.text()).toBeTruthy();
      orderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId);
      order = await orderDetailResponse.json() as typeof order;
    }
    expect(order.state).toBe("Approved");
    const accountResponse = await page.request.post("/api/v1/payments/legal-entities/" + entityId + "/accounts", {
      data: { legalEntityId: entityId, branchId: null, code: "CGS-BANK-" + suffix, name: "Construction site bank " + suffix,
        type: "Bank", currencyPolicy: "SingleCurrency", currencyCode: "EGP", bankName: "Acceptance Bank",
        accountHolder: "Acceptance Company", maskedIdentifier: "****" + suffix.slice(-4) },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(accountResponse.status(), await accountResponse.text()).toBe(201);
    const account = await accountResponse.json() as { id: string; name: string };

    await page.goto("/construction/sites/" + site.id + "/cash-purchase");
    const orderPicker = page.locator(".ui-select").filter({ hasText: /^Approved purchase order/ }).locator("select");
    await expect.poll(() => orderPicker.locator("option[value='" + orderId + "']").count()).toBe(1);
    await orderPicker.selectOption(orderId);
    await expect(page.getByText("Supplier: " + suppliers[0]!.name, { exact: true })).toBeVisible();
    await page.getByRole("button", { name: /Receiving warehouse/ }).click();
    await page.getByRole("option", { name: warehouse!.name, exact: true }).click();
    await page.getByLabel("Actual supplier invoice number", { exact: true }).fill("CGS-INV-" + suffix);
    await page.getByLabel("Payment amount", { exact: true }).fill("1");
    await page.getByRole("button", { name: /Payment account/ }).click();
    await page.getByRole("option").filter({ hasText: account.name }).click();
    const submit = page.getByRole("button", { name: "Record site purchase", exact: true });
    await expect(submit).toBeEnabled();
    await screenshot(page, "26-cash-goods-purchase-ready-en.png");
    const responseWait = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/sites/" + site.id + "/cash-purchases"));
    await submit.click();
    const response = await responseWait;
    expect(response.status(), await response.text()).toBe(200);
    const created = await response.json() as { state: string; purchaseOrderId: string; receiptIds: string[]; supplierInvoiceId: string; invoiceState: string; paymentId: string; paymentState: string; paymentApplicationState: string };
    expect(created).toMatchObject({ state: "PendingPayment", purchaseOrderId: orderId, invoiceState: "Finalized", paymentState: "Completed", paymentApplicationState: "PartiallyApplied" });
    const payableItemsResponse = await page.request.get("/api/v1/subledger/open-items?legalEntityId=" + entityId
      + "&partyId=" + suppliers[0]!.id + "&direction=Payable&openOnly=true&currencyCode=EGP&limit=200");
    expect(payableItemsResponse.ok(), await payableItemsResponse.text()).toBeTruthy();
    const payableItems = (await payableItemsResponse.json() as { items: Array<{ sourceType: string; sourceReference: string; originalTransactionAmount: string; settledTransactionAmount: string; openTransactionAmount: string }> }).items;
    const invoicePayable = payableItems.find(item => item.sourceType === "Bill" && item.sourceReference === created.supplierInvoiceId);
    expect(invoicePayable).toBeTruthy();
    expect(Number(invoicePayable!.originalTransactionAmount)).toBeGreaterThan(1);
    expect(Number(invoicePayable!.settledTransactionAmount)).toBe(1);
    expect(Number(invoicePayable!.openTransactionAmount)).toBeGreaterThan(0);
    expect(created.receiptIds.length).toBeGreaterThan(0);
    const outcome = page.locator('section[aria-live="polite"]');
    await expect(outcome).toContainText("Payment incomplete");
    await expect(outcome).toContainText("Supplier invoice: Finalized");
    await expect(outcome).toContainText("Partially applied (Completed)");
    await expect(outcome).toContainText("Construction cash materials");
    await screenshot(page, "27-cash-goods-purchase-paid-en.png");
    const replayCsrf = await page.request.get("/api/v1/auth/csrf");
    const { token: replayToken } = await replayCsrf.json() as { token: string };
    const replay = await page.request.post(api + "/sites/" + site.id + "/cash-purchases", {
      data: response.request().postDataJSON(), headers: { "X-CSRF-TOKEN": replayToken }
    });
    expect(replay.ok(), await replay.text()).toBeTruthy();
    expect(await replay.json()).toMatchObject({ state: "PendingPayment", purchaseOrderId: orderId, supplierInvoiceId: created.supplierInvoiceId, paymentId: created.paymentId, paymentApplicationState: "PartiallyApplied" });
    const linksResponse = await page.request.get(api + "/sites/" + site.id + "/owner-source-links");
    expect(linksResponse.ok()).toBeTruthy();
    const links = await linksResponse.json() as Array<{ sourceModule: string; sourceType: string; sourceId: string }>;
    expect(links).toEqual(expect.arrayContaining([
      expect.objectContaining({ sourceModule: "purchasing", sourceType: "purchase-order", sourceId: orderId }),
      expect.objectContaining({ sourceModule: "purchasing", sourceType: "supplier-invoice", sourceId: created.supplierInvoiceId }),
      ...created.receiptIds.map(sourceId => expect.objectContaining({ sourceModule: "inventory", sourceType: "inventory-operation", sourceId }))
    ]));

    // Keep commercial retention and a separate owner invoice on this site so physical
    // completion proves it leaves both independently authoritative balances outstanding.
    const customerResponse = await page.request.get(api + "/references/parties?role=Customer");
    expect(customerResponse.ok()).toBeTruthy();
    const customer = (await customerResponse.json() as Array<{ id: string }>)[0];
    expect(customer).toBeTruthy();
    const today = new Date().toISOString().slice(0, 10);
    async function createSiteContract(name: string, amount: number) {
      const createdContract = await page.request.post(api + "/contracts", {
        data: { name, projectId: site.projectId, siteId: site.id, details: { direction: "Customer", partyId: customer!.id,
          currencyCode: "EGP", effectiveOn: today, signedOn: today,
          lines: [{ description: name, basis: "Fixed", materialResponsibility: "NotApplicable", fixedAmount: amount }] } },
        headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "handover-contract-" + suffix + "-" + amount }
      });
      expect(createdContract.status(), await createdContract.text()).toBe(201);
      const contract = await createdContract.json() as { id: string; version: number; details: { lines: Array<{ id: string }> } };
      const agreed = await page.request.post(api + "/contracts/" + contract.id + "/actions/agree", {
        data: { version: contract.version },
        headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "handover-agree-" + suffix + "-" + amount }
      });
      expect(agreed.ok(), await agreed.text()).toBeTruthy();
      return { ...contract, details: contract.details };
    }
    async function certifySiteContract(contract: { id: string; details: { lines: Array<{ id: string }> } }, name: string,
      amount: number, retention?: number) {
      const createdCertificate = await page.request.post(api + "/certificates", {
        data: { name, projectId: site.projectId, siteId: site.id, contractId: contract.id,
          details: { periodStart: today, periodEnd: today,
            lines: [{ contractLineId: contract.details.lines[0]!.id, mode: "Current", requestedAmount: amount, acceptedAmount: amount }],
            ...(retention ? { adjustments: [{ kind: "Retention", amount: retention }] } : {}) } },
        headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "handover-cert-" + suffix + "-" + amount }
      });
      expect(createdCertificate.status(), await createdCertificate.text()).toBe(201);
      const certificate = await createdCertificate.json() as { id: string; version: number; details: { netAmount: number } };
      const certified = await page.request.post(api + "/certificates/" + certificate.id + "/actions/certify", {
        data: { version: certificate.version },
        headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "handover-certify-" + suffix + "-" + amount }
      });
      expect(certified.ok(), await certified.text()).toBeTruthy();
      return { ...certificate, ...(await certified.json() as { version: number; details: { netAmount: number } }) };
    }
    const retentionContract = await createSiteContract("Handover retained work " + suffix, 1000);
    const retainedCertificate = await certifySiteContract(retentionContract, "Retained certified work " + suffix, 1000, 100);
    expect(retainedCertificate.details.netAmount).toBeGreaterThan(0);
    const invoiceContract = await createSiteContract("Handover billable work " + suffix, 500);
    const invoiceCertificate = await certifySiteContract(invoiceContract, "Unpaid certified work " + suffix, 500);
    const handoff = await page.request.post(api + "/certificates/" + invoiceCertificate.id + "/actions/handoff", {
      data: { version: invoiceCertificate.version, details: { amount: 500 } },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "handover-owner-invoice-" + suffix }
    });
    expect(handoff.ok(), await handoff.text()).toBeTruthy();
    const handed = await handoff.json() as { version: number; details: { ownerInvoiceId: string } };
    const invoiceUrl = "/api/v1/invoicing/customer-invoices/" + handed.details.ownerInvoiceId + "/detail?legalEntityId=" + entityId;
    const ownerInvoiceResponse = await page.request.get(invoiceUrl);
    expect(ownerInvoiceResponse.ok(), await ownerInvoiceResponse.text()).toBeTruthy();
    const ownerInvoice = await ownerInvoiceResponse.json() as { version: number; lifecycle: string };
    expect(ownerInvoice.lifecycle).toBe("Draft");
    const finalizedInvoice = await page.request.post("/api/v1/invoicing/customer-invoices/" + handed.details.ownerInvoiceId + "/finalize?legalEntityId=" + entityId, {
      data: { version: ownerInvoice.version, idempotencyKey: "handover-finalize-" + suffix },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(finalizedInvoice.ok(), await finalizedInvoice.text()).toBeTruthy();
    const finalizedInvoiceResult = await finalizedInvoice.json() as { lifecycle: string; totals: { grossAmount: string } };
    expect(finalizedInvoiceResult.lifecycle).toBe("Finalized");
    expect(Number(finalizedInvoiceResult.totals.grossAmount)).toBe(500);

    await page.goto("/construction/sites/" + site.id);
    await page.getByRole("button", { name: "Complete", exact: true }).click();
    const completeDialog = page.getByRole("dialog");
    await completeDialog.getByLabel("Handover date", { exact: true }).fill(today);
    await completeDialog.getByRole("textbox", { name: "Handed-over scope", exact: true }).fill("Certified work physically handed over");
    await completeDialog.getByLabel("Recipient", { exact: true }).fill("Customer site representative");
    await completeDialog.getByRole("textbox", { name: "Outstanding contractual obligations", exact: true }).fill("Retention remains governed by the contract");
    const completionResponse = page.waitForResponse(response => response.request().method() === "POST"
      && new URL(response.url()).pathname.endsWith("/sites/" + site.id + "/actions/complete"));
    await completeDialog.getByRole("button", { name: "Complete", exact: true }).click();
    const completionResult = await completionResponse;
    expect(completionResult.status(), await completionResult.text()).toBe(200);
    const completionBody = await completionResult.json() as { id: string; state: string; version: number };
    expect(completionBody, JSON.stringify(completionBody)).toMatchObject({ id: site.id, state: "Completed" });
    const completedSite = await page.request.get(api + "/sites/" + site.id);
    expect(completedSite.ok(), await completedSite.text()).toBeTruthy();
    await expect(page.getByText("Completed", { exact: true })).toBeVisible();
    await expect(page.getByText("Owner-backed retention", { exact: true })).toBeVisible();
    const retainedBalance = page.locator("dd").filter({ hasText: "Withheld" }).first();
    await expect(retainedBalance).toContainText("Still outstanding");
    await expect(retainedBalance).toContainText("EGP 100.00");
    await expect(page.locator("dd").filter({ hasText: "100" }).first()).toBeVisible();
    await expect(page.getByText("Owner financial obligations", { exact: true })).toBeVisible();
    await expect(page.getByText("Payable", { exact: true })).toHaveCount(0);
    await expect(page.getByRole("main").last()).toContainText("Receivable");
    await expect(page.getByRole("main").last()).toContainText("EGP 500.00");
    const completedBody = await completedSite.json() as { state: string; handover?: { commercialRetentionSources?: Array<{ certificateId: string; outstandingAmount: number }>; financialObligations?: Array<{ invoiceId: string; openAmount: number; settledAmount: number }>; financialObligationCoverage?: string } };
    expect(completedBody.state).toBe("Completed");
    expect(completedBody.handover?.commercialRetentionSources).toEqual([expect.objectContaining({ certificateId: retainedCertificate.id, outstandingAmount: 100 })]);
    expect(completedBody.handover?.financialObligationCoverage).toBe("Complete");
    expect(completedBody.handover?.financialObligations).toEqual([expect.objectContaining({ invoiceId: handed.details.ownerInvoiceId, openAmount: 500, settledAmount: 0 })]);
    await screenshot(page, "29-handover-retention-and-unpaid-obligation-en.png");
  });

  test("direct goods purchase records inventory and reuses owner invoice and payment contracts", async ({ page }) => {
    test.setTimeout(150_000);
    page.setDefaultTimeout(12_000);
    await login(page, "en");
    const today = new Date().toISOString().slice(0, 10);
    const suffix = Date.now().toString().slice(-8);
    const projectResponse = await page.request.get(api + "/references/projects");
    expect(projectResponse.ok()).toBeTruthy();
    const project = ((await projectResponse.json()) as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const partyResponse = await page.request.get("/api/v1/directory/parties?role=Supplier&page=1&pageSize=20");
    expect(partyResponse.ok()).toBeTruthy();
    const supplier = ((await partyResponse.json()) as { items: Array<{ id: string; displayName: string }> }).items[0];
    expect(supplier).toBeTruthy();
    const productResponse = await page.request.get("/api/v1/catalog/products?search=EG-2-0001&page=1&pageSize=10");
    expect(productResponse.ok()).toBeTruthy();
    const product = ((await productResponse.json()) as { items: Array<{ id: string; defaultVariantId: string; sku: string }> }).items
      .find(item => item.sku === "EG-2-0001");
    expect(product).toBeTruthy();
    const uomResponse = await page.request.get("/api/v1/catalog/variants/" + product!.defaultVariantId + "/uoms");
    expect(uomResponse.ok()).toBeTruthy();
    const uom = ((await uomResponse.json()) as Array<{ uomId: string; unitCode: string; isBase: boolean; status: string }>)
      .find(item => item.isBase && item.status === "Active");
    expect(uom).toBeTruthy();
    const warehouseResponse = await page.request.get("/api/v1/inventory/legal-entities/" + entityId + "/warehouses");
    expect(warehouseResponse.ok()).toBeTruthy();
    const warehouse = ((await warehouseResponse.json()) as Array<{ id: string; name: string; status: string }>)
      .find(item => item.status === "Active");
    expect(warehouse).toBeTruthy();
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "CDG-" + suffix, displayName: "Direct goods site " + suffix },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "direct-goods-site-" + suffix }
    });
    expect(siteResponse.status()).toBe(201);
    const site = await siteResponse.json() as { id: string; projectId: string };
    const accountResponse = await page.request.post("/api/v1/payments/legal-entities/" + entityId + "/accounts", {
      data: { legalEntityId: entityId, branchId: null, code: "CDG-BANK-" + suffix, name: "Direct site payment " + suffix,
        type: "Bank", currencyPolicy: "SingleCurrency", currencyCode: "EGP", bankName: "Acceptance Bank",
        accountHolder: "Acceptance Company", maskedIdentifier: "****" + suffix.slice(-4) },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(accountResponse.status(), await accountResponse.text()).toBe(201);
    const account = await accountResponse.json() as { id: string; name: string };

    await page.goto("/construction/sites/" + site.id + "/cash-purchase");
    await page.getByRole("button", { name: /Goods purchase route/ }).click();
    await page.getByRole("option", { name: "Direct delivery without a purchase order", exact: true }).click();
    const supplierPicker = page.getByRole("combobox", { name: /^Supplier/ });
    const supplierSearch = page.waitForResponse(response => response.url().includes("/directory/parties?")
      && response.url().includes("search=") && response.ok());
    await supplierPicker.fill(supplier!.displayName);
    await supplierSearch;
    await supplierPicker.press("ArrowDown");
    await supplierPicker.press("Enter");
    await expect(supplierPicker).toHaveValue(supplier!.displayName);
    const productPicker = page.getByRole("combobox", { name: /^Goods item/ });
    await productPicker.click();
    const productSearch = page.waitForResponse(response => response.url().includes("/catalog/products?")
      && response.url().includes("search=") && response.ok());
    await productPicker.fill(product!.sku);
    await productSearch;
    await productPicker.press("ArrowDown");
    await productPicker.press("Enter");
    await page.locator(".ui-select").filter({ hasText: /Unit of measure/ }).locator("select").selectOption(uom!.uomId);
    await page.getByLabel(/^Quantity/).fill("2");
    await page.getByLabel(/^Unit cost/).fill("125");
    await page.locator(".ui-select").filter({ hasText: /Receiving warehouse/ }).locator("select").selectOption(warehouse!.id);
    await page.getByLabel(/^Currency/).fill("EGP");
    await page.getByLabel("Actual supplier invoice number", { exact: true }).fill("CDG-INV-" + suffix);
    await page.getByLabel(/^Payment amount/).fill("250");
    await page.locator(".ui-select").filter({ hasText: /Payment account/ }).locator("select").selectOption(account.id);
    const submit = page.getByRole("button", { name: "Record site purchase", exact: true });
    await screenshot(page, "30-cash-direct-purchase-ready-en.png");
    await expect(submit).toBeEnabled();
    const responseWait = page.waitForResponse(response => response.request().method() === "POST"
      && response.url().endsWith("/sites/" + site.id + "/cash-purchases"));
    await submit.click();
    const response = await responseWait;
    expect(response.status(), await response.text()).toBe(200);
    const request = response.request().postDataJSON() as Record<string, unknown>;
    const created = await response.json() as { state: string; receiptIds: string[]; supplierInvoiceId: string; invoiceState: string;
      paymentId: string; paymentState: string; paymentApplicationState: string; receiptDisposition: string;
      invoiceDisposition: string; paymentDisposition: string };
    expect(created).toMatchObject({ state: "Paid", invoiceState: "Finalized", paymentState: "Completed",
      paymentApplicationState: "Applied", receiptDisposition: "Created", invoiceDisposition: "Created", paymentDisposition: "Created" });
    expect(created.receiptIds).toHaveLength(1);
    const invoice = await page.request.get("/api/v1/invoicing/supplier-invoices/" + created.supplierInvoiceId + "/detail?legalEntityId=" + entityId);
    expect(invoice.ok(), await invoice.text()).toBeTruthy();
    expect(await invoice.json()).toMatchObject({ id: created.supplierInvoiceId, lifecycle: "Finalized", direction: "Payable", partyId: supplier!.id });
    const payment = await page.request.get("/api/v1/payments/legal-entities/" + entityId + "/" + created.paymentId);
    expect(payment.ok(), await payment.text()).toBeTruthy();
    expect(await payment.json()).toMatchObject({ id: created.paymentId, state: "Completed", type: "SupplierPayment", sourceReference: created.supplierInvoiceId });
    const history = await page.request.get("/api/v1/inventory/legal-entities/" + entityId + "/history?productVariantId="
      + product!.defaultVariantId + "&warehouseId=" + warehouse!.id + "&limit=100");
    expect(history.ok(), await history.text()).toBeTruthy();
    expect((await history.json() as { items: Array<{ operationId: string; movementType: string }> }).items)
      .toContainEqual(expect.objectContaining({ operationId: created.receiptIds[0], movementType: "Receipt" }));
    const siteLinks = await page.request.get(api + "/sites/" + site.id + "/owner-source-links");
    expect(siteLinks.ok(), await siteLinks.text()).toBeTruthy();
    const linked = await siteLinks.json() as Array<{ sourceId: string }>;
    expect(linked.filter(item => item.sourceId === created.receiptIds[0])).toHaveLength(1);
    const replay = await page.request.post(api + "/sites/" + site.id + "/cash-purchases", {
      data: request, headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(replay.ok(), await replay.text()).toBeTruthy();
    expect(await replay.json()).toMatchObject({ state: "Paid", receiptIds: created.receiptIds,
      supplierInvoiceId: created.supplierInvoiceId, paymentId: created.paymentId });
    const outcome = page.locator('section[aria-live="polite"]');
    await expect(outcome).toContainText("Paid");
    await expect(outcome).toContainText("created by this purchase");
    await outcome.scrollIntoViewIfNeeded();
    await screenshot(page, "31-cash-direct-purchase-complete-en.png");

    const priceLists = await page.request.get("/api/v1/pricing/price-lists?legalEntityId=" + entityId);
    expect(priceLists.ok()).toBeTruthy();
    const purchasePriceList = ((await priceLists.json()) as Array<{ id: string; code: string }>).find(item => item.code === "PURCHASE");
    expect(purchasePriceList).toBeTruthy();
    const purchaseOrderResponse = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders", {
      data: { legalEntityId: entityId, branchId: null, supplierPartyId: supplier!.id, currencyCode: "EGP",
        orderDate: today, priceListId: purchasePriceList!.id, approvalRequired: false,
        lines: [{ productVariantId: product!.defaultVariantId, unitOfMeasureId: uom!.uomId, unitCode: uom!.unitCode,
          description: "Existing direct purchase receipt " + suffix, quantity: 2, unitPrice: 125,
          priceOverrideReason: "Acceptance fixture for owner receipt reuse" }], projectId: site.projectId },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "direct-reuse-po-" + suffix }
    });
    expect(purchaseOrderResponse.status(), await purchaseOrderResponse.text()).toBe(201);
    const purchaseOrderId = await purchaseOrderResponse.json() as string;
    let purchaseOrderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + purchaseOrderId);
    expect(purchaseOrderDetailResponse.ok()).toBeTruthy();
    let purchaseOrder = await purchaseOrderDetailResponse.json() as { version: number; state: string;
      lines: Array<{ id: string; productVariantId: string; unitOfMeasureId: string }> };
    if (purchaseOrder.state !== "Approved") {
      const approval = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + purchaseOrderId + "/approve", {
        data: { version: purchaseOrder.version, idempotencyKey: "direct-reuse-approve-" + suffix },
        headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
      });
      expect(approval.ok(), await approval.text()).toBeTruthy();
      purchaseOrderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + purchaseOrderId);
      purchaseOrder = await purchaseOrderDetailResponse.json() as typeof purchaseOrder;
    }
    const purchaseLine = purchaseOrder.lines[0]!;
    const ownerReceiptResponse = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + purchaseOrderId + "/receive", {
      data: { legalEntityId: entityId, version: purchaseOrder.version, idempotencyKey: "direct-reuse-receipt-" + suffix,
        operationalDate: today, postingDate: today, lines: [{ purchaseOrderLineId: purchaseLine.id,
          productVariantId: purchaseLine.productVariantId, warehouseId: warehouse!.id,
          unitOfMeasureId: purchaseLine.unitOfMeasureId, quantity: 2 }] },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page) }
    });
    expect(ownerReceiptResponse.status(), await ownerReceiptResponse.text()).toBe(201);
    const ownerReceipt = await ownerReceiptResponse.json() as { receiptIds: string[] };
    const supplierInvoicesResponse = await page.request.get("/api/v1/invoicing/supplier-invoices?legalEntityId=" + entityId
      + "&partyId=" + supplier!.id + "&lifecycle=Finalized&page=1&pageSize=100");
    expect(supplierInvoicesResponse.ok(), await supplierInvoicesResponse.text()).toBeTruthy();
    const supplierInvoices = await supplierInvoicesResponse.json() as { items: Array<{ id: string }> };
    expect(supplierInvoices.items.some(item => item.id === created.supplierInvoiceId),
      "The finalized direct supplier invoice must remain reusable from the owner invoice list").toBeTruthy();
    const exactSupplierPayments = await page.request.get("/api/v1/payments/legal-entities/" + entityId
      + "?page=1&pageSize=100&direction=Outgoing&state=Completed&partyId=" + supplier!.id
      + "&type=SupplierPayment&sourceType=Invoicing&sourceReference=" + created.supplierInvoiceId);
    expect(exactSupplierPayments.ok(), await exactSupplierPayments.text()).toBeTruthy();
    const exactSupplierPaymentPage = await exactSupplierPayments.json() as { items: Array<{ id: string; partyId?: string;
      type: string; sourceType?: string; sourceReference?: string }> };
    expect(exactSupplierPaymentPage.items).toContainEqual(expect.objectContaining({ id: created.paymentId,
      partyId: supplier!.id, type: "SupplierPayment", sourceType: "Invoicing", sourceReference: created.supplierInvoiceId }));
    const receiptReference = await page.request.get(api + "/references/project-inventory-receipts?projectId=" + site.projectId
      + "&productVariantId=" + product!.defaultVariantId + "&supplierPartyId=" + supplier!.id);
    expect(receiptReference.ok(), await receiptReference.text()).toBeTruthy();
    const receiptOptions = await receiptReference.json() as Array<{ id: string; label: string }>;
    expect(receiptOptions).toContainEqual(expect.objectContaining({ id: ownerReceipt.receiptIds[0] }));

    await page.goto("/construction/sites/" + site.id + "/cash-purchase");
    await page.getByRole("button", { name: /Goods purchase route/ }).click();
    await page.getByRole("option", { name: "Direct delivery without a purchase order", exact: true }).click();
    const reusedSupplierPicker = page.getByRole("combobox", { name: /^Supplier/ });
    const reusedSupplierSearch = page.waitForResponse(response => response.url().includes("/directory/parties?")
      && response.url().includes("search=") && response.ok());
    await reusedSupplierPicker.fill(supplier!.displayName);
    await reusedSupplierSearch;
    await reusedSupplierPicker.press("ArrowDown");
    await reusedSupplierPicker.press("Enter");
    const reusedProductPicker = page.getByRole("combobox", { name: /^Goods item/ });
    await reusedProductPicker.click();
    const reusedProductSearch = page.waitForResponse(response => response.url().includes("/catalog/products?")
      && response.url().includes("search=") && response.ok());
    await reusedProductPicker.fill(product!.sku);
    await reusedProductSearch;
    await reusedProductPicker.press("ArrowDown");
    await reusedProductPicker.press("Enter");
    const receiptSelect = page.locator(".ui-select").filter({ hasText: /Existing authorized receipt/ }).locator("select");
    await expect.poll(() => receiptSelect.locator("option[value='" + ownerReceipt.receiptIds[0] + "']").count()).toBe(1);
    await receiptSelect.selectOption(ownerReceipt.receiptIds[0]!);
    await page.getByLabel(/^Unit cost/).fill("125");
    const existingInvoiceSelect = page.locator(".ui-select").filter({ hasText: /Existing supplier invoice/ }).locator("select");
    await expect.poll(() => existingInvoiceSelect.locator("option[value='" + created.supplierInvoiceId + "']").count()).toBe(1);
    await existingInvoiceSelect.selectOption(created.supplierInvoiceId);
    await expect(page.getByLabel(/^Actual supplier invoice number/)).not.toHaveValue("");
    await expect(page.getByLabel(/^Currency/)).toHaveValue("EGP");
    const existingPaymentSelect = page.locator(".ui-select").filter({ hasText: /Existing completed payment/ }).locator("select");
    await expect.poll(() => existingPaymentSelect.locator("option[value='" + created.paymentId + "']").count()).toBe(1);
    await existingPaymentSelect.selectOption(created.paymentId);
    await page.getByLabel(/^Payment amount/).fill("250");
    const reuseSubmit = page.getByRole("button", { name: "Record site purchase", exact: true });
    await expect(reuseSubmit).toBeEnabled();
    const reuseResponseWait = page.waitForResponse(response => response.request().method() === "POST"
      && response.url().endsWith("/sites/" + site.id + "/cash-purchases"));
    await reuseSubmit.click();
    const reuseResponse = await reuseResponseWait;
    expect(reuseResponse.status(), await reuseResponse.text()).toBe(200);
    const reusedResult = await reuseResponse.json() as { state: string; receiptIds: string[]; supplierInvoiceId: string;
      paymentId: string; receiptDisposition: string; invoiceDisposition: string; paymentDisposition: string };
    expect(reusedResult).toMatchObject({ state: "Paid", receiptIds: ownerReceipt.receiptIds,
      supplierInvoiceId: created.supplierInvoiceId, paymentId: created.paymentId,
      receiptDisposition: "Reused", invoiceDisposition: "Reused", paymentDisposition: "Reused" });
    await expect(page.locator('section[aria-live="polite"]')).toContainText("Paid");
    await page.locator('section[aria-live="polite"]').scrollIntoViewIfNeeded();
    await screenshot(page, "32-cash-direct-purchase-reused-owner-documents-en.png");
  });

  test("cash goods purchase denies an operator missing an owner permission", async ({ page }) => {
    await login(page, "en");
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projects = await projectsResponse.json() as Array<{ id: string; code: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const csrf = await getCsrfToken(page);
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "CGP-" + suffix, displayName: "Restricted cash purchase " + suffix },
      headers: { "X-CSRF-TOKEN": csrf, "Idempotency-Key": "cash-goods-permission-site-" + suffix }
    });
    expect(siteResponse.status()).toBe(201);
    const site = await siteResponse.json() as { id: string; projectId: string };
    const email = `cash-purchase-restricted-${suffix}@atlas.com`;
    const roleCode = provisionW3Role(email, ["construction.site.read", "construction.finance.manage"]);
    const restrictedPage = await page.context().newPage();
    try {
      await login(restrictedPage, "en", email);
      const restrictedCsrf = await restrictedPage.request.get("/api/v1/auth/csrf");
      const { token } = await restrictedCsrf.json() as { token: string };
      const denied = await restrictedPage.request.post(api + "/sites/" + site.id + "/cash-purchases", {
        data: { purchaseKind: "Goods", projectId: site.projectId, categoryVersionId: null, merchantName: "Supplier goods purchase",
          expenseDate: new Date().toISOString().slice(0, 10), amount: 100, currencyCode: "EGP", paymentSource: "SupplierPayment",
          businessPurpose: "Restricted operator authorization acceptance", idempotencyKey: "restricted-cash-purchase-" + suffix },
        headers: { "X-CSRF-TOKEN": token }
      });
      expect(denied.status()).toBe(403);
      expect(executeAcceptanceAdminSql(`select count(*) from business_construction.construction_site_cash_purchase where tenant_id='c9fea3c8-249d-f150-a53a-84f5a891c82b' and legal_entity_id='${entityId}' and site_id='${site.id}'`)).toBe("0");
    } finally {
      await restrictedPage.close();
      removeW3Role(email, roleCode);
    }
  });

  test("cash purchase Arabic form stays RTL on a narrow screen", async ({ page }) => {
    await login(page, "ar");
    await page.setViewportSize({ width: 390, height: 844 });
    const projectsResponse = await page.request.get(api + "/references/projects");
    expect(projectsResponse.ok()).toBeTruthy();
    const projects = await projectsResponse.json() as Array<{ id: string; code: string }>;
    const project = projects.find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const suffix = Date.now().toString().slice(-8);
    const siteResponse = await page.request.post(api + "/sites", {
      data: { projectId: project!.id, siteCode: "CAR-" + suffix, displayName: "شراء موقع " + suffix },
      headers: { "X-CSRF-TOKEN": await getCsrfToken(page), "Idempotency-Key": "cash-arabic-site-" + suffix }
    });
    expect(siteResponse.status()).toBe(201);
    const site = await siteResponse.json() as { id: string };
    await page.goto("/construction/sites/" + site.id + "/cash-purchase");
    await expect(page.getByRole("heading", { name: "تسجيل شراء للموقع", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: /شراء بضاعة/ })).toBeVisible();
    await expect(page.locator(".shell")).toHaveAttribute("dir", "rtl");
    const horizontalOverflow = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
    expect(horizontalOverflow).toBe(false);
    await screenshot(page, "28-cash-purchase-rtl-mobile-ar.png");
  });

  test("site funding detail shows the owner receipt allocation remainder", async ({ page }) => {
    await login(page, "en");
    const fundingId = executeAcceptanceAdminSql(`
      select d.id::text from business_construction.construction_document d
      join business_construction.construction_document_revision r on r.tenant_id=d.tenant_id and r.legal_entity_id=d.legal_entity_id
        and r.document_id=d.id and r.revision=d.revision
      where d.kind='funding' and d.name='FIN01 site collection' and d.state='Recorded'
        and r.details->>'unallocatedAmount'='20000' order by d.created_at desc limit 1`);
    expect(fundingId).toMatch(/^[0-9a-f-]{36}$/i);
    const response = await page.request.get(api + "/funding/" + fundingId);
    expect(response.ok()).toBeTruthy();
    const funding = await response.json() as { details: { amount: number; unallocatedAmount: number; paymentId: string; allocations: Array<{ amount: number }> } };
    expect(funding.details).toMatchObject({ amount: 250000, unallocatedAmount: 20000 });
    expect(funding.details.allocations.map(item => item.amount)).toEqual([50000, 180000]);
    const paymentReferencesResponse = await page.request.get(api + "/references/payments");
    expect(paymentReferencesResponse.ok()).toBeTruthy();
    const paymentReference = ((await paymentReferencesResponse.json()) as Array<{ id: string; code: string; name: string }>).find(item => item.id === funding.details.paymentId);
    expect(paymentReference).toBeTruthy();
    await page.goto("/construction/funding/" + fundingId);
    await expect(page.getByText("Unallocated remainder", { exact: true })).toBeVisible();
    await expect(page.getByText("EGP 20,000.00", { exact: true })).toBeVisible();
    await expect(page.getByText(paymentReference!.code, { exact: true })).toBeVisible();
    await expect(page.getByRole("table", { name: "Project allocations" }).getByRole("row")).toHaveCount(3);
    await expect(page.getByText("Loading", { exact: true })).toHaveCount(0);
    await screenshot(page, "22-site-funding-remainder-en.png");
  });

  test("site records and corrects extra work before agreement without making a financial claim", async ({ page }) => {
    test.setTimeout(90_000);
    await login(page, "en");
    const suffix = Date.now().toString().slice(-8);
    const today = new Date().toISOString().slice(0, 10);
    const projectResponse = await page.request.get(api + "/references/projects");
    expect(projectResponse.ok()).toBeTruthy();
    const project = (await projectResponse.json() as Array<{ id: string; code: string }>).find(item => item.code === "PRJ-C01");
    expect(project).toBeTruthy();
    const sitesResponse = await page.request.get(api + "/sites");
    expect(sitesResponse.ok()).toBeTruthy();
    const site = ((await sitesResponse.json()) as Array<{ id: string; projectId: string; displayName: string }>).find(item => item.projectId === project!.id);
    expect(site).toBeTruthy();
    await page.goto("/construction/activities/new?projectId=" + project!.id + "&siteId=" + site!.id);
    await expect(page.getByText("Record the measured site work without assigning it to a contract package.", { exact: false })).toBeVisible();
    const activityName = "Uncontracted excavation " + suffix;
    await page.getByLabel("Name", { exact: true }).fill(activityName);
    await page.getByRole("textbox", { name: /Date/ }).fill(today);
    await page.getByRole("textbox", { name: /Quantity/ }).fill("12.5");
    await page.getByRole("textbox", { name: /Source reference/ }).fill("Additional trench before agreement " + suffix);
    await page.getByRole("textbox", { name: "Notes", exact: true }).fill("Measured site progress only. Contract terms are pending.");
    const unitPicker = page.getByRole("combobox", { name: "Unit", exact: true });
    const unitsResponse = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const url = new URL(response.url());
      return url.pathname.endsWith("/references/units") && url.searchParams.get("search") === "m3";
    });
    await unitPicker.fill("m3");
    const units = await unitsResponse;
    expect(units.ok()).toBeTruthy();
    await unitPicker.press("ArrowDown");
    await page.getByRole("option").first().click();
    const activityResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      new URL(response.url()).pathname.endsWith("/activities"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const saved = await activityResponse;
    expect(saved.status(), await saved.text()).toBe(201);
    const activity = await saved.json() as { id: string; state: string; projectId: string; siteId: string; contractId?: string | null; details: { kind: string; quantity: number; workPackageId?: string | null } };
    expect(activity).toMatchObject({ state: "Recorded", projectId: project!.id, siteId: site!.id,
      details: { kind: "Measurement", quantity: 12.5 } });
    expect(activity.contractId ?? null).toBeNull();
    expect(activity.details.workPackageId ?? null).toBeNull();
    await page.waitForURL(url => url.pathname.endsWith("/activities/" + activity.id));
    await expect(page.getByRole("heading", { name: activityName, exact: true })).toBeVisible();
    await expect(page.getByText("12.5", { exact: true })).toBeVisible();
    await expect(page.getByText(site!.displayName, { exact: true })).toBeVisible();
    await expect(page.getByText("Additional trench before agreement " + suffix, { exact: true })).toBeVisible();
    await expect(page.getByText("Commercial calculation only.", { exact: false })).toHaveCount(0);
    const originalActivityId = activity.id;
    await page.getByRole("button", { name: "Record correction", exact: true }).click();
    await expect(page).toHaveURL(/\/activities\/.+\/edit\?action=correct/);
    await page.getByRole("textbox", { name: "Reason", exact: true }).fill("Joint remeasurement corrected the recorded quantity");
    await page.getByLabel("Quantity", { exact: true }).fill("13");
    const correctionResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/activities/" + originalActivityId + "/actions/correct"));
    await page.getByRole("button", { name: "Save", exact: true }).click();
    const correctedActivity = await correctionResponse;
    expect(correctedActivity.status(), await correctedActivity.text()).toBe(200);
    const correction = await correctedActivity.json() as { id: string; state: string; correctionOfId?: string | null; details: { quantity: number } };
    expect(correction).toMatchObject({ state: "Recorded", correctionOfId: originalActivityId, details: { quantity: 13 } });
    await page.waitForURL(url => url.pathname.endsWith("/activities/" + correction.id));
    await expect(page.getByRole("heading", { name: activityName, exact: true })).toBeVisible();
    await expect(page.getByText("13", { exact: true })).toBeVisible();
    await expect(page.getByText(site!.displayName, { exact: true })).toBeVisible();
    const originalAfterCorrection = await page.request.get(api + "/activities/" + originalActivityId);
    expect(originalAfterCorrection.ok()).toBeTruthy();
    expect((await originalAfterCorrection.json()).state).toBe("Corrected");
    await expect(page.getByText("Commercial calculation only.", { exact: false })).toHaveCount(0);
    await screenshot(page, "16-uncontracted-extra-measurement-en.png");
  });

  test("authorized work registers load from the real API", async ({ page }) => {
    await login(page, "en");
    const registers = [
      ["", "Projects and sites"], ["/estimates", "Estimates"], ["/contracts", "Contracts and variations"],
      ["/work-packages", "Work packages"], ["/activities", "Daily execution"],
      ["/certificates", "Claims and certificates"], ["/funding", "Site funding and advances"],
      ["/opening-batches", "Opening balances"]
    ];
    for (const [suffix, title] of registers) {
      await page.goto("/construction" + suffix);
      await expect(page.locator("h1")).toHaveText(title!);
      await expect(page.getByText("Unable to load the data. Please try again.")).toHaveCount(0);
    }
  });

  test("site context completes project purchasing and inventory owner workflows", async ({ page }) => {
    test.setTimeout(120_000);
    await login(page, "en");
    const csrfToken = async () => (await (await page.request.get("/api/v1/auth/csrf")).json() as { token: string }).token;
    const suffix = Date.now().toString().slice(-8);
    const today = new Date().toISOString().slice(0, 10);
    const suppliersResponse = await page.request.get("/api/v1/directory/parties?role=Supplier&page=1&pageSize=20");
    expect(suppliersResponse.ok()).toBeTruthy();
    const suppliers = (await suppliersResponse.json() as { items: Array<{ id: string; displayName: string }> }).items;
    expect(suppliers.length).toBeGreaterThan(0);
    const portfolioResponse = await page.request.get(api + "/portfolio");
    expect(portfolioResponse.ok()).toBeTruthy();
    const project = ((await portfolioResponse.json() as { items: Array<{ projectId: string; number: string }> }).items).find(item => item.number === "PRJ-C01");
    expect(project).toBeTruthy();
    const sitesResponse = await page.request.get(api + "/sites");
    expect(sitesResponse.ok()).toBeTruthy();
    const sites = await sitesResponse.json() as Array<{ id: string; projectId: string; displayName: string }>;
    const projectSites = sites.filter(item => item.projectId === project!.projectId);
    const sitePackages = await Promise.all(projectSites.map(async candidate => {
      const response = await page.request.get(api + "/references/work-packages?projectId=" + project!.projectId + "&siteId=" + candidate.id);
      expect(response.ok()).toBeTruthy();
      return { candidate, packages: await response.json() as Array<{ id: string; name: string }> };
    }));
    const selectedSite = sitePackages.find(item => item.packages.length > 0);
    const site = selectedSite?.candidate;
    expect(site).toBeTruthy();
    const workPackages = selectedSite?.packages ?? [];
    expect(workPackages.length).toBeGreaterThan(0);
    const cubicUnitsResponse = await page.request.get(api + "/references/units?search=m3");
    const hourUnitsResponse = await page.request.get(api + "/references/units?search=hour");
    expect(cubicUnitsResponse.ok()).toBeTruthy();
    expect(hourUnitsResponse.ok()).toBeTruthy();
    const cubicUnit = ((await cubicUnitsResponse.json()) as Array<{ id: string; code: string; name: string }>)[0];
    const hourUnit = ((await hourUnitsResponse.json()) as Array<{ id: string; code: string; name: string }>)[0];
    expect(cubicUnit).toBeTruthy();
    expect(hourUnit).toBeTruthy();
    const activityIds: string[] = [];
    for (const activity of [
      { kind: "Labor", label: "Labor activity", name: "Daily labor " + suffix, quantity: "147.5", unit: cubicUnit! },
      { kind: "Equipment", label: "Equipment usage", name: "Equipment hours " + suffix, quantity: "8", unit: hourUnit! }
    ]) {
      const workPackageReferenceResponse = page.waitForResponse(response => response.url().includes("/references/work-packages") && response.url().includes("siteId=" + site!.id));
      await page.goto("/construction/activities/new?projectId=" + project!.projectId + "&siteId=" + site!.id);
      expect((await workPackageReferenceResponse).ok()).toBeTruthy();
      await page.getByLabel("Name", { exact: true }).fill(activity.name);
      const workPackagePicker = page.getByRole("combobox", { name: /Work package/ });
      const matchingWorkPackages = page.waitForResponse(response => {
        if (response.request().method() !== "GET") return false;
        const requestUrl = new URL(response.url());
        return requestUrl.pathname.includes("/references/work-packages") && requestUrl.searchParams.get("search") === workPackages[0]!.name;
      });
      await workPackagePicker.fill(workPackages[0]!.name);
      const matchingWorkPackageResponse = await matchingWorkPackages;
      expect(matchingWorkPackageResponse.ok(), await matchingWorkPackageResponse.text()).toBeTruthy();
      const matchingWorkPackageReferences = await matchingWorkPackageResponse.json() as Array<{ id: string; name: string }>;
      expect(matchingWorkPackageReferences).toContainEqual(expect.objectContaining({ id: workPackages[0]!.id }));
      await workPackagePicker.press("ArrowDown");
      const workPackageOption = page.getByRole("option").filter({ hasText: workPackages[0]!.name }).first();
      await expect(workPackageOption).toBeVisible();
      await workPackageOption.click();
      await page.getByRole("button", { name: /Type/ }).click();
      await page.getByRole("option", { name: activity.label, exact: true }).click();
      await page.getByRole("textbox", { name: /Date/ }).fill(today);
      await page.getByRole("textbox", { name: /Quantity/ }).fill(activity.quantity);
      const unitPicker = page.getByRole("combobox", { name: "Unit", exact: true });
      await unitPicker.fill(activity.unit.name);
      const unitOption = page.getByRole("option").filter({ hasText: activity.unit.name }).first();
      await expect(unitOption).toBeVisible();
      await unitOption.click();
      const activityResponse = page.waitForResponse(response => response.request().method() === "POST" &&
        response.url().endsWith("/api/v1/construction/legal-entities/" + entityId + "/activities"), { timeout: 8000 });
      await page.getByRole("button", { name: "Save", exact: true }).click();
      const activityHttp = await activityResponse.catch(async () => {
        throw new Error("Activity save did not submit; alerts=" + JSON.stringify(await page.getByRole("alert").allTextContents()));
      });
      expect(activityHttp.status(), await activityHttp.text()).toBe(201);
      const createdActivity = await activityHttp.json() as { id: string; projectId: string; siteId: string; state: string; details: { kind: string; quantity: number; unitId: string } };
      expect(createdActivity.projectId).toBe(project!.projectId);
      expect(createdActivity.siteId).toBe(site!.id);
      expect(createdActivity.state).toBe("Recorded");
      expect(createdActivity.details).toMatchObject({ kind: activity.kind, quantity: Number(activity.quantity), unitId: activity.unit.id });
      activityIds.push(createdActivity.id);
    }
    const activityListResponse = await page.request.get(api + "/activities?page=1&pageSize=50");
    expect(activityListResponse.ok()).toBeTruthy();
    const activityList = await activityListResponse.json() as { items: Array<{ id: string; projectId: string; siteId: string; details: { kind: string } }> };
    expect(activityList.items.filter(item => activityIds.includes(item.id) && item.projectId === project!.projectId && item.siteId === site!.id).map(item => item.details.kind).sort()).toEqual(["Equipment", "Labor"]);
    const activityStatement = await page.request.get(api + "/statements?projectId=" + project!.projectId + "&refresh=true");
    expect(activityStatement.ok()).toBeTruthy();
    const activityStatementBody = await activityStatement.json() as { values: Array<{ kind: string; category: string; sourceModule: string }>; operationalActivities?: Array<{ activityId: string; activityName: string; activityType: string; quantity: number }> };
    expect(activityStatementBody.values).toEqual(expect.arrayContaining([
      expect.objectContaining({ kind: "ActivityCount", category: "Labor", sourceModule: "construction" }),
      expect.objectContaining({ kind: "ActivityCount", category: "Equipment", sourceModule: "construction" })
    ]));
    expect(activityStatementBody.operationalActivities).toEqual(expect.arrayContaining([
      expect.objectContaining({ activityId: activityIds[0], activityName: "Daily labor " + suffix, activityType: "Labor", quantity: 147.5 }),
      expect.objectContaining({ activityId: activityIds[1], activityName: "Equipment hours " + suffix, activityType: "Equipment", quantity: 8 })
    ]));
    await page.goto("/construction/statements?projectId=" + project!.projectId);
    await expect(page.getByRole("heading", { name: "Site labor and equipment activity", exact: true })).toBeVisible();
    await expect(page.getByRole("link", { name: "Daily labor " + suffix, exact: true })).toBeVisible();
    await expect(page.getByRole("link", { name: "Equipment hours " + suffix, exact: true })).toBeVisible();

    const siteAfterOrderResponse = page.waitForResponse(response => response.request().method() === "GET" && response.url().endsWith("/sites/" + site!.id));
    await page.goto("/construction/sites/" + site!.id);
    expect((await siteAfterOrderResponse).ok()).toBeTruthy();
    await page.getByRole("link", { name: "Create project purchase order", exact: true }).click();
    const purchasingUrl = new URL(page.url());
    expect(purchasingUrl.pathname).toBe("/purchasing/orders");
    expect(purchasingUrl.searchParams.get("projectId")).toBe(project!.projectId);
    expect(purchasingUrl.searchParams.get("siteId")).toBe(site!.id);
    await page.getByRole("button", { name: /New Purchase Order/ }).first().click();
    const projectOrderDialog = page.getByRole("dialog");
    const orderDescription = "Site materials purchase " + suffix;
    const supplierPicker = projectOrderDialog.getByRole("combobox").first();
    const supplierSearchResponse = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const requestUrl = new URL(response.url());
      return requestUrl.pathname === "/api/v1/directory/parties" &&
        requestUrl.searchParams.get("role") === "Supplier" &&
        requestUrl.searchParams.get("search") === suppliers[0]!.displayName;
    });
    await supplierPicker.fill(suppliers[0]!.displayName);
    const searchedSuppliersResponse = await supplierSearchResponse;
    expect(searchedSuppliersResponse.ok(), await searchedSuppliersResponse.text()).toBeTruthy();
    const searchedSuppliers = (await searchedSuppliersResponse.json()) as { items: Array<{ id: string; displayName: string }> };
    expect(searchedSuppliers.items.map(item => item.id)).toContain(suppliers[0]!.id);
    await supplierPicker.press("ArrowDown");
    const supplierOption = page.getByRole("option").filter({ hasText: suppliers[0]!.displayName }).first();
    await expect(supplierOption).toBeVisible();
    await supplierOption.click();
    await projectOrderDialog.getByPlaceholder("Enter description of item or service...").fill(orderDescription);
    await projectOrderDialog.locator("select").selectOption("EGP");
    const orderProductPicker = projectOrderDialog.getByRole("combobox", { name: "Select product or service", exact: true });
    const orderProductSearchResponse = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const requestUrl = new URL(response.url());
      return requestUrl.pathname === "/api/v1/catalog/products" && requestUrl.searchParams.get("search") === "EG-2-0001";
    });
    await orderProductPicker.fill("EG-2-0001");
    const orderProductResponse = await orderProductSearchResponse;
    expect(orderProductResponse.ok(), await orderProductResponse.text()).toBeTruthy();
    const orderProductResults = (await orderProductResponse.json()) as { items: Array<{ defaultVariantId: string; sku?: string }> };
    expect(orderProductResults.items.some(item => item.sku === "EG-2-0001")).toBeTruthy();
    const selectedOrderProduct = orderProductResults.items.find(item => item.sku === "EG-2-0001")!;
    await orderProductPicker.press("ArrowDown");
    const orderProductOption = page.getByRole("option").filter({ hasText: "EG-2-0001" }).first();
    await expect(orderProductOption).toBeVisible();
    const orderProductUomsResponse = page.waitForResponse(response => response.request().method() === "GET" &&
      response.url().endsWith("/api/v1/catalog/variants/" + selectedOrderProduct.defaultVariantId + "/uoms"));
    await orderProductOption.click();
    const orderProductUoms = await (await orderProductUomsResponse).json() as Array<{ uomId: string; isBase: boolean; status: string }>;
    const orderBaseUom = orderProductUoms.find(item => item.isBase && item.status === "Active");
    expect(orderBaseUom).toBeTruthy();
    await projectOrderDialog.getByPlaceholder("Enter description of item or service...").fill(orderDescription);
    const orderNumbers = projectOrderDialog.locator('input[type="number"]');
    await orderNumbers.nth(0).fill("1");
    const canOverridePurchasePrice = await orderNumbers.nth(1).isEnabled();
    if (canOverridePurchasePrice) {
      await orderNumbers.nth(1).fill("199");
      await projectOrderDialog.getByRole("textbox").last().fill("Accepted supplier quotation");
    }
    const createdOrderResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders"));
    await projectOrderDialog.getByRole("button", { name: "Send for Approval", exact: true }).click();
    const createdOrderHttp = await createdOrderResponse;
    expect(createdOrderHttp.status(), await createdOrderHttp.text()).toBe(201);
    expect(createdOrderHttp.request().postDataJSON()).toMatchObject({ projectId: project!.projectId, supplierPartyId: suppliers[0]!.id,
      currencyCode: "EGP", lines: [expect.objectContaining({ productVariantId: selectedOrderProduct.defaultVariantId,
        unitOfMeasureId: orderBaseUom!.uomId, unitPrice: canOverridePurchasePrice ? 199 : null,
        ...(canOverridePurchasePrice ? { priceOverrideReason: "Accepted supplier quotation" } : {}) })] });
    const createdOrderId = String(await createdOrderHttp.json());
    await expect(projectOrderDialog).toBeHidden();

    await page.goto("/construction/sites/" + site!.id);
    await page.getByRole("link", { name: "Receive site materials", exact: true }).click();
    const receiptUrl = new URL(page.url());
    expect(receiptUrl.searchParams.get("projectId")).toBe(project!.projectId);
    expect(receiptUrl.searchParams.get("siteId")).toBe(site!.id);
    const receiptDialog = page.getByRole("dialog");
    await expect(receiptDialog.getByText("This stock movement will be attributed to the selected project.", { exact: true })).toBeVisible();
    const inventoryBase = "/api/v1/inventory/legal-entities/" + entityId;
    const inventoryHeaders = { "X-Legal-Entity-Id": entityId };
    const warehouseResponse = await page.request.get(inventoryBase + "/warehouses", { headers: inventoryHeaders });
    expect(warehouseResponse.ok()).toBeTruthy();
    const warehouses = await warehouseResponse.json() as Array<{ id: string; code: string; name: string; status: string }>;
    const warehouse = warehouses.find(item => item.status === "Active");
    expect(warehouse).toBeTruthy();
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers: inventoryHeaders });
    expect(productResponse.ok()).toBeTruthy();
    const product = await productResponse.json() as { variantId: string };
    const uomsResponse = await page.request.get("/api/v1/catalog/variants/" + product.variantId + "/uoms", { headers: inventoryHeaders });
    expect(uomsResponse.ok()).toBeTruthy();
    const uoms = await uomsResponse.json() as Array<{ uomId: string; isBase: boolean; status: string }>;
    const baseUom = uoms.find(item => item.isBase && item.status === "Active");
    expect(baseUom).toBeTruthy();

    await receiptDialog.getByRole("combobox", { name: "Warehouse", exact: true }).selectOption(warehouse!.id);
    const receiptLine = receiptDialog.getByRole("region", { name: "Line 1", exact: true });
    const receiptProduct = receiptLine.getByRole("combobox", { name: /Product/ });
    await receiptProduct.fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    await expect(receiptLine.getByRole("combobox", { name: "Unit of Measure", exact: true })).toHaveValue(baseUom!.uomId);
    await receiptLine.getByRole("spinbutton", { name: /Quantity/ }).fill("12");
    const receiptRequest = page.waitForRequest(request => request.url().endsWith("/receipts/batch") && request.method() === "POST");
    const receiptResponsePromise = page.waitForResponse(response => response.url().endsWith("/receipts/batch") && response.request().method() === "POST");
    await receiptDialog.getByRole("button", { name: "Confirm Receipt", exact: true }).click();
    const receiptBody = await (await receiptResponsePromise).json() as { operations: Array<{ operationId: string; status: string }> };
    expect((await receiptRequest).postDataJSON().lines[0].movement).toMatchObject({ projectId: project!.projectId, enteredQuantity: 12 });
    expect(receiptBody.operations).toHaveLength(1);
    expect(receiptBody.operations[0]!.status).toBe("Confirmed");
    const stockBalances = async () => {
      const response = await page.request.get(inventoryBase + "/balances?productVariantId=" + product.variantId + "&warehouseId=" + warehouse!.id + "&limit=500", { headers: inventoryHeaders });
      expect(response.ok()).toBeTruthy();
      const balances = await response.json() as Array<{ stockStatus: string; onHandBaseQuantity: number }>;
      return balances.filter(item => item.stockStatus === "Available").reduce((total, item) => total + item.onHandBaseQuantity, 0);
    };
    const availableAfterReceipt = await stockBalances();
    const ownerLinksUrl = api + "/sites/" + site!.id + "/owner-source-links";
    const linkInventoryOperation = async (operationId: string, key: string) => page.request.post(ownerLinksUrl, {
      data: { sourceModule: "inventory", sourceType: "inventory-operation", sourceId: operationId, idempotencyKey: key },
      headers: { "X-CSRF-TOKEN": await csrfToken(), "Idempotency-Key": key }
    });
    const receiptLink = await linkInventoryOperation(receiptBody.operations[0]!.operationId, "site-receipt-" + suffix);
    expect(receiptLink.status(), await receiptLink.text()).toBe(201);

    await page.goto("/construction/sites/" + site!.id);
    await page.getByRole("link", { name: "Issue materials to site work", exact: true }).click();
    const issueUrl = new URL(page.url());
    expect(issueUrl.searchParams.get("projectId")).toBe(project!.projectId);
    expect(issueUrl.searchParams.get("siteId")).toBe(site!.id);
    const issueDialog = page.getByRole("dialog");
    await expect(issueDialog.getByText("This stock movement will be attributed to the selected project.", { exact: true })).toBeVisible();
    await issueDialog.getByRole("combobox", { name: "Warehouse", exact: true }).selectOption(warehouse!.id);
    const issueLine = issueDialog.getByRole("region", { name: "Line 1", exact: true });
    const issueProduct = issueLine.getByRole("combobox", { name: /Product/ });
    await issueProduct.fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    await expect(issueLine.getByRole("combobox", { name: "Unit of Measure", exact: true })).toHaveValue(baseUom!.uomId);
    await issueLine.getByRole("textbox", { name: /Quantity/ }).fill("5");
    await expect(issueDialog.getByText("Available for this operation", { exact: true })).toBeVisible();
    await expect(issueDialog.getByText("Requested quantity exceeds currently available stock", { exact: true })).toHaveCount(0);
    const issueRequest = page.waitForRequest(request => request.url().endsWith("/issues/batch") && request.method() === "POST");
    const issueResponsePromise = page.waitForResponse(response => response.url().endsWith("/issues/batch") && response.request().method() === "POST");
    await issueDialog.getByRole("button", { name: "Confirm Issue", exact: true }).click();
    const issueRequestData = await issueRequest;
    expect(issueRequestData.postDataJSON().lines[0].movement).toMatchObject({ projectId: project!.projectId, enteredQuantity: 5 });
    const issueBody = await (await issueResponsePromise).json() as { operations: Array<{ operationId: string; status: string }> };
    expect(issueBody.operations).toHaveLength(1);
    expect(issueBody.operations[0]!.status).toBe("Confirmed");
    const issueLink = await linkInventoryOperation(issueBody.operations[0]!.operationId, "site-issue-" + suffix);
    expect(issueLink.status(), await issueLink.text()).toBe(201);
    expect(await stockBalances()).toBe(availableAfterReceipt - 5);
    const reversalKey = "site-issue-reversal-" + suffix;
    const reversal = await page.request.post(inventoryBase + "/operations/reverse", {
      data: {
        operationId: issueBody.operations[0]!.operationId,
        operationalDate: today,
        postingDate: today,
        idempotencyKey: reversalKey
      },
      headers: { ...inventoryHeaders, "X-CSRF-TOKEN": await csrfToken(), "X-Idempotency-Key": reversalKey }
    });
    expect(reversal.status(), await reversal.text()).toBe(201);
    expect(await stockBalances()).toBe(availableAfterReceipt);
    const durableInventoryLinks = await page.request.get(ownerLinksUrl);
    expect(durableInventoryLinks.ok()).toBeTruthy();
    const linkedSources = await durableInventoryLinks.json() as Array<{ siteId: string; projectId: string; sourceId: string; state: string }>;
    expect(linkedSources).toEqual(expect.arrayContaining([
      expect.objectContaining({ siteId: site!.id, projectId: project!.projectId, sourceId: receiptBody.operations[0]!.operationId, state: "Confirmed" }),
      expect.objectContaining({ siteId: site!.id, projectId: project!.projectId, sourceId: issueBody.operations[0]!.operationId, state: "Reversed" })
    ]));
    await page.goto("/construction/sites/" + site!.id);
    const receiptRow = page.getByRole("row").filter({ hasText: "Confirmed stock movement" }).filter({ hasText: "· 12" }).first();
    const reversedIssueRow = page.getByRole("row").filter({ hasText: "Stock movement reversed" }).first();
    await expect(receiptRow.getByRole("cell").nth(2)).toHaveText("Confirmed");
    await expect(reversedIssueRow.getByRole("cell").nth(2)).toHaveText("Reversed");
    await screenshot(page, "06-site-owner-material-workflows-en.png");

    const orderId = createdOrderId;
    const orderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId);
    expect(orderDetailResponse.ok()).toBeTruthy();
    const order = await orderDetailResponse.json() as { version: number; state: string; projectId: string; lines: Array<{ description: string }> };
    expect(order.projectId).toBe(project!.projectId);
    const description = order.lines[0]!.description;
    if (order.state === "Draft" || order.state === "PendingApproval") {
      const approval = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId + "/approve", {
        data: { version: order.version, idempotencyKey: "site-owner-approve-" + suffix }, headers: { "X-CSRF-TOKEN": await csrfToken() }
      });
      expect(approval.ok(), await approval.text()).toBeTruthy();
    }
    const orderReferencesResponse = await page.request.get(api + "/references/purchase-orders?projectId=" + project!.projectId + "&search=" + encodeURIComponent(description));
    expect(orderReferencesResponse.ok()).toBeTruthy();
    const orderReferences = await orderReferencesResponse.json() as Array<{ id: string; name: string }>;
    expect(orderReferences).toContainEqual(expect.objectContaining({ id: orderId, name: expect.stringContaining(description) }));

    const sitePageResponse = page.waitForResponse(response => response.request().method() === "GET" && response.url().endsWith("/sites/" + site!.id));
    await page.goto("/construction/sites/" + site!.id);
    expect((await sitePageResponse).ok()).toBeTruthy();
    await page.getByRole("button", { name: "Link purchase or stock record", exact: true }).waitFor({ state: "visible", timeout: 30_000 });
    await page.getByRole("button", { name: "Link purchase or stock record", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel("Source type", { exact: true }).click();
    await page.getByRole("option", { name: "Approved purchase order", exact: true }).click();
    const sourceRecordCombo = dialog.getByRole("combobox", { name: /Source record/ });
    const pickerReferenceResponse = page.waitForResponse(response => {
      if (response.request().method() !== "GET") return false;
      const requestUrl = new URL(response.url());
      return requestUrl.pathname.includes("/references/purchase-orders") && requestUrl.searchParams.get("search") === description;
    }, { timeout: 30_000 });
    await sourceRecordCombo.fill(description);
    const pickerReferences = await pickerReferenceResponse;
    expect(pickerReferences.ok(), await pickerReferences.text()).toBeTruthy();
    const pickerOptions = await pickerReferences.json() as Array<{ id: string; name: string }>;
    expect(pickerOptions).toContainEqual(expect.objectContaining({ id: orderId, name: expect.stringContaining(description) }));
    await sourceRecordCombo.press("ArrowDown");
    const orderOption = page.getByRole("option").filter({ hasText: description }).first();
    await expect(orderOption).toBeVisible();
    await orderOption.click();
    const linkResponsePromise = page.waitForResponse(response =>
      response.request().method() === "POST" && response.url().endsWith("/sites/" + site!.id + "/owner-source-links"));
    await dialog.getByRole("button", { name: "Link purchase or stock record", exact: true }).click();
    expect((await linkResponsePromise).status()).toBe(201);
    await page.reload();
    const ownerLinksResponse = await page.request.get(ownerLinksUrl);
    expect(ownerLinksResponse.ok()).toBeTruthy();
    const ownerLinks = await ownerLinksResponse.json() as Array<{ siteId: string; projectId: string; sourceType: string; sourceId: string; displayName: string }>;
    expect(ownerLinks).toContainEqual(expect.objectContaining({ siteId: site!.id, projectId: project!.projectId,
      sourceType: "purchase-order", sourceId: orderId, displayName: expect.stringContaining(description) }));
    const linkedOrderRow = page.getByRole("row").filter({ hasText: description }).filter({ hasText: "Approved" });
    await expect(linkedOrderRow).toBeVisible();
    await expect(linkedOrderRow.getByRole("cell").nth(2)).toHaveText("Approved");
    await linkedOrderRow.scrollIntoViewIfNeeded();
    await screenshot(page, "07-site-owner-purchase-order-en.png");

    const approvedOrderDetailResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId);
    expect(approvedOrderDetailResponse.ok()).toBeTruthy();
    const approvedOrderDetail = await approvedOrderDetailResponse.json() as { version: number; lines: Array<{ id: string; productVariantId: string; unitOfMeasureId: string }> };
    expect(approvedOrderDetail.lines).toHaveLength(1);
    const receivePurchaseOrderResponse = await page.request.post("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders/" + orderId + "/receive", {
      data: { legalEntityId: entityId, version: approvedOrderDetail.version, idempotencyKey: "site-owner-receive-" + suffix,
        operationalDate: today, postingDate: today, lines: [{ purchaseOrderLineId: approvedOrderDetail.lines[0]!.id,
          productVariantId: approvedOrderDetail.lines[0]!.productVariantId, warehouseId: warehouse!.id,
          unitOfMeasureId: approvedOrderDetail.lines[0]!.unitOfMeasureId, quantity: 1 }] },
      headers: { "X-CSRF-TOKEN": await csrfToken() }
    });
    expect(receivePurchaseOrderResponse.status(), await receivePurchaseOrderResponse.text()).toBe(201);
    const stockBeforeSupplierReturn = await stockBalances();

    const returnOrdersResponse = await page.request.get("/api/v1/purchasing/legal-entities/" + entityId + "/purchase-orders?page=1&pageSize=50");
    expect(returnOrdersResponse.ok()).toBeTruthy();
    const returnOrders = await returnOrdersResponse.json() as { items: Array<{ id: string }> };
    expect(returnOrders.items[0]?.id).toBe(orderId);
    const returnAccessResponse = await page.request.get("/api/v1/authorization/effective-access?legalEntityId=" + entityId);
    expect(returnAccessResponse.ok()).toBeTruthy();
    const returnAccess = await returnAccessResponse.json() as { permissions: string[] };
    expect(returnAccess.permissions).toContain("purchasing.return.approve");
    expect(returnAccess.permissions).toContain("purchasing.return.execute");
    await page.goto("/purchasing/returns");
    await expect(page.getByTestId("purchasing-returns-page")).toBeVisible();
    const returnAction = page.getByRole("button", { name: "Create return request", exact: true }).first();
    await expect(returnAction).toBeVisible();
    await returnAction.click();
    const returnDialog = page.getByRole("dialog");
    await returnDialog.getByPlaceholder("Provide detailed return reason...", { exact: true }).fill("Damaged packaging at site delivery");
    await returnDialog.getByLabel("Return to warehouse", { exact: true }).selectOption(warehouse!.id);
    await expect(returnDialog.getByRole("spinbutton")).toHaveValue("1");
    const createReturnResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/purchase-orders/" + orderId + "/returns"));
    await returnDialog.getByRole("button", { name: "Save return request", exact: true }).click();
    const createReturnHttp = await createReturnResponse;
    expect(createReturnHttp.status(), await createReturnHttp.text()).toBe(201);
    const supplierReturnId = String(await createReturnHttp.json());
    await expect(returnDialog.getByText("Draft", { exact: true })).toBeVisible();
    await expect(returnDialog.getByRole("button", { name: "Approve return request", exact: true })).toBeVisible();
    await screenshot(page, "08-supplier-return-draft-en.png");
    const approveReturnResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/returns/" + supplierReturnId + "/approve"));
    await returnDialog.getByRole("button", { name: "Approve return request", exact: true }).click();
    expect((await approveReturnResponse).ok()).toBeTruthy();
    await expect(returnDialog.getByText("Approved", { exact: true })).toBeVisible();
    await expect(returnDialog.getByRole("button", { name: "Execute physical return", exact: true })).toBeVisible();
    const executeReturnResponse = page.waitForResponse(response => response.request().method() === "POST" &&
      response.url().endsWith("/returns/" + supplierReturnId + "/execute"));
    await returnDialog.getByRole("button", { name: "Execute physical return", exact: true }).click();
    const executedReturnHttp = await executeReturnResponse;
    expect(executedReturnHttp.ok(), await executedReturnHttp.text()).toBeTruthy();
    const executedReturn = await executedReturnHttp.json() as { state: string };
    expect(executedReturn.state).toBe("Executed");
    expect(await stockBalances()).toBe(stockBeforeSupplierReturn - 1);
    await expect(returnDialog.getByText("Executed", { exact: true })).toBeVisible();
    await screenshot(page, "09-supplier-return-executed-en.png");
  });
});
