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
    await expect(page.locator("h1")).toHaveText("Add Site");
    const suffix = Date.now().toString().slice(-8);
    const name = "Construction acceptance " + suffix;
    await page.getByLabel("Name", { exact: true }).fill(name);
    await page.getByLabel("Site code", { exact: true }).fill("E2E-" + suffix);
    const project = page.getByRole("combobox", { name: "Project" });
    await project.click();
    await expect(page.getByRole("option").first()).toBeVisible();
    await page.getByRole("option").first().click();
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
    await expenseDialog.getByRole("button", { name: "Record Expense", exact: true }).click();
    const expenseResponse = await createdExpenseResponse;
    expect(expenseResponse.ok()).toBeTruthy();
    const createdExpense = await expenseResponse.json() as { id: string; projectId?: string | null };
    expect(createdExpense.projectId).toBe(projectId);
    const myExpenses = await page.request.get("/api/v1/expenses/my/expenses?legalEntityId=" + entityId);
    expect(myExpenses.ok()).toBeTruthy();
    const expenseRows = await myExpenses.json() as { items: Array<{ id: string; projectId?: string | null }> };
    expect(expenseRows.items.filter(item => item.id === createdExpense.id && item.projectId === projectId)).toHaveLength(1);

    await page.goto("/construction/sites/" + id);
    await page.getByRole("button", { name: "Complete", exact: true }).click();
    const handoverDialog = page.getByRole("dialog");
    await handoverDialog.getByLabel("Handover date", { exact: true }).fill(new Date().toISOString().slice(0, 10));
    await handoverDialog.getByLabel("Handed-over scope", { exact: true }).fill("Completed foundation and structural work");
    await handoverDialog.getByLabel("Recipient", { exact: true }).fill("Client site representative");
    await handoverDialog.getByLabel("Unresolved items", { exact: true }).fill("Final paint inspection");
    await handoverDialog.getByLabel("Outstanding contractual obligations", { exact: true }).fill("Retention release remains subject to contract");
    await handoverDialog.getByLabel("Handover documents", { exact: true }).setInputFiles({
      name: "handover-record.txt", mimeType: "text/plain", buffer: Buffer.from("Synthetic development handover evidence")
    });
    await handoverDialog.getByRole("button", { name: "Complete", exact: true }).click();
    await expect(page.getByText("Completed", { exact: true })).toBeVisible();
    const saved = await page.request.get(api + "/sites/" + id);
    expect(saved.ok()).toBeTruthy();
    const savedSite = await saved.json() as { state: string; handover?: { handedOverOn: string; recipient: string; workScope: string; evidenceFileRefs: string[]; unresolvedItems: string[]; outstandingContractualObligations: string[] } };
    expect(savedSite.state).toBe("Completed");
    expect(savedSite.handover?.recipient).toBe("Client site representative");
    expect(savedSite.handover?.workScope).toBe("Completed foundation and structural work");
    expect(savedSite.handover?.evidenceFileRefs).toHaveLength(1);
    expect(savedSite.handover?.unresolvedItems).toContain("Final paint inspection");
    expect(savedSite.handover?.outstandingContractualObligations).toContain("Retention release remains subject to contract");
    await screenshot(page, "05-site-completed-en.png");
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
