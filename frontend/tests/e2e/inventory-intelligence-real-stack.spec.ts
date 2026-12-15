import { expect, test, type APIResponse, type Page, type Response } from "@playwright/test";
import { execFileSync } from "node:child_process";
import { copyFileSync, mkdirSync } from "node:fs";
import { dirname, join } from "node:path";

const entityId = process.env["INVENTORY_INTELLIGENCE_ACCEPTANCE_ENTITY_ID"];
const password = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? "TodirDev2026!";
const seededEntityId = entityId ?? "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const apiOrigin = process.env["INVENTORY_INTELLIGENCE_API_URL"] ?? "http://127.0.0.1:5080";
const apiUrl = (path: string) => `${apiOrigin}${path}`;

async function captureAcceptanceScreenshot(page: Page, testInfo: { outputPath: (name: string) => string }, name: string, fullPage = false): Promise<void> {
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.waitForTimeout(100);
  const outputPath = testInfo.outputPath(name);
  await page.screenshot({ path: outputPath, fullPage });
  const evidenceDirectory = process.env["INVENTORY_INTELLIGENCE_EVIDENCE_DIR"];
  if (evidenceDirectory) {
    mkdirSync(evidenceDirectory, { recursive: true });
    const destination = join(evidenceDirectory, name);
    mkdirSync(dirname(destination), { recursive: true });
    copyFileSync(outputPath, destination);
  }
}

function executeDisposableAdminSql(sql: string): string {
  const connection = process.env["TODIR_P04_ADMIN_CONNECTION"];
  const container = process.env["TODIR_ACCEPTANCE_TEST_CONTAINER"];
  const database = process.env["TODIR_ACCEPTANCE_DATABASE"];
  const password = connection?.match(/(?:^|;)Password=([^;]*)/i)?.[1];
  if (!connection || !container || !database || !password) throw new Error("Disposable PostgreSQL admin connection is required for permission revocation acceptance.");
  return execFileSync("docker", ["exec", "-e", `PGPASSWORD=${password}`, container, "psql", "-U", "postgres", "-d", database, "-v", "ON_ERROR_STOP=1", "-Atqc", sql], { encoding: "utf8", windowsHide: true });
}

async function loginAs(page: Page, language: "ar" | "en", email = "admin@atlas.com"): Promise<void> {
  await page.context().clearCookies();
  const health = await page.request.get(apiUrl("/health"), { timeout: 5_000 });
  expect(health.status(), `Direct API readiness before login (${email})`).toBe(200);
  const csrf = await page.request.get(apiUrl("/api/v1/auth/csrf"), { timeout: 5_000 });
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(apiUrl("/api/v1/auth/login"), {
    data: { email, password },
    headers: { "X-CSRF-TOKEN": token },
    timeout: 10_000
  });
  expect(login.ok()).toBeTruthy();
  await page.addInitScript(({ selectedEntity, selectedLanguage }) => {
    window.localStorage.setItem("todir_active_legal_entity_id", selectedEntity);
    window.localStorage.setItem("todir.ui.language", selectedLanguage);
  }, { selectedEntity: seededEntityId, selectedLanguage: language });
  const accessResponse = await page.request.get(apiUrl(`/api/v1/authorization/effective-access?legalEntityId=${seededEntityId}`));
  expect(accessResponse.ok()).toBeTruthy();
  const access = await accessResponse.json() as { permissions: readonly string[]; entitledModules: readonly string[]; moduleStatuses: Record<string, string> };
  const inventoryPermission = access.permissions.includes("*") || access.permissions.includes("admin") || access.permissions.some((permission) => permission === "analysis.inventory-intelligence.history.read" || permission === "analysis.inventory-intelligence.run.create");
  expect(inventoryPermission, `Effective access payload: ${JSON.stringify(access)}`).toBe(true);
  expect(access.entitledModules).toContain("analysis");
  expect(access.entitledModules).toContain("inventory");
}

test.describe("Inventory Intelligence saved-result-first real-stack journey", () => {
  test.skip(!entityId, "Set INVENTORY_INTELLIGENCE_ACCEPTANCE_ENTITY_ID for the local seeded real-stack run.");

  test("route visit, filter edits and reload never start a run", async ({ page }) => {
    await loginAs(page, "ar");
    page.on("pageerror", (error) => console.log(`BROWSER_PAGE_ERROR ${error.name}: ${error.message}`));
    page.on("console", (message) => { if (message.type() === "error") console.log(`BROWSER_CONSOLE_ERROR ${message.text()}`); });
    page.on("response", async (response) => {
      if (!response.url().includes("/api/v1/session/context")) return;
      try {
        const session = await response.json() as Record<string, unknown>;
        const context = session["context"] as Record<string, unknown> | undefined;
        console.log(`SESSION_CONTEXT_RESPONSE status=${response.status()} contextKeys=${Object.keys(context ?? {}).join(",")} legalEntities=${Array.isArray(context?.["legalEntities"])} branches=${Array.isArray(context?.["branches"])}`);
      } catch (error) { console.log(`SESSION_CONTEXT_DIAGNOSTIC ${String(error)}`); }
    });
    let runPosts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) runPosts++;
    });

    await page.goto("/inventory/analysis");
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: "تحليل المخزون", exact: true })).toBeVisible();
    expect(runPosts).toBe(0);

    await page.getByText("نطاق التحليل", { exact: true }).click();
    await page.getByLabel("الحركة من تاريخ").fill("2026-11-01");
    await expect(page).toHaveURL(/from=2026-11-01/);
    await page.reload();
    await expect(page.getByLabel("الحركة من تاريخ")).toHaveValue("2026-11-01");
    expect(runPosts).toBe(0);
  });

  test("explicit refresh publishes persisted owner-sourced results and evidence-backed recommendations", async ({ page, browser }, testInfo) => {
    test.setTimeout(240_000);
    page.setDefaultTimeout(12_000);
    await loginAs(page, "ar");
    await page.goto("/inventory/analysis");
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    const csrf = await page.request.get(apiUrl("/api/v1/auth/csrf"));
    const csrfToken = ((await csrf.json()) as { token: string }).token;
    const effectiveAccess = await page.request.get(apiUrl(`/api/v1/authorization/effective-access?legalEntityId=${seededEntityId}`));
    const access = await effectiveAccess.json() as { permissions: readonly string[] };
    const activeBranchId = executeDisposableAdminSql(`
      select m.default_branch_id::text from platform.membership m
      join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id
      where lower(i.email)='admin@atlas.com' and m.default_legal_entity_id='${seededEntityId}' and m.status='Active'
      order by m.created_at limit 1;
    `).trim();
    expect(activeBranchId).not.toBe("");
    const entityTimeZone = executeDisposableAdminSql(`select timezone from platform.legal_entity where id='${seededEntityId}'`).trim();
    const asOfDate = new Intl.DateTimeFormat("en-CA", { timeZone: entityTimeZone }).format(new Date());
    const toDate = new Date(`${asOfDate}T00:00:00.000Z`);
    toDate.setUTCDate(toDate.getUTCDate() - 30);
    const fromDate = new Date(toDate);
    fromDate.setUTCDate(fromDate.getUTCDate() - 29);
    const requestBody = {
      legalEntityId: seededEntityId,
      branchId: activeBranchId,
      partyIds: null,
      asOfDate,
      dueBefore: null,
      pageSize: 100,
      code: "inventory-intelligence",
      fromDate: fromDate.toISOString().slice(0, 10),
      toDate: toDate.toISOString().slice(0, 10),
      dateBasis: "DocumentDate",
      warehouseId: null,
      expiryHorizonDays: 30,
      includeFinancialValues: access.permissions.includes("*") || access.permissions.includes("admin") || access.permissions.includes("analysis.inventory-intelligence.value.read")
    };
    expect(requestBody.includeFinancialValues).toBe(true);
    const secondWarehouseResponse = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/warehouses`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { code: `INTEL-${crypto.randomUUID().slice(0, 8)}`, name: "Intelligence comparison warehouse", locationMode: "WarehouseOnly", branchId: activeBranchId },
      timeout: 10_000
    });
    expect(secondWarehouseResponse.status(), await secondWarehouseResponse.text()).toBe(201);
    const secondWarehouse = await secondWarehouseResponse.json() as { id: string; defaultLocationId: string };

    const valueFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || w.id::text || '|' || w.default_location_id::text || '|' || p.display_name || '|' || w.branch_id::text || '|' || u.code
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
        join business_inventory.warehouse w on w.legal_entity_id='${seededEntityId}' and w.status='Active' and w.branch_id is not null and w.default_location_id is not null
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and w.branch_id='${activeBranchId}' and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
       order by v.id limit 1;
    `).trim().split("|");
    expect(valueFixture.length).toBe(7);
    const [valueProductId, valueUomId, valueWarehouseId, valueLocationId, valueProductName, valueBranchId, valueUomCode] = valueFixture as [string, string, string, string, string, string, string];
    const profile = await page.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${valueProductId}`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: valueProductId, state: "StockTracked", tracking: "Quantity", valuation: "Perpetual",
        costing: "MovingAverage", negativeStock: "Disallow", defaultWarehouseId: valueWarehouseId, reservationMode: "Advisory" }
    });
    expect(profile.status()).toBe(200);
    const receiptDocumentId = crypto.randomUUID();
    const valueReceipt = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: valueProductId, warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: valueUomId, enteredQuantity: 1, operationalDate: asOfDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-value-receipt-${receiptDocumentId}`, sourceModule: "inventory",
        sourceDocumentId: receiptDocumentId, status: "Available", unitCost: 20, currencyCode: "EGP" }
    });
    expect(valueReceipt.status()).toBe(201);
    const demandFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || u.code || '|' || p.display_name
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
         and v.id<>'${valueProductId}'
       order by v.id limit 1;
    `).trim().split("|");
    expect(demandFixture.length).toBe(4);
    const [demandProductId, demandUomId, demandUomCode, demandProductName] = demandFixture as [string, string, string, string];
    const demandProfile = await page.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${demandProductId}`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: demandProductId, state: "StockTracked", tracking: "Quantity", valuation: "Perpetual",
        costing: "MovingAverage", negativeStock: "Disallow", defaultWarehouseId: valueWarehouseId, reservationMode: "Advisory" }
    });
    expect(demandProfile.status(), await demandProfile.text()).toBe(200);
    const demandOrderResponse = await page.request.post(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { legalEntityId: seededEntityId, branchId: valueBranchId, partyId: (executeDisposableAdminSql(`select id::text from foundation_directory.party where tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}') order by id limit 1`).trim()),
        currencyCode: "EGP", orderDate: asOfDate, warehouseId: null,
        lines: [{ productVariantId: demandProductId, unitOfMeasureId: demandUomId, description: "Confirmed shortage evidence",
          quantity: 5, unitPrice: 1, discountAmount: 0, uomCode: demandUomCode }] }, timeout: 10_000
    });
    expect(demandOrderResponse.status(), await demandOrderResponse.text()).toBe(201);
    const demandOrderId = await demandOrderResponse.json() as string;
    const demandOrderView = await page.request.get(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders/${demandOrderId}`), {
      headers: { "X-Legal-Entity-Id": seededEntityId }, timeout: 10_000
    });
    expect(demandOrderView.ok()).toBeTruthy();
    const demandOrder = await demandOrderView.json() as { version: number; number: string };
    expect(demandOrder.number).toBeTruthy();
    const confirmedDemand = await page.request.post(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders/${demandOrderId}/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { version: demandOrder.version, idempotencyKey: `inventory-intelligence-shortage-${crypto.randomUUID()}` }, timeout: 10_000
    });
    expect(confirmedDemand.status()).toBe(200);
    const expiryFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || p.display_name
        from foundation_catalog.product_variant v
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=v.tenant_id and visibility.template_id=v.product_template_id
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
         and v.id not in ('${valueProductId}','${demandProductId}')
       order by v.id limit 1;
    `).trim().split("|");
    expect(expiryFixture.length).toBe(3);
    const [expiryProductId, expiryUomId, expiryProductName] = expiryFixture as [string, string, string];
    const expiryProfile = await page.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${expiryProductId}`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: expiryProductId, state: "StockTracked", tracking: "Lot", valuation: "NonValuated",
        costing: null, negativeStock: "Disallow", defaultWarehouseId: valueWarehouseId, reservationMode: "Advisory" }
    });
    expect(expiryProfile.status(), await expiryProfile.text()).toBe(200);
    const expiredOn = new Date(`${asOfDate}T00:00:00.000Z`);
    expiredOn.setUTCDate(expiredOn.getUTCDate() - 1);
    const receiptOperationalDate = new Date(expiredOn);
    receiptOperationalDate.setUTCDate(receiptOperationalDate.getUTCDate() - 1);
    const manufacturedOn = new Date(expiredOn);
    manufacturedOn.setUTCDate(manufacturedOn.getUTCDate() - 90);
    const expiryLotNumber = `ANALYSIS-EXP-${crypto.randomUUID()}`;
    const expiryLot = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/lots`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: expiryProductId, lotNumber: expiryLotNumber,
        manufacturedOn: manufacturedOn.toISOString().slice(0, 10), expiresOn: expiredOn.toISOString().slice(0, 10), supplierReference: "inventory-intelligence-expiry-fixture" }
    });
    expect(expiryLot.status(), await expiryLot.text()).toBe(201);
    const expiryLotId = (await expiryLot.json() as { id: string }).id;
    const expiryReceipt = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: expiryProductId, warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: expiryUomId, enteredQuantity: 4, operationalDate: receiptOperationalDate.toISOString().slice(0, 10), postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-expiry-${crypto.randomUUID()}`, sourceModule: "inventory",
        sourceDocumentId: crypto.randomUUID(), status: "Available", lotId: expiryLotId }
    });
    expect(expiryReceipt.status(), await expiryReceipt.text()).toBe(201);

    const additionalFixtures = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || u.code || '|' || p.display_name
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
         and v.id not in ('${valueProductId}','${demandProductId}','${expiryProductId}')
       order by v.id limit 4;
    `).trim().split(/\r?\n/).map((line) => line.split("|"));
    expect(additionalFixtures).toHaveLength(4);
    const [secondaryValue, activeMovement, nonmovingProduct, nearExpiryProduct] = additionalFixtures as [string, string, string, string][][];
    const localizedNamesResponse = await page.request.post(apiUrl("/api/v1/catalog/resolve/batch"), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { values: [valueProductId, demandProductId, expiryProductId, nearExpiryProduct[0]] },
      timeout: 10_000
    });
    expect(localizedNamesResponse.ok(), await localizedNamesResponse.text()).toBeTruthy();
    const localizedNames = await localizedNamesResponse.json() as readonly { variantId: string; nameAr?: string | null; nameEn?: string | null; displayName: string }[];
    const localizedName = (variantId: string, language: "ar" | "en", fallback: string) => {
      const item = localizedNames.find((candidate) => candidate.variantId === variantId);
      return (language === "ar" ? item?.nameAr : item?.nameEn)?.trim() || item?.displayName?.trim() || fallback;
    };
    const demandProductNameAr = localizedName(demandProductId, "ar", demandProductName);
    const demandProductNameEn = localizedName(demandProductId, "en", demandProductName);
    const expiryProductNameAr = localizedName(expiryProductId, "ar", expiryProductName);
    const valueProductNameAr = localizedName(valueProductId, "ar", valueProductName);
    const valueProductNameEn = localizedName(valueProductId, "en", valueProductName);
    const configureProduct = async (fixture: readonly string[], valuation: "Perpetual" | "NonValuated", tracking: "Quantity" | "Lot", defaultWarehouseId: string) => {
      const [productId, , , productName] = fixture;
      const response = await page.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${productId}`), {
        headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
        data: { productVariantId: productId, state: "StockTracked", tracking, valuation,
          costing: valuation === "Perpetual" ? "MovingAverage" : null, negativeStock: "Disallow", defaultWarehouseId, reservationMode: "Advisory" }
      });
      expect(response.status(), `${productName}: ${await response.text()}`).toBe(200);
    };
    const receiveFixture = async (fixture: readonly string[], warehouseId: string, locationId: string, quantity: number,
      status = "Available", unitCost?: number) => {
      const [productId, uomId] = fixture;
      const effectiveDate = unitCost === undefined ? requestBody.toDate : asOfDate;
      const response = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
        headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
        data: { productVariantId: productId, warehouseId, locationId, enteredUomId: uomId, enteredQuantity: quantity,
          operationalDate: effectiveDate, postingDate: effectiveDate, idempotencyKey: `inventory-intelligence-fixture-${crypto.randomUUID()}`,
          sourceModule: "inventory", sourceDocumentId: crypto.randomUUID(), status, unitCost,
          currencyCode: unitCost === undefined ? undefined : "EGP" }, timeout: 10_000
      });
      expect(response.status(), `${productId}: ${await response.text()}`).toBe(201);
    };
    await configureProduct(secondaryValue, "Perpetual", "Quantity", secondWarehouse.id);
    await receiveFixture(secondaryValue, secondWarehouse.id, secondWarehouse.defaultLocationId, 2, "Available", 5);
    await configureProduct(activeMovement, "NonValuated", "Quantity", valueWarehouseId);
    await receiveFixture(activeMovement, valueWarehouseId, valueLocationId, 5);
    const movementIssue = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/issues/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: activeMovement[0], warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: activeMovement[1], enteredQuantity: 2, operationalDate: requestBody.toDate, postingDate: requestBody.toDate,
        idempotencyKey: `inventory-intelligence-active-issue-${crypto.randomUUID()}`, sourceModule: "inventory",
        sourceDocumentId: crypto.randomUUID(), status: "Available" }, timeout: 10_000
    });
    expect(movementIssue.status(), await movementIssue.text()).toBe(201);
    await configureProduct(nonmovingProduct, "Perpetual", "Quantity", secondWarehouse.id);
    await receiveFixture(nonmovingProduct, secondWarehouse.id, secondWarehouse.defaultLocationId, 3, "Available", 2);
    await configureProduct(nearExpiryProduct, "NonValuated", "Lot", secondWarehouse.id);
    const nearExpiryDate = new Date(`${asOfDate}T00:00:00.000Z`);
    nearExpiryDate.setUTCDate(nearExpiryDate.getUTCDate() + 5);
    const nearManufacturedDate = new Date(nearExpiryDate);
    nearManufacturedDate.setUTCDate(nearManufacturedDate.getUTCDate() - 90);
    const nearLotNumber = `ANALYSIS-NEAR-${crypto.randomUUID()}`;
    const nearLotResponse = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/lots`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: nearExpiryProduct[0], lotNumber: nearLotNumber,
        manufacturedOn: nearManufacturedDate.toISOString().slice(0, 10), expiresOn: nearExpiryDate.toISOString().slice(0, 10), supplierReference: "inventory-intelligence-near-expiry-fixture" }
    });
    expect(nearLotResponse.status(), await nearLotResponse.text()).toBe(201);
    const nearLotId = (await nearLotResponse.json() as { id: string }).id;
    const nearReceipt = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: nearExpiryProduct[0], warehouseId: secondWarehouse.id, locationId: secondWarehouse.defaultLocationId,
        enteredUomId: nearExpiryProduct[1], enteredQuantity: 2, operationalDate: requestBody.toDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-near-receipt-${crypto.randomUUID()}`, sourceModule: "inventory",
        sourceDocumentId: crypto.randomUUID(), status: "Available", lotId: nearLotId }, timeout: 10_000
    });
    expect(nearReceipt.status(), await nearReceipt.text()).toBe(201);
    const restrictedProduct = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || u.code
        from foundation_catalog.product_variant v join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
         and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and v.id not in ('${valueProductId}','${demandProductId}','${expiryProductId}','${secondaryValue[0]}','${activeMovement[0]}','${nonmovingProduct[0]}','${nearExpiryProduct[0]}')
       order by v.id limit 1;
    `).trim().split("|");
    expect(restrictedProduct).toHaveLength(3);
    await configureProduct(restrictedProduct, "NonValuated", "Quantity", secondWarehouse.id);
    await receiveFixture(restrictedProduct, secondWarehouse.id, secondWarehouse.defaultLocationId, 3, "Damaged");
    const coveredOrderResponse = await page.request.post(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { legalEntityId: seededEntityId, branchId: valueBranchId,
        partyId: executeDisposableAdminSql(`select id::text from foundation_directory.party where tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}') order by id limit 1`).trim(),
        currencyCode: "EGP", orderDate: requestBody.toDate, warehouseId: valueWarehouseId,
        lines: [{ productVariantId: activeMovement[0], unitOfMeasureId: activeMovement[1], description: "Covered demand fixture", quantity: 2, unitPrice: 1, discountAmount: 0, uomCode: activeMovement[2] }] }, timeout: 10_000
    });
    expect(coveredOrderResponse.status(), await coveredOrderResponse.text()).toBe(201);
    const coveredOrderId = await coveredOrderResponse.json() as string;
    const coveredOrderView = await page.request.get(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders/${coveredOrderId}`), { headers: { "X-Legal-Entity-Id": seededEntityId }, timeout: 10_000 });
    const coveredOrder = await coveredOrderView.json() as { version: number };
    const coveredConfirmation = await page.request.post(apiUrl(`/api/v1/sales/legal-entities/${seededEntityId}/orders/${coveredOrderId}/confirm`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { version: coveredOrder.version, idempotencyKey: `inventory-intelligence-covered-demand-${crypto.randomUUID()}` }, timeout: 10_000
    });
    expect(coveredConfirmation.status(), await coveredConfirmation.text()).toBe(200);
    const valueStateBeforeCorrection = executeDisposableAdminSql(`
      select (cs.carrying_value=20 and cs.quantity=1 and coalesce(sum(b.on_hand_base_quantity),0)=1)::text
        from business_inventory.cost_state cs join business_inventory.stock_balance b
          on b.tenant_id=cs.tenant_id and b.legal_entity_id=cs.legal_entity_id and b.product_variant_id=cs.product_variant_id
       where cs.legal_entity_id='${seededEntityId}' and cs.product_variant_id='${valueProductId}'
       group by cs.carrying_value,cs.quantity;
    `).trim();
    expect(valueStateBeforeCorrection).toBe("true");
    const valueQuantity = 1;

    const correctionApproverRole = crypto.randomUUID();
    executeDisposableAdminSql(`DO $$ DECLARE t uuid; m uuid; BEGIN
      SELECT i.tenant_id,ms.id INTO t,m FROM platform.identity i
      JOIN platform.membership ms ON ms.tenant_id=i.tenant_id AND ms.identity_id=i.id
      WHERE lower(i.email)='inventory-approver@atlas.com' AND ms.status='Active' LIMIT 1;
      IF t IS NULL OR m IS NULL THEN RAISE EXCEPTION 'Inventory value-correction approver identity missing'; END IF;
      INSERT INTO platform.role(id,tenant_id,code,name,is_system_template,is_active,version)
        VALUES('${correctionApproverRole}',t,'inventory-value-approval-${correctionApproverRole.slice(0,8)}','Inventory value correction approval acceptance',false,true,1);
      INSERT INTO platform.role_permission(tenant_id,role_id,permission_code)
        VALUES(t,'${correctionApproverRole}','inventory.revaluation.approve');
      INSERT INTO platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
        VALUES(t,m,'${correctionApproverRole}','LegalEntity','${seededEntityId}');
    END $$;`);
    const correctionResponse = await page.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/value-corrections`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: valueProductId, signedValueDelta: 1.25, currencyCode: "EGP", postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-value-${crypto.randomUUID()}`, reasonCode: "acceptance-value-only-correction" }
    });
    expect(correctionResponse.status()).toBe(201);
    const correction = await correctionResponse.json() as { id: string; status: string; quantitySnapshot: number };
    expect(correction.status).toBe("PendingApproval");
    expect(correction.quantitySnapshot).toBe(valueQuantity);
    const approverPage = await browser.newPage();
    try {
      const initialApproverCsrf = await approverPage.request.get(apiUrl("/api/v1/auth/csrf"));
      const initialApproverToken = ((await initialApproverCsrf.json()) as { token: string }).token;
      const approverLogin = await approverPage.request.post(apiUrl("/api/v1/auth/login"), {
        data: { email: "inventory-approver@atlas.com", password }, headers: { "X-CSRF-TOKEN": initialApproverToken }
      });
      expect(approverLogin.status()).toBe(200);
      const approverCsrf = await approverPage.request.get(apiUrl("/api/v1/auth/csrf"));
      const approverToken = ((await approverCsrf.json()) as { token: string }).token;
      const approval = await approverPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/value-corrections/${correction.id}/approve`), {
        headers: { "X-CSRF-TOKEN": approverToken, "X-Legal-Entity-Id": seededEntityId }
      });
      const approvalBody = await approval.text();
      expect(approval.status(), approvalBody).toBe(200);
      expect(JSON.parse(approvalBody)).toMatchObject({ id: correction.id, status: "Posted", postedSignedValueDelta: 1.25 });
    } finally {
      await approverPage.close();
      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${correctionApproverRole}'; DELETE FROM platform.role_permission WHERE role_id='${correctionApproverRole}'; DELETE FROM platform.role WHERE id='${correctionApproverRole}';`);
    }
    const postedState = executeDisposableAdminSql(`
      select (cs.carrying_value=21.25 and cs.quantity=1 and coalesce(sum(b.on_hand_base_quantity),0)=1)::text
        from business_inventory.cost_state cs join business_inventory.stock_balance b
          on b.tenant_id=cs.tenant_id and b.legal_entity_id=cs.legal_entity_id and b.product_variant_id=cs.product_variant_id
       where cs.legal_entity_id='${seededEntityId}' and cs.product_variant_id='${valueProductId}'
       group by cs.carrying_value,cs.quantity;
    `).trim();
    expect(postedState).toBe("true");

    const concurrentKeys = [`inventory-intelligence-concurrent-a-${crypto.randomUUID()}`, `inventory-intelligence-concurrent-b-${crypto.randomUUID()}`];
    const concurrentResponses = await Promise.all(concurrentKeys.map((idempotencyKey) => page.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: requestBody,
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId, "Idempotency-Key": idempotencyKey }
    })));
    for (const response of concurrentResponses) expect(response.status()).toBe(202);
    const concurrentRuns = await Promise.all(concurrentResponses.map((response) => response.json() as Promise<{ runId: string; existing: boolean }>));
    expect(new Set(concurrentRuns.map((run) => run.runId)).size).toBe(1);
    expect(concurrentRuns.filter((run) => !run.existing)).toHaveLength(1);
    const concurrentRunId = concurrentRuns[0]!.runId;
    console.log("Inventory Intelligence concurrent intent run", concurrentRunId);
    await expect.poll(async () => {
      const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${concurrentRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 90_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const entityResultResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${concurrentRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(entityResultResponse.ok()).toBeTruthy();
    const entityResult = await entityResultResponse.json() as { inventory?: { includeFinancialValues: boolean; metrics: readonly { code: string; subjectLabel?: string | null; amount: string | number; currencyCode?: string | null }[] } };
    expect(entityResult.inventory?.includeFinancialValues).toBe(true);
    expect(entityResult.inventory?.branchId).toBe(activeBranchId);
    expect(entityResult.inventory?.suppressedMetrics).toContain("warehouse_carrying_value");
    expect(entityResult.inventory?.metrics.some((metric) => metric.code === "carrying-value-by-product")).toBe(false);
    const entityScopeValueRun = await page.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: { ...requestBody, branchId: null },
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId, "Idempotency-Key": `inventory-intelligence-entity-value-${crypto.randomUUID()}` }
    });
    expect(entityScopeValueRun.status()).toBe(202);
    const { runId: entityScopeValueRunId } = await entityScopeValueRun.json() as { runId: string };
    await expect.poll(async () => {
      const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${entityScopeValueRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 90_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const entityScopeValueResultResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${entityScopeValueRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(entityScopeValueResultResponse.ok()).toBeTruthy();
    const entityScopeValueResult = await entityScopeValueResultResponse.json() as { inventory?: {
      metrics: readonly { code: string; subjectLabel?: string | null; amount: string | number; currencyCode?: string | null }[];
      projections?: {
        summary: { carryingValueByCurrency: readonly { currencyCode: string; amount: string | number }[]; productsWithUncoveredDemand: number; productsWithPositiveStockNoObservedConsumption: number; expiredLotCount: number; nearExpiryLotCount: number; materialOperationalExceptionCount: number; nonmovingCarryingValueByCurrency: readonly { currencyCode: string; amount: string | number }[] };
        availability: readonly { productVariantId: string; warehouseId: string | null; unitCode: string; physicalQuantity: string | number; reservedQuantity: string | number; freeQuantity: string | number; confirmedDemandQuantity: string | number | null; uncoveredDemandQuantity: string | number | null; demandStatus: string }[];
        movement: readonly { productVariantId: string; unitCode: string; currentStockQuantity: string | number; grossIssueQuantity: string | number; netEligibleConsumptionQuantity: string | number; carryingValue: string | number | null; currencyCode: string | null }[];
        productValues: readonly { productVariantId: string; categoryId: string | null; currencyCode: string; carryingValue: string | number }[];
        categoryValues: readonly { categoryId: string; currencyCode: string; carryingValue: string | number }[];
        lotRisks: readonly { productVariantId: string; warehouseId: string; lotId: string; quantity: string | number; risk: string }[];
        operationalRisks: readonly { productVariantId: string; warehouseId: string; quantity: string | number; status: string; kind: string }[];
      };
    } };
    const independentlyPostedValue = entityScopeValueResult.inventory?.metrics.find((metric) => metric.code === "carrying-value-by-product" && metric.subjectLabel === valueProductName);
    expect(independentlyPostedValue, `Entity-scope metrics for ${valueProductName}: ${JSON.stringify(entityScopeValueResult.inventory?.metrics.filter((metric) => metric.code.includes("value")))}`).toBeDefined();
    expect(Number(independentlyPostedValue!.amount)).toBe(21.25);
    expect(independentlyPostedValue!.currencyCode).toBe("EGP");
    const projections = entityScopeValueResult.inventory?.projections;
    expect(projections).toBeDefined();
    const independentStockRows = executeDisposableAdminSql(`
      select b.product_variant_id::text || '|' ||
             coalesce(sum(b.on_hand_base_quantity) filter(where b.stock_status<>'InTransit'),0)::text || '|' ||
             coalesce(sum(b.reserved_base_quantity) filter(where b.stock_status='Available'),0)::text
        from business_inventory.stock_balance b
       where b.legal_entity_id='${seededEntityId}'
       group by b.product_variant_id;
    `).trim().split(/\r?\n/).map((line) => line.split("|"));
    const stockByProduct = new Map(independentStockRows.map(([productId, physical, reserved]) => [productId!, { physical: Number(physical), reserved: Number(reserved) }]));
    for (const row of projections!.availability) {
      const source = stockByProduct.get(row.productVariantId) ?? { physical: 0, reserved: 0 };
      expect(Number(row.physicalQuantity), `Physical quantity for ${row.productLabel}`).toBe(source.physical);
      expect(Number(row.reservedQuantity), `Reserved quantity for ${row.productLabel}`).toBe(source.reserved);
    }
    const seededUnitStockTotals = executeDisposableAdminSql(`
      select u.code || '|' || coalesce(sum(b.on_hand_base_quantity) filter(where b.stock_status<>'InTransit'),0)::text || '|' ||
             coalesce(sum(b.reserved_base_quantity) filter(where b.stock_status='Available'),0)::text
        from business_inventory.stock_balance b
        join business_inventory.warehouse w on w.tenant_id=b.tenant_id and w.legal_entity_id=b.legal_entity_id and w.id=b.warehouse_id
        join foundation_catalog.product_uom pu on pu.tenant_id=b.tenant_id and pu.variant_id=b.product_variant_id and pu.is_base and pu.status='Active'
        join foundation_catalog.uom u on u.tenant_id=pu.tenant_id and u.id=pu.uom_id
       where b.legal_entity_id='${seededEntityId}' and w.branch_id='${activeBranchId}'
       group by u.code order by u.code;
    `).trim();
    console.log("Inventory source stock totals by unit (physical|reserved)", seededUnitStockTotals);
    const productValue = (productId: string) => Number(projections!.productValues.find((row) => row.productVariantId === productId)?.carryingValue);
    expect(productValue(valueProductId)).toBe(21.25);
    expect(productValue(secondaryValue[0]!)).toBe(10);
    expect(productValue(nonmovingProduct[0]!)).toBe(6);
    const shortage = projections!.availability.find((row) => row.productVariantId === demandProductId);
    expect(Number(shortage?.confirmedDemandQuantity)).toBe(5);
    expect(Number(shortage?.uncoveredDemandQuantity), JSON.stringify(shortage)).toBe(5);
    const covered = projections!.availability.find((row) => row.productVariantId === activeMovement[0]);
    expect(Number(covered?.confirmedDemandQuantity)).toBe(2);
    expect(Number(covered?.uncoveredDemandQuantity)).toBe(0);
    const movement = projections!.movement.find((row) => row.productVariantId === activeMovement[0]);
    expect(Number(movement?.currentStockQuantity)).toBe(3);
    expect(Number(movement?.grossIssueQuantity)).toBe(2);
    expect(Number(movement?.netEligibleConsumptionQuantity)).toBe(2);
    expect(projections!.lotRisks.some((row) => row.lotId === expiryLotId && row.risk === "Expired" && Number(row.quantity) === 4)).toBe(true);
    expect(projections!.lotRisks.some((row) => row.lotId === nearLotId && row.risk === "NearExpiry" && Number(row.quantity) === 2)).toBe(true);
    expect(projections!.operationalRisks.some((row) => row.productVariantId === restrictedProduct[0] && row.kind === "RestrictedStock" && row.status === "Damaged" && Number(row.quantity) === 3)).toBe(true);
    expect(projections!.summary.productsWithUncoveredDemand).toBeGreaterThanOrEqual(1);
    expect(projections!.summary.productsWithPositiveStockNoObservedConsumption).toBeGreaterThanOrEqual(1);
    expect(Number(projections!.summary.nonmovingCarryingValueByCurrency.find((row) => row.currencyCode === "EGP")?.amount)).toBeGreaterThanOrEqual(6);
    expect(Number(projections!.summary.carryingValueByCurrency.find((row) => row.currencyCode === "EGP")?.amount)).toBeGreaterThanOrEqual(37.25);
    const independentEgpValue = Number(executeDisposableAdminSql(`
      select coalesce(sum(cs.carrying_value),0)::text
        from business_inventory.cost_state cs
        join business_inventory.product_inventory_profile profile on profile.tenant_id=cs.tenant_id and profile.legal_entity_id=cs.legal_entity_id and profile.product_variant_id=cs.product_variant_id
       where cs.legal_entity_id='${seededEntityId}' and profile.valuation_mode='Perpetual' and cs.currency_code='EGP' and cs.carrying_value is not null
         and exists(select 1 from business_inventory.stock_balance b where b.tenant_id=cs.tenant_id and b.legal_entity_id=cs.legal_entity_id and b.product_variant_id=cs.product_variant_id and (b.on_hand_base_quantity<>0 or b.reserved_base_quantity<>0));
    `).trim());
    expect(Number(projections!.summary.carryingValueByCurrency.find((row) => row.currencyCode === "EGP")?.amount)).toBe(independentEgpValue);
    const independentNonmovingEgpValue = Number(executeDisposableAdminSql(`
      with current_stock as (
        select b.product_variant_id, sum(b.on_hand_base_quantity) as quantity
          from business_inventory.stock_balance b
         where b.legal_entity_id='${seededEntityId}' and b.stock_status<>'InTransit'
         group by b.product_variant_id having sum(b.on_hand_base_quantity)>0
      )
      select coalesce(sum(cs.carrying_value),0)::text
        from current_stock stock join business_inventory.cost_state cs on cs.legal_entity_id='${seededEntityId}' and cs.product_variant_id=stock.product_variant_id
       where cs.currency_code='EGP' and cs.carrying_value is not null
         and not exists(select 1 from business_inventory.stock_movement_entry m
           join business_inventory.inventory_operation operation on operation.tenant_id=m.tenant_id and operation.legal_entity_id=m.legal_entity_id and operation.id=m.operation_id
          where m.legal_entity_id='${seededEntityId}' and m.product_variant_id=stock.product_variant_id and m.operational_date between '${requestBody.fromDate}' and '${requestBody.toDate}'
            and operation.status='Confirmed' and operation.operation_type='Issue' and m.movement_type='Issue');
    `).trim());
    expect(Number(projections!.summary.nonmovingCarryingValueByCurrency.find((row) => row.currencyCode === "EGP")?.amount)).toBe(independentNonmovingEgpValue);
    const categoryValue = projections!.categoryValues.filter((row) => row.currencyCode === "EGP").reduce((total, row) => total + Number(row.carryingValue), 0);
    const categorizedProductValue = projections!.productValues.filter((row) => row.currencyCode === "EGP" && row.categoryId !== null).reduce((total, row) => total + Number(row.carryingValue), 0);
    expect(categoryValue).toBe(categorizedProductValue);
    const replay = await page.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: requestBody,
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId, "Idempotency-Key": concurrentKeys[1]! }
    });
    expect(replay.status()).toBe(202);
    expect(await replay.json()).toMatchObject({ runId: concurrentRunId, existing: true, status: "Completed" });

    let runPosts = 0;
    let historyReads = 0;
    let browserEvidenceReads = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) runPosts++;
      if (request.method() === "GET" && /\/api\/v1\/analysis\/runs\?/.test(request.url())) historyReads++;
      if (request.method() === "GET" && /\/api\/v1\/analysis\/runs\/[^/]+\/evidence\?/.test(request.url())) browserEvidenceReads++;
    });
    await page.reload();
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 30_000 });
    expect(runPosts).toBe(0);
    const savedPeriodRun = await page.request.get(apiUrl(`/api/v1/analysis/runs/${concurrentRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(savedPeriodRun.ok()).toBeTruthy();
    const savedPeriod = await savedPeriodRun.json() as { fromDate: string; toDate: string; asOfDate: string };
    expect(savedPeriod.fromDate).toBe(requestBody.fromDate);
    expect(savedPeriod.toDate).toBe(requestBody.toDate);
    expect(savedPeriod.asOfDate).toBe(asOfDate);
    const responsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await page.getByTestId("inventory-analysis-run").click();
    const submitted = await responsePromise;
    expect(submitted.status()).toBe(202);
    const submittedBody = submitted.request().postDataJSON() as { includeFinancialValues?: boolean };
    expect(submittedBody.includeFinancialValues, `UI run request: ${JSON.stringify(submittedBody)}`).toBe(true);
    const { runId } = await submitted.json() as { runId: string };
    expect(runId).toBeTruthy();
    console.log("Inventory Intelligence persisted run", runId);

    await expect.poll(async () => {
      const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      if (!response.ok()) return `http-${response.status()}`;
      const run = await response.json() as { status: string; failureCode?: string | null };
      return `${run.status}|${run.failureCode ?? ""}`;
    }, { timeout: 90_000, intervals: [500, 1_000, 2_000] }).toBe("Completed|");
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
    await page.setViewportSize({ width: 1440, height: 900 });
    const overviewKpis = page.getByTestId("inventory-intelligence-kpi");
    expect(await overviewKpis.count()).toBeGreaterThanOrEqual(2);
    expect(await overviewKpis.count()).toBeLessThanOrEqual(3);
    await expect(page.getByText("أصناف بطلب غير مغطى", { exact: true })).toBeVisible();
    await expect(page.getByText("أصناف برصيد دون استهلاك مرصود", { exact: true })).toBeVisible();
    const demandCoverageComparison = page.getByTestId("inventory-demand-coverage-comparison");
    await expect(demandCoverageComparison).toBeVisible();
    await expect(demandCoverageComparison).toContainText(demandProductNameAr);
    expect(await demandCoverageComparison.locator('[role="img"]').count()).toBeGreaterThan(0);
    await expect(demandCoverageComparison).toBeInViewport();
    const operationalIndicators = page.getByTestId("inventory-intelligence-operational-indicators");
    await expect(operationalIndicators).toContainText("تشغيلة منتهية");
    await expect(operationalIndicators).toContainText("تشغيلة قاربت الانتهاء");
    await expect(page.getByTestId("inventory-intelligence-value-unavailable")).toContainText("القيمة غير متاحة");
    await expect(demandCoverageComparison.locator(".inventory-intelligence-coverage-values strong").first()).toContainText("%");
    await expect(page.getByTestId("inventory-analysis-completeness")).toContainText("جزئية");
    const overviewExceptions = page.getByTestId("inventory-intelligence-exception-row");
    expect(await overviewExceptions.count()).toBeGreaterThan(0);
    await expect(overviewExceptions.first()).toBeVisible();
    await expect(page.getByText("تفصيل المؤشرات بحسب الحالة ووحدة القياس", { exact: true })).toHaveCount(0);
    await captureAcceptanceScreenshot(page, testInfo, "ar-inventory-overview-1440.png", false);
    await page.setViewportSize({ width: 1280, height: 800 });
    await expect(demandCoverageComparison).toBeInViewport();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await captureAcceptanceScreenshot(page, testInfo, "ar-inventory-overview-1280x800.png", false);
    await page.setViewportSize({ width: 1440, height: 900 });

    const resultResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(resultResponse.ok()).toBeTruthy();
    const result = await resultResponse.json() as { inventory?: { readOnly: boolean; populationBoundaryProven: boolean; branchId: string | null; includeFinancialValues: boolean; suppressedMetrics: readonly string[]; metrics: readonly { code: string; subjectLabel?: string | null; amount: string | number; currencyCode?: string | null }[]; unavailableSources: readonly string[] }; sourceMetadata?: readonly { sourceId: string }[] };
    expect(result.inventory?.readOnly).toBe(true);
    expect(result.inventory?.populationBoundaryProven).toBe(true);
    expect(result.inventory?.metrics.length).toBeGreaterThan(0);
    expect(result.inventory?.metrics.find((metric) => metric.code === "expired-positive-stock")?.amount).toBe(4);
    expect(result.inventory?.includeFinancialValues).toBe(true);
    expect(result.inventory?.unavailableSources).not.toContain("sales.confirmed-demand");
    expect(result.sourceMetadata?.some((source) => source.sourceId === "sales.confirmed-demand")).toBe(true);
    if (result.inventory?.branchId) {
      expect(result.inventory.suppressedMetrics).toContain("warehouse_carrying_value");
      expect(result.inventory.metrics.some((metric) => metric.code === "carrying-value-by-product")).toBe(false);
    }

    const recommendationResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(recommendationResponse.ok()).toBeTruthy();
    const recommendations = await recommendationResponse.json() as readonly {
      id: string; version: number; ruleCode: string; productVariantId?: string | null; warehouseId?: string | null; lotId?: string | null;
      sourceType?: string | null; sourceItemId?: string | null; evidenceReferences?: readonly string[];
    }[];
    const evidenceResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/evidence?pageSize=500`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(evidenceResponse.ok()).toBeTruthy();
    const evidencePage = await evidenceResponse.json() as { items: readonly { sourceType: string; sourceItemId: string; sourceReference: string }[]; nextCursor?: string | null };
    expect(evidencePage.items.length).toBeLessThanOrEqual(500);
    expect(evidencePage.nextCursor ?? null).toBeNull();
    const persistedEvidence = new Set(evidencePage.items.map((item) => `${item.sourceType}|${item.sourceItemId}|as-of`));
    for (const recommendation of recommendations) {
      expect(recommendation.evidenceReferences?.length ?? 0).toBeGreaterThan(0);
      for (const reference of recommendation.evidenceReferences ?? []) expect(persistedEvidence.has(reference)).toBe(true);
    }
    const shortageRecommendation = recommendations.find((item) => item.ruleCode === "shortage.review" && item.productVariantId === demandProductId);
    expect(shortageRecommendation?.sourceType).toBe("sales.order-line");
    expect(shortageRecommendation?.sourceItemId).toBeTruthy();
    const shortageEvidenceReference = shortageRecommendation?.evidenceReferences?.find(reference => reference.startsWith("sales.order-line|"));
    expect(shortageEvidenceReference).toBeTruthy();
    const shortageEvidence = evidencePage.items.find(item => `${item.sourceType}|${item.sourceItemId}|as-of` === shortageEvidenceReference);
    expect(shortageEvidence, "Recommendation source identity must resolve to its persisted Sales evidence").toBeDefined();
    const displayedSourceReference = shortageEvidence!.sourceReference.replace(/^SalesOrder:/, "");
    expect(displayedSourceReference).not.toContain(":");

    await page.goto("/inventory/analysis");
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 30_000 });
    expect(runPosts).toBe(1);
    const baselineRunPosts = runPosts;
    expect(historyReads).toBe(0);
    expect(browserEvidenceReads).toBe(0);
    await page.getByRole("button", { name: "أصناف بطلب غير مغطى", exact: true }).click();
    await expect(page).toHaveURL(/view=availability/);
    expect(runPosts).toBe(baselineRunPosts);
    await page.getByRole("tab", { name: "نظرة عامة" }).click();
    await page.getByRole("button", { name: "أصناف برصيد دون استهلاك مرصود", exact: true }).click();
    await expect(page).toHaveURL(/view=movement/);
    expect(runPosts).toBe(baselineRunPosts);
    await page.getByRole("tab", { name: "نظرة عامة" }).click();
    await page.getByRole("button", { name: /تشغيلة منتهية/ }).click();
    await expect(page).toHaveURL(/view=risks.*risk=expired|risk=expired.*view=risks/);
    expect(runPosts).toBe(baselineRunPosts);
    await page.getByRole("tab", { name: "نظرة عامة" }).click();
    await page.getByRole("button", { name: /تشغيلة قاربت الانتهاء/ }).click();
    await expect(page).toHaveURL(/view=risks.*risk=near-expiry|risk=near-expiry.*view=risks/);
    expect(runPosts).toBe(baselineRunPosts);
    await page.getByRole("tab", { name: "نظرة عامة" }).click();
    await page.getByRole("tab", { name: "التوافر والعجز" }).click();
    const availabilityTable = page.getByRole("table", { name: "التوافر والطلب بحسب الصنف" });
    await expect(availabilityTable).toBeVisible();
    const availabilityHeaders = await availabilityTable.getByRole("columnheader").allTextContents();
    expect(availabilityHeaders).toEqual(["الصنف", "المتاح", "الطلب المؤكد", "الطلب غير المغطى", "إجراء المراجعة"]);
    const availabilityHeadersFit = await availabilityTable.evaluate((table) => {
      const region = table.closest<HTMLElement>(".inventory-intelligence-table-scroll")?.getBoundingClientRect();
      return Array.from(table.querySelectorAll("thead th")).map((header) => {
        const bounds = header.getBoundingClientRect();
        return Boolean(region && bounds.left >= region.left - 1 && bounds.right <= region.right + 1);
      });
    });
    expect(availabilityHeadersFit, "All primary availability columns must be visible together at desktop width").toEqual([true, true, true, true, true]);
    const availabilityRows = availabilityTable.locator("tbody tr");
    const availabilityRowCount = await availabilityRows.count();
    expect(availabilityRowCount).toBeGreaterThan(0);
    const firstAvailabilityRow = availabilityRows.first();
    expect(await firstAvailabilityRow.locator(".inventory-intelligence-uom").count()).toBe(1);
    await expect(page.locator(".inventory-intelligence-table-scroll").first()).toBeVisible();
    const firstProductBounds = await firstAvailabilityRow.locator("td").first().boundingBox();
    expect(firstProductBounds?.width ?? 0).toBeGreaterThanOrEqual(240);
    const availabilityDetails = firstAvailabilityRow.getByRole("button", { name: "تفاصيل الرصيد", exact: true });
    await availabilityDetails.click();
    await expect(firstAvailabilityRow.getByRole("button", { name: "إخفاء التفاصيل", exact: true })).toHaveAttribute("aria-expanded", "true");
    expect(await availabilityTable.locator("tbody tr").count()).toBeGreaterThan(availabilityRowCount);
    await firstAvailabilityRow.getByRole("button", { name: "إخفاء التفاصيل", exact: true }).click();
    await expect(firstAvailabilityRow.getByRole("button", { name: "تفاصيل الرصيد", exact: true })).toHaveAttribute("aria-expanded", "false");
    const availabilitySearch = page.getByLabel("ابحث عن صنف في هذه النتيجة");
    await availabilitySearch.fill(demandProductNameAr);
    await expect(availabilityTable).toContainText(demandProductNameAr);
    await availabilitySearch.clear();
    await captureAcceptanceScreenshot(page, testInfo, "ar-availability-1440.png", false);
    await page.getByRole("tab", { name: "الحركة والأصناف غير المتحركة" }).click();
    const productFilter = page.getByLabel("ابحث عن صنف في هذه النتيجة");
    await productFilter.fill(valueProductNameAr);
    await expect(page.getByRole("table", { name: "الحركة المرصودة" })).toContainText(valueProductNameAr);
    await expect(page.getByRole("table", { name: "حقائق النتيجة المحفوظة" }).getByRole("columnheader", { name: "الصنف أو النطاق المسجل" })).toHaveCount(0);
    expect(runPosts).toBe(1);
    const categoryFilter = page.getByRole("button", { name: /^الفئة/ });
    if (await categoryFilter.count()) {
      await categoryFilter.click();
      const options = page.getByRole("option");
      await expect.poll(() => options.count(), { timeout: 3_000 }).toBeGreaterThan(1);
      await options.nth(1).click();
      expect(runPosts).toBe(1);
      await page.getByRole("button", { name: /^الفئة/ }).click();
      await page.getByRole("option", { name: "كل الفئات المتاحة في النتيجة", exact: true }).click();
      expect(runPosts).toBe(1);
    }
    await productFilter.fill("no-such-product");
    await expect(page.getByText("لا توجد تفاصيل محفوظة تطابق هذا الصنف.", { exact: true }).first()).toBeVisible();
    expect(runPosts).toBe(baselineRunPosts);
    await productFilter.clear();
    await expect(page.getByRole("heading", { name: "الحركة المرصودة" })).toBeVisible();
    expect(await page.getByRole("table", { name: "الحركة المرصودة" }).getByRole("row").count()).toBeGreaterThan(1);
    expect(runPosts).toBe(baselineRunPosts);
    await captureAcceptanceScreenshot(page, testInfo, "ar-movement-1440.png", false);
    await page.getByRole("tab", { name: "المخاطر التشغيلية" }).click();
    await expect(page.getByRole("heading", { name: "المخزون المقيد ومخاطر الصلاحية" })).toBeVisible();
    await page.getByRole("button", { name: "حالة الصلاحية" }).click();
    await page.getByRole("option", { name: "كل مخاطر الصلاحية", exact: true }).click();
    const expiredLotTable = page.getByRole("table", { name: "تشغيلات منتهية الصلاحية" });
    await expect(expiredLotTable).toContainText(expiryProductNameAr);
    await expect(expiredLotTable).toContainText(expiryLotNumber);
    const expiryHeadersFit = await expiredLotTable.evaluate((table) => {
      const regionElement = table.closest<HTMLElement>(".inventory-intelligence-table-scroll");
      const region = regionElement?.getBoundingClientRect();
      return Array.from(table.querySelectorAll("thead th")).map((header) => {
        const bounds = header.getBoundingClientRect();
        return { text: header.textContent?.trim(), left: bounds.left, right: bounds.right, width: bounds.width,
          fits: Boolean(region && bounds.left >= region.left - 1 && bounds.right <= region.right + 8),
          regionLeft: region?.left, regionRight: region?.right, scrollWidth: regionElement?.scrollWidth, clientWidth: regionElement?.clientWidth };
      });
    });
    console.log("Expiry table column geometry", JSON.stringify(expiryHeadersFit));
    const expiryTableViewport = await expiredLotTable.evaluate((table) => {
      const region = table.closest<HTMLElement>(".inventory-intelligence-table-scroll")!.getBoundingClientRect();
      return { left: region.left, right: region.right, viewportWidth: window.innerWidth, documentWidth: document.documentElement.scrollWidth };
    });
    expect(expiryTableViewport.left).toBeGreaterThanOrEqual(-1);
    expect(expiryTableViewport.right).toBeLessThanOrEqual(expiryTableViewport.viewportWidth + 1);
    expect(expiryTableViewport.documentWidth).toBeLessThanOrEqual(expiryTableViewport.viewportWidth + 1);
    expect(expiryHeadersFit.map((header) => header.fits), "Product, lot, warehouse, quantity with unit, expiry and combined status must remain readable").toEqual([true, true, true, true, true, true, true]);
    const expiredRiskRow = expiredLotTable.locator("tbody tr").filter({ hasText: expiryLotNumber });
    await expect(expiredRiskRow).toContainText("تشغيلة منتهية الصلاحية");
    await expect(expiredRiskRow).toContainText("منتهية منذ 1 يوم");
    const expiryRisk = projections!.lotRisks.find((row) => row.lotId === expiryLotId)!;
    await expect(expiredRiskRow.locator("td").nth(3)).toContainText(`4 ${expiryRisk.unitCode}`);
    await expect(expiredRiskRow.locator("td").nth(3)).not.toContainText("4.0000");
    await expect(expiredRiskRow.locator("td").nth(1)).toHaveCSS("white-space", "normal");
    await expect(expiredRiskRow.locator("td").nth(5).locator(".inventory-intelligence-risk-state")).toBeVisible();
    await expect(expiredRiskRow.locator("td").nth(5).locator(".inventory-intelligence-risk-relative-time")).toBeVisible();
    await expect(expiredRiskRow.getByRole("button", { name: `عرض تفاصيل التشغيلة: ${expiryLotNumber}`, exact: true })).toHaveText("التفاصيل");
    await expect(expiredRiskRow.getByRole("link", { name: "فتح مسار العمل", exact: true })).toBeVisible();
    const nearExpiryLotTable = page.getByRole("table", { name: "تشغيلات قاربت انتهاء الصلاحية" });
    await expect(nearExpiryLotTable).toContainText(localizedName(nearExpiryProduct[0]!, "ar", nearExpiryProduct[3]!));
    await expect(nearExpiryLotTable).toContainText(nearLotNumber);
    const nearExpiryRiskRow = nearExpiryLotTable.locator("tbody tr").filter({ hasText: nearLotNumber });
    await expect(nearExpiryRiskRow).toContainText("متبقي 5 يوم من تاريخ التحليل");
    await captureAcceptanceScreenshot(page, testInfo, "ar-risks-1440.png", false);
    await page.getByRole("tab", { name: "التوصيات" }).click();
    await expect(page.locator('[data-testid="inventory-recommendation-card"]').first()).toBeVisible();
    const expiredExpiryRecommendation = recommendations.find((item) => item.ruleCode === "expiry.review" && item.lotId === expiryLotId);
    if (expiredExpiryRecommendation) {
      const expiredExpiryCard = page.locator('[data-testid="inventory-recommendation-card"]')
        .filter({ hasText: expiryProductNameAr });
      await expect(expiredExpiryCard.getByRole("heading", { name: "مراجعة تشغيلة منتهية الصلاحية", exact: true })).toBeVisible();
      await expect(expiredExpiryCard.getByRole("heading", { name: "مراجعة تشغيلة قاربت انتهاء الصلاحية", exact: true })).toHaveCount(0);
    }
    await captureAcceptanceScreenshot(page, testInfo, "ar-recommendations-1440.png", false);
    await page.getByRole("tab", { name: "السجل" }).click();
    await expect(page.getByRole("table", { name: "سجل التحليلات المحفوظة" })).toBeVisible();
    await expect.poll(() => historyReads).toBeGreaterThan(0);
    await captureAcceptanceScreenshot(page, testInfo, "ar-history-1440.png", false);
    expect(runPosts).toBe(baselineRunPosts);
    expect(await page.locator("html").getAttribute("dir")).toBe("rtl");
    await page.getByRole("tab", { name: "نظرة عامة" }).click();
    await captureAcceptanceScreenshot(page, testInfo, "ar-desktop.png", false);
    expect(result.inventory?.branchId).toBe(activeBranchId);
    expect(result.inventory?.suppressedMetrics).toContain("warehouse_carrying_value");
    expect(result.inventory?.metrics.some((metric) => metric.code === "carrying-value-by-product")).toBe(false);
    await page.goto(`/inventory/analysis?runId=${entityScopeValueRunId}`);
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 30_000 });
    const valueKpi = page.getByRole("button", { name: "القيمة الدفترية المرصودة", exact: true });
    await expect(valueKpi).toBeVisible();
    await valueKpi.click();
    await expect(page).toHaveURL(/view=value/);
    await expect(page.getByRole("heading", { name: "القيمة الدفترية بحسب العملة" })).toBeVisible({ timeout: 30_000 });
    await expect(page.locator(".inventory-intelligence-scope")).toHaveCount(0);
    await expect(page.getByText(valueProductNameAr, { exact: true }).first()).toBeVisible();
    expect(runPosts).toBe(1);
    await expect(page.getByTestId("inventory-intelligence-value-summary")).toContainText("37.25");
    await expect(page.getByRole("heading", { name: "أعلى الأصناف من حيث القيمة المسجلة" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "أعلى الفئات من حيث القيمة المسجلة" })).toBeVisible();
    await captureAcceptanceScreenshot(page, testInfo, "ar-financial-values.png", false);
    await page.goto(`/inventory/analysis?runId=${runId}`);
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 30_000 });
    await page.getByRole("tab", { name: "التوصيات" }).click();
    await captureAcceptanceScreenshot(page, testInfo, "ar-recommendations.png", false);
    expect(recommendations.some((item) => item.ruleCode === "shortage.review" || item.ruleCode === "redistribution.review"),
      `Expected a persisted shortage or redistribution candidate. Rules: ${recommendations.map(item => item.ruleCode).join(",")}`).toBe(true);
    const shortageCard = page.getByTestId("inventory-recommendation-card")
      .filter({ hasText: "مراجعة عجز طلب مؤكد" })
      .filter({ hasText: demandProductNameAr }).first();
    await expect(shortageCard).toBeVisible();
    await expect(shortageCard.locator(".inventory-intelligence-recommendation-main")).toHaveCSS("min-width", "0px");
    await expect(shortageCard.locator(".inventory-intelligence-recommendation-buttons")).toHaveCount(1);
    await expect(shortageCard.locator(".inventory-intelligence-recommendation-actions .inventory-intelligence-recommendation-buttons")).toHaveCount(0);
    const recommendationLayout = await shortageCard.evaluate((card) => {
      const cardBounds = card.getBoundingClientRect();
      const title = card.querySelector(".inventory-intelligence-recommendation-main h3")!.getBoundingClientRect();
      const product = card.querySelector(".inventory-intelligence-recommendation-product")!.getBoundingClientRect();
      const nextStep = card.querySelector(".inventory-intelligence-recommendation-action-label")!.getBoundingClientRect();
      const actions = card.querySelector(".inventory-intelligence-recommendation-buttons")!.getBoundingClientRect();
      return { cardWidth: cardBounds.width, titleWidth: title.width, productWidth: product.width, nextStepWidth: nextStep.width, actionsBottom: actions.bottom, nextStepBottom: nextStep.bottom };
    });
    expect(recommendationLayout.titleWidth).toBeGreaterThan(recommendationLayout.cardWidth * 0.75);
    expect(recommendationLayout.productWidth).toBeGreaterThan(recommendationLayout.cardWidth * 0.75);
    expect(recommendationLayout.nextStepWidth).toBeGreaterThan(recommendationLayout.cardWidth * 0.75);
    expect(recommendationLayout.actionsBottom).toBeGreaterThan(recommendationLayout.nextStepBottom);
    await expect(shortageCard.locator(".inventory-intelligence-recommendation-main h3")).toHaveCSS("overflow-wrap", "break-word");
    await shortageCard.getByRole("button", { name: "التفاصيل والأدلة", exact: true }).click();
    await expect(page.getByText("الدليل المرتبط", { exact: true })).toBeVisible();
    await expect.poll(() => browserEvidenceReads).toBeGreaterThan(0);
    await expect(page.getByText(`رقم المستند: ${displayedSourceReference}`, { exact: true })).toBeVisible();
    await expect(page.getByText(`SalesOrder:${displayedSourceReference}`, { exact: true })).toHaveCount(0);
    await captureAcceptanceScreenshot(page, testInfo, "ar-recommendation-evidence-1440.png", false);
    await page.getByRole("button", { name: "إغلاق النافذة", exact: true }).click();

    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByRole("heading", { name: "Inventory Intelligence", exact: true })).toBeVisible();
    expect(await page.locator("html").getAttribute("dir")).toBe("ltr");
    await page.getByRole("tab", { name: "Overview" }).click();
    await expect(page.getByText("Products with uncovered demand", { exact: true })).toBeVisible();
    await expect(page.getByText("Products with stock and no observed consumption", { exact: true })).toBeVisible();
    await expect(page.getByTestId("inventory-demand-coverage-comparison")).toContainText(demandProductNameEn);
    await expect(page.getByTestId("inventory-demand-coverage-comparison")).toBeInViewport();
    const englishException = page.getByTestId("inventory-intelligence-exception-row").first();
    await expect(englishException).toBeVisible();
    for (const textNode of [englishException.locator("strong").first(), englishException.locator(".inventory-intelligence-exception-product")]) {
      if (await textNode.count()) {
        await expect(textNode).toHaveCSS("white-space", "normal");
        expect(await textNode.evaluate((element) => element.scrollWidth <= element.clientWidth)).toBe(true);
      }
    }
    await captureAcceptanceScreenshot(page, testInfo, "en-inventory-overview-1440.png", false);

    await page.getByRole("button", { name: "Switch to Arabic" }).click();
    await expect(page.getByRole("heading", { name: "تحليل المخزون", exact: true })).toBeVisible();
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    const mobileViewPicker = page.getByRole("button", { name: /أقسام تحليل المخزون/ });
    await expect(mobileViewPicker).toBeVisible();
    await expect(page.getByTestId("inventory-intelligence-kpis")).toBeInViewport();
    const mobileHeader = await page.locator(".inventory-intelligence-header").boundingBox();
    expect(mobileHeader?.height ?? Number.POSITIVE_INFINITY).toBeLessThan(110);
    await expect(page.getByRole("tab")).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await mobileViewPicker.click();
    await page.getByRole("option", { name: "التوصيات", exact: true }).click();
    await expect(page).toHaveURL(/view=recommendations/);
    await expect(page.getByRole("heading", { name: "ما يستحق المراجعة", exact: true })).toBeVisible();
    await mobileViewPicker.click();
    await page.getByRole("option", { name: "نظرة عامة", exact: true }).click();
    await captureAcceptanceScreenshot(page, testInfo, "ar-mobile-390.png", false);

    expect(recommendations.length).toBeGreaterThan(0);
    await page.setViewportSize({ width: 1440, height: 900 });
    const review = page.waitForResponse((response) => response.request().method() === "POST" && /\/api\/v1\/analysis\/recommendations\/[^/]+\/review$/.test(response.url()));
    await page.getByRole("tab", { name: "التوصيات" }).click();
    await page.locator('[data-testid="inventory-recommendation-card"]').first().getByRole("button", { name: "التفاصيل والأدلة", exact: true }).click();
    await page.getByRole("button", { name: "اعتماد للمتابعة", exact: true }).click();
    expect((await review).status()).toBe(204);
    const reviewed = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(reviewed.ok()).toBeTruthy();
    expect((await reviewed.json() as readonly { status: string }[]).some((recommendation) => recommendation.status === "Accepted")).toBe(true);
    console.log("Inventory Intelligence persisted review for run", runId);
    await page.getByRole("button", { name: "إغلاق النافذة", exact: true }).click();
    await page.getByRole("tab", { name: "نظرة عامة" }).click();

    const refreshResponsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    let cancellationResponsePromise: Promise<APIResponse> | null = null;
    const cancelRefreshImmediately = (response: Response) => {
      if (response.request().method() !== "POST" || !response.url().endsWith("/api/v1/analysis/runs") || response.status() !== 202) return;
      cancellationResponsePromise = response.json().then(({ runId }: { runId: string }) => page.request.post(apiUrl(`/api/v1/analysis/runs/${runId}/cancel`), {
        headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId }
      }));
    };
    page.on("response", cancelRefreshImmediately);
    await page.getByTestId("inventory-analysis-run").click();
    const refreshResponse = await refreshResponsePromise;
    page.off("response", cancelRefreshImmediately);
    expect(refreshResponse.status()).toBe(202);
    const cancelledRun = await refreshResponse.json() as { runId: string };
    expect(cancelledRun.runId).not.toBe(runId);
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
    expect(cancellationResponsePromise).not.toBeNull();
    const cancellation = await cancellationResponsePromise!;
    expect(cancellation.status()).toBe(202);
    await expect.poll(async () => {
      const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${cancelledRun.runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 20_000, intervals: [250, 500, 1_000] }).toBe("Cancelled");
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
    await expect(page.getByText("تحليل قيد التشغيل", { exact: true })).toHaveCount(0);
    const previousResultAfterCancel = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(previousResultAfterCancel.ok()).toBeTruthy();
    expect(((await previousResultAfterCancel.json()) as { runId: string }).runId).toBe(runId);
    const cancelledRunUrl = new URL(page.url());
    cancelledRunUrl.searchParams.set("runId", cancelledRun.runId);
    await page.goto(cancelledRunUrl.toString());
    await expect(page.getByText("أُلغي التحليل", { exact: true })).toBeVisible();
    await expect(page.getByText("لا توجد نتيجة منشورة لهذا التشغيل. ستبقى آخر نتيجة مكتملة متاحة إن وُجدت.", { exact: true })).toBeVisible();
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
    await expect(page.getByTestId("inventory-intelligence-kpis")).toBeVisible();
    await captureAcceptanceScreenshot(page, testInfo, "ar-refresh-cancelled-preserved.png", true);
    console.log("Inventory Intelligence cancelled refresh preserved prior run", runId, "cancelled", cancelledRun.runId);

    await page.setViewportSize({ width: 1280, height: 800 });
    const warehouseName = executeDisposableAdminSql(`select name from business_inventory.warehouse where id='${valueWarehouseId}'`).trim();
    await page.getByText("نطاق التحليل", { exact: true }).click();
    const warehouseSelect = page.getByText("المستودع", { exact: true }).locator("..").locator("..").getByRole("button");
    await warehouseSelect.click();
    await page.getByRole("option", { name: warehouseName, exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`warehouseId=${valueWarehouseId}`));
    await expect(warehouseSelect).toContainText(warehouseName);
    expect(runPosts).toBe(2);
    const scopedRefresh = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await page.getByTestId("inventory-analysis-run").click();
    const scopedSubmission = await scopedRefresh;
    expect(scopedSubmission.status()).toBe(202);
    expect((scopedSubmission.request().postDataJSON() as { warehouseId: string }).warehouseId).toBe(valueWarehouseId);
    const scopedRunId = ((await scopedSubmission.json()) as { runId: string }).runId;
    await expect.poll(async () => {
      const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${scopedRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const scopedResultResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${scopedRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    const scopedResult = await scopedResultResponse.json() as { inventory: { warehouseId: string; metrics: { code: string }[] } };
    expect(scopedResult.inventory.warehouseId).toBe(valueWarehouseId);
    expect(scopedResult.inventory.metrics.some(metric => metric.code === "carrying-value-by-product")).toBe(false);
    await warehouseSelect.click();
    await page.getByRole("option", { name: "كل المستودعات المصرح بها", exact: true }).click();
    await expect(page).not.toHaveURL(/warehouseId=/);
    expect(runPosts).toBe(3);
    await page.goto(`/inventory/analysis?runId=${runId}`);
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
    console.log("Inventory Intelligence warehouse scope switched without implicit execution", scopedRunId);

    const movementPage = await browser.newPage();
    try {
    await loginAs(movementPage, "ar");
    const movementCsrfResponse = await movementPage.request.get(apiUrl("/api/v1/auth/csrf"));
    const movementCsrf = ((await movementCsrfResponse.json()) as { token: string }).token;
    const issueOperationId = crypto.randomUUID();
    const issue = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/issues/confirm`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: valueProductId, warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: valueUomId, enteredQuantity: 0.25, operationalDate: asOfDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-issue-${issueOperationId}`, sourceModule: "inventory",
        sourceDocumentId: issueOperationId, status: "Available" }
    });
    expect(issue.status(), await issue.text()).toBe(201);
    const issueResult = await issue.json() as { operationId: string };
    const currentPeriodFrom = new Date(`${asOfDate}T00:00:00.000Z`);
    currentPeriodFrom.setUTCDate(currentPeriodFrom.getUTCDate() - 29);
    const movementRequestBody = { ...requestBody, fromDate: currentPeriodFrom.toISOString().slice(0, 10), toDate: asOfDate };
    const issueRunResponse = await movementPage.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: movementRequestBody,
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId,
        "Idempotency-Key": `inventory-intelligence-issued-stock-${crypto.randomUUID()}` }
    });
    expect(issueRunResponse.status()).toBe(202);
    const issueRunId = ((await issueRunResponse.json()) as { runId: string }).runId;
    await expect.poll(async () => {
      const response = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${issueRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const issuedResult = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${issueRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(issuedResult.ok()).toBeTruthy();
    const issuedMetrics = ((await issuedResult.json()) as { inventory: { metrics: readonly { code: string; subjectLabel?: string; amount: string | number }[] } }).inventory.metrics;
    expect(Number(issuedMetrics.find(metric => metric.code === "observed-issues-by-product" && metric.subjectLabel === valueProductName)?.amount)).toBe(0.25);

    const reversal = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/operations/reverse`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { operationId: issueResult.operationId, operationalDate: asOfDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-reverse-${crypto.randomUUID()}` }
    });
    expect(reversal.status(), await reversal.text()).toBe(201);
    // The Sales return uses the original posted Inventory issue allocation, never selling price or current replacement cost.
    const returnProductFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || p.display_name
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
       where v.tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
         and (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
       order by v.id limit 1;
    `).trim().split("|");
    expect(returnProductFixture.length).toBe(3);
    const [returnProductId, returnUomId, returnProductName] = returnProductFixture as [string, string, string];
    const returnProfile = await movementPage.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${returnProductId}`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: returnProductId, state: "StockTracked", tracking: "Quantity", valuation: "Perpetual",
        costing: "MovingAverage", negativeStock: "Disallow", defaultWarehouseId: valueWarehouseId, reservationMode: "Advisory" }
    });
    expect(returnProfile.status(), await returnProfile.text()).toBe(200);
    const returnOpening = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: returnProductId, warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: returnUomId, enteredQuantity: 1, operationalDate: asOfDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-return-stock-${crypto.randomUUID()}`, sourceModule: "inventory", sourceDocumentId: crypto.randomUUID(), status: "Available", unitCost: 4, currencyCode: "EGP" }
    });
    expect(returnOpening.status(), await returnOpening.text()).toBe(201);
    const salesFixture = executeDisposableAdminSql(`
      select p.id::text || '|' || u.code from foundation_directory.party p
        join platform.legal_entity le on le.tenant_id=p.tenant_id and le.id='${seededEntityId}'
        join foundation_catalog.uom u on u.tenant_id=p.tenant_id and u.id='${returnUomId}'
      order by p.id limit 1;
    `).trim().split("|");
    expect(salesFixture.length).toBe(2);
    const [partyId, uomCode] = salesFixture as [string, string];
    const salesPost = async (path: string, data: object, expected: number) => {
      const response = await movementPage.request.post(apiUrl(path), {
        headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId }, data
      });
      expect(response.status(), await response.text()).toBe(expected);
      return response;
    };
    const salesRoot = `/api/v1/sales/legal-entities/${seededEntityId}`;
    const orderResponse = await salesPost(`${salesRoot}/orders`, {
      legalEntityId: seededEntityId, partyId, currencyCode: "EGP", orderDate: asOfDate, warehouseId: valueWarehouseId,
      lines: [{ productVariantId: returnProductId, unitOfMeasureId: returnUomId, description: "Inventory source classification",
        quantity: 1, unitPrice: 50, discountAmount: 0, uomCode }]
    }, 201);
    const orderId = await orderResponse.json() as string;
    const salesGet = async (path: string) => {
      const response = await movementPage.request.get(apiUrl(path), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(response.status(), await response.text()).toBe(200);
      return await response.json() as { version: number; lines: { id: string }[] };
    };
    let order = await salesGet(`${salesRoot}/orders/${orderId}`);
    const orderLineId = order.lines[0]!.id;
    await salesPost(`${salesRoot}/orders/${orderId}/confirm`, { version: order.version, idempotencyKey: crypto.randomUUID() }, 200);
    order = await salesGet(`${salesRoot}/orders/${orderId}`);
    await salesPost(`${salesRoot}/orders/${orderId}/fulfill`, { version: order.version, idempotencyKey: crypto.randomUUID(),
      lines: [{ orderLineId, quantity: 1, warehouseId: valueWarehouseId }] }, 200);
    const depletedStockOracle = executeDisposableAdminSql(`
      select (coalesce((select sum(on_hand_base_quantity) from business_inventory.stock_balance where legal_entity_id='${seededEntityId}' and product_variant_id='${returnProductId}'),0)=0 and cs.quantity=0 and cs.carrying_value=0)::text
        from business_inventory.cost_state cs where cs.legal_entity_id='${seededEntityId}' and cs.product_variant_id='${returnProductId}';
    `).trim();
    expect(depletedStockOracle).toBe("true");
    const depletedRunResponse = await movementPage.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: movementRequestBody,
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId,
        "Idempotency-Key": `inventory-intelligence-depleted-issue-${crypto.randomUUID()}` }
    });
    expect(depletedRunResponse.status()).toBe(202);
    const depletedRunId = ((await depletedRunResponse.json()) as { runId: string }).runId;
    await expect.poll(async () => {
      const response = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${depletedRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const depletedResultResponse = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${depletedRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(depletedResultResponse.ok()).toBeTruthy();
    const depletedResult = await depletedResultResponse.json() as { inventory: { metrics: readonly { code: string; subjectLabel?: string; amount: string | number }[] } };
    expect(Number(depletedResult.inventory.metrics.find(metric => metric.code === "observed-issues-by-product" && metric.subjectLabel === returnProductName)?.amount)).toBe(1);
    expect(depletedResult.inventory.metrics.some(metric => metric.code === "days-coverage" && metric.subjectLabel === returnProductName)).toBe(false);
    // Valued Sales return owner-contract acceptance is covered separately; this UX journey proves transfer does not invent return activity.
    const destinationFixture = executeDisposableAdminSql(`
      select id::text || '|' || default_location_id::text from business_inventory.warehouse
       where legal_entity_id='${seededEntityId}' and status='Active' and default_location_id is not null
         and id<>'${valueWarehouseId}' order by id limit 1;
    `).trim().split("|");
    expect(destinationFixture.length).toBe(2);
    const [destinationWarehouseId, destinationLocationId] = destinationFixture as [string, string];
    const transferIdempotencyKey = `inventory-intelligence-transfer-${crypto.randomUUID()}`;
    const transfer = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/transfers`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: valueProductId, sourceWarehouseId: valueWarehouseId, sourceLocationId: valueLocationId,
        destinationWarehouseId, destinationLocationId, enteredUomId: valueUomId, enteredQuantity: 0.25,
        mode: "Instant", idempotencyKey: transferIdempotencyKey, operationalDate: asOfDate, postingDate: asOfDate,
        sourceDocumentId: crypto.randomUUID() }
    });
    expect(transfer.status()).toBe(201);
    const transferId = ((await transfer.json()) as { transferId: string }).transferId;
    const shipped = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/transfers/${transferId}/ship`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId }
    });
    expect(shipped.ok()).toBeTruthy();
    const transferBalances = executeDisposableAdminSql(`
      select (coalesce(sum(on_hand_base_quantity) filter(where warehouse_id='${valueWarehouseId}'),0)=0.75 and
              coalesce(sum(on_hand_base_quantity) filter(where warehouse_id='${destinationWarehouseId}'),0)=0.25)::text
        from business_inventory.stock_balance where legal_entity_id='${seededEntityId}' and product_variant_id='${valueProductId}';
    `).trim();
    expect(transferBalances).toBe("true");
    const transferRunResponse = await movementPage.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: movementRequestBody,
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId,
        "Idempotency-Key": `inventory-intelligence-transfer-stock-${crypto.randomUUID()}` }
    });
    expect(transferRunResponse.status()).toBe(202);
    const transferRunId = ((await transferRunResponse.json()) as { runId: string }).runId;
    await expect.poll(async () => {
      const response = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${transferRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      return response.ok() ? ((await response.json()) as { status: string }).status : `http-${response.status()}`;
    }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Completed");
    const transferredResult = await movementPage.request.get(apiUrl(`/api/v1/analysis/runs/${transferRunId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(transferredResult.ok()).toBeTruthy();
    const transferredMetrics = ((await transferredResult.json()) as { inventory: { metrics: readonly { code: string; subjectLabel?: string; amount: string | number }[] } }).inventory.metrics;
    expect(Number(transferredMetrics.find(metric => metric.code === "observed-issues-by-product" && metric.subjectLabel === valueProductName)?.amount)).toBe(0);
    const returnsInUnit = (metrics: readonly { code: string; unitCode?: string; amount: string | number }[]) =>
      metrics.filter(metric => metric.code === "observed-returns" && metric.unitCode === uomCode).reduce((sum, metric) => sum + Number(metric.amount), 0);
    expect(returnsInUnit(transferredMetrics as typeof issuedMetrics)).toBe(returnsInUnit(issuedMetrics));
    console.log("Inventory Intelligence issue, reversal and transfer classification", issueRunId, transferRunId);
    } finally {
      await movementPage.close();
    }

    const roleId = crypto.randomUUID();
    executeDisposableAdminSql(`DO $$ DECLARE t uuid; m uuid; BEGIN
      SELECT i.tenant_id,ms.id INTO t,m FROM platform.identity i
      JOIN platform.membership ms ON ms.tenant_id=i.tenant_id AND ms.identity_id=i.id
      WHERE lower(i.email)='staff-027@atlas.com' AND ms.status='Active' LIMIT 1;
      IF t IS NULL OR m IS NULL THEN RAISE EXCEPTION 'Inventory Intelligence scoped acceptance identity missing'; END IF;
      INSERT INTO platform.role(id,tenant_id,code,name,is_system_template,is_active,version)
        VALUES('${roleId}',t,'inventory-intelligence-access-${roleId.slice(0,8)}','Inventory Intelligence acceptance access',false,true,1);
      INSERT INTO platform.role_permission(tenant_id,role_id,permission_code)
        SELECT t,'${roleId}',permission FROM unnest(ARRAY[
          'inventory.stock.read','analysis.inventory-intelligence.history.read','analysis.inventory-intelligence.run.read_own',
          'analysis.inventory-intelligence.run.create',
          'analysis.inventory-intelligence.result.read','analysis.inventory-intelligence.evidence.read',
          'analysis.inventory-intelligence.recommendation.read','analysis.inventory-intelligence.recommendation.review',
          'analysis.inventory-intelligence.run.cancel','sales.order.read','manufacturing.production.read',
          'manufacturing.material.read','purchasing.po.read'
        ]) AS permissions(permission);
      INSERT INTO platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
        VALUES(t,m,'${roleId}','LegalEntity','${seededEntityId}');
    END $$;`);
    const scopedPage = await page.context().browser()?.newPage();
    expect(scopedPage, "A separate browser page is required for scoped actor acceptance").toBeDefined();
    try {
      await loginAs(scopedPage!, "ar", "staff-027@atlas.com");
      const scopedResultUrl = `/api/v1/analysis/runs/${entityScopeValueRunId}/result`;
      const visibleResult = await scopedPage!.request.get(apiUrl(scopedResultUrl), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleResult.status()).toBe(200);
      const restrictedResult = await visibleResult.json() as { inventory?: { includeFinancialValues: boolean; metrics: readonly { code: string }[]; projections?: { summary: { carryingValueByCurrency: readonly unknown[]; nonmovingCarryingValueByCurrency: readonly unknown[] }; productValues: readonly unknown[]; categoryValues: readonly unknown[]; movement: readonly { carryingValue: string | number | null; currencyCode: string | null }[] } } };
      expect(restrictedResult.inventory?.includeFinancialValues).toBe(false);
      expect(restrictedResult.inventory?.metrics.some(metric => metric.code.includes("carrying-value") || metric.code === "observed-value-share")).toBe(false);
      expect(restrictedResult.inventory?.projections?.summary.carryingValueByCurrency).toHaveLength(0);
      expect(restrictedResult.inventory?.projections?.summary.nonmovingCarryingValueByCurrency).toHaveLength(0);
      expect(restrictedResult.inventory?.projections?.productValues).toHaveLength(0);
      expect(restrictedResult.inventory?.projections?.categoryValues).toHaveLength(0);
      expect(restrictedResult.inventory?.projections?.movement.every(row => row.carryingValue === null && row.currencyCode === null)).toBe(true);
      const restrictedRun = await scopedPage!.request.get(apiUrl(`/api/v1/analysis/runs/${entityScopeValueRunId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(restrictedRun.status()).toBe(200);
      expect(((await restrictedRun.json()) as { includeFinancialValues: boolean }).includeFinancialValues).toBe(false);
      const visibleEvidence = await scopedPage!.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/evidence?pageSize=10`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleEvidence.status()).toBe(200);
      const visibleRecommendations = await scopedPage!.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleRecommendations.status()).toBe(200);

      const scopedCsrf = await scopedPage!.request.get(apiUrl("/api/v1/auth/csrf"));
      const scopedCsrfToken = ((await scopedCsrf.json()) as { token: string }).token;
      await scopedPage!.goto(`/inventory/analysis?runId=${entityScopeValueRunId}`);
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
      await captureAcceptanceScreenshot(scopedPage!, testInfo, "ar-financial-restricted.png", true);
      const failedSubmission = scopedPage!.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
      await scopedPage!.getByTestId("inventory-analysis-run").click();
      const failedRefreshResponse = await failedSubmission;
      expect(failedRefreshResponse.status()).toBe(202);
      const failedRefresh = await failedRefreshResponse.json() as { runId: string };
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
      const salesPermissionRevokedAt = executeDisposableAdminSql(`
        with removed as (delete from platform.role_permission where role_id='${roleId}' and permission_code='sales.order.read' returning 1)
        select clock_timestamp()::text from removed;
      `).trim();
      expect(salesPermissionRevokedAt).toBeTruthy();
      await expect.poll(async () => {
        const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${failedRefresh.runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
        if (!response.ok()) return `http-${response.status()}`;
        const state = await response.json() as { status: string; failureCode?: string | null };
        return `${state.status}|${state.failureCode ?? ""}`;
      }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toMatch(/^(Completed\||Failed\|analysis\.authorization_revoked)$/);
      const revokedRefreshStatus = await page.request.get(apiUrl(`/api/v1/analysis/runs/${failedRefresh.runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      const revokedRefreshRun = await revokedRefreshStatus.json() as { status: string; failureCode?: string | null };
      if (revokedRefreshRun.status === "Completed") {
        const partialRefreshResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${failedRefresh.runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
        expect(partialRefreshResponse.status()).toBe(200);
        const partialRefresh = await partialRefreshResponse.json() as { sourceMetadata?: readonly { sourceId: string; startedAtUtc: string }[]; inventory?: { unavailableSources: readonly string[] } };
        const salesSnapshot = partialRefresh.sourceMetadata?.find(source => source.sourceId === "sales.confirmed-demand");
        if (salesSnapshot) {
          expect(Date.parse(salesSnapshot.startedAtUtc), "A Sales snapshot may be published only when it began before permission revocation").toBeLessThanOrEqual(Date.parse(salesPermissionRevokedAt));
        } else {
          expect(partialRefresh.inventory?.unavailableSources).toContain("sales.confirmed-demand");
        }
      } else {
        expect(revokedRefreshRun.failureCode).toBe("analysis.authorization_revoked");
      }
      const revokedOwnerResult = await scopedPage!.request.get(apiUrl(scopedResultUrl), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(revokedOwnerResult.status()).toBe(403);
      const sourceDependentRecommendation = recommendations.find(recommendation => recommendation.ruleCode === "shortage.review");
      expect(sourceDependentRecommendation, "A saved Sales-supported shortage recommendation is required for source-review revocation proof").toBeDefined();
      const revokedSourceReview = await scopedPage!.request.post(apiUrl(`/api/v1/analysis/recommendations/${sourceDependentRecommendation!.id}/review`), {
        headers: { "X-CSRF-TOKEN": scopedCsrfToken, "X-Legal-Entity-Id": seededEntityId },
        data: { decision: "Accepted", note: "Sales source permission revocation", expectedVersion: sourceDependentRecommendation!.version }
      });
      expect(revokedSourceReview.status()).toBe(403);
      await scopedPage!.reload();
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toHaveCount(0, { timeout: 20_000 });
      executeDisposableAdminSql(`INSERT INTO platform.role_permission(tenant_id,role_id,permission_code) SELECT tenant_id,'${roleId}','sales.order.read' FROM platform.role WHERE id='${roleId}' ON CONFLICT DO NOTHING;`);
      // Permission changes take effect with a fresh authenticated session; reload alone retains the revoked session snapshot.
      await loginAs(scopedPage!, "ar", "staff-027@atlas.com");
      await scopedPage!.goto(`/inventory/analysis?runId=${entityScopeValueRunId}`);
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 20_000 });
      const preservedPriorResult = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(preservedPriorResult.status()).toBe(200);
      expect(((await preservedPriorResult.json()) as { runId: string }).runId).toBe(runId);
      console.log("Inventory Intelligence source revocation denied saved Sales-supported review and removed unauthorized cached result", runId, failedRefresh.runId, revokedRefreshRun.status);

      await page.goto(`/inventory/analysis?runId=${runId}`);
      await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 20_000 });
      const existingInventoryLifecycle = executeDisposableAdminSql(`
        select count(*) from platform.module_instance
         where tenant_id=(select tenant_id from platform.legal_entity where id='${seededEntityId}')
           and module_id='inventory' and ((scope_type='legal_entity' and scope_id='${seededEntityId}') or scope_type='tenant');
      `).trim();
      expect(existingInventoryLifecycle, "Development seed relies on the core Inventory default and must not have an existing override for this isolated lifecycle scenario").toBe("0");
      const inventoryLifecycleTenantId = executeDisposableAdminSql(`select tenant_id::text from platform.legal_entity where id='${seededEntityId}'`).trim();
      const inventoryLifecycleId = executeDisposableAdminSql(`
        insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,read_only_at)
        values(gen_random_uuid(),'${inventoryLifecycleTenantId}','inventory','tenant',null,'Active','acceptance',null)
        returning id::text;
      `).trim();
      const workerFailedSubmission = page.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
      await page.getByTestId("inventory-analysis-run").click();
      const workerFailedResponse = await workerFailedSubmission;
      expect(workerFailedResponse.status()).toBe(202);
      executeDisposableAdminSql(`update platform.module_instance set status='ReadOnly',read_only_at=now(),version=version+1 where id='${inventoryLifecycleId}' and tenant_id='${inventoryLifecycleTenantId}';`);
      const workerFailedRun = await workerFailedResponse.json() as { runId: string };
      try {
        await expect.poll(async () => {
          const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${workerFailedRun.runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
          if (!response.ok()) return `http-${response.status()}`;
          const state = await response.json() as { status: string; failureCode?: string | null };
          return `${state.status}|${state.failureCode ?? ""}`;
        }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Failed|analysis.inventory_source_unavailable");
      } finally {
        executeDisposableAdminSql(`delete from platform.module_instance where id='${inventoryLifecycleId}' and tenant_id='${inventoryLifecycleTenantId}';`);
      }
      await page.reload();
      await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 20_000 });
      const retainedAfterFailure = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(retainedAfterFailure.status()).toBe(200);
      expect(((await retainedAfterFailure.json()) as { runId: string }).runId).toBe(runId);
      await captureAcceptanceScreenshot(page, testInfo, "ar-refresh-failed-preserved.png", true);
      console.log("Inventory Intelligence failed source-lifecycle refresh preserved prior published result", runId, "failed", workerFailedRun.runId);

      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}';`);
      for (const resource of [scopedResultUrl, `/api/v1/analysis/runs/${runId}/evidence?pageSize=10`, `/api/v1/analysis/runs/${runId}/recommendations`]) {
        const denied = await scopedPage!.request.get(apiUrl(resource), { headers: { "X-Legal-Entity-Id": seededEntityId } });
        expect(denied.status(), `Revoked Inventory Intelligence access must deny ${resource}`).toBe(403);
      }
      const foreignEntity = "bbdcc188-1acc-805e-8721-f43308540a4d";
      const crossScope = await scopedPage!.request.get(apiUrl(scopedResultUrl), { headers: { "X-Legal-Entity-Id": foreignEntity } });
      expect(crossScope.status()).toBe(403);
      const revokedScopeCsrfResponse = await scopedPage!.request.get(apiUrl("/api/v1/auth/csrf"));
      expect(revokedScopeCsrfResponse.ok()).toBeTruthy();
      const revokedScopeCsrfToken = ((await revokedScopeCsrfResponse.json()) as { token: string }).token;
      const deniedReview = await scopedPage!.request.post(apiUrl(`/api/v1/analysis/recommendations/${recommendations[0]!.id}/review`), {
        headers: { "X-CSRF-TOKEN": revokedScopeCsrfToken, "X-Legal-Entity-Id": seededEntityId },
        data: { decision: "Accepted", note: "permission revocation acceptance", expectedVersion: recommendations[0]!.version }
      });
      expect(deniedReview.status()).toBe(403);
      console.log("Inventory Intelligence result/evidence/recommendation access revoked and cross-entity scope denied for run", runId);
    } finally {
      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}'; DELETE FROM platform.role_permission WHERE role_id='${roleId}'; DELETE FROM platform.role WHERE id='${roleId}';`);
      await scopedPage?.close();
    }
  });
});
