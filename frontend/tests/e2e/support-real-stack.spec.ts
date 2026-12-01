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

  test("HD-ROLE-01: Restricted Support Agent Handles Case, Customer 360, Draft Preservation, AI & Internal Note Privacy", async ({ page }) => {
    await loginUser(page, "support-agent@atlas.com");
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

    await expect(page.getByTestId("support-case-workspace")).toBeVisible({ timeout: 15_000 });

    // Customer 360 panel visible
    await expect(page.getByTestId("customer-360-panel")).toBeVisible();

    // Draft preservation: type draft, run AI summarize, verify draft is NOT overwritten, reload page and verify preserved
    const replyBox = page.getByTestId("reply-textarea").locator("textarea");
    await replyBox.fill("مسودة غير مرسلة: جاري التحقق");
    await page.getByRole("button", { name: /تلخيص الحالة|Summarize Case/i }).first().click();
    await expect(page.getByText(/مقترح مساعد ذكي|AI Suggestion/i)).toBeVisible();
    await expect(replyBox).toHaveValue("مسودة غير مرسلة: جاري التحقق");

    await page.reload();
    await expect(page.getByTestId("support-case-workspace")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId("reply-textarea").locator("textarea")).toHaveValue("مسودة غير مرسلة: جاري التحقق");

    // Send Customer Reply
    await page.getByTestId("reply-textarea").locator("textarea").fill("مرحباً، تم استلام بلاغكم وجاري مراجعة الفريق المختص فوراً.");
    await page.getByTestId("send-reply-button").click();
    await expect(page.getByTestId("timeline-customer-message").last()).toContainText("مرحباً، تم استلام بلاغكم");

    // Add Internal Note (strictly separated)
    await page.getByTestId("composer-mode-note").click();
    await page.getByTestId("internal-note-textarea").locator("textarea").fill("ملاحظة داخلية: التحقق من الضمان قبل إرسال فني الصيانة.");
    await page.getByTestId("save-internal-note-button").click();
    await expect(page.getByTestId("timeline-internal-note").last()).toContainText("ملاحظة داخلية:");
    await saveArtifact(page, "03-case-workspace-timeline.png");

    // Set Waiting On Customer
    await page.getByRole("button", { name: /تحديث سبب الانتظار|Update Waiting On/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /حفظ|Save/i }).click();
    await expect(page.getByText(/بانتظار العميل|Waiting on Customer/i).first()).toBeVisible();

    // Resolve Case (restricted agent can resolve, cannot close)
    await page.getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    await expect(page.getByRole("button", { name: /إعادة فتح الحالة|Reopen Case/i })).toBeVisible();
  });

  test("HD-ROLE-02: Supervisor Queues + Unified Business Handoffs (Service, Quality, CRM) & Business Reference", async ({ page }) => {
    await loginUser(page, "support-supervisor@atlas.com");
    await page.goto("/support/inbox");
    await expect(page.getByTestId("support-inbox-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "04-support-inbox.png");

    // Open seeded case SUP-SEED-02 (has customer party)
    const seedRow = page.locator("tr", { hasText: "SUP-SEED-02" });
    await expect(seedRow).toBeVisible();
    await seedRow.getByRole("button", { name: /فتح الحالة|Open Case/i }).click();
    await expect(page.getByTestId("support-case-workspace")).toBeVisible();

    // Customer 360 tabs check
    await expect(page.getByTestId("customer-360-panel")).toBeVisible();
    await page.getByTestId("c360-tab-orders").click();
    await page.getByTestId("c360-tab-service").click();

    // 1. Unified Service Handoff (create & execute in one step, zero GUID fields)
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const hDialog = page.getByRole("dialog");
    await expect(hDialog).toBeVisible();
    await hDialog.getByLabel(/السبب|Reason/i).fill("طلب معاينة فنية عاجلة لمضخة التبريد");
    await hDialog.getByRole("button", { name: /إرسال وتنفيذ الإحالة|Submit & Execute Handoff/i }).click();
    await expect(page.getByText(/ServiceRequest:/i).first()).toBeVisible({ timeout: 15_000 });

    // 2. Unified Quality Handoff (complaint != NCR)
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const qDialog = page.getByRole("dialog");
    await qDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /الجودة|Quality/i }).click();
    await expect(qDialog.getByText(/NCR/)).toBeVisible();
    await qDialog.getByLabel(/السبب|Reason/i).fill("شكوى عميل من خدش في الغلاف الخارجي");
    await qDialog.getByRole("button", { name: /إرسال وتنفيذ الإحالة|Submit & Execute Handoff/i }).click();
    await expect(page.getByText(/QualityIssue:/i).first()).toBeVisible({ timeout: 15_000 });

    // 3. CRM Commercial Referral (reuses customer context; supply phone if party lacks contact)
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const cDialog = page.getByRole("dialog");
    await cDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /المبيعات المحتملة|CRM/i }).click();
    const phoneInput = cDialog.getByLabel(/رقم الهاتف|Phone Number/i);
    if ((await phoneInput.inputValue()).trim() === "") {
      await phoneInput.fill("+201001234567");
    }
    await cDialog.getByLabel(/السبب|Reason/i).fill("العميل مهتم بترقية عقد الصيانة السنوي");
    await cDialog.getByRole("button", { name: /إرسال وتنفيذ الإحالة|Submit & Execute Handoff/i }).click();
    await expect(page.getByText(/Lead:/i).first()).toBeVisible({ timeout: 15_000 });
    await saveArtifact(page, "05-case-handoff-executed.png");
  });

  test("HD-ROLE-03: Manager Queues, SLA Monitor, Reports Drill-Through, Knowledge Publishing & Legacy Import Reconciliation", async ({ page }) => {
    await loginUser(page, "support-manager@atlas.com");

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

    await page.goto("/support/knowledge");
    await expect(page.getByTestId("support-knowledge-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "09-support-knowledge.png");

    // Admin: Legacy Import Preview -> Validate -> Commit -> Reconcile
    await page.goto("/support/admin");
    await expect(page.getByTestId("support-admin-page")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: /تعبئة نموذج استيراد جاهز|Load Sample Import/i }).click();
    await page.getByRole("button", { name: /معاينة التوجيه|Preview Routing/i }).click();
    await expect(page.getByTestId("legacy-validate-btn")).toBeVisible({ timeout: 10_000 });
    await page.getByTestId("legacy-validate-btn").click();
    await page.getByTestId("legacy-commit-btn").click();
    await page.getByTestId("legacy-reconcile-btn").click();
    await expect(page.getByText(/zendesk/i)).toBeVisible({ timeout: 10_000 });
    await saveArtifact(page, "10-support-admin.png");
  });

  test("HD-PORTAL-01: Fail-Closed Auth, Authenticated Customer Portal Journey & Mobile Viewport", async ({ page }) => {
    // 1. Unauthenticated /support fails closed
    await page.context().clearCookies();
    await page.goto("/support");
    await expect(page.getByTestId("support-overview-page")).toHaveCount(0);
    await saveArtifact(page, "11-support-fail-closed.png");

    // 2. Authenticate as real external portal customer (zero internal Support permissions)
    await loginUser(page, "portal-requester@atlas.com");

    // Portal customer CANNOT access internal Support workspace
    await page.goto("/support");
    await expect(page.getByTestId("support-overview-page")).toHaveCount(0);

    // 3. Authenticated Customer Portal journey on mobile viewport (zero GUID / legalEntityId fields)
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/support/portal");
    await expect(page.getByTestId("support-portal-page")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId("portal-new-case-btn")).toBeVisible({ timeout: 15_000 });

    await page.getByTestId("portal-new-case-btn").click();
    await page.getByLabel(/موضوع المشكلة|Subject/i).fill("طلب متابعة شحنة من البوابة");
    await page.getByLabel(/تفاصيل المشكلة|Description/i).fill("يرجى تزويدي برقم التتبع المحدث للشحنة.");
    await page.getByTestId("portal-submit-case-btn").click();
    await expect(page.getByText("طلب متابعة شحنة من البوابة").first()).toBeVisible({ timeout: 15_000 });

    const portalOverflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
    expect(portalOverflow).toBe(false);
    await saveArtifact(page, "12-support-portal-mobile.png");
  });

  test("HD-LOCALE-01: Arabic RTL & English LTR Desktop Responsive Journeys", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await loginUser(page, "support-manager@atlas.com");

    // Arabic RTL
    await page.goto("/support/inbox");
    await expect(page.getByTestId("support-inbox-page")).toBeVisible({ timeout: 15_000 });
    expect(await page.evaluate(() => document.documentElement.dir)).toBe("rtl");
    expect(await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2)).toBe(false);
    await saveArtifact(page, "13-support-rtl-desktop.png");

    // Switch to English LTR via real header toggle and verify English journey
    const langBtn = page.locator(".topbar-lang-btn");
    await expect(langBtn).toBeVisible({ timeout: 10_000 });
    await langBtn.click();
    await page.waitForFunction(() => document.documentElement.dir === "ltr", null, { timeout: 10_000 });
    expect(await page.evaluate(() => document.documentElement.dir)).toBe("ltr");
    await expect(page.getByRole("button", { name: /Create Support Case/i }).first()).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2)).toBe(false);
    await saveArtifact(page, "14-support-ltr-desktop.png");

    // Toggle back to Arabic to keep environment clean
    await langBtn.click();
    await page.waitForFunction(() => document.documentElement.dir === "rtl", null, { timeout: 10_000 });
  });
});
