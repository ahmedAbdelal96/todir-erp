import { expect, test, type Page } from "@playwright/test";
import * as fs from "node:fs";
import * as path from "node:path";

const password = process.env["SEED_DEFAULT_PASSWORD"];
if (!password) {
  throw new Error("SEED_DEFAULT_PASSWORD is required for the inventory real-stack acceptance suite.");
}

const screenshotDirectory = path.resolve(process.env["INVENTORY_ACCEPTANCE_SCREENSHOTS"]
  ?? path.resolve(process.cwd(), "../artifacts/inventory-implementation-20261208/screenshots"));
fs.mkdirSync(screenshotDirectory, { recursive: true });

async function loginAs(page: Page, email = "admin@atlas.com"): Promise<void> {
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
  await expect(arabicInventoryHeading.or(englishInventoryHeading)).toBeVisible();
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

test.describe("Inventory operational excellence real stack", () => {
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

    await page.getByRole("button", { name: /استلام مخزني/ }).first().click();
    await expect(page.getByRole("heading", { name: "استلام مخزني جديد", exact: true })).toBeVisible();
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
    await receiveDialog.getByLabel(/الكمية المستلمة/).fill("0.25");
    const receiveResponse = page.waitForResponse(response => response.url().includes("/receipts") && response.request().method() === "POST");
    await receiveDialog.getByRole("button", { name: "استلام التحويل", exact: true }).click();
    expect((await receiveResponse).status()).toBe(200);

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
    expect((destinationAfter.Available ?? 0) - (destinationBefore.Available ?? 0)).toBe(0.25);

    await page.reload();
    await expect.poll(async () => await transferRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
    await expect(transferRows.nth(0)).toContainText("مستلم جزئياً");
    await expect(transferRows.nth(1)).toContainText("تم الشحن وفي الطريق");
    await capture(page, "12-transfer-multi-line-partial-ar.png", false);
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
    expect(retriedBody.idempotencyKey).toBe(firstRequest?.idempotencyKey);
    const retriedCreate = await retryResponse;
    expect(retriedCreate.status()).toBe(201);
    const retriedDocument = await retriedCreate.json() as { id: string; lines: readonly unknown[] };
    expect(retriedDocument.id).toBe(firstCreate?.id);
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
    await createDialog.getByRole("combobox").first().selectOption({ label: "MAIN - المخزن الرئيسي" });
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
    await scanInput.fill(lotNumber);
    await detailDialog.getByRole("button", { name: "تطبيق المسح", exact: true }).click();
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
    const balancesRoute = /\/api\/v1\/inventory\/legal-entities\/[^/]+\/balances(?:\?.*)?$/;
    let failedRequests = 0;
    await page.route(balancesRoute, async route => {
      failedRequests += 1;
      await route.fulfill({ status: 503, contentType: "application/json", body: JSON.stringify({ code: "service_unavailable" }) });
    });

    await page.goto("/inventory?view=stock");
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
});
