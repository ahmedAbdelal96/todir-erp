import { expect, test, type Page } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";

const PASSWORD =
  process.env["TODIR_CONTROL_PLANE_ACCEPTANCE_PASSWORD"] ??
  process.env["TODIR_ACCEPTANCE_PASSWORD"] ??
  process.env["SEED_DEFAULT_PASSWORD"] ??
  "TodirDev2026!";

const ARTIFACTS_DIR = path.resolve(process.cwd(), "../artifacts/control-plane-fe1-fe2");

async function loginRealUser(
  page: Page,
  email: string,
  language: "ar" | "en" = "ar"
): Promise<void> {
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
    const csrf2 = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const changeRes = await page.request.post("/api/v1/auth/password/initial", {
      data: { challengeToken: loginBody.challengeToken, newPassword: PASSWORD },
      headers: { "X-CSRF-TOKEN": csrf2 }
    });
    expect(changeRes.ok()).toBeTruthy();
  }

  const csrfPref = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
  await page.request.patch("/api/v1/me/preferences", {
    data: { language },
    headers: { "X-CSRF-TOKEN": csrfPref }
  });

  await page.addInitScript(
    ({ lang, userEmail }) => {
      if (!window.localStorage.getItem("todir.ui.language")) {
        window.localStorage.setItem("todir.ui.language", lang);
      }
      window.sessionStorage.setItem("erp.session.email", userEmail);
    },
    { lang: language, userEmail: email }
  );
}

test.describe("REL-4 Control Plane FE-1 + FE-2 Real-Stack Acceptance", () => {
  test("denies tenant administrator from /admin while keeping tenant ERP shell functional", async ({
    page
  }) => {
    await loginRealUser(page, "admin@atlas.com", "ar");

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/");
    await expect(page.locator("#app-sidebar")).toBeVisible();
    await expect(page.locator("#app-sidebar a[href^='/admin']")).toHaveCount(0);

    await page.goto("/admin");
    await expect(page.getByTestId("admin-access-denied")).toBeVisible();
    await expect(page.getByText("غير مصرح بدخول بوابة المشغّلين")).toBeVisible();
  });

  test("enforces permission-filtered navigation for narrow commercial-only operator", async ({
    page
  }) => {
    await loginRealUser(page, "control-plane-commercial-only@atlas.com", "ar");

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/admin");
    await expect(page).toHaveURL(/\/admin\/customers$/);
    await expect(page.getByTestId("admin-customers-page")).toBeVisible();

    const sidebarLinks = page.getByTestId("admin-sidebar-nav").locator("a");
    await expect(sidebarLinks).toHaveCount(1);
    await expect(sidebarLinks.first()).toHaveAttribute("href", "/admin/customers");

    await page.goto("/admin/inquiries");
    await expect(page.getByTestId("admin-permission-denied")).toBeVisible();
  });

  test("executes full FE-1 + FE-2 operator journey in Arabic RTL, English LTR, and mobile", async ({
    page
  }) => {
    fs.mkdirSync(ARTIFACTS_DIR, { recursive: true });
    const uniqueSuffix = Date.now().toString().slice(-6);
    const inquiryContact = `سارة محمود ${uniqueSuffix}`;
    const inquiryCompany = `شركة النخبة للتجارة ${uniqueSuffix}`;
    const inquiryEmail = `sara.${uniqueSuffix}@elite-trade.example`;
    const directContact = `طارق منصور ${uniqueSuffix}`;
    const directEmail = `tarek.${uniqueSuffix}@direct-co.example`;

    // 5. Controlled real public inquiry submission (anonymous, no tenant/trial created)
    const publicCsrf = ((await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string }).token;
    const publicInquiryRes = await page.request.post("/api/v1/public/inquiries", {
      data: {
        contactName: inquiryContact,
        companyName: inquiryCompany,
        email: inquiryEmail,
        phone: `+201099${uniqueSuffix}`,
        requestType: "Demo",
        note: `طلب عرض توضيحي للمبيعات والمخزون ${uniqueSuffix}`
      },
      headers: {
        "Idempotency-Key": `fe2-e2e-inquiry-${uniqueSuffix}`,
        "X-CSRF-TOKEN": publicCsrf
      }
    });
    expect(publicInquiryRes.status()).toBe(202);

    // 1. Authorized operator login and /admin session
    await loginRealUser(page, "control-plane-operator@atlas.com", "ar");
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/admin");

    await expect(page.getByTestId("admin-shell")).toBeVisible();
    await expect(page.getByTestId("admin-dashboard-page")).toBeVisible();
    await expect(page.getByTestId("admin-sidebar-nav").locator("a")).toHaveCount(9);
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "01-admin-dashboard-ar-desktop.png"),
      fullPage: true
    });

    // 6. Same inquiry appears in Marketing + search/filters work
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/inquiries']").click();
    await expect(page.getByTestId("admin-inquiries-page")).toBeVisible();

    const searchBox = page.getByTestId("admin-inquiries-page").locator("input[type='search'], input[placeholder*='بحث']").first();
    await searchBox.fill(uniqueSuffix);
    await searchBox.press("Enter");
    await expect(page.getByText(inquiryContact)).toBeVisible();
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "02-admin-inquiries-ar-desktop.png"),
      fullPage: true
    });

    // 8. Navigate from Inquiry -> Customer 360 without creating a duplicate customer
    await page.getByRole("button", { name: "ملف العميل" }).first().click();
    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: inquiryContact })).toBeVisible();
    const inquiryCustomerUrl = page.url();

    // 7. Operator assignment and follow-up activity
    await page.getByTestId("open-assign-operator-btn").click();
    await page.getByTestId("submit-assign-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("مشغّل المنصة");

    await page.getByTestId("open-add-activity-btn").click();
    await page.locator("#cp-act-note").fill(`تم الاتصال وتحديد موعد العرض ${uniqueSuffix}`);
    await page.getByTestId("submit-activity-btn").click();
    await expect(page.getByText(`تم الاتصال وتحديد موعد العرض ${uniqueSuffix}`)).toBeVisible();

    // 9. Prospect conversion preserving same customer identity
    await page.getByTestId("open-convert-customer-btn").click();
    await page.getByRole("button", { name: "تأكيد التحويل" }).click();
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("عميل فعلي");
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("تم الاتفاق");

    // 11. Reload and verify persisted readback at same URL
    await page.reload();
    await expect(page).toHaveURL(inquiryCustomerUrl);
    await expect(page.getByTestId("admin-customer-profile-page")).toContainText("عميل فعلي");
    await expect(page.getByText(`تم الاتصال وتحديد موعد العرض ${uniqueSuffix}`)).toBeVisible();

    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "03-admin-customer-360-ar-desktop.png"),
      fullPage: true
    });

    // 10. Direct customer creation
    await page.getByTestId("admin-sidebar-nav").locator("a[href='/admin/customers']").click();
    await expect(page.getByTestId("admin-customers-page")).toBeVisible();
    await page.getByRole("button", { name: "إضافة عميل مباشر" }).click();
    await page.locator("#cp-create-contact").fill(directContact);
    await page.locator("#cp-create-email").fill(directEmail);
    await page.locator("#cp-create-note").fill(`عميل مباشر ${uniqueSuffix}`);
    await page.getByTestId("submit-create-customer-btn").click();
    await expect(page.getByTestId("admin-customer-profile-page")).toBeVisible();
    await expect(page.getByRole("heading", { name: directContact })).toBeVisible();

    // 13. English LTR parity
    await page.getByTestId("admin-language-toggle").click();
    await expect(page.getByTestId("admin-shell")).toHaveAttribute("dir", "ltr");
    await expect(page.getByText("Identity & Contact Details")).toBeVisible();
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "04-admin-customer-360-en-desktop.png"),
      fullPage: true
    });

    // 14. Mobile 390px layout
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/admin");
    await expect(page.getByTestId("admin-dashboard-page")).toBeVisible();
    const hasOverflow = await page.evaluate(
      () => document.documentElement.scrollWidth > window.innerWidth + 2
    );
    expect(hasOverflow).toBe(false);
    await page.screenshot({
      path: path.join(ARTIFACTS_DIR, "05-admin-dashboard-en-mobile.png"),
      fullPage: true
    });
  });
});
