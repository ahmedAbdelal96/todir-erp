import { expect, test, type Page } from "@playwright/test";
import { execFileSync } from "node:child_process";

const entityId = process.env["INVENTORY_INTELLIGENCE_ACCEPTANCE_ENTITY_ID"];
const password = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? "TodirDev2026!";
const seededEntityId = entityId ?? "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const apiOrigin = process.env["INVENTORY_INTELLIGENCE_API_URL"] ?? "http://127.0.0.1:5080";
const apiUrl = (path: string) => `${apiOrigin}${path}`;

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
    let runPosts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) runPosts++;
    });

    await page.goto("/inventory/analysis");
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: "تحليل المخزون", exact: true })).toBeVisible();
    expect(runPosts).toBe(0);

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
    const asOfDate = new Date().toISOString().slice(0, 10);
    const fromDate = new Date(`${asOfDate}T00:00:00.000Z`);
    fromDate.setUTCDate(fromDate.getUTCDate() - 29);
    const requestBody = {
      legalEntityId: seededEntityId,
      branchId: null,
      partyIds: null,
      asOfDate,
      dueBefore: null,
      pageSize: 100,
      code: "inventory-intelligence",
      fromDate: fromDate.toISOString().slice(0, 10),
      toDate: asOfDate,
      dateBasis: "DocumentDate",
      warehouseId: null,
      expiryHorizonDays: 30,
      includeFinancialValues: access.permissions.includes("*") || access.permissions.includes("admin") || access.permissions.includes("analysis.inventory-intelligence.value.read")
    };
    expect(requestBody.includeFinancialValues).toBe(true);

    const valueFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text || '|' || w.id::text || '|' || w.default_location_id::text || '|' || p.display_name
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
        join business_inventory.warehouse w on w.legal_entity_id='${seededEntityId}' and w.status='Active' and w.default_location_id is not null
       where (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
       order by v.id limit 1;
    `).trim().split("|");
    expect(valueFixture.length).toBe(5);
    const [valueProductId, valueUomId, valueWarehouseId, valueLocationId, valueProductName] = valueFixture as [string, string, string, string, string];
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
    const independentlyPostedValue = entityResult.inventory?.metrics.find((metric) => metric.code === "carrying-value-by-product" && metric.subjectLabel === valueProductName);
    expect(independentlyPostedValue, `Entity-scope metrics for ${valueProductName}: ${JSON.stringify(entityResult.inventory?.metrics.filter((metric) => metric.code.includes("value")))}`).toBeDefined();
    expect(Number(independentlyPostedValue!.amount)).toBe(21.25);
    expect(independentlyPostedValue!.currencyCode).toBe("EGP");
    const replay = await page.request.post(apiUrl("/api/v1/analysis/runs"), {
      data: requestBody,
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId, "Idempotency-Key": concurrentKeys[1]! }
    });
    expect(replay.status()).toBe(202);
    expect(await replay.json()).toMatchObject({ runId: concurrentRunId, existing: true, status: "Completed" });

    let runPosts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && request.url().endsWith("/api/v1/analysis/runs")) runPosts++;
    });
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

    const resultResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(resultResponse.ok()).toBeTruthy();
    const result = await resultResponse.json() as { inventory?: { readOnly: boolean; populationBoundaryProven: boolean; branchId: string | null; includeFinancialValues: boolean; suppressedMetrics: readonly string[]; metrics: readonly { code: string; subjectLabel?: string | null; amount: string | number; currencyCode?: string | null }[]; unavailableSources: readonly string[] }; sourceMetadata?: readonly { sourceId: string }[] };
    expect(result.inventory?.readOnly).toBe(true);
    expect(result.inventory?.populationBoundaryProven).toBe(true);
    expect(result.inventory?.metrics.length).toBeGreaterThan(0);
    expect(result.inventory?.includeFinancialValues).toBe(true);
    expect(result.inventory?.unavailableSources).not.toContain("sales.confirmed-demand");
    expect(result.sourceMetadata?.some((source) => source.sourceId === "sales.confirmed-demand")).toBe(true);
    if (result.inventory?.branchId) {
      expect(result.inventory.suppressedMetrics).toContain("warehouse_carrying_value");
      expect(result.inventory.metrics.some((metric) => metric.code === "carrying-value-by-product")).toBe(false);
    }

    const recommendationResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(recommendationResponse.ok()).toBeTruthy();
    const recommendations = await recommendationResponse.json() as readonly { id: string; version: number; evidenceReferences?: readonly string[] }[];
    const evidenceResponse = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/evidence?pageSize=500`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(evidenceResponse.ok()).toBeTruthy();
    const evidencePage = await evidenceResponse.json() as { items: readonly { sourceType: string; sourceItemId: string }[]; nextCursor?: string | null };
    expect(evidencePage.items.length).toBeLessThanOrEqual(500);
    expect(evidencePage.nextCursor ?? null).toBeNull();
    const persistedEvidence = new Set(evidencePage.items.map((item) => `${item.sourceType}|${item.sourceItemId}|as-of`));
    for (const recommendation of recommendations) {
      expect(recommendation.evidenceReferences?.length ?? 0).toBeGreaterThan(0);
      for (const reference of recommendation.evidenceReferences ?? []) expect(persistedEvidence.has(reference)).toBe(true);
    }

    await page.goto(`/inventory/analysis?runId=${runId}`);
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    await expect(page.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 30_000 });
    const productFilter = page.getByLabel("ابحث عن صنف في هذه النتيجة");
    await productFilter.fill("A4 Copy Paper");
    await expect(page.getByText(/A4 Copy Paper 80 gsm/).first()).toBeVisible();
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
    expect(runPosts).toBe(1);
    await productFilter.clear();
    expect(await page.locator("html").getAttribute("dir")).toBe("rtl");
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.getByText("أحدث نتيجة محفوظة", { exact: true }).scrollIntoViewIfNeeded();
    await page.screenshot({ path: testInfo.outputPath("inventory-intelligence-ar-desktop.png"), fullPage: false });
    await page.getByText("ما يستحق المراجعة", { exact: true }).scrollIntoViewIfNeeded();
    await page.screenshot({ path: testInfo.outputPath("inventory-intelligence-ar-recommendations.png"), fullPage: false });

    await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
    await expect(page.getByRole("heading", { name: "Inventory Intelligence", exact: true })).toBeVisible();
    expect(await page.locator("html").getAttribute("dir")).toBe("ltr");
    await page.getByText("Latest saved result", { exact: true }).scrollIntoViewIfNeeded();
    await page.screenshot({ path: testInfo.outputPath("inventory-intelligence-en-desktop.png"), fullPage: false });

    await page.getByRole("button", { name: "Switch to Arabic" }).click();
    await expect(page.getByRole("heading", { name: "تحليل المخزون", exact: true })).toBeVisible();
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByTestId("inventory-intelligence-page")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await page.getByText("أحدث نتيجة محفوظة", { exact: true }).scrollIntoViewIfNeeded();
    await page.screenshot({ path: testInfo.outputPath("inventory-intelligence-ar-mobile.png"), fullPage: false });

    expect(recommendations.length).toBeGreaterThan(0);
    const review = page.waitForResponse((response) => response.request().method() === "POST" && /\/api\/v1\/analysis\/recommendations\/[^/]+\/review$/.test(response.url()));
    await page.getByRole("button", { name: "اعتماد للمتابعة", exact: true }).first().click();
    expect((await review).status()).toBe(204);
    const reviewed = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
    expect(reviewed.ok()).toBeTruthy();
    expect((await reviewed.json() as readonly { status: string }[]).some((recommendation) => recommendation.status === "Accepted")).toBe(true);
    console.log("Inventory Intelligence persisted review for run", runId);

    const refreshResponsePromise = page.waitForResponse((response) => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
    await page.getByTestId("inventory-analysis-run").click();
    const refreshResponse = await refreshResponsePromise;
    expect(refreshResponse.status()).toBe(202);
    const cancelledRun = await refreshResponse.json() as { runId: string };
    expect(cancelledRun.runId).not.toBe(runId);
    const cancellation = await page.request.post(apiUrl(`/api/v1/analysis/runs/${cancelledRun.runId}/cancel`), {
      headers: { "X-CSRF-TOKEN": csrfToken, "X-Legal-Entity-Id": seededEntityId }
    });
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
    console.log("Inventory Intelligence cancelled refresh preserved prior run", runId, "cancelled", cancelledRun.runId);

    await page.setViewportSize({ width: 1280, height: 800 });
    const warehouseName = executeDisposableAdminSql(`select name from business_inventory.warehouse where id='${valueWarehouseId}'`).trim();
    const warehouseSelect = page.getByText("المستودع", { exact: true }).locator("..").locator("..").getByRole("button");
    await warehouseSelect.click();
    await page.getByRole("option", { name: warehouseName, exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`warehouseId=${valueWarehouseId}`));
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
    expect(issue.status()).toBe(201);
    const issueResult = await issue.json() as { operationId: string };
    const movementRequestBody = requestBody;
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
    // A separate non-valuated product isolates movement classification from Sales' unsupported return-cost allocation.
    const returnProductFixture = executeDisposableAdminSql(`
      select v.id::text || '|' || pu.uom_id::text
        from foundation_catalog.product_variant v
        join foundation_catalog.product_template p on p.tenant_id=v.tenant_id and p.id=v.product_template_id
        join foundation_catalog.product_uom pu on pu.tenant_id=v.tenant_id and pu.variant_id=v.id and pu.is_base and pu.status='Active'
        join foundation_catalog.product_visibility visibility on visibility.tenant_id=p.tenant_id and visibility.template_id=p.id
       where (visibility.scope_type='TenantWide' or (visibility.scope_type='LegalEntity' and visibility.legal_entity_id='${seededEntityId}'))
         and not exists(select 1 from business_inventory.product_inventory_profile ip where ip.tenant_id=v.tenant_id and ip.legal_entity_id='${seededEntityId}' and ip.product_variant_id=v.id)
       order by v.id limit 1;
    `).trim().split("|");
    expect(returnProductFixture.length).toBe(2);
    const [returnProductId, returnUomId] = returnProductFixture as [string, string];
    const returnProfile = await movementPage.request.put(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/profiles/${returnProductId}`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: returnProductId, state: "StockTracked", tracking: "Quantity", valuation: "NonValuated",
        costing: null, negativeStock: "Disallow", defaultWarehouseId: valueWarehouseId, reservationMode: "Advisory" }
    });
    expect(returnProfile.status(), await returnProfile.text()).toBe(200);
    const returnOpening = await movementPage.request.post(apiUrl(`/api/v1/inventory/legal-entities/${seededEntityId}/receipts/confirm`), {
      headers: { "X-CSRF-TOKEN": movementCsrf, "X-Legal-Entity-Id": seededEntityId },
      data: { productVariantId: returnProductId, warehouseId: valueWarehouseId, locationId: valueLocationId,
        enteredUomId: returnUomId, enteredQuantity: 1, operationalDate: asOfDate, postingDate: asOfDate,
        idempotencyKey: `inventory-intelligence-return-stock-${crypto.randomUUID()}`, sourceModule: "inventory", sourceDocumentId: crypto.randomUUID(), status: "Available" }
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
    const returnResponse = await salesPost(`${salesRoot}/returns`, { legalEntityId: seededEntityId, partyId,
      sourceDocumentId: orderId, sourceDocumentType: "SalesOrder", reason: "Inventory source classification",
      lines: [{ sourceLineId: orderLineId, productVariantId: returnProductId, quantity: 1, description: "Returned quantity",
        unitOfMeasureId: returnUomId, warehouseId: valueWarehouseId, locationId: valueLocationId, stockStatus: "Available" }]
    }, 201);
    const returnId = await returnResponse.json() as string;
    let returnView = await salesGet(`${salesRoot}/returns/${returnId}`);
    await salesPost(`${salesRoot}/returns/${returnId}/approve`, { version: returnView.version, idempotencyKey: crypto.randomUUID() }, 200);
    returnView = await salesGet(`${salesRoot}/returns/${returnId}`);
    await salesPost(`${salesRoot}/returns/${returnId}/execute`, { version: returnView.version, idempotencyKey: crypto.randomUUID() }, 200);
    expect(executeDisposableAdminSql(`select count(*) from business_inventory.inventory_operation where legal_entity_id='${seededEntityId}' and source_module='sales' and source_document_id='${returnId}' and operation_type='Return' and status='Confirmed'`).trim()).toBe("1");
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
    expect(returnsInUnit(transferredMetrics as typeof issuedMetrics)).toBe(returnsInUnit(issuedMetrics) + 1);
    console.log("Inventory Intelligence issue, reversal, sales return and transfer classification", issueRunId, returnId, transferRunId);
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
          'analysis.inventory-intelligence.run.create','analysis.inventory-intelligence.value.read',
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
      const scopedResultUrl = `/api/v1/analysis/runs/${runId}/result`;
      const visibleResult = await scopedPage!.request.get(apiUrl(scopedResultUrl), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleResult.status()).toBe(200);
      const visibleEvidence = await scopedPage!.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/evidence?pageSize=10`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleEvidence.status()).toBe(200);
      const visibleRecommendations = await scopedPage!.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/recommendations`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(visibleRecommendations.status()).toBe(200);

      const scopedCsrf = await scopedPage!.request.get(apiUrl("/api/v1/auth/csrf"));
      const scopedCsrfToken = ((await scopedCsrf.json()) as { token: string }).token;
      await scopedPage!.goto(`/inventory/analysis?runId=${runId}`);
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
      const failedSubmission = scopedPage!.waitForResponse(response => response.request().method() === "POST" && response.url().endsWith("/api/v1/analysis/runs"));
      await scopedPage!.getByTestId("inventory-analysis-run").click();
      const failedRefreshResponse = await failedSubmission;
      expect(failedRefreshResponse.status()).toBe(202);
      const failedRefresh = await failedRefreshResponse.json() as { runId: string };
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible();
      executeDisposableAdminSql(`DELETE FROM platform.role_permission WHERE role_id='${roleId}' AND permission_code='inventory.stock.read';`);
      await expect.poll(async () => {
        const response = await page.request.get(apiUrl(`/api/v1/analysis/runs/${failedRefresh.runId}`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
        if (!response.ok()) return `http-${response.status()}`;
        const state = await response.json() as { status: string; failureCode?: string | null };
        return `${state.status}|${state.failureCode ?? ""}`;
      }, { timeout: 60_000, intervals: [500, 1_000, 2_000] }).toBe("Failed|analysis.authorization_revoked");
      await expect(scopedPage!.getByText("أحدث نتيجة محفوظة", { exact: true })).toBeVisible({ timeout: 20_000 });
      const preservedPriorResult = await page.request.get(apiUrl(`/api/v1/analysis/runs/${runId}/result`), { headers: { "X-Legal-Entity-Id": seededEntityId } });
      expect(preservedPriorResult.status()).toBe(200);
      expect(((await preservedPriorResult.json()) as { runId: string }).runId).toBe(runId);
      console.log("Inventory Intelligence authorization-failed refresh preserved prior completed result", runId, "failed", failedRefresh.runId);

      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}';`);
      for (const resource of [scopedResultUrl, `/api/v1/analysis/runs/${runId}/evidence?pageSize=10`, `/api/v1/analysis/runs/${runId}/recommendations`]) {
        const denied = await scopedPage!.request.get(apiUrl(resource), { headers: { "X-Legal-Entity-Id": seededEntityId } });
        expect(denied.status(), `Revoked Inventory Intelligence access must deny ${resource}`).toBe(403);
      }
      const foreignEntity = "bbdcc188-1acc-805e-8721-f43308540a4d";
      const crossScope = await scopedPage!.request.get(apiUrl(scopedResultUrl), { headers: { "X-Legal-Entity-Id": foreignEntity } });
      expect(crossScope.status()).toBe(403);
      const deniedReview = await scopedPage!.request.post(apiUrl(`/api/v1/analysis/recommendations/${recommendations[0]!.id}/review`), {
        headers: { "X-CSRF-TOKEN": scopedCsrfToken, "X-Legal-Entity-Id": seededEntityId },
        data: { decision: "Accept", note: "permission revocation acceptance", expectedVersion: recommendations[0]!.version }
      });
      expect(deniedReview.status()).toBe(403);
      console.log("Inventory Intelligence result/evidence/recommendation access revoked and cross-entity scope denied for run", runId);
    } finally {
      executeDisposableAdminSql(`DELETE FROM platform.membership_role_assignment WHERE role_id='${roleId}'; DELETE FROM platform.role_permission WHERE role_id='${roleId}'; DELETE FROM platform.role WHERE id='${roleId}';`);
      await scopedPage?.close();
    }
  });
});
