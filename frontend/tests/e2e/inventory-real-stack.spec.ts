import { expect, test, type Page } from "@playwright/test";
import * as fs from "node:fs";
import * as path from "node:path";

const password = process.env["SEED_DEFAULT_PASSWORD"];
if (!password) {
  throw new Error("SEED_DEFAULT_PASSWORD is required for the inventory real-stack acceptance suite.");
}

const screenshotDirectory = path.resolve(process.cwd(), "../artifacts/inventory-implementation-20261208/screenshots");
fs.mkdirSync(screenshotDirectory, { recursive: true });

async function login(page: Page): Promise<void> {
  await page.goto("/inventory");
  const loginHeading = page.getByRole("heading", { name: /تسجيل الدخول|Sign in/, exact: true });
  const arabicInventoryHeading = page.getByRole("heading", { name: "المخزون المستودعي", exact: true });
  const englishInventoryHeading = page.getByRole("heading", { name: "Warehouse Inventory", exact: true });
  await expect(loginHeading.or(arabicInventoryHeading).or(englishInventoryHeading)).toBeVisible();
  if (await loginHeading.isVisible().catch(() => false)) {
    await page.getByPlaceholder("name@company.com", { exact: true }).fill("admin@atlas.com");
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
    expect(await page.getByRole("row").count()).toBeGreaterThan(1);
    await capture(page, "01-overview-ar.png");

    await page.getByRole("tab", { name: "أرصدة المخزون", exact: true }).click();
    await expect(page.getByRole("table", { name: "أرصدة المخزون" })).toBeVisible();
    expect(await page.getByRole("row").count()).toBeGreaterThan(1);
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
});
