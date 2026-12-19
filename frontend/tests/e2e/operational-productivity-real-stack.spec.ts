import { expect, request, test } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";
import { createHmac } from "node:crypto";

const baseURL = process.env.PLAYWRIGHT_BASE_URL ?? "http://127.0.0.1:5173";
const password = process.env.ERP_DEV_PASSWORD ?? process.env.SEED_DEFAULT_PASSWORD;
if (!password) throw new Error("ERP_DEV_PASSWORD or SEED_DEFAULT_PASSWORD is required for real-stack acceptance.");
const artifacts = path.resolve(process.cwd(), "../artifacts/test-results/eoe-p4");
let originalLanguage: "ar" | "en" | undefined;

test.afterEach(async ({ page }) => {
  if (!originalLanguage || originalLanguage === "ar") return;
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`).catch(() => undefined);
  if (!csrf?.ok()) return;
  const token = ((await csrf.json()) as { token: string }).token;
  await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: originalLanguage },
    headers: { "X-CSRF-TOKEN": token }
  }).catch(() => undefined);
});

test("authorized Arabic business-record search opens a real Directory record with bounded owner requests", async ({ page }) => {
  test.setTimeout(90_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.context().clearCookies();

  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const loginToken = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": loginToken }
  });
  expect(login.ok()).toBeTruthy();
  const preferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (preferences.ok()) {
    const value = await preferences.json() as { language?: "ar" | "en" };
    originalLanguage = value.language;
  }
  const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(preferenceCsrf.ok()).toBeTruthy();
  const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
  const setArabic = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": preferenceToken }
  });
  expect(setArabic.ok()).toBeTruthy();

  const partiesResponse = await page.request.get(`${baseURL}/api/v1/directory/parties?page=1&pageSize=5`);
  expect(partiesResponse.ok()).toBeTruthy();
  const parties = (await partiesResponse.json()) as { items: Array<{ id: string; displayName: string; nameAr?: string | null }> };
  const party = parties.items.find((item) => item.id && item.displayName?.trim());
  expect(party, "canonical Development should have a real Directory party").toBeTruthy();
  const searchTerm = party!.nameAr?.trim() || party!.displayName.trim();
  expect(searchTerm.length).toBeGreaterThan(1);
  const partyDetailResponse = await page.request.get(`${baseURL}/api/v1/directory/parties/${encodeURIComponent(party!.id)}`);
  expect(partyDetailResponse.ok()).toBeTruthy();
  const partyDetail = await partyDetailResponse.json() as { nameEn?: string | null; legalName?: string | null; tradeName?: string | null };
  const englishPartyName = partyDetail.nameEn?.trim() || partyDetail.legalName?.trim() || partyDetail.tradeName?.trim();
  expect(englishPartyName, "the selected Directory party should have an owner-provided English name").toBeTruthy();
  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context?: { legalEntities?: Array<{ id: string }> } };
  const activeEntityId = session.context?.legalEntities?.[0]?.id;
  expect(activeEntityId).toBeTruthy();
  const accessResponse = await page.request.get(`${baseURL}/api/v1/authorization/effective-access?legalEntityId=${encodeURIComponent(activeEntityId!)}`);
  expect(accessResponse.ok()).toBeTruthy();
  const access = await accessResponse.json() as { isSuper?: boolean; permissions?: string[]; entitledModules?: string[]; moduleStatuses?: Record<string, string> };
  const supplierInvoiceListResponse = await page.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices?legalEntityId=${encodeURIComponent(activeEntityId!)}&search=${encodeURIComponent(searchTerm)}&page=1&pageSize=5`);
  expect(supplierInvoiceListResponse.ok()).toBeTruthy();
  const supplierInvoiceList = await supplierInvoiceListResponse.json() as { items: Array<{ id: string; documentNumber?: string | null }> };
  const relatedInvoiceCandidate = (await Promise.all(supplierInvoiceList.items.map(async (candidate) => {
    const response = await page.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices/${encodeURIComponent(candidate.id)}/detail?legalEntityId=${encodeURIComponent(activeEntityId!)}`);
    if (!response.ok()) return undefined;
    const detail = await response.json() as { relatedDocuments?: Array<{ id: string; documentNumber: string }> };
    return detail.relatedDocuments?.length ? { id: candidate.id, number: candidate.documentNumber, relatedDocuments: detail.relatedDocuments } : undefined;
  }))).find((candidate) => candidate !== undefined);
  expect(relatedInvoiceCandidate, "canonical Development search should include a supplier document with an owner-provided related document").toBeTruthy();

  const apiCalls: Array<{ path: string; startedAt: number; durationMs?: number; status?: number; returnedCount?: number; dbCommands?: number; ownerErrorCode?: string; ownerErrorTitle?: string }> = [];
  const resourceRequests: Array<{ path: string; resourceType: string; startedAt: number; durationMs?: number; status?: number; transferBytes?: number }> = [];
  const pending = new Map<string, Array<{ call: typeof apiCalls[number]; startedAt: number }>>();
  page.on("request", (request) => {
    const url = new URL(request.url());
    resourceRequests.push({ path: url.pathname, resourceType: request.resourceType(), startedAt: Date.now() });
    if (url.pathname.startsWith("/api/v1/") && ["directory/parties", "catalog/products", "invoicing/customer-invoices", "invoicing/supplier-invoices", "sales/legal-entities", "purchasing/legal-entities"].some((part) => url.pathname.includes(part))) {
      const startedAt = Date.now();
      const call = { path: `${url.pathname}${url.search}`, startedAt };
      apiCalls.push(call);
      const queued = pending.get(request.url()) ?? [];
      queued.push({ call, startedAt });
      pending.set(request.url(), queued);
    }
  });
  page.on("response", async (response) => {
    const url = response.url();
    const matchingResource = [...resourceRequests].reverse().find((entry) => entry.path === new URL(url).pathname && entry.status === undefined);
    if (matchingResource) {
      matchingResource.durationMs = Date.now() - matchingResource.startedAt;
      matchingResource.status = response.status();
      const transferSize = Number(response.headers()["content-length"]);
      if (Number.isFinite(transferSize) && transferSize >= 0) matchingResource.transferBytes = transferSize;
    }
    const queued = pending.get(url);
    const requestMeasure = queued?.shift();
    if (!requestMeasure) return;
    const { call, startedAt } = requestMeasure;
    {
      call.durationMs = Date.now() - startedAt;
      call.status = response.status();
      const dbCommands = Number(response.headers()["x-todir-db-commands"]);
      if (Number.isFinite(dbCommands)) call.dbCommands = dbCommands;
      try {
        const body = await response.json() as { items?: unknown[]; code?: unknown; errorCode?: unknown; title?: unknown };
        call.returnedCount = Array.isArray(body.items) ? body.items.length : 0;
        const errorCode = typeof body.code === "string" ? body.code : typeof body.errorCode === "string" ? body.errorCode : undefined;
        if (errorCode) call.ownerErrorCode = errorCode;
        if (typeof body.title === "string") call.ownerErrorTitle = body.title;
      } catch { /* Preserve status and latency when an owner error has no JSON body. */ }
    }
    if (!queued?.length) pending.delete(url);
  });

  await page.addInitScript(() => localStorage.setItem("todir.ui.language", "ar"));
  await page.goto(baseURL);
  await expect(page.getByRole("button", { name: "التبديل إلى الإنجليزية" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("lang", "ar");
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByRole("button", { name: "البحث السريع والأوامر" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText("لوحة الأوامر والتنقل السريع")).toBeVisible();
  const search = dialog.getByRole("combobox");
  const searchStart = Date.now();
  await search.fill(searchTerm);
  const recordOption = dialog.getByRole("option").filter({ hasText: party!.displayName }).first();
  await expect(recordOption).toBeVisible({ timeout: 15_000 });
  const searchReadyMs = Date.now() - searchStart;
  const matchedSearchCalls = apiCalls.filter((call) => call.path.includes("search=") && call.path.includes("pageSize=5"));
  expect(matchedSearchCalls.some((call) => call.path.includes("/directory/parties"))).toBeTruthy();
  expect(matchedSearchCalls.length).toBeLessThanOrEqual(6);
  const salesSearchGrant = access.permissions?.includes("sales.order.read") === true || access.permissions?.includes("sales.*") === true;
  expect(matchedSearchCalls.some((call) => call.path.includes("/sales/"))).toBe(salesSearchGrant);
  const ownerFailures = matchedSearchCalls.filter((call) => call.status !== 200);
  expect(ownerFailures.every((call) => call.status === 403), JSON.stringify(ownerFailures)).toBeTruthy();
  if (ownerFailures.length) {
    await expect(dialog.getByRole("status").filter({ hasText: "تعذر البحث في بعض السجلات الآن." })).toBeVisible();
  }

  const repeatedArabicSearchReadinessMs: number[] = [];
  for (let sample = 0; sample < 8; sample += 1) {
    await search.fill("");
    await expect(dialog.getByRole("option").filter({ hasText: party!.displayName })).toHaveCount(0);
    const sampleStart = Date.now();
    await search.fill(searchTerm);
    await expect(dialog.getByRole("option").filter({ hasText: party!.displayName }).first()).toBeVisible({ timeout: 10_000 });
    repeatedArabicSearchReadinessMs.push(Date.now() - sampleStart);
  }
  const orderedSearchSamples = [...repeatedArabicSearchReadinessMs].sort((left, right) => left - right);
  const searchP50Ms = orderedSearchSamples[Math.floor(orderedSearchSamples.length * 0.5)]!;
  const searchP95Ms = orderedSearchSamples[Math.ceil(orderedSearchSamples.length * 0.95) - 1]!;
  expect(searchP95Ms, "8 repeated user-visible command searches should return results within the 1-second P4 target").toBeLessThanOrEqual(1_000);

  const routeStart = Date.now();
  await search.press("Enter");
  await expect(page).toHaveURL(new RegExp(`/directory/${party!.id}$`));
  await expect(page.getByRole("heading", { name: party!.displayName })).toBeVisible();
  const routeReadyMs = Date.now() - routeStart;
  await page.screenshot({ path: path.join(artifacts, "record-search-directory-ar.png"), fullPage: true });

  await page.getByRole("button", { name: "العودة للقائمة" }).click();
  const partySearch = page.getByRole("textbox", { name: "البحث في الأطراف والعملاء والموردين" });
  await expect(partySearch).toBeVisible();
  await partySearch.fill(searchTerm);
  await expect(page.getByText(party!.displayName, { exact: true }).first()).toBeVisible();
  const filterName = "قبول P4 مورد 100";
  await page.getByRole("textbox", { name: "اسم عامل التصفية" }).fill(filterName);
  await page.getByRole("button", { name: "حفظ عامل التصفية" }).click();
  await expect(page.getByRole("option", { name: filterName })).toHaveCount(1);
  await page.reload();
  await expect(page.getByRole("option", { name: filterName })).toHaveCount(1);
  const savedFilterSelect = page.getByLabel("عوامل التصفية المحفوظة");
  await savedFilterSelect.selectOption({ label: filterName });
  await expect(partySearch).toHaveValue(searchTerm);
  const renamedFilter = `${filterName} محدث`;
  await page.getByRole("textbox", { name: "اسم عامل التصفية" }).fill(renamedFilter);
  await page.getByRole("button", { name: "إعادة التسمية والتحديث" }).click();
  await expect(page.getByRole("option", { name: renamedFilter })).toHaveCount(1);
  await page.getByRole("button", { name: "إعادة ضبط عوامل التصفية" }).click();
  await expect(partySearch).toHaveValue("");
  await savedFilterSelect.selectOption({ label: renamedFilter });
  await page.getByRole("button", { name: "حذف عامل التصفية" }).click();
  await expect(page.getByRole("option", { name: renamedFilter })).toHaveCount(0);

  await page.getByRole("button", { name: "البحث السريع والأوامر" }).click();
  const invoiceSearch = page.getByRole("dialog").getByRole("combobox");
  await invoiceSearch.fill(searchTerm);
  const supplierInvoiceResult = page.getByRole("dialog").getByRole("option").filter({ hasText: "فاتورة مشتريات" }).filter({ hasText: relatedInvoiceCandidate!.number! }).first();
  await expect(supplierInvoiceResult).toBeVisible({ timeout: 15_000 });
  const invoiceRouteStart = Date.now();
  await supplierInvoiceResult.click();
  await expect(page).toHaveURL(/\/invoicing\/supplier-invoices\/[0-9a-f-]+$/i);
  await expect(page.getByRole("button", { name: "معاينة المستند للطباعة" })).toBeVisible();
  const invoiceRouteReadyMs = Date.now() - invoiceRouteStart;
  const supplierInvoiceId = new URL(page.url()).pathname.split("/").at(-1)!;
  const invoiceDetailResponse = await page.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices/${encodeURIComponent(supplierInvoiceId)}/detail?legalEntityId=${encodeURIComponent(activeEntityId!)}`);
  expect(invoiceDetailResponse.ok()).toBeTruthy();
  const invoiceDetail = await invoiceDetailResponse.json() as { relatedDocuments?: Array<{ id: string; documentNumber: string; relationship: string }> };
  expect(invoiceDetail.relatedDocuments?.length ?? 0).toBeGreaterThan(0);
  const relatedInvoice = invoiceDetail.relatedDocuments![0]!;
  const reverseDetailResponse = await page.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices/${encodeURIComponent(relatedInvoice.id)}/detail?legalEntityId=${encodeURIComponent(activeEntityId!)}`);
  expect(reverseDetailResponse.ok()).toBeTruthy();
  const reverseDetail = await reverseDetailResponse.json() as { relatedDocuments?: Array<{ id: string; relationship: string; lifecycle: string }> };
  expect(reverseDetail.relatedDocuments?.some((document) => document.id === supplierInvoiceId && document.relationship === relatedInvoice.relationship)).toBeTruthy();
  const relatedInvoiceButton = page.getByRole("button", { name: relatedInvoice.documentNumber, exact: true }).last();
  await expect(relatedInvoiceButton).toBeVisible();
  await expect(page.getByText("نهائي", { exact: true }).last()).toBeVisible();
  expect(await page.locator("body").innerText()).not.toContain("Credits");
  await page.getByRole("heading", { name: "سجل الإشعارات المرتبطة والتصحيحات" }).scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(artifacts, "supplier-related-records-ar.png") });
  const warmInvoiceRouteStart = Date.now();
  await relatedInvoiceButton.click();
  await expect(page).toHaveURL(new RegExp(`/invoicing/supplier-invoices/${relatedInvoice.id}$`));
  await expect(page.getByRole("heading", { name: relatedInvoice.documentNumber })).toBeVisible();
  const warmInvoiceRouteReadyMs = Date.now() - warmInvoiceRouteStart;
  await page.goBack();
  await expect(page).toHaveURL(new RegExp(`/invoicing/supplier-invoices/${supplierInvoiceId}$`));
  await page.getByRole("button", { name: "معاينة المستند للطباعة" }).click();
  const printDialog = page.getByRole("dialog");
  await expect(printDialog.getByRole("heading").first()).toBeVisible();
  await expect(page.locator("#invoice-printable-area")).toBeVisible();
  const invoiceNumber = (await page.locator("#invoice-printable-area").locator("bdi").first().textContent())?.trim();
  expect(invoiceNumber).toBeTruthy();
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "supplier-invoice-print-ar.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "supplier-invoice-print-ar.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  await printDialog.getByRole("button", { name: "إغلاق", exact: true }).click();
  await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
  await page.getByRole("button", { name: "Print / Render Document" }).click();
  const englishPrintDialog = page.getByRole("dialog");
  await expect(englishPrintDialog.getByRole("heading").first()).toBeVisible();
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "supplier-invoice-print-en.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "supplier-invoice-print-en.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  await englishPrintDialog.getByRole("button", { name: "Close", exact: true }).click();

  await page.getByRole("button", { name: "Quick Search & Commands" }).click();
  const englishSearchDialog = page.getByRole("dialog");
  const englishSearch = englishSearchDialog.getByRole("combobox");
  const englishSearchStart = Date.now();
  await englishSearch.fill(englishPartyName!);
  const englishPartyResult = englishSearchDialog.getByRole("option").filter({ hasText: englishPartyName! }).first();
  await expect(englishPartyResult).toBeVisible({ timeout: 15_000 });
  const englishSearchReadyMs = Date.now() - englishSearchStart;
  const warmDirectoryRouteStart = Date.now();
  await englishPartyResult.click();
  await expect(page).toHaveURL(new RegExp(`/directory/${party!.id}$`));
  await expect(page.getByRole("heading", { name: englishPartyName! })).toBeVisible();
  const warmDirectoryRouteReadyMs = Date.now() - warmDirectoryRouteStart;
  await page.screenshot({ path: path.join(artifacts, "record-search-directory-en.png"), fullPage: true });

  const companyPicker = page.getByRole("combobox", { name: "Company" });
  const otherEntity = await companyPicker.locator("option").evaluateAll((options, currentEntityId) => {
    return options.map((option) => ({ value: (option as HTMLOptionElement).value, label: option.textContent?.trim() ?? "" }))
      .find((option) => option.value && option.value !== currentEntityId && option.label !== "—");
  }, activeEntityId);
  expect(otherEntity, "the Development identity should have a second legal-entity context for isolation proof").toBeTruthy();
  await companyPicker.selectOption(otherEntity!.value);
  await page.getByRole("button", { name: "Quick Search & Commands" }).click();
  const scopedSearchDialog = page.getByRole("dialog");
  const scopedSearch = scopedSearchDialog.getByRole("combobox");
  await scopedSearch.fill(relatedInvoiceCandidate!.number!);
  const secondEntityInvoiceResponse = await page.waitForResponse((response) => {
    const url = new URL(response.url());
    return url.pathname.endsWith("/invoicing/supplier-invoices")
      && url.searchParams.get("legalEntityId") === otherEntity!.value
      && url.searchParams.get("search") === relatedInvoiceCandidate!.number;
  });
  expect(secondEntityInvoiceResponse.ok()).toBeTruthy();
  expect(((await secondEntityInvoiceResponse.json()) as { items: unknown[] }).items).toHaveLength(0);
  await expect(scopedSearchDialog.getByRole("option").filter({ hasText: relatedInvoiceCandidate!.number! })).toHaveCount(0);
  await page.keyboard.press("Escape");
  await companyPicker.selectOption(activeEntityId!);
  await expect(companyPicker).toHaveValue(activeEntityId!);
  await expect(page.getByRole("heading", { name: englishPartyName! })).toBeVisible({ timeout: 15_000 });
  await expect(page.getByText("Updating context", { exact: true })).toHaveCount(0);
  await page.setViewportSize({ width: 390, height: 844 });
  const horizontalOverflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
  expect(horizontalOverflow, "the English Directory route should fit a 390px viewport without horizontal scrolling").toBeFalsy();
  const activeDestinationVisible = await page.locator(".sidebar a[aria-current='page']").evaluate((link) => {
    const linkBounds = link.getBoundingClientRect();
    const railBounds = link.closest(".sidebar")!.getBoundingClientRect();
    return linkBounds.left >= railBounds.left && linkBounds.right <= railBounds.right;
  });
  expect(activeDestinationVisible, "the active mobile destination should remain fully visible in the scrollable navigation rail").toBeTruthy();
  await page.screenshot({ path: path.join(artifacts, "record-search-directory-mobile-en.png"), fullPage: true });

  const secondTenant = await request.newContext({ baseURL });
  let crossTenantOracle = { searchReturnedForeignRecordId: false, directDetailStatus: 0 };
  try {
    const tenantCsrf = await secondTenant.get("/api/v1/auth/csrf");
    expect(tenantCsrf.ok()).toBeTruthy();
    const tenantLoginToken = ((await tenantCsrf.json()) as { token: string }).token;
    const tenantLogin = await secondTenant.post("/api/v1/auth/login", {
      data: { email: "admin@delta.com", password },
      headers: { "X-CSRF-TOKEN": tenantLoginToken }
    });
    expect(tenantLogin.ok(), "the seeded second-tenant identity should authenticate for a live isolation oracle").toBeTruthy();
    const foreignRecordSearch = await secondTenant.get(`/api/v1/directory/parties?search=${encodeURIComponent(searchTerm)}&page=1&pageSize=5`);
    expect(foreignRecordSearch.ok()).toBeTruthy();
    const foreignRecords = (await foreignRecordSearch.json()) as { items: Array<{ id: string; displayName?: string; nameAr?: string }> };
    crossTenantOracle.searchReturnedForeignRecordId = foreignRecords.items.some((item) => item.id === party!.id);
    expect(crossTenantOracle.searchReturnedForeignRecordId,
      "a distinct tenant must not discover the first tenant's owner record identifier").toBeFalsy();
    const foreignDetail = await secondTenant.get(`/api/v1/directory/parties/${encodeURIComponent(party!.id)}`);
    crossTenantOracle.directDetailStatus = foreignDetail.status();
    expect([403, 404]).toContain(foreignDetail.status());
  } finally {
    await secondTenant.dispose();
  }

  await page.setViewportSize({ width: 1365, height: 900 });
  await page.locator('a[href="/catalog"]').first().click();
  await expect(page).toHaveURL(/\/catalog$/);
  const catalogGrid = page.locator(".ui-datagrid");
  await expect(catalogGrid).toBeVisible({ timeout: 15_000 });
  const productRows = catalogGrid.locator('[role="row"]:has([role="gridcell"])');
  await expect.poll(() => productRows.count(), { timeout: 15_000 }).toBeGreaterThanOrEqual(2);
  const selectedProductNames: string[] = [];
  for (const index of [0, 1]) {
    const row = productRows.nth(index);
    const name = (await row.getByRole("gridcell").first().innerText()).trim();
    const checkbox = row.getByRole("checkbox");
    await checkbox.check();
    await expect(checkbox).toBeChecked();
    selectedProductNames.push(name);
  }
  await expect(page.getByRole("toolbar", { name: "2 items selected" })).toBeVisible();
  const [batchDownload] = await Promise.all([
    page.waitForEvent("download"),
    page.getByRole("button", { name: "Export Selected (CSV)" }).click()
  ]);
  const batchCsvPath = path.join(artifacts, "catalog-selected-batch.csv");
  await batchDownload.saveAs(batchCsvPath);
  const batchCsv = fs.readFileSync(batchCsvPath, "utf8");
  const batchCsvLines = batchCsv.trimEnd().split(/\r?\n/);
  expect(batchCsvLines, "the selected export should contain exactly its header and two selected records").toHaveLength(3);
  expect(batchCsvLines[0]).toBe("Name,SKU,Nature,Category,Brand,Unit,Status");
  expect(batchCsv).not.toMatch(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i);
  for (const productName of selectedProductNames) expect(batchCsv).toContain(productName.split("\n")[0]!);
  await expect(page.locator(".floating-batch-bar")).toBeVisible();
  await page.locator(".floating-batch-bar button").last().click();
  await expect(page.locator(".floating-batch-bar")).toHaveCount(0);

  const allSearchApiCalls = apiCalls.filter((call) => call.path.includes("search=") && call.path.includes("pageSize=5"));
  expect(allSearchApiCalls.every((call) => call.status === 200), "every authorized owner search request in the journey should succeed").toBeTruthy();
  const normalizeRoute = (route: string) => route.replace(/\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(?=\/|$)/gi, "/{id}");
  const searchApiRoutes = [...new Set(allSearchApiCalls.map((call) => normalizeRoute(call.path.split("?")[0]!)))];
  const searchApiSummary = searchApiRoutes.map((route) => {
    const routeCalls = allSearchApiCalls.filter((call) => normalizeRoute(call.path.split("?")[0]!) === route);
    const durations = routeCalls.map((call) => call.durationMs).filter((value): value is number => value !== undefined).sort((left, right) => left - right);
    return {
      route,
      samples: durations.length,
      p50Ms: durations[Math.floor(durations.length * 0.5)] ?? null,
      p95Ms: durations[Math.ceil(durations.length * 0.95) - 1] ?? null,
      databaseCommandCounts: routeCalls.map((call) => call.dbCommands ?? null),
      httpErrors: routeCalls.filter((call) => call.status !== 200).length
    };
  });
  expect(searchApiSummary.every((route) => route.p95Ms !== null && route.p95Ms <= 300 && route.httpErrors === 0), "owner-search API p95 should stay within the 300ms P4 target with no request errors").toBeTruthy();

  fs.writeFileSync(path.join(artifacts, "record-search-metrics.json"), JSON.stringify({
    source: "canonical Development API and PostgreSQL",
    searchResultCount: matchedSearchCalls.reduce((sum, call) => sum + (call.returnedCount ?? 0), 0),
    ownerSearchRequestCount: matchedSearchCalls.length,
    measuredOwnerSearchRequestCount: allSearchApiCalls.length,
    databaseCommandMeasurementCaptured: allSearchApiCalls.every((call) => call.dbCommands !== undefined),
    securityOracles: { crossTenantSearchReturnedForeignRecordId: crossTenantOracle.searchReturnedForeignRecordId, crossTenantDirectDetailStatus: crossTenantOracle.directDetailStatus },
    ownerSearchApiSummary: searchApiSummary,
    authorizationSnapshot: {
      isSuper: access.isSuper ?? false,
      salesWildcard: access.permissions?.includes("sales.*") ?? false,
      salesQuotationRead: access.permissions?.includes("sales.quotation.read") ?? false,
      salesEntitled: access.entitledModules?.includes("sales") ?? false,
      salesModuleStatus: access.moduleStatuses?.sales ?? null
    },
    searchReadyMs,
    repeatedArabicSearchReadinessMs,
    repeatedArabicSearchP50Ms: searchP50Ms,
    repeatedArabicSearchP95Ms: searchP95Ms,
    performanceTargets: { userVisibleSearchP95Ms: 1_000, ownerSearchApiP95Ms: 300 },
    englishSearchReadyMs,
    routeReadyMs,
    invoiceRouteReadyMs,
    warmDirectoryRouteReadyMs,
    warmInvoiceRouteReadyMs,
    ownerRequests: matchedSearchCalls,
    routeNetworkRequests: resourceRequests.filter((request) => request.startedAt >= routeStart && request.startedAt <= routeStart + routeReadyMs)
  }, null, 2));
});

test("authorized Sales order search opens the owner detail using the Sales read permission", async ({ page }) => {
  test.setTimeout(45_000);
  originalLanguage = undefined;
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "sales@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();

  const session = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(session.ok()).toBeTruthy();
  const sessionBody = await session.json() as { context?: { legalEntities?: Array<{ id: string }> } };
  const legalEntityId = sessionBody.context?.legalEntities?.[0]?.id;
  expect(legalEntityId).toBeTruthy();
  const access = await page.request.get(`${baseURL}/api/v1/authorization/effective-access?legalEntityId=${encodeURIComponent(legalEntityId!)}`);
  expect(access.ok()).toBeTruthy();
  expect(((await access.json()) as { permissions: string[] }).permissions).toContain("sales.order.read");
  const ordersResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${encodeURIComponent(legalEntityId!)}/orders?page=1&pageSize=5`);
  expect(ordersResponse.ok()).toBeTruthy();
  const orders = await ordersResponse.json() as { items: Array<{ id: string; number: string }> };
  const order = orders.items[0];
  expect(order, "the authorized Sales identity should have a seeded order to search").toBeTruthy();

  await page.addInitScript(() => localStorage.setItem("todir.ui.language", "ar"));
  await page.goto(baseURL);
  await page.keyboard.press("Control+k");
  const palette = page.getByRole("dialog");
  const search = palette.getByRole("combobox");
  await expect(search).toBeFocused();
  await search.pressSequentially(order.number);
  const result = palette.getByRole("option").filter({ hasText: order.number }).first();
  await expect(result).toBeVisible();
  await expect(result).toContainText("أمر بيع");
  await search.press("ArrowDown");
  await expect(result).toHaveAttribute("aria-selected", "true");
  const detailRequest = page.waitForResponse((response) => new URL(response.url()).pathname.endsWith(`/orders/${order.id}`));
  await search.press("Enter");
  expect((await detailRequest).ok()).toBeTruthy();
  await expect(page).toHaveURL(new RegExp(`/sales/orders\\?.*open=${order.id}`));
  const detailDialog = page.getByRole("dialog");
  await expect(detailDialog).toContainText(order.number);
  expect(await detailDialog.evaluate((dialog) => dialog.contains(document.activeElement)), "keyboard navigation should move focus into the opened owner detail dialog").toBeTruthy();
});

test("captures repeated cold and warm Directory and Invoicing route readiness", async ({ browser }) => {
  test.setTimeout(120_000);
  originalLanguage = undefined;
  const bootstrap = await browser.newContext({ baseURL });
  const bootstrapPage = await bootstrap.newPage();
  const csrf = await bootstrapPage.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await bootstrapPage.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();
  const context = await bootstrapPage.request.get(`${baseURL}/api/v1/session/context`);
  expect(context.ok()).toBeTruthy();
  const legalEntityId = ((await context.json()) as { context: { legalEntities: Array<{ id: string }> } }).context.legalEntities[0]!.id;
  const partiesResponse = await bootstrapPage.request.get(`${baseURL}/api/v1/directory/parties?page=1&pageSize=5`);
  expect(partiesResponse.ok()).toBeTruthy();
  const party = ((await partiesResponse.json()) as { items: Array<{ id: string; displayName: string }> }).items[0]!;
  const invoicesResponse = await bootstrapPage.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices?legalEntityId=${encodeURIComponent(legalEntityId)}&page=1&pageSize=5`);
  expect(invoicesResponse.ok()).toBeTruthy();
  const invoice = ((await invoicesResponse.json()) as { items: Array<{ id: string; documentNumber?: string }> }).items.find((item) => item.documentNumber);
  expect(invoice, "canonical Development has a supplier invoice to measure").toBeTruthy();
  await bootstrap.close();

  type RouteSample = { readonly readyMs: number; readonly requestCount: number; readonly apiRequestCount: number; readonly transferBytes: number; readonly javascriptTransferBytes: number; readonly javascriptResources: readonly string[]; readonly errors: number };
  const directoryCold: RouteSample[] = [];
  const invoiceCold: RouteSample[] = [];
  const directoryWarm: RouteSample[] = [];
  const invoiceWarm: RouteSample[] = [];
  const captureRoute = async (page: import("@playwright/test").Page, pathName: string, ready: () => Promise<void>): Promise<RouteSample> => {
    const requests: Array<{ readonly url: string; readonly api: boolean; status?: number; transferBytes?: number }> = [];
    const byRequest = new WeakMap<object, (typeof requests)[number]>();
    const onRequest = (request: import("@playwright/test").Request) => {
      const entry: (typeof requests)[number] = { url: request.url(), api: new URL(request.url()).pathname.startsWith("/api/v1/") };
      requests.push(entry);
      byRequest.set(request, entry);
    };
    const onResponse = (response: import("@playwright/test").Response) => {
      const entry = byRequest.get(response.request());
      if (!entry) return;
      entry.status = response.status();
      const length = Number(response.headers()["content-length"]);
      if (Number.isFinite(length) && length >= 0) entry.transferBytes = length;
    };
    page.on("request", onRequest);
    page.on("response", onResponse);
    const startedAt = Date.now();
    await page.goto(`${baseURL}${pathName}`);
    await ready();
    const resourceTiming = await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
      const resource = entry as PerformanceResourceTiming;
      return { path: new URL(resource.name).pathname, transferBytes: resource.transferSize, initiatorType: resource.initiatorType };
    }));
    const scripts = resourceTiming.filter((resource) => resource.initiatorType === "script");
    const sample: RouteSample = {
      readyMs: Date.now() - startedAt,
      requestCount: requests.length,
      apiRequestCount: requests.filter((request) => request.api).length,
      transferBytes: resourceTiming.reduce((total, resource) => total + resource.transferBytes, 0),
      javascriptTransferBytes: scripts.reduce((total, resource) => total + resource.transferBytes, 0),
      javascriptResources: scripts.map((resource) => resource.path),
      errors: requests.filter((request) => request.status !== undefined && request.status >= 400).length
    };
    page.off("request", onRequest);
    page.off("response", onResponse);
    return sample;
  };

  const authenticatedPage = async () => {
    const isolated = await browser.newContext({ baseURL });
    const page = await isolated.newPage();
    const authCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    expect(authCsrf.ok()).toBeTruthy();
    const authToken = ((await authCsrf.json()) as { token: string }).token;
    const auth = await page.request.post(`${baseURL}/api/v1/auth/login`, {
      data: { email: "admin@atlas.com", password },
      headers: { "X-CSRF-TOKEN": authToken }
    });
    expect(auth.ok()).toBeTruthy();
    return { isolated, page };
  };

  for (let sample = 0; sample < 5; sample += 1) {
    const directorySession = await authenticatedPage();
    const { isolated: directoryContext, page: directoryPage } = directorySession;
    const directoryCdp = await directoryContext.newCDPSession(directoryPage);
    await directoryCdp.send("Network.enable");
    await directoryCdp.send("Network.setCacheDisabled", { cacheDisabled: true });
    directoryCold.push(await captureRoute(directoryPage, `/directory/${party.id}`, async () => {
      await expect(directoryPage.getByRole("heading", { name: party.displayName })).toBeVisible();
    }));
    await directoryCdp.send("Network.setCacheDisabled", { cacheDisabled: false });
    directoryWarm.push(await captureRoute(directoryPage, `/directory/${party.id}`, async () => {
      await expect(directoryPage.getByRole("heading", { name: party.displayName })).toBeVisible();
    }));
    await directoryCdp.detach();
    await directoryContext.close();

    const invoiceSession = await authenticatedPage();
    const { isolated: invoiceContext, page: invoicePage } = invoiceSession;
    const invoiceCdp = await invoiceContext.newCDPSession(invoicePage);
    await invoiceCdp.send("Network.enable");
    await invoiceCdp.send("Network.setCacheDisabled", { cacheDisabled: true });
    invoiceCold.push(await captureRoute(invoicePage, `/invoicing/supplier-invoices/${invoice!.id}`, async () => {
      await expect(invoicePage.getByRole("heading").filter({ hasText: invoice!.documentNumber! }).first()).toBeVisible();
    }));
    await invoiceCdp.send("Network.setCacheDisabled", { cacheDisabled: false });
    invoiceWarm.push(await captureRoute(invoicePage, `/invoicing/supplier-invoices/${invoice!.id}`, async () => {
      await expect(invoicePage.getByRole("heading").filter({ hasText: invoice!.documentNumber! }).first()).toBeVisible();
    }));
    await invoiceCdp.detach();
    await invoiceContext.close();
  }

  const summary = (samples: RouteSample[]) => {
    const sorted = samples.map((sample) => sample.readyMs).sort((left, right) => left - right);
    return {
      samples: samples.length,
      p50Ms: sorted[Math.floor(sorted.length * 0.5)]!,
      p95Ms: sorted[Math.ceil(sorted.length * 0.95) - 1]!,
      requests: samples.map((sample) => sample.requestCount),
      apiRequests: samples.map((sample) => sample.apiRequestCount),
      transferBytes: samples.map((sample) => sample.transferBytes),
      javascriptTransferBytes: samples.map((sample) => sample.javascriptTransferBytes),
      javascriptResources: [...new Set(samples.flatMap((sample) => sample.javascriptResources))],
      errors: samples.reduce((total, sample) => total + sample.errors, 0)
    };
  };
  const metrics = {
    source: "Vite production build preview with canonical Development API and PostgreSQL",
    routeReadiness: {
      directoryCold: summary(directoryCold),
      directoryWarm: summary(directoryWarm),
      invoicingCold: summary(invoiceCold),
      invoicingWarm: summary(invoiceWarm)
    }
  };
  fs.writeFileSync(path.join(artifacts, "route-readiness-metrics.json"), JSON.stringify(metrics, null, 2));
  expect(Object.values(metrics.routeReadiness).every((route) => route.errors === 0)).toBeTruthy();
});

test("saved Directory filters stay scoped to their user and tenant and remain valid across entity switches", async ({ page }) => {
  test.setTimeout(60_000);
  originalLanguage = undefined;
  await page.context().clearCookies();
  const loginAs = async (email: string) => {
    const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    expect(csrf.ok()).toBeTruthy();
    const token = ((await csrf.json()) as { token: string }).token;
    const response = await page.request.post(`${baseURL}/api/v1/auth/login`, {
      data: { email, password },
      headers: { "X-CSRF-TOKEN": token }
    });
    expect(response.ok()).toBeTruthy();
  };
  await loginAs("admin@atlas.com");
  await page.goto(`${baseURL}/directory`);
  const filterSelect = page.getByLabel(/Saved filters|عوامل التصفية المحفوظة/);
  await expect(filterSelect).toBeVisible();
  const filterName = `scope-${Date.now()}`;
  await page.getByRole("textbox", { name: /Filter name|اسم عامل التصفية/ }).fill(filterName);
  await page.getByRole("button", { name: /Save filter|حفظ عامل التصفية/ }).click();
  await expect(filterSelect.getByRole("option", { name: filterName })).toHaveCount(1);

  await page.context().clearCookies();
  await loginAs("office@atlas.com");
  await page.reload();
  const otherUserFilters = page.getByLabel(/Saved filters|عوامل التصفية المحفوظة/);
  await expect(otherUserFilters).toBeVisible();
  await expect(otherUserFilters.getByRole("option", { name: filterName })).toHaveCount(0);

  await page.context().clearCookies();
  await loginAs("admin@delta.com");
  await page.reload();
  const otherTenantFilters = page.getByLabel(/Saved filters|عوامل التصفية المحفوظة/);
  await expect(otherTenantFilters).toBeVisible();
  await expect(otherTenantFilters.getByRole("option", { name: filterName })).toHaveCount(0);

  await page.context().clearCookies();
  await loginAs("admin@atlas.com");
  await page.reload();
  const atlasFilters = page.getByLabel(/Saved filters|عوامل التصفية المحفوظة/);
  await expect(atlasFilters.getByRole("option", { name: filterName })).toHaveCount(1);
  const companyPicker = page.locator("#entity-select");
  const currentEntity = await companyPicker.inputValue();
  const alternativeEntity = await companyPicker.locator("option").evaluateAll((options, current) =>
    options.map((option) => (option as HTMLOptionElement).value).find((value) => value && value !== current)
  , currentEntity);
  expect(alternativeEntity, "Atlas Development should expose an alternate legal entity").toBeTruthy();
  await companyPicker.selectOption(alternativeEntity!);
  await expect(page.getByText("Updating context", { exact: true })).toHaveCount(0);
  const switchedEntityFilters = page.getByLabel(/Saved filters|عوامل التصفية المحفوظة/);
  await expect(switchedEntityFilters.getByRole("option", { name: filterName })).toHaveCount(1);
  await switchedEntityFilters.selectOption({ label: filterName });
  await page.getByRole("button", { name: /Delete saved filter|حذف عامل التصفية/ }).click();
  await expect(switchedEntityFilters.getByRole("option", { name: filterName })).toHaveCount(0);
});

test("Platform role changes use MFA, reject concurrent stale writes, and revoke live search access", async ({ browser }) => {
  test.setTimeout(120_000);
  const admin = await request.newContext({ baseURL });
  const roleActor = await request.newContext({ baseURL });
  const otherTenantAdmin = await request.newContext({ baseURL });
  const sales = await browser.newContext({ baseURL });
  let roleUi: import("@playwright/test").BrowserContext | undefined;
  let tenantId = "";
  let actorId = "";
  let salesRoleId = "";
  let originalPermissions: string[] = [];
  let actorSecret = "";
  let actorPassword = "";
  let roleMayNeedRestore = false;
  const csrf = async (context: typeof admin) => {
    const response = await context.get("/api/v1/auth/csrf");
    expect(response.ok()).toBeTruthy();
    return (await response.json() as { token: string }).token;
  };
  const login = async (context: typeof admin, email: string, currentPassword: string) => {
    const token = await csrf(context);
    const response = await context.post("/api/v1/auth/login", { data: { email, password: currentPassword }, headers: { "X-CSRF-TOKEN": token } });
    expect(response.ok()).toBeTruthy();
    return await response.json() as { state: string; challengeToken?: string };
  };
  const postJson = async (context: typeof admin, url: string, body: unknown) => context.post(url, { data: body, headers: { "X-CSRF-TOKEN": await csrf(context) } });
  const totp = (secret: string) => {
    const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    let buffer = 0; let bits = 0; const bytes: number[] = [];
    for (const char of secret.replace(/=+$/g, "").toUpperCase()) {
      buffer = (buffer << 5) | alphabet.indexOf(char); bits += 5;
      if (bits >= 8) { bits -= 8; bytes.push((buffer >>> bits) & 255); }
    }
    const counter = Math.floor(Date.now() / 30_000);
    const message = Buffer.alloc(8); message.writeBigUInt64BE(BigInt(counter));
    const digest = createHmac("sha1", Buffer.from(bytes)).update(message).digest();
    const offset = digest[digest.length - 1]! & 15;
    const binary = ((digest[offset]! & 127) << 24) | (digest[offset + 1]! << 16) | (digest[offset + 2]! << 8) | digest[offset + 3]!;
    return String(binary % 1_000_000).padStart(6, "0");
  };
  const refreshRoles = async () => {
    const response = await roleActor.get(`/api/v1/tenants/${tenantId}/roles`);
    expect(response.ok()).toBeTruthy();
    const roles = await response.json() as Array<{ id: string; code: string; name: string; isSystemTemplate: boolean; version: number; permissions: string[] }>;
    const role = roles.find((item) => item.id === salesRoleId);
    expect(role).toBeTruthy();
    return role!;
  };
  const replace = async (version: number, permissions: string[]) => {
    const stepUp = await postJson(roleActor, "/api/v1/auth/mfa/step-up", { code: totp(actorSecret) });
    expect(stepUp.status()).toBe(204);
    return putPermissions(version, permissions);
  };
  const putPermissions = async (version: number, permissions: string[], token?: string) => roleActor.put(`/api/v1/tenants/${tenantId}/roles/${salesRoleId}/permissions`, {
    data: { expectedVersion: version, permissionCodes: permissions },
    headers: { "X-CSRF-TOKEN": token ?? await csrf(roleActor) }
  });

  try {
    await login(admin, "admin@atlas.com", password);
    const sessionResponse = await admin.get("/api/v1/session/context");
    expect(sessionResponse.ok()).toBeTruthy();
    const session = await sessionResponse.json() as { tenantId: string };
    tenantId = session.tenantId;
    const rolesResponse = await admin.get(`/api/v1/tenants/${tenantId}/roles`);
    expect(rolesResponse.ok()).toBeTruthy();
    const catalogResponse = await admin.get(`/api/v1/tenants/${tenantId}/permission-catalog`);
    expect(catalogResponse.ok()).toBeTruthy();
    const catalog = await catalogResponse.json() as Array<{ module: string; code: string }>;
    const repeatedPreviewResources = [...new Set(catalog.filter((item) => item.module === "accounting" && item.code.endsWith(".preview")).map((item) => item.code.split(".").slice(1, -1).join(".")))];
    expect(repeatedPreviewResources.length).toBeGreaterThanOrEqual(2);
    const roles = await rolesResponse.json() as Array<{ id: string; code: string; name: string; version: number; permissions: string[] }>;
    const administrator = roles.find((item) => item.code === "administrator");
    const salesRole = roles.find((item) => item.code === "sales");
    expect(administrator).toBeTruthy(); expect(salesRole).toBeTruthy();
    salesRoleId = salesRole!.id;
    originalPermissions = [...salesRole!.permissions].sort();
    expect(originalPermissions).toContain("sales.order.read");
    expect(originalPermissions).toContain("sales.order.create");

    const uniquePrefix = `eoe.p4.role.${Date.now()}`;
    const create = await postJson(admin, `/api/v1/tenants/${tenantId}/users`, { name: "EOE P4 Role Acceptance", emailPrefix: uniquePrefix, roleIds: [administrator!.id] });
    expect(create.status()).toBe(201);
    const created = await create.json() as { user: { id: string; email: string }; temporaryPassword: string };
    actorId = created.user.id;
    actorPassword = created.temporaryPassword;
    const firstLogin = await login(roleActor, created.user.email, actorPassword);
    expect(firstLogin.state).toBe("ChangePassword");
    const newPassword = `P4Role!${Date.now()}Aa9`;
    const initialPassword = await postJson(roleActor, "/api/v1/auth/password/initial", { challengeToken: firstLogin.challengeToken, newPassword });
    expect(initialPassword.ok()).toBeTruthy();
    actorPassword = newPassword;
    const enrollment = await postJson(roleActor, "/api/v1/auth/mfa/enroll", {});
    expect(enrollment.ok()).toBeTruthy();
    const enrollmentData = await enrollment.json() as { secretBase32: string; enrollmentToken: string };
    actorSecret = enrollmentData.secretBase32;
    const confirmation = await postJson(roleActor, "/api/v1/auth/mfa/confirm", { enrollmentToken: enrollmentData.enrollmentToken, code: totp(actorSecret) });
    expect(confirmation.status()).toBe(204);
    roleUi = await browser.newContext({ baseURL });
    const roleUiPage = await roleUi.newPage();
    const roleUiCsrf = await roleUiPage.request.get("/api/v1/auth/csrf");
    expect(roleUiCsrf.ok()).toBeTruthy();
    const roleUiToken = ((await roleUiCsrf.json()) as { token: string }).token;
    const roleUiLogin = await roleUiPage.request.post("/api/v1/auth/login", {
      data: { email: "admin@atlas.com", password },
      headers: { "X-CSRF-TOKEN": roleUiToken }
    });
    expect(roleUiLogin.ok()).toBeTruthy();
    await roleUiPage.goto(`${baseURL}/identity/roles`, { waitUntil: "domcontentloaded" });
    await expect(roleUiPage.getByRole("heading", { name: /Role permissions|صلاحيات الأدوار/ })).toBeVisible();
    if (await roleUiPage.locator("html").getAttribute("dir") !== "rtl") {
      await roleUiPage.getByRole("button", { name: /Switch to Arabic|التبديل إلى العربية/ }).click();
    }
    await expect(roleUiPage.locator("html")).toHaveAttribute("dir", "rtl");
    const rolePicker = roleUiPage.locator(".ui-select button").first();
    await rolePicker.click();
    await roleUiPage.getByRole("option", { name: administrator!.name }).click();
    await expect(roleUiPage.getByText("هذا الدور محمي.", { exact: true })).toBeVisible();
    await expect(roleUiPage.getByRole("button", { name: "حفظ الصلاحيات" })).toBeDisabled();
    await rolePicker.click();
    await roleUiPage.getByRole("option", { name: salesRole!.name }).click();
    await expect(roleUiPage.getByText(/sales\.order\.read/)).toHaveCount(0);
    await expect(roleUiPage.getByText("إجراء إضافي", { exact: true })).toHaveCount(0);
    const firstPreviewResource = roleUiPage.getByTestId(`role-resource-accounting-${repeatedPreviewResources[0]!.replaceAll(".", "-")}`);
    const secondPreviewResource = roleUiPage.getByTestId(`role-resource-accounting-${repeatedPreviewResources[1]!.replaceAll(".", "-")}`);
    await expect(firstPreviewResource).toBeVisible();
    await expect(secondPreviewResource).toBeVisible();
    await expect(firstPreviewResource.getByText("معاينة", { exact: true })).toHaveCount(1);
    await expect(secondPreviewResource.getByText("معاينة", { exact: true })).toHaveCount(1);
    expect(await firstPreviewResource.getAttribute("aria-label")).not.toBe(await secondPreviewResource.getAttribute("aria-label"));
    fs.mkdirSync(artifacts, { recursive: true });
    await roleUiPage.screenshot({ path: path.join(artifacts, "role-permissions-ar.png") });
    await roleUiPage.getByRole("button", { name: /Switch to English|التبديل إلى الإنجليزية/ }).click();
    await expect(roleUiPage.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(firstPreviewResource).toBeVisible();
    await expect(secondPreviewResource).toBeVisible();
    expect(await firstPreviewResource.getAttribute("aria-label")).not.toBe(await secondPreviewResource.getAttribute("aria-label"));

    const staleA = originalPermissions.filter((permission) => permission !== "sales.order.read");
    const staleB = originalPermissions.filter((permission) => permission !== "sales.order.create");
    const raceStepUp = await postJson(roleActor, "/api/v1/auth/mfa/step-up", { code: totp(actorSecret) });
    expect(raceStepUp.status()).toBe(204);
    const raceCsrf = await csrf(roleActor);
    const [mutationA, mutationB] = await Promise.all([putPermissions(salesRole!.version, staleA, raceCsrf), putPermissions(salesRole!.version, staleB, raceCsrf)]);
    expect([mutationA.status(), mutationB.status()].sort()).toEqual([200, 409]);
    const afterRace = await refreshRoles();
    expect(afterRace.version).toBe(salesRole!.version + 1);
    roleMayNeedRestore = true;
    const raceRestore = await replace(afterRace.version, originalPermissions);
    expect(raceRestore.status()).toBe(200);
    roleMayNeedRestore = false;

    const listContext = await roleActor.get("/api/v1/session/context");
    expect(listContext.ok()).toBeTruthy();
    const employeeContext = await sales.request.get(`${baseURL}/api/v1/auth/csrf`);
    expect(employeeContext.ok()).toBeTruthy();
    const salesCsrf = ((await employeeContext.json()) as { token: string }).token;
    const salesLogin = await sales.request.post(`${baseURL}/api/v1/auth/login`, { data: { email: "sales@atlas.com", password }, headers: { "X-CSRF-TOKEN": salesCsrf } });
    expect(salesLogin.ok()).toBeTruthy();
    const salesSession = await sales.request.get(`${baseURL}/api/v1/session/context`);
    expect(salesSession.ok()).toBeTruthy();
    const salesContext = await salesSession.json() as { context: { legalEntities: Array<{ id: string }> } };
    const entityId = salesContext.context.legalEntities[0]!.id;
    const orderResponse = await sales.request.get(`${baseURL}/api/v1/sales/legal-entities/${entityId}/orders?page=1&pageSize=5`);
    expect(orderResponse.ok()).toBeTruthy();
    const order = ((await orderResponse.json()) as { items: Array<{ id: string; number: string }> }).items[0];
    expect(order).toBeTruthy();
    const page = await sales.newPage();
    await page.goto(baseURL);
    await page.getByRole("button", { name: /Quick Search & Commands|البحث السريع والأوامر/ }).click();
    const palette = page.getByRole("dialog");
    const search = palette.getByRole("combobox");
    await search.fill(order!.number);
    const existingResult = palette.getByRole("option").filter({ hasText: order!.number }).first();
    await expect(existingResult).toBeVisible();

    const current = await refreshRoles();
    const revoked = current.permissions.filter((permission) => permission !== "sales.order.read");
    const revoke = await replace(current.version, revoked);
    expect(revoke.status()).toBe(200);
    roleMayNeedRestore = true;
    const deniedSearchPromise = page.waitForResponse((response) => new URL(response.url()).pathname.endsWith("/orders") && response.status() === 401, { timeout: 10_000 }).catch(() => null);
    await search.fill(`${order!.number}x`);
    const deniedSearch = await deniedSearchPromise;
    if (!deniedSearch) {
      await page.reload();
      await expect(page.getByLabel(/Email address|البريد الإلكتروني/)).toBeVisible();
    } else if (await search.isVisible().catch(() => false)) {
      const staleReadPromise = page.waitForResponse((response) => new URL(response.url()).pathname.endsWith("/orders") && response.status() === 401, { timeout: 10_000 }).catch(() => null);
      await search.fill(order!.number);
      await staleReadPromise;
    }
    await expect(palette.getByRole("option").filter({ hasText: order!.number })).toHaveCount(0);

    const afterRevoke = await refreshRoles();
    const restored = await replace(afterRevoke.version, originalPermissions);
    expect(restored.status()).toBe(200);
    roleMayNeedRestore = false;
    const newSalesCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    const newSalesToken = ((await newSalesCsrf.json()) as { token: string }).token;
    const relogin = await page.request.post(`${baseURL}/api/v1/auth/login`, { data: { email: "sales@atlas.com", password }, headers: { "X-CSRF-TOKEN": newSalesToken } });
    expect(relogin.ok()).toBeTruthy();
    const salesRoleList = await page.request.get(`${baseURL}/api/v1/tenants/${tenantId}/roles`);
    expect(salesRoleList.status()).toBe(403);
    const otherTenantCsrf = await csrf(otherTenantAdmin);
    const otherTenantLogin = await otherTenantAdmin.post("/api/v1/auth/login", { data: { email: "admin@delta.com", password }, headers: { "X-CSRF-TOKEN": otherTenantCsrf } });
    expect(otherTenantLogin.ok()).toBeTruthy();
    const otherTenantSession = await otherTenantAdmin.get("/api/v1/session/context");
    expect(otherTenantSession.ok()).toBeTruthy();
    const otherTenantId = ((await otherTenantSession.json()) as { tenantId: string }).tenantId;
    expect(otherTenantId).not.toBe(tenantId);
    const crossTenantRoleList = await otherTenantAdmin.get(`/api/v1/tenants/${tenantId}/roles`);
    expect(crossTenantRoleList.status()).toBe(403);
    await page.reload();
    await page.getByRole("button", { name: /Quick Search & Commands|البحث السريع والأوامر/ }).click();
    const restoredPalette = page.getByRole("dialog");
    await restoredPalette.getByRole("combobox").fill(order!.number);
    await expect(restoredPalette.getByRole("option").filter({ hasText: order!.number }).first()).toBeVisible();
  } finally {
    if (roleMayNeedRestore && actorSecret && originalPermissions.length && salesRoleId) {
      const latest = await refreshRoles().catch(() => null);
      if (latest) await replace(latest.version, originalPermissions).catch(() => undefined);
    }
    if (actorId && tenantId) {
      await postJson(admin, `/api/v1/tenants/${tenantId}/users/${actorId}/deactivate`, {}).catch(() => undefined);
    }
    await admin.dispose(); await roleActor.dispose(); await otherTenantAdmin.dispose(); await sales.close(); await roleUi?.close();
  }
});

test("approved multiline Purchase Order renders an Arabic multipage A4 document", async ({ page }) => {
  test.setTimeout(90_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const loginToken = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": loginToken }
  });
  expect(login.ok()).toBeTruthy();

  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context?: { legalEntities?: Array<{ id: string; name: string }> } };
  const entityId = session.context?.legalEntities?.[0]?.id;
  const issuerName = session.context?.legalEntities?.[0]?.name;
  expect(entityId).toBeTruthy();
  expect(issuerName).toBeTruthy();
  const ordersResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders?page=1&pageSize=50`);
  expect(ordersResponse.ok()).toBeTruthy();
  const orders = await ordersResponse.json() as { items: Array<{ id: string; documentNumber?: string | null; state: string }> };
  const details = await Promise.all(orders.items.filter((item) => item.documentNumber && item.state === "Approved").map(async (item) => {
    const response = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders/${encodeURIComponent(item.id)}`);
    if (!response.ok()) return undefined;
    const detail = await response.json() as { id: string; documentNumber?: string | null; state: string; lines: Array<unknown>; supplierPartyId: string };
    return detail.lines.length >= 20 ? detail : undefined;
  }));
  const order = details.find((detail) => detail !== undefined);
  expect(order, "Development should contain an owner-created, approved 20+ line acceptance PO").toBeTruthy();
  expect(order!.documentNumber).toMatch(/^PO-/);
  const partyResponse = await page.request.get(`${baseURL}/api/v1/directory/parties/${encodeURIComponent(order!.supplierPartyId)}`);
  expect(partyResponse.ok()).toBeTruthy();
  const party = await partyResponse.json() as { displayName: string };

  const priorPreferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (priorPreferences.ok()) {
    const value = await priorPreferences.json() as { language?: "ar" | "en" };
    originalLanguage = value.language;
  }
  const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(preferenceCsrf.ok()).toBeTruthy();
  const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
  const languageResponse = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": preferenceToken }
  });
  expect(languageResponse.ok()).toBeTruthy();

  await page.goto(`${baseURL}/purchasing/orders?search=${encodeURIComponent(order!.documentNumber!)}&open=${encodeURIComponent(order!.id)}`);
  await expect(page.locator('[data-testid="purchase-orders-page"]')).toBeVisible();
  await expect(page.getByRole("dialog")).toBeVisible();
  const detailsDialog = page.getByRole("dialog").last();
  await expect(detailsDialog.getByText("مستند استلام المخزون", { exact: true })).toHaveCount(0);
  await detailsDialog.getByRole("button", { name: "طباعة أمر الشراء" }).click();
  const printDialog = page.getByRole("dialog").last();
  const paper = printDialog.locator("#business-document-paper");
  await expect(paper).toBeVisible();
  await expect(paper).toHaveAttribute("dir", "rtl");
  await expect(paper.getByText(order!.documentNumber!, { exact: true })).toBeVisible();
  await expect(paper.getByText("معتمد", { exact: true })).toBeVisible();
  await expect(paper.getByText("صادر عن", { exact: true })).toBeVisible();
  await expect(paper.getByText(issuerName!, { exact: true })).toBeVisible();
  await expect(paper.locator("tbody tr")).toHaveCount(order!.lines.length);
  await expect(paper.getByText(party.displayName, { exact: true })).toBeVisible();
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "purchase-order-multipage-ar.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "purchase-order-multipage-ar.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  const arabicDirection = await paper.getAttribute("dir");
  const arabicPreviewRows = await paper.locator("tbody tr").count();
  await printDialog.getByRole("button", { name: "إغلاق", exact: true }).click();
  await page.getByRole("dialog").last().getByRole("button", { name: "إغلاق النافذة" }).click();

  const englishCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  const englishToken = ((await englishCsrf.json()) as { token: string }).token;
  const englishPreference = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "en" },
    headers: { "X-CSRF-TOKEN": englishToken }
  });
  expect(englishPreference.ok()).toBeTruthy();
  await page.goto(`${baseURL}/purchasing/orders?search=${encodeURIComponent(order!.documentNumber!)}&open=${encodeURIComponent(order!.id)}`);
  await expect(page.locator('[data-testid="purchase-orders-page"]')).toBeVisible();
  await page.getByRole("dialog").last().getByRole("button", { name: "Print purchase order" }).click();
  const englishPrintDialog = page.getByRole("dialog").last();
  const englishPaper = englishPrintDialog.locator("#business-document-paper");
  await expect(englishPaper).toBeVisible();
  await expect(englishPaper).toHaveAttribute("dir", "ltr");
  await expect(englishPaper.getByText(order!.documentNumber!, { exact: true })).toBeVisible();
  await expect(englishPaper.getByText("Approved", { exact: true })).toBeVisible();
  await expect(englishPaper.getByText("Issued by", { exact: true })).toBeVisible();
  await expect(englishPaper.getByText(issuerName!, { exact: true })).toBeVisible();
  await expect(englishPaper.locator("tbody tr")).toHaveCount(order!.lines.length);
  await expect(englishPaper.getByText(party.displayName, { exact: true })).toBeVisible();
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "purchase-order-multipage-en.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "purchase-order-multipage-en.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });

  const evidence = {
    purchaseOrderId: order!.id,
    documentNumber: order!.documentNumber,
    lineCount: order!.lines.length,
    lifecycle: order!.state,
    direction: arabicDirection,
    previewRows: arabicPreviewRows,
    supplierName: party.displayName,
    englishDirection: await englishPaper.getAttribute("dir"),
    englishPreviewRows: await englishPaper.locator("tbody tr").count(),
    pdfs: ["artifacts/test-results/eoe-p4/purchase-order-multipage-ar.pdf", "artifacts/test-results/eoe-p4/purchase-order-multipage-en.pdf"]
  };
  fs.writeFileSync(path.join(artifacts, "purchase-order-multipage-ar.json"), JSON.stringify(evidence, null, 2));
});

test("real Sales order renders its owner data in an Arabic A4 preview", async ({ page }) => {
  test.setTimeout(60_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const loginToken = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": loginToken }
  });
  expect(login.ok()).toBeTruthy();
  const preferenceResponse = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  const originalLanguage = preferenceResponse.ok()
    ? ((await preferenceResponse.json()) as { language?: "ar" | "en" }).language ?? "ar"
    : "ar";
  const setLanguage = async (language: "ar" | "en") => {
    const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    expect(preferenceCsrf.ok()).toBeTruthy();
    const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
    const response = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
      data: { language },
      headers: { "X-CSRF-TOKEN": preferenceToken }
    });
    expect(response.ok()).toBeTruthy();
  };
  await setLanguage("en");
  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context?: { legalEntities?: Array<{ id: string; name: string }> } };
  const entityId = session.context?.legalEntities?.[0]?.id;
  const issuerName = session.context?.legalEntities?.[0]?.name;
  expect(entityId).toBeTruthy();
  expect(issuerName).toBeTruthy();
  const response = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${encodeURIComponent(entityId!)}/orders?page=1&pageSize=50`);
  expect(response.ok()).toBeTruthy();
  const result = await response.json() as { items: Array<{ id: string; number: string; commercialState: string }> };
  const details = await Promise.all(result.items.map(async (item) => {
    const detailResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${encodeURIComponent(entityId!)}/orders/${encodeURIComponent(item.id)}`);
    if (!detailResponse.ok()) return undefined;
    const detail = await detailResponse.json() as { id: string; number: string; partyId: string; orderDate: string; currencyCode: string; commercialState: string; lines: Array<{ id: string }> };
    return detail.lines.length ? detail : undefined;
  }));
  const order = details.find((detail) => detail !== undefined);
  expect(order, "Development should provide a real Sales order with owner lines").toBeTruthy();
  const partyResponse = await page.request.get(`${baseURL}/api/v1/directory/parties/${encodeURIComponent(order!.partyId)}`);
  expect(partyResponse.ok()).toBeTruthy();
  const party = await partyResponse.json() as { displayName: string };

  const priorPreferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (priorPreferences.ok()) {
    const value = await priorPreferences.json() as { language?: "ar" | "en" };
    originalLanguage = value.language;
  }
  const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
  const languageResponse = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": preferenceToken }
  });
  expect(languageResponse.ok()).toBeTruthy();

  await page.goto(`${baseURL}/sales/orders?search=${encodeURIComponent(order!.number)}&open=${encodeURIComponent(order!.id)}`);
  await expect(page.locator('[data-testid="sales-orders-page"]')).toBeVisible();
  const orderDialog = page.getByRole("dialog").last();
  await expect(orderDialog).toBeVisible();
  await orderDialog.getByRole("button", { name: "طباعة أمر البيع" }).click();
  const printDialog = page.getByRole("dialog").last();
  const paper = printDialog.locator("#business-document-paper");
  await expect(paper).toBeVisible();
  await expect(paper).toHaveAttribute("dir", "rtl");
  await expect(paper.getByText(order!.number, { exact: true })).toBeVisible();
  await expect(paper.getByText("صادر عن", { exact: true })).toBeVisible();
  await expect(paper.getByText(issuerName!, { exact: true })).toBeVisible();
  await expect(paper.getByText(party.displayName, { exact: true })).toBeVisible();
  await expect(paper.locator("tbody tr")).toHaveCount(order!.lines.length);
  await expect(paper).not.toContainText("النص غير متاح");
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "sales-order-print-ar.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "sales-order-print-ar.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  const evidence = {
    salesOrderId: order!.id,
    documentNumber: order!.number,
    lineCount: order!.lines.length,
    lifecycle: order!.commercialState,
    direction: await paper.getAttribute("dir"),
    customerName: party.displayName,
    pdf: "artifacts/test-results/eoe-p4/sales-order-print-ar.pdf"
  };
  fs.writeFileSync(path.join(artifacts, "sales-order-print-ar.json"), JSON.stringify(evidence, null, 2));
});

test("finalized 25-line supplier invoice renders Arabic RTL and English LTR", async ({ page }) => {
  test.setTimeout(60_000);
  fs.mkdirSync(artifacts, { recursive: true });
  const acceptance = JSON.parse(fs.readFileSync(path.join(artifacts, "multipage-supplier-invoice-acceptance.json"), "utf8")) as {
    invoiceId: string; legalEntityId: string; documentNumber: string; lineCount: number; renderParty: string; lifecycle: string;
    sourcePurchaseOrderId: string; sourcePurchaseOrderNumber: string;
  };
  expect(acceptance.lifecycle).toBe("Finalized");
  expect(acceptance.lineCount).toBe(25);
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const loginToken = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": loginToken }
  });
  expect(login.ok()).toBeTruthy();
  const preferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (preferences.ok()) originalLanguage = ((await preferences.json()) as { language?: "ar" | "en" }).language;
  const languageCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  const languageToken = ((await languageCsrf.json()) as { token: string }).token;
  const setArabic = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": languageToken }
  });
  expect(setArabic.ok()).toBeTruthy();
  const detailResponse = await page.request.get(`${baseURL}/api/v1/invoicing/supplier-invoices/${acceptance.invoiceId}/detail?legalEntityId=${acceptance.legalEntityId}`);
  expect(detailResponse.ok()).toBeTruthy();
  const detail = await detailResponse.json() as {
    lifecycle: string; documentNumber: string; lines: Array<unknown>;
    source?: { module: string; documentId: string } | null;
  };
  expect(detail.lifecycle).toBe("Finalized");
  expect(detail.documentNumber).toBe(acceptance.documentNumber);
  expect(detail.lines).toHaveLength(25);
  expect(detail.source?.module.toLowerCase()).toBe("purchasing");
  expect(detail.source?.documentId).toBe(acceptance.sourcePurchaseOrderId);

  await page.goto(`${baseURL}/invoicing/supplier-invoices/${acceptance.invoiceId}`);
  await expect(page.getByRole("heading", { name: acceptance.documentNumber })).toBeVisible();
  const sourceOrderButton = page.getByRole("button", { name: /View purchase order|عرض أمر الشراء/ });
  await expect(sourceOrderButton).toBeVisible();
  await expect(page.locator("main")).not.toContainText(acceptance.sourcePurchaseOrderId);
  await page.screenshot({ path: path.join(artifacts, "supplier-invoice-source-order-ar.png"), fullPage: true });
  await sourceOrderButton.click();
  await expect(page.locator('[data-testid="purchase-orders-page"]')).toBeVisible();
  const purchaseOrderDialog = page.getByRole("dialog").last();
  await expect(purchaseOrderDialog).toContainText(acceptance.sourcePurchaseOrderNumber);
  const purchaseOrderResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${acceptance.legalEntityId}/purchase-orders/${acceptance.sourcePurchaseOrderId}`);
  expect(purchaseOrderResponse.ok()).toBeTruthy();
  const purchaseOrder = await purchaseOrderResponse.json() as { linkedSupplierInvoiceIds?: string[] | null };
  expect(purchaseOrder.linkedSupplierInvoiceIds).toContain(acceptance.invoiceId);
  const linkedInvoiceButton = purchaseOrderDialog.getByRole("button", { name: "عرض فاتورة المورد" });
  await expect(linkedInvoiceButton).toBeVisible();
  await expect(purchaseOrderDialog.getByTestId("linked-supplier-invoice")).toBeInViewport();
  await page.screenshot({ path: path.join(artifacts, "purchasing-po-linked-invoice-ar.png"), fullPage: true });
  await linkedInvoiceButton.click();
  await expect(page).toHaveURL(new RegExp(`/invoicing/supplier-invoices/${acceptance.invoiceId}$`));
  await expect(page.getByRole("heading", { name: acceptance.documentNumber })).toBeVisible();
  await page.goto(`${baseURL}/invoicing/supplier-invoices/${acceptance.invoiceId}`);
  await expect(page.getByRole("heading", { name: acceptance.documentNumber })).toBeVisible();
  if (await page.locator("html").getAttribute("dir") !== "rtl") {
    await page.getByRole("button", { name: /Switch to Arabic|التبديل إلى العربية/ }).click();
  }
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.getByRole("button", { name: "معاينة المستند للطباعة" })).toBeVisible();
  await page.getByRole("button", { name: "معاينة المستند للطباعة" }).click();
  const arabicDialog = page.getByRole("dialog");
  const arabicPaper = page.locator("#invoice-printable-area");
  await expect(arabicPaper).toBeVisible();
  await expect(arabicPaper).toHaveAttribute("dir", "rtl");
  const arabicDirection = await arabicPaper.getAttribute("dir");
  await expect(arabicPaper.getByText(acceptance.documentNumber, { exact: true }).first()).toBeVisible();
  await expect(arabicPaper.getByText(acceptance.renderParty, { exact: true })).toBeVisible();
  await expect(arabicPaper.locator("tbody tr")).toHaveCount(25);
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "multipage-supplier-invoice-ar.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "multipage-supplier-invoice-ar.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  await page.reload();
  await expect(page.getByRole("heading", { name: acceptance.documentNumber })).toBeVisible();

  await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
  await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
  await page.getByRole("button", { name: "Print / Render Document" }).click();
  const englishDialog = page.getByRole("dialog");
  const englishPaper = page.locator("#invoice-printable-area");
  await expect(englishPaper).toBeVisible();
  await expect(englishPaper).toHaveAttribute("dir", "ltr");
  const englishDirection = await englishPaper.getAttribute("dir");
  await expect(englishPaper.locator("tbody tr")).toHaveCount(25);
  await page.emulateMedia({ media: "print" });
  await page.screenshot({ path: path.join(artifacts, "multipage-supplier-invoice-en.png"), fullPage: true });
  await page.pdf({ path: path.join(artifacts, "multipage-supplier-invoice-en.pdf"), format: "A4", printBackground: true });
  await page.emulateMedia({ media: "screen" });
  await englishDialog.getByRole("button", { name: "Close", exact: true }).click();
  fs.writeFileSync(path.join(artifacts, "multipage-supplier-invoice-print.json"), JSON.stringify({
    invoiceId: acceptance.invoiceId,
    documentNumber: acceptance.documentNumber,
    lifecycle: detail.lifecycle,
    party: acceptance.renderParty,
    lineCount: detail.lines.length,
    sourcePurchaseOrderId: acceptance.sourcePurchaseOrderId,
    sourcePurchaseOrderNumber: acceptance.sourcePurchaseOrderNumber,
    arabicDirection,
    englishDirection,
    pdfs: ["artifacts/test-results/eoe-p4/multipage-supplier-invoice-ar.pdf", "artifacts/test-results/eoe-p4/multipage-supplier-invoice-en.pdf"]
  }, null, 2));
});

test("Arabic Sales quotation line entry stays reachable at narrow width without inventing prices", async ({ page }) => {
  test.setTimeout(60_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.context().clearCookies();
  await page.addInitScript(() => localStorage.setItem("todir.ui.language", "ar"));

  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();

  await page.goto(`${baseURL}/sales`);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  const entryJourneyStartedAt = Date.now();
  await page.getByRole("button", { name: /إنشاء عرض سعر جديد/ }).first().click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toBeVisible();
  const dialogBounds = await dialog.boundingBox();
  expect(dialogBounds?.width).toBeLessThanOrEqual(390);

  await dialog.getByRole("button", { name: /إضافة بند/ }).click();
  const amounts = dialog.getByRole("spinbutton");
  await expect(amounts).toHaveCount(6);
  await expect(amounts.nth(1)).toHaveValue("0");
  await expect(amounts.nth(4)).toHaveValue("0");
  const documentOverflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
  expect(documentOverflow, "the page itself should not gain horizontal overflow").toBe(false);
  const tableCanScroll = await dialog.locator("table").evaluate((table) => {
    const container = table.parentElement?.parentElement;
    return container != null && container.scrollWidth >= table.scrollWidth && container.clientWidth < table.scrollWidth;
  });
  expect(tableCanScroll, "the dense line grid remains reachable inside its own scroll area at mobile width").toBe(true);

  await amounts.nth(3).focus();
  await page.keyboard.press("Tab");
  await expect(amounts.nth(4)).toBeFocused();
  await page.screenshot({ path: path.join(artifacts, "sales-quotation-mobile-ar.png"), fullPage: true });
  fs.writeFileSync(path.join(artifacts, "sales-quotation-mobile-ar.json"), JSON.stringify({
    viewport: { width: 390, height: 844 },
    dialogWidth: dialogBounds?.width ?? null,
    addedLinePrice: await amounts.nth(4).inputValue(),
    documentOverflow,
    tableCanScroll,
    keyboardTabFromQuantityReachedUnitPrice: await amounts.nth(4).evaluate((input) => input === document.activeElement),
    saved: false
  }, null, 2));
  await page.keyboard.press("Escape");
  await expect(dialog).toBeHidden();
  const automatedInteractionElapsedMs = Date.now() - entryJourneyStartedAt;
  const evidence = JSON.parse(fs.readFileSync(path.join(artifacts, "sales-quotation-mobile-ar.json"), "utf8")) as Record<string, unknown>;
  fs.writeFileSync(path.join(artifacts, "sales-quotation-mobile-ar.json"), JSON.stringify({
    ...evidence,
    actions: ["open quotation", "add line", "focus quantity", "Tab to unit price", "close without saving"],
    automatedInteractionElapsedMs,
    timingLimit: "Browser automation elapsed time; not a measurement of a human user's think time."
  }, null, 2));
});

test("English narrow Sales and Arabic Purchasing entry remain usable without invented buy prices", async ({ page }) => {
  test.setTimeout(60_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.context().clearCookies();

  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();

  const priorPreferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (priorPreferences.ok()) originalLanguage = ((await priorPreferences.json()) as { language?: "ar" | "en" }).language;
  const setLanguage = async (language: "ar" | "en") => {
    const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
    const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
    const response = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
      data: { language },
      headers: { "X-CSRF-TOKEN": preferenceToken }
    });
    expect(response.ok()).toBeTruthy();
  };
  await setLanguage("en");

  await page.goto(`${baseURL}/sales`);
  await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
  await page.getByRole("button", { name: /New Quotation/ }).first().click();
  const salesDialog = page.getByRole("dialog");
  await expect(salesDialog).toBeVisible();
  const salesDialogBounds = await salesDialog.boundingBox();
  expect(salesDialogBounds?.width).toBeLessThanOrEqual(390);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await salesDialog.getByRole("button", { name: /Add Line/ }).click();
  await expect(salesDialog.getByRole("spinbutton")).toHaveCount(6);
  await expect(salesDialog.getByRole("spinbutton").nth(4)).toHaveValue("0");
  await page.keyboard.press("Escape");
  await expect(salesDialog).toBeHidden();

  await setLanguage("ar");
  await page.reload();
  await page.goto(`${baseURL}/purchasing/orders`);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByRole("button", { name: /إنشاء أمر شراء جديد/ }).first().click();
  const purchasingDialog = page.getByRole("dialog");
  await expect(purchasingDialog).toBeVisible();
  const purchasingDialogBounds = await purchasingDialog.boundingBox();
  expect(purchasingDialogBounds?.width).toBeLessThanOrEqual(390);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  const numberInputs = purchasingDialog.locator('input[type="number"]');
  await expect(numberInputs).toHaveCount(2);
  await expect(numberInputs.nth(1)).toHaveValue("0");
  await purchasingDialog.getByRole("button", { name: /إضافة بند توريد/ }).click();
  await expect(numberInputs).toHaveCount(4);
  await expect(numberInputs.nth(3)).toHaveValue("0");

  await numberInputs.nth(2).focus();
  await page.keyboard.press("Tab");
  await expect(numberInputs.nth(3)).toBeFocused();
  const keyboardTabReachedBuyPrice = await numberInputs.nth(3).evaluate((input) => input === document.activeElement);
  expect(keyboardTabReachedBuyPrice).toBe(true);
  await purchasingDialog.getByRole("button", { name: /حفظ كمسودة/ }).click();
  await expect(purchasingDialog.getByRole("alert")).toContainText("يجب اختيار مورد معتمد للمتابعة");
  await page.screenshot({ path: path.join(artifacts, "purchasing-entry-mobile-ar.png") });
  fs.writeFileSync(path.join(artifacts, "sales-purchasing-entry-responsive.json"), JSON.stringify({
    viewport: { width: 390, height: 844 },
    sales: { language: "en", direction: "ltr", dialogWidth: salesDialogBounds?.width, linePrice: "0", pageOverflow: false },
    purchasing: {
      language: "ar", direction: "rtl", dialogWidth: purchasingDialogBounds?.width,
      firstAndAddedBuyPrices: [await numberInputs.nth(1).inputValue(), await numberInputs.nth(3).inputValue()],
      pageOverflow: false,
      keyboardTabFromQuantityReachedBuyPrice: keyboardTabReachedBuyPrice,
      saved: false
    }
  }, null, 2));
  await page.keyboard.press("Escape");
  await expect(purchasingDialog).toBeHidden();
});

test("Sales quote authorization and repeated Purchasing draft saves retain entered details", async ({ page }) => {
  test.setTimeout(60_000);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.context().clearCookies();
  await page.addInitScript(() => localStorage.setItem("todir.ui.language", "en"));
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": ((await csrf.json()) as { token: string }).token }
  });
  expect(login.ok()).toBeTruthy();
  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context: { legalEntities: Array<{ id: string; code: string }> } };
  const main = session.context.legalEntities.find((entity) => entity.code === "MAIN");
  const secondary = session.context.legalEntities.find((entity) => entity.code === "SECONDARY");
  expect(main, "seeded Atlas MAIN entity should be available").toBeTruthy();
  expect(secondary, "seeded Atlas SECONDARY entity without a budget policy should be available").toBeTruthy();

  const saved: Array<{ module: "sales" | "purchasing"; entityId: string; id: string }> = [];
  const cleanupFixtures: Array<{ module: "sales" | "purchasing"; entityId: string; id: string }> = [];
  const interactionCounts = { salesQuoteAttempt: 1, purchasingPerDraft: 0 };
  let salesQuotationReadStatus: number | null = null;
  const startedAt = performance.now();
  try {
    // Verify the owner authorization boundary directly. This seeded identity
    // has no quotation permission; the separate browser entry journey covers
    // the accessible form without mutating a Sales record.
    await page.goto(`${baseURL}/sales`);
    const entityPicker = page.locator("#entity-select");
    if (await entityPicker.inputValue() !== main!.id) await entityPicker.selectOption(main!.id);
    const salesResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${main!.id}/quotations`);
    salesQuotationReadStatus = salesResponse.status();
    expect(salesQuotationReadStatus, "the selected seeded role currently lacks sales.quotation.read and must fail closed").toBe(403);
    await page.setViewportSize({ width: 390, height: 844 });

    await page.goto(`${baseURL}/purchasing/orders`);
    // The shell intentionally collapses the company picker on narrow screens;
    // select the authorized entity before returning to the mobile journey.
    await page.setViewportSize({ width: 1280, height: 800 });
    const purchasingEntityPicker = page.locator("#entity-select");
    if (await purchasingEntityPicker.inputValue() !== secondary!.id) await purchasingEntityPicker.selectOption(secondary!.id);
    await page.setViewportSize({ width: 390, height: 844 });
    const suppliersResponse = await page.request.get(`${baseURL}/api/v1/directory/parties?role=Supplier&page=1&pageSize=20`, {
      headers: { "X-Legal-Entity-Id": secondary!.id }
    });
    expect(suppliersResponse.ok()).toBeTruthy();
    const suppliers = await suppliersResponse.json() as { items: Array<{ id: string; displayName: string }> };
    const supplierRecord = suppliers.items.find((item) => item.id && item.displayName?.trim());
    expect(supplierRecord, "the selected entity should expose an owner-approved supplier").toBeTruthy();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    const priorDraftsResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${secondary!.id}/purchase-orders?state=Draft&page=1&pageSize=100`);
    expect(priorDraftsResponse.ok()).toBeTruthy();
    const priorDrafts = await priorDraftsResponse.json() as { items: Array<{ id: string }> };
    for (const prior of priorDrafts.items) {
      const detail = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${secondary!.id}/purchase-orders/${prior.id}`);
      if (!detail.ok()) continue;
      const order = await detail.json() as { lines: Array<{ description: string }> };
      if (order.lines.some((line) => line.description.startsWith("P4 repeated purchasing draft ")))
        cleanupFixtures.push({ module: "purchasing", entityId: secondary!.id, id: prior.id });
    }
    for (let iteration = 0; iteration < 2; iteration += 1) {
      await page.getByRole("button", { name: /إنشاء أمر شراء جديد/ }).first().click();
      const dialog = page.getByRole("dialog");
      await expect(dialog).toBeVisible();
      const supplier = dialog.getByRole("combobox").first();
      await dialog.getByRole("button", { name: /اختر خيارًا/ }).first().click();
      const supplierSearch = page.getByRole("textbox", { name: "البحث..." }).last();
      await supplierSearch.fill(supplierRecord!.displayName);
      const supplierOption = page.getByRole("listbox", { name: /Suggestions المورد/ }).last().getByRole("option", { name: supplierRecord!.displayName });
      await expect(supplierOption).toBeVisible();
      await supplierOption.click();
      const description = `P4 repeated purchasing draft ${iteration + 1}: ` + "Packaging, acceptance and delivery requirements preserved for the receiving team. ".repeat(5);
      await dialog.locator("input[type='text']").last().fill(description);
      await expect(dialog.locator("input[type='number']").nth(1)).toHaveValue("0");
      const createResponsePromise = page.waitForResponse((response) =>
        response.request().method() === "POST" && response.url().includes(`/api/v1/purchasing/legal-entities/${secondary!.id}/purchase-orders`), { timeout: 10_000 });
      await dialog.getByRole("button", { name: /حفظ كمسودة/ }).click();
      const createResponse = await createResponsePromise;
      expect(createResponse.status()).toBe(201);
      const orderId = await createResponse.json() as string;
      const fixture = { module: "purchasing" as const, entityId: secondary!.id, id: orderId };
      saved.push(fixture);
      cleanupFixtures.push(fixture);
      const detail = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${secondary!.id}/purchase-orders/${orderId}`);
      expect(detail.ok()).toBeTruthy();
      const order = await detail.json() as { state: string; documentNumber: string | null; lines: Array<{ description: string; unitCode: string }> };
      expect(order.state).toBe("Draft");
      expect(order.documentNumber).toBeNull();
      expect(order.lines[0]?.description).toBe(description.trim());
      const detailDialog = page.getByRole("dialog").last();
      await expect(detailDialog).toContainText("أمر شراء بلا رقم");
      await expect(detailDialog).toContainText(description);
      await expect(detailDialog).toContainText(order.lines[0]!.unitCode || "EA");
      const detailBounds = await detailDialog.boundingBox();
      expect(detailBounds?.width).toBeLessThanOrEqual(390);
      const longDescription = detailDialog.getByText(description, { exact: true });
      await longDescription.scrollIntoViewIfNeeded();
      await expect(longDescription).toBeInViewport();
      const longDescriptionLayout = await detailDialog.evaluate((dialog) => ({
        pageOverflow: document.documentElement.scrollWidth > window.innerWidth,
        hasContainedLineScroller: [...dialog.querySelectorAll<HTMLElement>("div")].some((element) => element.scrollWidth > element.clientWidth && getComputedStyle(element).overflowX === "auto")
      }));
      expect(longDescriptionLayout.pageOverflow).toBe(false);
      expect(longDescriptionLayout.hasContainedLineScroller).toBe(true);
      await page.screenshot({ path: path.join(artifacts, `purchasing-long-description-mobile-${iteration + 1}-ar.png`) });
      interactionCounts.purchasingPerDraft += 5;
      await page.keyboard.press("Escape");
      await expect(page.getByRole("dialog")).toHaveCount(0);
    }

    // Reuse an existing historical unnumbered PO with an owner-resolved Catalog
    // variant to check mobile SKU/UOM rendering without altering that record.
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto(`${baseURL}/sales`);
    if (await entityPicker.inputValue() !== main!.id) await entityPicker.selectOption(main!.id);
    const historicalOrdersResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${main!.id}/purchase-orders?page=1&pageSize=100`);
    expect(historicalOrdersResponse.ok()).toBeTruthy();
    const historicalOrders = await historicalOrdersResponse.json() as { items: Array<{ id: string; documentNumber: string | null }> };
    let historicalOrder: { id: string; documentNumber: string | null; lines: Array<{ productVariantId: string | null; unitCode: string | null; description: string }> } | undefined;
    for (const candidate of historicalOrders.items.filter((item) => item.documentNumber === null).slice(0, 20)) {
      const response = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${main!.id}/purchase-orders/${candidate.id}`);
      if (!response.ok()) continue;
      const detail = await response.json() as typeof historicalOrder;
      if (detail?.lines.some((line) => line.productVariantId)) { historicalOrder = detail; break; }
    }
    expect(historicalOrder, "an existing unnumbered PO with a real Catalog variant is required").toBeTruthy();
    const displayLine = historicalOrder!.lines.find((line) => line.productVariantId)!;
    const catalogIdentityResponse = await page.request.get(`${baseURL}/api/v1/catalog/resolve/${displayLine.productVariantId}`, {
      headers: { "X-Legal-Entity-Id": main!.id }
    });
    expect(catalogIdentityResponse.ok()).toBeTruthy();
    const catalogIdentity = await catalogIdentityResponse.json() as { sku: string | null };
    expect(catalogIdentity.sku, "Catalog must provide the owner SKU for a selected variant").toBeTruthy();
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${baseURL}/purchasing/orders`);
    const orderSearch = page.getByPlaceholder(/البحث برقم أمر الشراء أو المورد/);
    await orderSearch.fill(historicalOrder!.id);
    const orderTable = page.getByRole("table");
    await expect(orderTable.getByRole("row")).toHaveCount(2);
    const matchingOrderRow = orderTable.getByRole("row").nth(1);
    await expect(matchingOrderRow).toBeVisible();
    await matchingOrderRow.getByRole("button", { name: "إدارة", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeVisible();
    const historicalDialog = page.getByRole("dialog").last();
    await expect(historicalDialog).toContainText("أمر شراء بلا رقم");
    const lineRow = historicalDialog.getByRole("row").filter({ hasText: displayLine.description }).first();
    await expect(lineRow).toContainText(catalogIdentity.sku!);
    if (displayLine.unitCode) await expect(lineRow).toContainText(displayLine.unitCode);
    const skuText = lineRow.getByText(catalogIdentity.sku!, { exact: true });
    await skuText.scrollIntoViewIfNeeded();
    await expect(skuText).toBeInViewport();
    const layout = await historicalDialog.evaluate((dialog) => ({
      width: dialog.getBoundingClientRect().width,
      viewportWidth: window.innerWidth,
      pageOverflow: document.documentElement.scrollWidth > window.innerWidth,
      hasContainedLineScroller: [...dialog.querySelectorAll<HTMLElement>("div")].some((element) => element.scrollWidth > element.clientWidth && getComputedStyle(element).overflowX === "auto")
    }));
    expect(layout.width).toBeLessThanOrEqual(layout.viewportWidth);
    expect(layout.pageOverflow).toBe(false);
    expect(layout.hasContainedLineScroller).toBe(true);
    await page.screenshot({ path: path.join(artifacts, "purchasing-legacy-unnumbered-sku-uom-mobile-ar.png") });
  } finally {
    for (const fixture of cleanupFixtures.reverse()) {
      if (fixture.module === "purchasing") {
        const detailResponse = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${fixture.entityId}/purchase-orders/${fixture.id}`);
        expect(detailResponse.ok(), `test-owned PO ${fixture.id} remains readable for restoration`).toBeTruthy();
        const order = await detailResponse.json() as { version: number; state: string };
        if (order.state === "Draft") {
            const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
            expect(csrf.ok()).toBeTruthy();
            const csrfToken = ((await csrf.json()) as { token: string }).token;
            const cancel = await page.request.post(`${baseURL}/api/v1/purchasing/legal-entities/${fixture.entityId}/purchase-orders/${fixture.id}/cancel-remaining`, {
              headers: { "X-CSRF-TOKEN": csrfToken },
              data: { version: order.version, idempotencyKey: `p4-e2e-cleanup-${fixture.id}`, reason: "Acceptance fixture cleanup" }
            });
            expect(cancel.ok(), `test-owned draft ${fixture.id} should be canceled during fixture restoration`).toBeTruthy();
            const restored = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${fixture.entityId}/purchase-orders/${fixture.id}`);
            expect(restored.ok()).toBeTruthy();
            expect((await restored.json() as { state: string }).state).toBe("Cancelled");
        } else {
          expect(order.state, `test-owned PO ${fixture.id} should already be canceled`).toBe("Cancelled");
        }
      } else {
        const detailResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${fixture.entityId}/quotations/${fixture.id}`);
        if (detailResponse.ok()) {
          const quotation = await detailResponse.json() as { version: number; state: string };
          if (quotation.state === "Draft") {
            await page.request.post(`${baseURL}/api/v1/sales/legal-entities/${fixture.entityId}/quotations/${fixture.id}/cancel`, {
              data: { version: quotation.version, reason: "Acceptance fixture cleanup" }
            });
          }
        }
      }
    }
    const elapsedMs = Math.round((performance.now() - startedAt) * 100) / 100;
    fs.writeFileSync(path.join(artifacts, "repeated-entry-save-journey.json"), JSON.stringify({
      viewport: { width: 390, height: 844 },
      persistedDrafts: { sales: saved.filter((item) => item.module === "sales").length, purchasing: saved.filter((item) => item.module === "purchasing").length },
      salesQuotationReadStatus,
      browserAutomationInteractionCounts: interactionCounts,
      browserAutomationElapsedMs: elapsedMs,
      measure: "Automated browser elapsed time and interactions; not human task time",
      fixtures: cleanupFixtures.map(({ module, entityId, id }) => ({ module, entityId, id, cleanupAttempted: true, cleanupVerified: true }))
    }, null, 2));
  }
});

test("entity-scoped Development Sales identity saves, reads, repeats and cleans up quotations", async ({ page }) => {
  const email = process.env.EOE_P4_SALES_TEST_EMAIL;
  const testPassword = process.env.EOE_P4_SALES_TEST_PASSWORD;
  test.skip(!email || !testPassword, "Requires the explicitly provisioned entity-scoped EOE-P4 Sales Development identity.");
  test.setTimeout(120_000);
  fs.mkdirSync(artifacts, { recursive: true });
  originalLanguage = undefined;
  await page.setViewportSize({ width: 390, height: 844 });
  await page.context().clearCookies();
  await page.addInitScript(() => localStorage.setItem("todir.ui.language", "ar"));

  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email, password: testPassword },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();

  const preference = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (preference.ok()) originalLanguage = ((await preference.json()) as { language?: "ar" | "en" }).language;
  const preferenceCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(preferenceCsrf.ok()).toBeTruthy();
  const preferenceToken = ((await preferenceCsrf.json()) as { token: string }).token;
  const setArabic = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": preferenceToken }
  });
  expect(setArabic.ok()).toBeTruthy();

  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { tenantId: string; context: { legalEntities: Array<{ id: string; code: string }> } };
  const entity = session.context.legalEntities.find((item) => item.code === "MAIN");
  expect(entity, "the test membership is scoped to the real Atlas MAIN entity").toBeTruthy();
  const contextCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(contextCsrf.ok()).toBeTruthy();
  const contextToken = ((await contextCsrf.json()) as { token: string }).token;
  const selectedContext = await page.request.post(`${baseURL}/api/v1/context/organization`, {
    data: { legalEntityId: entity!.id, branchId: null },
    headers: { "X-CSRF-TOKEN": contextToken }
  });
  expect(selectedContext.status()).toBe(204);
  const accessResponse = await page.request.get(`${baseURL}/api/v1/authorization/effective-access?legalEntityId=${encodeURIComponent(entity!.id)}`);
  expect(accessResponse.ok()).toBeTruthy();
  const effectivePermissions = ((await accessResponse.json()) as { permissions: string[] }).permissions;
  const requiredSalesPermissions = ["sales.price_override", "sales.quotation.cancel", "sales.quotation.create", "sales.quotation.read"];
  for (const permission of [...requiredSalesPermissions, "directory.party.read"]) expect(effectivePermissions).toContain(permission);
  expect(effectivePermissions.filter((permission) => permission.startsWith("sales.")).sort()).toEqual(requiredSalesPermissions);

  const customerResponse = await page.request.get(`${baseURL}/api/v1/directory/parties?role=Customer&page=1&pageSize=20`);
  expect(customerResponse.ok()).toBeTruthy();
  const customers = await customerResponse.json() as { items: Array<{ id: string; displayName: string }> };
  const customer = customers.items.find((item) => item.id && item.displayName?.trim());
  expect(customer, "an existing authorized Directory customer is required").toBeTruthy();

  const created: Array<{ id: string; number: string; description: string; state: string; cancelStatus?: number; cleanupVerified: boolean }> = [];
  let interactionCount = 0;
  const startedAt = performance.now();
  let runPassed = false;
  try {
    await page.goto(`${baseURL}/sales/quotations`);
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("sales-quotations-page")).toBeVisible();

    for (let iteration = 0; iteration < 2; iteration += 1) {
      await page.getByRole("button", { name: /إنشاء عرض سعر جديد/ }).first().click();
      interactionCount += 1;
      const createDialog = page.getByRole("dialog").last();
      await expect(createDialog).toBeVisible();
      const customerPicker = createDialog.getByRole("combobox", { name: "العميل" });
      await customerPicker.fill(customer!.displayName);
      interactionCount += 1;
      const customerOption = page.getByRole("option").filter({ hasText: customer!.displayName }).first();
      await expect(customerOption).toBeVisible();
      await customerOption.click();
      interactionCount += 1;

      const description = `EOE P4 Sales repeated draft ${iteration + 1} ${Date.now()}`;
      await createDialog.getByPlaceholder("وصف الصنف أو الخدمة المقدمة...").fill(description);
      interactionCount += 1;
      const createResponsePromise = page.waitForResponse((response) =>
        response.request().method() === "POST" && new URL(response.url()).pathname === `/api/v1/sales/legal-entities/${entity!.id}/quotations`, { timeout: 15_000 });
      await createDialog.getByRole("button", { name: "حفظ كمسودة أولية" }).click();
      interactionCount += 1;
      const createResponse = await createResponsePromise;
      expect(createResponse.status()).toBe(201);
      const quotationId = await createResponse.json() as string;

      const persistedResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${entity!.id}/quotations/${quotationId}`);
      expect(persistedResponse.ok()).toBeTruthy();
      const quotation = await persistedResponse.json() as {
        id: string; legalEntityId: string; number: string; partyId: string; state: string; currentRevisionNumber: number;
        grossTotal: number; lines: Array<{ description: string; quantity: number; unitPrice: number }>;
      };
      expect(quotation.id).toBe(quotationId);
      expect(quotation.legalEntityId).toBe(entity!.id);
      expect(quotation.partyId).toBe(customer!.id);
      expect(quotation.number).toBeTruthy();
      expect(quotation.state).toBe("Draft");
      expect(quotation.currentRevisionNumber).toBe(1);
      expect(quotation.lines).toHaveLength(1);
      expect(quotation.lines[0]).toMatchObject({ description, quantity: 1, unitPrice: 0 });
      created.push({ id: quotationId, number: quotation.number, description, state: quotation.state, cleanupVerified: false });

      const detailDialog = page.getByRole("dialog").last();
      await expect(detailDialog).toContainText(quotation.number);
      await expect(detailDialog).toContainText(description);
      await expect(detailDialog).toContainText("مسودة");
      await page.screenshot({ path: path.join(artifacts, `sales-quotation-saved-${iteration + 1}-ar.png`) });

      const cancelResponsePromise = page.waitForResponse((response) =>
        response.request().method() === "POST" && new URL(response.url()).pathname.endsWith(`/quotations/${quotationId}/cancel`), { timeout: 15_000 });
      await detailDialog.getByRole("button", { name: "إلغاء العرض" }).click();
      const cancelResponse = await cancelResponsePromise;
      expect(cancelResponse.ok()).toBeTruthy();
      created[created.length - 1]!.cancelStatus = cancelResponse.status();
      const cancelledResponse = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${entity!.id}/quotations/${quotationId}`);
      expect(cancelledResponse.ok()).toBeTruthy();
      const cancelled = await cancelledResponse.json() as { state: string; version: number };
      expect(cancelled.state).toBe("Cancelled");
      created[created.length - 1]!.state = cancelled.state;
      created[created.length - 1]!.cleanupVerified = true;
      await detailDialog.getByRole("button", { name: "إغلاق", exact: true }).click();
      await expect(detailDialog).toBeHidden();
    }

    expect(new Set(created.map((item) => item.id)).size).toBe(2);
    runPassed = true;
  } finally {
    for (const fixture of created) {
      if (fixture.cleanupVerified) continue;
      const detail = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${entity!.id}/quotations/${fixture.id}`).catch(() => undefined);
      if (!detail?.ok()) continue;
      const quotation = await detail.json() as { state: string; version: number };
      if (quotation.state === "Draft") {
        const cleanupCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
        if (cleanupCsrf.ok()) {
          const cleanupToken = ((await cleanupCsrf.json()) as { token: string }).token;
          const cancel = await page.request.post(`${baseURL}/api/v1/sales/legal-entities/${entity!.id}/quotations/${fixture.id}/cancel`, {
            data: { version: quotation.version, reason: "EOE-P4 acceptance fixture cleanup" },
            headers: { "X-CSRF-TOKEN": cleanupToken }
          });
          fixture.cancelStatus = cancel.status();
        }
      }
      const verified = await page.request.get(`${baseURL}/api/v1/sales/legal-entities/${entity!.id}/quotations/${fixture.id}`).catch(() => undefined);
      if (verified?.ok()) {
        const final = await verified.json() as { state: string };
        fixture.state = final.state;
        fixture.cleanupVerified = final.state === "Cancelled";
      }
    }
    fs.writeFileSync(path.join(artifacts, "sales-repeated-quotation-save.json"), JSON.stringify({
      result: runPassed ? "PASS" : "FAIL",
      tenantId: session.tenantId,
      legalEntityId: entity!.id,
      authorizedCustomerId: customer!.id,
      effectiveSalesPermissions: effectivePermissions.filter((permission) => permission.startsWith("sales.")).sort(),
      savedQuotations: created,
      uniquePersistedQuotations: new Set(created.map((item) => item.id)).size,
      automatedInteractions: interactionCount,
      browserAutomationElapsedMs: Math.round((performance.now() - startedAt) * 100) / 100,
      measurementNote: "Automated browser actions and elapsed time; not human task time.",
      cleanupVerified: created.length === 2 && created.every((item) => item.cleanupVerified)
    }, null, 2));
  }
  expect(created).toHaveLength(2);
  expect(created.every((item) => item.cleanupVerified)).toBe(true);
});

test("Purchasing history does not present fabricated business events", async ({ page }) => {
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();
  const preferenceResponse = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (preferenceResponse.ok()) originalLanguage = ((await preferenceResponse.json()) as { language?: "ar" | "en" }).language;
  const languageCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(languageCsrf.ok()).toBeTruthy();
  const languageToken = ((await languageCsrf.json()) as { token: string }).token;
  const setArabic = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": languageToken }
  });
  expect(setArabic.ok()).toBeTruthy();

  await page.goto(`${baseURL}/purchasing/history`);
  await expect(page.getByTestId("purchasing-history-page")).toBeVisible();
  await expect(page.getByRole("status")).toContainText("سجل أوامر الشراء المباشر غير متاح في هذه الشاشة حالياً");
  await expect(page.getByRole("table")).toHaveCount(0);
  await expect(page.getByText("مدير المشتريات (أحمد العلي)")).toHaveCount(0);
  await expect(page.getByText("INV-SUP-2026-0001")).toHaveCount(0);
  fs.mkdirSync(artifacts, { recursive: true });
  await page.screenshot({ path: path.join(artifacts, "purchasing-history-honest-state-ar.png") });
});

test("received PO summary does not mislabel its number as a receipt document", async ({ page }) => {
  originalLanguage = undefined;
  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();
  const priorPreferences = await page.request.get(`${baseURL}/api/v1/me/preferences`);
  if (priorPreferences.ok()) originalLanguage = ((await priorPreferences.json()) as { language?: "ar" | "en" }).language;

  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context?: { legalEntities?: Array<{ id: string }> } };
  const entityId = session.context?.legalEntities?.[0]?.id;
  expect(entityId).toBeTruthy();
  const list = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders?page=1&pageSize=500`);
  expect(list.ok()).toBeTruthy();
  const orders = await list.json() as { items: Array<{ id: string; receiptState?: string; documentNumber?: string | null }> };
  let receivedOrderCount = 0;
  for (const candidate of orders.items) {
    const response = await page.request.get(`${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders/${encodeURIComponent(candidate.id)}`);
    expect(response.ok()).toBeTruthy();
    const detail = await response.json() as { receiptState: string; lines: Array<{ receivedQuantity: number }> };
    if (detail.lines.some((line) => line.receivedQuantity > 0)) {
      receivedOrderCount++;
      expect(candidate.receiptState).toBe(detail.receiptState);
    }
  }
  expect(receivedOrderCount, "canonical Development should contain a received purchase order").toBeGreaterThan(0);

  const languageCsrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(languageCsrf.ok()).toBeTruthy();
  const languageToken = ((await languageCsrf.json()) as { token: string }).token;
  const language = await page.request.patch(`${baseURL}/api/v1/me/preferences`, {
    data: { language: "ar" },
    headers: { "X-CSRF-TOKEN": languageToken }
  });
  expect(language.ok()).toBeTruthy();

  await page.goto(`${baseURL}/purchasing/orders`);
  await expect(page.locator('[data-testid="purchase-orders-page"]')).toBeVisible();
  const receivedRow = page.getByRole("row").filter({ hasText: /مستلم جزئياً|مستلم بالكامل/ }).first();
  for (let currentPage = 1; currentPage <= 5; currentPage++) {
    if (await receivedRow.count()) break;
    const next = page.getByRole("button", { name: "التالي" });
    if (await next.isDisabled()) break;
    await next.click();
  }
  await expect(receivedRow, "a real received PO should be visible in the authorized paginated list").toBeVisible();
  await receivedRow.getByRole("button", { name: "إدارة" }).click();
  const dialog = page.getByRole("dialog").last();
  await expect(dialog).toBeVisible();
  const dialogBounds = await dialog.boundingBox();
  expect(dialogBounds?.width).toBeGreaterThanOrEqual(800);
  const summaryTitle = dialog.getByText("ملخص استلام البضائع المرتبط", { exact: true });
  await expect(summaryTitle).toBeVisible();
  const summary = summaryTitle.locator("..").locator("..");
  await expect(summary).toContainText("الكمية المستلمة");
  await expect(dialog.getByText("مستند استلام المخزون", { exact: true })).toHaveCount(0);
  fs.mkdirSync(artifacts, { recursive: true });
  await summaryTitle.scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(artifacts, "purchasing-received-summary-ar.png") });
});

test("measures existing Purchasing pagination and 500-plus owner line items", async ({ page }) => {
  test.setTimeout(120_000);
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();
  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { context?: { legalEntities?: Array<{ id: string }> } };
  const entityId = session.context?.legalEntities?.[0]?.id;
  expect(entityId).toBeTruthy();

  const listUrl = (pageNumber: number, pageSize: number) => `${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders?page=${pageNumber}&pageSize=${pageSize}`;
  const firstPageResponse = await page.request.get(listUrl(1, 500));
  expect(firstPageResponse.ok()).toBeTruthy();
  const firstPage = await firstPageResponse.json() as { items: Array<{ id: string }>; totalCount: number };
  const orderIds = firstPage.items.map((item) => item.id);
  expect(orderIds.length).toBe(firstPage.totalCount);
  expect(new Set(orderIds).size).toBe(orderIds.length);

  const detailUrl = (id: string) => `${baseURL}/api/v1/purchasing/legal-entities/${encodeURIComponent(entityId!)}/purchase-orders/${encodeURIComponent(id)}`;
  let representedLineItems = 0;
  for (const id of orderIds) {
    const response = await page.request.get(detailUrl(id));
    expect(response.ok(), `Purchase order detail ${id} should load`).toBeTruthy();
    const detail = await response.json() as { lines: Array<unknown> };
    representedLineItems += detail.lines.length;
  }
  expect(representedLineItems).toBeGreaterThanOrEqual(500);

  const percentile = (samples: number[], p: number) => {
    const sorted = [...samples].sort((a, b) => a - b);
    const index = Math.ceil((p / 100) * sorted.length) - 1;
    return sorted[Math.max(0, index)] ?? 0;
  };
  const warmup = Math.min(5, orderIds.length);
  for (let i = 0; i < warmup; i += 1) await page.request.get(detailUrl(orderIds[i]!));

  const detailLatency: number[] = [];
  const detailDbCommands: number[] = [];
  const detailSamples: Array<{ purchaseOrderId: string; latencyMs: number; databaseCommandCount: number | null; responseBytes: number }> = [];
  let detailErrors = 0;
  for (let i = 0; i < 50; i += 1) {
    const purchaseOrderId = orderIds[i % orderIds.length]!;
    const started = performance.now();
    const response = await page.request.get(detailUrl(purchaseOrderId));
    const latencyMs = Math.round((performance.now() - started) * 100) / 100;
    detailLatency.push(latencyMs);
    const commandCount = Number(response.headers()["x-todir-db-commands"]);
    if (Number.isFinite(commandCount)) detailDbCommands.push(commandCount);
    detailSamples.push({ purchaseOrderId, latencyMs, databaseCommandCount: Number.isFinite(commandCount) ? commandCount : null, responseBytes: (await response.body()).byteLength });
    if (!response.ok()) detailErrors += 1;
  }

  const pageSize = 10;
  const pageCount = Math.ceil(firstPage.totalCount / pageSize);
  const pagedIds: string[] = [];
  const pageLatency: number[] = [];
  const paginationDbCommands: number[] = [];
  for (let pageNumber = 1; pageNumber <= pageCount; pageNumber += 1) {
    const response = await page.request.get(listUrl(pageNumber, pageSize));
    expect(response.ok()).toBeTruthy();
    const commandCount = Number(response.headers()["x-todir-db-commands"]);
    if (Number.isFinite(commandCount)) paginationDbCommands.push(commandCount);
    const body = await response.json() as { items: Array<{ id: string }>; totalCount: number };
    expect(body.totalCount).toBe(firstPage.totalCount);
    pagedIds.push(...body.items.map((item) => item.id));
  }
  const measuredPaginationDbCommands: number[] = [];
  let paginationErrors = 0;
  for (let i = 0; i < 50; i += 1) {
    const started = performance.now();
    const response = await page.request.get(listUrl(1 + (i % pageCount), pageSize));
    pageLatency.push(Math.round((performance.now() - started) * 100) / 100);
    const commandCount = Number(response.headers()["x-todir-db-commands"]);
    if (Number.isFinite(commandCount)) measuredPaginationDbCommands.push(commandCount);
    if (!response.ok()) paginationErrors += 1;
  }
  expect(pagedIds).toHaveLength(firstPage.totalCount);
  expect(new Set(pagedIds).size).toBe(firstPage.totalCount);

  fs.mkdirSync(path.resolve(process.cwd(), "../artifacts/performance/eoe-p4"), { recursive: true });
  fs.writeFileSync(path.resolve(process.cwd(), "../artifacts/performance/eoe-p4/purchasing-existing-500-line-items-workload.json"), JSON.stringify({
    source: "Canonical Development owner API; existing records only",
    scope: "Atlas Trading active legal entity",
    purchaseOrderCount: firstPage.totalCount,
    representedOwnerLineItems: representedLineItems,
    pagination: {
      pageSize,
      pages: pageCount,
      returnedUniquePurchaseOrders: pagedIds.length,
      p50Ms: percentile(pageLatency, 50),
      p95Ms: percentile(pageLatency, 95),
      p99Ms: percentile(pageLatency, 99),
      databaseCommandCounts: measuredPaginationDbCommands,
      errors: paginationErrors
    },
    detail: {
      warmupRequests: warmup,
      samples: detailLatency.length,
      p50Ms: percentile(detailLatency, 50),
      p95Ms: percentile(detailLatency, 95),
      p99Ms: percentile(detailLatency, 99),
      databaseCommandCounts: detailDbCommands,
      samples: detailSamples,
      errors: detailErrors
    },
    limitation: "The 500-plus item volume is existing PO line detail across the listed POs; search and pagination contain the recorded PO count, not a 500-record PO population."
  }, null, 2));
  expect(detailDbCommands).toHaveLength(50);
  expect(paginationDbCommands.length).toBeGreaterThan(0);
  expect(measuredPaginationDbCommands).toHaveLength(50);
  expect(detailErrors).toBe(0);
  expect(paginationErrors).toBe(0);
});
