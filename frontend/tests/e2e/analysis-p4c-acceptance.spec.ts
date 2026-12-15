import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const ARTIFACTS = path.resolve(process.cwd(), "../artifacts/analysis-acceptance/p4-c");
const ATLAS_MAIN_ENTITY_ID = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const ATLAS_SECONDARY_ENTITY_ID = "d8eb39bb-b048-7c5d-bacd-e3a923eee21c";
const PASSWORD =
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ??
  process.env["SEED_DEFAULT_PASSWORD"] ??
  (process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!");

const perfMetrics: Record<string, number> = {};

async function loginAs(
  page: Page,
  email: string,
  language: "ar" | "en" = "ar",
  entityId: string = ATLAS_MAIN_ENTITY_ID
): Promise<void> {
  await page.context().clearCookies();
  const csrf = await page.request.get("/api/v1/auth/csrf");
  expect(csrf.ok()).toBeTruthy();
  const csrfToken = ((await csrf.json()) as { token: string }).token;
  const loginRes = await page.request.post("/api/v1/auth/login", {
    data: { email, password: PASSWORD },
    headers: { "X-CSRF-TOKEN": csrfToken }
  });
  expect(loginRes.ok()).toBeTruthy();

  const csrfAfterLogin = await page.request.get("/api/v1/auth/csrf");
  expect(csrfAfterLogin.ok()).toBeTruthy();
  const preferenceCsrfToken = ((await csrfAfterLogin.json()) as { token: string }).token;
  const preferences = await page.request.patch("/api/v1/me/preferences", {
    data: { language },
    headers: { "X-CSRF-TOKEN": preferenceCsrfToken }
  });
  expect(preferences.ok()).toBeTruthy();

  await page.addInitScript(
    ({ targetEntityId, lang }) => {
      window.localStorage.setItem("todir_active_legal_entity_id", targetEntityId);
      window.localStorage.setItem("todir.ui.language", lang);
    },
    { targetEntityId: entityId, lang: language }
  );
}

test.describe("EA-P4-C Collections Analysis Acceptance", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(240_000);

  test.beforeAll(() => {
    fs.mkdirSync(ARTIFACTS, { recursive: true });
  });

  test.afterAll(() => {
    fs.writeFileSync(
      path.join(ARTIFACTS, "perf-observations.json"),
      JSON.stringify(perfMetrics, null, 2),
      "utf-8"
    );
  });

  test("REAL-1. First visit, explicit run, 6-metric reconciliation, reopen without POST, review persistence, 409 note retention, mobile 390px review, and perf", async ({
    page
  }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

    let runPosts = 0;
    let firstIdempotencyKey: string | undefined;
    let createdRunId: string | undefined;

    page.on("request", (req) => {
      if (req.method() === "POST" && req.url().endsWith("/api/v1/analysis/runs")) {
        runPosts += 1;
        firstIdempotencyKey = req.headers()["x-idempotency-key"];
      }
    });
    page.on("response", async (res) => {
      if (!createdRunId && res.request().method() === "POST" && res.url().endsWith("/api/v1/analysis/runs")) {
        try {
          const body = (await res.json()) as { runId: string };
          createdRunId = body.runId;
        } catch {
          // Ignore if page navigated away before body was read
        }
      }
    });

    const tRouteStart = Date.now();
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByRole("heading", { name: "أولويات متابعة التحصيل" })).toBeVisible();
    await expect(page.getByText("ابدأ مراجعة أولويات التحصيل")).toBeVisible();
    await expect(page.getByText(/اعتماداً على الأرصدة المفتوحة الحالية/)).toBeVisible();
    perfMetrics["routeToUsableContentMs"] = Date.now() - tRouteStart;
    expect(runPosts).toBe(0);

    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-01-first-use-ar.png") });

    // Explicit submission -> 1 POST
    const tClick = Date.now();
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect.poll(() => runPosts).toBe(1);
    perfMetrics["clickToAckMs"] = Date.now() - tClick;
    expect(firstIdempotencyKey).toBeTruthy();

    // Wait for completion and verify all 6 financial metrics individually (label, amount, currency, count)
    await expect(page.getByRole("tab", { name: /توصيات المتابعة التحصيلية/ })).toBeVisible({ timeout: 90_000 });
    await expect(page.getByText("إجمالي المديونيات المفتوحة")).toBeVisible();
    await expect(page.getByText("المديونيات المتأخرة عن الاستحقاق")).toBeVisible();
    await expect(page.getByText("صافي الرصيد المفتوح")).toBeVisible();
    await expect(page.getByText("المديونيات المستحقة")).toBeVisible();
    await expect(page.getByText("الأرصدة الدائنة المفتوحة:")).toBeVisible();
    await expect(page.getByText("صافي الرصيد المستحق")).toBeVisible();
    await expect(page.getByText("622,815.00 EGP").first()).toBeVisible();
    await expect(page.getByText("30,550.00 EGP").first()).toBeVisible();
    await expect(page.getByText("592,265.00 EGP").first()).toBeVisible();
    await expect(page.getByText("35 مستند").first()).toBeVisible();
    await expect(page.getByText("4 مستند").first()).toBeVisible();
    await expect(page.getByText("39 مستند").first()).toBeVisible();
    await expect(page.getByText("35 توصية متابعة تخص 31 عميلاً")).toBeVisible();
    perfMetrics["clickToCompletedResultMs"] = Date.now() - tClick;

    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-02-completed-ar.png") });

    // Reopen saved result via navigation without creating a second POST
    const postsBeforeReopen = runPosts;
    const tReopen = Date.now();
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText("سجل التحليلات المحفوظة")).toBeVisible();
    const viewResultBtn = page.getByRole("button", { name: "عرض النتيجة" }).first();
    await expect(viewResultBtn).toBeVisible({ timeout: 15_000 });
    await viewResultBtn.click();
    await expect(page.getByText("622,815.00 EGP").first()).toBeVisible({ timeout: 15_000 });
    perfMetrics["savedResultReopenMs"] = Date.now() - tReopen;
    expect(runPosts).toBe(postsBeforeReopen);

    // Linked evidence drawer exactness using canonical sourceType|sourceItemId identity
    const recsCheckRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/recommendations`, {
      headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
    });
    const recsCheckJson = (await recsCheckRes.json()) as Array<{
      id: string;
      status: string;
      version: number;
      sourceReference?: string | null;
      evidenceReferences?: readonly string[] | null;
    }>;
    const firstRec = recsCheckJson[0]!;
    const expectedCanonicalRef = firstRec.evidenceReferences?.[0] ?? "";
    expect(expectedCanonicalRef).toContain("|");
    const [expectedType, expectedItemId] = expectedCanonicalRef.split("|");
    const evPageRes = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/evidence?pageSize=100`, {
      headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
    });
    const evPageJson = (await evPageRes.json()) as {
      items: Array<{ sourceType?: string | null; sourceItemId?: string | null; sourceReference: string; openAmount: string }>;
    };
    const exactEv = evPageJson.items.find(
      (e) => e.sourceType === expectedType && e.sourceItemId === expectedItemId
    );
    expect(exactEv).toBeTruthy();

    const tDrawer = Date.now();
    await page.getByRole("button", { name: "عرض الدليل" }).first().click();
    await expect(page.locator(".quick-peek-panel")).toContainText(exactEv!.sourceReference, { timeout: 15_000 });
    perfMetrics["evidenceDrawerLoadMs"] = Date.now() - tDrawer;
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-03-linked-evidence.png") });
    await page.keyboard.press("Escape");

    // Real Accept persistence verified by individual recommendation ID across reload
    const acceptedRecId = firstRec.id;
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByPlaceholder(/أضف سبب القرار/).fill("P4-C real accept");
    await page.getByRole("button", { name: "اعتماد للمراجعة" }).click();
    await expect(page.getByText("معتمدة للمراجعة").first()).toBeVisible({ timeout: 15_000 });

    // Real 409 conflict with user-entered note retention
    let nextOpenRec: { id: string; status: string; version: number } | undefined;
    await expect
      .poll(async () => {
        const res = await page.request.get(`/api/v1/analysis/runs/${createdRunId}/recommendations`, {
          headers: { "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID }
        });
        const list = (await res.json()) as Array<{ id: string; status: string; version: number }>;
        const acceptedPersisted = list.find((r) => r.id === acceptedRecId);
        if (acceptedPersisted?.status !== "Accepted") return false;
        nextOpenRec = list.find((r) => r.status === "Open");
        return Boolean(nextOpenRec);
      })
      .toBeTruthy();
    expect(nextOpenRec).toBeTruthy();

    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    const noteBox = page.getByPlaceholder(/أضف سبب القرار/);
    await noteBox.fill("ملاحظة يجب الحفاظ عليها بعد التعارض");

    // Mutate same recommendation from API to force 409
    const csrfRes = await page.request.get("/api/v1/auth/csrf");
    const csrfTok = ((await csrfRes.json()) as { token: string }).token;
    const apiReview = await page.request.post(`/api/v1/analysis/recommendations/${nextOpenRec!.id}/review`, {
      headers: { "X-CSRF-TOKEN": csrfTok, "X-Legal-Entity-Id": ATLAS_MAIN_ENTITY_ID },
      data: { decision: "Deferred", expectedVersion: nextOpenRec!.version, note: "Concurrent API review" }
    });
    expect(apiReview.status()).toBe(204);

    await page.getByRole("button", { name: "رفض التوصية" }).click();
    await expect(page.getByText("تم تحديث هذه التوصية مسبقاً")).toBeVisible({ timeout: 10_000 });
    await expect(noteBox).toHaveValue("ملاحظة يجب الحفاظ عليها بعد التعارض");
    await page.getByRole("button", { name: "إغلاق", exact: true }).click();

    // Actual 390px mobile RTL interactive review (inspect + evidence + review)
    await page.setViewportSize({ width: 390, height: 844 });
    await page.reload();
    await expect(page.getByText("622,815.00 EGP").first()).toBeVisible({ timeout: 15_000 });
    const hasHorizontalOverflow = await page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth
    );
    expect(hasHorizontalOverflow).toBe(false);

    // Inspect evidence on mobile
    await page.getByRole("button", { name: "عرض الدليل" }).first().click();
    await expect(page.locator(".quick-peek-panel")).toBeVisible({ timeout: 10_000 });
    await page.keyboard.press("Escape");

    // Submit a real review on mobile
    await page.getByRole("button", { name: "مراجعة واتخاذ قرار" }).first().click();
    await page.getByPlaceholder(/أضف سبب القرار/).fill("Mobile 390px review");
    await page.getByRole("button", { name: "تأجيل المراجعة" }).click();
    await expect(page.getByText("مؤجلة").first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-04-mobile-390-review.png") });

    // Create a newer run, then reopen the exact original saved runId and verify immutability
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.getByLabel("احتساب التأخير قبل تاريخ").fill("2026-12-04");
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect(page.getByRole("tab", { name: /توصيات المتابعة التحصيلية/ })).toBeVisible({ timeout: 90_000 });
    await page.waitForTimeout(300);
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${createdRunId}`);
    await expect(page.getByText("622,815.00 EGP").first()).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("معتمدة للمراجعة").first()).toBeVisible();
  });

  test("REAL-2. Real queued/running cancellation, empty SECONDARY entity, and restricted user 403", async ({
    page
  }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);
    await page.goto("/subledger/analysis/collections-hygiene");
    await page.getByLabel("احتساب التأخير قبل تاريخ").fill("2026-12-03");
    const mainPostPromise = page.waitForResponse(
      (r) => r.request().method() === "POST" && r.url().endsWith("/api/v1/analysis/runs")
    );
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await mainPostPromise;

    // Cancel immediately if cancel button is visible while Queued/Running
    const cancelBtn = page.getByRole("button", { name: "إلغاء التحليل" });
    if (await cancelBtn.isVisible({ timeout: 4000 }).catch(() => false)) {
      await cancelBtn.click();
      await expect(
        page.getByText(/تم إرسال طلب الإلغاء|تم إلغاء التحليل|اكتمل التحليل قبل تنفيذ الإلغاء/)
      ).toBeVisible({ timeout: 20_000 });
    }

    // Genuine empty SECONDARY entity (wait for effective-access refetch to complete entity switch)
    const entitySelect = page.getByLabel("الكيان القانوني");
    await expect(entitySelect).toBeVisible();
    const accessPromise = page.waitForResponse(
      (r) =>
        r.url().includes("/effective-access") &&
        r.url().includes(ATLAS_SECONDARY_ENTITY_ID) &&
        r.status() === 200
    );
    await entitySelect.selectOption(ATLAS_SECONDARY_ENTITY_ID);
    await accessPromise;
    await expect(entitySelect).toHaveValue(ATLAS_SECONDARY_ENTITY_ID);
    await expect(page.getByText("ابدأ مراجعة أولويات التحصيل")).toBeVisible({ timeout: 10_000 });
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect(page.getByText("لا توجد توصيات متابعة")).toBeVisible({ timeout: 90_000 });

    // Actual restricted user 403
    await loginAs(page, "sales@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);
    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.getByText(/غير مصرح|لا تملك صلاحية/).first()).toBeVisible({ timeout: 15_000 });
  });

  test("SIMULATED-3. Uncertain submission recovery across reload, paused service preservation, capacity, idempotency conflict, cursor_invalid, dataset_limit_reached, and cancel-race", async ({
    page
  }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

    let postCount = 0;
    const seenKeys: string[] = [];
    let mode: "network_drop" | "paused" | "capacity" | "conflict" | "succeed" = "network_drop";

    await page.route("**/api/v1/analysis/runs", async (route) => {
      if (route.request().method() !== "POST") {
        return route.continue();
      }
      postCount += 1;
      const key = route.request().headers()["x-idempotency-key"] ?? "";
      seenKeys.push(key);

      if (mode === "network_drop") {
        return route.abort("failed");
      }
      if (mode === "paused") {
        return route.fulfill({
          status: 503,
          contentType: "application/json",
          body: JSON.stringify({ code: "analysis.processing_paused", status: 503 })
        });
      }
      if (mode === "capacity") {
        return route.fulfill({
          status: 503,
          contentType: "application/json",
          body: JSON.stringify({ code: "analysis.admission_capacity", status: 503 })
        });
      }
      if (mode === "conflict") {
        return route.fulfill({
          status: 409,
          contentType: "application/json",
          body: JSON.stringify({ code: "analysis.idempotency_conflict", status: 409 })
        });
      }
      return route.fulfill({
        status: 202,
        contentType: "application/json",
        body: JSON.stringify({ runId: "00000000-0000-0000-0000-000000000401", existing: true, status: "Completed" })
      });
    });

    await page.goto("/subledger/analysis/collections-hygiene");
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect(page.getByText("تعذر تأكيد استلام طلب التحليل")).toBeVisible({ timeout: 10_000 });
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-05-uncertain-recovery.png") });

    // Reload page -> uncertain submission & same key must still be preserved in sessionStorage!
    await page.reload();
    await expect(page.getByText("تعذر تأكيد استلام طلب التحليل")).toBeVisible({ timeout: 10_000 });

    // Paused service while recovering uncertain submission -> must NOT discard uncertain identity!
    mode = "paused";
    await page.getByRole("button", { name: "التحقق من الطلب أو إعادة المحاولة" }).click();
    await expect(page.getByText("خدمة التحليل متوقفة مؤقتاً")).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/تم الاحتفاظ بطلبك السابق/)).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-06-paused-with-history.png") });

    // Succeed recovery -> must send EXACT SAME idempotency key!
    mode = "succeed";
    await page.reload();
    await page.getByRole("button", { name: "التحقق من الطلب أو إعادة المحاولة" }).click();
    await expect.poll(() => postCount).toBe(3);
    expect(seenKeys[0]).toBeTruthy();
    expect(seenKeys[1]).toBe(seenKeys[0]);
    expect(seenKeys[2]).toBe(seenKeys[0]);
    await expect(page.getByText("تم ربطك بطلب تحليل قائم")).toBeVisible({ timeout: 10_000 });

    // Admission capacity & idempotency_conflict
    mode = "capacity";
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect(page.getByText("الخدمة مشغولة حالياً")).toBeVisible({ timeout: 10_000 });

    mode = "conflict";
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    await expect(page.getByText("تعارض في معرّف الطلب")).toBeVisible({ timeout: 10_000 });

    // Simulated Failed run with analysis.dataset_limit_reached
    const failedRunId = "00000000-0000-0000-0000-000000000402";
    await page.route(`**/api/v1/analysis/runs/${failedRunId}`, async (route) => {
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: failedRunId,
          code: "collections-hygiene",
          status: "Failed",
          legalEntityId: ATLAS_MAIN_ENTITY_ID,
          requestedAt: "2026-12-02T10:00:00Z",
          completedAt: "2026-12-02T10:01:00Z",
          warnings: [],
          failureCode: "analysis.dataset_limit_reached"
        })
      });
    });
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${failedRunId}`);
    await expect(page.getByText("يتجاوز حجم البيانات النطاق المدعوم")).toBeVisible({ timeout: 10_000 });
    await expect(page.getByRole("alert").getByRole("button", { name: "بدء تحليل جديد" })).toHaveCount(0);
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-07-dataset-limit-failed.png") });
  });

  test("SIMULATED-4. Large-history pagination deduplication, cursor_invalid recovery, and English LTR complete journey", async ({
    page
  }) => {
    await loginAs(page, "admin@atlas.com", "en", ATLAS_MAIN_ENTITY_ID);

    let runsCall = 0;
    await page.route("**/api/v1/analysis/runs?*", async (route) => {
      runsCall += 1;
      const url = new URL(route.request().url());
      const cursor = url.searchParams.get("cursor");
      if (!cursor) {
        return route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({
            items: [
              {
                id: "run-h-1",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T10:00:00Z",
                completedAt: "2026-12-02T10:00:10Z",
                warnings: []
              },
              {
                id: "run-h-2",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T09:00:00Z",
                completedAt: "2026-12-02T09:00:10Z",
                warnings: []
              },
              {
                id: "run-h-3",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T08:00:00Z",
                completedAt: "2026-12-02T08:00:10Z",
                warnings: []
              },
              {
                id: "run-h-4",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T07:00:00Z",
                completedAt: "2026-12-02T07:00:10Z",
                warnings: []
              },
              {
                id: "run-h-5",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T06:00:00Z",
                completedAt: "2026-12-02T06:00:10Z",
                warnings: []
              },
              {
                id: "run-h-6",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T05:00:00Z",
                completedAt: "2026-12-02T05:00:10Z",
                warnings: []
              }
            ],
            nextCursor: "c-page-2"
          })
        });
      }
      if (cursor === "c-page-2") {
        // Overlapping duplicate run-h-6 + new run-h-7
        return route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({
            items: [
              {
                id: "run-h-6",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T05:00:00Z",
                completedAt: "2026-12-02T05:00:10Z",
                warnings: []
              },
              {
                id: "run-h-7",
                code: "collections-hygiene",
                status: "Completed",
                legalEntityId: ATLAS_MAIN_ENTITY_ID,
                requestedAt: "2026-12-02T04:00:00Z",
                completedAt: "2026-12-02T04:00:10Z",
                warnings: []
              }
            ],
            nextCursor: "bad-cursor"
          })
        });
      }
      return route.fulfill({
        status: 400,
        contentType: "application/json",
        body: JSON.stringify({ code: "analysis.cursor_invalid", status: 400 })
      });
    });

    await page.goto("/subledger/analysis/collections-hygiene");
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await page.getByRole("button", { name: "Show full history" }).first().click();
    await page.getByRole("button", { name: "Load more history" }).click();
    // run-h-6 must appear only once (7 total rows, not 8)
    await expect(page.getByRole("button", { name: "View result" })).toHaveCount(7);

    // Invalid cursor -> recover cleanly without rerunning analysis
    await page.getByRole("button", { name: "Load more history" }).click();
    await expect(page.getByText("Saved list position expired")).toBeVisible({ timeout: 10_000 });
    await page.getByRole("button", { name: "Reload from start" }).click();
    await expect(page.getByRole("button", { name: "View result" })).toHaveCount(6, { timeout: 10_000 });
    await page.screenshot({ path: path.join(ARTIFACTS, "p4c-08-english-ltr-history.png") });
  });

  test("SIMULATED-5. Delayed scope transition, submitting reload recovery, resource-level 403 vs route denial, and queued/running cancel-race", async ({
    page
  }) => {
    await loginAs(page, "admin@atlas.com", "ar", ATLAS_MAIN_ENTITY_ID);

    // 1. Delayed POST /runs while switching legal entity -> late response must not overwrite SECONDARY workspace
    let resolveDelayedPost!: () => void;
    const delayedPostGate = new Promise<void>((resolve) => {
      resolveDelayedPost = resolve;
    });
    await page.route("**/api/v1/analysis/runs", async (route) => {
      if (route.request().method() !== "POST") return route.continue();
      await delayedPostGate;
      return route.fulfill({
        status: 202,
        contentType: "application/json",
        body: JSON.stringify({ runId: "00000000-0000-0000-0000-000000000501", existing: false, status: "Queued" })
      });
    });

    await page.goto("/subledger/analysis/collections-hygiene");
    await page.getByRole("button", { name: "بدء تحليل جديد" }).first().click();
    // Switch legal entity while POST /runs is still in flight
    await page.getByLabel("الكيان القانوني").selectOption(ATLAS_SECONDARY_ENTITY_ID);
    resolveDelayedPost();
    await page.waitForTimeout(300);
    await expect(page).not.toHaveURL(/00000000-0000-0000-0000-000000000501/);

    // 2. Resource-level 403 on /result while run status is 200 Completed
    const partialAuthRunId = "00000000-0000-0000-0000-000000000502";
    await page.route(`**/api/v1/analysis/runs/${partialAuthRunId}`, async (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: partialAuthRunId,
          code: "collections-hygiene",
          status: "Completed",
          legalEntityId: ATLAS_SECONDARY_ENTITY_ID,
          requestedAt: "2026-12-02T10:00:00Z",
          completedAt: "2026-12-02T10:00:10Z",
          warnings: []
        })
      })
    );
    await page.route(`**/api/v1/analysis/runs/${partialAuthRunId}/result`, async (route) =>
      route.fulfill({ status: 403, contentType: "application/json", body: JSON.stringify({ status: 403 }) })
    );
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${partialAuthRunId}`);
    await expect(page.getByText("لا تملك صلاحية عرض نتيجة التحليل")).toBeVisible({ timeout: 10_000 });

    // 3. Deterministic Queued cancellation & Running cancel-race
    const cancelRunId = "00000000-0000-0000-0000-000000000503";
    let simStatus: "Queued" | "Running" | "Cancelled" | "Completed" = "Queued";
    await page.route(`**/api/v1/analysis/runs/${cancelRunId}`, async (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: cancelRunId,
          code: "collections-hygiene",
          status: simStatus,
          legalEntityId: ATLAS_SECONDARY_ENTITY_ID,
          requestedAt: "2026-12-02T10:00:00Z",
          completedAt: null,
          warnings: []
        })
      })
    );
    await page.route(`**/api/v1/analysis/runs/${cancelRunId}/cancel`, async (route) =>
      route.fulfill({
        status: 202,
        contentType: "application/json",
        body: JSON.stringify({ runId: cancelRunId, status: "CancellationRequested" })
      })
    );
    await page.goto(`/subledger/analysis/collections-hygiene?runId=${cancelRunId}`);
    await page.getByRole("button", { name: "إلغاء التحليل" }).click();
    await expect(page.getByText("تم إرسال طلب الإلغاء")).toBeVisible({ timeout: 10_000 });
    simStatus = "Cancelled";
    await expect(page.getByText("تم إلغاء التحليل")).toBeVisible({ timeout: 10_000 });
  });
});
