import { test, expect } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import path from 'node:path';

const evidenceDirectory = path.resolve(process.cwd(), '..', 'artifacts', 'test-results', 'compliance');
const tenantId = '26cdd4dd-5bda-4fbd-8544-7cb3c0abf101';
const legalEntityId = '26cdd4dd-5bda-4fbd-8544-7cb3c0abf102';
const invoiceId = '01a29983-0a38-7953-92e4-3b505443ffa0';

test('REL1 persisted Compliance state renders in English and Arabic for its authorized operator', async ({ page }) => {
  test.setTimeout(120_000);
  mkdirSync(evidenceDirectory, { recursive: true });
  const password = process.env.TODIR_REL1_ACCEPTANCE_PASSWORD ?? process.env.SEED_DEFAULT_PASSWORD ?? 'TodirDev2026!';

  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto(`/invoicing/customer-invoices/${invoiceId}`);
  await page.waitForLoadState('networkidle');

  const emailInput = page.locator('#login-email');
  if (await emailInput.isVisible().catch(() => false)) {
    await emailInput.fill('operator@rel1-acceptance.local');
    await page.locator('#login-password').fill(password);
    await page.getByRole('button', { name: /تسجيل الدخول|Sign in/i }).click();
    await expect(emailInput).toBeHidden({ timeout: 20_000 });
  }

  const sessionResponse = await page.request.get('/api/v1/session');
  expect(sessionResponse.status()).toBe(200);
  const session = await sessionResponse.json();
  expect(session.authenticated).toBe(true);
  expect(session.tenantId).toBe(tenantId);
  const sessionContextResponse = await page.request.get('/api/v1/session/context');
  expect(sessionContextResponse.status()).toBe(200);
  const sessionContext = await sessionContextResponse.json();
  expect(sessionContext.membershipId).toBe('26cdd4dd-5bda-4fbd-8544-7cb3c0abf106');
  const statusResponse = await page.request.get(`/api/v1/compliance/invoices/${invoiceId}?legalEntityId=${legalEntityId}`);
  expect(statusResponse.status()).toBe(200);
  const status = await statusResponse.json();
  expect(status.legalEntityId).toBe(legalEntityId);
  expect(status.state).toBe('CancelPending');
  await page.goto(`/invoicing/customer-invoices/${invoiceId}`);
  const switchToEnglish = page.getByRole('button', { name: /Switch to English|التبديل إلى الإنجليزية/i });
  await expect(switchToEnglish).toBeVisible();
  await switchToEnglish.click();
  await expect(page.getByRole('button', { name: /Switch to Arabic/i })).toBeVisible();

  const complianceHeading = page.getByRole('heading', { name: /Tax & Regulatory Compliance|حالة الامتثال والربط الضريبي/ });
  await expect(complianceHeading).toBeVisible();
  let complianceCard = page.locator('.ui-surface').filter({ has: complianceHeading });
  await expect(complianceCard).toContainText('Cancellation pending');
  await expect(complianceCard.getByRole('button', { name: 'Check status with authority' })).toBeVisible();
  await expect(complianceCard.getByRole('button', { name: 'Request cancellation' })).toHaveCount(0);
  await complianceCard.scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(evidenceDirectory, 'rel1-compliance-cancel-pending-en.png') });
  await complianceCard.getByRole('button', { name: 'Check status with authority' }).click();
  await expect(complianceCard.getByRole('alert')).toContainText('The action could not be confirmed. Check the current status before trying again.');
  await page.screenshot({ path: path.join(evidenceDirectory, 'rel1-compliance-cancel-pending-error-en.png') });

  await page.getByRole('button', { name: /Switch to Arabic/i }).click();
  await expect(complianceHeading).toHaveText('حالة الامتثال والربط الضريبي');
  complianceCard = page.locator('.ui-surface').filter({ has: complianceHeading });
  await expect(complianceCard).toContainText('إلغاء الطلب قيد المعالجة');
  await expect(complianceCard.getByRole('button', { name: 'التحقق من الحالة لدى المصلحة' })).toBeVisible();
  await expect(complianceCard.getByRole('button', { name: 'طلب الإلغاء' })).toHaveCount(0);
  await complianceCard.scrollIntoViewIfNeeded();
  await page.screenshot({ path: path.join(evidenceDirectory, 'rel1-compliance-cancel-pending-ar.png') });
  await complianceCard.getByRole('button', { name: 'التحقق من الحالة لدى المصلحة' }).click();
  await expect(complianceCard.getByRole('alert')).toContainText('تعذر تأكيد الإجراء. تحقّق من الحالة الحالية قبل المحاولة مرة أخرى.');
  await page.screenshot({ path: path.join(evidenceDirectory, 'rel1-compliance-cancel-pending-error-ar.png') });
});
