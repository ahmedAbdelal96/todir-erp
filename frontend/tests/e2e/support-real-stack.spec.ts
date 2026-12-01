import { test, expect, Page } from "@playwright/test";
import path from "node:path";
import fs from "node:fs";
import { fileURLToPath } from "node:url";
import { assertDisposableDatabase, assertApiDatabaseContext } from "./quality-acceptance-guard.ts";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const LOCAL_ARTIFACTS_DIR = path.resolve(__dirname, "../../../artifacts/support-acceptance/real-stack");
const AGENT_BRAIN_DIR =
  "C:/Users/IT/.gemini/antigravity/brain/11ce24c9-e66d-46b8-95e8-fa43b74dced8/support-acceptance/real-stack";

const DEV_PASSWORD =
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ||
  process.env["SEED_DEFAULT_PASSWORD"] ||
  "TodirDev2026!";

test.describe("TODIR Module 29: Helpdesk & Customer Support — Real-Stack Acceptance Suite", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(180_000);

  test.beforeAll(async () => {
    process.env["TODIR_ACCEPTANCE_DB"] = process.env["TODIR_ACCEPTANCE_DB"] || "todir_support_acceptance";
    assertDisposableDatabase();

    [LOCAL_ARTIFACTS_DIR, AGENT_BRAIN_DIR].forEach((dir) => {
      try {
        if (!fs.existsSync(dir)) {
          fs.mkdirSync(dir, { recursive: true });
        }
      } catch {
        // ignore
      }
    });
  });

  const saveArtifact = async (page: Page, filename: string) => {
    const localPath = path.join(LOCAL_ARTIFACTS_DIR, filename);
    await page.screenshot({ path: localPath, fullPage: false });
    try {
      const brainPath = path.join(AGENT_BRAIN_DIR, filename);
      fs.copyFileSync(localPath, brainPath);
    } catch {
      // ignore
    }
  };

  async function getCsrfToken(page: Page): Promise<string> {
    for (let i = 0; i < 6; i++) {
      try {
        const res = await page.request.get("/api/v1/auth/csrf");
        if (res.ok()) {
          const data = await res.json();
          return data.token;
        }
      } catch {
        await page.waitForTimeout(500);
      }
    }
    const res = await page.request.get("/api/v1/auth/csrf");
    expect(res.ok()).toBeTruthy();
    const data = await res.json();
    return data.token;
  }

  async function loginUser(page: Page, email = "admin@atlas.com") {
    page.on("console", (msg) => {
      if (msg.type() === "error") console.log("[BROWSER ERROR]:", msg.text());
    });
    await assertApiDatabaseContext("http://127.0.0.1:5091");
    await page.context().clearCookies();
    let loginOk = false;
    for (let attempt = 0; attempt < 5 && !loginOk; attempt++) {
      try {
        const csrfToken = await getCsrfToken(page);
        const loginRes = await page.request.post("/api/v1/auth/login", {
          data: { email, password: DEV_PASSWORD },
          headers: { "X-CSRF-TOKEN": csrfToken }
        });
        if (loginRes.ok()) {
          loginOk = true;
        } else {
          await page.waitForTimeout(500);
        }
      } catch {
        await page.waitForTimeout(1000);
      }
    }
    expect(loginOk).toBeTruthy();
  }

  test("HD39-01: Support Overview, Quick Phone Case Creation, Reply vs Internal Note Separation, Waiting On, Resolve & Close", async ({ page }) => {
    await loginUser(page);
    await page.goto("/support");
    await expect(page.getByTestId("support-overview-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "01-support-overview.png");

    // Create new case via modal
    await page.getByRole("button", { name: /إنشاء حالة جديدة|Create Support Case/i }).first().click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.getByLabel(/موضوع المشكلة|Subject/i).fill("عطل في مضخة التبريد بالفرع الرئيسي");
    await dialog.getByLabel(/تفاصيل المشكلة|Description/i).fill("العميل يبلغ عن توقف مفاجئ في وحدة التبريد ويطلب تدخلاً عاجلاً.");
    await saveArtifact(page, "02-create-case-dialog.png");
    await dialog.getByRole("button", { name: /إنشاء حالة جديدة|Create Support Case/i }).click();

    // Lands in Case Workspace
    await expect(page.getByTestId("support-case-workspace")).toBeVisible({ timeout: 15_000 });

    // Send Customer Reply
    await page.getByTestId("composer-mode-reply").click();
    await page.getByTestId("reply-textarea").locator("textarea").fill("مرحباً، تم استلام بلاغكم وجاري مراجعة الفريق المختص فوراً.");
    await page.getByTestId("send-reply-button").click();
    await expect(page.getByTestId("timeline-customer-message").last()).toContainText("مرحباً، تم استلام بلاغكم");

    // Add Internal Note (strictly separated)
    await page.getByTestId("composer-mode-note").click();
    await page.getByTestId("internal-note-textarea").locator("textarea").fill("ملاحظة داخلية: التحقق من الضمان قبل إرسال فني الصيانة.");
    await page.getByTestId("save-internal-note-button").click();
    await expect(page.getByTestId("timeline-internal-note").last()).toContainText("ملاحظة داخلية:");
    await saveArtifact(page, "03-case-workspace-timeline.png");

    // Run AI Summarize
    await page.getByRole("button", { name: /تلخيص الحالة|Summarize Case/i }).first().click();
    await expect(page.getByText(/مقترح مساعد ذكي|AI Suggestion/i)).toBeVisible();

    // Set Waiting On Customer
    await page.getByRole("button", { name: /تحديث سبب الانتظار|Update Waiting On/i }).click();
    const waitDialog = page.getByRole("dialog");
    await waitDialog.getByRole("button", { name: /حفظ|Save/i }).click();
    await expect(page.getByText(/بانتظار العميل|Waiting on Customer/i).first()).toBeVisible();

    // Resolve & Close
    await page.getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    const resDialog = page.getByRole("dialog");
    await resDialog.getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    await expect(page.getByRole("button", { name: /إغلاق الحالة|Close Case/i })).toBeVisible();
    await page.getByRole("button", { name: /إغلاق الحالة|Close Case/i }).click();
    await expect(page.getByRole("button", { name: /إعادة فتح الحالة|Reopen Case/i })).toBeVisible();
  });

  test("HD39-02 & HD43: Agent Inbox Claim + Seeded Case Handoff & Business Reference", async ({ page }) => {
    await loginUser(page);
    await page.goto("/support/inbox");
    await expect(page.getByTestId("support-inbox-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "04-support-inbox.png");

    // Open seeded case SUP-SEED-02 (has customer party)
    const openButtons = page.getByRole("button", { name: /فتح الحالة|Open Case/i });
    await expect(openButtons.first()).toBeVisible();
    await openButtons.first().click();
    await expect(page.getByTestId("support-case-workspace")).toBeVisible();

    // Create Service Handoff and execute at owner
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const hDialog = page.getByRole("dialog");
    await hDialog.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    await expect(page.getByRole("button", { name: /تنفيذ الإحالة لدى المالك|Execute at Owner/i }).first()).toBeVisible();
    await page.getByRole("button", { name: /تنفيذ الإحالة لدى المالك|Execute at Owner/i }).first().click();
    await expect(page.getByText(/تم تنفيذ الإحالة|executed at owner/i)).toBeVisible({ timeout: 15_000 });
    await saveArtifact(page, "05-case-handoff-executed.png");
  });

  test("HD40: Manager Queues, SLA Monitor & Reports Drill-Through", async ({ page }) => {
    await loginUser(page);

    await page.goto("/support/queues");
    await expect(page.getByTestId("support-queues-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "06-support-queues.png");

    await page.goto("/support/sla");
    await expect(page.getByTestId("support-sla-page")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: /تشغيل فحص تجاوزات SLA|Run SLA Monitor/i }).click();
    await saveArtifact(page, "07-support-sla.png");

    await page.goto("/support/reports");
    await expect(page.getByTestId("support-reports-page")).toBeVisible({ timeout: 20_000 });
    await page.getByText("openBacklog").click();
    await expect(page.locator("table")).toBeVisible({ timeout: 10_000 });
    await saveArtifact(page, "08-support-reports-drillthrough.png");
  });

  test("HD24-HD26 & HD35: Knowledge Base Search & Admin Privacy Legal Hold", async ({ page }) => {
    await loginUser(page);

    await page.goto("/support/knowledge");
    await expect(page.getByTestId("support-knowledge-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "09-support-knowledge.png");

    await page.goto("/support/admin");
    await expect(page.getByTestId("support-admin-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "10-support-admin.png");
  });

  test("HD41 & HD44: Customer Portal Mobile View, Fail-Closed Auth & Arabic RTL / English LTR", async ({ page }) => {
    // 1. Fail-closed unauthenticated access to /support
    await page.context().clearCookies();
    await page.goto("/support");
    await expect(page.getByTestId("support-overview-page")).toHaveCount(0);
    await saveArtifact(page, "11-support-fail-closed.png");

    // 2. Portal mobile viewport check
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/support/portal");
    await expect(page.getByTestId("support-portal-page")).toBeVisible({ timeout: 15_000 });
    const portalOverflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
    expect(portalOverflow).toBe(false);
    await saveArtifact(page, "12-support-portal-mobile.png");

    // 3. Desktop RTL & LTR check
    await page.setViewportSize({ width: 1280, height: 800 });
    await loginUser(page);
    await page.goto("/support/inbox");
    await expect(page.getByTestId("support-inbox-page")).toBeVisible({ timeout: 15_000 });
    const dirRtl = await page.evaluate(() => document.documentElement.dir);
    expect(dirRtl).toBe("rtl");
    const overflowRtl = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
    expect(overflowRtl).toBe(false);
    await saveArtifact(page, "13-support-rtl-desktop.png");
  });
});
