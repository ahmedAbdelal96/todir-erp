import { expect, test, type Page } from "@playwright/test";
import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const PASSWORD =
  process.env["TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD"] ??
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ??
  process.env["SEED_DEFAULT_PASSWORD"] ??
  "TodirDev2026!";

const ARTIFACTS_DIR = path.resolve(process.cwd(), "../artifacts/control-plane-fe5-final");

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

async function loginOperatorWithInMemoryMfa(
  page: Page,
  email: string,
  language: "ar" | "en" = "ar",
  existingSecret?: string
): Promise<string> {
  await page.context().clearCookies();
  const csrfRes = await page.request.get("/api/v1/auth/csrf");
  expect(csrfRes.ok()).toBeTruthy();
  const csrfToken = ((await csrfRes.json()) as { token: string }).token;

  const loginRes = await page.request.post("/api/v1/auth/login", {
    data: { email, password: PASSWORD },
    headers: { "X-CSRF-TOKEN": csrfToken }
  });
  expect(loginRes.ok()).toBeTruthy();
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

  let mfaSecret = existingSecret || process.env["TODIR_CONTROL_PLANE_ACCEPTANCE_MFA_SECRET"] || "";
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

  if (!mfaSecret) {
    const csrfEnroll = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const enrollRes = await page.request.post("/api/v1/auth/mfa/enroll", {
      headers: { "X-CSRF-TOKEN": csrfEnroll }
    });
    expect(enrollRes.ok()).toBeTruthy();
    const enrolled = (await enrollRes.json()) as {
      enrollmentToken: string;
      secretBase32: string;
    };
    const confirmCsrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const confirmRes = await page.request.post("/api/v1/auth/mfa/confirm", {
      data: {
        enrollmentToken: enrolled.enrollmentToken,
        code: generateTotp(enrolled.secretBase32)
      },
      headers: { "X-CSRF-TOKEN": confirmCsrf }
    });
    expect(confirmRes.ok()).toBeTruthy();
    mfaSecret = enrolled.secretBase32;
  }
  return mfaSecret;
}

async function completeMfaIfPrompted(page: Page, secret: string): Promise<void> {
  const dialog = page.getByRole("dialog", { name: /التحقق متعدد العوامل|Multi-Factor/i });
  const appeared = await dialog.waitFor({ state: "visible", timeout: 8000 }).then(() => true).catch(() => false);
  if (!appeared) return;
  await dialog.locator("input").fill(generateTotp(secret));
  await dialog.getByTestId("submit-mfa-step-up-btn").click();
  await expect(dialog).toBeHidden();
}

test.describe("Control Plane FE-5 Final Acceptance & Commercial Corrections", () => {
  test.describe.configure({ mode: "serial" });
  let sharedMfaSecret = "";

  test("verifies plan draft persistence, durable customer provisioning, FE-5 workflows, RTL/LTR, and mobile", async ({
    page
  }) => {
    test.setTimeout(90_000);
    fs.mkdirSync(ARTIFACTS_DIR, { recursive: true });
    const suffix = Date.now().toString().slice(-6);
    const mfaSecret = await loginOperatorWithInMemoryMfa(
      page,
      "control-plane-operator@atlas.com",
      "ar",
      sharedMfaSecret
    );
    sharedMfaSecret = mfaSecret;

    // 1. Plan draft persistence across browser reload (no transient React state)
    await page.goto("/admin/plans");
    await expect(page.getByTestId("admin-plans-page")).toBeVisible();
    const draftCode = `fe5-draft-${suffix}`;
    await page.getByRole("button", { name: /إنشاء باقة جديدة|New Plan/i }).click();
    const planDialog = page.getByRole("dialog");
    await planDialog.locator("#cp-plan-code").fill(draftCode);
    await planDialog.getByLabel(/الاسم بالإنجليزية|English Name/i).fill(`FE5 Draft ${suffix}`);
    await planDialog.getByLabel(/الاسم بالعربية|Arabic Name/i).fill(`مسودة FE5 ${suffix}`);
    await planDialog.getByTestId("submit-plan-btn").click();
    await expect(planDialog).toBeHidden();
    await page.getByPlaceholder(/ابحث برمز الباقة|Search by code/i).fill(draftCode);
    await expect(page.getByText(draftCode)).toBeVisible();

    await page.reload();
    await expect(page.getByTestId("admin-plans-page")).toBeVisible();
    await page.getByPlaceholder(/ابحث برمز الباقة|Search by code/i).fill(draftCode);
    await expect(page.getByText(draftCode)).toBeVisible();

    // 2. Durable customer provisioning + reload recovery + FE-5 Company Admin, Readiness, Support
    await page.goto("/admin/customers");
    await expect(page.getByTestId("admin-customers-page")).toBeVisible();
    await page.getByRole("button", { name: /إضافة عميل مباشر|Create Customer/i }).click();
    const companyName = `FE5 Acceptance Co ${suffix}`;
    await page.locator("#cp-create-contact").fill(`Tariq ${suffix}`);
    await page.locator("#cp-create-company").fill(companyName);
    await page.locator("#cp-create-email").fill(`tariq.${suffix}@example.com`);
    await page.getByTestId("submit-create-customer-btn").click();

    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();
    const customerUrl = page.url();

    await page.getByTestId("open-provision-company-btn").click();
    await page.getByTestId("submit-provisioning-btn").click();
    await completeMfaIfPrompted(page, mfaSecret);
    await expect(page.getByTestId("provisioning-one-time-password")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("dialog").getByRole("button", { name: /إغلاق النافذة|Close/i }).first().click();

    // Reload Customer 360 and verify durable provisioning + FE-5 sections recover without local state
    await page.goto(customerUrl);
    await expect(page.getByTestId("company-admin-section")).toBeVisible();
    await expect(page.getByTestId("open-block-tenant-btn")).toBeVisible();
    await expect(page.getByTestId("setup-readiness-section")).toBeVisible();
    await expect(page.getByTestId("support-access-section")).toBeVisible();
    await expect(page.getByTestId("open-issue-trial-btn")).toBeVisible();
    await expect(page.getByTestId("admin-customer-profile-page").getByText("الوصول مسموح")).toBeVisible();
    await expect(page.locator("body")).not.toContainText("النص غير متاح");
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "01-customer-360-fe5-ar.png"), fullPage: true });

    // Request Support Access
    await page.getByTestId("open-request-support-access-btn").click();
    await page.getByRole("dialog").locator("input").first().fill("Audit support case review");
    await page.getByTestId("submit-support-access-btn").click();
    await expect(page.getByTestId("support-access-section").getByText("Audit support case review")).toBeVisible();

    // Block & Restore Company Access
    await page.getByTestId("open-block-tenant-btn").click();
    await page.getByRole("dialog").locator("input").first().fill("Security hold check");
    await page.getByTestId("confirm-restriction-btn").click();
    await expect(page.getByTestId("open-restore-tenant-btn")).toBeVisible();

    await page.getByTestId("open-restore-tenant-btn").click();
    await page.getByRole("dialog").locator("input").first().fill("Hold cleared");
    await page.getByTestId("confirm-restriction-btn").click();
    await expect(page.getByTestId("open-block-tenant-btn")).toBeVisible();

    // 3. Operator Administration
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/operators']").click();
    await expect(page.getByTestId("admin-operators-page")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("control-plane-operator@atlas.com")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "02-operators-ar.png"), fullPage: true });

    // 4. Alerts via topbar bell + Operations page + English LTR + Mobile 390px
    await page.getByTestId("admin-alerts-bell").click();
    await expect(page.getByTestId("admin-alerts-page")).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId("admin-alerts-page").locator("table, [role='status']")).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "03-alerts-ar.png"), fullPage: true });

    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/operations']").click();
    await expect(page.getByTestId("admin-operations-page")).toBeVisible({ timeout: 15_000 });

    await page.getByTestId("admin-language-toggle").click();
    await expect(page.locator("main")).toHaveAttribute("dir", "ltr").catch(async () => {
      await expect(page.locator("[dir='ltr']").first()).toBeVisible();
    });
    await expect(page.getByTestId("admin-operations-page").getByText("The background Worker has not recorded an expiry job run yet.")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "04-operations-en.png"), fullPage: true });

    await page.setViewportSize({ width: 390, height: 844 });
    await page.evaluate((targetPath) => {
      window.history.pushState({}, "", targetPath);
      window.dispatchEvent(new PopStateEvent("popstate"));
    }, new URL(customerUrl).pathname);
    await expect(page.getByTestId("company-admin-section")).toBeVisible({ timeout: 20_000 });
    const hasHorizontalOverflow = await page.evaluate(
      () => document.documentElement.scrollWidth > document.documentElement.clientWidth
    );
    expect(hasHorizontalOverflow).toBeFalsy();
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "05-mobile-customer360.png"), fullPage: true });
  });

  test("renders restricted expired tenant admin portal with partial export notice", async ({
    page
  }) => {
    fs.mkdirSync(ARTIFACTS_DIR, { recursive: true });
    const suffix = Date.now().toString().slice(-6);
    const mfaSecret = await loginOperatorWithInMemoryMfa(
      page,
      "control-plane-operator@atlas.com",
      "ar",
      sharedMfaSecret
    );

    const csrfStep = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const stepUpRes = await page.request.post("/api/v1/auth/mfa/step-up", {
      data: { code: generateTotp(mfaSecret) },
      headers: { "X-CSRF-TOKEN": csrfStep }
    });
    expect(stepUpRes.ok()).toBeTruthy();

    // Create customer + provision tenant + publish plan + issue expired trial via API
    const csrf1 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const custRes = await page.request.post("/api/v1/admin/customers", {
      data: {
        contactName: `Expired Admin ${suffix}`,
        companyName: `Expired Co ${suffix}`,
        email: `expired.${suffix}@example.com`,
        acquisitionSource: "Direct"
      },
      headers: { "X-CSRF-TOKEN": csrf1 }
    });
    expect(custRes.ok()).toBeTruthy();
    const customer = (await custRes.json()) as { id: string };

    const csrf2 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const provRes = await page.request.post("/api/v1/admin/provisioning", {
      data: {
        customerId: customer.id,
        tenantSlug: `exp-${suffix}`,
        tenantName: `Expired Co ${suffix}`,
        loginDomain: `exp-${suffix}.todir.local`,
        legalName: `Expired Co ${suffix}`,
        countryCode: "EG",
        currencyCode: "EGP",
        timeZone: "Africa/Cairo",
        locale: "ar-EG",
        branchCode: "HQ",
        branchName: "Main Branch",
        administratorName: `Expired Admin ${suffix}`,
        administratorEmailPrefix: "admin"
      },
      headers: {
        "X-CSRF-TOKEN": csrf2,
        "Idempotency-Key": `exp-prov-${suffix}`
      }
    });
    expect(provRes.ok()).toBeTruthy();
    const prov = (await provRes.json()) as { tenantId: string; temporaryPassword: string };

    const csrf3 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const planRes = await page.request.post("/api/v1/admin/plans", {
      data: {
        code: `exp-plan-${suffix}`,
        name: `Exp Plan ${suffix}`,
        nameAr: `باقة منتهية ${suffix}`,
        visibility: "Private",
        active: true,
        price: 500,
        currencyCode: "EGP",
        periodUnit: "Month",
        periodCount: 1,
        displayOrder: 950,
        grants: [{ type: "Limit", key: "users", limit: 5 }],
        expectedVersion: 0
      },
      headers: { "X-CSRF-TOKEN": csrf3 }
    });
    expect(planRes.ok()).toBeTruthy();
    const plan = (await planRes.json()) as { id: string; version: number };

    const csrf4 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const pubRes = await page.request.post(`/api/v1/admin/plans/${plan.id}/publish`, {
      data: { expectedVersion: plan.version },
      headers: { "X-CSRF-TOKEN": csrf4 }
    });
    expect(pubRes.ok()).toBeTruthy();
    const pubPlan = (await pubRes.json()) as { version: number };

    const now = Date.now();
    const csrf5 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const trialRes = await page.request.post("/api/v1/admin/trials", {
      data: {
        customerId: customer.id,
        tenantId: prov.tenantId,
        planId: plan.id,
        planVersion: pubPlan.version,
        startsAt: new Date(now - 10 * 86400 * 1000).toISOString(),
        expiresAt: new Date(now - 86400 * 1000).toISOString(),
        idempotencyKey: `exp-trial-${suffix}`
      },
      headers: { "X-CSRF-TOKEN": csrf5 }
    });
    expect(trialRes.ok()).toBeTruthy();

    // Sign in as the expired tenant's designated administrator
    await page.context().clearCookies();
    const adminEmail = `admin@exp-${suffix}.todir.local`;
    const csrfT1 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const loginT = await page.request.post("/api/v1/auth/login", {
      data: { email: adminEmail, password: prov.temporaryPassword },
      headers: { "X-CSRF-TOKEN": csrfT1 }
    });
    expect(loginT.ok()).toBeTruthy();
    const loginTBody = (await loginT.json()) as { state?: string; challengeToken?: string };
    if (loginTBody.state === "ChangePassword" && loginTBody.challengeToken) {
      const csrfT2 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
      const chRes = await page.request.post("/api/v1/auth/password/initial", {
        data: { challengeToken: loginTBody.challengeToken, newPassword: PASSWORD },
        headers: { "X-CSRF-TOKEN": csrfT2 }
      });
      expect(chRes.ok()).toBeTruthy();

      const csrfT3 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
      const loginT2 = await page.request.post("/api/v1/auth/login", {
        data: { email: adminEmail, password: PASSWORD },
        headers: { "X-CSRF-TOKEN": csrfT3 }
      });
      expect(loginT2.ok()).toBeTruthy();
      const loginT2Body = (await loginT2.json()) as { state?: string };
      expect(loginT2Body.state).toBe("Authenticated");
    }

    const subProbe = await page.request.get("/api/v1/platform/tenant-commercial/subscription");
    expect(subProbe.ok()).toBeTruthy();

    await page.goto("/");

    const portal = page.getByTestId("expired-tenant-admin-portal");
    await expect(portal).toBeVisible({ timeout: 15_000 });
    await expect(portal.getByText(`Expired Admin ${suffix}`)).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId("request-partial-export-btn")).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "06-expired-tenant-portal-ar.png"), fullPage: true });
  });

  test("creates an operator, grants access, and completes the first sign-in", async ({ page, browser }) => {
    test.setTimeout(60_000);
    const suffix = Date.now().toString().slice(-6);
    const secret = await loginOperatorWithInMemoryMfa(page, "control-plane-operator@atlas.com", "ar", sharedMfaSecret);
    sharedMfaSecret = secret;
    await page.goto("/admin/operators");
    await expect(page.getByTestId("admin-operators-page")).toBeVisible();
    await page.getByRole("button", { name: "إضافة مشغّل" }).click();
    await page.getByRole("textbox", { name: "اسم الموظف" }).fill(`مشغّل قبول ${suffix}`);
    await page.getByRole("textbox", { name: "اسم المستخدم قبل @" }).fill(`cpui${suffix}`);
    await page.getByRole("checkbox", { name: "عرض العملاء" }).check();
    await page.getByTestId("create-operator-submit").click();
    await completeMfaIfPrompted(page, secret);
    const receipt = page.getByRole("dialog", { name: "بيانات دخول المشغّل الجديد" });
    await expect(receipt).toBeVisible();
    await expect(receipt).toContainText(`cpui${suffix}@atlas.com`);
    await expect(receipt).toContainText("أُنشئ الحساب ومُنحت الصلاحيات");
    await receipt.getByRole("button", { name: "إظهار كلمة المرور" }).click();
    const temporaryPassword = (await receipt.getByTestId("operator-temporary-password").textContent())!.trim();
    await receipt.getByRole("button", { name: "إخفاء كلمة المرور" }).click();
    await receipt.getByRole("button", { name: "إغلاق", exact: true }).click();
    await expect(page.getByText(`مشغّل قبول ${suffix}`)).toBeVisible();
    await page.screenshot({ path: path.join(ARTIFACTS_DIR, "07-created-operator-ar.png"), fullPage: true });

    const employeeContext = await browser.newContext({ baseURL: "http://127.0.0.1:5173" });
    try {
      const csrf = ((await (await employeeContext.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
      const login = await employeeContext.request.post("/api/v1/auth/login", {
        data: { email: `cpui${suffix}@atlas.com`, password: temporaryPassword },
        headers: { "X-CSRF-TOKEN": csrf }
      });
      expect(login.ok()).toBeTruthy();
      const loginBody = (await login.json()) as { state?: string; challengeToken?: string };
      if (loginBody.state === "ChangePassword") {
        const nextCsrf = ((await (await employeeContext.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
        const changed = await employeeContext.request.post("/api/v1/auth/password/initial", {
          data: { challengeToken: loginBody.challengeToken, newPassword: temporaryPassword },
          headers: { "X-CSRF-TOKEN": nextCsrf }
        });
        expect(changed.ok()).toBeTruthy();
      }
      const session = await employeeContext.request.get("/api/v1/admin/session");
      expect(session.ok()).toBeTruthy();
    } finally {
      await employeeContext.close();
    }
  });
  test("keeps real filtered operator pagination stable beyond the first page", async ({ page }) => {
    test.setTimeout(120_000);
    const marker = `PageProof-${crypto.randomUUID().replace(/-/g, "").slice(0, 10)}`;
    const secret = await loginOperatorWithInMemoryMfa(page, "control-plane-operator@atlas.com", "en", sharedMfaSecret);
    sharedMfaSecret = secret;
    const stepCsrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const stepUp = await page.request.post("/api/v1/auth/mfa/step-up", {
      data: { code: generateTotp(secret) },
      headers: { "X-CSRF-TOKEN": stepCsrf }
    });
    expect(stepUp.ok()).toBeTruthy();
    const created: Array<{ id: string; version: number }> = [];
    try {
      // More than one page, all through the real authorized create contract.
      // Unique fixture names ensure the count does not depend on other tests.
      for (let index = 0; index < 11; index += 1) {
        const csrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
        const response = await page.request.post("/api/v1/admin/operators", {
          data: {
            name: `${marker} ${index}`,
            emailPrefix: `${marker.toLowerCase().replace(/-/g, "")}${index}`,
            permissionCodes: ["control_plane.dashboard.read"],
            reason: "Control Plane multi-page acceptance fixture"
          },
          headers: { "X-CSRF-TOKEN": csrf }
        });
        expect(response.ok()).toBeTruthy();
        const result = (await response.json()) as { id: string; version: number };
        created.push({ id: result.id, version: result.version });
      }

      await page.goto("/admin/operators");
      const surface = page.getByTestId("admin-operators-page");
      await expect(surface).toBeVisible();
      const search = surface.getByRole("textbox", { name: "Search by name or email..." });
      await search.fill(marker);
      const pagination = surface.locator(".ui-pagination");
      const rows = surface.locator("tbody tr");
      await expect(rows).toHaveCount(11);
      await expect(rows.first()).toContainText(marker);
      await expect(pagination).toBeVisible();
      await pagination.locator("select").selectOption("10");
      await expect(rows).toHaveCount(10);
      await pagination.getByText("2", { exact: true }).click();
      await expect(rows).toHaveCount(1);
      await expect(rows.first()).toContainText(marker);
      // A parent render must not rearm the 300ms search debounce and reset page 2.
      await page.waitForTimeout(450);
      await expect(rows).toHaveCount(1);
      await expect(pagination.locator('[aria-current="page"]')).toHaveText("2");
    } finally {
      // Preserve the audit trail but revoke platform access from all test-owned identities.
      for (const operator of created) {
        const csrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
        const revoked = await page.request.put(`/api/v1/admin/operators/${operator.id}/permissions`, {
          data: {
            expectedVersion: operator.version,
            permissionCodes: ["control_plane.dashboard.read"],
            status: "Suspended",
            reason: "Control Plane multi-page acceptance fixture cleanup"
          },
          headers: { "X-CSRF-TOKEN": csrf }
        });
        expect(revoked.ok()).toBeTruthy();
      }
    }
  });

});
