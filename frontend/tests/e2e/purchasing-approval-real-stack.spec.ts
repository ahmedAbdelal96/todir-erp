import { expect, test, type Browser, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import fs from "node:fs";
import path from "node:path";
import { brotliCompressSync, gzipSync } from "node:zlib";

type BrowserRecoveryContext = {
  legalEntityId: string;
  alternateLegalEntityId: string;
  adminEmail: string;
  approverEmail: string;
  recoveryRequisitionId: string;
  browserLegacyRecoveryId: string;
  unroutedPendingCount: number;
  recoveryApproverDisplayName: string;
};

type RouteCostStart = { route: string; cache: "cold" | "warm"; navigation: "document" | "spa" };
type RouteCostMeasurement = RouteCostStart & {
  routeReadyMs: number;
  document: { responseStartMs: number; domContentLoadedMs: number; loadEventMs: number } | null;
  resources: { count: number; transferBytes: number; encodedBytes: number; files: Array<{ name: string; initiatorType: string; durationMs: number; transferBytes: number; encodedBytes: number }> };
  lazyChunks: { count: number; transferBytes: number; encodedBytes: number; files: Array<{ name: string; transferBytes: number; encodedBytes: number }> };
  api: { count: number; durationMs: number; transferBytes: number; requests: Array<{ path: string; durationMs: number; transferBytes: number }> };
};

const contextPath = process.env["TODIR_EOE_BROWSER_CONTEXT_PATH"];
const artifactDirectory = process.env["TODIR_EOE_BROWSER_ARTIFACTS"];
const artifacts = artifactDirectory ?? path.resolve(process.cwd(), "../artifacts/test-results/eoe-p101/browser");
const recovery = contextPath
  ? JSON.parse(fs.readFileSync(contextPath, "utf8")) as BrowserRecoveryContext
  : null;

test.describe("Purchasing approval lifecycle on the real stack", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);

  test("manager restores routing and successor receives, reads, and decides assigned work", async ({ page, browser }) => {
    expect(recovery).not.toBeNull();
    fs.mkdirSync(artifacts, { recursive: true });
    page.on("pageerror", (error) => console.log(`[browser-page-error] ${error.stack ?? error.message}`));
    page.on("console", (message) => {
      if (message.type() === "error") console.log(`[browser-console-error] ${message.text()}`);
    });
    page.on("requestfailed", (request) => console.log(
      `[browser-request-failed] ${request.method()} ${request.url()} ${request.failure()?.errorText ?? "unknown"}`
    ));
    page.on("response", (response) => {
      if (response.status() >= 400) console.log(`[browser-http-error] ${response.status()} ${response.url()}`);
    });
    if (process.env["TODIR_EOE_PERF_ONLY"] === "1") {
      const routeMeasurements: RouteCostMeasurement[] = [];
      routeMeasurements.push(await measureColdRoute(browser, recovery!, "responsibility", "/purchasing/settings/responsibility", recovery!.adminEmail));
      routeMeasurements.push(await measureColdRoute(browser, recovery!, "notifications", "/notifications", recovery!.approverEmail));
      routeMeasurements.push(await measureColdRoute(browser, recovery!, "my-work", "/purchasing/my-work", recovery!.approverEmail));
      const warmContext = await browser.newContext({
        baseURL: process.env["PLAYWRIGHT_BASE_URL"] ?? "http://127.0.0.1:5174"
      });
      try {
        const warmPage = await warmContext.newPage();
        await login(warmPage, recovery!, recovery!.approverEmail);
        await installRouteCostTracker(warmPage, { route: "notifications", cache: "warm", navigation: "document" });
        await warmPage.goto("/notifications");
        await waitForRouteReadiness(warmPage, "notifications");
        await beginRouteCost(warmPage, { route: "my-work", cache: "warm", navigation: "spa" });
        await warmPage.locator('a[href="/purchasing/my-work"]').last().click();
        await waitForRouteReadiness(warmPage, "my-work");
        routeMeasurements.push(await finishRouteCost(warmPage));
        await beginRouteCost(warmPage, { route: "notifications", cache: "warm", navigation: "spa" });
        await warmPage.locator("a.notification-bell").click();
        await waitForRouteReadiness(warmPage, "notifications");
        routeMeasurements.push(await finishRouteCost(warmPage));
      } finally {
        await warmContext.close();
      }
      fs.writeFileSync(path.join(artifacts, "frontend-load-costs.json"), JSON.stringify({
        measurement: "production build; fresh authenticated browser contexts for cold documents; isolated PerformanceResourceTiming deltas for each route; readiness awaited through route-specific UI assertions",
        completedAt: new Date().toISOString(),
        routeMeasurements,
        productionBundle: readProductionBundleCosts()
      }, null, 2));
      return;
    }
    await login(page, recovery!);
    await installRouteCostTracker(page, { route: "responsibility", cache: "cold", navigation: "document" });
    await page.setViewportSize({ width: 1440, height: 1000 });
    await page.goto("/purchasing/settings/responsibility");
    await waitForRouteReadiness(page, "responsibility");
    const frontendLoadCosts: RouteCostMeasurement[] = [await finishRouteCost(page)];
    const responsibilityHistoryRequests: string[] = [];
    page.on("request", (request) => {
      if (request.url().includes("/approval-responsibility/history")) responsibilityHistoryRequests.push(request.url());
    });

    await expect(page.getByRole("heading", { name: "مسؤوليات الاعتماد", level: 1 })).toBeVisible();
    const entitySelector = page.getByLabel("الشركة");
    await expect(entitySelector).toBeVisible();
    await entitySelector.selectOption(recovery!.alternateLegalEntityId);
    await expect(entitySelector).toHaveValue(recovery!.alternateLegalEntityId);
    await expect(page.getByRole("heading", { name: "مسؤوليات الاعتماد", level: 1 })).toBeVisible();
    await entitySelector.selectOption(recovery!.legalEntityId);
    await expect(entitySelector).toHaveValue(recovery!.legalEntityId);
    await expect(page.getByRole("heading", { name: "مسؤوليات الاعتماد", level: 1 })).toBeVisible();
    await expect(page.locator("body")).not.toContainText("الكيان القانوني");
    await expect(page.getByText(/إصدار الإسناد|assignment version/i)).toHaveCount(0);
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await assertTopbarNoOverlap(page);
    await expect(page.getByRole("heading", { name: "طلبات معلّقة بلا مسؤول اعتماد حالي" })).toBeVisible();
    await expect(page.getByRole("alert").getByText(new RegExp(`\\b${recovery!.unroutedPendingCount}\\b`))).toBeVisible();
    await expect(page.getByRole("button", { name: "تعيين مسؤول اعتماد" })).toBeVisible();
    const notificationBell = page.locator("a.notification-bell");
    await beginRouteCost(page, { route: "notifications", cache: "warm", navigation: "spa" });
    await notificationBell.click();
    await waitForRouteReadiness(page, "notifications");
    frontendLoadCosts.push(await finishRouteCost(page));
    await beginRouteCost(page, { route: "responsibility", cache: "warm", navigation: "spa" });
    await page.goBack();
    await waitForRouteReadiness(page, "responsibility");
    frontendLoadCosts.push(await finishRouteCost(page));
    await expect.poll(() => responsibilityHistoryRequests.some((url) => new URL(url).searchParams.get("pageSize") === "10")).toBe(true);
    const auditSection = page.locator("section[aria-labelledby]").filter({ has: page.getByRole("heading", { name: "سجل التغييرات" }) });
    await expect(auditSection.locator("ol")).toBeVisible();
    const auditMetrics = await auditSection.locator("ol").evaluate((list) => ({
      entries: list.children.length,
      gap: Number.parseFloat(getComputedStyle(list).rowGap)
    }));
    expect(auditMetrics.entries).toBeLessThanOrEqual(10);
    expect(auditMetrics.gap).toBeLessThanOrEqual(10);
    expect((await new AxeBuilder({ page }).analyze()).violations.map(({ id, impact }) => ({ id, impact }))).toEqual([]);
    await assertNoHorizontalOverflow(page);
    await page.screenshot({ path: path.join(artifacts, "responsibility-recovery-ar-desktop.png"), fullPage: true });

    await page.setViewportSize({ width: 768, height: 1024 });
    await expect(page.getByRole("heading", { name: "مسؤوليات الاعتماد", level: 1 })).toBeVisible();
    await assertNoHorizontalOverflow(page);
    await assertTopbarNoOverlap(page);
    await expect(page.getByTestId("mobile-context-summary")).toBeHidden();
    await page.screenshot({ path: path.join(artifacts, "responsibility-recovery-ar-tablet.png"), fullPage: true });
    await page.setViewportSize({ width: 1440, height: 1000 });

    await setLanguage(page, "en");
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await assertTopbarNoOverlap(page);
    await expect(page.getByRole("heading", { name: "Approval responsibilities", level: 1 })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Pending requests need a current approver" })).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "responsibility-recovery-en-desktop.png"), fullPage: true });

    await setLanguage(page, "ar");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.getByRole("heading", { name: "طلبات معلّقة بلا مسؤول اعتماد حالي" })).toBeVisible();
    await assertTopbarNoOverlap(page);
    await assertNoHorizontalOverflow(page);
    await page.screenshot({ path: path.join(artifacts, "responsibility-recovery-ar-mobile.png"), fullPage: true });

    await page.setViewportSize({ width: 1440, height: 1000 });
    const assignmentTrigger = page.getByRole("button", { name: "تعيين مسؤول اعتماد" });
    const candidatesRoute = "**/api/v1/purchasing/legal-entities/*/approval-responsibility/candidates?*";
    let keepCandidateRequestFailing = true;
    await page.route(candidatesRoute, async (route) => {
      if (keepCandidateRequestFailing) {
        await route.fulfill({ status: 503, contentType: "application/json", body: JSON.stringify({ error: "temporary acceptance failure" }) });
        return;
      }
      await route.continue();
    });
    await assignmentTrigger.focus();
    await page.keyboard.press("Enter");
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    expect(await dialog.evaluate((element) => element.contains(document.activeElement))).toBe(true);
    await page.keyboard.press("Shift+Tab");
    expect(await dialog.evaluate((element) => element.contains(document.activeElement))).toBe(true);
    await expect(dialog.getByRole("heading", { name: "تغيير المسؤولية" })).toBeVisible();
    await expect(dialog.getByRole("alert")).toBeVisible();
    const retryCandidates = dialog.getByRole("button", { name: "إعادة المحاولة", exact: true });
    await expect(retryCandidates).toBeEnabled();
    keepCandidateRequestFailing = false;
    await retryCandidates.click();
    const recoverySearch = dialog.getByRole("searchbox", { name: "البحث عن الأشخاص" });
    await recoverySearch.fill(recovery!.recoveryApproverDisplayName);
    const recoveredCandidate = dialog.locator("label").filter({ hasText: recovery!.recoveryApproverDisplayName })
      .locator('input[type="radio"]');
    await expect(recoveredCandidate).toBeEnabled();
    await page.unroute(candidatesRoute);
    await page.keyboard.press("Escape");
    await expect(dialog).toHaveCount(0);
    await expect(assignmentTrigger).toBeFocused();
    await page.keyboard.press("Enter");
    const activeDialog = page.getByRole("dialog");
    await expect(activeDialog).toBeVisible();
    const candidateSearch = activeDialog.getByRole("searchbox", { name: "البحث عن الأشخاص" });
    await candidateSearch.fill(recovery!.recoveryApproverDisplayName);
    const approverChoice = activeDialog.locator("label").filter({ hasText: recovery!.recoveryApproverDisplayName })
      .locator('input[type="radio"]');
    await expect(approverChoice).toBeEnabled();
    await approverChoice.focus();
    await page.keyboard.press("Space");
    await expect(approverChoice).toBeChecked();
    await activeDialog.getByLabel("سبب التغيير").fill("استعادة مسؤولية طلبات الشراء");
    const saveAssignment = activeDialog.getByRole("button", { name: "حفظ الإسناد" });
    await saveAssignment.focus();
    await page.keyboard.press("Enter");

    await expect(page.getByRole("heading", { name: "طلبات معلّقة بلا مسؤول اعتماد حالي" })).toHaveCount(0);
    await expect(page.getByText(recovery!.recoveryApproverDisplayName, { exact: true })).toBeVisible();
    await assertNoHorizontalOverflow(page);
    await page.screenshot({ path: path.join(artifacts, "responsibility-recovered-ar-desktop.png"), fullPage: true });

    const legacyRecoverySection = page.locator("section[aria-labelledby='legacy-approval-recovery-title']");
    await expect(legacyRecoverySection.getByRole("heading", { name: "طلبات تاريخية بلا سجل اعتماد" })).toBeVisible();
    const legacyRecoverAction = legacyRecoverySection.getByRole("button", { name: "مراجعة الاستعادة" });
    await expect(legacyRecoverAction).toBeVisible();
    await legacyRecoverAction.click();
    const legacyRecoveryDialog = page.getByRole("dialog");
    await expect(legacyRecoveryDialog.getByRole("heading", { name: "استعادة مسار الاعتماد" })).toBeVisible();
    const recoveryAccessibilityTree = await legacyRecoveryDialog.ariaSnapshot();
    expect(recoveryAccessibilityTree).toContain("استعادة مسار الاعتماد");
    expect(recoveryAccessibilityTree).toContain('textbox "سبب الاستعادة"');
    expect(recoveryAccessibilityTree).toContain("button");
    const legacyReason = legacyRecoveryDialog.getByLabel("سبب الاستعادة");
    await legacyRecoveryDialog.getByRole("button", { name: "استعادة الاعتماد المعلّق" }).click();
    await expect(legacyRecoveryDialog.getByRole("alert")).toHaveText("أدخل سببًا قبل استعادة مسار الاعتماد.");
    await legacyReason.fill("استعادة سجل الاعتماد مع الحفاظ على منشئ الطلب");
    await expect(legacyRecoveryDialog.getByRole("alert")).toHaveCount(0);
    expect(await new AxeBuilder({ page }).analyze()).toMatchObject({ violations: [] });
    await legacyRecoveryDialog.getByRole("button", { name: "استعادة الاعتماد المعلّق" }).click();
    await expect(legacyRecoveryDialog).toHaveCount(0);
    await expect(legacyRecoverySection.getByText("لا توجد طلبات تاريخية معلّقة تحتاج إلى استعادة الاعتماد.")).toBeVisible();
    expect(await page.locator("body").innerText()).not.toContain(recovery!.browserLegacyRecoveryId);

    const finalConfiguration = await page.request.get(
      `/api/v1/purchasing/legal-entities/${recovery!.legalEntityId}/approval-responsibility`
    );
    expect(finalConfiguration.ok()).toBeTruthy();
    const configuration = await finalConfiguration.json() as { unroutedPendingCount: number; routingStatus: string };
    expect(configuration.routingStatus).toBe("Configured");
    expect(configuration.unroutedPendingCount).toBe(0);

    await login(page, recovery!, recovery!.approverEmail);
    await expect.poll(async () => {
      const inbox = await page.request.get(`/api/v1/notifications?legalEntityId=${recovery!.legalEntityId}&pageSize=50`);
      if (!inbox.ok()) return false;
      const payload = await inbox.json() as { items: Array<{ ownerEntityId: string }> };
      return payload.items.some((item) => item.ownerEntityId === recovery!.recoveryRequisitionId);
    }, { timeout: 90_000 }).toBe(true);
    frontendLoadCosts.push(await measureColdRoute(browser, recovery!, "notifications", "/notifications", recovery!.approverEmail));
    frontendLoadCosts.push(await measureColdRoute(browser, recovery!, "my-work", "/purchasing/my-work", recovery!.approverEmail));
    await page.goto("/notifications");
    await expect(page.getByRole("heading", { name: "الإشعارات", level: 1 })).toBeVisible();
    const notificationBadge = notificationBell.locator("span[aria-live='polite']");
    await expect(notificationBadge).toBeVisible();
    const badgeGeometry = await notificationBell.evaluate((bell) => {
      const host = bell.getBoundingClientRect();
      const badge = bell.querySelector("span[aria-live='polite']")!.getBoundingClientRect();
      return { within: badge.top >= host.top && badge.left >= host.left && badge.bottom <= host.bottom && badge.right <= host.right };
    });
    expect(badgeGeometry.within).toBe(true);
    const workHref = `/purchasing/my-work?requisition=${recovery!.recoveryRequisitionId}`;
    const notificationWorkLink = page.locator(`a[href="${workHref}"]`);
    const notificationArticle = page.locator("article").filter({ has: notificationWorkLink });
    await expect(notificationArticle).toBeVisible({ timeout: 90_000 });
    await expect(notificationArticle.getByText("غير مقروء", { exact: true })).toBeVisible();
    await expect(notificationArticle.getByText("طلب شراء داخلي أُرسل للاعتماد", { exact: true })).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations.map(({ id, impact }) => ({ id, impact }))).toEqual([]);
    await page.screenshot({ path: path.join(artifacts, "purchasing-notification-ar.png"), fullPage: true });
    const crossTab = await page.context().newPage();
    await crossTab.goto("/notifications");
    const crossTabArticle = crossTab.locator("article").filter({ has: crossTab.locator(`a[href="${workHref}"]`) });
    await expect(crossTabArticle.getByText("غير مقروء", { exact: true })).toBeVisible();
    await notificationArticle.getByRole("button", { name: "تحديد كمقروء" }).click();
    await expect(notificationArticle.getByText("مقروء", { exact: true })).toBeVisible();
    await expect(crossTabArticle.getByText("مقروء", { exact: true })).toBeVisible({ timeout: 10_000 });
    await beginRouteCost(page, { route: "my-work", cache: "warm", navigation: "spa" });
    await notificationWorkLink.click();
    await expect(page).toHaveURL(new RegExp(`/purchasing/my-work\\?requisition=${recovery!.recoveryRequisitionId}$`));
    await expect(page.getByRole("heading", { name: "أعمالي", level: 1 })).toBeVisible();
    const deepLinkDecisionDialog = page.getByRole("dialog");
    await expect(deepLinkDecisionDialog.getByRole("heading", { name: "مراجعة طلب شراء داخلي" })).toBeVisible();
    frontendLoadCosts.push(await finishRouteCost(page));
    await page.keyboard.press("Escape");
    await expect(deepLinkDecisionDialog).toHaveCount(0);
    const targetWorkCard = page.locator("article").filter({ has: page.getByText("مستلزمات تشغيل للمكتب", { exact: true }) });
    await expect(targetWorkCard).toHaveCount(1);
    const reviewAction = targetWorkCard.getByRole("button", { name: "مراجعة", exact: true });
    await expect(reviewAction).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "purchasing-my-work-ar.png"), fullPage: true });
    await reviewAction.click();
    const decisionDialog = page.getByRole("dialog");
    await expect(decisionDialog.getByRole("heading", { name: "مراجعة طلب شراء داخلي" })).toBeVisible();
    const decisionReason = decisionDialog.getByLabel("السبب (مطلوب)");
    const approveDecision = decisionDialog.getByRole("button", { name: "اعتماد", exact: true });
    await approveDecision.focus();
    await page.keyboard.press("Enter");
    await expect(decisionDialog.getByRole("alert")).toBeVisible();
    await decisionReason.fill("اعتماد الطلب بعد استعادة المسؤولية");
    await expect(decisionReason).toHaveValue("اعتماد الطلب بعد استعادة المسؤولية");
    await expect(decisionDialog.getByRole("alert")).toHaveCount(0);
    const accessibility = await new AxeBuilder({ page }).analyze();
    expect(accessibility.violations.map(({ id, impact, description }) => ({ id, impact, description }))).toEqual([]);
    await decisionReason.focus();
    const fieldPresentation = await decisionReason.evaluate((element) => {
      const style = getComputedStyle(element);
      return { color: style.color, backgroundColor: style.backgroundColor, opacity: style.opacity, visibility: style.visibility };
    });
    expect(fieldPresentation.visibility).toBe("visible");
    expect(Number(fieldPresentation.opacity)).toBeGreaterThan(0);
    expect(fieldPresentation.color).not.toBe(fieldPresentation.backgroundColor);
    await decisionReason.evaluate((element) => new Promise<void>((resolve) => {
      requestAnimationFrame(() => requestAnimationFrame(() => resolve()));
    }));
    await page.screenshot({ path: path.join(artifacts, "purchasing-decision-ar.png"), fullPage: true });
    await approveDecision.focus();
    await page.keyboard.press("Enter");
    await expect(decisionDialog).toHaveCount(0);
    const completedWork = await page.request.get(
      `/api/v1/purchasing/legal-entities/${recovery!.legalEntityId}/my-work/${recovery!.recoveryRequisitionId}`
    );
    expect(completedWork.status()).toBe(404);
    await page.goto(`/purchasing/my-work?requisition=${recovery!.recoveryRequisitionId}`);
    await expect(page.getByText("لم يعد هذا العمل بانتظار قرارك.")).toBeVisible();
    await expect(page.getByText("لا توجد أعمال بانتظار قرارك.")).toHaveCount(0);
    await page.screenshot({ path: path.join(artifacts, "purchasing-my-work-complete-ar.png"), fullPage: true });
    await beginRouteCost(page, { route: "notifications", cache: "warm", navigation: "spa" });
    await notificationBell.click();
    await waitForRouteReadiness(page, "notifications");
    frontendLoadCosts.push(await finishRouteCost(page));
    const retainedWorkLink = page.locator(`a[href="${workHref}"]`);
    const retainedNotification = page.locator("article").filter({ has: retainedWorkLink });
    await expect(retainedNotification).toBeVisible();
    await expect(retainedNotification.getByText("مقروء", { exact: true })).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "purchasing-notification-read-history-ar.png"), fullPage: true });

    await page.getByRole("button", { name: "قائمة المستخدم: مسؤول النظام" }).click();
    await page.getByRole("menuitem", { name: "تسجيل الخروج" }).click();
    await expect(page.getByRole("heading", { name: "تسجيل الدخول" })).toBeVisible();
    await crossTab.goto("/notifications");
    await expect(crossTab.getByRole("heading", { name: "تسجيل الدخول" })).toBeVisible();
    await crossTab.close();
    fs.writeFileSync(path.join(artifacts, "frontend-load-costs.json"), JSON.stringify({
      measurement: "production build; isolated per-navigation PerformanceResourceTiming delta; readiness awaited through route-specific UI assertions",
      completedAt: new Date().toISOString(),
      routeMeasurements: frontendLoadCosts,
      productionBundle: readProductionBundleCosts()
    }, null, 2));
  });
});

async function login(page: Page, context: BrowserRecoveryContext, email: string = context.adminEmail): Promise<void> {
  await page.context().clearCookies();
  const csrf = await page.request.get("/api/v1/auth/csrf");
  expect(csrf.ok()).toBeTruthy();
  const csrfToken = ((await csrf.json()) as { token: string }).token;
  const password = process.env["TODIR_ACCEPTANCE_PASSWORD"] ?? process.env["SEED_DEFAULT_PASSWORD"];
  if (!password) throw new Error("SEED_DEFAULT_PASSWORD is required for the isolated Purchasing real-stack acceptance.");
  const response = await page.request.post("/api/v1/auth/login", {
    data: { email, password },
    headers: { "X-CSRF-TOKEN": csrfToken }
  });
  expect(response.ok()).toBeTruthy();
  await setLanguage(page, "ar");
  await page.addInitScript((legalEntityId: string) => {
    window.localStorage.setItem("todir_active_legal_entity_id", legalEntityId);
    window.localStorage.setItem("todir.ui.language", "ar");
  }, context.legalEntityId);
}

async function setLanguage(page: Page, language: "ar" | "en"): Promise<void> {
  const csrf = await page.request.get("/api/v1/auth/csrf");
  expect(csrf.ok()).toBeTruthy();
  const csrfToken = ((await csrf.json()) as { token: string }).token;
  const response = await page.request.patch("/api/v1/me/preferences", {
    data: { language },
    headers: { "X-CSRF-TOKEN": csrfToken }
  });
  expect(response.ok()).toBeTruthy();
  if (page.url() !== "about:blank") await page.reload();
}

async function assertNoHorizontalOverflow(page: Page): Promise<void> {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
  expect(overflow).toBe(false);
}

async function installRouteCostTracker(page: Page, initial: RouteCostStart): Promise<void> {
  const lazyChunkPaths = readDynamicChunkPaths();
  await page.addInitScript(({ start, lazyChunkPaths }: { start: RouteCostStart; lazyChunkPaths: string[] }) => {
    type Active = RouteCostStart & { startedAt: number };
    type Tracker = { begin: (next: RouteCostStart) => void; finish: () => RouteCostMeasurement };
    const host = window as Window & { __eoeRouteCost?: Tracker };
    let active: Active = { ...start, startedAt: performance.now() };
    host.__eoeRouteCost = {
      begin(next) { active = { ...next, startedAt: performance.now() }; },
      finish() {
        const now = performance.now();
        const resources = (performance.getEntriesByType("resource") as PerformanceResourceTiming[])
          .filter((entry) => active.navigation === "document" || entry.startTime >= active.startedAt)
          .map((entry) => ({
            path: new URL(entry.name, location.href).pathname,
            initiatorType: entry.initiatorType,
            durationMs: entry.duration,
            transferBytes: entry.transferSize,
            encodedBytes: entry.encodedBodySize
          }));
        const apiResources = resources.filter((entry) => entry.path.startsWith("/api/"));
        const chunks = resources.filter((entry) => lazyChunkPaths.includes(entry.path));
        const navigation = active.navigation === "document"
          ? performance.getEntriesByType("navigation")[0] as PerformanceNavigationTiming | undefined
          : undefined;
        return {
          route: active.route,
          cache: active.cache,
          navigation: active.navigation,
          routeReadyMs: Math.round(now - active.startedAt),
          document: navigation ? {
            responseStartMs: Math.round(navigation.responseStart),
            domContentLoadedMs: Math.round(navigation.domContentLoadedEventEnd),
            loadEventMs: Math.round(navigation.loadEventEnd)
          } : null,
          resources: {
            count: resources.length,
            transferBytes: resources.reduce((sum, entry) => sum + entry.transferBytes, 0),
            encodedBytes: resources.reduce((sum, entry) => sum + entry.encodedBytes, 0),
            files: resources.map((entry) => ({
              name: entry.path,
              initiatorType: entry.initiatorType,
              durationMs: Math.round(entry.durationMs),
              transferBytes: entry.transferBytes,
              encodedBytes: entry.encodedBytes
            }))
          },
          lazyChunks: {
            count: chunks.length,
            transferBytes: chunks.reduce((sum, entry) => sum + entry.transferBytes, 0),
            encodedBytes: chunks.reduce((sum, entry) => sum + entry.encodedBytes, 0),
            files: chunks.map((entry) => ({
              name: entry.path.split("/").pop() ?? entry.path,
              transferBytes: entry.transferBytes,
              encodedBytes: entry.encodedBytes
            }))
          },
          api: {
            count: apiResources.length,
            durationMs: Math.round(apiResources.reduce((sum, entry) => sum + entry.durationMs, 0)),
            transferBytes: apiResources.reduce((sum, entry) => sum + entry.transferBytes, 0),
            requests: apiResources.map((entry) => ({
              path: entry.path,
              durationMs: Math.round(entry.durationMs),
              transferBytes: entry.transferBytes
            }))
          }
        };
      }
    };
  }, { start: initial, lazyChunkPaths });
}

async function beginRouteCost(page: Page, start: RouteCostStart): Promise<void> {
  await page.evaluate((next: RouteCostStart) => {
    const tracker = (window as Window & { __eoeRouteCost?: { begin: (value: RouteCostStart) => void } }).__eoeRouteCost;
    if (!tracker) throw new Error("Route cost tracker was not installed before navigation.");
    tracker.begin(next);
  }, start);
}

async function finishRouteCost(page: Page): Promise<RouteCostMeasurement> {
  return page.evaluate(() => {
    const tracker = (window as Window & { __eoeRouteCost?: { finish: () => RouteCostMeasurement } }).__eoeRouteCost;
    if (!tracker) throw new Error("Route cost tracker is unavailable after route readiness.");
    return tracker.finish();
  });
}

async function measureColdRoute(
  browser: Browser,
  context: BrowserRecoveryContext,
  route: string,
  url: string,
  email: string
): Promise<RouteCostMeasurement> {
  const browserContext = await browser.newContext({
    baseURL: process.env["PLAYWRIGHT_BASE_URL"] ?? "http://127.0.0.1:5174"
  });
  try {
    const coldPage = await browserContext.newPage();
    await login(coldPage, context, email);
    await installRouteCostTracker(coldPage, { route, cache: "cold", navigation: "document" });
    await coldPage.goto(url);
    await waitForRouteReadiness(coldPage, route);
    return await finishRouteCost(coldPage);
  } finally {
    await browserContext.close();
  }
}

async function waitForRouteReadiness(page: Page, route: string): Promise<void> {
  if (route === "responsibility") {
    await expect(page.getByRole("heading", { name: "مسؤوليات الاعتماد", level: 1 })).toBeVisible();
    await expect(page.getByRole("heading", { name: /طلبات معلّقة بلا مسؤول اعتماد حالي|مسؤول واحد/ })).toBeVisible();
    await expect(page.getByRole("button", { name: /تعيين مسؤول اعتماد|تغيير المسؤولية/ })).toBeVisible();
    return;
  }
  if (route === "notifications") {
    await expect(page.getByRole("heading", { name: "الإشعارات", level: 1 })).toBeVisible();
    await expect.poll(async () =>
      (await page.locator("article").count()) > 0 || await page.getByText("لا توجد إشعارات.", { exact: true }).isVisible()
    ).toBe(true);
    return;
  }
  await expect(page.getByRole("heading", { name: "أعمالي", level: 1 })).toBeVisible();
  await expect(page.locator("article").filter({ hasText: /مستلزمات تشغيل للمكتب|Screen reader acceptance work item/ })).toBeVisible();
}

function readProductionBundleCosts(): Array<{ name: string; bytes: number; gzipBytes: number; brotliBytes: number }> {
  const assetRoot = path.resolve(process.cwd(), "dist/assets");
  if (!fs.existsSync(assetRoot)) throw new Error("Production bundle is missing; frontend costs require a production build.");
  return fs.readdirSync(assetRoot).filter((name) => /\.(?:m?js|css)$/i.test(name)).map((name) => {
    const contents = fs.readFileSync(path.join(assetRoot, name));
    return {
      name,
      bytes: contents.byteLength,
      gzipBytes: gzipSync(contents).byteLength,
      brotliBytes: brotliCompressSync(contents).byteLength
    };
  }).sort((left, right) => right.bytes - left.bytes);
}

function readDynamicChunkPaths(): string[] {
  const manifestPath = path.resolve(process.cwd(), "dist/.vite/manifest.json");
  if (!fs.existsSync(manifestPath)) throw new Error("Vite production manifest is missing; lazy chunk costs cannot be identified.");
  const manifest = JSON.parse(fs.readFileSync(manifestPath, "utf8")) as Record<string, {
    file: string;
    isDynamicEntry?: boolean;
    css?: string[];
  }>;
  const paths = new Set<string>();
  for (const entry of Object.values(manifest)) {
    if (!entry.isDynamicEntry) continue;
    paths.add(`/${entry.file}`);
    for (const stylesheet of entry.css ?? []) paths.add(`/${stylesheet}`);
  }
  return [...paths];
}

async function assertTopbarNoOverlap(page: Page): Promise<void> {
  const overlaps = await page.locator(".topbar").evaluate((topbar) => {
    const items = Array.from(topbar.querySelectorAll(
      ".topbar-brand-group > *, .topbar-command-trigger, .context-controls > *, .mobile-context-summary"
    ))
      .filter((element) => getComputedStyle(element).display !== "none")
      .map((element) => element.getBoundingClientRect())
      .filter((rect) => rect.width > 0 && rect.height > 0);
    return items.some((left, index) => items.slice(index + 1).some((right) =>
      left.left < right.right - 1 && right.left < left.right - 1 && left.top < right.bottom - 1 && right.top < left.bottom - 1
    ));
  });
  expect(overlaps).toBe(false);
}
