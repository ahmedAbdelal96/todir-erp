import { expect, test, type Page } from "@playwright/test";
import { execFileSync } from "node:child_process";
import * as fs from "node:fs";
import * as path from "node:path";

const password = process.env["SEED_DEFAULT_PASSWORD"];
if (!password) {
  throw new Error("SEED_DEFAULT_PASSWORD is required for the inventory real-stack acceptance suite.");
}

const screenshotDirectory = path.resolve(process.env["INVENTORY_ACCEPTANCE_SCREENSHOTS"]
  ?? path.resolve(process.cwd(), "../artifacts/inventory-implementation-20261208/screenshots"));
fs.mkdirSync(screenshotDirectory, { recursive: true });

async function loginAs(page: Page, email = "admin@atlas.com", allowTransferLanding = false): Promise<void> {
  await page.goto("/inventory");
  const loginHeading = page.getByRole("heading", { name: /تسجيل الدخول|Sign in/, exact: true });
  const arabicInventoryHeading = page.getByRole("heading", { name: "المخزون المستودعي", exact: true });
  const englishInventoryHeading = page.getByRole("heading", { name: "Warehouse Inventory", exact: true });
  await expect(loginHeading.or(arabicInventoryHeading).or(englishInventoryHeading)).toBeVisible();
  if (await loginHeading.isVisible().catch(() => false)) {
    await page.getByPlaceholder("name@company.com", { exact: true }).fill(email);
    await page.getByPlaceholder("••••••••••••", { exact: true }).fill(password!);
    const loginResponse = page.waitForResponse(response => response.url().includes("/api/v1/auth/login"));
    await page.getByRole("button", { name: /تسجيل الدخول|Sign in/, exact: true }).click();
    const response = await loginResponse;
    if (response.status() !== 200) {
      throw new Error(`Inventory login failed with HTTP ${response.status()}.`);
    }
    await page.waitForTimeout(500);
    if (await loginHeading.isVisible().catch(() => false)) {
      await page.reload();
    }
  }
  const transferHeading = page.getByRole("heading", { name: "التحويلات المستودعية", exact: true });
  const allowedLanding = allowTransferLanding
    ? arabicInventoryHeading.or(englishInventoryHeading).or(transferHeading)
    : arabicInventoryHeading.or(englishInventoryHeading);
  await expect(allowedLanding).toBeVisible();
  if (await englishInventoryHeading.isVisible().catch(() => false)) {
    const preferenceSave = page.waitForResponse(response => response.url().endsWith("/api/v1/me/preferences") && response.request().method() === "PATCH");
    await page.getByRole("button", { name: "Switch to Arabic", exact: true }).click();
    expect((await preferenceSave).status()).toBeLessThan(300);
    await expect(arabicInventoryHeading).toBeVisible();
  }
}

async function login(page: Page): Promise<void> {
  await loginAs(page);
}

async function capture(page: Page, name: string, fullPage = true): Promise<void> {
  await page.screenshot({ path: path.join(screenshotDirectory, name), fullPage });
}

async function postInventory<T>(page: Page, entityId: string, route: string, data: unknown): Promise<T> {
  const csrfResponse = await page.request.get("/api/v1/auth/csrf");
  expect(csrfResponse.status()).toBe(200);
  const { token } = await csrfResponse.json() as { token: string };
  const response = await page.request.post(`/api/v1/inventory/legal-entities/${entityId}/${route}`, {
    headers: { "X-CSRF-TOKEN": token },
    data
  });
  const body = await response.text();
  expect(response.status(), `${route}: ${body}`).toBeGreaterThanOrEqual(200);
  expect(response.status(), `${route}: ${body}`).toBeLessThan(300);
  return JSON.parse(body) as T;
}

async function putInventory<T>(page: Page, entityId: string, route: string, data: unknown): Promise<T> {
  const csrfResponse = await page.request.get("/api/v1/auth/csrf");
  expect(csrfResponse.status()).toBe(200);
  const { token } = await csrfResponse.json() as { token: string };
  const response = await page.request.put(`/api/v1/inventory/legal-entities/${entityId}/${route}`, {
    headers: { "X-CSRF-TOKEN": token },
    data
  });
  const body = await response.text();
  expect(response.status(), `${route}: ${body}`).toBeGreaterThanOrEqual(200);
  expect(response.status(), `${route}: ${body}`).toBeLessThan(300);
  return JSON.parse(body) as T;
}

async function getInventory<T>(page: Page, entityId: string, route: string): Promise<T> {
  const response = await page.request.get(`/api/v1/inventory/legal-entities/${entityId}/${route}`, {
    headers: { "X-Legal-Entity-Id": entityId }
  });
  const body = await response.text();
  expect(response.status(), `${route}: ${body}`).toBe(200);
  if (body.trim() === "") return null as T;
  return JSON.parse(body) as T;
}

async function getWarehouseOnHandByStatus(page: Page, entityId: string, variantId: string, warehouseId: string): Promise<Record<string, number>> {
  const balances = await getInventory<readonly { stockStatus: string; onHandBaseQuantity: number }[]>(
    page,
    entityId,
    `balances?productVariantId=${variantId}&warehouseId=${warehouseId}&limit=500`
  );
  return balances.reduce<Record<string, number>>((totals, balance) => {
    totals[balance.stockStatus] = (totals[balance.stockStatus] ?? 0) + balance.onHandBaseQuantity;
    return totals;
  }, {});
}

async function getWarehouseAvailable(page: Page, entityId: string, variantId: string, warehouseId: string): Promise<number> {
  const balances = await getInventory<readonly { stockStatus: string; availableBaseQuantity: number }[]>(page, entityId,
    `balances?productVariantId=${variantId}&warehouseId=${warehouseId}&limit=500`);
  return balances.filter(balance => balance.stockStatus === "Available").reduce((total, balance) => total + balance.availableBaseQuantity, 0);
}

function executeDisposableAdminSql(sql: string): string {
  const connection = process.env["TODIR_P04_ADMIN_CONNECTION"];
  const container = process.env["TODIR_ACCEPTANCE_TEST_CONTAINER"];
  const database = process.env["TODIR_ACCEPTANCE_DATABASE"];
  const password = connection?.match(/(?:^|;)Password=([^;]*)/i)?.[1];
  if (!connection || !container || !database || !password) throw new Error("The disposable acceptance callback must provide its owned PostgreSQL admin connection and container identity.");
  return execFileSync("docker", ["exec", "-e", `PGPASSWORD=${password}`, container, "psql", "-U", "postgres", "-d", database, "-v", "ON_ERROR_STOP=1", "-Atqc", sql], { encoding: "utf8", windowsHide: true });
}

function grantDisposableAdminRoleToInventoryApprover(): void {
  const provisioned = executeDisposableAdminSql(`
    with target as (
      select m.tenant_id,m.id as membership_id
        from platform.membership m
        join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
       where lower(i.normalized_email)='inventory-approver@atlas.com'
    ), test_role as (
      insert into platform.role(tenant_id,id,code,name,is_active)
      select tenant_id,gen_random_uuid(),'acceptance_d13_d14','D13/D14 disposable acceptance',true from target limit 1
      on conflict (tenant_id,code) do update set is_active=true
      returning tenant_id,id
    ), permissions as (
      insert into platform.role_permission(tenant_id,role_id,permission_code)
      select r.tenant_id,r.id,p.code from test_role r cross join unnest(array[
        'platform.organization.read','catalog.product.read','manufacturing.read','manufacturing.cost.read','manufacturing.cost.manage',
        'inventory.stock.read','inventory.history.read','inventory.cost.read','inventory.valuation.read',
        'inventory.receipt.create','inventory.receipt.confirm','inventory.profile.manage',
        'inventory.revaluation.manage','inventory.revaluation.create','inventory.revaluation.approve'
      ]) as p(code)
      on conflict (tenant_id,role_id,permission_code) do update set permission_code=excluded.permission_code
      returning tenant_id,role_id
    ), assignment as (
      insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
      select t.tenant_id,t.membership_id,r.id,'Tenant',null from target t join test_role r using(tenant_id)
      on conflict (tenant_id,membership_id,role_id,scope_type,scope_id) do update set scope_id=excluded.scope_id
      returning membership_id
    )
    select (select count(*) from assignment)::text || '|' || (select count(*) from permissions)::text;
  `).trim();
  if (provisioned !== "1|15") throw new Error(`Could not provision the isolated D13/D14 approval actor: ${provisioned}`);
}

function grantDisposableAdjustmentApprovalToInventoryApprover(): void {
  const provisioned = executeDisposableAdminSql(`
    with target as (
      select m.tenant_id,m.id as membership_id
        from platform.membership m
        join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
       where lower(i.normalized_email)='inventory-approver@atlas.com'
    ), test_role as (
      insert into platform.role(tenant_id,id,code,name,is_active)
      select tenant_id,gen_random_uuid(),'acceptance_inventory_adjustment_approver','Inventory adjustment acceptance approver',true from target limit 1
      on conflict (tenant_id,code) do update set is_active=true
      returning tenant_id,id
    ), permissions as (
      insert into platform.role_permission(tenant_id,role_id,permission_code)
      select r.tenant_id,r.id,p.code from test_role r cross join unnest(array[
        'platform.organization.read','catalog.product.read','inventory.stock.read',
        'inventory.adjustment.approve','inventory.adjustment.post'
      ]) as p(code)
      on conflict (tenant_id,role_id,permission_code) do update set permission_code=excluded.permission_code
      returning tenant_id,role_id
    ), assignment as (
      insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
      select t.tenant_id,t.membership_id,r.id,'Tenant',null from target t join test_role r using(tenant_id)
      on conflict (tenant_id,membership_id,role_id,scope_type,scope_id) do update set scope_id=excluded.scope_id
      returning membership_id
    )
    select (select count(*) from assignment)::text || '|' || (select count(*) from permissions)::text;
  `).trim();
  if (provisioned !== "1|5") throw new Error(`Could not provision the isolated adjustment approver: ${provisioned}`);
}

function grantDisposableNoCostInventoryClerk(): void {
  const provisioned = executeDisposableAdminSql(`
    with target as (
      select m.tenant_id,m.id as membership_id
        from platform.membership m
        join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
       where lower(i.normalized_email)='inventory-approver@atlas.com'
    ), removed as (
      delete from platform.membership_role_assignment a using target t
       where a.tenant_id=t.tenant_id and a.membership_id=t.membership_id
       returning a.tenant_id,a.membership_id
    ), test_role as (
      insert into platform.role(tenant_id,id,code,name,is_active)
      select t.tenant_id,gen_random_uuid(),'acceptance_inventory_no_cost','Inventory clerk without valuation access',true
        from target t cross join (select count(*) from removed) completed
      on conflict (tenant_id,code) do update set is_active=true
      returning tenant_id,id
    ), permissions as (
      insert into platform.role_permission(tenant_id,role_id,permission_code)
      select r.tenant_id,r.id,p.code from test_role r cross join unnest(array[
        'platform.organization.read','catalog.product.read','inventory.stock.read',
        'inventory.history.read','inventory.receipt.create','inventory.receipt.confirm'
      ]) as p(code)
      on conflict (tenant_id,role_id,permission_code) do update set permission_code=excluded.permission_code
      returning tenant_id,role_id
    ), assignment as (
      insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
      select t.tenant_id,t.membership_id,r.id,'Tenant',null from target t join test_role r using(tenant_id)
      on conflict (tenant_id,membership_id,role_id,scope_type,scope_id) do update set scope_id=excluded.scope_id
      returning membership_id
    )
    select (select count(*) from assignment)::text || '|' || (select count(*) from permissions)::text;
  `).trim();
  if (provisioned !== "1|6") throw new Error(`Could not provision the no-cost Inventory actor: ${provisioned}`);
}

function readInventoryFinancialEffects(documentId: string): string {
  if (!/^[0-9a-f-]{36}$/i.test(documentId)) throw new Error("Inventory effect snapshot requires a canonical document identity.");
  return executeDisposableAdminSql(`WITH document_movements AS (
      SELECT tenant_id, legal_entity_id, id FROM business_inventory.stock_movement_entry
      WHERE source_module='inventory' AND source_document_id='${documentId}'::uuid
    ), document_valuations AS (
      SELECT v.* FROM business_inventory.valuation_entry v
      JOIN document_movements m ON m.tenant_id=v.tenant_id AND m.legal_entity_id=v.legal_entity_id AND m.id=v.movement_id
    )
    SELECT concat_ws('|',
      (SELECT count(*) FROM document_movements),
      (SELECT count(*) FROM document_valuations),
      (SELECT coalesce(sum(quantity_delta),0) FROM document_valuations),
      (SELECT coalesce(sum(value_delta),0) FROM document_valuations),
      (SELECT count(DISTINCT accounting_fact_id) FROM document_valuations WHERE accounting_fact_id IS NOT NULL),
      (SELECT count(*) FROM finance_ledger.journal_entry je JOIN document_valuations v ON v.tenant_id=je.tenant_id AND v.accounting_fact_id=je.fact_id),
      (SELECT count(*) FROM finance_ledger.journal_entry_line jl JOIN finance_ledger.journal_entry je ON je.tenant_id=jl.tenant_id AND je.legal_entity_id=jl.legal_entity_id AND je.id=jl.journal_entry_id JOIN document_valuations v ON v.tenant_id=je.tenant_id AND v.accounting_fact_id=je.fact_id)
    );`).trim();
}

function readInventoryIssuePurpose(documentId: string): string[] {
  if (!/^[0-9a-f-]{36}$/i.test(documentId)) throw new Error("Inventory issue purpose snapshot requires a canonical document identity.");
  const result = executeDisposableAdminSql(`SELECT coalesce(array_to_string(array_agg(DISTINCT reason_code ORDER BY reason_code),','),'') FROM business_inventory.inventory_operation WHERE source_module='inventory' AND source_document_id='${documentId}'::uuid;`).trim();
  return result ? result.split(",") : [];
}

function readInventoryMovementSummary(documentId: string): { movementCount: number; signedBaseQuantity: number } {
  if (!/^[0-9a-f-]{36}$/i.test(documentId)) throw new Error("Inventory movement snapshot requires a canonical document identity.");
  const result = executeDisposableAdminSql(`SELECT concat_ws('|',count(*),coalesce(sum(signed_base_quantity),0)) FROM business_inventory.stock_movement_entry WHERE source_module='inventory' AND source_document_id='${documentId}'::uuid;`).trim();
  const [count, quantity] = result.split("|").map(Number);
  return { movementCount: count ?? 0, signedBaseQuantity: quantity ?? 0 };
}

test.describe("Inventory operational excellence real stack", () => {
  test("D13 creates and independently approves a manufacturing output allocation policy", async ({ page, browser }) => {
    test.setTimeout(90_000);
    grantDisposableAdminRoleToInventoryApprover();
    await page.setViewportSize({ width: 1440, height: 1000 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    let policyListFailure: string | null = null;
    page.on("response", async response => {
      if (!response.url().includes("/output-cost-allocation-policies") || response.request().method() !== "GET" || response.status() < 400) return;
      policyListFailure = `${response.request().method()} ${response.url()} — HTTP ${response.status()}: ${(await response.text()).slice(0, 500)}`;
    });
    await page.goto("/manufacturing/costing");
    await expect(page.getByText("سياسات توزيع تكلفة الإنتاج على المخرجات", { exact: true })).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: "إعداد سياسة", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByRole("heading", { name: "إعداد سياسة توزيع تكلفة المخرجات", exact: true })).toBeVisible();
    const effectiveFrom = new Date(Date.now() + 14 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
    await dialog.getByLabel("سارية من تاريخ", { exact: true }).fill(effectiveFrom);
    const productPicker = dialog.getByRole("combobox", { name: "الصنف*", exact: true });
    await productPicker.fill("EG-1-0002");
    await page.getByRole("option").filter({ hasText: "EG-1-0002" }).first().click();
    const createResponsePromise = page.waitForResponse(response =>
      response.url().includes("/output-cost-allocation-policies") && response.request().method() === "POST");
    await dialog.getByRole("button", { name: "حفظ كمسودة", exact: true }).click();
    const createResponse = await createResponsePromise;
    expect(createResponse.status(), await createResponse.text()).toBe(201);
    const policy = await createResponse.json() as { id: string; legalEntityId: string; plantId: string; version: number; state: string; lines: readonly unknown[] };
    expect(policy.legalEntityId).toBe(entityId);
    expect(policy.state).toBe("Draft");
    expect(policy.lines).toHaveLength(1);
    expect(policyListFailure, "Manufacturing policy list API response").toBeNull();
    await expect(page.getByRole("row").filter({ hasText: effectiveFrom })).toContainText("مسودة بانتظار الاعتماد");
    await capture(page, "d13-policy-draft-ar.png", false);

    const approverPage = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
    try {
      await loginAs(approverPage, "inventory-approver@atlas.com");
      let approverPolicyListFailure: string | null = null;
      approverPage.on("response", async response => {
        if (!response.url().includes("/output-cost-allocation-policies") || response.request().method() !== "GET" || response.status() < 400) return;
        approverPolicyListFailure = `${response.request().method()} ${response.url()} — HTTP ${response.status()}: ${(await response.text()).slice(0, 500)}`;
      });
      await approverPage.goto("/manufacturing/costing");
      await expect.poll(() => approverPolicyListFailure, { timeout: 2_000 }).toBeNull();
      await expect(approverPage.getByRole("row").filter({ hasText: effectiveFrom })).toContainText("مسودة بانتظار الاعتماد");
      const approveResponsePromise = approverPage.waitForResponse(response =>
        response.url().endsWith(`/output-cost-allocation-policies/${policy.id}/approve`) && response.request().method() === "POST");
      await approverPage.getByRole("row").filter({ hasText: effectiveFrom }).getByRole("button", { name: "اعتماد السياسة", exact: true }).click();
      const approveResponse = await approveResponsePromise;
      expect(approveResponse.status(), await approveResponse.text()).toBe(200);
      await expect(approverPage.getByRole("row").filter({ hasText: effectiveFrom })).toContainText("معتمدة");
      const persisted = executeDisposableAdminSql(`
        select concat_ws('|',p.state,(p.created_by<>p.approved_by)::text,count(l.id)::text)
          from business_manufacturing.output_cost_allocation_policy p
          join business_manufacturing.output_cost_allocation_policy_line l on l.tenant_id=p.tenant_id and l.policy_id=p.id
         where p.id='${policy.id}'::uuid group by p.state,p.created_by,p.approved_by;
      `).trim();
      expect(persisted).toBe("Approved|true|1");
      await capture(approverPage, "d13-policy-approved-ar.png", false);
    } finally {
      await approverPage.close();
    }
    expect(entityId).toMatch(/^[0-9a-f-]{36}$/i);
  });

  test("D14 creates, independently approves, posts and persists a value correction", async ({ page, browser }) => {
    test.setTimeout(90_000);
    grantDisposableAdminRoleToInventoryApprover();
    await page.setViewportSize({ width: 1440, height: 1000 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const receiptFixture = executeDisposableAdminSql(`
      select concat_ws('|',p.sku,p.variant_id::text,le.base_currency_code)
        from foundation_catalog.catalog_search_projection p
        join platform.legal_entity le on le.tenant_id=p.tenant_id and le.id='${entityId}'::uuid
        left join business_inventory.product_inventory_profile ip on ip.tenant_id=p.tenant_id and ip.legal_entity_id=le.id and ip.product_variant_id=p.variant_id
       where p.status='Active' and p.sku is not null and ip.id is null
       order by p.sku limit 1;
    `).trim();
    expect(receiptFixture, "Development Seed must provide an active Catalog product without an Inventory profile").not.toBe("");
    const [sku, variantId, baseCurrency] = receiptFixture.split("|");
    expect(sku).toBeTruthy();
    const resolvedResponse = await page.request.get(`/api/v1/catalog/resolve/${sku}`, { headers: { "X-Legal-Entity-Id": entityId } });
    expect(resolvedResponse.status()).toBe(200);
    const resolvedProduct = await resolvedResponse.json() as { variantId: string; displayName: string; baseUomId: string };
    expect(resolvedProduct.variantId).toBe(variantId);
    const product = { sku: sku!, variantId: variantId!, displayName: resolvedProduct.displayName };
    const asOfDate = new Date().toISOString().slice(0, 10);
    const warehouseFixture = executeDisposableAdminSql(`
      select concat_ws('|',id::text,default_location_id::text)
        from business_inventory.warehouse
       where legal_entity_id='${entityId}'::uuid and status='Active'
       order by code limit 1;
    `).trim();
    const [warehouseId, locationId] = warehouseFixture.split("|");
    expect(warehouseId).toMatch(/^[0-9a-f-]{36}$/i);
    const profile = await putInventory<{ productVariantId: string }>(page, entityId,
      `profiles/${product.variantId}`, {
        productVariantId: product.variantId,
        state: "StockTracked",
        tracking: "Quantity",
        valuation: "Perpetual",
        costing: "MovingAverage",
        negativeStock: "Disallow",
        defaultWarehouseId: warehouseId,
        reservationMode: "Disabled"
      });
    expect(profile.productVariantId).toBe(product.variantId);
    const receiptDocumentId = crypto.randomUUID();
    const receiptLineId = crypto.randomUUID();
    const receipt = await postInventory<{ documentId: string; operations: readonly unknown[]; idempotentReplay: boolean }>(page, entityId,
      "receipts/batch", {
        documentId: receiptDocumentId,
        lines: [{
          lineId: receiptLineId,
          movement: {
            productVariantId: product.variantId,
            warehouseId,
            locationId: locationId === "" ? null : locationId,
            enteredUomId: resolvedProduct.baseUomId,
            enteredQuantity: 2,
            operationalDate: asOfDate,
            postingDate: asOfDate,
            idempotencyKey: `d14-browser-fixture:${receiptDocumentId}:${receiptLineId}`,
            sourceModule: "inventory",
            sourceDocumentId: receiptDocumentId,
            status: "Available",
            unitCost: 10,
            currencyCode: baseCurrency
          }
        }]
      });
    expect(receipt.documentId).toBe(receiptDocumentId);
    expect(receipt.operations).toHaveLength(1);
    expect(receipt.idempotentReplay).toBe(false);
    const expectedCarryingValue = 20;
    const expectedCurrency = baseCurrency;
    const productValuation = await getInventory<{ carryingValue: number; currencyCode: string }>(page, entityId,
      `products/${product.variantId}/valuation?asOfDate=${asOfDate}`);
    expect(productValuation.carryingValue).toBe(expectedCarryingValue);
    expect(productValuation.currencyCode).toBe(expectedCurrency);
    await page.getByRole("tab", { name: "السجل والتهيئة", exact: true }).click();
    await page.getByRole("tab", { name: "التقييم ومطابقة الأستاذ العام", exact: true }).click();
    await expect(page.locator("h3").filter({ hasText: "تصحيحات قيمة المخزون" })).toBeVisible();
    const productPicker = page.getByRole("combobox", { name: "اختيار المنتج أو الخدمة", exact: true });
    await productPicker.fill(product.sku);
    await page.getByRole("option").filter({ hasText: product.sku }).first().click();
    await expect(page.getByRole("button", { name: "طلب تصحيح قيمة", exact: true })).toBeEnabled({ timeout: 20_000 });
    const before = await getInventory<{ carryingValue: number; currencyCode: string }>(page, entityId,
      `products/${product.variantId}/valuation?asOfDate=${asOfDate}`);
    expect(before.carryingValue).toBe(expectedCarryingValue);
    expect(before.currencyCode).toBe(expectedCurrency);
    const correctionDialogPromise = page.getByRole("button", { name: "طلب تصحيح قيمة", exact: true }).click();
    await correctionDialogPromise;
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByRole("heading", { name: "طلب تصحيح قيمة المخزون", exact: true })).toBeVisible();
    await dialog.getByLabel("قيمة التصحيح (موجب للزيادة وسالب للتخفيض)", { exact: true }).fill("1.25");
    const createResponsePromise = page.waitForResponse(response => response.url().endsWith("/value-corrections") && response.request().method() === "POST");
    await dialog.getByRole("button", { name: "إرسال للاعتماد", exact: true }).click();
    const createResponse = await createResponsePromise;
    expect(createResponse.status(), await createResponse.text()).toBe(201);
    const correction = await createResponse.json() as { id: string; productVariantId: string; requestedSignedValueDelta: number; currencyCode: string; status: string; createdBy: string };
    expect(correction.productVariantId).toBe(product.variantId);
    expect(correction.requestedSignedValueDelta).toBe(1.25);
    expect(correction.currencyCode).toBe(before.currencyCode);
    expect(correction.status).toBe("PendingApproval");
    const correctionRow = page.getByRole("row").filter({ hasText: asOfDate }).filter({ hasText: "1.25" }).filter({ hasText: "مستند تكلفة معتمد" });
    await expect(correctionRow).toContainText("بانتظار الاعتماد");
    await expect(correctionRow).toContainText(product.displayName);
    await capture(page, "d14-value-correction-pending-ar.png", false);

    const approverPage = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
    try {
      await loginAs(approverPage, "inventory-approver@atlas.com");
      await approverPage.getByRole("tab", { name: "السجل والتهيئة", exact: true }).click();
      await approverPage.getByRole("tab", { name: "التقييم ومطابقة الأستاذ العام", exact: true }).click();
      const approverCorrectionRow = approverPage.getByRole("row").filter({ hasText: asOfDate }).filter({ hasText: "1.25" }).filter({ hasText: "مستند تكلفة معتمد" });
      await expect(approverCorrectionRow).toContainText("بانتظار الاعتماد");
      await expect(approverCorrectionRow).toContainText(product.displayName);
      const approveResponsePromise = approverPage.waitForResponse(response => response.url().endsWith(`/value-corrections/${correction.id}/approve`) && response.request().method() === "POST");
      await approverCorrectionRow.getByRole("button", { name: "اعتماد وترحيل", exact: true }).click();
      const approveResponse = await approveResponsePromise;
      expect(approveResponse.status(), await approveResponse.text()).toBe(200);
      await expect(approverCorrectionRow).toContainText("مرحل");
      const after = await getInventory<{ carryingValue: number; currencyCode: string }>(approverPage, entityId,
        `products/${product.variantId}/valuation?asOfDate=${asOfDate}`);
      expect(after.currencyCode).toBe(before.currencyCode);
      expect(after.carryingValue).toBe(before.carryingValue + 1.25);
      const persisted = executeDisposableAdminSql(`
        select concat_ws('|',c.requested_signed_value_delta::text,c.posted_signed_value_delta::text,
          (c.created_by<>e.actor_id)::text,(e.accounting_fact_id is not null)::text,cs.carrying_value::text)
          from business_inventory.inventory_value_correction c
          join business_inventory.inventory_value_correction_event e on e.tenant_id=c.tenant_id and e.legal_entity_id=c.legal_entity_id and e.correction_id=c.id and e.event_type='Posted'
          join business_inventory.cost_state cs on cs.tenant_id=c.tenant_id and cs.legal_entity_id=c.legal_entity_id and cs.product_variant_id=c.product_variant_id
         where c.id='${correction.id}'::uuid;
      `).trim();
      expect(persisted).toBe(`1.250000|1.250000|true|true|${(before.carryingValue + 1.25).toFixed(6)}`);
      const journal = executeDisposableAdminSql(`
        select concat_ws('|',count(distinct f.id),count(distinct je.id),count(jl.id),sum(jl.debit)::numeric(20,2),sum(jl.credit)::numeric(20,2))
          from business_inventory.inventory_value_correction_event e
          join finance_ledger.accounting_fact f on f.tenant_id=e.tenant_id and f.legal_entity_id=e.legal_entity_id and f.id=e.accounting_fact_id and f.status='Posted'
          join finance_ledger.journal_entry je on je.tenant_id=f.tenant_id and je.fact_id=f.id
          join finance_ledger.journal_entry_line jl on jl.tenant_id=je.tenant_id and jl.journal_entry_id=je.id
         where e.correction_id='${correction.id}'::uuid;
      `).trim();
      expect(journal).toBe("1|1|2|1.25|1.25");
      await capture(approverPage, "d14-value-correction-posted-ar.png", false);
    } finally {
      await approverPage.close();
    }
  });

  test("valuation reconciliation shows unavailable, loading, error, matched and actual difference states", async ({ page }) => {
    test.setTimeout(45_000);
    await page.setViewportSize({ width: 1440, height: 1000 });
    await login(page);

    type ReconciliationMode = "loading" | "unavailable" | "error" | "matched" | "difference";
    let mode: ReconciliationMode = "loading";
    let releaseLoading: (() => void) | undefined;
    await page.route("**/api/v1/inventory/legal-entities/*/reconciliation**", async route => {
      if (mode === "loading") {
        await new Promise<void>(resolve => { releaseLoading = resolve; });
        await route.fulfill({ status: 200, contentType: "application/json", body: "null" });
        return;
      }
      if (mode === "unavailable") {
        await route.fulfill({ status: 200, contentType: "application/json", body: "null" });
        return;
      }
      if (mode === "error") {
        await route.fulfill({ status: 503, contentType: "application/problem+json", body: JSON.stringify({ title: "Unavailable" }) });
        return;
      }
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          legalEntityId: "aad8a34b-344c-9e5b-8d58-57f182fc6528",
          asOfDate: new Date().toISOString().slice(0, 10),
          inventoryValue: mode === "matched" ? 100 : 112,
          ledgerValue: 100,
          difference: mode === "matched" ? 0 : 12,
          currencyCode: "EGP",
          status: mode === "matched" ? "Reconciled" : "Difference",
          diagnostics: mode === "matched" ? [] : ["inventory_ledger_balance_difference"]
        })
      });
    });

    await page.goto("/inventory");
    await page.getByRole("tab", { name: "السجل والتهيئة", exact: true }).click();
    await page.getByRole("tab", { name: "التقييم ومطابقة الأستاذ العام", exact: true }).click();
    await expect(page.getByText("جارٍ تحميل المطابقة", { exact: true })).toBeVisible();
    releaseLoading?.();
    await expect(page.getByText("بيانات المطابقة غير متاحة", { exact: true })).toBeVisible();
    await expect(page.getByText("يوجد فارق يتطلب المراجعة", { exact: true })).toHaveCount(0);

    mode = "error";
    await page.reload();
    await expect(page.getByText("تعذر تحميل المطابقة", { exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "إعادة المحاولة", exact: true })).toBeVisible();

    mode = "matched";
    await page.getByRole("button", { name: "إعادة المحاولة", exact: true }).click();
    await expect(page.getByText("مطابق تماماً", { exact: true })).toBeVisible();
    await expect(page.getByText("يوجد فارق يتطلب المراجعة", { exact: true })).toHaveCount(0);

    mode = "difference";
    await page.reload();
    await expect(page.getByText("يوجد فارق يتطلب المراجعة", { exact: true })).toBeVisible();
    await expect(page.getByText("12.00", { exact: false }).first()).toBeVisible();
  });

  test("adjustment queue supports independent approval, posting, refresh, and stock reconciliation", async ({ page, browser }) => {
    test.setTimeout(60_000);
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const warehouses = await getInventory<readonly { id: string; code: string; status: string }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    expect(warehouse, "Development Seed must provide an active main warehouse").toBeDefined();
    const policy = await putInventory<{ adjustmentApprovalMode: string }>(page, entityId, "policy", {
      adjustmentApprovalMode: "ApprovalRequired",
      separationOfDuties: true,
      operationalCutoffDate: null
    });
    expect(policy.adjustmentApprovalMode).toBe("ApprovalRequired");
    const catalogResponse = await page.request.get("/api/v1/catalog/resolve/EG-1-0002", {
      headers: { "X-Legal-Entity-Id": entityId }
    });
    expect(catalogResponse.status()).toBe(200);
    const product = await catalogResponse.json() as { variantId: string; displayName: string; sku: string; baseUomId: string };
    const seededLots = await getInventory<readonly { id: string; productVariantId: string; lotNumber: string; status: string }[]>(page, entityId, "lots?limit=500");
    const adjustmentLot = seededLots.find(item => item.productVariantId === product.variantId && item.lotNumber === "LOT-SEED-001" && item.status === "Active");
    expect(adjustmentLot, "Development Seed must provide the active tracked lot used by this adjustment").toBeDefined();
    const before = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);
    const operationalDate = new Date().toISOString().slice(0, 10);
    const adjustment = await postInventory<{ id: string; status: string; operationalDate: string }>(page, entityId,
      "adjustment-requests", {
        productVariantId: product.variantId,
        warehouseId: warehouse!.id,
        locationId: null,
        enteredUomId: product.baseUomId,
        quantity: 1,
        direction: "Increase",
        reason: "FoundStock",
        lotId: adjustmentLot!.id,
        operationalDate,
        postingDate: operationalDate,
        idempotencyKey: `inventory-adjustment-queue:${crypto.randomUUID()}`
      });
    expect(adjustment.status).toBe("PendingApproval");

    await page.goto("/inventory/adjustments");
    await expect(page.getByTestId("inventory-adjustments-page")).toBeVisible();
    await expect(page.getByText("تسجيل تسويات الزيادة أو النقصان وتوثيق أسبابها قبل ترحيل أثرها على الرصيد.", { exact: true })).toBeVisible();
    const persistedRequests = await getInventory<readonly { id: string; operationalDate: string; status: string }[]>(page, entityId,
      "adjustment-requests?limit=200");
    const persisted = persistedRequests.find(item => item.id === adjustment.id);
    expect(persisted).toMatchObject({ operationalDate, status: adjustment.status });
    const row = page.getByRole("row").filter({ hasText: product.sku }).last();
    await expect(row).toBeVisible({ timeout: 15_000 });
    await expect(row).toContainText(/[0-9٠-٩]{1,2}\D+[0-9٠-٩]{1,2}\D+[0-9٠-٩]{4}/);
    const rowText = await row.innerText();
    expect(rowText).not.toContain(adjustment.id);
    expect(rowText).not.toMatch(/[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}/i);
    await capture(page, "inventory-adjustment-queue-business-context-ar.png", false);
    const preferenceSave = page.waitForResponse(response => response.url().endsWith("/api/v1/me/preferences") && response.request().method() === "PATCH");
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية", exact: true }).click();
    expect((await preferenceSave).status()).toBeLessThan(300);
    await expect(page.getByRole("heading", { name: "Inventory Adjustments", exact: true, level: 1 })).toBeVisible();
    await expect(page.getByText("Record stock increases or decreases and document the reason before posting the balance change.", { exact: true })).toBeVisible();
    await capture(page, "inventory-adjustment-queue-business-context-en.png", false);

    const approverPage = await browser.newPage({ viewport: { width: 1280, height: 900 } });
    try {
      grantDisposableAdjustmentApprovalToInventoryApprover();
      await loginAs(approverPage, "inventory-approver@atlas.com");
      await approverPage.goto("/inventory/adjustments");
      const approverRow = approverPage.getByRole("row").filter({ hasText: product.sku }).last();
      await expect(approverRow).toContainText("بانتظار الاعتماد", { timeout: 15_000 });
      await expect(approverRow.getByRole("button", { name: "اعتماد التسوية", exact: true })).toBeVisible();

      const approvalResponse = approverPage.waitForResponse(response =>
        response.url().endsWith(`/adjustment-requests/${adjustment.id}/approve`) && response.request().method() === "POST");
      await approverRow.getByRole("button", { name: "اعتماد التسوية", exact: true }).click();
      expect((await approvalResponse).status()).toBe(200);
      await expect(approverRow).toContainText("معتمد", { timeout: 15_000 });

      const postingResponse = approverPage.waitForResponse(response =>
        response.url().endsWith(`/adjustment-requests/${adjustment.id}/post`) && response.request().method() === "POST");
      await approverRow.getByRole("button", { name: "ترحيل وتأثير المخزون", exact: true }).click();
      const posting = await postingResponse;
      const postingBody = await posting.text();
      expect(posting.status(), postingBody).toBe(201);
      const postedOperation = JSON.parse(postingBody) as { operationId: string; movementIds: readonly string[] };
      expect(postedOperation.operationId).toMatch(/^[0-9a-f-]{36}$/i);
      expect(postedOperation.movementIds).toHaveLength(1);

      await approverPage.reload();
      const postedRow = approverPage.getByRole("row").filter({ hasText: product.sku }).last();
      await expect(postedRow).toContainText("مرحل");
      const persistedRequests = await getInventory<readonly { id: string; status: string }[]>(approverPage, entityId,
        "adjustment-requests?limit=200");
      expect(persistedRequests.find(item => item.id === adjustment.id)?.status).toBe("Posted");
      const after = await getWarehouseOnHandByStatus(approverPage, entityId, product.variantId, warehouse!.id);
      expect(after.Available ?? 0).toBe((before.Available ?? 0) + 1);
      await capture(approverPage, "inventory-adjustment-queue-posted-ar.png", false);
    } finally {
      await approverPage.close();
    }
  });

  test("cost-restricted clerk can complete a receipt without cost fields or valuation disclosure", async ({ page }) => {
    grantDisposableNoCostInventoryClerk();
    await loginAs(page, "inventory-approver@atlas.com");
    const entityId = await page.locator("#entity-select").inputValue();
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    expect(warehouse).toBeDefined();
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers: { "X-Legal-Entity-Id": entityId } });
    expect(productResponse.status()).toBe(200);
    const product = await productResponse.json() as { variantId: string; sku: string };
    const before = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);

    const valuationResponse = await page.request.get(
      `/api/v1/inventory/legal-entities/${entityId}/products/${product.variantId}/valuation?asOfDate=${new Date().toISOString().slice(0, 10)}`,
      { headers: { "X-Legal-Entity-Id": entityId } }
    );
    expect(valuationResponse.status()).toBe(403);
    const deniedBody = await valuationResponse.text();
    expect(deniedBody).not.toContain("carryingValue");
    expect(deniedBody).not.toContain("unitCost");

    await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByRole("heading", { name: "إذن استلام بضاعة جديد", exact: true })).toBeVisible();
    await expect(dialog.getByLabel("تكلفة الوحدة", { exact: true })).toHaveCount(0);
    await expect(dialog.getByLabel("العملة", { exact: true })).toHaveCount(0);
    await dialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption(warehouse!.id);
    const line = dialog.getByRole("region", { name: "السطر 1", exact: true });
    await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill(product.sku);
    await page.getByRole("option").filter({ hasText: product.sku }).first().click();
    await line.getByRole("spinbutton", { name: /الكمية/ }).fill("1");
    await expect(dialog.getByLabel("تكلفة الوحدة", { exact: true })).toHaveCount(0);
    const responsePromise = page.waitForResponse(response => response.url().endsWith("/receipts/batch") && response.request().method() === "POST");
    await dialog.getByRole("button", { name: "تأكيد الاستلام", exact: true }).click();
    const response = await responsePromise;
    const responseText = await response.text();
    expect(response.status(), responseText).toBe(201);
    const receipt = JSON.parse(responseText) as { documentId: string; operations: readonly unknown[] };
    expect(receipt.operations).toHaveLength(1);
    expect(responseText).not.toMatch(/"(?:unitCost|carryingValue|valuationAmount)"/i);
    const movement = readInventoryMovementSummary(receipt.documentId);
    expect(movement).toEqual({ movementCount: 1, signedBaseQuantity: 1 });
    const history = await getInventory<{ items: readonly { sourceDocumentId?: string | null }[] }>(
      page, entityId, `history?productVariantId=${product.variantId}&warehouseId=${warehouse!.id}&limit=100`
    );
    expect(history.items.some(item => item.sourceDocumentId === receipt.documentId)).toBe(true);
    const balancesExport = await page.request.get(
      `/api/v1/inventory/legal-entities/${entityId}/balances/export?productVariantId=${product.variantId}&warehouseId=${warehouse!.id}`,
      { headers: { "X-Legal-Entity-Id": entityId } }
    );
    expect(balancesExport.status()).toBe(200);
    const balancesCsv = await balancesExport.text();
    expect(balancesCsv).toContain("OnHandBaseQuantity");
    expect(balancesCsv).not.toMatch(/CarryingValue|UnitCost|CurrencyCode|Valuation/i);
    const historyExport = await page.request.get(
      `/api/v1/inventory/legal-entities/${entityId}/history/export?productVariantId=${product.variantId}&warehouseId=${warehouse!.id}`,
      { headers: { "X-Legal-Entity-Id": entityId } }
    );
    expect(historyExport.status()).toBe(200);
    const historyCsv = await historyExport.text();
    expect(historyCsv).toContain("SourceDocumentId");
    expect(historyCsv).not.toMatch(/CarryingValue|UnitCost|CurrencyCode|Valuation/i);
    const valuationExport = await page.request.get(
      `/api/v1/inventory/legal-entities/${entityId}/valuation/export?asOfDate=${new Date().toISOString().slice(0, 10)}`,
      { headers: { "X-Legal-Entity-Id": entityId } }
    );
    expect(valuationExport.status()).toBe(403);
    expect(await valuationExport.text()).not.toMatch(/CarryingValue|UnitCost|CurrencyCode/i);
    const after = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);
    expect(after.Available ?? 0).toBe((before.Available ?? 0) + 1);
    await capture(page, "cost-restricted-receipt-no-cost-fields-ar.png", false);
    await page.keyboard.press("Escape");
  });

  test("manual reservation recovers an uncertain commit without duplicating it or exposing source UUIDs", async ({ page }) => {
    test.setTimeout(60_000);
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const warehouses = await getInventory<readonly { id: string; code: string; status: string }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    expect(warehouse).toBeDefined();
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers: { "X-Legal-Entity-Id": entityId } });
    expect(productResponse.status()).toBe(200);
    const product = await productResponse.json() as { variantId: string; sku: string; displayName: string };
    const before = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);
    const beforeAvailable = await getWarehouseAvailable(page, entityId, product.variantId, warehouse!.id);

    let reservationPostCount = 0;
    let firstRequest: Record<string, unknown> | undefined;
    let replayRequest: Record<string, unknown> | undefined;
    await page.route("**/api/v1/inventory/legal-entities/*/reservations", async route => {
      if (route.request().method() === "POST") {
        reservationPostCount += 1;
        if (reservationPostCount === 1) {
          firstRequest = route.request().postDataJSON() as Record<string, unknown>;
          const committed = await route.fetch();
          expect(committed.status()).toBeLessThan(300);
          await route.abort();
          return;
        }
        replayRequest = route.request().postDataJSON() as Record<string, unknown>;
      }
      await route.continue();
    });

    await page.goto("/inventory?view=reservations");
    await page.getByRole("button", { name: /إنشاء حجز يدوي/ }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByRole("button", { name: "فتح نافذة البحث المتقدم في الكتالوج", exact: true }).click();
    const catalogDialog = page.getByRole("dialog").last();
    await catalogDialog.getByRole("textbox", { name: "المسح الضوئي للباركود", exact: true }).fill("EG-2-0001");
    await catalogDialog.getByRole("button", { name: "مطابقة", exact: true }).click();
    // The nested picker closes back to the still-open reservation dialog, so
    // assert the selected product on the owning form instead of a dynamic
    // `.last()` dialog locator that now resolves to the parent.
    await expect(page.getByRole("dialog")).toHaveCount(1);
    await expect(dialog.getByRole("combobox").first()).toHaveValue(product.displayName);
    await dialog.locator("select").first().selectOption(warehouse!.id);
    await dialog.getByRole("textbox", { name: "الكمية المطلوبة" }).fill("1");
    await dialog.getByRole("button", { name: "إنشاء حجز يدوي", exact: true }).click();
    await expect(dialog.getByRole("alert")).toBeVisible();
    expect(firstRequest).toBeDefined();
    const firstReservationKey = firstRequest!.idempotencyKey;
    const firstSourceDocumentId = firstRequest!.sourceDocumentId;
    const firstSourceLineId = firstRequest!.sourceLineId;
    expect(firstReservationKey).toEqual(expect.any(String));

    await dialog.getByRole("button", { name: "إلغاء", exact: true }).click();
    await page.reload();
    await page.getByRole("button", { name: /إنشاء حجز يدوي/ }).click();
    const recoveryDialog = page.getByRole("dialog");
    await expect(recoveryDialog.getByRole("status")).toContainText("يوجد حجز لم يتأكد اكتماله بعد");
    await expect(recoveryDialog.getByRole("button", { name: "استرجاع الحجز", exact: true })).toBeVisible();
    await recoveryDialog.getByRole("button", { name: "استرجاع الحجز", exact: true }).click();
    await expect(recoveryDialog).toBeHidden();
    expect(reservationPostCount).toBe(2);
    expect(replayRequest).toEqual(firstRequest);

    const csrf = await page.request.get("/api/v1/auth/csrf");
    expect(csrf.status()).toBe(200);
    const csrfToken = (await csrf.json() as { token: string }).token;
    const changedPayload = await page.request.post(`/api/v1/inventory/legal-entities/${entityId}/reservations`, {
      headers: { "X-CSRF-TOKEN": csrfToken },
      data: { ...firstRequest, quantity: Number(firstRequest!.quantity) + 1 }
    });
    expect(changedPayload.status()).toBe(409);

    const reservations = await getInventory<readonly { id: string; productVariantId: string; sourceModule: string; sourceDocumentId: string; sourceLineId?: string | null }[]>(
      page, entityId, "reservations?limit=500");
    const recovered = reservations.filter(item => item.sourceModule === "inventory"
      && item.sourceDocumentId === firstSourceDocumentId && item.sourceLineId === firstSourceLineId);
    expect(recovered).toHaveLength(1);
    expect(recovered[0]!.productVariantId).toBe(product.variantId);
    const after = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);
    expect(after).toEqual(before);
    expect(await getWarehouseAvailable(page, entityId, product.variantId, warehouse!.id)).toBe(beforeAvailable - 1);
    const row = page.getByRole("row").filter({ hasText: "حجز يدوي" }).filter({ hasText: product.sku }).last();
    await expect(row).toBeVisible();
    const rowText = await row.innerText();
    expect(rowText).not.toContain(String(firstSourceDocumentId));
    expect(rowText).not.toContain(String(firstSourceLineId));
    expect(rowText).not.toMatch(/[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}/i);
  });

  test("optional putaway can be enabled per warehouse and disabled without adding receipt steps", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const warehouse = await postInventory<{ id: string; putawayEnabled: boolean }>(page, entityId, "warehouses", {
      code: `PUT-${suffix}`,
      name: `Putaway acceptance ${suffix}`,
      locationMode: "WarehouseOnly"
    });
    expect(warehouse.putawayEnabled).toBe(false);

    await page.goto("/inventory/warehouses");
    const row = page.getByRole("row").filter({ hasText: `PUT-${suffix}` });
    await expect(row).toBeVisible();
    await expect(row).toContainText("متوقفة");
    const enabledResponse = page.waitForResponse(response => response.url().endsWith(`/warehouses/${warehouse.id}/putaway`) && response.request().method() === "PUT");
    await row.getByRole("button", { name: "تفعيل اقتراحات المواقع", exact: true }).click();
    expect((await enabledResponse).status()).toBe(200);
    await expect(row).toContainText("مفعّلة");

    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-1-0002", { headers: { "X-Legal-Entity-Id": entityId } });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string; displayName: string };
    const suggestionRoute = `products/${variant.variantId}/putaway-suggestion?warehouseId=${warehouse.id}`;
    expect(await getInventory<unknown>(page, entityId, suggestionRoute)).not.toBeNull();

    const disabledResponse = page.waitForResponse(response => response.url().endsWith(`/warehouses/${warehouse.id}/putaway`) && response.request().method() === "PUT");
    await row.getByRole("button", { name: "إيقاف اقتراحات المواقع", exact: true }).click();
    expect((await disabledResponse).status()).toBe(200);
    await expect(row).toContainText("متوقفة");
    expect(await getInventory<unknown>(page, entityId, suggestionRoute)).toBeNull();
  });

  test("optional picking suggestions do not gate a confirmed direct issue", async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const warehouse = await postInventory<{ id: string; defaultLocationId: string; pickingEnabled: boolean }>(page, entityId, "warehouses", {
      code: `PICK-${suffix}`,
      name: `Picking acceptance ${suffix}`,
      locationMode: "WarehouseOnly"
    });
    expect(warehouse.pickingEnabled).toBe(false);

    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-1-0002", { headers });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string };
    const uomResponse = await page.request.get(`/api/v1/catalog/variants/${variant.variantId}/uoms`, { headers });
    expect(uomResponse.status()).toBe(200);
    const uoms = await uomResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(item => item.isBase && item.status === "Active");
    expect(baseUom).toBeDefined();
    const today = new Date().toISOString().slice(0, 10);
    const lot = await postInventory<{ id: string }>(page, entityId, "lots", {
      productVariantId: variant.variantId,
      lotNumber: `PICK-LOT-${suffix}`,
      manufacturedOn: today,
      expiresOn: `${Number(today.slice(0, 4)) + 1}${today.slice(4)}`,
      supplierReference: `picking-acceptance-${suffix}`
    });
    await postInventory(page, entityId, "receipts/confirm", {
      productVariantId: variant.variantId,
      warehouseId: warehouse.id,
      locationId: warehouse.defaultLocationId,
      enteredUomId: baseUom!.uomId,
      enteredQuantity: 3,
      operationalDate: today,
      postingDate: today,
      idempotencyKey: `picking-acceptance-receipt-${suffix}`,
      sourceModule: "inventory",
      lotId: lot.id,
      unitCost: 1,
      currencyCode: "EGP"
    });

    const suggestionsRoute = `products/${variant.variantId}/picking-suggestions?warehouseId=${warehouse.id}`;
    expect(await getInventory<readonly unknown[]>(page, entityId, suggestionsRoute)).toEqual([]);
    await page.goto("/inventory/warehouses");
    const row = page.getByRole("row").filter({ hasText: `PICK-${suffix}` });
    await expect(row).toBeVisible();
    const pickingStateCell = row.getByRole("cell").nth(4);
    const putawayStateCell = row.getByRole("cell").nth(5);
    const codeCell = row.getByRole("cell").first();
    const statusCell = row.getByRole("cell").nth(3);
    const warehouseTable = page.locator(".inventory-table-container").filter({ has: row });
    const actionCell = row.getByRole("cell").last();
    const tableBounds = await warehouseTable.boundingBox();
    const actionBounds = await actionCell.boundingBox();
    expect(tableBounds).not.toBeNull();
    expect(actionBounds).not.toBeNull();
    expect(actionBounds!.x).toBeGreaterThanOrEqual(tableBounds!.x);
    expect(actionBounds!.x + actionBounds!.width).toBeLessThanOrEqual(tableBounds!.x + tableBounds!.width);
    const codeBounds = await codeCell.boundingBox();
    expect(codeBounds).not.toBeNull();
    expect(codeBounds!.x).toBeGreaterThanOrEqual(tableBounds!.x);
    expect(codeBounds!.x + codeBounds!.width).toBeLessThanOrEqual(tableBounds!.x + tableBounds!.width);
    const badgeBounds = await statusCell.locator(".ui-status-badge").boundingBox();
    const statusBounds = await statusCell.boundingBox();
    expect(badgeBounds).not.toBeNull();
    expect(statusBounds).not.toBeNull();
    expect(badgeBounds!.x).toBeGreaterThanOrEqual(statusBounds!.x);
    expect(badgeBounds!.x + badgeBounds!.width).toBeLessThanOrEqual(statusBounds!.x + statusBounds!.width);
    await expect(pickingStateCell.getByText("متوقفة", { exact: true })).toBeVisible();
    await expect(putawayStateCell.getByText("متوقفة", { exact: true })).toBeVisible();
    const enabledResponse = page.waitForResponse(response => response.url().endsWith(`/warehouses/${warehouse.id}/picking`) && response.request().method() === "PUT");
    await pickingStateCell.getByRole("button", { name: "تفعيل إرشادات التجهيز", exact: true }).click();
    expect((await enabledResponse).status()).toBe(200);
    await expect(pickingStateCell.getByText("مفعّلة", { exact: true })).toBeVisible();
    await expect(putawayStateCell.getByText("متوقفة", { exact: true })).toBeVisible();
    const enabledSuggestions = await getInventory<readonly { warehouseId: string; locationId: string; availableQuantity: number }[]>(page, entityId, suggestionsRoute);
    expect(enabledSuggestions).toHaveLength(1);
    expect(enabledSuggestions[0]).toMatchObject({ warehouseId: warehouse.id, locationId: warehouse.defaultLocationId, lotId: lot.id, availableQuantity: 3 });
    await capture(page, "22-warehouse-picking-enabled-ar.png", false);

    const disabledResponse = page.waitForResponse(response => response.url().endsWith(`/warehouses/${warehouse.id}/picking`) && response.request().method() === "PUT");
    await pickingStateCell.getByRole("button", { name: "إيقاف إرشادات التجهيز", exact: true }).click();
    expect((await disabledResponse).status()).toBe(200);
    await expect(pickingStateCell.getByText("متوقفة", { exact: true })).toBeVisible();
    await expect(putawayStateCell.getByText("متوقفة", { exact: true })).toBeVisible();
    expect(await getInventory<readonly unknown[]>(page, entityId, suggestionsRoute)).toEqual([]);

    await postInventory(page, entityId, "issues/confirm", {
      productVariantId: variant.variantId,
      warehouseId: warehouse.id,
      locationId: warehouse.defaultLocationId,
      enteredUomId: baseUom!.uomId,
      enteredQuantity: 1,
      operationalDate: today,
      postingDate: today,
      idempotencyKey: `picking-acceptance-issue-${suffix}`,
      sourceModule: "inventory",
      lotId: lot.id
    });
    const balances = await getInventory<readonly { onHandBaseQuantity: number }[]>(page, entityId,
      `balances?productVariantId=${variant.variantId}&warehouseId=${warehouse.id}&limit=10`);
    expect(balances.reduce((sum, balance) => sum + balance.onHandBaseQuantity, 0)).toBe(2);
  });

  test("populated overview and authoritative operational workspaces", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);

    await expect(page.getByText("أصناف برصيد فعلي", { exact: true })).toBeVisible();
    await expect(page.getByText("أصناف بها حجوزات", { exact: true })).toBeVisible();
    await expect(page.getByText("تحويلات في الطريق", { exact: true })).toBeVisible();
    await expect(page.getByRole("table", { name: "أرصدة المخزون" })).toBeVisible();
    await expect.poll(async () => await page.getByRole("row").count(), { timeout: 15_000 }).toBeGreaterThan(1);
    await capture(page, "01-overview-ar.png");

    const workspace = page.locator("#inventory-tab-content");
    const balancesTab = page.getByRole("tab", { name: "أرصدة المخزون", exact: true });
    await balancesTab.click();
    await expect(page).toHaveURL(/(?:\?|&)view=stock(?:&|$)/);
    await expect(balancesTab).toHaveAttribute("aria-selected", "true");
    const balancesTable = workspace.getByRole("table", { name: "أرصدة المخزون", exact: true });
    const balanceProductSearch = workspace.getByRole("combobox", { name: "ابحث عن صنف", exact: true });
    await balanceProductSearch.fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    await expect(balancesTable).toBeVisible();
    await expect.poll(async () => await balancesTable.getByRole("row").count(), { timeout: 15_000 }).toBeGreaterThan(1);
    await expect(balancesTable).toContainText("EG-2-0001");
    await capture(page, "02-balances-ar.png");

    const locatorTab = page.getByRole("tab", { name: "محدد مواقع الأصناف", exact: true });
    await locatorTab.click();
    await expect(page).toHaveURL(/(?:\?|&)view=locator(?:&|$)/);
    await expect(locatorTab).toHaveAttribute("aria-selected", "true");
    await expect(workspace.getByRole("heading", { name: /محدد مواقع الأصناف/ }).first()).toBeVisible();
    const entityId = await page.locator("#entity-select").inputValue();
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", {
      headers: { "X-Legal-Entity-Id": entityId }
    });
    expect(productResponse.status()).toBe(200);
    const product = await productResponse.json() as { displayName: string };
    const locatorSearch = workspace.getByRole("combobox", { name: "امسح الباركود أو أدخل كود الصنف" });
    await locatorSearch.fill(product.displayName);
    const productOption = page.getByRole("option").filter({ hasText: product.displayName }).first();
    await expect(productOption).toBeVisible();
    await productOption.click();
    const locatorTable = workspace.getByRole("table", { name: /محدد مواقع الأصناف/ });
    await expect(locatorTable).toBeVisible();
    await expect.poll(async () => await locatorTable.getByRole("row").count(), { timeout: 15_000 }).toBeGreaterThan(1);
    await expect(locatorTable).toContainText("MAIN");
    await capture(page, "03-locator-ar.png");

    await page.goto("/inventory/transfers");
    await expect(page.getByText("التحويلات المستودعية", { exact: true }).first()).toBeVisible();
    await page.getByRole("button", { name: /إنشاء تحويل جديد/ }).click();
    const transferDialog = page.getByRole("dialog");
    await expect(transferDialog).toBeVisible();
    await expect(transferDialog.getByRole("textbox").first()).toHaveValue("");
    const transferSelects = transferDialog.getByRole("combobox");
    await expect(transferSelects.nth(2)).toHaveValue("");
    await expect(transferSelects.nth(3)).toHaveValue("");
    await capture(page, "04-transfer-modal-ar.png", false);
    await page.keyboard.press("Escape");
    await capture(page, "04-transfers-ar.png");

    await page.goto("/inventory/traceability");
    await expect(page.getByText("التشغيلات والأرقام التسلسلية", { exact: true }).first()).toBeVisible();
    await expect(page.getByRole("table", { name: "تشغيلات ودفعات الإنتاج" })).toBeVisible();
    expect(await page.getByRole("row").count()).toBeGreaterThan(1);
    await capture(page, "05-traceability-ar.png");
  });

  test("real forms, English navigation and mobile layout remain truthful", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await login(page);

    const viewport = await page.evaluate(() => ({ innerWidth: window.innerWidth, scrollWidth: document.documentElement.scrollWidth }));
    expect(viewport.scrollWidth).toBeLessThanOrEqual(viewport.innerWidth + 1);

    await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
    await expect(page.getByRole("heading", { name: "إذن استلام بضاعة جديد", exact: true })).toBeVisible();
    await expect(page.getByRole("dialog")).toBeVisible();
    await capture(page, "06-receive-mobile-ar.png", false);
    await page.keyboard.press("Escape");

    const englishPreferenceSave = page.waitForResponse(response => response.url().endsWith("/api/v1/me/preferences") && response.request().method() === "PATCH");
    await page.getByRole("button", { name: "التبديل إلى الإنجليزية", exact: true }).click();
    expect((await englishPreferenceSave).status()).toBeLessThan(300);
    await expect(page.getByRole("link", { name: "Inventory", exact: true })).toBeVisible();
    await expect(page.getByRole("link", { name: "المخزون المستودعي", exact: true })).toHaveCount(0);
    await capture(page, "07-overview-mobile-en.png", false);
  });

  test("receipt location entry follows each warehouse tracking mode", async ({ page }) => {
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const simpleWarehouse = await postInventory<{ id: string; code: string; name: string; locationMode: string }>(page, entityId, "warehouses", {
      code: `SIMPLE-${suffix}`,
      name: `Simple receipt ${suffix}`,
      locationMode: "WarehouseOnly",
      pickingEnabled: false,
      putawayEnabled: false
    });
    const locationWarehouse = await postInventory<{ id: string; code: string; name: string; defaultLocationId: string; locationMode: string }>(page, entityId, "warehouses", {
      code: `LOC-${suffix}`,
      name: `Located receipt ${suffix}`,
      locationMode: "Locations",
      pickingEnabled: false,
      putawayEnabled: false
    });
    const receivingLocation = await postInventory<{ id: string; code: string; name: string }>(page, entityId, "locations", {
      warehouseId: locationWarehouse.id,
      parentLocationId: locationWarehouse.defaultLocationId,
      code: `BIN-${suffix}`,
      name: `Receiving bin ${suffix}`,
      locationType: "Bin",
      canHoldStock: true,
      canReceiveInto: true,
      canPickFrom: true
    });
    expect(simpleWarehouse.locationMode).toBe("WarehouseOnly");
    expect(locationWarehouse.locationMode).toBe("Locations");

    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
    const dialog = page.getByRole("dialog");
    const warehouseSelect = dialog.getByRole("combobox", { name: "المستودع", exact: true });
    const line = dialog.getByRole("region", { name: "السطر 1", exact: true });
    const locationSelect = line.getByRole("combobox", { name: "الموقع الداخلي", exact: true });

    await warehouseSelect.selectOption(simpleWarehouse.id);
    await expect(locationSelect).toHaveCount(0);

    await warehouseSelect.selectOption(locationWarehouse.id);
    await expect(locationSelect).toBeVisible();
    await expect(locationSelect.locator("option", { hasText: `${receivingLocation.code} - ${receivingLocation.name}` })).toHaveCount(1);
    const productPicker = line.getByRole("combobox", { name: "الصنف*", exact: true });
    await productPicker.fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    await expect(line.getByRole("combobox", { name: "رقم التشغيلة / الدفعة", exact: true })).toHaveCount(0);
    await expect(line.getByRole("combobox", { name: "الرقم التسلسلي", exact: true })).toHaveCount(0);
  });

  test("records a one-line receipt and a multi-line receipt with lost-response replay recovery", async ({ page }) => {
    test.setTimeout(90_000);
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const sessionContextResponse = await page.request.get("/api/v1/session/context");
    expect(sessionContextResponse.status(), "session context provides the active legal entity timezone").toBe(200);
    const sessionContext = await sessionContextResponse.json() as {
      context?: { legalEntities?: readonly { id: string; timeZone: string }[] };
    };
    const businessTimeZone = sessionContext.context?.legalEntities?.find(entity => entity.id === entityId)?.timeZone;
    expect(businessTimeZone, "the active legal entity has a configured business timezone").toBeTruthy();
    const expectedBusinessDate = await page.evaluate((timeZone) => {
      const parts = new Intl.DateTimeFormat("en-CA", {
        timeZone,
        year: "numeric",
        month: "2-digit",
        day: "2-digit"
      }).formatToParts(new Date());
      const part = (type: string) => parts.find(item => item.type === type)?.value ?? "";
      return `${part("year")}-${part("month")}-${part("day")}`;
    }, businessTimeZone!);
    const headers = { "X-Legal-Entity-Id": entityId };
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find((item) => item.code === "MAIN" && item.status === "Active");
    expect(warehouse, "the canonical active MAIN warehouse is required").toBeDefined();
    const warehouseLabel = `${warehouse!.code} - ${warehouse!.name}`;

    const resolveProduct = async (sku: string): Promise<{ variantId: string }> => {
      const response = await page.request.get(`/api/v1/catalog/resolve/${sku}`, { headers });
      expect(response.status(), `catalog lookup for ${sku}`).toBe(200);
      return response.json() as Promise<{ variantId: string }>;
    };
    const baseUomId = async (variantId: string): Promise<string> => {
      const response = await page.request.get(`/api/v1/catalog/variants/${variantId}/uoms`, { headers });
      expect(response.status(), `UOM lookup for ${variantId}`).toBe(200);
      const uoms = await response.json() as readonly { uomId: string; isBase: boolean; status: string }[];
      const base = uoms.find((uom) => uom.isBase && uom.status === "Active");
      expect(base, `an active base unit is required for ${variantId}`).toBeDefined();
      return base!.uomId;
    };

    // The one-line fast path uses canonical seeded stock product 1 (non-valuated, quantity tracked).
    const firstProduct = await resolveProduct("EG-2-0001");
    const firstBaseUom = await baseUomId(firstProduct.variantId);
    const oneLineStartedAt = Date.now();
    let oneLineUiActions = 0;
    await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
    oneLineUiActions++;
    const oneLineDialog = page.getByRole("dialog");
    const oneLine = oneLineDialog.getByRole("region", { name: "السطر 1", exact: true });
    await oneLineDialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });
    oneLineUiActions++;
    const oneLinePicker = oneLine.getByRole("combobox", { name: "الصنف*", exact: true });
    await oneLinePicker.fill("EG-2-0001");
    oneLineUiActions++;
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    oneLineUiActions++;
    await expect(oneLine.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(firstBaseUom);
    await oneLine.getByRole("spinbutton", { name: /الكمية/ }).fill("1");
    oneLineUiActions++;
    const operationalDateField = oneLineDialog.getByLabel("تاريخ العملية الفعلي", { exact: true });
    const postingDateField = oneLineDialog.getByLabel("تاريخ الترحيل المحاسبي", { exact: true });
    const expectedOperationalDate = await operationalDateField.inputValue();
    const expectedPostingDate = await postingDateField.inputValue();
    expect(expectedOperationalDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(expectedPostingDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(expectedOperationalDate).toBe(expectedBusinessDate);
    expect(expectedPostingDate).toBe(expectedBusinessDate);
    const priorOperationalDate = new Date(`${expectedOperationalDate}T00:00:00.000Z`);
    priorOperationalDate.setUTCDate(priorOperationalDate.getUTCDate() - 1);
    const selectedOperationalDate = priorOperationalDate.toISOString().slice(0, 10);
    await operationalDateField.fill(selectedOperationalDate);
    await expect(postingDateField).toHaveValue(expectedPostingDate);
    expect(expectedPostingDate > selectedOperationalDate).toBe(true);
    const oneLineRequestPromise = page.waitForRequest(request => request.url().endsWith("/receipts/batch") && request.method() === "POST");
    const oneLineResponsePromise = page.waitForResponse((response) => response.url().endsWith("/receipts/batch") && response.request().method() === "POST");
    await oneLineDialog.getByRole("button", { name: "تأكيد الاستلام", exact: true }).click();
    oneLineUiActions++;
    const oneLineRequest = await oneLineRequestPromise;
    const oneLineRequestBody = oneLineRequest.postDataJSON() as { lines: readonly { movement: { operationalDate: string; postingDate: string } }[] };
    expect(oneLineRequestBody.lines).toHaveLength(1);
    expect(oneLineRequestBody.lines[0]?.movement).toMatchObject({
      operationalDate: selectedOperationalDate,
      postingDate: expectedPostingDate
    });
    const oneLineResponse = await oneLineResponsePromise;
    expect(oneLineResponse.status()).toBe(201);
    const oneLineBody = await oneLineResponse.json() as { documentId: string; operations: readonly unknown[]; idempotentReplay: boolean };
    expect(oneLineBody.operations).toHaveLength(1);
    expect(oneLineBody.idempotentReplay).toBe(false);
    const persistedDateHistory = await getInventory<{
      items: readonly { sourceDocumentId?: string | null; operationalDate?: string; postingDate?: string }[];
    }>(page, entityId, `history?productVariantId=${firstProduct.variantId}&warehouseId=${warehouse!.id}&limit=100`);
    const persistedReceipt = persistedDateHistory.items.find(item => item.sourceDocumentId === oneLineBody.documentId);
    expect(persistedReceipt).toBeDefined();
    expect(persistedReceipt).toMatchObject({ operationalDate: selectedOperationalDate, postingDate: expectedPostingDate });
    await expect(oneLineDialog.getByRole("status")).toContainText("تم تسجيل 1 سطر استلام");
    await expect(oneLineDialog.getByRole("status")).not.toContainText(/INV_/i);
    await capture(page, "16-receipt-one-line-confirmed-ar.png", false);
    const oneLineBrowserJourneyElapsedMs = Date.now() - oneLineStartedAt;
    console.info(`[Inventory receipt UX] one-line UI actions=${oneLineUiActions}; browser journey elapsed=${oneLineBrowserJourneyElapsedMs}ms (includes UI/API wait; not employee handling-time evidence).`);

    await oneLineDialog.getByRole("button", { name: "بدء إذن استلام آخر", exact: true }).click();
    const batchDialog = page.getByRole("dialog");
    const addLineStartedAt = Date.now();
    await batchDialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click();
    const lines = batchDialog.getByRole("region", { name: /^السطر [12]$/ });
    await expect(lines).toHaveCount(2);
    await batchDialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });

    const secondProduct = await resolveProduct("EG-1-0004");
    const secondBaseUom = await baseUomId(secondProduct.variantId);
    const lineOne = batchDialog.getByRole("region", { name: "السطر 1", exact: true });
    const lineTwo = batchDialog.getByRole("region", { name: "السطر 2", exact: true });
    const selectProduct = async (line: ReturnType<typeof page.getByRole>, sku: string) => {
      await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill(sku);
      await page.getByRole("option").filter({ hasText: sku }).first().click();
    };
    await selectProduct(lineOne, "EG-2-0001");
    await selectProduct(lineTwo, "EG-1-0004");
    await expect(lineOne.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(firstBaseUom);
    await expect(lineTwo.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(secondBaseUom);
    await lineOne.getByRole("spinbutton", { name: /الكمية/ }).fill("2");
    await lineTwo.getByRole("spinbutton", { name: /الكمية/ }).fill("3");
    await lineTwo.getByRole("spinbutton", { name: /تكلفة الوحدة/ }).fill("5");
    await batchDialog.getByRole("textbox", { name: /العملة/ }).fill("EGP");

    const beforeFirst = await getWarehouseOnHandByStatus(page, entityId, firstProduct.variantId, warehouse!.id);
    const beforeSecond = await getWarehouseOnHandByStatus(page, entityId, secondProduct.variantId, warehouse!.id);
    const submittedBodies: unknown[] = [];
    let firstCommitStatus: number | undefined;
    await page.route("**/api/v1/inventory/legal-entities/*/receipts/batch", async (route) => {
      submittedBodies.push(route.request().postDataJSON());
      if (submittedBodies.length === 1) {
        const committedResponse = await route.fetch();
        firstCommitStatus = committedResponse.status();
        await route.abort("failed");
        return;
      }
      await route.continue();
    });

    const firstSubmitStartedAt = Date.now();
    const submitButton = batchDialog.getByRole("button", { name: "تأكيد الاستلام", exact: true });
    await submitButton.click();
    await expect(batchDialog.getByRole("alert")).toBeVisible();
    expect(firstCommitStatus).toBe(201);
    expect(submittedBodies).toHaveLength(1);
    const firstBody = submittedBodies[0] as { documentId: string; lines: readonly { lineId: string; movement: { warehouseId: string; operationalDate: string; postingDate: string; currencyCode?: string | null; expectedConversionFactorSnapshot?: number | null } }[] };
    const receiptEffectsBeforeReplay = readInventoryFinancialEffects(firstBody.documentId);
    expect(receiptEffectsBeforeReplay.split("|")[0]).toBe("2");
    expect(firstBody.lines).toHaveLength(2);
    expect(new Set(firstBody.lines.map((line) => line.lineId)).size).toBe(2);
    expect(firstBody.lines.every((line) => line.movement.warehouseId === warehouse!.id)).toBe(true);
    expect(firstBody.lines[0]?.movement.operationalDate).toBe(firstBody.lines[1]?.movement.operationalDate);
    expect(firstBody.lines[0]?.movement.postingDate).toBe(firstBody.lines[1]?.movement.postingDate);
    expect(firstBody.lines[0]?.movement.expectedConversionFactorSnapshot).toBe(1);
    expect(firstBody.lines[1]?.movement.expectedConversionFactorSnapshot).toBe(1);
    await batchDialog.getByRole("button", { name: "إلغاء", exact: true }).click();
    await expect(batchDialog).toBeHidden();
    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible({ timeout: 30_000 });
    await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
    const recoveredBatchDialog = page.getByRole("dialog");
    await expect(recoveredBatchDialog.getByRole("status")).toContainText("تعذّر تأكيد نتيجة إذن الاستلام السابق");
    await expect(recoveredBatchDialog.getByRole("region", { name: "السطر 1", exact: true }).getByRole("spinbutton", { name: /الكمية/ })).toHaveValue("2");
    await expect(recoveredBatchDialog.getByRole("region", { name: "السطر 2", exact: true }).getByRole("spinbutton", { name: /الكمية/ })).toHaveValue("3");

    const replayResponsePromise = page.waitForResponse((response) => response.url().endsWith("/receipts/batch") && response.request().method() === "POST");
    await recoveredBatchDialog.getByRole("button", { name: "إعادة التحقق من إذن الاستلام", exact: true }).click();
    const replayResponse = await replayResponsePromise;
    expect(replayResponse.status()).toBe(201);
    const replay = await replayResponse.json() as { documentId: string; operations: readonly unknown[]; idempotentReplay: boolean };
    expect(replay.documentId).toBe(firstBody.documentId);
    expect(replay.idempotentReplay).toBe(true);
    expect(submittedBodies).toHaveLength(2);
    expect(submittedBodies[1]).toEqual(submittedBodies[0]);
    const receiptEffectsAfterReplay = readInventoryFinancialEffects(firstBody.documentId);
    expect(receiptEffectsAfterReplay).toBe(receiptEffectsBeforeReplay);
    console.info(`[Inventory receipt replay effects] movement|valuation|valuationQuantity|valuationValue|accountingFacts|journals|journalLines = ${receiptEffectsAfterReplay}; unchanged by exact replay.`);
    await expect(recoveredBatchDialog.getByRole("status")).toContainText("سبق تسجيل إذن الاستلام هذا");
    await expect(recoveredBatchDialog.getByRole("status")).not.toContainText(/INV_/i);
    await capture(page, "17-receipt-multi-line-replayed-ar.png", false);
    const batchUiActions = 12;
    console.info(`[Inventory receipt UX] two lines: ${batchUiActions} UI actions (2 product selections, 2 quantities, 1 optional cost, shared warehouse/currency, one confirmation, one retry); browser elapsed=${Date.now() - addLineStartedAt}ms including catalog/API wait. One shared date context; no duplicate header entry.`);
    console.info(`[Inventory receipt UX] initial submission to replay response=${Date.now() - firstSubmitStartedAt}ms including API wait; physical confirmation count=1 and retry count=1.`);

    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    const afterFirst = await getWarehouseOnHandByStatus(page, entityId, firstProduct.variantId, warehouse!.id);
    const afterSecond = await getWarehouseOnHandByStatus(page, entityId, secondProduct.variantId, warehouse!.id);
    expect((afterFirst["Available"] ?? 0) - (beforeFirst["Available"] ?? 0)).toBe(2);
    expect((afterSecond["Available"] ?? 0) - (beforeSecond["Available"] ?? 0)).toBe(3);

    const issueBeforeFirst = await getWarehouseOnHandByStatus(page, entityId, firstProduct.variantId, warehouse!.id);
    const issueBeforeSecond = await getWarehouseOnHandByStatus(page, entityId, secondProduct.variantId, warehouse!.id);
    const issueStartedAt = Date.now();
    await page.getByRole("button", { name: "صرف مخزني", exact: true }).first().click();
    const issueDialog = page.getByRole("dialog");
    await issueDialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });
    await issueDialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click();
    const issueLineOne = issueDialog.getByRole("region", { name: "السطر 1", exact: true });
    const issueLineTwo = issueDialog.getByRole("region", { name: "السطر 2", exact: true });
    await selectProduct(issueLineOne, "EG-2-0001");
    await selectProduct(issueLineTwo, "EG-1-0004");
    await expect(issueLineOne.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(firstBaseUom);
    await expect(issueLineTwo.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(secondBaseUom);
    const issueQuantity = await getWarehouseAvailable(page, entityId, firstProduct.variantId, warehouse!.id);
    expect(issueQuantity).toBeGreaterThan(0);
    await issueLineOne.getByRole("textbox", { name: /الكمية/ }).fill(String(issueQuantity));
    await issueLineTwo.getByRole("textbox", { name: /الكمية/ }).fill("1");
    const csrfResponse = await page.request.get("/api/v1/auth/csrf");
    expect(csrfResponse.status()).toBe(200);
    const { token } = await csrfResponse.json() as { token: string };
    const malformedIssueBatch = await page.request.post(`/api/v1/inventory/legal-entities/${entityId}/issues/batch`, {
      headers: { "X-CSRF-TOKEN": token },
      data: { documentId: crypto.randomUUID(), lines: [] }
    });
    expect(malformedIssueBatch.status()).toBe(400);
    expect((await malformedIssueBatch.json() as { code?: string }).code).toBe("inventory.batch_line_count_invalid");
    const issueBodies: unknown[] = [];
    let issueCommitStatus: number | undefined;
    await page.route("**/api/v1/inventory/legal-entities/*/issues/batch", async route => {
      issueBodies.push(route.request().postDataJSON());
      if (issueBodies.length === 1) {
        const committed = await route.fetch();
        issueCommitStatus = committed.status();
        await route.abort("failed");
        return;
      }
      await route.continue();
    });
    const issueRequestPromise = page.waitForRequest(request => request.url().endsWith("/issues/batch") && request.method() === "POST");
    await issueDialog.getByRole("button", { name: "تأكيد الصرف", exact: true }).click();
    await issueRequestPromise;
    await expect(issueDialog.getByRole("alert")).toBeVisible();
    expect(issueCommitStatus).toBe(201);
    expect(issueBodies).toHaveLength(1);
    const issueBody = issueBodies[0] as { documentId: string; purposeCode: string; lines: readonly unknown[] };
    expect(issueBody.purposeCode).toBe("InternalConsumption");
    expect(readInventoryIssuePurpose(issueBody.documentId)).toEqual(["InternalConsumption"]);
    const issueEffectsBeforeReplay = readInventoryFinancialEffects(issueBody.documentId);
    expect(issueEffectsBeforeReplay.split("|")[0]).toBe("2");
    expect(issueBody.lines).toHaveLength(2);
    const issueStatus = issueDialog.getByRole("alert");
    await expect(issueStatus).toBeVisible();
    await issueDialog.getByRole("button", { name: "إلغاء", exact: true }).click();
    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "صرف مخزني", exact: true }).first().click();
    const recoveredIssueDialog = page.getByRole("dialog");
    await expect(recoveredIssueDialog.getByRole("status")).toContainText("تعذّر تأكيد نتيجة إذن الصرف السابق");
    await expect(recoveredIssueDialog.getByRole("textbox", { name: /الكمية/ }).first()).toHaveValue(String(issueQuantity));
    const issueReplayResponsePromise = page.waitForResponse((response) => response.url().endsWith("/issues/batch") && response.request().method() === "POST");
    await recoveredIssueDialog.getByRole("button", { name: "إعادة التحقق من إذن الصرف", exact: true }).click();
    const issueReplayResponse = await issueReplayResponsePromise;
    expect(issueReplayResponse.status()).toBe(201);
    const replayedIssue = await issueReplayResponse.json() as { documentId: string; operations: readonly unknown[]; idempotentReplay: boolean };
    expect(replayedIssue.documentId).toBe(issueBody.documentId);
    expect(replayedIssue.operations).toHaveLength(2);
    expect(replayedIssue.idempotentReplay).toBe(true);
    expect(issueBodies).toHaveLength(2);
    expect(issueBodies[1]).toEqual(issueBodies[0]);
    const issueEffectsAfterReplay = readInventoryFinancialEffects(issueBody.documentId);
    expect(issueEffectsAfterReplay).toBe(issueEffectsBeforeReplay);
    console.info(`[Inventory issue replay effects] movement|valuation|valuationQuantity|valuationValue|accountingFacts|journals|journalLines = ${issueEffectsAfterReplay}; unchanged by exact replay.`);
    const recoveredIssueStatus = recoveredIssueDialog.getByRole("status");
    await expect(recoveredIssueStatus).toHaveText("تم تأكيد 2 سطر صرف.");
    await expect(recoveredIssueStatus).not.toContainText(/INV_/i);
    await capture(page, "18-issue-multi-line-confirmed-ar.png", false);
    console.info(`[Inventory issue UX] two lines: 10 UI actions (warehouse, add line, 2 product searches/selections, 2 quantities, 1 confirmation); base UOM selected automatically. One shared date context; browser elapsed=${Date.now() - issueStartedAt}ms including catalog/API wait.`);

    page.on("response", response => {
      const pathname = new URL(response.url()).pathname;
      if (["/api/v1/session/context", "/api/v1/authorization/effective-access"].includes(pathname))
        console.info(`[Inventory reload diagnostic] ${pathname} HTTP ${response.status()}`);
    });
    page.on("requestfailed", request => {
      if (request.url().includes("/api/v1/session/context") || request.url().includes("/api/v1/authorization/effective-access"))
        console.info(`[Inventory reload diagnostic] ${new URL(request.url()).pathname} failed: ${request.failure()?.errorText ?? "unknown"}`);
    });
    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible({ timeout: 30_000 });
    const issueAfterFirst = await getWarehouseOnHandByStatus(page, entityId, firstProduct.variantId, warehouse!.id);
    const issueAfterSecond = await getWarehouseOnHandByStatus(page, entityId, secondProduct.variantId, warehouse!.id);
    expect((issueAfterFirst["Available"] ?? 0) - (issueBeforeFirst["Available"] ?? 0)).toBe(-issueQuantity);
    expect((issueAfterSecond["Available"] ?? 0) - (issueBeforeSecond["Available"] ?? 0)).toBe(-1);
    await page.unroute("**/api/v1/inventory/legal-entities/*/receipts/batch");
    await page.unroute("**/api/v1/inventory/legal-entities/*/issues/batch");
  });

  test("receives and issues lot- and serial-tracked products with persisted traceability", async ({ page, browser }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string; defaultLocationId?: string | null }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find(item => item.code === "CAIRO-DC" && item.status === "Active");
    expect(warehouse, "the canonical structured warehouse is required for tracked stock").toBeDefined();
    const warehouseLabel = `${warehouse!.code} - ${warehouse!.name}`;
    const resolveVariant = async (sku: string): Promise<string> => {
      const response = await page.request.get(`/api/v1/catalog/resolve/${sku}`, { headers });
      expect(response.status()).toBe(200);
      return (await response.json() as { variantId: string }).variantId;
    };
    const uomFor = async (variantId: string): Promise<string> => {
      const response = await page.request.get(`/api/v1/catalog/variants/${variantId}/uoms`, { headers });
      expect(response.status()).toBe(200);
      const uoms = await response.json() as readonly { uomId: string; isBase: boolean; status: string }[];
      return uoms.find(item => item.isBase && item.status === "Active")!.uomId;
    };
    const lotProduct = await resolveVariant("EG-1-0002");
    const serialProduct = await resolveVariant("EG-2-0003");
    const lotProfile = await getInventory<{ tracking: string }>(page, entityId, `profiles/${lotProduct}?warehouseId=${warehouse!.id}`);
    const serialProfile = await getInventory<{ tracking: string }>(page, entityId, `profiles/${serialProduct}?warehouseId=${warehouse!.id}`);
    expect(lotProfile.tracking).toBe("Lot");
    expect(serialProfile.tracking).toBe("Serial");
    const lots = await getInventory<readonly { id: string; productVariantId: string; lotNumber: string; status: string }[]>(page, entityId, "lots?limit=500");
    const seededLot = lots.find(item => item.productVariantId === lotProduct && item.lotNumber === "LOT-SEED-001" && item.status === "Active");
    expect(seededLot, "the Development Seed lot is required").toBeDefined();
    const serialNumber = `SER-${crypto.randomUUID()}`;
    const createdSerial = await postInventory<{ id: string }>(page, entityId, "serials", { productVariantId: serialProduct, serialNumber });
    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();

    const receiveTracked = async (sku: string, quantity: string, traceLabel: string, traceId: string): Promise<string> => {
      await page.getByRole("button", { name: /إذن استلام بضاعة/ }).first().click();
      const dialog = page.getByRole("dialog");
      await dialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });
      const line = dialog.getByRole("region", { name: "السطر 1", exact: true });
      const lotField = line.getByRole("combobox", { name: "رقم التشغيلة / الدفعة", exact: true });
      const serialField = line.getByRole("combobox", { name: "الرقم التسلسلي", exact: true });
      await expect(lotField).toHaveCount(0);
      await expect(serialField).toHaveCount(0);
      await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill(sku);
      await page.getByRole("option").filter({ hasText: sku }).first().click();
      await line.getByRole("spinbutton", { name: /الكمية/ }).fill(quantity);
      const trace = line.getByRole("combobox", { name: traceLabel, exact: true });
      await expect(trace).toBeVisible();
      await expect(traceLabel.includes("التشغيلة") ? serialField : lotField).toHaveCount(0);
      await trace.selectOption(traceId);
      const submitted = page.waitForRequest(request => request.url().endsWith("/receipts/batch") && request.method() === "POST");
      const responsePromise = page.waitForResponse(response => response.url().endsWith("/receipts/batch") && response.request().method() === "POST");
      await dialog.getByRole("button", { name: "تأكيد الاستلام", exact: true }).click();
      const request = await submitted;
      const body = request.postDataJSON() as { documentId: string; lines: readonly { movement: { lotId?: string; serialId?: string } }[] };
      expect(body.lines[0]?.movement[traceLabel.includes("التشغيلة") ? "lotId" : "serialId"]).toBe(traceId);
      expect((await responsePromise).status()).toBe(201);
      await expect(dialog.getByRole("status")).toBeVisible();
      await dialog.getByRole("button", { name: "إغلاق النافذة", exact: true }).click();
      return body.documentId;
    };

    const lotDocument = await receiveTracked("EG-1-0002", "2", "رقم التشغيلة / الدفعة", seededLot!.id);
    const lotBalances = await getInventory<readonly { lotId?: string | null; onHandBaseQuantity: number }[]>(page, entityId,
      `balances?productVariantId=${lotProduct}&warehouseId=${warehouse!.id}&limit=500`);
    expect(lotBalances.filter(item => item.lotId === seededLot!.id).reduce((sum, item) => sum + item.onHandBaseQuantity, 0)).toBe(2);
    const lotHistory = await getInventory<{ items: readonly { sourceDocumentId?: string | null; lotId?: string | null; movementType: string }[] }>(page, entityId,
      `history?productVariantId=${lotProduct}&warehouseId=${warehouse!.id}&lotId=${seededLot!.id}&limit=100`);
    expect(lotHistory.items.some(item => item.sourceDocumentId === lotDocument && item.movementType === "Receipt")).toBe(true);

    await page.getByRole("button", { name: "صرف مخزني", exact: true }).first().click();
    const lotIssue = page.getByRole("dialog");
    await lotIssue.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });
    const lotIssueLine = lotIssue.getByRole("region", { name: "السطر 1", exact: true });
    await lotIssueLine.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-1-0002");
    await page.getByRole("option").filter({ hasText: "EG-1-0002" }).first().click();
    await lotIssueLine.getByRole("textbox", { name: /الكمية/ }).fill("1");
    await lotIssueLine.getByText("بيانات التشغيلة أو الرقم التسلسلي عند الحاجة", { exact: true }).click();
    await lotIssueLine.getByRole("combobox", { name: "رقم التشغيلة / الدفعة", exact: true }).selectOption(seededLot!.id);
    const lotIssueResponse = page.waitForResponse(response => response.url().endsWith("/issues/batch") && response.request().method() === "POST");
    await lotIssue.getByRole("button", { name: "تأكيد الصرف", exact: true }).click();
    expect((await lotIssueResponse).status()).toBe(201);
    await lotIssue.getByRole("button", { name: "إغلاق النافذة", exact: true }).click();
    const afterLotIssue = await getInventory<readonly { lotId?: string | null; onHandBaseQuantity: number }[]>(page, entityId,
      `balances?productVariantId=${lotProduct}&warehouseId=${warehouse!.id}&limit=500`);
    expect(afterLotIssue.filter(item => item.lotId === seededLot!.id).reduce((sum, item) => sum + item.onHandBaseQuantity, 0)).toBe(1);

    const serialsBefore = await getInventory<readonly { id: string; serialNumber: string; status: string }[]>(page, entityId, "serials?limit=500");
    expect(serialsBefore.some(item => item.id === createdSerial.id && item.status === "PendingReceipt")).toBe(true);
    const serialDocument = await receiveTracked("EG-2-0003", "1", "الرقم التسلسلي", createdSerial.id);
    const serialsAfterReceipt = await getInventory<readonly { id: string; status: string; currentWarehouseId?: string | null }[]>(page, entityId, "serials?limit=500");
    expect(serialsAfterReceipt.find(item => item.id === createdSerial.id)).toMatchObject({ status: "OnHand", currentWarehouseId: warehouse!.id });
    const serialReceiptHistory = await getInventory<{ items: readonly { sourceDocumentId?: string | null; serialId?: string | null; movementType: string }[] }>(page, entityId,
      `history?productVariantId=${serialProduct}&warehouseId=${warehouse!.id}&serialId=${createdSerial.id}&limit=100`);
    expect(serialReceiptHistory.items.some(item => item.sourceDocumentId === serialDocument && item.movementType === "Receipt")).toBe(true);

    await page.getByRole("button", { name: "صرف مخزني", exact: true }).first().click();
    const serialIssue = page.getByRole("dialog");
    await serialIssue.getByRole("combobox", { name: "المستودع", exact: true }).selectOption({ label: warehouseLabel });
    const serialIssueLine = serialIssue.getByRole("region", { name: "السطر 1", exact: true });
    await serialIssueLine.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-2-0003");
    await page.getByRole("option").filter({ hasText: "EG-2-0003" }).first().click();
    await serialIssueLine.getByRole("textbox", { name: /الكمية/ }).fill("1");
    await serialIssueLine.getByText("بيانات التشغيلة أو الرقم التسلسلي عند الحاجة", { exact: true }).click();
    await serialIssueLine.getByRole("combobox", { name: "الرقم التسلسلي", exact: true }).selectOption(createdSerial.id);
    const serialIssueResponse = page.waitForResponse(response => response.url().endsWith("/issues/batch") && response.request().method() === "POST");
    await serialIssue.getByRole("button", { name: "تأكيد الصرف", exact: true }).click();
    expect((await serialIssueResponse).status()).toBe(201);
    const serialsAfter = await getInventory<readonly { id: string; status: string; currentWarehouseId?: string | null }[]>(page, entityId, "serials?limit=500");
    expect(serialsAfter.find(item => item.id === createdSerial.id)).toMatchObject({ status: "Issued", currentWarehouseId: null });
    const serialIssueHistory = await getInventory<{ items: readonly { serialId?: string | null; movementType: string }[] }>(page, entityId,
      `history?productVariantId=${serialProduct}&warehouseId=${warehouse!.id}&serialId=${createdSerial.id}&limit=100`);
    expect(serialIssueHistory.items.some(item => item.serialId === createdSerial.id && item.movementType === "Issue")).toBe(true);

    const operationalDate = new Date().toISOString().slice(0, 10);
    const lotBaseUomId = await uomFor(lotProduct);
    for (let index = 0; index < 24; index++) {
      const documentId = crypto.randomUUID();
      await postInventory(page, entityId, "receipts/batch", {
        documentId,
        lines: [{
          lineId: crypto.randomUUID(),
          movement: {
            productVariantId: lotProduct,
            warehouseId: warehouse!.id,
            locationId: warehouse!.defaultLocationId,
            enteredUomId: lotBaseUomId,
            enteredQuantity: 1,
            operationalDate,
            postingDate: operationalDate,
            idempotencyKey: `trace-history-page-${documentId}`,
            sourceModule: "inventory",
            sourceDocumentId: documentId,
            lotId: seededLot!.id
          }
        }]
      });
    }

    const secondSessionContext = await browser.newContext();
    try {
      const secondSessionPage = await secondSessionContext.newPage();
      await loginAs(secondSessionPage);
      const secondSessionEntityId = await secondSessionPage.locator("#entity-select").inputValue();
      expect(secondSessionEntityId).toBe(entityId);
      const secondSessionLotHistory = await getInventory<{
        items: readonly { sourceDocumentId?: string | null; lotId?: string | null; movementType: string }[];
      }>(secondSessionPage, secondSessionEntityId,
        `history?productVariantId=${lotProduct}&warehouseId=${warehouse!.id}&lotId=${seededLot!.id}&limit=100`);
      expect(secondSessionLotHistory.items).toEqual(expect.arrayContaining([
        expect.objectContaining({ sourceDocumentId: lotDocument, lotId: seededLot!.id, movementType: "Receipt" }),
        expect.objectContaining({ lotId: seededLot!.id, movementType: "Issue" })
      ]));

      const secondSessionSerialHistory = await getInventory<{
        items: readonly { sourceDocumentId?: string | null; serialId?: string | null; movementType: string }[];
      }>(secondSessionPage, secondSessionEntityId,
        `history?productVariantId=${serialProduct}&warehouseId=${warehouse!.id}&serialId=${createdSerial.id}&limit=100`);
      expect(secondSessionSerialHistory.items).toEqual(expect.arrayContaining([
        expect.objectContaining({ sourceDocumentId: serialDocument, serialId: createdSerial.id, movementType: "Receipt" }),
        expect.objectContaining({ serialId: createdSerial.id, movementType: "Issue" })
      ]));

      await secondSessionPage.goto("/inventory/traceability");
      const traceabilityPage = secondSessionPage.getByTestId("inventory-traceability-page");
      await expect(traceabilityPage.getByRole("table", { name: "تشغيلات ودفعات الإنتاج" })).toBeVisible();
      const lotRow = traceabilityPage.getByRole("row").filter({ hasText: "LOT-SEED-001" });
      await expect(lotRow).toBeVisible();
      await lotRow.getByRole("button", { name: "عرض التفاصيل", exact: true }).click();
      const lotDetail = secondSessionPage.getByRole("dialog");
      const lotMovementHistory = lotDetail.getByRole("table", { name: "سجل الحركات والتتبع", exact: true });
      const lotMovementRows = lotMovementHistory.locator("tbody tr");
      await expect.poll(() => lotMovementRows.count()).toBe(25);
      await expect(lotMovementHistory).toContainText("استلام مخزني");
      await expect(lotMovementHistory).toContainText("صرف مخزني");
      await expect(lotMovementHistory).toContainText("إدارة المخزون");
      const olderMovements = lotDetail.getByRole("button", { name: "عرض الحركات الأقدم", exact: true });
      await expect(olderMovements).toBeVisible();
      await olderMovements.click();
      await expect.poll(() => lotMovementRows.count()).toBe(26);
      await capture(secondSessionPage, "traceability-lot-detail-second-session-ar.png");
      await lotDetail.getByRole("button", { name: "إغلاق", exact: true }).click();

      await traceabilityPage.getByRole("button", { name: "الأرقام التسلسلية للقطع", exact: true }).click();
      const serialRow = traceabilityPage.getByRole("row").filter({ hasText: serialNumber });
      await expect(serialRow).toBeVisible();
      await serialRow.getByRole("button", { name: "عرض التفاصيل", exact: true }).click();
      const serialDetail = secondSessionPage.getByRole("dialog");
      await expect(serialDetail.getByText("تم الصرف", { exact: true })).toBeVisible();
      await expect(serialDetail).not.toContainText("غير متاح");
      const serialMovementHistory = serialDetail.getByRole("table", { name: "سجل الحركات والتتبع", exact: true });
      await expect(serialMovementHistory).toContainText("استلام مخزني");
      await expect(serialMovementHistory).toContainText("صرف مخزني");
      await expect(serialMovementHistory).toContainText("إدارة المخزون");
      await capture(secondSessionPage, "traceability-serial-detail-second-session-ar.png");
    } finally {
      await secondSessionContext.close();
    }
  });

  test("recovers and posts an opening-stock batch through the real browser after its create response is lost", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string }[]>(page, entityId, "warehouses");
    const warehouse = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    expect(warehouse, "the canonical active MAIN warehouse is required").toBeDefined();
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers });
    expect(productResponse.status()).toBe(200);
    const product = await productResponse.json() as { variantId: string; displayName: string };
    const uomResponse = await page.request.get(`/api/v1/catalog/variants/${product.variantId}/uoms`, { headers });
    expect(uomResponse.status()).toBe(200);
    const uoms = await uomResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(uom => uom.isBase && uom.status === "Active");
    expect(baseUom).toBeDefined();
    const before = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);

    await page.goto("/inventory?view=opening");
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    await page.getByRole("button", { name: /إدخال أرصدة متعددة/ }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption(warehouse!.id);
    const line = dialog.getByRole("region", { name: "الصنف 1", exact: true });
    await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    await expect(line.getByRole("combobox", { name: "وحدة الصنف 1", exact: true })).toHaveValue(baseUom!.uomId);
    await line.getByRole("spinbutton", { name: "كمية الصنف 1", exact: true }).fill("2");

    let committedStatus: number | undefined;
    let requestBody: { idempotencyKey: string } | undefined;
    await page.route("**/api/v1/inventory/legal-entities/*/opening-stock/batches", async route => {
      if (route.request().method() !== "POST") return route.continue();
      requestBody = route.request().postDataJSON() as { idempotencyKey: string };
      const invalidServerPayload = route.request().postDataJSON() as { lines: Array<{ movement: { productVariantId: string } }> };
      invalidServerPayload.lines[0]!.movement.productVariantId = crypto.randomUUID();
      const committed = await route.fetch({ postData: JSON.stringify(invalidServerPayload) });
      committedStatus = committed.status();
      await route.abort("failed");
    });
    const createRequest = page.waitForRequest(request => request.url().endsWith("/opening-stock/batches") && request.method() === "POST");
    await dialog.getByRole("button", { name: "فحص البيانات", exact: true }).click();
    await createRequest;
    await expect(dialog.getByRole("alert")).toBeVisible();
    expect(committedStatus).toBe(201);
    expect(requestBody?.idempotencyKey).toBeTruthy();

    await page.unroute("**/api/v1/inventory/legal-entities/*/opening-stock/batches");
    await page.reload();
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    await page.getByRole("button", { name: /إدخال أرصدة متعددة/ }).click();
    const recoveredDialog = page.getByRole("dialog");
    await expect(recoveredDialog.getByRole("status").filter({ hasText: "تم تسجيل 0 من أصل 1 صنف" })).toBeVisible();
    const recoveredLine = recoveredDialog.getByRole("region", { name: "الصنف 1", exact: true });
    await expect(recoveredLine.getByRole("combobox", { name: "الصنف*", exact: true })).toHaveValue(product.displayName);
    await expect(recoveredLine.getByText("يحتاج إلى تصحيح", { exact: true })).toBeVisible();
    await expect(recoveredDialog.getByRole("button", { name: "تسجيل الأصناف السليمة", exact: true })).toBeDisabled();
    const correctionResponse = page.waitForResponse(response => /\/opening-stock\/batches\/[^/]+\/lines\/[^/]+$/.test(response.url()) && response.request().method() === "PUT");
    const validationResponse = page.waitForResponse(response => response.url().includes("/opening-stock/batches/") && response.url().endsWith("/validate") && response.request().method() === "POST");
    await recoveredDialog.getByRole("button", { name: "حفظ التصحيحات وإعادة الفحص", exact: true }).click();
    expect((await correctionResponse).status()).toBe(200);
    expect((await validationResponse).status()).toBe(200);
    await expect(recoveredLine.getByText("جاهز للترحيل", { exact: true })).toBeVisible();
    await expect(recoveredDialog.getByRole("button", { name: "تسجيل الأصناف السليمة", exact: true })).toBeEnabled();

    const postResponse = page.waitForResponse(response => response.url().includes("/opening-stock/batches/") && response.url().endsWith("/post") && response.request().method() === "POST");
    await recoveredDialog.getByRole("button", { name: "تسجيل الأصناف السليمة", exact: true }).click();
    expect((await postResponse).status()).toBe(200);
    await expect(recoveredDialog.getByRole("status").filter({ hasText: "تم تسجيل 1 من أصل 1 صنف" })).toBeVisible();
    await expect(recoveredDialog.getByRole("region", { name: "الصنف 1", exact: true }).getByRole("combobox", { name: "الصنف*", exact: true })).toHaveValue(product.displayName);
    await capture(page, "19-opening-batch-recovered-posted-ar.png", false);
    await page.reload();
    const after = await getWarehouseOnHandByStatus(page, entityId, product.variantId, warehouse!.id);
    expect((after["Available"] ?? 0) - (before["Available"] ?? 0)).toBe(2);
    const recoveredBatch = await getInventory<{ status: string; postedLines: number }>(page, entityId,
      `opening-stock/batches/by-idempotency-key?key=${encodeURIComponent(requestBody!.idempotencyKey)}`);
    expect(recoveredBatch.status).toBe("Posted");
    expect(recoveredBatch.postedLines).toBe(1);
  });

  test("searches and pages real stock positions beyond the first 100 rows", async ({ page }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: 1440, height: 1000 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const catalogResponse = await page.request.get("/api/v1/catalog/products?page=1&pageSize=100&status=Active", { headers });
    expect(catalogResponse.status()).toBe(200);
    const catalog = await catalogResponse.json() as { items: readonly { defaultVariantId: string; displayName: string; sku: string; nature: string }[] };
    let product: { defaultVariantId: string; displayName: string; sku: string } | undefined;
    let baseUom: { uomId: string; isBase: boolean; status: string } | undefined;
    for (const candidate of catalog.items.filter(item => item.nature === "Goods" && item.sku)) {
      const existing = await getInventory<{ items: readonly unknown[] }>(page, entityId,
        `balances/page?productVariantId=${encodeURIComponent(candidate.defaultVariantId)}&limit=1`);
      if (existing.items.length !== 0) continue;
      const candidateUoms = await page.request.get(`/api/v1/catalog/variants/${candidate.defaultVariantId}/uoms`, { headers });
      expect(candidateUoms.status()).toBe(200);
      const items = await candidateUoms.json() as readonly { uomId: string; isBase: boolean; status: string }[];
      const candidateBaseUom = items.find(item => item.isBase && item.status === "Active");
      if (candidateBaseUom) { product = candidate; baseUom = candidateBaseUom; break; }
    }
    expect(product, "a seeded active good without prior Inventory movements and with an active base unit is required").toBeDefined();
    expect(baseUom).toBeDefined();

    const csrfResponse = await page.request.get("/api/v1/auth/csrf");
    expect(csrfResponse.status()).toBe(200);
    const { token } = await csrfResponse.json() as { token: string };
    const mutationHeaders = { ...headers, "X-CSRF-TOKEN": token };
    const postJson = async <T>(url: string, body: unknown): Promise<T> => {
      const response = await page.request.post(url, { headers: mutationHeaders, data: body });
      const text = await response.text();
      expect(response.status(), text).toBeGreaterThanOrEqual(200);
      expect(response.status(), text).toBeLessThan(300);
      return JSON.parse(text) as T;
    };
    const putJson = async (url: string, body: unknown): Promise<void> => {
      const response = await page.request.put(url, { headers: mutationHeaders, data: body });
      expect(response.status(), await response.text()).toBe(200);
    };

    const warehouseCode = `PAG${crypto.randomUUID().replaceAll("-", "").slice(0, 9).toUpperCase()}`;
    const warehouse = await postJson<{ id: string; defaultLocationId: string }>(
      `/api/v1/inventory/legal-entities/${entityId}/warehouses`,
      { code: warehouseCode, name: "Acceptance balance paging", locationMode: "Locations", pickingEnabled: false, putawayEnabled: false }
    );
    await putJson(`/api/v1/inventory/legal-entities/${entityId}/profiles/${product!.defaultVariantId}`, {
      productVariantId: product!.defaultVariantId,
      state: "StockTracked",
      tracking: "Quantity",
      valuation: "NonValuated",
      costing: null,
      negativeStock: "Disallow",
      defaultWarehouseId: warehouse.id,
      reservationMode: "Disabled"
    });

    const locations: { id: string; code: string }[] = [];
    for (let index = 1; index <= 101; index++) {
      const code = `P${String(index).padStart(3, "0")}`;
      const location = await postJson<{ id: string; code: string }>(
        `/api/v1/inventory/legal-entities/${entityId}/locations`,
        { warehouseId: warehouse.id, parentLocationId: warehouse.defaultLocationId, code, name: `Paging position ${index}`, locationType: "Bin", canHoldStock: true, canReceiveInto: true, canPickFrom: true }
      );
      locations.push(location);
    }

    const documentId = crypto.randomUUID();
    const today = new Date().toISOString().slice(0, 10);
    const receipt = await postJson<{ operations: readonly unknown[] }>(
      `/api/v1/inventory/legal-entities/${entityId}/receipts/batch`,
      {
        documentId,
        lines: locations.map((location, index) => ({
          lineId: crypto.randomUUID(),
          movement: {
            productVariantId: product!.defaultVariantId,
            warehouseId: warehouse.id,
            locationId: location.id,
            enteredUomId: baseUom!.uomId,
            enteredQuantity: 1,
            operationalDate: today,
            postingDate: today,
            idempotencyKey: `paging-${documentId}-${index + 1}`,
            sourceModule: "inventory",
            status: "Available",
            unitCost: null,
            currencyCode: null
          }
        }))
      }
    );
    expect(receipt.operations).toHaveLength(101);

    const firstPage = await getInventory<{ items: readonly { locationId: string }[]; hasMore: boolean; nextCursor: string | null }>(
      page, entityId, `balances/page?productVariantId=${product!.defaultVariantId}&warehouseId=${warehouse.id}&limit=100`
    );
    expect(firstPage.items).toHaveLength(100);
    expect(firstPage.hasMore).toBe(true);
    expect(firstPage.nextCursor).toBeTruthy();
    const secondPage = await getInventory<{ items: readonly { locationId: string }[]; hasMore: boolean }>(
      page, entityId, `balances/page?productVariantId=${product!.defaultVariantId}&warehouseId=${warehouse.id}&limit=100&cursor=${encodeURIComponent(firstPage.nextCursor!)}`
    );
    expect(secondPage.items).toHaveLength(1);
    expect(secondPage.hasMore).toBe(false);
    const summary = await getInventory<{ positionCount: number }>(page, entityId, `balances/summary?warehouseId=${warehouse.id}`);
    expect(summary.positionCount).toBe(101);

    await page.goto("/inventory?view=stock");
    await expect(page.getByRole("heading", { name: "المخزون المستودعي", exact: true })).toBeVisible();
    await page.getByRole("tab", { name: "أرصدة المخزون", exact: true }).click();
    const productSearch = page.getByRole("combobox", { name: "ابحث عن صنف", exact: true });
    await productSearch.fill(product!.sku);
    await page.getByRole("option").filter({ hasText: product!.sku }).first().click();
    const table = page.getByRole("table", { name: "أرصدة المخزون", exact: true });
    await expect.poll(async () => table.getByRole("row").count()).toBe(101);
    const paging = page.getByRole("navigation", { name: "التنقل بين الصفحات", exact: true });
    await paging.getByRole("button", { name: "التالي", exact: true }).click();
    await expect(paging.getByRole("button", { name: "الصفحة 2", exact: true })).toHaveAttribute("aria-current", "page");
    await expect.poll(async () => table.getByRole("row").count()).toBe(2);
    await capture(page, "20-stock-position-page-two-ar.png", false);
  });

  test("commits an instant transfer through the real browser workflow", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/transfers");
    await expect(page.getByRole("button", { name: "التبديل إلى الإنجليزية", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "التحويلات المستودعية", exact: true })).toBeVisible();
    await expect(page.getByText("إنشاء ومتابعة التحويلات المخزنية بين المستودعات والمواقع المصرح بها", { exact: true })).toBeVisible();

    await page.getByRole("button", { name: /إنشاء تحويل جديد/ }).click();
    const transferDialog = page.getByRole("dialog");
    await expect(transferDialog).toBeVisible();

    const productPicker = transferDialog.getByRole("combobox", { name: "الصنف*", exact: true });
    await productPicker.fill("EG-2-0001");
    await expect(page.getByRole("option").filter({ hasText: "EG-2-0001" }).first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();

    const selectors = transferDialog.getByRole("combobox");
    await selectors.nth(2).selectOption({ label: "MAIN - المخزن الرئيسي" });
    await selectors.nth(3).selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });
    const uomSelect = selectors.last();
    await uomSelect.selectOption({ index: 1 });
    await transferDialog.getByLabel("الكمية", { exact: true }).fill("1");
    const invalidFields = await transferDialog.locator("input:invalid, select:invalid").evaluateAll(elements => elements.map(element => ({
      tag: element.tagName,
      type: (element as HTMLInputElement).type,
      name: (element as HTMLInputElement).name,
      ariaLabel: element.getAttribute("aria-label"),
      value: (element as HTMLInputElement).value
    })));
    expect(invalidFields).toEqual([]);

    const createResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfers$/.test(response.url()) && response.request().method() === "POST");
    const shipResponse = page.waitForResponse(response => response.url().includes("/transfers/") && response.url().endsWith("/ship") && response.request().method() === "POST");
    await transferDialog.getByRole("button", { name: "إنشاء تحويل جديد", exact: true }).click();
    await createResponse;
    const shipResult = await shipResponse;
    expect(shipResult.status()).toBe(200);
    const shippedTransfer = await shipResult.json() as { status: string };
    expect(shippedTransfer.status).toBe("Received");
    await expect(transferDialog).toBeHidden();

    // Reconcile from the persisted source after the two-step instant operation.
    // This also proves a lost UI refresh cannot present a draft as completed.
    await page.reload();
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();
    // Transfers are ordered newest-first. The first data row is the persisted
    // command just committed; the UI deliberately does not expose its UUID.
    const transferRow = page.getByRole("row").nth(1);
    await expect(transferRow).toBeVisible({ timeout: 15_000 });
    await expect(transferRow).toContainText("تم الاستلام");
    await capture(page, "09-transfer-instant-ar.png", false);
  });

  test("creates, ships and partially receives a multi-line transfer in the browser", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/transfers");
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();
    const entityId = await page.locator("#entity-select").inputValue();
    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", {
      headers: { "X-Legal-Entity-Id": entityId }
    });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string; displayName: string };
    const uomsResponse = await page.request.get(`/api/v1/catalog/variants/${variant.variantId}/uoms`, {
      headers: { "X-Legal-Entity-Id": entityId }
    });
    expect(uomsResponse.status()).toBe(200);
    const uoms = await uomsResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(uom => uom.isBase && uom.status === "Active");
    expect(baseUom).toBeTruthy();

    await page.getByRole("button", { name: /إنشاء تحويل متعدد الأصناف/ }).click();
    const documentDialog = page.getByRole("dialog");
    await expect(documentDialog).toBeVisible();
    await documentDialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click();
    await expect(documentDialog.locator('input[aria-label^="الكمية "]')).toHaveCount(3);
    await documentDialog.getByRole("button", { name: "إزالة السطر", exact: true }).last().click();
    await expect(documentDialog.locator('input[aria-label^="الكمية "]')).toHaveCount(2);
    await documentDialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption({ label: "MAIN - المخزن الرئيسي" });
    await documentDialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });
    const sourceWarehouseId = await documentDialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).inputValue();
    const destinationWarehouseId = await documentDialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).inputValue();
    const sourceBefore = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, sourceWarehouseId);
    const destinationBefore = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, destinationWarehouseId);

    for (const lineNumber of [1, 2]) {
      await documentDialog.getByRole("button", { name: "فتح نافذة البحث المتقدم في الكتالوج", exact: true }).nth(lineNumber - 1).click();
      const productPickerDialog = page.getByRole("dialog").last();
      await productPickerDialog.getByPlaceholder("اكتب الاسم أو الرمز لتصفية القائمة...", { exact: true }).fill("EG-2-0001");
      const matchingProduct = productPickerDialog.getByRole("row").filter({ hasText: "EG-2-0001" });
      await expect(matchingProduct).toBeVisible();
      await matchingProduct.getByRole("button", { name: "اختيار", exact: true }).click();
      await expect(documentDialog.getByRole("combobox", { name: new RegExp(`السطر ${lineNumber}`) })).toHaveValue(variant.displayName);
      await documentDialog.getByLabel(new RegExp(`وحدة القياس ${lineNumber}`)).selectOption(baseUom!.uomId);
      await expect(documentDialog.getByLabel(new RegExp(`الكمية ${lineNumber}`))).toBeVisible();
      await documentDialog.getByLabel(new RegExp(`الكمية ${lineNumber}`)).fill("1");
      await expect(documentDialog.getByLabel(new RegExp(`وحدة القياس ${lineNumber}`))).not.toHaveValue("");
    }

    const createResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfer-documents$/.test(response.url()) && response.request().method() === "POST");
    const shipResponse = page.waitForResponse(response => response.url().includes("/transfer-documents/") && response.url().endsWith("/ship") && response.request().method() === "POST");
    await documentDialog.getByRole("button", { name: "إنشاء وشحن التحويل", exact: true }).click();
    const createResult = await createResponse;
    const createBody = await createResult.text();
    expect(createResult.status(), `${createBody} request=${createResult.request().postData() ?? ""}`).toBe(201);
    const created = JSON.parse(createBody) as { id: string; lines: readonly { id: string; status: string }[] };
    expect(created.lines).toHaveLength(2);
    const shippedResponse = await shipResponse;
    expect(shippedResponse.status()).toBe(200);
    await expect(documentDialog).toBeHidden();
    const shippedDocument = await getInventory<{
      status: string;
      lines: readonly { requestedQuantity: number; shippedQuantity: number; receivedQuantity: number }[];
    }>(page, entityId, `transfer-documents/${created.id}`);
    expect(shippedDocument.status).toBe("Shipped");
    expect(shippedDocument.lines).toHaveLength(2);
    expect(shippedDocument.lines.reduce((sum, line) => sum + line.shippedQuantity, 0)).toBe(2);
    expect(shippedDocument.lines.every(line => line.receivedQuantity === 0)).toBe(true);

    await page.reload();
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();
    const transferRows = page.getByRole("row").filter({ hasText: "EG-2-0001" }).filter({ hasText: "المخزن الرئيسي" }).filter({ hasText: "مركز توزيع القاهرة" });
    const inTransitRows = transferRows.filter({ hasText: "تم الشحن وفي الطريق" });
    await expect.poll(async () => await transferRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
    await expect.poll(async () => await inTransitRows.count()).toBeGreaterThanOrEqual(2);
    await transferRows.first().getByRole("button", { name: "استلام التحويل", exact: true }).click();
    const receiveDialog = page.getByRole("dialog");
    await receiveDialog.getByRole("textbox", { name: /^الكمية المستلمة/ }).fill("0.25");
    const damagedCondition = receiveDialog.getByRole("checkbox", { name: "الكمية المستلمة بحالة تالفة", exact: true });
    await damagedCondition.focus();
    await damagedCondition.press("Space");
    await expect(damagedCondition).toBeChecked();
    await capture(page, "21-transfer-damaged-receipt-ar.png", false);
    const receiveResponse = page.waitForResponse(response => response.url().includes("/receipts") && response.request().method() === "POST");
    await receiveDialog.getByRole("button", { name: "استلام التحويل", exact: true }).click();
    const damagedReceiptResponse = await receiveResponse;
    expect(damagedReceiptResponse.status()).toBe(200);
    expect(damagedReceiptResponse.request().postDataJSON()).toMatchObject({ quantity: 0.25, destinationStatus: "Damaged" });

    const partiallyReceived = await getInventory<{
      status: string;
      lines: readonly { requestedQuantity: number; shippedQuantity: number; receivedQuantity: number }[];
    }>(page, entityId, `transfer-documents/${created.id}`);
    expect(partiallyReceived.status).toBe("PartiallyReceived");
    expect(partiallyReceived.lines.reduce((sum, line) => sum + line.shippedQuantity, 0)).toBe(2);
    expect(partiallyReceived.lines.reduce((sum, line) => sum + line.receivedQuantity, 0)).toBe(0.25);
    expect(partiallyReceived.lines.reduce((sum, line) => sum + line.shippedQuantity - line.receivedQuantity, 0)).toBe(1.75);

    const sourceAfter = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, sourceWarehouseId);
    const destinationAfter = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, destinationWarehouseId);
    expect((sourceBefore.Available ?? 0) - (sourceAfter.Available ?? 0)).toBe(2);
    expect((sourceAfter.InTransit ?? 0) - (sourceBefore.InTransit ?? 0)).toBe(1.75);
    expect((destinationAfter.Available ?? 0) - (destinationBefore.Available ?? 0)).toBe(0);
    expect((destinationAfter.Damaged ?? 0) - (destinationBefore.Damaged ?? 0)).toBe(0.25);

    await page.reload();
    await expect.poll(async () => await transferRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
    await expect(transferRows.nth(0)).toContainText("مستلم جزئياً");
    await expect(transferRows.nth(1)).toContainText("تم الشحن وفي الطريق");
    await capture(page, "12-transfer-multi-line-partial-ar.png", false);
  });

  test("denies browser transfer receipt after destination permission revocation and recovers after regrant", async ({ page, browser }) => {
    test.setTimeout(90_000);
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string }[]>(page, entityId, "warehouses");
    const source = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    expect(source, "canonical source warehouse is required").toBeDefined();
    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const destinationName = `Revocation destination ${suffix}`;
    const destination = await postInventory<{ id: string }>(page, entityId, "warehouses", {
      code: `REVOKE-${suffix}`, name: destinationName, locationMode: "WarehouseOnly", branchId: null
    });
    const catalogResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers: { "X-Legal-Entity-Id": entityId } });
    expect(catalogResponse.status()).toBe(200);
    const product = await catalogResponse.json() as { variantId: string };
    const uomResponse = await page.request.get(`/api/v1/catalog/variants/${product.variantId}/uoms`, { headers: { "X-Legal-Entity-Id": entityId } });
    expect(uomResponse.status()).toBe(200);
    const uoms = await uomResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const uom = uoms.find(item => item.isBase && item.status === "Active");
    expect(uom).toBeDefined();
    const today = new Date().toISOString().slice(0, 10);
    const openingDocumentId = crypto.randomUUID();
    await postInventory(page, entityId, "receipts/batch", {
      documentId: openingDocumentId,
      lines: [{
        lineId: crypto.randomUUID(),
        movement: {
          productVariantId: product.variantId, warehouseId: source!.id, locationId: null,
          enteredUomId: uom!.uomId, enteredQuantity: 4, operationalDate: today, postingDate: today,
          idempotencyKey: `browser-revoke-stock:${openingDocumentId}`, sourceModule: "inventory",
          sourceDocumentId: openingDocumentId, status: "Available", unitCost: null, currencyCode: null
        }
      }]
    });
    const created = await postInventory<{ id: string; lines: readonly { id: string }[] }>(page, entityId, "transfer-documents", {
      sourceWarehouseId: source!.id,
      sourceLocationId: null,
      destinationWarehouseId: destination.id,
      destinationLocationId: null,
      mode: "InTransit",
      idempotencyKey: `browser-revoke-${crypto.randomUUID()}`,
      operationalDate: today,
      postingDate: today,
      lines: [
        { productVariantId: product.variantId, enteredUomId: uom!.uomId, enteredQuantity: 1 },
        { productVariantId: product.variantId, enteredUomId: uom!.uomId, enteredQuantity: 1 }
      ]
    });
    const ship = await postInventory<{ status: string }>(page, entityId, `transfer-documents/${created.id}/ship`, {});
    expect(ship.status).toBe("Shipped");

    const roleId = crypto.randomUUID();
    const roleSql = `DO $$ DECLARE tenant uuid; membership uuid; BEGIN
      SELECT t.id, m.id INTO tenant, membership FROM platform.tenant t
      JOIN platform.identity i ON i.tenant_id=t.id
      JOIN platform.membership m ON m.tenant_id=i.tenant_id AND m.identity_id=i.id
      WHERE t.slug='atlas-trading' AND i.email='staff-027@atlas.com' AND m.status='Active' LIMIT 1;
      IF tenant IS NULL OR membership IS NULL THEN RAISE EXCEPTION 'seeded destination identity is missing'; END IF;
      INSERT INTO platform.role(id,tenant_id,code,name,is_system_template,is_active,version)
        VALUES('${roleId}',tenant,'inventory-browser-${suffix}','Inventory browser revocation ${suffix}',false,true,1);
      INSERT INTO platform.role_permission(tenant_id,role_id,permission_code)
        VALUES(tenant,'${roleId}','inventory.transfer.receive');
      INSERT INTO platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
        VALUES(tenant,membership,'${roleId}','LegalEntity','${entityId}');
    END $$;`;
    executeDisposableAdminSql(roleSql);

    const destinationPage = await browser.newPage();
    try {
      await loginAs(destinationPage, "staff-027@atlas.com", true);
      await destinationPage.goto("/inventory/transfers");
      const row = destinationPage.getByRole("row").filter({ hasText: destinationName }).first();
      await expect(row).toBeVisible();
      const transferId = await row.getAttribute("data-transfer-id");
      expect(transferId).toBeTruthy();
      await row.getByRole("button", { name: "استلام التحويل", exact: true }).click();
      const receiveDialog = destinationPage.getByRole("dialog");
      const quantity = receiveDialog.getByLabel(/الكمية المستلمة/);
      await quantity.fill("1");

      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}'; DELETE FROM platform.role_permission WHERE role_id='${roleId}';`);
      expect(executeDisposableAdminSql(`SELECT count(*) FROM platform.role_permission WHERE role_id='${roleId}' AND permission_code='inventory.transfer.receive';`).trim()).toBe("0");
      const receiveButton = receiveDialog.getByRole("button", { name: "استلام التحويل", exact: true });
      await expect(receiveButton).toBeEnabled();
      const deniedResponsePromise = destinationPage.waitForResponse(response => new URL(response.url()).pathname.endsWith(`/transfers/${transferId}/receipts`) && response.request().method() === "POST");
      await receiveButton.click();
      const deniedResponse = await deniedResponsePromise;
      expect(new URL(deniedResponse.url()).pathname).toMatch(/\/receipts$/);
      console.info(`[Inventory transfer revocation] denied browser receipt HTTP ${deniedResponse.status()} at ${new URL(deniedResponse.url()).pathname}.`);
      expect(deniedResponse.status()).toBe(403);
      await expect(receiveDialog.getByRole("alert")).toBeVisible();
      const afterDenied = await getInventory<{ status: string; lines: readonly { receivedQuantity: number }[] }>(page, entityId, `transfer-documents/${created.id}`);
      expect(afterDenied.status).toBe("Shipped");
      expect(afterDenied.lines.every(line => line.receivedQuantity === 0)).toBe(true);

      executeDisposableAdminSql(`INSERT INTO platform.role_permission(tenant_id,role_id,permission_code) SELECT tenant_id,id,'inventory.transfer.receive' FROM platform.role WHERE id='${roleId}'; INSERT INTO platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) SELECT m.tenant_id,m.id,r.id,'LegalEntity','${entityId}' FROM platform.membership m JOIN platform.identity i ON i.tenant_id=m.tenant_id AND i.id=m.identity_id JOIN platform.role r ON r.tenant_id=m.tenant_id WHERE i.email='staff-027@atlas.com' AND r.id='${roleId}' AND m.status='Active';`);
      const recoveredResponsePromise = destinationPage.waitForResponse(response => new URL(response.url()).pathname.endsWith(`/transfers/${transferId}/receipts`) && response.request().method() === "POST");
      await receiveButton.click();
      const recoveredResponse = await recoveredResponsePromise;
      expect(new URL(recoveredResponse.url()).pathname).toMatch(/\/receipts$/);
      expect(recoveredResponse.status()).toBe(200);
      const recovered = await getInventory<{ status: string; lines: readonly { receivedQuantity: number }[] }>(page, entityId, `transfer-documents/${created.id}`);
      expect(recovered.status).toBe("PartiallyReceived");
      expect(recovered.lines.reduce((sum, line) => sum + line.receivedQuantity, 0)).toBe(1);
      await capture(destinationPage, "21-transfer-permission-revocation-recovered-ar.png", false);
    } finally {
      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}'; DELETE FROM platform.role_permission WHERE role_id='${roleId}'; DELETE FROM platform.role WHERE id='${roleId}';`);
      await destinationPage.close();
    }
  });

  test("recovers a persisted transfer draft after a lost response and browser refresh", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/transfers");
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();

    await page.getByRole("button", { name: /إنشاء تحويل متعدد الأصناف/ }).click();
    const documentDialog = page.getByRole("dialog");
    await documentDialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption({ label: "MAIN - المخزن الرئيسي" });
    await documentDialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });

    for (const lineNumber of [1, 2]) {
      const product = documentDialog.getByRole("combobox", { name: new RegExp(`السطر ${lineNumber}`) });
      await product.fill("EG-2-0001");
      await expect(page.getByRole("option").filter({ hasText: "EG-2-0001" }).first()).toBeVisible({ timeout: 15_000 });
      await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
      await documentDialog.getByLabel(new RegExp(`الكمية ${lineNumber}`)).fill("1");
    }

    let committedDraft: { id: string } | null = null;
    let responseDropped = false;
    const createRoute = /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfer-documents$/;
    await page.route(createRoute, async route => {
      if (responseDropped) {
        await route.continue();
        return;
      }
      responseDropped = true;
      const response = await route.fetch();
      expect(response.status()).toBe(201);
      committedDraft = await response.json() as { id: string };
      await route.abort("connectionreset");
    });

    await documentDialog.getByRole("button", { name: "إنشاء وشحن التحويل", exact: true }).click();
    await expect.poll(() => responseDropped).toBe(true);
    await expect(documentDialog.getByRole("alert")).toBeVisible();
    await page.unroute(createRoute);

    const entityId = await page.locator("#entity-select").inputValue();
    const persistedBeforeRefresh = await getInventory<{
      status: string;
      lines: readonly { transferId: string; requestedQuantity: number; shippedQuantity: number }[];
    }>(page, entityId, `transfer-documents/${committedDraft!.id}`);
    expect(persistedBeforeRefresh.status).toBe("Draft");
    expect(persistedBeforeRefresh.lines).toHaveLength(2);
    expect(persistedBeforeRefresh.lines.every(line => line.shippedQuantity === 0)).toBe(true);

    await page.reload();
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();
    for (const line of persistedBeforeRefresh.lines) {
      const recoveredDraftRow = page.locator(`tr[data-transfer-id="${line.transferId}"]`);
      await expect(recoveredDraftRow).toBeVisible();
      const shipResponse = page.waitForResponse(response => response.url().endsWith(`/transfers/${line.transferId}/ship`) && response.request().method() === "POST");
      await recoveredDraftRow.getByRole("button", { name: "شحن البضاعة", exact: true }).click();
      expect((await shipResponse).status()).toBe(200);
      await expect(recoveredDraftRow.getByRole("button", { name: "شحن البضاعة", exact: true })).toHaveCount(0);
    }

    const recovered = await getInventory<{
      status: string;
      lines: readonly { requestedQuantity: number; shippedQuantity: number; receivedQuantity: number }[];
    }>(page, entityId, `transfer-documents/${committedDraft!.id}`);
    expect(recovered.status).toBe("Shipped");
    expect(recovered.lines).toHaveLength(2);
    expect(recovered.lines.every(line => line.shippedQuantity === line.requestedQuantity && line.receivedQuantity === 0)).toBe(true);
  });

  test("retries a transfer after its committed create response is lost", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/transfers");
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();

    await page.getByRole("button", { name: /إنشاء تحويل متعدد الأصناف/ }).click();
    const documentDialog = page.getByRole("dialog");
    await documentDialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption({ label: "MAIN - المخزن الرئيسي" });
    await documentDialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });

    const entityId = await page.locator("#entity-select").inputValue();
    const resolvedProductResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", {
      headers: { "X-Legal-Entity-Id": entityId }
    });
    expect(resolvedProductResponse.status()).toBe(200);
    const resolvedProduct = await resolvedProductResponse.json() as { displayName: string };

    for (const lineNumber of [1, 2]) {
      const product = documentDialog.getByRole("combobox", { name: new RegExp(`السطر ${lineNumber}`) });
      await documentDialog.getByRole("button", { name: "فتح نافذة البحث المتقدم في الكتالوج", exact: true }).nth(lineNumber - 1).click();
      const productPickerDialog = page.getByRole("dialog").last();
      await productPickerDialog.getByPlaceholder("اكتب الاسم أو الرمز لتصفية القائمة...", { exact: true }).fill("EG-2-0001");
      const matchingProduct = productPickerDialog.getByRole("row").filter({ hasText: "EG-2-0001" });
      await expect(matchingProduct).toBeVisible();
      await matchingProduct.getByRole("button", { name: "اختيار", exact: true }).click();
      await expect(product).toHaveValue(resolvedProduct.displayName);
      await documentDialog.getByLabel(new RegExp(`الكمية ${lineNumber}`)).fill("1");
      await expect(documentDialog.getByLabel(new RegExp(`وحدة القياس ${lineNumber}`))).not.toHaveValue("");
    }

    let firstCreate: { id: string; idempotencyKey: string } | null = null;
    let firstRequest: { idempotencyKey: string } | null = null;
    let responseDropped = false;
    const createDocumentRoute = /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfer-documents$/;
    await page.route(createDocumentRoute, async route => {
      if (responseDropped) {
        await route.continue();
        return;
      }
      responseDropped = true;
      firstRequest = route.request().postDataJSON() as { idempotencyKey: string };
      const response = await route.fetch();
      expect(response.status()).toBe(201);
      firstCreate = await response.json() as { id: string; idempotencyKey: string };
      await route.abort("connectionreset");
    });

    await documentDialog.getByRole("button", { name: "إنشاء وشحن التحويل", exact: true }).click();
    await expect.poll(() => responseDropped).toBe(true);
    await expect(documentDialog).toBeVisible();
    await expect(documentDialog.getByRole("alert")).toBeVisible();

    const retryRequest = page.waitForRequest(request => createDocumentRoute.test(request.url()) && request.method() === "POST");
    const retryResponse = page.waitForResponse(response => createDocumentRoute.test(response.url()) && response.request().method() === "POST");
    const shipResponse = page.waitForResponse(response => response.url().includes("/transfer-documents/") && response.url().endsWith("/ship") && response.request().method() === "POST");
    await documentDialog.getByRole("button", { name: "إنشاء وشحن التحويل", exact: true }).click();
    const retriedRequest = await retryRequest;
    const retriedBody = retriedRequest.postDataJSON() as { idempotencyKey: string };
    const capturedFirstRequest = firstRequest as { idempotencyKey: string } | null;
    if (!capturedFirstRequest) throw new Error("The committed transfer create request was not captured.");
    expect(retriedBody.idempotencyKey).toBe(capturedFirstRequest.idempotencyKey);
    const retriedCreate = await retryResponse;
    expect(retriedCreate.status()).toBe(201);
    const retriedDocument = await retriedCreate.json() as { id: string; lines: readonly unknown[] };
    const capturedFirstCreate = firstCreate as { id: string; idempotencyKey: string } | null;
    if (!capturedFirstCreate) throw new Error("The committed transfer response was not captured.");
    expect(retriedDocument.id).toBe(capturedFirstCreate.id);
    expect(retriedDocument.lines).toHaveLength(2);
    expect((await shipResponse).status()).toBe(200);
    await expect(documentDialog).toBeHidden();
    await page.unroute(createDocumentRoute);

    await page.reload();
    const savedRows = page.getByRole("row").filter({ hasText: "EG-2-0001" }).filter({ hasText: "المخزن الرئيسي" }).filter({ hasText: "مركز توزيع القاهرة" });
    await expect.poll(async () => await savedRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
    await expect.poll(async () => await savedRows.filter({ hasText: "تم الشحن وفي الطريق" }).count()).toBeGreaterThanOrEqual(2);
  });

  test("counting persists inline batch entry across refresh", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();

    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await expect(createDialog).toBeVisible();
    const warehouseSelect = createDialog.getByLabel("المستودع المستهدف");
    await expect(warehouseSelect).toHaveValue("");
    await expect(createDialog.getByLabel("نطاق الموقع")).toBeHidden();
    await capture(page, "22-count-warehouse-choice-required-ar.png", false);
    await warehouseSelect.selectOption({ label: "MAIN - المخزن الرئيسي" });
    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { id: string; number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);
    await expect(createDialog).toBeHidden();

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("إدخال نتائج الجرد", { exact: true })).toBeVisible();
    const quantityInputs = detailDialog.locator('input[type="number"]');
    await expect(quantityInputs).toHaveCount(createdCount.lines);
    await expect(quantityInputs.first()).toBeVisible();
    await quantityInputs.first().fill("0");
    const batchEntryResponse = page.waitForResponse(response => response.url().includes("/entries") && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true }).click();
    const batchEntry = await batchEntryResponse;
    expect(batchEntry.status()).toBe(200);
    const batchSummary = await batchEntry.json() as { summary: { lines: number; countedLines: number } };
    expect(batchSummary.summary.lines).toBe(createdCount.lines);
    expect(batchSummary.summary.countedLines).toBe(1);
    await expect(detailDialog.getByText(`1 / ${createdCount.lines}`, { exact: true })).toBeVisible();
    await expect(detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true })).toBeEnabled();
    await detailDialog.getByRole("button", { name: "إغلاق", exact: true }).click();

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const reopened = page.getByRole("dialog");
    await expect(reopened.locator('input[type="number"]')).toHaveCount(createdCount.lines);
    await expect(reopened.locator('input[type="number"]').first()).toHaveValue("0");
    await expect(reopened.getByText(`1 / ${createdCount.lines}`, { exact: true })).toBeVisible();
    await capture(page, "08-count-inline-batch-ar.png", false);
  });

  test("creates a populated location-scoped count and persists its inline entry", async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);

    // Add an independently keyed, valued receipt through the owner API so
    // earlier transfer journeys cannot consume this count fixture's stock.
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const productResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers });
    expect(productResponse.status()).toBe(200);
    const product = await productResponse.json() as { variantId: string };
    const uomsResponse = await page.request.get(`/api/v1/catalog/variants/${product.variantId}/uoms`, { headers });
    expect(uomsResponse.status()).toBe(200);
    const uoms = await uomsResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(uom => uom.isBase && uom.status === "Active");
    expect(baseUom).toBeDefined();
    const warehouses = await getInventory<readonly { id: string; code: string }[]>(page, entityId, "warehouses");
    const countWarehouse = warehouses.find(warehouse => warehouse.code === "CAIRO-DC");
    expect(countWarehouse).toBeDefined();
    const locations = await getInventory<readonly { id: string; code: string; canReceiveInto: boolean }[]>(
      page, entityId, `warehouses/${countWarehouse!.id}/locations`
    );
    const countLocation = locations.find(location => location.code === "DEFAULT" && location.canReceiveInto);
    expect(countLocation).toBeDefined();
    await postInventory(page, entityId, "receipts/confirm", {
      productVariantId: product.variantId,
      warehouseId: countWarehouse!.id,
      locationId: countLocation!.id,
      enteredUomId: baseUom!.uomId,
      enteredQuantity: 1,
      operationalDate: new Date().toISOString().slice(0, 10),
      postingDate: new Date().toISOString().slice(0, 10),
      idempotencyKey: `e2e:location-count:${crypto.randomUUID()}`,
      sourceModule: "inventory",
      unitCost: 1,
      currencyCode: "EGP"
    });

    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();

    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await expect(createDialog).toBeVisible();
    await createDialog.getByRole("combobox").first().selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });

    const locationScope = createDialog.locator("select").nth(1);
    await expect(locationScope).toBeVisible();
    await locationScope.selectOption({ label: "DEFAULT - موقع افتراضي" });

    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { id: string; number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);
    await expect(createDialog).toBeHidden();

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await expect(countRow).toContainText("موقع افتراضي");
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();

    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("إدخال نتائج الجرد", { exact: true })).toBeVisible();
    const quantityInputs = detailDialog.locator('input[type="number"]');
    await expect(quantityInputs).toHaveCount(createdCount.lines);
    await quantityInputs.first().fill("0");
    const batchEntryResponse = page.waitForResponse(response => response.url().includes("/entries") && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true }).click();
    expect((await batchEntryResponse).status()).toBe(200);
    await detailDialog.getByRole("button", { name: "إغلاق", exact: true }).click();

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(refreshedCountRow).toContainText("موقع افتراضي");
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const refreshedQuantityInputs = page.getByRole("dialog").locator('input[type="number"]');
    await expect(refreshedQuantityInputs).toHaveCount(createdCount.lines);
    await expect(refreshedQuantityInputs.first()).toHaveValue("0");
    await capture(page, "11-count-location-scoped-ar.png", false);
  });

  test("renders a populated blind count without revealing book quantities", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();

    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await expect(createDialog).toBeVisible();
    await createDialog.getByRole("combobox").first().selectOption({ label: "MAIN - المخزن الرئيسي" });
    await createDialog.locator("select").last().selectOption("Blind");
    await expect(createDialog.getByText("جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة", { exact: true })).toBeVisible();

    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة", { exact: true })).toBeVisible();
    await expect(detailDialog.locator('input[type="number"]')).toHaveCount(createdCount.lines);
    await expect(detailDialog.locator("tbody tr")).toHaveCount(createdCount.lines);
    await expect(detailDialog.getByRole("columnheader", { name: "الكمية الدفترية", exact: true })).toHaveCount(0);
    await expect(detailDialog.getByRole("columnheader", { name: "الفرق", exact: true })).toHaveCount(0);
    await capture(page, "10-count-blind-ar.png", false);
  });

  test("completes blind count approval and posting with an independent approver", async ({ page, browser }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const entityId = await page.locator("#entity-select").inputValue();
    const csrfResponse = await page.request.get("/api/v1/auth/csrf");
    expect(csrfResponse.status()).toBe(200);
    const { token } = await csrfResponse.json() as { token: string };
    const policyResponse = await page.request.put(`/api/v1/inventory/legal-entities/${entityId}/policy`, {
      headers: { "X-CSRF-TOKEN": token },
      data: { adjustmentApprovalMode: "ApprovalRequired", separationOfDuties: true, operationalCutoffDate: null }
    });
    expect(policyResponse.status()).toBe(200);

    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await createDialog.getByRole("combobox").first().selectOption({ label: "MAIN - المخزن الرئيسي" });
    await createDialog.locator("select").last().selectOption("Blind");
    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { id: string; number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة", { exact: true })).toBeVisible();

    const quantityInputs = detailDialog.locator('input[type="number"]');
    await expect(quantityInputs.first()).toBeVisible({ timeout: 15_000 });
    const visibleLineCount = await quantityInputs.count();
    expect(visibleLineCount).toBeGreaterThan(0);
    for (let index = 0; index < visibleLineCount; index += 1) {
      // The disposable seed has eight available units and two reserved units;
      // six is an independent physical result that preserves the reservation
      // invariant while still producing a real approval-required variance.
      await quantityInputs.nth(index).fill("6");
    }
    const batchEntryResponse = page.waitForResponse(response => response.url().includes("/entries") && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true }).click();
    expect((await batchEntryResponse).status()).toBe(200);

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const refreshedDialog = page.getByRole("dialog");
    await expect(refreshedDialog.getByText("جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة", { exact: true })).toBeVisible();
    await expect(refreshedDialog.getByRole("columnheader", { name: "الكمية الدفترية", exact: true })).toHaveCount(0);
    await expect(refreshedDialog.getByRole("columnheader", { name: "الفرق", exact: true })).toHaveCount(0);
    const persistedBlindLines = await getInventory<{
      items: readonly { counted?: number | null; expected?: number | null }[];
      totalCount: number;
    }>(page, await page.locator("#entity-select").inputValue(), `counts/${createdCount.id}/lines?page=1&pageSize=1000`);
    expect(persistedBlindLines.totalCount).toBe(createdCount.lines);
    expect(persistedBlindLines.items.every(line => line.counted === 6 && (line.expected === null || line.expected === undefined)), JSON.stringify(persistedBlindLines.items)).toBe(true);
    for (const input of await refreshedDialog.locator('input[type="number"]').all()) {
      await expect(input).toHaveValue("6");
    }

    const submitResponse = page.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/submit`) && response.request().method() === "POST");
    await refreshedDialog.getByRole("button", { name: "إرسال الجرد للمراجعة", exact: true }).click();
    expect((await submitResponse).status()).toBe(200);
    await expect(refreshedDialog.getByRole("status")).toContainText("هذا الجرد يحتاج إلى اعتماد مستقل قبل الترحيل.");

    // The creator cannot approve their own blind count. Prove the separation
    // rule at the real API boundary before using the independent approver.
    const selfApprovalResponse = page.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/approve`) && response.request().method() === "POST");
    await refreshedDialog.getByRole("button", { name: "اعتماد الجرد", exact: true }).click();
    expect((await selfApprovalResponse).status()).toBeGreaterThanOrEqual(400);

    const approverPage = await browser.newPage({ viewport: { width: 1280, height: 900 } });
    try {
      await loginAs(approverPage, "inventory-approver@atlas.com");
      await approverPage.goto("/inventory/counts");
      const approverRow = approverPage.getByRole("row").filter({ hasText: createdCount.number });
      await expect(approverRow).toBeVisible({ timeout: 15_000 });
      await approverRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
      const approverDialog = approverPage.getByRole("dialog");
      await expect(approverDialog.getByRole("button", { name: "اعتماد الجرد", exact: true })).toBeVisible();
      const approvalResponse = approverPage.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/approve`) && response.request().method() === "POST");
      await approverDialog.getByRole("button", { name: "اعتماد الجرد", exact: true }).click();
      expect((await approvalResponse).status()).toBe(200);
      await expect(approverDialog.getByRole("button", { name: "ترحيل الجرد واعتماد التسويات", exact: true })).toBeVisible();

      const postResponse = approverPage.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/post`) && response.request().method() === "POST");
      await approverDialog.getByRole("button", { name: "ترحيل الجرد واعتماد التسويات", exact: true }).click();
      expect((await postResponse).status()).toBe(200);
      await expect(approverDialog).toBeHidden();

      await approverPage.reload();
      const postedRow = approverPage.getByRole("row").filter({ hasText: createdCount.number });
      await expect(postedRow).toContainText("مرحل ومكتمل");
      await postedRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
      const postedDialog = approverPage.getByRole("dialog");
      await expect(postedDialog.getByText("جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة", { exact: true })).toBeVisible();
      await expect(postedDialog.locator('input[type="number"]')).toHaveCount(0);

      const entityId = await approverPage.locator("#entity-select").inputValue();
      const postedLines = await getInventory<{
        items: readonly {
          productVariantId: string;
          warehouseId: string;
          locationId: string;
          stockStatus: string;
          lotId?: string | null;
          serialId?: string | null;
          counted?: number | null;
        }[];
        totalCount: number;
      }>(approverPage, entityId, `counts/${createdCount.id}/lines?page=1&pageSize=1000`);
      expect(postedLines.totalCount).toBe(createdCount.lines);
      expect(postedLines.items.every(line => line.counted === 6)).toBe(true);
      for (const line of postedLines.items) {
        const balances = await getInventory<readonly {
          productVariantId: string;
          warehouseId: string;
          locationId: string;
          stockStatus: string;
          lotId?: string | null;
          serialId?: string | null;
          onHandBaseQuantity: number;
        }[]>(approverPage, entityId, `balances?productVariantId=${line.productVariantId}&warehouseId=${line.warehouseId}&limit=500`);
        const balance = balances.find(candidate =>
          candidate.locationId === line.locationId &&
          candidate.stockStatus === line.stockStatus &&
          (candidate.lotId ?? null) === (line.lotId ?? null) &&
          (candidate.serialId ?? null) === (line.serialId ?? null)
        );
        expect(balance?.onHandBaseQuantity ?? 0).toBe(line.counted);
      }
      await capture(approverPage, "13-count-blind-approved-posted-ar.png", false);
    } finally {
      await approverPage.close();
    }
  });

  test("replays a lost-response barcode scan without double counting", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const entityId = await page.locator("#entity-select").inputValue();
    const legalEntityHeader = { "X-Legal-Entity-Id": entityId };
    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-1-0002", { headers: legalEntityHeader });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string };
    const uomsResponse = await page.request.get(`/api/v1/catalog/variants/${variant.variantId}/uoms`, { headers: legalEntityHeader });
    expect(uomsResponse.status()).toBe(200);
    const uoms = await uomsResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(uom => uom.isBase && uom.status === "Active");
    expect(baseUom).toBeTruthy();

    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const warehouse = await postInventory<{ id: string }>(page, entityId, "warehouses", {
      code: `SCAN-${suffix}`,
      name: `Replay acceptance ${suffix}`,
      locationMode: "Locations"
    });
    const location = await postInventory<{ id: string }>(page, entityId, "locations", {
      warehouseId: warehouse.id,
      code: `R-${suffix}`,
      name: `Replay bin ${suffix}`,
      locationType: "Bin",
      barcode: `LOC-R-${suffix}`,
      canHoldStock: true,
      canReceiveInto: true,
      canPickFrom: true
    });
    const lotNumber = `LOT-REPLAY-${suffix}`;
    const today = new Date().toISOString().slice(0, 10);
    const lot = await postInventory<{ id: string }>(page, entityId, "lots", {
      productVariantId: variant.variantId,
      lotNumber,
      manufacturedOn: today,
      expiresOn: `${Number(today.slice(0, 4)) + 1}${today.slice(4)}`,
      supplierReference: `scan-replay-${suffix}`
    });
    await postInventory(page, entityId, "receipts/confirm", {
      productVariantId: variant.variantId,
      warehouseId: warehouse.id,
      locationId: location.id,
      enteredUomId: baseUom!.uomId,
      enteredQuantity: 1,
      operationalDate: today,
      postingDate: today,
      idempotencyKey: `scan-replay-${suffix}`,
      sourceModule: "inventory",
      status: "Available",
      lotId: lot.id
    });

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await createDialog.getByRole("combobox").first().selectOption({ label: `SCAN-${suffix} - Replay acceptance ${suffix}` });
    const locationScope = createDialog.locator("select").nth(1);
    await expect(locationScope).toBeVisible();
    await locationScope.selectOption({ label: `R-${suffix} - Replay bin ${suffix}` });
    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { number: string; lines: number };
    expect(createdCount.lines).toBe(1);

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("إدخال نتائج الجرد", { exact: true })).toBeVisible();

    let intercepted = false;
    await page.route(/\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts\/[^/]+\/scan$/, async route => {
      if (intercepted) {
        await route.continue();
        return;
      }
      intercepted = true;
      const response = await route.fetch();
      await response.body();
      await route.abort("connectionreset");
    });

    const scanInput = detailDialog.getByPlaceholder("امسح الباركود أو كود الصنف", { exact: true });
    await scanInput.focus();
    await expect(scanInput).toBeFocused();
    await scanInput.fill(lotNumber);
    await scanInput.press("Enter");
    await expect.poll(() => intercepted).toBe(true);

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const recoveredDialog = page.getByRole("dialog");
    const recoveredScanInput = recoveredDialog.getByPlaceholder("امسح الباركود أو كود الصنف", { exact: true });
    await expect(recoveredScanInput).toHaveValue(lotNumber);
    await expect(recoveredScanInput).toBeDisabled();

    const replayResponse = page.waitForResponse(response => response.url().includes("/scan") && response.request().method() === "POST");
    await recoveredDialog.getByRole("button", { name: "إعادة محاولة المسح المحفوظ", exact: true }).click();
    const replay = await replayResponse;
    const replayBodyText = await replay.text();
    expect(replay.status(), `${replay.url()} ${replayBodyText}`).toBe(200);
    const replayBody = JSON.parse(replayBodyText) as { summary: { countedLines: number; lines: number } };
    expect(replayBody.summary.lines).toBe(createdCount.lines);
    expect(replayBody.summary.countedLines).toBe(1);
    await expect(recoveredScanInput).toHaveValue("");
    await page.unroute(/\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts\/[^/]+\/scan$/);
  });

  test("keeps ambiguous session scans unresolved until a specific lot is scanned", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const entityId = await page.locator("#entity-select").inputValue();
    const legalEntityHeader = { "X-Legal-Entity-Id": entityId };

    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-1-0002", { headers: legalEntityHeader });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string };
    const uomsResponse = await page.request.get(`/api/v1/catalog/variants/${variant.variantId}/uoms`, { headers: legalEntityHeader });
    expect(uomsResponse.status()).toBe(200);
    const uoms = await uomsResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(uom => uom.isBase && uom.status === "Active");
    expect(baseUom).toBeTruthy();

    const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
    const warehouse = await postInventory<{ id: string }>(page, entityId, "warehouses", {
      code: `SCAN-${suffix}`,
      name: `Ambiguity acceptance ${suffix}`,
      locationMode: "Locations"
    });
    const firstLocation = await postInventory<{ id: string }>(page, entityId, "locations", {
      warehouseId: warehouse.id,
      code: `A-${suffix}`,
      name: `Scan bin A ${suffix}`,
      locationType: "Bin",
      barcode: `LOC-A-${suffix}`,
      canHoldStock: true,
      canReceiveInto: true,
      canPickFrom: true
    });
    const secondLocation = await postInventory<{ id: string }>(page, entityId, "locations", {
      warehouseId: warehouse.id,
      code: `B-${suffix}`,
      name: `Scan bin B ${suffix}`,
      locationType: "Bin",
      barcode: `LOC-B-${suffix}`,
      canHoldStock: true,
      canReceiveInto: true,
      canPickFrom: true
    });
    const today = new Date().toISOString().slice(0, 10);
    const lotA = `LOT-A-${suffix}`;
    const lotB = `LOT-B-${suffix}`;
    const firstLot = await postInventory<{ id: string }>(page, entityId, "lots", {
      productVariantId: variant.variantId,
      lotNumber: lotA,
      manufacturedOn: today,
      expiresOn: `${Number(today.slice(0, 4)) + 1}${today.slice(4)}`,
      supplierReference: `scan-${suffix}`
    });
    const secondLot = await postInventory<{ id: string }>(page, entityId, "lots", {
      productVariantId: variant.variantId,
      lotNumber: lotB,
      manufacturedOn: today,
      expiresOn: `${Number(today.slice(0, 4)) + 1}${today.slice(4)}`,
      supplierReference: `scan-${suffix}`
    });
    for (const [location, lot, key] of [
      [firstLocation, firstLot, `scan-a-${suffix}`],
      [secondLocation, secondLot, `scan-b-${suffix}`]
    ] as const) {
      await postInventory(page, entityId, "receipts/confirm", {
        productVariantId: variant.variantId,
        warehouseId: warehouse.id,
        locationId: location.id,
        enteredUomId: baseUom!.uomId,
        enteredQuantity: 1,
        operationalDate: today,
        postingDate: today,
        idempotencyKey: key,
        sourceModule: "inventory",
        status: "Available",
        lotId: lot.id
      });
    }

    // The warehouse and stock positions were created through direct API calls;
    // refresh the cached warehouse query before selecting the new count scope.
    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await createDialog.getByRole("combobox").first().selectOption({ label: `SCAN-${suffix} - Ambiguity acceptance ${suffix}` });
    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { id: string; number: string; lines: number };
    expect(createdCount.lines).toBe(2);
    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();

    const detailDialog = page.getByRole("dialog");
    const scanInput = detailDialog.getByPlaceholder("امسح الباركود أو كود الصنف", { exact: true });
    const ambiguityResponse = page.waitForResponse(response => response.url().endsWith("/scan") && response.request().method() === "POST");
    await scanInput.fill("EG-1-0002");
    await detailDialog.getByRole("button", { name: "تطبيق المسح", exact: true }).click();
    const ambiguityResult = await ambiguityResponse;
    const ambiguityBody = await ambiguityResult.text();
    expect(ambiguityResult.status(), ambiguityBody).toBeGreaterThanOrEqual(400);
    expect(ambiguityBody).toContain("inventory.scan_ambiguous");
    await expect(detailDialog.getByRole("alert")).toHaveText("هذا الكود يطابق أكثر من صنف في جلسة الجرد. امسح رقم التشغيلة أو الرقم التسلسلي الأدق.");
    await expect(scanInput).toHaveValue("EG-1-0002");
    await expect(detailDialog.locator("strong").first()).toHaveText("0 / 2");
    await expect(detailDialog.locator('input[type="number"]')).toHaveCount(2);
    await expect(detailDialog.locator('input[type="number"]').nth(0)).toHaveValue("");
    await expect(detailDialog.locator('input[type="number"]').nth(1)).toHaveValue("");

    for (const lotCode of [lotA, lotB]) {
      const scanResponse = page.waitForResponse(response => response.url().endsWith("/scan") && response.request().method() === "POST");
      await scanInput.fill(lotCode);
      await detailDialog.getByRole("button", { name: "تطبيق المسح", exact: true }).click();
      expect((await scanResponse).status()).toBe(200);
    }
    await expect(detailDialog.locator("strong").first()).toHaveText("2 / 2");
    await expect(scanInput).toHaveValue("");

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const refreshedLines = await getInventory<{
      items: readonly { counted?: number | null }[];
      totalCount: number;
    }>(page, await page.locator("#entity-select").inputValue(), `counts/${createdCount.id}/lines?page=1&pageSize=1000`);
    expect(refreshedLines.totalCount).toBe(2);
    expect(refreshedLines.items.filter(line => line.counted === 1)).toHaveLength(2);
    await expect(page.getByRole("dialog").locator('input[type="number"]')).toHaveCount(2);
    for (const input of await page.getByRole("dialog").locator('input[type="number"]').all()) {
      await expect(input).toHaveValue("1");
    }
  });

  test("shows a recoverable load error instead of an empty stock state", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    const balancesRoute = /\/api\/v1\/inventory\/legal-entities\/[^/]+\/balances\/page(?:\?.*)?$/;
    let failedRequests = 0;
    await page.route(balancesRoute, async route => {
      failedRequests += 1;
      await route.fulfill({ status: 503, contentType: "application/json", body: JSON.stringify({ code: "service_unavailable" }) });
    });

    await page.goto("/inventory?view=stock");
    const stockSearch = page.getByRole("combobox", { name: "ابحث عن صنف", exact: true });
    await stockSearch.fill("EG-2-0001");
    await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
    const stockFailure = page.getByRole("alert").filter({ hasText: "تعذر تحميل بيانات المخزون" });
    await expect(stockFailure).toBeVisible();
    await expect.poll(() => failedRequests).toBeGreaterThan(0);
    await expect(page.getByText("لا توجد بيانات مسجلة حتى الآن.", { exact: true })).toHaveCount(0);
    await capture(page, "14-stock-load-error-ar.png", false);

    await page.unroute(balancesRoute);
    const successfulBalanceResponse = page.waitForResponse(response => balancesRoute.test(new URL(response.url()).pathname + new URL(response.url()).search) && response.status() === 200);
    await page.getByRole("button", { name: "إعادة المحاولة", exact: true }).click();
    expect((await successfulBalanceResponse).status()).toBe(200);
    await expect(page.getByRole("table", { name: "أرصدة المخزون", exact: true }).getByRole("row").filter({ hasText: "EG-2-0001" }).first()).toBeVisible();
    await expect(page.getByRole("alert").filter({ hasText: "تعذر تحميل بيانات المخزون" })).toHaveCount(0);
    await capture(page, "15-stock-load-recovered-ar.png", false);
  });

  test("measures the real UI interaction matrix for receipt, issue, transfer, and physical count", async ({ page }) => {
    const selectedMeasurementCase = process.env["INVENTORY_MEASUREMENT_CASE"] ?? null;
    test.setTimeout(selectedMeasurementCase === "transfer-1" ? 120_000 : 900_000);
    page.setDefaultTimeout(selectedMeasurementCase === "transfer-1" ? 8_000 : 30_000);
    page.setDefaultNavigationTimeout(selectedMeasurementCase === "transfer-1" ? 15_000 : 30_000);
    await page.setViewportSize({ width: 1440, height: 1000 });
    await login(page);
    const entityId = await page.locator("#entity-select").inputValue();
    const headers = { "X-Legal-Entity-Id": entityId };
    const variantResponse = await page.request.get("/api/v1/catalog/resolve/EG-2-0001", { headers });
    expect(variantResponse.status()).toBe(200);
    const variant = await variantResponse.json() as { variantId: string };
    const uomResponse = await page.request.get(`/api/v1/catalog/variants/${variant.variantId}/uoms`, { headers });
    expect(uomResponse.status()).toBe(200);
    const uoms = await uomResponse.json() as readonly { uomId: string; isBase: boolean; status: string }[];
    const baseUom = uoms.find(item => item.isBase && item.status === "Active");
    expect(baseUom).toBeDefined();
    const warehouses = await getInventory<readonly { id: string; code: string; name: string; status: string }[]>(page, entityId, "warehouses");
    const main = warehouses.find(item => item.code === "MAIN" && item.status === "Active");
    const destination = warehouses.find(item => item.code === "CAIRO-DC" && item.status === "Active");
    expect(main, "canonical MAIN warehouse is required for measurement fixtures").toBeDefined();
    expect(destination, "canonical CAIRO-DC destination is required for the one-line transfer").toBeDefined();
    const today = new Date().toISOString().slice(0, 10);
    const results: Array<Record<string, unknown>> = [];
    if (selectedMeasurementCase && !/^(receipt|issue|transfer|count)-(1|20|100)$/.test(selectedMeasurementCase)) {
      throw new Error(`Unsupported inventory measurement case selector: ${selectedMeasurementCase}`);
    }
    const shouldMeasure = (kind: string, size: number): boolean => selectedMeasurementCase === null || selectedMeasurementCase === `${kind}-${size}`;
    let stackUnavailable: string | null = null;
    const stackReadinessFailure = async (): Promise<string | null> => {
      const probes: readonly [string, string][] = [
        ["Vite", "http://127.0.0.1:5173/"],
        ["API", "http://127.0.0.1:5080/api/v1/auth/csrf"],
        ["AnalysisWorker", "http://127.0.0.1:5092/health/live"]
      ];
      for (const [service, url] of probes) {
        try {
          const response = await page.request.get(url, { timeout: 3_000 });
          if (!response.ok()) return `${service} readiness returned HTTP ${response.status()} at ${url}.`;
        } catch (error) {
          return `${service} readiness failed at ${url}: ${safeErrorText(error)}`;
        }
      }
      return null;
    };
    const blockAfterStackLoss = (scenario: string, size: number, reason: string): void => {
      results.push({ scenario, requestedLines: size, actualLines: null, status: "BLOCKED_STACK_UNAVAILABLE", userInteractions: 0, repeatedSharedDocumentFields: null, businessConfirmations: 0, intermediateSaves: 0, browserElapsedMs: 0, apiSubmissionDurationMs: null, persistedOperationResult: null, limitation: reason });
    };
    const outputDirectory = path.resolve(process.env["INVENTORY_ACCEPTANCE_SCREENSHOTS"] ?? path.resolve(process.cwd(), "../artifacts/inventory-implementation-20261208/screenshots"));
    fs.mkdirSync(outputDirectory, { recursive: true });
    const safeErrorText = (error: unknown): string => {
      const message = error instanceof Error ? `${error.name}: ${error.message}` : String(error);
      return message
        .replace(/(cookie|x-csrf-token|authorization):[^\r\n]*/gi, "$1: [REDACTED]")
        .replace(/todir_session=[^;\s]+/gi, "todir_session=[REDACTED]")
        .slice(0, 2_000);
    };
    const recordFailure = (scenario: string, requestedLines: number, startedAt: number, error: unknown): void => {
      results.push({ scenario, requestedLines, actualLines: null, status: "FAILED", userInteractions: null, repeatedSharedDocumentFields: null, physicalConfirmations: null, browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs: null, persistedOperationResult: null, limitation: safeErrorText(error) });
    };

    const prepareCountFixture = async (size: number): Promise<{ warehouseId: string; warehouseLabel: string }> => {
        const suffix = crypto.randomUUID().replaceAll("-", "").slice(0, 10).toUpperCase();
        const warehouse = await postInventory<{ id: string; code: string; name: string; defaultLocationId: string }>(page, entityId, "warehouses", {
          code: `EFF-${suffix}`,
          name: `Effort measurement ${size} ${suffix}`,
          locationMode: "Locations",
          pickingEnabled: false,
          putawayEnabled: false
        });
        const locations: Array<{ id: string }> = [];
        for (let index = 1; index <= size; index++) {
          const location = await postInventory<{ id: string }>(page, entityId, "locations", {
            warehouseId: warehouse.id,
            parentLocationId: warehouse.defaultLocationId,
            code: `E${String(index).padStart(3, "0")}`,
            name: `Count position ${index}`,
            locationType: "Bin",
            canHoldStock: true,
            canReceiveInto: true,
            canPickFrom: true
          });
          locations.push(location);
        }
        const documentId = crypto.randomUUID();
        await postInventory(page, entityId, "receipts/batch", {
          documentId,
          lines: locations.map((location, index) => ({
            lineId: crypto.randomUUID(),
            movement: {
              productVariantId: variant.variantId,
              warehouseId: warehouse.id,
              locationId: location.id,
              enteredUomId: baseUom!.uomId,
              enteredQuantity: 1,
              expectedConversionFactorSnapshot: 1,
              operationalDate: today,
              postingDate: today,
              idempotencyKey: `count-effort-fixture:${documentId}:${index + 1}`,
              sourceModule: "inventory",
              status: "Available",
              unitCost: null,
              currencyCode: null
            }
          }))
        });
        return { warehouseId: warehouse.id, warehouseLabel: `${warehouse.code} - ${warehouse.name}` };
    };

    const prepareStockFixture = async (size: number, scenario: string): Promise<void> => {
      const documentId = crypto.randomUUID();
      const quantity = size;
      await postInventory(page, entityId, "receipts/batch", {
        documentId,
        lines: [{
          lineId: crypto.randomUUID(),
          movement: {
            productVariantId: variant.variantId,
            warehouseId: main!.id,
            enteredUomId: baseUom!.uomId,
            enteredQuantity: quantity,
            expectedConversionFactorSnapshot: 1,
            operationalDate: today,
            postingDate: today,
            idempotencyKey: `${scenario}:${documentId}`,
            sourceModule: "inventory",
            status: "Available",
            unitCost: null,
            currencyCode: null
          }
        }]
      });
    };

    for (const size of [1, 20, 100]) {
      if (!shouldMeasure("receipt", size)) continue;
      let startedAt = Date.now();
      let interactions = 0;
      let apiSubmissionDurationMs: number | null = null;
      const readinessFailure: string | null = stackUnavailable ?? await stackReadinessFailure();
      if (readinessFailure) { stackUnavailable = readinessFailure; blockAfterStackLoss(`receipt-${size}`, size, readinessFailure); continue; }
      try {
        await page.goto("/inventory");
        const openButton = page.getByRole("button", { name: /إذن استلام بضاعة/ }).first();
        await openButton.click(); interactions++;
        const dialog = page.getByRole("dialog");
        await dialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption(main!.id); interactions++;
        const firstLine = dialog.getByRole("region", { name: "السطر 1", exact: true });
        for (let index = 1; index <= size; index++) {
          if (index > 1) {
            await dialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click(); interactions++;
            await expect(dialog.getByRole("region", { name: `السطر ${index}`, exact: true })).toBeVisible();
          }
          const line = index === 1 ? firstLine : dialog.getByRole("region", { name: `السطر ${index}`, exact: true });
          await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-2-0001"); interactions++;
          await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click(); interactions++;
          await expect(line.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(baseUom!.uomId);
          await line.getByRole("spinbutton", { name: /الكمية/ }).fill("1"); interactions++;
        }
        const responsePromise = page.waitForResponse(response => response.url().endsWith("/receipts/batch") && response.request().method() === "POST", { timeout: 60_000 });
        const submitAt = Date.now();
        await dialog.getByRole("button", { name: "تأكيد الاستلام", exact: true }).click(); interactions++;
        const response = await responsePromise;
        apiSubmissionDurationMs = Date.now() - submitAt;
        const bodyText = await response.text();
        expect(response.status(), bodyText).toBe(201);
        const body = JSON.parse(bodyText) as { documentId: string; operations: readonly unknown[] };
        expect(body.operations).toHaveLength(size);
        const persisted = readInventoryFinancialEffects(body.documentId).split("|");
        expect(Number(persisted[0])).toBe(size);
        const movementSummary = readInventoryMovementSummary(body.documentId);
        expect(movementSummary.movementCount).toBe(size);
        expect(movementSummary.signedBaseQuantity).toBeCloseTo(size, 6);
        results.push({ scenario: `receipt-${size}`, requestedLines: size, actualLines: body.operations.length, status: "PASS", userInteractions: interactions, repeatedSharedDocumentFields: 0, physicalConfirmations: 1, browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs, persistedOperationResult: { documentId: body.documentId, stockMovements: Number(persisted[0]), valuationEntries: Number(persisted[1]), signedBaseQuantity: movementSummary.signedBaseQuantity }, limitation: null });
      } catch (error) {
        recordFailure(`receipt-${size}`, size, startedAt, error);
        stackUnavailable = await stackReadinessFailure();
      }
    }

    for (const size of [1, 20, 100]) {
      if (!shouldMeasure("issue", size)) continue;
      let startedAt = Date.now();
      let interactions = 0;
      let apiSubmissionDurationMs: number | null = null;
      const readinessFailure = stackUnavailable ?? await stackReadinessFailure();
      if (readinessFailure) { stackUnavailable = readinessFailure; blockAfterStackLoss(`issue-${size}`, size, readinessFailure); continue; }
      try {
        await prepareStockFixture(size, `ui-effort-issue-fixture-${size}`);
        startedAt = Date.now();
        await page.goto("/inventory");
        await page.getByRole("button", { name: "صرف مخزني", exact: true }).first().click(); interactions++;
        const dialog = page.getByRole("dialog");
        await dialog.getByRole("combobox", { name: "المستودع", exact: true }).selectOption(main!.id); interactions++;
        for (let index = 1; index <= size; index++) {
          if (index > 1) {
            await dialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click(); interactions++;
            await expect(dialog.getByRole("region", { name: `السطر ${index}`, exact: true })).toBeVisible();
          }
          const line = dialog.getByRole("region", { name: `السطر ${index}`, exact: true });
          await line.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-2-0001"); interactions++;
          await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click(); interactions++;
          await expect(line.getByRole("combobox", { name: "وحدة القياس", exact: true })).toHaveValue(baseUom!.uomId);
          await line.getByRole("textbox", { name: /الكمية/ }).fill("1"); interactions++;
        }
        const responsePromise = page.waitForResponse(response => response.url().endsWith("/issues/batch") && response.request().method() === "POST", { timeout: 60_000 });
        const submitAt = Date.now();
        await dialog.getByRole("button", { name: "تأكيد الصرف", exact: true }).click(); interactions++;
        const response = await responsePromise;
        apiSubmissionDurationMs = Date.now() - submitAt;
        const bodyText = await response.text();
        expect(response.status(), bodyText).toBe(201);
        const body = JSON.parse(bodyText) as { documentId: string; operations: readonly unknown[] };
        expect(body.operations).toHaveLength(size);
        const persisted = readInventoryFinancialEffects(body.documentId).split("|");
        expect(Number(persisted[0])).toBe(size);
        const movementSummary = readInventoryMovementSummary(body.documentId);
        expect(movementSummary.movementCount).toBe(size);
        expect(movementSummary.signedBaseQuantity).toBeCloseTo(-size, 6);
        results.push({ scenario: `issue-${size}`, requestedLines: size, actualLines: body.operations.length, status: "PASS", userInteractions: interactions, repeatedSharedDocumentFields: 0, physicalConfirmations: 1, browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs, persistedOperationResult: { documentId: body.documentId, stockMovements: Number(persisted[0]), valuationEntries: Number(persisted[1]), signedBaseQuantity: movementSummary.signedBaseQuantity }, limitation: null });
      } catch (error) {
        recordFailure(`issue-${size}`, size, startedAt, error);
        stackUnavailable = await stackReadinessFailure();
      }
    }

    for (const size of [1, 20, 100]) {
      if (!shouldMeasure("transfer", size)) continue;
      let startedAt = Date.now();
      let interactions = 0;
      const readinessFailure = stackUnavailable ?? await stackReadinessFailure();
      if (readinessFailure) { stackUnavailable = readinessFailure; blockAfterStackLoss(`transfer-${size}`, size, readinessFailure); continue; }
      try {
        await prepareStockFixture(size, `ui-effort-transfer-fixture-${size}`);
        startedAt = Date.now();
        if (size === 1) {
        const transferStep = async <T,>(name: string, action: () => Promise<T>): Promise<T> => {
          const stepStartedAt = Date.now();
          console.info(`[Transfer-1] ${new Date().toISOString()} START ${name}`);
          try {
            const result = await action();
            console.info(`[Transfer-1] ${new Date().toISOString()} PASS ${name} elapsedMs=${Date.now() - stepStartedAt}`);
            return result;
          } catch (error) {
            console.error(`[Transfer-1] ${new Date().toISOString()} FAIL ${name} elapsedMs=${Date.now() - stepStartedAt} error=${safeErrorText(error)}`);
            throw error;
          }
        };
        const sourceBefore = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, main!.id);
        const destinationBefore = await getWarehouseOnHandByStatus(page, entityId, variant.variantId, destination!.id);
        const sumOnHand = (balances: Record<string, number>): number => Object.values(balances).reduce((sum, quantity) => sum + quantity, 0);
        const sourceBeforeQuantity = sumOnHand(sourceBefore);
        const destinationBeforeQuantity = sumOnHand(destinationBefore);
        await transferStep("open transfer list", () => page.goto("/inventory/transfers", { waitUntil: "domcontentloaded", timeout: 15_000 }));
        await transferStep("open new transfer dialog", () => page.getByRole("button", { name: /إنشاء تحويل جديد/ }).first().click({ timeout: 8_000 })); interactions++;
        const dialog = page.getByRole("dialog");
        await transferStep("search for source product", () => dialog.getByRole("combobox", { name: "الصنف*", exact: true }).fill("EG-2-0001")); interactions++;
        await transferStep("select source product", () => page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click({ timeout: 8_000 })); interactions++;
        await transferStep("select source warehouse by accessible name", () => dialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption(main!.id)); interactions++;
        await transferStep("select destination warehouse by accessible name", () => dialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption(destination!.id)); interactions++;
        await transferStep("select base unit", () => dialog.getByRole("combobox", { name: "وحدة القياس", exact: true }).selectOption(baseUom!.uomId)); interactions++;
        await transferStep("enter quantity", () => dialog.getByLabel("الكمية", { exact: true }).fill("1")); interactions++;
        const responseTiming: number[] = [];
        const createPromise = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfers$/.test(response.url()) && response.request().method() === "POST", { timeout: 20_000 });
        const shipPromise = page.waitForResponse(response => /\/transfers\/[^/]+\/ship$/.test(response.url()) && response.request().method() === "POST", { timeout: 20_000 });
        const submitAt = Date.now();
        await transferStep("submit and confirm instant transfer", () => dialog.getByRole("button", { name: "إنشاء تحويل جديد", exact: true }).click({ timeout: 8_000 })); interactions++;
        const createdResponse = await transferStep("receive transfer creation response", () => createPromise);
        const createAt = Date.now();
        const createBody = await createdResponse.text();
        expect(createdResponse.status(), createBody).toBe(201);
        const created = JSON.parse(createBody) as { transferId: string };
        const shippedResponse = await transferStep("receive shipment response", () => shipPromise);
        const shipmentBody = await shippedResponse.text();
        expect(shippedResponse.status(), shipmentBody).toBe(200);
        responseTiming.push(createAt - submitAt, Date.now() - createAt);
        const persistedTransfers = await transferStep("read persisted transfer", () => getInventory<readonly { id: string; status: string; requestedQuantity: number; shippedQuantity: number; receivedQuantity: number }[]>(page, entityId, "transfers?limit=200"));
        const persisted = persistedTransfers.find(item => item.id === created.transferId);
        expect(persisted).toBeDefined();
        expect(persisted!.status).toBe("Received");
        const sourceAfter = await transferStep("verify source warehouse stock", () => getWarehouseOnHandByStatus(page, entityId, variant.variantId, main!.id));
        const destinationAfter = await transferStep("verify destination warehouse stock", () => getWarehouseOnHandByStatus(page, entityId, variant.variantId, destination!.id));
        const sourceAfterQuantity = sumOnHand(sourceAfter);
        const destinationAfterQuantity = sumOnHand(destinationAfter);
        expect(sourceAfterQuantity).toBe(sourceBeforeQuantity - 1);
        expect(destinationAfterQuantity).toBe(destinationBeforeQuantity + 1);
        expect(persisted!.requestedQuantity).toBe(1);
        expect(persisted!.shippedQuantity).toBe(1);
        expect(persisted!.receivedQuantity).toBe(1);
        results.push({ scenario: "transfer-1", requestedLines: 1, actualLines: 1, status: "PASS", userInteractions: interactions, repeatedSharedDocumentFields: 0, physicalConfirmations: 1, browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs: { createResponse: responseTiming[0], shipmentResponse: responseTiming[1] }, persistedOperationResult: { transferId: persisted!.id, status: persisted!.status, requestedQuantity: persisted!.requestedQuantity, shippedQuantity: persisted!.shippedQuantity, receivedQuantity: persisted!.receivedQuantity, sourceOnHandBefore: sourceBeforeQuantity, sourceOnHandAfter: sourceAfterQuantity, destinationOnHandBefore: destinationBeforeQuantity, destinationOnHandAfter: destinationAfterQuantity }, limitation: "Instant mode records the transfer as received through one confirmation. This measurement verifies persisted custody and stock deltas; it does not assess separate physical handling time." });
        } else {
        await page.goto("/inventory/transfers");
        await page.getByRole("button", { name: /إنشاء تحويل متعدد الأصناف/ }).click(); interactions++;
        const dialog = page.getByRole("dialog");
        await dialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption(main!.id); interactions++;
        await dialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption(destination!.id); interactions++;
        for (let index = 1; index <= size; index++) {
          if (index > 2) {
            await dialog.getByRole("button", { name: "إضافة صنف آخر", exact: true }).click(); interactions++;
          }
          const product = dialog.getByRole("combobox", { name: new RegExp(`السطر ${index}`) });
          await product.fill("EG-2-0001"); interactions++;
          await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click(); interactions++;
          await dialog.getByRole("combobox", { name: `وحدة القياس ${index}`, exact: true }).selectOption(baseUom!.uomId); interactions++;
          await dialog.getByRole("spinbutton", { name: `الكمية ${index}`, exact: true }).fill("1"); interactions++;
        }
        const createPromise = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/transfer-documents$/.test(response.url()) && response.request().method() === "POST", { timeout: 60_000 });
        const shipPromise = page.waitForResponse(response => /\/transfer-documents\/[^/]+\/ship$/.test(response.url()) && response.request().method() === "POST", { timeout: 60_000 });
        const submitAt = Date.now();
        await dialog.getByRole("button", { name: "إنشاء وشحن التحويل", exact: true }).click(); interactions++;
        const createResponse = await createPromise;
        const createDuration = Date.now() - submitAt;
        const createBodyText = await createResponse.text();
        expect(createResponse.status(), createBodyText).toBe(201);
        const created = JSON.parse(createBodyText) as { id: string; lines: readonly unknown[] };
        expect(created.lines).toHaveLength(size);
        const shipResponse = await shipPromise;
        const shipDuration = Date.now() - submitAt - createDuration;
        expect(shipResponse.status()).toBe(200);
        const persisted = await getInventory<{ status: string; lines: readonly { requestedQuantity: number; shippedQuantity: number; receivedQuantity: number }[] }>(page, entityId, `transfer-documents/${created.id}`);
        expect(persisted.status).toBe("Shipped");
        expect(persisted.lines).toHaveLength(size);
        expect(persisted.lines.reduce((sum, line) => sum + line.shippedQuantity, 0)).toBe(size);
        results.push({ scenario: `transfer-${size}`, requestedLines: size, actualLines: persisted.lines.length, status: "PASS", userInteractions: interactions, repeatedSharedDocumentFields: 0, physicalConfirmations: 1, intermediateSaves: 0, finalPosted: false, browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs: { createResponse: createDuration, shipmentResponse: shipDuration }, persistedOperationResult: { transferDocumentId: created.id, status: persisted.status, shippedLines: persisted.lines.length, shippedQuantity: persisted.lines.reduce((sum, line) => sum + line.shippedQuantity, 0), receivedQuantity: persisted.lines.reduce((sum, line) => sum + line.receivedQuantity, 0) }, limitation: "Shipment was committed and remains in transit. Physical destination receipt is a separate later custody transition and is excluded from this dispatch measurement." });
        }
      } catch (error) {
        recordFailure(`transfer-${size}`, size, startedAt, error);
        stackUnavailable = await stackReadinessFailure();
      }
    }

    for (const size of [1, 20, 100]) {
      if (!shouldMeasure("count", size)) continue;
      let startedAt = Date.now();
      let interactions = 0;
      const readinessFailure = stackUnavailable ?? await stackReadinessFailure();
      if (readinessFailure) { stackUnavailable = readinessFailure; blockAfterStackLoss(`count-${size}`, size, readinessFailure); continue; }
      try {
        const fixtures = await prepareCountFixture(size);
        startedAt = Date.now();
        await page.goto("/inventory/counts");
        await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).first().click(); interactions++;
        const createDialog = page.getByRole("dialog");
        await createDialog.getByRole("combobox").first().selectOption(fixtures.warehouseId); interactions++;
        const countResponsePromise = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST", { timeout: 60_000 });
        await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click(); interactions++;
        const countResponse = await countResponsePromise;
        const countBodyText = await countResponse.text();
        expect(countResponse.status(), countBodyText).toBe(201);
        const created = JSON.parse(countBodyText) as { id: string; number: string; lines: number };
        expect(created.lines).toBe(size);
        const countRow = page.getByRole("row").filter({ hasText: created.number });
        await expect(countRow).toBeVisible();
        await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click(); interactions++;
        const detail = page.getByRole("dialog");
        const linePages = Math.ceil(size / 50);
        const entrySubmissionMs: number[] = [];
        for (let pageNumber = 1; pageNumber <= linePages; pageNumber++) {
          const inputs = detail.locator('input[type="number"]');
          await expect(inputs).toHaveCount(Math.min(50, size - ((pageNumber - 1) * 50)));
          const inputCount = await inputs.count();
          for (let index = 0; index < inputCount; index++) {
            await inputs.nth(index).fill("1"); interactions++;
          }
          const entryResponsePromise = page.waitForResponse(response => response.url().includes(`/counts/${created.id}/entries`) && response.request().method() === "POST", { timeout: 60_000 });
          const submitAt = Date.now();
          await detail.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true }).click(); interactions++;
          const entryResponse = await entryResponsePromise;
          entrySubmissionMs.push(Date.now() - submitAt);
          expect(entryResponse.status()).toBe(200);
          if (pageNumber < linePages) {
            await detail.getByRole("navigation", { name: "التنقل بين الصفحات", exact: true }).getByRole("button", { name: "الصفحة 2", exact: true }).click(); interactions++;
          }
        }
        const persistedPage = await getInventory<{ items: readonly { id: string; counted: number | null }[]; totalCount: number }>(page, entityId, `counts/${created.id}/lines?page=1&pageSize=1000`);
        expect(persistedPage.items).toHaveLength(size);
        expect(persistedPage.totalCount).toBe(size);
        expect(persistedPage.items.filter(line => line.counted !== null)).toHaveLength(size);
        expect(persistedPage.items.reduce((sum, line) => sum + (line.counted ?? 0), 0)).toBe(size);
        results.push({ scenario: `count-${size}`, requestedLines: size, actualLines: persistedPage.items.length, status: "PASS", userInteractions: interactions, repeatedSharedDocumentFields: 0, sessionCreationActions: 1, physicalConfirmations: 0, intermediateSaves: linePages, finalPosting: "NOT_PERFORMED; count entries are durably saved but the count remains unposted", browserElapsedMs: Date.now() - startedAt, apiSubmissionDurationMs: entrySubmissionMs, persistedOperationResult: { countId: created.id, totalPositions: persistedPage.items.length, durablyCountedPositions: persistedPage.items.filter(line => line.counted !== null).length, countedQuantityTotal: persistedPage.items.reduce((sum, line) => sum + (line.counted ?? 0), 0) }, limitation: "This measures count creation and durable entry saves. It does not claim final count approval or posting." });
      } catch (error) {
        recordFailure(`count-${size}`, size, startedAt, error);
        stackUnavailable = await stackReadinessFailure();
      }
    }

    fs.writeFileSync(path.join(outputDirectory, "inventory-ui-interaction-matrix.json"), JSON.stringify({ baseline: process.env["INVENTORY_MEASUREMENT_BASELINE"] ?? "a1b3be6926e369b0b6ff24d3fbe11f6272616705", measuredAt: new Date().toISOString(), stack: "one disposable PostgreSQL runtime, one canonical migration/seed initialization, one API/Vite stack, one Chromium worker", results }, null, 2), "utf8");
    console.info(`[Inventory UI interaction matrix] ${JSON.stringify(results)}`);
    expect(results, "each invocation executes only its independent selected case, or the full 12-case matrix").toHaveLength(selectedMeasurementCase ? 1 : 12);
    expect(results.filter(item => item.status !== "PASS"), "every measurement case must pass to establish the complete matrix").toEqual([]);
  });
});
