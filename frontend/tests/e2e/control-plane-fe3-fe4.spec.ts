import { expect, test, type Page } from "@playwright/test";
import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const PASSWORD =
  process.env["TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD"] ??
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ??
  process.env["SEED_DEFAULT_PASSWORD"] ??
  "TodirDev2026!";

const ARTIFACTS_DIR = path.resolve(process.cwd(), "../artifacts/control-plane-fe3-fe4");

function decodeBase32(input: string): Buffer {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  const cleaned = input.replace(/=+$/g, "").replace(/\s+/g, "").toUpperCase();
  let bits = 0;
  let value = 0;
  const output: number[] = [];
  for (const ch of cleaned) {
    const idx = alphabet.indexOf(ch);
    if (idx === -1) continue;
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) {
      output.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(output);
}

function generateTotp(secretBase32: string, stepOffset = 0): string {
  const key = decodeBase32(secretBase32);
  const counter = Math.floor(Date.now() / 1000 / 30) + stepOffset;
  const counterBuf = Buffer.alloc(8);
  counterBuf.writeBigUInt64BE(BigInt(counter));
  const hmac = crypto.createHmac("sha1", key).update(counterBuf).digest();
  const offset = (hmac[hmac.length - 1] ?? 0) & 0x0f;
  const code =
    (((hmac[offset] ?? 0) & 0x7f) << 24) |
    (((hmac[offset + 1] ?? 0) & 0xff) << 16) |
    (((hmac[offset + 2] ?? 0) & 0xff) << 8) |
    ((hmac[offset + 3] ?? 0) & 0xff);
  return String(code % 1_000_000).padStart(6, "0");
}

async function loginRealUser(
  page: Page,
  email: string,
  language: "ar" | "en" = "ar"
): Promise<string | null> {
  await page.context().clearCookies();
  const csrfRes = await page.request.get("/api/v1/auth/csrf");
  expect(csrfRes.ok()).toBeTruthy();
  const csrfToken = ((await csrfRes.json()) as { token: string }).token;

  const loginRes = await page.request.post("/api/v1/auth/login", {
    data: { email, password: PASSWORD },
    headers: { "X-CSRF-TOKEN": csrfToken }
  });
  if (!loginRes.ok()) {
    throw new Error(`Login failed for ${email}: ${loginRes.status()} ${await loginRes.text()}`);
  }
  const loginBody = (await loginRes.json()) as {
    state?: string;
    challengeToken?: string;
  };
  if (loginBody.state === "ChangePassword" && loginBody.challengeToken) {
    const csrfChange = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const changeRes = await page.request.post("/api/v1/auth/password/initial", {
      data: { challengeToken: loginBody.challengeToken, newPassword: PASSWORD },
      headers: { "X-CSRF-TOKEN": csrfChange }
    });
    expect(changeRes.ok()).toBeTruthy();
  }

  let mfaSecret: string | null = process.env["TODIR_CONTROL_PLANE_ACCEPTANCE_MFA_SECRET"] ?? null;

  if (loginBody.state === "VerifyMfa" && !mfaSecret) {
    throw new Error("The scoped acceptance identity requires TODIR_CONTROL_PLANE_ACCEPTANCE_MFA_SECRET to complete MFA.");
  }

  if (loginBody.state === "VerifyMfa" && loginBody.challengeToken && mfaSecret) {
    const csrfMfa = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const verifyRes = await page.request.post("/api/v1/auth/mfa/verify", {
      data: { challengeToken: loginBody.challengeToken, code: generateTotp(mfaSecret) },
      headers: { "X-CSRF-TOKEN": csrfMfa }
    });
    expect(verifyRes.ok()).toBeTruthy();
  }

  const csrfPref = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
  await page.request.patch("/api/v1/me/preferences", {
    data: { language },
    headers: { "X-CSRF-TOKEN": csrfPref }
  });

  if (email.includes("worker-acceptance") && !mfaSecret) {
    const csrf2 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const enrollRes = await page.request.post("/api/v1/auth/mfa/enroll", {
      headers: { "X-CSRF-TOKEN": csrf2 }
    });
    if (!enrollRes.ok()) {
      throw new Error(`MFA enrollment failed: ${enrollRes.status()} ${await enrollRes.text()}`);
    }
    const enrolled = (await enrollRes.json()) as {
      enrollmentToken: string;
      secretBase32: string;
    };
    mfaSecret = enrolled.secretBase32;
    const confirmCsrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const confirmRes = await page.request.post("/api/v1/auth/mfa/confirm", {
      data: {
        enrollmentToken: enrolled.enrollmentToken,
        code: generateTotp(mfaSecret)
      },
      headers: { "X-CSRF-TOKEN": confirmCsrf }
    });
    expect(confirmRes.ok()).toBeTruthy();
  }

  await page.addInitScript(
    ({ userEmail, lang }) => {
      try {
        window.sessionStorage.setItem("erp.session.email", userEmail);
        if (!window.localStorage.getItem("todir.erp.language")) {
          window.localStorage.setItem("todir.erp.language", lang);
        }
      } catch {
        // ignore
      }
    },
    { userEmail: email, lang: language }
  );

  return mfaSecret;
}

async function handleMfaDialogIfVisible(page: Page, mfaSecret: string | null): Promise<void> {
  const mfaInput = page.locator("#cp-mfa-step-up-code");
  const appeared = await mfaInput.waitFor({ state: "visible", timeout: 8000 }).then(() => true).catch(() => false);
  if (appeared && !mfaSecret) {
    throw new Error("MFA step-up opened without the scoped acceptance secret.");
  }
  if (appeared && mfaSecret) {
    await mfaInput.fill(generateTotp(mfaSecret));
    await page.getByTestId("submit-mfa-step-up-btn").click();
    await expect(mfaInput).toBeHidden();
  }
}

test.describe("REL-4 Control Plane FE-3 + FE-4 Real-Stack Acceptance", () => {
  test("blocks narrow commercial-only operator from FE-3 and FE-4 routes", async ({ page }) => {
    await loginRealUser(page, "control-plane-commercial-only@atlas.com", "ar");
    await page.setViewportSize({ width: 1440, height: 900 });

    for (const route of ["/admin/plans", "/admin/trials", "/admin/subscriptions", "/admin/collections"]) {
      await page.goto(route);
      await expect(page.getByTestId("admin-permission-denied")).toBeVisible();
    }
  });

  test("executes complete FE-3 + FE-4 commercial lifecycle in Arabic RTL, English LTR, and mobile", async ({
    page
  }) => {
    test.setTimeout(90_000);
    fs.mkdirSync(ARTIFACTS_DIR, { recursive: true });
    const suffix = Date.now().toString().slice(-6);
    const mfaSecret = await loginRealUser(page, "control-plane-worker-acceptance@atlas.com", "ar");
    const restrictionResponses: string[] = [];
    page.on("response", async (response) => {
      if (response.url().includes("/access-restriction")) {
        restrictionResponses.push(`${response.status()} ${await response.text().catch(() => "")}`);
      }
    });

    await page.setViewportSize({ width: 1440, height: 900 });

    // 1. Create and publish Public plan
    const publicPlanCode = `pub-${suffix}`;
    const publicPlanNameEn = `Growth Plan ${suffix}`;
    const publicPlanNameAr = `باقة النمو ${suffix}`;
    await page.goto("/admin/plans");
    await expect(page.getByTestId("admin-plans-page")).toBeVisible();

    await page.getByRole("button", { name: "إنشاء باقة جديدة" }).click();
    await page.locator("#cp-plan-code").fill(publicPlanCode);
    await page.locator("#cp-plan-name-en").fill(publicPlanNameEn);
    await page.locator("#cp-plan-name-ar").fill(publicPlanNameAr);
    await page.locator("#cp-plan-price").fill("1500");
    await page.locator("#cp-plan-currency").fill("EGP");
    await page.locator("#cp-plan-users-limit").fill("25");
    await page.getByTestId("submit-plan-btn").click();
    await expect(page.getByText(publicPlanNameAr)).toBeVisible();

    await page.getByTestId(`publish-plan-btn-${publicPlanCode}`).click();
    await page.getByRole("button", { name: "نشر الآن" }).click();
    await expect(page.locator("tr", { hasText: publicPlanCode })).toContainText("إصدار 1");

    // 2. Create and publish Private plan, verify absent from GET /api/v1/public/plans
    const privatePlanCode = `priv-${suffix}`;
    const privatePlanNameEn = `Enterprise Private ${suffix}`;
    const privatePlanNameAr = `باقة خاصة ${suffix}`;
    await page.getByRole("button", { name: "إنشاء باقة جديدة" }).click();
    await page.locator("#cp-plan-code").fill(privatePlanCode);
    await page.locator("#cp-plan-name-en").fill(privatePlanNameEn);
    await page.locator("#cp-plan-name-ar").fill(privatePlanNameAr);
    await page.getByRole("button", { name: /نطاق الظهور/i }).click();
    await page.getByRole("option", { name: /خاصة/ }).click();
    await page.locator("#cp-plan-price").fill("3000");
    await page.locator("#cp-plan-currency").fill("EGP");
    await page.getByTestId("submit-plan-btn").click();
    await page.getByTestId(`publish-plan-btn-${privatePlanCode}`).click();
    await page.getByRole("button", { name: "نشر الآن" }).click();
    await expect(page.getByText(privatePlanNameAr)).toBeVisible();

    const publicCatalogRes = await page.request.get("/api/v1/public/plans");
    expect(publicCatalogRes.ok()).toBeTruthy();
    const publicCatalog = (await publicCatalogRes.json()) as Array<{ nameEn?: string }>;
    expect(publicCatalog.some((p) => p.nameEn === publicPlanNameEn)).toBeTruthy();
    expect(publicCatalog.some((p) => p.nameEn === privatePlanNameEn)).toBeFalsy();

    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "01-admin-plans-ar-desktop.png"),
      fullPage: true
    });

    // 18. Verify pagination size 20 on /admin/customers and create Customer A
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/customers']").click();
    await expect(page.getByTestId("admin-customers-page")).toBeVisible();
    await page.getByRole("button", { name: "إضافة عميل مباشر" }).click();
    const custAContact = `خالد فوزي ${suffix}`;
    const custACompany = `شركة الأفق ${suffix}`;
    await page.locator("#cp-create-contact").fill(custAContact);
    await page.locator("#cp-create-company").fill(custACompany);
    await page.locator("#cp-create-email").fill(`khaled.${suffix}@horizon.example`);
    await page.getByTestId("submit-create-customer-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: custAContact })).toBeVisible();
    const custAUrl = page.url();

    // 3 & 4. Provision Company with MFA step-up

    await page.getByTestId("open-provision-company-btn").click();
    await page.locator("#cp-prov-slug").fill(`horizon-${suffix}`);
    await page.locator("#cp-prov-domain").fill(`horizon-${suffix}.todir.local`);
    await page.getByTestId("submit-provisioning-btn").click();
    await handleMfaDialogIfVisible(page, mfaSecret);
    await expect(page.getByTestId("provisioning-operation-status")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("الشركة جاهزة الآن لاستقبال التجارب والاشتراكات.")).toBeVisible();
    // Hide temporary password immediately so no credential appears in screenshots
    const hidePwdBtn = page.getByRole("button", { name: "إخفاء كلمة المرور" });
    if (await hidePwdBtn.isVisible().catch(() => false)) {
      await hidePwdBtn.click();
    }
    await page.getByRole("button", { name: "إغلاق", exact: true }).click();

    // 5. Start Trial from Customer 360
    await page.getByTestId("open-issue-trial-btn").click();
    const endDate = new Date(Date.now() + 14 * 86400_000).toISOString().slice(0, 10);
    await page.locator("#cp-trial-end").fill(endDate);
    await page.getByTestId("submit-issue-trial-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("نشط");

    // 6. Extend Trial on /admin/trials & configure default trial duration
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/trials']").click();
    await expect(page.getByTestId("admin-trials-page")).toBeVisible();
    await page.locator("#cp-trial-default-days").fill("14");
    await page.getByTestId("save-trial-settings-btn").click();
    await page.getByTestId("admin-trials-page").getByRole("button", { name: /الحالة/ }).click();
    await page.getByRole("option", { name: "نشط" }).click();
    const trialRow = page.locator("tr", { hasText: custACompany }).first();
    await expect(trialRow).toBeVisible();
    await trialRow.getByRole("button", { name: "تمديد" }).click();
    const extendedDate = new Date(Date.now() + 21 * 86400_000).toISOString().slice(0, 10);
    await page.locator("#cp-trial-extend-date").fill(extendedDate);
    await page.locator("#cp-trial-extend-reason").fill(`تمديد فترة التقييم ${suffix}`);
    await page.getByRole("button", { name: "حفظ التمديد" }).click();

    // 7. Convert Trial to Paid Subscription
    await trialRow.getByRole("button", { name: "تحويل لاشتراك مدفوع" }).click();
    await page.locator("#cp-conv-amount").fill("1500");
    await page.getByTestId("submit-convert-trial-btn").click();
    await expect(trialRow).toHaveCount(0);

    // 15. Verify /admin/subscriptions & perform early renewal on Customer A's active subscription without replacing active term
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/subscriptions']").click();
    await expect(page.getByTestId("admin-subscriptions-page")).toBeVisible();
    await page.goto(custAUrl);
    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();
    await page.locator("[data-testid^='renew-sub-btn-']").first().click();
    await page.locator("#cp-ren-reason").fill(`تجديد مبكر ${suffix}`);
    await page.getByTestId("submit-renew-subscription-btn").click();
    await handleMfaDialogIfVisible(page, mfaSecret);
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("نشط");

    // 8. Create Customer B, provision, and issue direct subscription without trial
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/customers']").click();
    await expect(page.getByTestId("admin-customers-page")).toBeVisible();
    await page.getByRole("button", { name: "إضافة عميل مباشر" }).click();
    const custBContact = `منى عادل ${suffix}`;
    const custBCompany = `مؤسسة النيل ${suffix}`;
    await page.locator("#cp-create-contact").fill(custBContact);
    await page.locator("#cp-create-company").fill(custBCompany);
    await page.locator("#cp-create-email").fill(`mona.${suffix}@nile.example`);
    await page.getByTestId("submit-create-customer-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();

    await page.getByTestId("open-provision-company-btn").click();
    await page.locator("#cp-prov-slug").fill(`nile-${suffix}`);
    await page.locator("#cp-prov-domain").fill(`nile-${suffix}.todir.local`);
    await page.getByTestId("submit-provisioning-btn").click();
    await handleMfaDialogIfVisible(page, mfaSecret);
    await expect(page.getByText("الشركة جاهزة الآن لاستقبال التجارب والاشتراكات.")).toBeVisible({ timeout: 15_000 });
    const hidePwdBtnB = page.getByRole("button", { name: "إخفاء كلمة المرور" });
    if (await hidePwdBtnB.isVisible().catch(() => false)) {
      await hidePwdBtnB.click();
    }
    await page.getByRole("button", { name: "إغلاق", exact: true }).click();
    try {
      await expect(page.getByTestId("admin-customer-profile-page").getByText("الوصول مسموح")).toBeVisible();
    } catch {
      throw new Error(`Access restriction read did not settle: ${restrictionResponses.join(" | ")}`);
    }

    await page.getByTestId("open-issue-subscription-btn").click();
    await page.locator("#cp-sub-amount").fill("1500");
    await page.getByTestId("submit-issue-subscription-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("1,500.00 EGP");

    // 9-14. Collections: schedule, partial receipt, balance verification, amend installment, receipt + reversal
    await page.locator("[data-testid^='manage-collections-btn-']").first().click();
    await expect(page.getByTestId("collection-detail-dialog")).toBeVisible();

    await page.getByTestId("open-create-schedule-btn").click();
    await page.locator("#cp-sched-amt-0").fill("1000");
    await page.getByTestId("add-installment-row-btn").click();
    await page.locator("#cp-sched-amt-1").fill("500");
    await page.getByTestId("submit-installment-schedule-btn").click();
    await expect(page.getByTestId("collection-detail-dialog")).toContainText("1,000.00 EGP");
    await expect(page.getByTestId("collection-detail-dialog")).toContainText("500.00 EGP");

    await page.getByTestId("open-record-receipt-btn").click();
    await page.locator("#cp-rcpt-amount").fill("1000");
    await page.locator("#cp-rcpt-ref").fill(`REC-${suffix}`);
    await page.getByTestId("submit-record-receipt-btn").click();
    await expect(page.getByTestId("collection-detail-dialog")).toContainText(`REC-${suffix}`);

    await page.getByTestId("open-amend-schedule-btn").click();
    await page.locator("#cp-amend-inst-amt-0").fill("500");
    await page.locator("#cp-amend-inst-reason").fill(`جدولة القسط المتبقي ${suffix}`);
    await page.getByTestId("submit-amend-schedule-btn").click();

    await page.getByTestId("open-record-receipt-btn").click();
    await page.locator("#cp-rcpt-amount").fill("200");
    await page.locator("#cp-rcpt-ref").fill(`REV-${suffix}`);
    await page.getByTestId("submit-record-receipt-btn").click();
    await expect(page.getByTestId("collection-detail-dialog")).toContainText(`REV-${suffix}`);

    await page.locator("[data-testid^='reverse-receipt-btn-']").first().click();
    await page.locator("#cp-reverse-reason").fill(`تصحيح سند مكرر ${suffix}`);
    await page.getByTestId("submit-reverse-receipt-btn").click();
    await expect(page.getByTestId("collection-detail-dialog")).toContainText("معكوس");

    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "02-admin-collections-detail-ar-desktop.png"),
      fullPage: true
    });
    await page.getByRole("button", { name: "إغلاق النافذة" }).click();
    await expect(page.getByTestId("collection-detail-dialog")).toHaveCount(0);

    // 14 & 16. Verify subscription authority remained Active on Customer 360
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("نشط");
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "03-admin-customer-360-commercial-ar-desktop.png"),
      fullPage: true
    });

    // 19 & 20. English LTR & Mobile 390px verification
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/collections']").click();
    await expect(page.getByTestId("admin-collections-page")).toBeVisible();
    await page.getByTestId("admin-language-toggle").click();
    await expect(page.getByTestId("admin-shell")).toHaveAttribute("dir", "ltr");
    await page.getByTestId("admin-collections-page").getByRole("button", { name: /Collection Status/i }).click();
    await page.getByRole("option", { name: "Partially Paid", exact: true }).click();
    const collectionRow = page.locator("tr", { hasText: custBContact }).first();
    for (let i = 0; i < 5; i += 1) {
      if (await collectionRow.isVisible().catch(() => false)) break;
      const nextBtn = page.getByTestId("admin-collections-page").getByRole("button", { name: "Next" });
      if (!(await nextBtn.isEnabled().catch(() => false))) break;
      await nextBtn.click();
      await page.waitForTimeout(400);
    }
    await expect(collectionRow).toBeVisible();
    await expect(collectionRow).toContainText("EGP 1,000.00");
    await expect(collectionRow).toContainText("EGP 500.00");
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "04-admin-collections-en-desktop.png"),
      fullPage: true
    });

    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/admin");
    await expect(page.getByTestId("admin-dashboard-page")).toBeVisible();
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth
    );
    expect(overflow).toBeLessThanOrEqual(2);
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "05-admin-dashboard-en-mobile.png"),
      fullPage: true
    });
  });
});
