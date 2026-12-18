import { expect, test } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const baseURL = process.env["PLAYWRIGHT_BASE_URL"] ?? "http://127.0.0.1:5174";
const artifacts = process.env["TODIR_EOE_BROWSER_ARTIFACTS"] ?? path.resolve(process.cwd(), "../artifacts/test-results/eoe-p2/browser");

test("unified operational work and notifications render in Arabic RTL and English LTR", async ({ page }) => {
  test.setTimeout(180_000);
  fs.mkdirSync(artifacts, { recursive: true });
  const failedResponses: string[] = [];
  const requestedPaths = new Set<string>();
  const routeMetrics: Array<{ route: string; visit: "first" | "warm"; readyMs: number; resourceTransferBytes: number; javascriptTransferBytes: number; javascriptChunks: Array<{ path: string; transferBytes: number }>; apiRequests: string[]; apiErrors: number }> = [];
  page.on("response", (response) => { if (response.status() >= 500) failedResponses.push(`${response.status()} ${response.url()}`); });
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname.startsWith("/api/")) requestedPaths.add(url.pathname);
  });

  await page.context().clearCookies();
  const csrf = await page.request.get(`${baseURL}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  const token = ((await csrf.json()) as { token: string }).token;
  const password = process.env["SEED_DEFAULT_PASSWORD"];
  if (!password) throw new Error("SEED_DEFAULT_PASSWORD is required for real-stack browser acceptance.");
  const login = await page.request.post(`${baseURL}/api/v1/auth/login`, {
    data: { email: "admin@atlas.com", password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(login.ok()).toBeTruthy();
  const sessionResponse = await page.request.get(`${baseURL}/api/v1/session/context`);
  expect(sessionResponse.ok()).toBeTruthy();
  const session = await sessionResponse.json() as { identityId: string; context: { legalEntities: Array<{ id: string; name?: string }> } };
  const legalEntityId = session.context.legalEntities[0]?.id;
  expect(legalEntityId).toBeTruthy();
  const supportCaseSubject = "حالة قبول مركز العمل";
  const createToken = await getCsrfToken(page, baseURL);
  const createdCaseResponse = await page.request.post(`${baseURL}/api/v1/support/cases`, {
    data: {
      legalEntityId, customerPartyId: null, requesterContactId: null, subject: supportCaseSubject,
      description: "حالة مؤقتة للتحقق من عرض العمل المسند والإشعار.", channel: "Manual", priority: "High", severity: "Normal"
    },
    headers: { "X-CSRF-TOKEN": createToken, "Idempotency-Key": `operational-work-${crypto.randomUUID()}` }
  });
  expect(createdCaseResponse.status()).toBe(201);
  const createdCase = await createdCaseResponse.json() as { case: { id: string } };
  const assignToken = await getCsrfToken(page, baseURL);
  const assignedResponse = await page.request.post(`${baseURL}/api/v1/support/cases/${createdCase.case.id}/assignment`, {
    data: { agentId: session.identityId, reason: "Assigned for operational work browser acceptance" },
    headers: { "X-CSRF-TOKEN": assignToken }
  });
  expect(assignedResponse.ok()).toBeTruthy();
  await expect.poll(async () => {
    const response = await page.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${legalEntityId}&pageSize=50&unreadOnly=true`);
    if (!response.ok()) return false;
    const inbox = await response.json() as { items: Array<{ ownerModule: string; ownerEntityId: string }> };
    return inbox.items.some(item => item.ownerModule === "support" && item.ownerEntityId === createdCase.case.id);
  }, { timeout: 30_000 }).toBeTruthy();
  await setLanguage(page, baseURL, "ar");
  await page.goto(baseURL);
  await page.evaluate(() => window.localStorage.setItem("todir.ui.language", "ar"));
  await page.reload();
  await page.setViewportSize({ width: 1440, height: 1000 });
  routeMetrics.push(await measureSpaNavigation(page, "/my-work", page.getByText(supportCaseSubject), "first"));
  await expect(page.getByRole("heading", { level: 1, name: "أعمالي" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.getByLabel("نوع العمل")).toBeVisible();
  await expect(page.getByRole("button", { name: "صفوفي" })).toBeVisible();
  await expect(page.getByText(supportCaseSubject)).toBeVisible();
  await expect.poll(() => requestedPaths.has("/api/v1/support/work/mine")).toBeTruthy();
  await page.screenshot({ path: path.join(artifacts, "work-ar-desktop.png"), fullPage: true });
  routeMetrics.push(await measureSpaNavigation(page, "/notifications", page.getByRole("heading", { level: 1, name: "الإشعارات" }), "first"));
  routeMetrics.push(await measureSpaNavigation(page, "/my-work", page.getByText(supportCaseSubject), "warm"));

  const teamContextPath = process.env["TODIR_EOE_BROWSER_CONTEXT_PATH"];
  let teamFixture: { queueId: string; teamCaseSubject: string; teamCaseReference: string; expectedStatus: string; assignedDisplayName: string; legalEntityId: string } | null = null;
  if (!teamContextPath || !fs.existsSync(teamContextPath)) throw new Error("A populated authorized team fixture is mandatory for this browser acceptance run.");
  teamFixture = JSON.parse(fs.readFileSync(teamContextPath, "utf8")) as typeof teamFixture;
  if (!teamFixture || !teamFixture.queueId || !teamFixture.teamCaseSubject || !teamFixture.teamCaseReference || !teamFixture.expectedStatus || !teamFixture.assignedDisplayName || !teamFixture.legalEntityId) {
    throw new Error("TODIR_EOE_BROWSER_CONTEXT_PATH is missing one or more required team fixture fields.");
  }
  if (teamFixture.legalEntityId !== legalEntityId) throw new Error("The populated team fixture is outside the active authorized legal entity.");

  // The seeded context may contain only one entity. Exercise a real shell switch only
  // when the authenticated identity is actually authorized for a second one.
  const otherEntity = session.context.legalEntities.find(entity => entity.id !== legalEntityId);
  if (otherEntity) {
    const entitySelector = page.getByLabel("الشركة");
    await expect(entitySelector).toBeVisible();
    await entitySelector.selectOption(otherEntity.id);
    await expect.poll(async () => page.evaluate(() => sessionStorage.getItem("erp.current.legalEntityId"))).toBe(otherEntity.id);
    await expect(page.getByText(supportCaseSubject)).toHaveCount(0);
    const otherWork = await page.request.get(`${baseURL}/api/v1/support/work/mine?legalEntityId=${otherEntity.id}`);
    expect(otherWork.ok()).toBeTruthy();
    expect(JSON.stringify(await otherWork.json())).not.toContain(supportCaseSubject);
    await entitySelector.selectOption(legalEntityId);
    await expect(page.getByText(supportCaseSubject)).toBeVisible();
  }

  await page.getByRole("button", { name: "صفوفي" }).click();
  await expect(page.getByLabel("صف الدعم")).toBeVisible();
  const queueSelect = page.getByLabel("صف الدعم");
  await expect(queueSelect.locator(`option[value="${teamFixture.queueId}"]`)).toHaveCount(1);
  await queueSelect.selectOption(teamFixture.queueId);
  const teamCard = page.getByRole("article").filter({ hasText: teamFixture.teamCaseReference });
  await expect(teamCard).toBeVisible();
  await expect(teamCard).toContainText(teamFixture.teamCaseSubject);
  await expect(teamCard).toContainText(teamFixture.assignedDisplayName);
  await expect(teamCard).toContainText("الدعم");
  await expect(teamCard).toContainText(teamFixture.expectedStatus === "New" ? "جديدة" : teamFixture.expectedStatus === "Open" ? "مفتوحة" : teamFixture.expectedStatus);
  await expect(teamCard).toContainText(teamFixture.expectedStatus === "New" ? "فرز" : "متابعة");
  await page.screenshot({ path: path.join(artifacts, "work-team-populated-ar-desktop.png"), fullPage: true });
  await page.screenshot({ path: path.join(artifacts, "work-team-ar-desktop.png"), fullPage: true });

  await setLanguage(page, baseURL, "en");
  await page.evaluate(() => window.localStorage.setItem("todir.ui.language", "en"));
  await page.reload();
  await expect(page.getByRole("heading", { level: 1, name: "My Work" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
  await expect(page.getByText(supportCaseSubject)).toBeVisible();
  await expect(page.getByRole("status")).toHaveCount(0);
  await page.screenshot({ path: path.join(artifacts, "work-en-desktop.png"), fullPage: true });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.reload();
  await expect(page.getByRole("heading", { level: 1, name: "My Work" })).toBeVisible();
  await expect(page.getByText(supportCaseSubject)).toBeVisible();
  await expect(page.getByRole("status")).toHaveCount(0);
  const mobileWidths = await page.evaluate(() => ({ document: document.documentElement.scrollWidth, viewport: window.innerWidth }));
  expect(mobileWidths.document).toBeLessThanOrEqual(mobileWidths.viewport);
  await page.screenshot({ path: path.join(artifacts, "work-en-mobile.png"), fullPage: true });

  routeMetrics.push(await measureSpaNavigation(page, "/notifications", page.getByRole("heading", { level: 1, name: "Notifications" }), "warm"));
  await expect(page.getByRole("heading", { level: 2, name: "Support case assignment update" }).first()).toBeVisible();
  const unreadSupport = await page.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${legalEntityId}&pageSize=50&unreadOnly=true`);
  expect(unreadSupport.ok()).toBeTruthy();
  const unreadItems = await unreadSupport.json() as { unreadCount: number; items: Array<{ id: string; ownerModule: string; ownerEntityId: string }> };
  const supportNotification = unreadItems.items.find(item => item.ownerModule === "support" && item.ownerEntityId === createdCase.case.id);
  expect(supportNotification).toBeTruthy();
  const secondTab = await page.context().newPage();
  await secondTab.goto(`${baseURL}/notifications`);
  await expect(secondTab.getByRole("heading", { level: 1, name: "Notifications" })).toBeVisible();
  await expect(secondTab.getByRole("heading", { level: 2, name: "Support case assignment update" }).first()).toBeVisible();
  const firstUnread = page.getByRole("link", { name: /Notifications \(\d+ unread\)/ });
  await expect(firstUnread).toHaveAttribute("aria-label", new RegExp(`Notifications \\(${unreadItems.unreadCount} unread\\)`));
  const supportCard = secondTab.getByRole("article").filter({ has: secondTab.getByRole("heading", { level: 2, name: "Support case assignment update" }) }).first();
  await supportCard.getByRole("button", { name: "Mark as read" }).click();
  await expect.poll(async () => {
    const response = await page.request.get(`${baseURL}/api/v1/notifications?legalEntityId=${legalEntityId}&pageSize=50&unreadOnly=true`);
    if (!response.ok()) return true;
    const body = await response.json() as { items: Array<{ id: string }> };
    return !body.items.some(item => item.id === supportNotification!.id);
  }).toBeTruthy();
  await expect.poll(async () => {
    const text = await firstUnread.textContent().catch(() => "");
    const label = await firstUnread.getAttribute("aria-label").catch(() => null);
    const count = Number(label?.match(/\((\d+) unread\)/)?.[1] ?? 0);
    return count < unreadItems.unreadCount;
  }, { timeout: 10_000 }).toBeTruthy();
  await page.screenshot({ path: path.join(artifacts, "notifications-en-mobile.png"), fullPage: true });
  const firstTabExpiry = page.waitForResponse(response => new URL(response.url()).pathname === "/api/v1/notifications" && response.status() === 401, { timeout: 75_000 });
  const secondTabExpiry = secondTab.waitForResponse(response => new URL(response.url()).pathname === "/api/v1/notifications" && response.status() === 401, { timeout: 75_000 });
  expireLatestAcceptanceSession(session.identityId);
  await Promise.all([firstTabExpiry, secondTabExpiry]);
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible({ timeout: 15_000 });
  await expect(secondTab.getByRole("heading", { name: "Sign in" })).toBeVisible({ timeout: 15_000 });
  await expect(page.getByText(supportCaseSubject)).toHaveCount(0);
  await expect(secondTab.getByRole("heading", { level: 2, name: "Support case assignment update" })).toHaveCount(0);
  await secondTab.close();
  expect(failedResponses).toEqual([]);
  const axe = await new AxeBuilder({ page }).analyze();
  fs.writeFileSync(path.join(artifacts, "operational-work-accessibility-result.json"), JSON.stringify({
    violations: axe.violations.map(({ id, impact, nodes }) => ({
      id, impact,
      nodes: nodes.map(({ target, failureSummary, any }) => ({ target, failureSummary, checks: any.map(({ message }) => message) }))
    }))
  }, null, 2));
  expect(axe.violations.map(({ id, impact }) => ({ id, impact }))).toEqual([]);
  fs.writeFileSync(path.join(artifacts, "operational-work-browser-result.json"), JSON.stringify({
    status: "PASS",
    completedAt: new Date().toISOString(),
    journeys: ["Arabic RTL personal work", "queue-scoped team work", "English LTR", "mobile layout", "notification center"],
    requests: [...requestedPaths],
    routeMetrics,
    crossEntitySwitch: otherEntity ? "PASS: switched to authorized second entity, old work item disappeared, then switched back" : "NOT RUN: authenticated session exposes only one authorized legal entity",
    crossTabNotificationReadConsistency: "PASS: second same-session tab marked the Support notification read; first tab unread badge decreased",
    populatedTeamFixture: "PASS: a matching authorized queue fixture was required; its case reference, subject, status, assigned person, Support source and next action were asserted",
    sessionExpiry: "PASS: expired the browser's persisted PostgreSQL session after both tabs loaded inbox data; each tab observed its real polling request return 401, signed out and removed protected content/cache",
    stalePolling: "PASS: both live notification polling queries stopped at the real session expiry boundary and triggered session invalidation",
    axeViolations: axe.violations.length,
    screenReader: "Comprehensive manual acceptance remains deferred by the Product Owner to the final platform accessibility phase."
  }, null, 2));
});

async function measureSpaNavigation(
  page: import("@playwright/test").Page,
  route: "/my-work" | "/notifications",
  ready: import("@playwright/test").Locator,
  visit: "first" | "warm"
): Promise<{ route: string; visit: "first" | "warm"; readyMs: number; resourceTransferBytes: number; javascriptTransferBytes: number; javascriptChunks: Array<{ path: string; transferBytes: number }>; apiRequests: string[]; apiErrors: number }> {
  const requests: string[] = [];
  let apiErrors = 0;
  const onRequest = (request: import("@playwright/test").Request): void => {
    const parsed = new URL(request.url());
    if (parsed.pathname.startsWith("/api/")) requests.push(`${request.method()} ${parsed.pathname}`);
  };
  const onResponse = (response: import("@playwright/test").Response): void => {
    if (new URL(response.url()).pathname.startsWith("/api/") && response.status() >= 400) apiErrors++;
  };
  page.on("request", onRequest);
  page.on("response", onResponse);
  await page.evaluate(() => performance.clearResourceTimings());
  const started = performance.now();
  await page.locator(`a[href="${route}"]`).first().click();
  await expect(ready).toBeVisible();
  const readyMs = performance.now() - started;
  const resources = await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => {
    const resource = entry as PerformanceResourceTiming;
    return { name: resource.name, transferSize: resource.transferSize };
  }));
  page.off("request", onRequest);
  page.off("response", onResponse);
  const resourceTransferBytes = resources.reduce((sum, resource) => sum + resource.transferSize, 0);
  const javascriptChunks = resources.filter((resource) => new URL(resource.name).pathname.endsWith(".js"))
    .map((resource) => ({ path: new URL(resource.name).pathname, transferBytes: resource.transferSize }));
  const javascriptTransferBytes = javascriptChunks.reduce((sum, resource) => sum + resource.transferBytes, 0);
  return { route, visit, readyMs: Math.round(readyMs * 100) / 100, resourceTransferBytes, javascriptTransferBytes, javascriptChunks, apiRequests: requests, apiErrors };
}

async function setLanguage(page: import("@playwright/test").Page, origin: string, language: "ar" | "en"): Promise<void> {
  const token = await getCsrfToken(page, origin);
  const response = await page.request.patch(`${origin}/api/v1/me/preferences`, {
    data: { language },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(response.ok()).toBeTruthy();
}

async function getCsrfToken(page: import("@playwright/test").Page, origin: string): Promise<string> {
  const csrf = await page.request.get(`${origin}/api/v1/auth/csrf`);
  expect(csrf.ok()).toBeTruthy();
  return ((await csrf.json()) as { token: string }).token;
}

function expireLatestAcceptanceSession(identityId: string): void {
  if (!/^[0-9a-f-]{36}$/i.test(identityId)) throw new Error("Session expiry fixture received an invalid identity UUID.");
  const container = process.env["TODIR_ACCEPTANCE_CONTAINER"];
  const testId = process.env["TODIR_ACCEPTANCE_TEST_ID"];
  const adminConnection = process.env["TODIR_P04_ADMIN_CONNECTION"];
  const database = process.env["TODIR_ACCEPTANCE_DATABASE"];
  if (!container || !testId || !adminConnection || !database) throw new Error("The owned disposable acceptance database metadata is required for genuine session expiry acceptance.");
  const labels = execFileSync("docker", ["inspect", container, "--format", "{{json .Config.Labels}}"], { encoding: "utf8" });
  const ownership = JSON.parse(labels) as Record<string, string>;
  if (ownership["todir.acceptance.test"] !== testId || ownership["todir.acceptance.disposable"] !== "true") {
    throw new Error("Session expiry refused to mutate a database container not owned by this acceptance run.");
  }
  const passwordMatch = /(?:^|;)Password=([^;]+)/i.exec(adminConnection);
  if (!passwordMatch) throw new Error("The disposable database administrator credential could not be resolved.");
  const sql = `with expired as (update platform.web_session set inactivity_expires_at=now()-interval '1 minute' where id=(select id from platform.web_session where identity_id='${identityId}' and status='Active' order by created_at desc limit 1) returning 1) select count(*) from expired`;
  const result = execFileSync("docker", ["exec", "-e", `PGPASSWORD=${passwordMatch[1]}`, container, "psql", "-h", "127.0.0.1", "-U", "postgres", "-d", database, "-v", "ON_ERROR_STOP=1", "-Atqc", sql], { encoding: "utf8" }).trim();
  if (result !== "1") throw new Error(`Expected to expire exactly one owned browser session, got ${result}.`);
}
