import { expect, request as apiRequest, test, type Page } from "@playwright/test";
import { createHash, randomBytes } from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const entityId = process.env.TODIR_P6_TEST_ENTITY_ID;
const tenantId = process.env.TODIR_P6_TEST_TENANT_ID;
const webhookAccountId = process.env.TODIR_P6_BROWSER_META_ACCOUNT_ID;
const email = process.env.TODIR_P6_BROWSER_EMAIL;
const password = process.env.TODIR_P6_BROWSER_PASSWORD;
const apiBase = process.env.TODIR_P6_API_BASE_URL || "http://127.0.0.1:5080";
const evidenceDirectory = path.resolve("../artifacts/test-results/eoe-p6/browser");

async function csrf(page: Page): Promise<string> {
  const response = await page.request.get(`${apiBase}/api/v1/auth/csrf`);
  expect(response.ok()).toBeTruthy();
  return (await response.json() as { token: string }).token;
}

async function mobileAccessToken(page: Page): Promise<string> {
  const verifier = randomBytes(32).toString("base64url");
  const challenge = createHash("sha256").update(verifier).digest("base64url");
  const redirectUri = "com.todir.app:/oauth2redirect";
  const authorize = new URLSearchParams({
    client_id: "todir-mobile",
    response_type: "code",
    redirect_uri: redirectUri,
    scope: "tenant.write",
    code_challenge: challenge,
    code_challenge_method: "S256"
  });
  const response = await page.request.get(`${apiBase}/connect/authorize?${authorize.toString()}`, { maxRedirects: 0 });
  if (response.status() !== 302) {
    const body = (await response.text()).replace(/[A-Za-z0-9_-]{32,}/g, "<redacted>");
    throw new Error(`Mobile authorization returned ${response.status()} ${response.headers()["content-type"] ?? ""}: ${body.slice(0, 300)}`);
  }
  const location = response.headers().location;
  expect(location).toBeTruthy();
  const code = new URL(location!).searchParams.get("code");
  expect(code).toBeTruthy();
  const token = await page.request.post(`${apiBase}/connect/token`, {
    form: { grant_type: "authorization_code", client_id: "todir-mobile", redirect_uri: redirectUri, code: code!, code_verifier: verifier }
  });
  expect(token.status()).toBe(200);
  return (await token.json() as { access_token: string }).access_token;
}

test.describe("P6 notification preferences real Development journey", () => {
  test.setTimeout(120_000);

  test("member preferences are saved per company and remain usable in Arabic, English and mobile", async ({ page }) => {
    expect(entityId, "TODIR_P6_TEST_ENTITY_ID is required").toBeTruthy();
    expect(tenantId, "TODIR_P6_TEST_TENANT_ID is required").toBeTruthy();
    expect(webhookAccountId, "TODIR_P6_BROWSER_META_ACCOUNT_ID is required").toBeTruthy();
    expect(email, "TODIR_P6_BROWSER_EMAIL is required").toBeTruthy();
    expect(password, "TODIR_P6_BROWSER_PASSWORD is required").toBeTruthy();
    fs.mkdirSync(evidenceDirectory, { recursive: true });

    await page.addInitScript((activeEntityId) => {
      window.localStorage.setItem("todir_active_legal_entity_id", activeEntityId);
      window.localStorage.setItem("i18nextLng", "ar");
      window.sessionStorage.setItem("erp.current.legalEntityId", activeEntityId);
    }, entityId!);
    await page.goto("/");
    const loginResponse = await page.request.post("/api/v1/auth/login", {
      data: { email, password },
      headers: { "X-CSRF-TOKEN": await csrf(page) }
    });
    expect(loginResponse.status()).toBe(200);
    const mobileToken = await mobileAccessToken(page);
    const mobileApi = await apiRequest.newContext({ baseURL: apiBase });
    const mobileAuthorization = { Authorization: `Bearer ${mobileToken}` };
    const deviceId = crypto.randomUUID();
    const registerDevice = async (pushToken: string, language: "ar" | "en") => mobileApi.post("/api/v1/notifications/devices", {
      data: { deviceId, platform: "iOS", pushToken, language }, headers: mobileAuthorization
    });
    const initialDevice = await registerDevice(`p6-browser-token-${crypto.randomUUID()}`, "ar");
    const initialDeviceBody = await initialDevice.text();
    expect(initialDevice.status(), initialDeviceBody).toBe(200);
    expect((JSON.parse(initialDeviceBody) as { deviceId: string }).deviceId).toBe(deviceId);
    const rotatedDevice = await registerDevice(`p6-browser-token-${crypto.randomUUID()}`, "en");
    expect(rotatedDevice.status()).toBe(200);
    expect((await rotatedDevice.json()).language).toBe("en");
    const removedDevice = await mobileApi.delete(`/api/v1/notifications/devices/${deviceId}`, { headers: mobileAuthorization });
    expect(removedDevice.status()).toBe(204);
    const revokedDeviceId = crypto.randomUUID();
    const beforeLogout = await mobileApi.post("/api/v1/notifications/devices", {
      data: { deviceId: revokedDeviceId, platform: "Android", pushToken: `p6-browser-token-${crypto.randomUUID()}`, language: "ar" }, headers: mobileAuthorization
    });
    expect(beforeLogout.status()).toBe(200);
    const mobileLogout = await mobileApi.post("/api/v1/auth/logout", { headers: mobileAuthorization });
    expect(mobileLogout.status()).toBe(204);
    const revokedSessionRegistration = await mobileApi.post("/api/v1/notifications/devices", {
      data: { deviceId: revokedDeviceId, platform: "Android", pushToken: `p6-browser-token-${crypto.randomUUID()}`, language: "ar" }, headers: mobileAuthorization
    });
    expect([401, 403]).toContain(revokedSessionRegistration.status());
    await mobileApi.dispose();
    const invalidSignature = await page.request.post(`/api/v1/platform/communication/webhooks/${tenantId}/${webhookAccountId}/meta`, {
      data: { entry: [] }, headers: { "X-Hub-Signature-256": `sha256=${"0".repeat(64)}` }
    });
    expect(invalidSignature.status()).toBe(401);
    const crossTenantWebhook = await page.request.post(`/api/v1/platform/communication/webhooks/00000000-0000-4000-8000-000000000001/${webhookAccountId}/meta`, {
      data: { entry: [] }, headers: { "X-Hub-Signature-256": `sha256=${"0".repeat(64)}` }
    });
    expect(crossTenantWebhook.status()).toBe(404);
    const unknownAccountWebhook = await page.request.post(`/api/v1/platform/communication/webhooks/${tenantId}/00000000-0000-4000-8000-000000000002/meta`, {
      data: { entry: [] }, headers: { "X-Hub-Signature-256": `sha256=${"0".repeat(64)}` }
    });
    expect(unknownAccountWebhook.status()).toBe(404);
    const oversizedWebhook = await page.request.post(`/api/v1/platform/communication/webhooks/${tenantId}/${webhookAccountId}/meta`, {
      data: "x".repeat(262_145), headers: { "Content-Type": "application/json" }
    });
    expect(oversizedWebhook.status()).toBe(413);
    await page.goto(`/notifications?legalEntityId=${encodeURIComponent(entityId!)}`);
    await page.getByRole("button", { name: "Switch to Arabic" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("heading", { name: "الإشعارات", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "تفضيلات الإشعارات" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByText("البريد الإلكتروني: استلمه مزود الخدمة", { exact: true })).toBeVisible();

      const otherEntityId = process.env.TODIR_P6_OTHER_ENTITY_ID;
      expect(otherEntityId, "TODIR_P6_OTHER_ENTITY_ID is required").toBeTruthy();
      const otherEntityRead = await page.request.get(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(otherEntityId!)}`);
      expect(otherEntityRead.status()).toBe(403);
      const otherEntityDeliveryRead = await page.request.get(`/api/v1/notifications/delivery-statuses?legalEntityId=${encodeURIComponent(otherEntityId!)}&notificationIds=${crypto.randomUUID()}`);
      expect(otherEntityDeliveryRead.status()).toBe(403);

    const preferencesResponse = await page.request.get(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(entityId!)}`);
    expect(preferencesResponse.ok()).toBeTruthy();
    const deliveryStatusProbe = await page.request.get(`/api/v1/notifications/delivery-statuses?legalEntityId=${encodeURIComponent(entityId!)}&notificationIds=${crypto.randomUUID()}`);
    expect(deliveryStatusProbe.status()).toBe(200);
    expect(await deliveryStatusProbe.json()).toEqual([]);
    const original = await preferencesResponse.json() as { legalEntityId: string; emailEnabled: boolean; whatsAppEnabled: boolean };
    try {
      await expect(page.getByRole("checkbox", { name: "البريد الإلكتروني" })).toBeEnabled();
      await expect(page.getByRole("checkbox", { name: "واتساب" })).toBeDisabled();
      await expect(page.getByText("غير مهيأة لهذه الشركة")).toBeVisible();
      await page.getByRole("checkbox", { name: "البريد الإلكتروني" }).check();
      await expect.poll(async () => (await (await page.request.get(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(entityId!)}`)).json()).emailEnabled).toBe(true);
      const savedPreferences = await (await page.request.get(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(entityId!)}`)).json();
      expect(savedPreferences.emailAvailable).toBe(true);
      expect(savedPreferences.whatsAppAvailable).toBe(false);
      expect(savedPreferences.whatsAppEnabled).toBe(false);
      await page.screenshot({ path: path.join(evidenceDirectory, "notifications-arabic.png"), fullPage: true });

      await page.getByRole("button", { name: "التبديل إلى الإنجليزية" }).click();
      await expect(page.getByRole("heading", { name: "Notifications", exact: true })).toBeVisible();
      await expect(page.getByRole("heading", { name: "Delivery preferences" })).toBeVisible();
      await expect(page.getByText("Email: accepted by provider", { exact: true })).toBeVisible();
      await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
      await page.screenshot({ path: path.join(evidenceDirectory, "notifications-english.png"), fullPage: true });

      await page.setViewportSize({ width: 390, height: 844 });
      await expect(page.getByRole("heading", { name: "Delivery preferences" })).toBeVisible();
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
      expect(overflow).toBe(false);
      await page.screenshot({ path: path.join(evidenceDirectory, "notifications-mobile.png"), fullPage: true });
    } finally {
      await page.request.put(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(entityId!)}`, {
        data: original,
        headers: { "X-CSRF-TOKEN": await csrf(page) }
      });
    }
    const logout = await page.request.post("/api/v1/auth/logout", { headers: { "X-CSRF-TOKEN": await csrf(page) } });
    expect(logout.status()).toBe(204);
    const staleSessionRead = await page.request.get(`/api/v1/notifications/preferences?legalEntityId=${encodeURIComponent(entityId!)}`);
    expect(staleSessionRead.status()).toBe(401);
  });
});
