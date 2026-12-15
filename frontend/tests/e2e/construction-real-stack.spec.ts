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
    await page.getByRole("button", { name: "Complete", exact: true }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Complete", exact: true }).click();
    await expect(page.getByText("Completed", { exact: true })).toBeVisible();
    const saved = await page.request.get(api + "/sites/" + id);
    expect(saved.ok()).toBeTruthy();
    expect((await saved.json()).state).toBe("Completed");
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
