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
  (process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!");

test.describe("TODIR Module 29: Helpdesk & Customer Support — Final Real-Stack Acceptance Suite", () => {
  test.describe.configure({ mode: "serial" });
  test.setTimeout(240_000);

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
    page.on("pageerror", (error) => console.log("[BROWSER PAGE ERROR]:", error.message));
    page.on("requestfailed", (request) => console.log("[BROWSER REQUEST FAILED]:", request.url(), request.failure()?.errorText));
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

  type InboxPerspective = "all" | "mine" | "unassigned" | "open" | "critical" | "resolved" | "closed";
  type InboxItem = {
    number: string;
    status: string;
    priority: string;
    severity: string;
    assignedAgentId?: string | null;
  };

  async function assertInboxPerspective(page: Page, perspective: InboxPerspective, navigate = false): Promise<{ items: InboxItem[]; total: number }> {
    if (navigate) {
      await page.goto(`/support/inbox?view=${perspective}&page=1`);
    } else {
      await page.getByTestId(`support-perspective-${perspective}`).click();
    }
    await expect(page.getByTestId("support-inbox-ready")).toBeVisible({ timeout: 20_000 });
    const result = await page.evaluate(async (currentPerspective) => {
      const response = await fetch(`/api/v1/support/cases?perspective=${currentPerspective}&page=1&pageSize=25`);
      return { ok: response.ok, payload: await response.json() };
    }, perspective);
    expect(result.ok).toBeTruthy();
    const payload = result.payload as { items: InboxItem[]; total: number };
    expect(new URL(page.url()).searchParams.get("view")).toBe(perspective);
    expect(payload.total).toBeGreaterThanOrEqual(payload.items.length);

    const rows = page.locator("tbody tr");
    await expect(rows).toHaveCount(payload.items.length);
    for (const item of payload.items) {
      await expect(rows.filter({ hasText: item.number })).toHaveCount(1);
      if (perspective === "mine") expect(item.assignedAgentId).toBeTruthy();
      if (perspective === "unassigned") expect(item.assignedAgentId).toBeNull();
      if (perspective === "open") expect(item.status).toBe("Open");
      if (perspective === "resolved") expect(item.status).toBe("Resolved");
      if (perspective === "closed") expect(item.status).toBe("Closed");
      if (perspective === "critical") expect(item.severity === "Critical" || item.priority === "Urgent").toBeTruthy();
      if (item.status !== "New" && item.status !== "Open") {
        await expect(rows.filter({ hasText: item.number }).getByRole("button", { name: /استلام الحالة|Claim Case/i })).toHaveCount(0);
      }
    }
    return payload;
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
    await expect(page.getByTestId("customer-360-panel")).toBeVisible();

    // Draft preservation across AI & reload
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
    await page.getByTestId("internal-note-textarea").locator("textarea").fill("SECRET-INTERNAL-NOTE: التحقق من الضمان قبل إرسال فني الصيانة.");
    await page.getByTestId("save-internal-note-button").click();
    await expect(page.getByTestId("timeline-internal-note").last()).toContainText("SECRET-INTERNAL-NOTE:");
    await saveArtifact(page, "03-case-workspace-timeline.png");

    // Waiting On & Resolve
    await page.getByRole("button", { name: /تحديث سبب الانتظار|Update Waiting On/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /حفظ|Save/i }).click();
    await expect(page.getByText(/بانتظار العميل|Waiting on Customer/i).first()).toBeVisible();

    await page.getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /تحديد كمحلولة|Mark Resolved/i }).click();
    await expect(page.getByRole("button", { name: /إعادة فتح الحالة|Reopen Case/i })).toBeVisible();
  });

  test("HD-ROLE-02: Supervisor Claim + Real Sales Return Eligibility, Payments Refund Review, Service, Quality & CRM Handoffs", async ({ page }) => {
    await loginUser(page, "support-supervisor@atlas.com");
    await page.goto("/support/inbox");
    await expect(page.getByTestId("support-inbox-page")).toBeVisible({ timeout: 20_000 });
    const sessionContext = await page.request.get("/api/v1/session/context");
    expect(sessionContext.ok()).toBeTruthy();
    const authenticatedAgentId = ((await sessionContext.json()) as { identityId?: string }).identityId;
    expect(authenticatedAgentId).toBeTruthy();
    const allPayload = await assertInboxPerspective(page, "all", true);
    for (const perspective of ["mine", "unassigned", "open", "critical", "resolved", "closed"] as const) {
      const payload = await assertInboxPerspective(page, perspective);
      if (perspective === "mine") {
        expect(payload.items.length).toBeGreaterThan(0);
        for (const item of payload.items) expect(item.assignedAgentId).toBe(authenticatedAgentId);
      }
    }
    const allAgain = await assertInboxPerspective(page, "all");
    expect(allAgain.total).toBe(allPayload.total);

    const allRows = page.locator("tbody tr");
    const searchableNumber = allPayload.items[0]?.number;
    expect(searchableNumber).toBeTruthy();
    await page.getByRole("textbox", { name: /موضوع المشكلة|Subject/i }).fill(searchableNumber!);
    await page.waitForTimeout(400);
    const searchedResult = await page.evaluate(async (search) => {
      const response = await fetch(`/api/v1/support/cases?perspective=all&page=1&pageSize=25&search=${encodeURIComponent(search)}`);
      return { ok: response.ok, payload: await response.json() };
    }, searchableNumber!);
    expect(searchedResult.ok).toBeTruthy();
    const searched = searchedResult.payload as { items: InboxItem[]; total: number };
    expect(searched.total).toBeGreaterThan(0);
    await expect(allRows).toHaveCount(searched.items.length);
    for (const item of searched.items) await expect(allRows.filter({ hasText: item.number })).toHaveCount(1);
    const pageOneSmall = await page.request.get("/api/v1/support/cases?perspective=all&page=1&pageSize=2");
    const pageOneSmallPayload = (await pageOneSmall.json()) as { items: InboxItem[]; total: number };
    expect(pageOneSmall.ok()).toBeTruthy();
    expect(pageOneSmallPayload.total).toBeGreaterThan(pageOneSmallPayload.items.length);
    const pageTwo = await page.request.get("/api/v1/support/cases?perspective=all&page=2&pageSize=2");
    expect(pageTwo.ok()).toBeTruthy();
    const pageTwoPayload = (await pageTwo.json()) as { items: InboxItem[]; total: number };
    expect(pageTwoPayload.total).toBe(allPayload.total);
    expect(pageTwoPayload.items.length).toBeGreaterThan(0);
    expect(pageTwoPayload.items.some((item) => item.number === pageOneSmallPayload.items[0]?.number)).toBe(false);
    await page.getByRole("textbox", { name: /موضوع المشكلة|Subject/i }).fill("");
    await page.waitForTimeout(400);
    const clearedResult = await page.evaluate(async () => {
      const response = await fetch("/api/v1/support/cases?perspective=all&page=1&pageSize=25");
      return { ok: response.ok, payload: await response.json() };
    });
    expect(clearedResult.ok).toBeTruthy();
    const cleared = clearedResult.payload as { items: InboxItem[]; total: number };
    expect(cleared.total).toBe(allAgain.total);
    await expect(allRows).toHaveCount(cleared.items.length);
    await saveArtifact(page, "04-support-inbox.png");

    // Open seeded case SUP-SEED-02 (linked to customer party)
    const seedRow = page.locator("tr", { hasText: "SUP-SEED-02" });
    await expect(seedRow).toBeVisible();
    await seedRow.getByRole("button", { name: /فتح الحالة|Open Case/i }).click();
    await expect(page.getByTestId("support-case-workspace")).toBeVisible();

    // Supervisor Claims case
    const claimBtn = page.getByRole("button", { name: /استلام الحالة|Claim Case/i });
    if (await claimBtn.isVisible()) {
      await claimBtn.click();
    }

    // Customer 360 source authorization tabs
    await expect(page.getByTestId("customer-360-panel")).toBeVisible();
    await page.getByTestId("c360-tab-orders").click();
    await expect(page.getByText("SO-SUP-RET-01").first()).toBeVisible({ timeout: 10_000 });
    await page.getByTestId("c360-tab-payments").click();
    await expect(page.getByText("PAY-SUP-REF-01").first()).toBeVisible({ timeout: 10_000 });

    // 1. REAL SALES RETURN HANDOFF (authoritative eligibility: remaining < delivered; request 1 -> verify remaining decreases by 1)
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const retDialog = page.getByRole("dialog");
    await retDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /مرتجع|Return/i }).click();
    await retDialog.locator('button[aria-haspopup="listbox"]').nth(1).click();
    await page.getByRole("option", { name: /SO-SUP-RET-01/i }).click();
    const lineLabel = retDialog.locator("label").filter({ hasText: /وحدة تبريد/i });
    await expect(lineLabel).toBeVisible({ timeout: 10_000 });
    const beforeText = await lineLabel.innerText();
    const beforeMatch = beforeText.match(/(\d+(?:\.\d+)?)\s*$/);
    const beforeQty = beforeMatch ? Number(beforeMatch[1]) : 0;
    expect(beforeQty).toBeGreaterThanOrEqual(2);
    await lineLabel.click();
    await retDialog.getByLabel(/الكمية المطلوب إرجاعها|Return Qty/i).fill("1");
    await retDialog.getByLabel(/السبب|Reason/i).fill("تلف جزئي أثناء النقل لعدد 1 وحدة");
    await saveArtifact(page, "05a-sales-return-handoff.png");
    await retDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(page.getByText(/طلب مرتجع مبيعات|Sales Return Request/i).first()).toBeVisible({ timeout: 15_000 });

    // Verify authoritative remaining returnable quantity decreased by 1
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const retVerifyDialog = page.getByRole("dialog");
    await retVerifyDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /مرتجع|Return/i }).click();
    await retVerifyDialog.locator('button[aria-haspopup="listbox"]').nth(1).click();
    await page.getByRole("option", { name: /SO-SUP-RET-01/i }).click();
    const afterLabel = retVerifyDialog.locator("label").filter({ hasText: /وحدة تبريد/i });
    await expect(afterLabel).toBeVisible({ timeout: 10_000 });
    const afterText = await afterLabel.innerText();
    const afterMatch = afterText.match(/(\d+(?:\.\d+)?)\s*$/);
    expect(afterMatch ? Number(afterMatch[1]) : -1).toBe(beforeQty - 1);
    await retVerifyDialog.getByRole("button", { name: /إلغاء|Cancel/i }).click();

    // 2. REAL PAYMENTS REFUND REVIEW HANDOFF (eligible EGP payment -> request 100 EGP -> review request, NOT executed refund)
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const refDialog = page.getByRole("dialog");
    await refDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /استرداد|Refund/i }).click();
    await refDialog.locator('button[aria-haspopup="listbox"]').nth(1).click();
    await page.getByRole("option", { name: /PAY-SUP-REF-01/i }).click();
    await expect(refDialog.getByText(/EGP/).first()).toBeVisible({ timeout: 10_000 });
    await refDialog.getByLabel(/مبلغ الاسترداد|Refund Amount/i).fill("100");
    await refDialog.getByLabel(/السبب|Reason/i).fill("استرداد جزئي مقابل الوحدة المرتجعة");
    await saveArtifact(page, "05b-payments-refund-review.png");
    await refDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(page.getByText(/طلب مراجعة استرداد مدفوعات|Payments Refund Review/i).first()).toBeVisible({ timeout: 15_000 });

    // 3. Service, Quality & CRM Handoffs
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const svcDialog = page.getByRole("dialog");
    await svcDialog.getByLabel(/السبب|Reason/i).fill("طلب معاينة فنية عاجلة لمضخة التبريد");
    await svcDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(page.getByText(/طلب خدمة ميدانية|Field Service Request/i).first()).toBeVisible({ timeout: 15_000 });

    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const qDialog = page.getByRole("dialog");
    await qDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /الجودة|Quality/i }).click();
    await expect(qDialog.getByText(/NCR/)).toBeVisible();
    await qDialog.getByLabel(/السبب|Reason/i).fill("شكوى عميل من خدش في الغلاف الخارجي");
    await qDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(page.getByText(/طلب مراجعة شكوى جودة|Quality Complaint Review/i).first()).toBeVisible({ timeout: 15_000 });

    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const cDialog = page.getByRole("dialog");
    await cDialog.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /المبيعات المحتملة|CRM/i }).click();
    const phoneInput = cDialog.getByLabel(/رقم الهاتف|Phone Number/i);
    if ((await phoneInput.inputValue()).trim() === "") {
      await phoneInput.fill("+201001234567");
    }
    await cDialog.getByLabel(/السبب|Reason/i).fill("العميل مهتم بترقية عقد الصيانة السنوي");
    await cDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(page.getByText(/إحالة فرصة تجارية|Commercial Opportunity Referral/i).first()).toBeVisible({ timeout: 15_000 });
    await page.waitForTimeout(300);

    // Verify authoritative owner references (zero shortened UUIDs) and live owner progress
    await expect(page.getByText(/SO-SUP-RET-01/).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/PAY-SUP-REF-01/).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/REQ-/).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/تقدم الجهة المالكة|Owner Progress/i).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.locator("text=/#[0-9A-F]{8}/")).toHaveCount(0);

    // Transition ServiceRequest on owner side (New -> Triaged) and verify Support reflects live owner progress on reload
    const handoffListRes = await page.request.get(`${page.url().replace(/\/support\/cases\//, "/api/v1/support/cases/")}/handoffs`);
    const handoffsJson = (await handoffListRes.json()) as Array<{ targetCapability: string; linkedObjectId?: string }>;
    const svcHandoff = handoffsJson.find((h) => h.targetCapability === "service" && h.linkedObjectId);
    expect(svcHandoff?.linkedObjectId).toBeTruthy();
    const ownerCtx = await page.context().browser()!.newContext({ baseURL: new URL(page.url()).origin });
    const ownerCsrfRes = await ownerCtx.request.get("/api/v1/auth/csrf");
    const ownerCsrf = ((await ownerCsrfRes.json()) as { token: string }).token;
    const ownerLoginRes = await ownerCtx.request.post("/api/v1/auth/login", {
      headers: { "X-CSRF-TOKEN": ownerCsrf },
      data: { email: "admin@atlas.com", password: process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!" }
    });
    expect(ownerLoginRes.ok()).toBeTruthy();
    const ownerCsrf2 = ((await (await ownerCtx.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const triageRes = await ownerCtx.request.post(`/api/v1/service/requests/${svcHandoff!.linkedObjectId}/triage`, {
      headers: { "X-CSRF-TOKEN": ownerCsrf2 }
    });
    expect(triageRes.ok()).toBeTruthy();
    const persistedTriageRes = await ownerCtx.request.get(`/api/v1/service/requests/${svcHandoff!.linkedObjectId}`);
    expect(persistedTriageRes.ok()).toBeTruthy();
    const persistedTriage = (await persistedTriageRes.json()) as { state?: string };
    expect(persistedTriage.state).toBe("Triaged");
    await ownerCtx.close();
    await page.reload({ waitUntil: "networkidle" });
    await expect(page.getByText(/تم الفرز|Triaged/i).first()).toBeVisible({ timeout: 15_000 });
    await saveArtifact(page, "05-case-handoff-executed.png");

    // 4. Handoff Recovery: simulate interrupted execution -> close dialog -> reload -> resume without duplicate
    let interceptedOnce = false;
    await page.route("**/api/v1/support/handoffs/*/execute", async (route) => {
      if (!interceptedOnce) {
        interceptedOnce = true;
        await route.abort("failed");
        return;
      }
      await route.continue();
    });
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const recDialog = page.getByRole("dialog");
    await recDialog.getByLabel(/السبب|Reason/i).fill("اختبار استئناف الإحالة المتقطعة");
    await recDialog.getByRole("button", { name: /إرسال|Submit/i }).click();
    await expect(recDialog.locator('[role="alert"]').first()).toBeVisible({ timeout: 10_000 });
    await recDialog.getByRole("button", { name: /إلغاء|Cancel/i }).click();
    await page.reload({ waitUntil: "networkidle" });
    await page.getByRole("button", { name: /إنشاء إحالة تشغيلية|Create Business Handoff/i }).click();
    const resumedDialog = page.getByRole("dialog");
    await expect(resumedDialog.getByText(/يوجد طلب إحالة غير مكتمل|An unfinished handoff/i)).toBeVisible({ timeout: 10_000 });
    await expect(resumedDialog.getByRole("button", { name: /تجاهل المسودة|Discard Draft/i })).toBeVisible();
    await resumedDialog.getByRole("button", { name: /استئناف الإحالة المعلقة|Resume Pending Handoff/i }).click();
    await expect(resumedDialog).toHaveCount(0, { timeout: 15_000 });
    await page.unroute("**/api/v1/support/handoffs/*/execute");
  });

  test("HD-ROLE-03A: Manager Queues, SLA Monitor & Reports Drill-Through", async ({ page }) => {
    await loginUser(page, "support-manager@atlas.com");

    await page.goto("/support/queues");
    await expect(page.getByTestId("support-queues-page")).toBeVisible({ timeout: 20_000 });
    await saveArtifact(page, "06-support-queues.png");

    // Supervisor queue assignment (Assign Next from Queue)
    const assignNextBtn = page.getByRole("button", { name: /تعيين التالي|Assign Next/i });
    if (await assignNextBtn.isVisible()) {
      await assignNextBtn.click();
      await page.waitForURL(/\/support\/cases\//, { timeout: 15_000 });
      await expect(page.getByTestId("support-case-workspace")).toBeVisible({ timeout: 15_000 });
    }

    await page.goto("/support/sla");
    await expect(page.getByTestId("support-sla-page")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: /تشغيل فحص تجاوزات SLA|Run SLA Monitor/i }).click();
    await saveArtifact(page, "07-support-sla.png");

    await page.goto("/support/reports");
    await expect(page.getByTestId("support-reports-page")).toBeVisible({ timeout: 20_000 });
    await page.getByTestId("support-report-metric-casesCreated").click();
    await expect(page.locator("table")).toBeVisible({ timeout: 10_000 });
    await saveArtifact(page, "08-support-reports-drillthrough.png");

  });

  test("HD-ROLE-03B: Knowledge Article Review, Publish & Retire", async ({ page }) => {
    await loginUser(page, "support-manager@atlas.com");
    await page.goto("/support/knowledge");
    await expect(page.getByTestId("support-knowledge-page")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: /إنشاء مقال معرفة|Create Knowledge Article|حفظ|Save/i }).first().click();
    const kbDialog = page.getByRole("dialog");
    const slugSuffix = Date.now();
    await kbDialog.getByLabel(/المعرّف|Slug/i).fill(`kb-guide-${slugSuffix}`);
    await kbDialog.getByLabel(/العنوان|Title/i).fill(`دليل فحص الصيانة ${slugSuffix}`);
    await kbDialog.getByLabel(/المحتوى|Body|الوصف|Description/i).fill("خطوات التحقق الأولي من ضغط وحدة التبريد.");
    await kbDialog.getByRole("button", { name: /حفظ|Save/i }).click();
    const kbRow = page.locator("tr", { hasText: `kb-guide-${slugSuffix}` });
    await expect(kbRow).toBeVisible({ timeout: 10_000 });
    await kbRow.getByRole("button").click();
    const verDialog = page.getByRole("dialog");
    await verDialog.getByRole("button", { name: /قيد المراجعة|In Review/i }).click();
    await verDialog.getByRole("button", { name: /منشور|Published/i }).click();
    await verDialog.getByRole("button", { name: /متوقفة|Retired/i }).click();
    await expect(verDialog.getByText(/متوقفة|Retired/i).first()).toBeVisible({ timeout: 10_000 });
    await verDialog.getByRole("button", { name: /إغلاق|Close/i }).first().click();
    await saveArtifact(page, "09-support-knowledge.png");
  });

  test("HD-ROLE-03C: Administration Privacy, File Import & Reconciliation", async ({ page }) => {
    await loginUser(page, "support-manager@atlas.com");
    await page.goto("/support/admin", { waitUntil: "domcontentloaded", timeout: 30_000 });
    console.log("[ADMIN DIAGNOSTIC] url=", page.url());
    console.log("[ADMIN DIAGNOSTIC] resources=", await page.evaluate(() => performance.getEntriesByType("resource").map((entry) => (entry as PerformanceResourceTiming).name).slice(-40)));
    await expect(page.getByTestId("support-admin-page")).toBeVisible({ timeout: 20_000 });

    const privacySurface = page.locator(".ui-surface").filter({ has: page.getByRole("heading", { name: /إدارة الحجز القانوني|Manage Legal Hold/i }) });
    await privacySurface.locator('button[aria-haspopup="listbox"]').first().click();
    await page.getByRole("option", { name: /SUP-SEED-04/i }).click({ timeout: 5_000 });
    const caseList = (await (await page.request.get("/api/v1/support/cases?pageSize=100")).json()) as { items: Array<{ id: string; number: string }> };
    const privacyCase = caseList.items.find((item) => item.number === "SUP-SEED-04");
    expect(privacyCase?.id).toBeTruthy();
    await privacySurface.getByLabel(/السبب|Reason/i).fill("تدقيق خصوصية وامتثال قانوني");
    await privacySurface.getByRole("button", { name: /^إدارة الحجز القانوني$|^تحديث الحجز القانوني$|^Toggle Legal Hold$/i }).click({ timeout: 5_000 });
    await expect(page.getByText(/تم تحديث حالة الحجز القانوني|Legal hold updated/i)).toBeVisible({ timeout: 10_000 });
    const heldExport = await page.request.get(`/api/v1/support/cases/${privacyCase!.id}/privacy/export`);
    expect(heldExport.ok()).toBeTruthy();
    expect((await heldExport.json()).legalHold).toBe(true);

    await privacySurface.getByRole("button", { name: /تنقيح البيانات الحساسة|Redact PII/i }).click();
    const redactDialog = page.getByRole("dialog");
    await expect(redactDialog.getByRole("heading", { name: /تأكيد تنقيح البيانات الحساسة|Confirm sensitive-data redaction/i })).toBeVisible();
    await redactDialog.getByRole("button", { name: /إلغاء|Cancel/i }).click();
    const heldAfterCancel = await page.request.get(`/api/v1/support/cases/${privacyCase!.id}/privacy/export`);
    expect((await heldAfterCancel.json()).redacted).toBe(false);

    await privacySurface.getByRole("button", { name: /تنقيح البيانات الحساسة|Redact PII/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /تنقيح البيانات الحساسة|Redact Sensitive Data/i }).click();
    await expect(page.getByText(/حجز قانوني يمنع التنقيح|legal hold/i)).toBeVisible({ timeout: 10_000 });

    await privacySurface.locator('button[aria-haspopup="listbox"]').nth(1).click();
    await page.getByRole("option", { name: /رفع الحجز القانوني|Release legal hold/i }).click();
    await privacySurface.getByRole("button", { name: /^إدارة الحجز القانوني$|^تحديث الحجز القانوني$|^Toggle Legal Hold$/i }).click({ timeout: 5_000 });
    await expect(page.getByText(/تم تحديث حالة الحجز القانوني|Legal hold updated/i)).toBeVisible({ timeout: 10_000 });
    const releasedExport = await page.request.get(`/api/v1/support/cases/${privacyCase!.id}/privacy/export`);
    expect((await releasedExport.json()).legalHold).toBe(false);
    await privacySurface.getByRole("button", { name: /تنقيح البيانات الحساسة|Redact PII/i }).click();
    await page.getByRole("dialog").getByRole("button", { name: /تنقيح البيانات الحساسة|Redact Sensitive Data/i }).click();
    await expect(page.getByText(/تم تنقيح البيانات الحساسة|Redacted/i)).toBeVisible({ timeout: 10_000 });
    const redactedExport = await page.request.get(`/api/v1/support/cases/${privacyCase!.id}/privacy/export`);
    const redactedBody = await redactedExport.json();
    expect(redactedBody.redacted).toBe(true);
    expect(redactedBody.case.messages.every((message: { text: string }) => message.text.includes("redacted") || message.text.includes("منقحة"))).toBe(true);

    const suffix = Date.now();
    const createdAt = new Date(Date.now() - 86_400_000).toISOString();
    const rows = [{
      RowReference: `row-${suffix}`,
      ExternalCaseId: `ticket-${suffix}`,
      Subject: `Imported delivery issue ${suffix}`,
      Description: "Imported from the customer support legacy system.",
      State: "Open",
      Priority: "High",
      Severity: "Normal",
      Channel: "Email",
      RequesterAddress: "",
      RequesterDisplayName: "Unknown legacy requester",
      ExternalAgentReference: "",
      WaitingOn: "",
      OriginalCreatedAt: createdAt,
      OriginalUpdatedAt: createdAt,
      OriginalResolvedAt: null,
      OriginalClosedAt: null,
      Messages: [{ MessageReference: `message-${suffix}`, Text: "Imported customer message", Visibility: "Customer", Channel: "Email", SenderExternalReference: null, OriginalCreatedAt: createdAt }]
    }];
    const formats = [
      { name: "json", content: JSON.stringify(rows), mimeType: "application/json" },
      { name: "ndjson", content: rows.map((row) => JSON.stringify(row)).join("\n"), mimeType: "application/x-ndjson" },
      { name: "csv", content: `RowReference,ExternalCaseId,Subject,Description,State,Priority,Severity,Channel,RequesterAddress,RequesterDisplayName,ExternalAgentReference,WaitingOn,OriginalCreatedAt,OriginalUpdatedAt,OriginalResolvedAt,OriginalClosedAt,Messages\n${rows[0].RowReference},${rows[0].ExternalCaseId},\"${rows[0].Subject}\",\"${rows[0].Description}\",Open,High,Normal,Email,,\"Unknown legacy requester\",,,${createdAt},${createdAt},,,\"${JSON.stringify(rows[0].Messages).replaceAll('"', '""')}\"`, mimeType: "text/csv" }
    ] as const;
    for (const format of formats) {
      await page.getByLabel(/النظام السابق|Source System/i).fill(`legacy-ui-${format.name}-${suffix}`);
      await page.getByLabel(/مرجع الدفعة|Batch Reference/i).fill(`batch-${format.name}-${suffix}`);
      await page.locator('input[type="file"]').setInputFiles({ name: `support-import-${format.name}.${format.name}`, mimeType: format.mimeType, buffer: Buffer.from(format.content, "utf8") });
      await page.getByRole("button", { name: /مراجعة التحقق|Review validation/i }).click();
      await expect(page.getByTestId("legacy-import-preview")).toBeVisible({ timeout: 10_000 });
      const previewRow = page.locator('[data-testid^="legacy-import-row-"]').first();
      await expect(previewRow).toContainText(/Ready|Imported/);
      await expect(previewRow).toContainText(/مقدم الطلب غير معروف|Requester is unknown/i);
      await expect(previewRow).toContainText(/بيانات SLA التاريخية غير متاحة|Historical SLA evidence is unavailable/i);
      await page.getByTestId("legacy-validate-btn").click();
      await expect(page.locator('[data-testid^="legacy-import-row-"]').first()).toContainText(/Ready|Imported/);
      await page.getByTestId("legacy-commit-btn").click();
      await expect(page.locator('[data-testid^="legacy-import-row-"]').first()).toContainText(/Imported/);
      await page.getByTestId("legacy-reconcile-btn").click();
      const reconciliation = page.getByTestId("legacy-import-reconciliation");
      await expect(reconciliation).toBeVisible();
      await expect(reconciliation).toHaveAttribute("data-source-system", `legacy-ui-${format.name}-${suffix}`);
      await expect(reconciliation).toHaveAttribute("data-batch-reference", `batch-${format.name}-${suffix}`);
      await expect(reconciliation).toHaveAttribute("data-source-cases", "1");
      await expect(reconciliation).toHaveAttribute("data-imported", "1");
      await expect(reconciliation).toHaveAttribute("data-skipped", "0");
      await expect(reconciliation).toHaveAttribute("data-errors", "0");
    }
    const invalidCsv = `RowReference,ExternalCaseId,Subject,Description,State,Priority,Severity,Channel,RequesterAddress,RequesterDisplayName,ExternalAgentReference,WaitingOn,OriginalCreatedAt,OriginalUpdatedAt,OriginalResolvedAt,OriginalClosedAt,Messages\nrow-invalid-${suffix},ticket-invalid-${suffix},"Invalid date",Description,Open,High,Normal,Email,,"Unknown legacy requester",,,,not-a-date,,,"${JSON.stringify(rows[0].Messages).replaceAll('"', '""')}"`;
    await page.getByLabel(/النظام السابق|Source System/i).fill(`legacy-ui-invalid-${suffix}`);
    await page.getByLabel(/مرجع الدفعة|Batch Reference/i).fill(`batch-invalid-${suffix}`);
    await page.locator('input[type="file"]').setInputFiles({ name: "support-import-invalid.csv", mimeType: "text/csv", buffer: Buffer.from(invalidCsv, "utf8") });
    await page.getByRole("button", { name: /مراجعة التحقق|Review validation/i }).click();
    await expect(page.getByRole("alert")).toContainText(/تاريخ إنشاء صالح|valid creation date/i);
    await expect(page.getByTestId("legacy-import-preview")).toHaveCount(0);
    await expect(page.getByTestId("legacy-import-reconciliation")).toHaveCount(0);
    await expect(page.getByTestId("legacy-commit-btn")).toHaveCount(0);
    await saveArtifact(page, "10-support-admin.png");
  });

  test("HD-RESOURCE-01: Sequential Support Navigation Keeps Requests Bounded", async ({ page }) => {
    await loginUser(page, "support-manager@atlas.com");
    const counts = new Map<string, number>();
    const failures: string[] = [];
    const consoleErrors: string[] = [];
    page.on("request", (request) => {
      const path = new URL(request.url()).pathname;
      counts.set(path, (counts.get(path) ?? 0) + 1);
    });
    page.on("requestfailed", (request) => failures.push(`${request.url()} :: ${request.failure()?.errorText ?? "failed"}`));
    page.on("console", (message) => { if (message.type() === "error") consoleErrors.push(message.text()); });
    const routes = ["/support/queues", "/support/sla", "/support/reports", "/support/knowledge", "/support/admin"];
    for (let cycle = 0; cycle < 3; cycle += 1) {
      for (const route of routes) {
        await page.goto(route, { waitUntil: "domcontentloaded" });
        await expect(page.locator('[data-testid$="-page"]').first()).toBeVisible({ timeout: 20_000 });
      }
    }
    const heap = await page.evaluate(() => {
      const memory = (performance as Performance & { memory?: { usedJSHeapSize: number; jsHeapSizeLimit: number } }).memory;
      return memory ? { usedJSHeapSize: memory.usedJSHeapSize, jsHeapSizeLimit: memory.jsHeapSizeLimit } : null;
    });
    await test.info().attach("support-resource-evidence.json", {
      body: Buffer.from(JSON.stringify({ routes, cycles: 3, requestCounts: Object.fromEntries(counts), failures, consoleErrors, heap }, null, 2), "utf8"),
      contentType: "application/json"
    });
    expect(failures.filter((failure) => /ERR_INSUFFICIENT_RESOURCES|ERR_CONNECTION|ERR_FAILED/i.test(failure))).toEqual([]);
    expect(consoleErrors.filter((error) => /ERR_INSUFFICIENT_RESOURCES|Failed to load resource/i.test(error))).toEqual([]);
    expect(counts.get("/api/v1/support/knowledge/search") ?? 0).toBeLessThanOrEqual(8);
    expect(counts.get("/api/v1/support/portal/knowledge/search") ?? 0).toBe(0);
    expect(heap === null || heap.usedJSHeapSize < heap.jsHeapSizeLimit * 0.85).toBe(true);
  });

  test("HD-PORTAL-01: Fail-Closed Auth, Authenticated Customer Portal Reply, Knowledge, CSAT & Internal-Note Privacy", async ({ page }) => {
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

    // Search Public Knowledge from Portal (published visible, retired excluded)
    await page.getByPlaceholder(/ابحث في مقالات الدعم|Search Knowledge/i).fill("التسليم");
    await page.getByRole("button", { name: /تحديث|Refresh/i }).click();
    await expect(page.getByText(/إرشادات تأخر التسليم/i).first()).toBeVisible({ timeout: 10_000 });
    await expect(page.getByText(/دليل فحص الصيانة/i)).toHaveCount(0);

    // Open Closed seeded portal case (SUP-SEED-05), verify internal-note exclusion, submit CSAT & verify persisted
    await expect(page.getByText("SUP-SEED-05")).toBeVisible({ timeout: 10_000 });
    await page.getByText("SUP-SEED-05").click();
    await expect(page.getByText(/SECRET-INTERNAL-NOTE/i)).toHaveCount(0);
    await page.getByLabel(/ملاحظاتك حول الحل|Comment/i).fill("خدمة ممتازة وحل سريع");
    await page.getByRole("button", { name: /إرسال التقييم|Submit Rating/i }).click();
    await expect(page.getByText(/شكراً لك|recorded/i)).toBeVisible({ timeout: 10_000 });

    // Create new case from Portal, reply, upload & download attachment, and verify persistence
    await page.getByTestId("portal-new-case-btn").click();
    await page.getByLabel(/موضوع المشكلة|Subject/i).fill("طلب متابعة شحنة من البوابة");
    await page.getByLabel(/تفاصيل المشكلة|Description/i).fill("يرجى تزويدي برقم التتبع المحدث للشحنة.");
    await page.getByTestId("portal-submit-case-btn").click();
    await expect(page.getByText("طلب متابعة شحنة من البوابة").first()).toBeVisible({ timeout: 15_000 });

    // Reply to existing authorized case
    await page.getByLabel(/إرسال رد|Reply/i).fill("يرجى تأكيد موعد الوصول المتوقع للشحنة.");
    await page.getByRole("button", { name: /إرسال رد|Reply/i }).click();
    await expect(page.getByText("يرجى تأكيد موعد الوصول المتوقع للشحنة.").first()).toBeVisible({ timeout: 15_000 });

    // Upload & download authorized attachment via approved S3 presigned URL + ClamAV scan
    await page.getByTestId("portal-file-input").setInputFiles({
      name: "portal-evidence.txt",
      mimeType: "text/plain",
      buffer: Buffer.from("TODIR Portal Attachment Evidence 2026", "utf8")
    });
    await expect(page.getByText("portal-evidence.txt").first()).toBeVisible({ timeout: 20_000 });
    const [attMetaRes] = await Promise.all([
      page.waitForResponse((r) => r.url().includes("/api/v1/support/portal/cases/") && r.url().includes("/attachments/") && r.request().method() === "GET"),
      page.getByRole("button", { name: /تنزيل|Download/i }).first().click()
    ]);
    expect(attMetaRes.status()).toBe(200);
    const attMeta = (await attMetaRes.json()) as { downloadUrl?: string };
    expect(attMeta.downloadUrl).toContain("X-Amz-Signature=");
    const downloadRes = await page.request.get(attMeta.downloadUrl!);
    expect(downloadRes.status()).toBe(200);
    expect(await downloadRes.text()).toBe("TODIR Portal Attachment Evidence 2026");

    // Real cross-customer isolation using an actual persisted case belonging to another customer (SUP-SEED-02)
    const adminCtx = await page.context().browser()!.newContext({ baseURL: new URL(page.url()).origin });
    const adminCsrf = ((await (await adminCtx.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    await adminCtx.request.post("/api/v1/auth/login", {
      headers: { "X-CSRF-TOKEN": adminCsrf },
      data: { email: "admin@atlas.com", password: process.env.SEED_DEFAULT_PASSWORD ?? "TodirDev2026!" }
    });
    const allCases = (await (await adminCtx.request.get("/api/v1/support/cases?pageSize=25")).json()) as { items: Array<{ id: string; number: string }>; total: number };
    const otherCustomerCase = allCases.items.find((c) => c.number === "SUP-SEED-02");
    expect(otherCustomerCase?.id).toBeTruthy();
    await adminCtx.close();

    const portalList = (await (await page.request.get("/api/v1/support/portal/cases")).json()) as Array<{ id: string }>;
    expect(portalList.some((c) => c.id === otherCustomerCase!.id)).toBe(false);
    expect([403, 404]).toContain((await page.request.get(`/api/v1/support/portal/cases/${otherCustomerCase!.id}`)).status());
    const portalCsrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    expect([403, 404]).toContain(
      (
        await page.request.post(`/api/v1/support/portal/cases/${otherCustomerCase!.id}/reply`, {
          headers: { "X-CSRF-TOKEN": portalCsrf, "Idempotency-Key": `iso-reply-${Date.now()}` },
          data: { text: "Unauthorized cross-customer reply" }
        })
      ).status()
    );
    expect([403, 404]).toContain(
      (
        await page.request.post(`/api/v1/support/portal/cases/${otherCustomerCase!.id}/attachments/upload-intents`, {
          headers: { "X-CSRF-TOKEN": portalCsrf },
          data: { fileName: "x.txt", contentType: "text/plain", sizeBytes: 5 }
        })
      ).status()
    );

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
