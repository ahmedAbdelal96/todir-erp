import { expect, test, type Page } from "@playwright/test";
import * as fs from "node:fs";
import * as path from "node:path";

const password = process.env["SEED_DEFAULT_PASSWORD"];
if (!password) {
  throw new Error("SEED_DEFAULT_PASSWORD is required for the inventory real-stack acceptance suite.");
}

const screenshotDirectory = path.resolve(process.cwd(), "../artifacts/inventory-implementation-20261208/screenshots");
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
    await page.getByRole("button", { name: "Switch to Arabic", exact: true }).click();
    await expect(arabicInventoryHeading).toBeVisible();
  }
}

async function login(page: Page): Promise<void> {
  await loginAs(page);
}

async function capture(page: Page, name: string, fullPage = true): Promise<void> {
  await page.screenshot({ path: path.join(screenshotDirectory, name), fullPage });
}

test.describe("Inventory operational excellence real stack", () => {
  test("populated overview and authoritative operational workspaces", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);

    await expect(page.getByText("أصناف برصيد فعلي", { exact: true })).toBeVisible();
    await expect(page.getByText("أصناف بها حجوزات", { exact: true })).toBeVisible();
    await expect(page.getByText("تحويلات في الطريق", { exact: true })).toBeVisible();
    await expect(page.getByRole("table", { name: "أرصدة المخزون" })).toBeVisible();
    await expect.poll(async () => await page.getByRole("row").count(), { timeout: 15_000 }).toBeGreaterThan(1);
    await capture(page, "01-overview-ar.png");

    await page.getByRole("tab", { name: "أرصدة المخزون", exact: true }).click();
    await expect(page.getByRole("table", { name: "أرصدة المخزون" })).toBeVisible();
    await expect.poll(async () => await page.getByRole("row").count(), { timeout: 15_000 }).toBeGreaterThan(1);
    await capture(page, "02-balances-ar.png");

    await page.getByRole("tab", { name: "محدد مواقع الأصناف", exact: true }).click();
    await expect(page.getByText("محدد مواقع الأصناف", { exact: true }).first()).toBeVisible();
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

    await page.getByRole("button", { name: "التبديل إلى الإنجليزية", exact: true }).click();
    await expect(page.getByRole("link", { name: "Inventory", exact: true })).toBeVisible();
    await expect(page.getByRole("link", { name: "المخزون المستودعي", exact: true })).toHaveCount(0);
    await capture(page, "07-overview-mobile-en.png");
  });

  test("commits an instant transfer through the real browser workflow", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/transfers");
    await expect(page.getByText("التحويلات بين المستودعات والمواقع", { exact: true }).first()).toBeVisible();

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

    await page.getByRole("button", { name: /إنشاء تحويل متعدد الأصناف/ }).click();
    const documentDialog = page.getByRole("dialog");
    await expect(documentDialog).toBeVisible();
    await documentDialog.getByRole("combobox", { name: "المستودع المصدر", exact: true }).selectOption({ label: "MAIN - المخزن الرئيسي" });
    await documentDialog.getByRole("combobox", { name: "المستودع المستلم (الوجهة)", exact: true }).selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });

    for (const lineNumber of [1, 2]) {
      const product = documentDialog.getByRole("combobox", { name: new RegExp(`السطر ${lineNumber}`) });
      await product.fill("EG-2-0001");
      await expect(page.getByRole("option").filter({ hasText: "EG-2-0001" }).first()).toBeVisible({ timeout: 15_000 });
      await page.getByRole("option").filter({ hasText: "EG-2-0001" }).first().click();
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
    expect((await shipResponse).status()).toBe(200);
    await expect(documentDialog).toBeHidden();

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

    await page.reload();
    await expect.poll(async () => await transferRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
    await expect(transferRows.nth(0)).toContainText("مستلم جزئياً");
    await expect(transferRows.nth(1)).toContainText("تم الشحن وفي الطريق");
    await capture(page, "12-transfer-multi-line-partial-ar.png", false);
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
    const createdCount = await (await createCountResponse).json() as { number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);
    await expect(createDialog).toBeHidden();

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("إدخال نتائج الجرد", { exact: true })).toBeVisible();
    const quantityInputs = detailDialog.locator('input[type="number"]');
    await expect(quantityInputs.first()).toBeVisible();
    await quantityInputs.first().fill("0");
    const batchEntryResponse = page.waitForResponse(response => response.url().includes("/entries") && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true }).click();
    expect((await batchEntryResponse).status()).toBe(200);
    await expect(detailDialog.getByRole("button", { name: "حفظ الكميات المدخلة", exact: true })).toBeEnabled();
    await detailDialog.getByRole("button", { name: "إغلاق", exact: true }).click();

    await page.reload();
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();
    const refreshedCountRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await refreshedCountRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();
    const reopened = page.getByRole("dialog");
    await expect(reopened.locator('input[type="number"]').first()).toHaveValue("0");
    await capture(page, "08-count-inline-batch-ar.png", false);
  });

  test("creates a populated location-scoped count and persists its inline entry", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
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
    const createdCount = await (await createCountResponse).json() as { number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);
    await expect(createDialog).toBeHidden();

    const countRow = page.getByRole("row").filter({ hasText: createdCount.number });
    await expect(countRow).toBeVisible({ timeout: 15_000 });
    await expect(countRow).toContainText("موقع افتراضي");
    await countRow.getByRole("button", { name: "إدخال نتائج العد", exact: true }).click();

    const detailDialog = page.getByRole("dialog");
    await expect(detailDialog.getByText("إدخال نتائج الجرد", { exact: true })).toBeVisible();
    const quantityInputs = detailDialog.locator('input[type="number"]');
    await expect(quantityInputs).toHaveCount(1);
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
    await expect(page.getByRole("dialog").locator('input[type="number"]')).toHaveValue("0");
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
    await expect(detailDialog.getByRole("columnheader", { name: "الكمية الدفترية", exact: true })).toHaveCount(0);
    await expect(detailDialog.getByRole("columnheader", { name: "الفرق", exact: true })).toHaveCount(0);
    await capture(page, "10-count-blind-ar.png", false);
  });

  test("completes blind count approval and posting with an independent approver", async ({ page, browser }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await login(page);
    await page.goto("/inventory/counts");
    await expect(page.getByText("جلسات الجرد الفعلي للمستودع", { exact: true })).toBeVisible();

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
    const submitResponse = page.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/submit`) && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "إرسال الجرد للمراجعة", exact: true }).click();
    expect((await submitResponse).status()).toBe(200);
    await expect(detailDialog.getByRole("status")).toContainText("هذا الجرد يحتاج إلى اعتماد مستقل قبل الترحيل.");

    // The creator cannot approve their own blind count. Prove the separation
    // rule at the real API boundary before using the independent approver.
    const selfApprovalResponse = page.waitForResponse(response => response.url().endsWith(`/counts/${createdCount.id}/approve`) && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "اعتماد الجرد", exact: true }).click();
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

    await page.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createDialog = page.getByRole("dialog");
    await createDialog.getByRole("combobox").first().selectOption({ label: "CAIRO-DC - مركز توزيع القاهرة" });
    const createCountResponse = page.waitForResponse(response => /\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts$/.test(response.url()) && response.request().method() === "POST");
    await createDialog.getByRole("button", { name: /بدء جلسة جرد جديدة/ }).click();
    const createdCount = await (await createCountResponse).json() as { number: string; lines: number };
    expect(createdCount.lines).toBeGreaterThan(0);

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
    await scanInput.fill("EG-2-0001");
    await detailDialog.getByRole("button", { name: "تطبيق المسح", exact: true }).click();
    await expect.poll(() => intercepted).toBe(true);

    const replayResponse = page.waitForResponse(response => response.url().includes("/scan") && response.request().method() === "POST");
    await detailDialog.getByRole("button", { name: "تطبيق المسح", exact: true }).click();
    const replay = await replayResponse;
    const replayBodyText = await replay.text();
    expect(replay.status(), `${replay.url()} ${replayBodyText}`).toBe(200);
    const replayBody = JSON.parse(replayBodyText) as { summary: { countedLines: number; lines: number } };
    expect(replayBody.summary.lines).toBe(createdCount.lines);
    expect(replayBody.summary.countedLines).toBe(1);
    await expect(scanInput).toHaveValue("");
    await page.unroute(/\/api\/v1\/inventory\/legal-entities\/[^/]+\/counts\/[^/]+\/scan$/);
  });
});
