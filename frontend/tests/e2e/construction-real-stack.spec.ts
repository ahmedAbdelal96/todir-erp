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
    const emptyProjectId = String((await newProjectResponse.json() as { id: string }).id);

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
      await page.goto("/construction/statements?projectId=" + emptyProjectId);
      await expect(page.getByText("Financial figures are restricted for your role.", { exact: true })).toBeVisible();
      await expect(page.getByText("Partial", { exact: true })).toBeVisible();
      const statementDataResponse = await page.request.get(api + "/statements?projectId=" + emptyProjectId + "&refresh=true");
      expect(statementDataResponse.ok()).toBeTruthy();
      const restrictedStatement = await statementDataResponse.json() as { coverage: string; issues: string[]; values: Array<{ kind: string }> };
      expect(restrictedStatement.coverage).toBe("Partial");
      expect(restrictedStatement.issues).toContain("FinancialFiguresRestricted");
      expect(restrictedStatement.values.every(value => value.kind === "ActivityCount")).toBe(true);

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

  test("portfolio, statement refresh and Arabic mobile layout", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page, "ar");
    await page.goto("/construction/portfolio");
    await expect(page.locator("h1")).toHaveText("محفظة المقاولات");
    const portfolio = await page.request.get(api + "/portfolio");
    expect(portfolio.ok()).toBeTruthy();
    const projects = await portfolio.json() as Array<{ projectId: string; number: string; name: string }>;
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
    const sourceAction = page.getByRole("button", { name: "عرض المصادر", exact: true }).first();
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
    const statementTable = page.getByRole("table", { name: "كشوف الحساب والمتابعة" });
    const statementTableWidth = await statementTable.evaluate(table => table.getBoundingClientRect().width);
    const statementCellTextFlow = await statementTable.locator("tbody td").first().evaluate(cell => getComputedStyle(cell).whiteSpace);
    expect(statementTableWidth).toBeGreaterThanOrEqual(760);
    expect(statementCellTextFlow).toBe("nowrap");
    await screenshot(page, "03-statement-mobile-ar.png");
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
    await expect(page.getByRole("row").filter({ hasText: "Site handover materials" })).toBeVisible();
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
    await expect(page.getByRole("link", { name: "Record site expense", exact: true })).toHaveCount(0);
    const saved = await page.request.get(api + "/sites/" + id);
    expect(saved.ok()).toBeTruthy();
    const savedSite = await saved.json() as { state: string; handover?: { handedOverOn: string; recipient: string; workScope: string; evidenceFileRefs: string[]; unresolvedItems: string[]; outstandingContractualObligations: string[] } };
    expect(savedSite.state).toBe("Completed");
    expect(savedSite.handover?.recipient).toBe("Client site representative");
    expect(savedSite.handover?.workScope).toBe("Completed foundation and structural work");
    expect(savedSite.handover?.evidenceFileRefs).toHaveLength(1);
    expect(savedSite.handover?.unresolvedItems).toContain("Final paint inspection");
    expect(savedSite.handover?.outstandingContractualObligations).toContain("Retention release remains subject to contract");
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
    const correctedSite = await corrected.json() as { state: string; handover?: { revision: number; workScope: string; evidenceFileRefs: string[]; unresolvedItems: string[]; correctionReason?: string } };
    expect(correctedSite.state).toBe("Completed");
    expect(correctedSite.handover?.revision).toBe(2);
    expect(correctedSite.handover?.workScope).toBe("Completed foundation, structural work and stair core");
    expect(correctedSite.handover?.evidenceFileRefs).toEqual(savedSite.handover!.evidenceFileRefs);
    expect(correctedSite.handover?.unresolvedItems).toContain("As-built drawings pending");
    expect(correctedSite.handover?.correctionReason).toBe("Clarified scope after joint inspection");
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
    const project = (await portfolioResponse.json() as Array<{ projectId: string; number: string }>).find(item => item.number === "PRJ-C01");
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
    const activityStatementBody = await activityStatement.json() as { values: Array<{ kind: string; category: string; sourceModule: string }> };
    expect(activityStatementBody.values).toEqual(expect.arrayContaining([
      expect.objectContaining({ kind: "ActivityCount", category: "Labor", sourceModule: "construction" }),
      expect.objectContaining({ kind: "ActivityCount", category: "Equipment", sourceModule: "construction" })
    ]));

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
