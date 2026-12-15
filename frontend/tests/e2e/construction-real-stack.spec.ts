import { test, expect, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const entityId = "aad8a34b-344c-9e5b-8d58-57f182fc6528";
const api = "/api/v1/construction/legal-entities/" + entityId;
const artifacts = process.env.TEST_ARTIFACTS_DIR || path.resolve("artifacts/construction-acceptance/real-stack");

async function login(page: Page, language: "ar" | "en") {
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
    data: { email: "admin@atlas.com", password }, headers: { "X-CSRF-TOKEN": token }
  });
  expect(response.status()).toBe(200);
}

async function screenshot(page: Page, name: string) {
  fs.mkdirSync(artifacts, { recursive: true });
  await page.screenshot({ path: path.join(artifacts, name), fullPage: false });
}

test.describe("Construction real stack", () => {
  test.setTimeout(120_000);

  test("anonymous access is denied", async ({ request }) => {
    for (const endpoint of ["/portfolio", "/sites", "/statements"]) {
      const response = await request.get(api + endpoint);
      expect([401, 403]).toContain(response.status());
    }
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
    await screenshot(page, "02-statement-ar.png");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.locator("h1")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBeTruthy();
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
    const statement = await refreshedStatement.json() as { siteExpenses?: Array<{ siteId: string; expenseId: string }> };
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
});
