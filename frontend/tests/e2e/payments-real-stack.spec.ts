import { expect, test, type Page } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

const ENTITY_ID = 'aad8a34b-344c-9e5b-8d58-57f182fc6528';
const ARTIFACTS_DIR = path.resolve('artifacts/payments-acceptance/real-stack');

async function csrfToken(page: Page): Promise<string> {
  const response = await page.request.get('/api/v1/auth/csrf');
  expect(response.ok()).toBeTruthy();
  return (await response.json()).token;
}

async function postJson(page: Page, url: string, body: unknown, key?: string) {
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    'X-CSRF-TOKEN': await csrfToken(page)
  };
  if (key) headers['Idempotency-Key'] = key;
  return page.request.post(url, { headers, data: body });
}

async function capture(page: Page, filename: string) {
  await page.screenshot({ path: path.join(ARTIFACTS_DIR, filename), fullPage: true });
}

test('W2 real-stack multi-item payment allocation persists across two installments', async ({ page }) => {
  fs.mkdirSync(ARTIFACTS_DIR, { recursive: true });
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/');
  await page.context().clearCookies();
  await page.evaluate(() => {
    localStorage.clear();
    sessionStorage.clear();
    localStorage.setItem('i18nextLng', 'ar');
  });

  const login = await page.request.post('/api/v1/auth/login', {
    headers: { 'X-CSRF-TOKEN': await csrfToken(page) },
    data: { email: 'admin@atlas.com', password: process.env.ERP_DEV_PASSWORD || process.env.SEED_DEFAULT_PASSWORD }
  });
  expect(login.status()).toBe(200);
  const sessionContextResponse = await page.request.get('/api/v1/session/context');
  expect(sessionContextResponse.ok()).toBeTruthy();
  const sessionContext = await sessionContextResponse.json();
  const branchId = (sessionContext.context?.branches as Array<{ id: string; legalEntityId: string }> | undefined)
    ?.find((branch) => branch.legalEntityId === ENTITY_ID)?.id;
  expect(branchId).toBeTruthy();

  const customerInvoices = await page.request.get(`/api/v1/invoicing/customer-invoices?legalEntityId=${ENTITY_ID}&currencyCode=EGP&lifecycle=Draft&page=1&pageSize=50`);
  expect(customerInvoices.ok()).toBeTruthy();
  const invoicePage = await customerInvoices.json();
  const seedInvoice = invoicePage.items?.[0];
  expect(seedInvoice?.id).toBeTruthy();

  const seedInvoiceResponse = await page.request.get(`/api/v1/invoicing/customer-invoices/${seedInvoice.id}?legalEntityId=${ENTITY_ID}`);
  expect(seedInvoiceResponse.ok()).toBeTruthy();
  const seedInvoiceDetail = await seedInvoiceResponse.json();
  const seedLine = seedInvoiceDetail.lines.find((line: { productVariantId?: string; unitOfMeasureId?: string }) => line.productVariantId && line.unitOfMeasureId);
  expect(seedLine).toBeTruthy();

  const paymentTermsResponse = await page.request.get('/api/v1/finbase/payment-terms?includeArchived=false');
  expect(paymentTermsResponse.ok()).toBeTruthy();
  const paymentTerms = await paymentTermsResponse.json();
  const installmentTerm = paymentTerms.find((term: { code: string; status: string }) => term.code === 'INSTALL3' && term.status === 'Active');
  expect(installmentTerm?.id).toBeTruthy();

  const accountsResponse = await page.request.get(`/api/v1/payments/legal-entities/${ENTITY_ID}/accounts`);
  expect(accountsResponse.ok()).toBeTruthy();
  const accounts = await accountsResponse.json();
  const receivingAccount = accounts.find((account: { code: string; status: string; currencyCode?: string }) =>
    account.code === 'BANK-EGP-MAIN' && account.status === 'Active' && account.currencyCode === 'EGP');
  expect(receivingAccount?.id).toBeTruthy();

  const today = new Date().toISOString().slice(0, 10);
  const uniqueKey = `w2-multi-allocation-${crypto.randomUUID()}`;
  const invoiceCreate = await postJson(page, '/api/v1/invoicing/customer-invoices', {
    legalEntityId: ENTITY_ID,
    branchId,
    partyId: seedInvoiceDetail.partyId,
    addressId: null,
    documentDate: today,
    postingDate: today,
    taxDate: today,
    supplyDate: null,
    currencyCode: 'EGP',
    paymentTermId: installmentTerm.id,
    supplierInvoiceNumber: null,
    lines: [{
      productVariantId: seedLine.productVariantId,
      unitOfMeasureId: seedLine.unitOfMeasureId,
      unitCode: seedLine.unitCode,
      description: 'Three-installment collection acceptance',
      quantity: '3',
      unitPrice: '100.00',
      discountAmount: '0',
      priceOverrideReason: 'W2 payment allocation acceptance'
    }],
    priceMode: 'Exclusive'
  });
  expect(invoiceCreate.status()).toBe(201, await invoiceCreate.text());
  const invoiceDraft = await invoiceCreate.json();
  const finalize = await postJson(page,
    `/api/v1/invoicing/customer-invoices/${invoiceDraft.id}/finalize?legalEntityId=${ENTITY_ID}`,
    { version: invoiceDraft.version, idempotencyKey: `${uniqueKey}:invoice-finalize` });
  if (!finalize.ok()) {
    throw new Error(`Customer invoice finalization failed (${finalize.status()}): ${await finalize.text()}`);
  }
  const finalizedInvoice = await finalize.json();
  expect(finalizedInvoice.openItemIds).toHaveLength(3);

  const paymentResponse = await postJson(page, `/api/v1/payments/legal-entities/${ENTITY_ID}/incoming`, {
    legalEntityId: ENTITY_ID,
    branchId,
    type: 'CustomerReceipt',
    partyId: seedInvoiceDetail.partyId,
    amount: '40.00',
    currencyCode: 'EGP',
    method: 'BankTransfer',
    paymentAccountId: receivingAccount.id,
    paymentDate: today,
    postingDate: today,
    valueDate: today,
    bankReference: uniqueKey,
    customerReference: null,
    supplierReference: null,
    sourceType: 'Manual',
    sourceReference: null
  }, `${uniqueKey}:payment-create`);
  expect(paymentResponse.status()).toBe(201, await paymentResponse.text());
  const payment = await paymentResponse.json();
  const completedResponse = await page.request.post(`/api/v1/payments/legal-entities/${ENTITY_ID}/${payment.id}/complete`, {
    headers: { 'X-CSRF-TOKEN': await csrfToken(page), 'Idempotency-Key': `${uniqueKey}:payment-complete` }
  });
  expect(completedResponse.ok()).toBeTruthy();

  const openItemsUrl = `/api/v1/subledger/open-items?legalEntityId=${ENTITY_ID}&partyId=${seedInvoiceDetail.partyId}&openOnly=true&limit=50&search=${finalizedInvoice.invoiceId}&currencyCode=EGP`;
  const beforeResponse = await page.request.get(openItemsUrl);
  expect(beforeResponse.ok()).toBeTruthy();
  const beforeItems = (await beforeResponse.json()).items as Array<{ id: string; openTransactionAmount: number | string }>;
  expect(beforeItems).toHaveLength(3);
  const beforeById = new Map(beforeItems.map((item) => [item.id, item.openTransactionAmount]));

  await page.goto(`/payments/${payment.id}?legalEntityId=${ENTITY_ID}&branchId=${branchId}`);
  await expect(page.locator('h1')).toContainText(payment.number);
  const languageToggle = page.locator('button.topbar-lang-btn');
  await expect(languageToggle).toBeVisible();
  await languageToggle.click();
  await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
  await capture(page, '01-payment-detail-en.png');
  await languageToggle.click();
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

  const applyButton = page.getByRole('button', { name: 'تخصيص على فواتير مستحقة' });
  await expect(applyButton).toBeVisible();
  await applyButton.click();
  const dialog = page.getByRole('dialog', { name: /تخصيص رصيد الدفعة على الفواتير/i });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText(/يمكن تخصيص الدفعة على عدة فواتير أو بنود مفتوحة/i)).toBeVisible();

  const targetCheckboxes = dialog.getByRole('checkbox', { name: new RegExp(`تحديد.*${finalizedInvoice.documentNumber}`) });
  await expect(targetCheckboxes).toHaveCount(3);
  await targetCheckboxes.nth(0).check();
  await targetCheckboxes.nth(1).check();
  await dialog.getByRole('spinbutton').nth(0).fill('10.00');
  await dialog.getByRole('spinbutton').nth(1).fill('15.00');
  await expect(dialog.getByText('25.00 ج.م')).toBeVisible();
  await expect(dialog.getByText('15.00 ج.م')).toBeVisible();
  await capture(page, '02-payment-multi-item-allocation-ar.png');

  await page.setViewportSize({ width: 390, height: 844 });
  await expect(dialog).toBeVisible();
  const mobileWidths = await page.evaluate(() => ({ document: document.documentElement.scrollWidth, viewport: window.innerWidth }));
  expect(mobileWidths.document).toBeLessThanOrEqual(mobileWidths.viewport + 1);
  const mobileItemColumns = await dialog.locator('.payments-apply-item').first().evaluate((element) =>
    getComputedStyle(element).gridTemplateColumns.trim().split(/\s+/).length
  );
  expect(mobileItemColumns).toBe(1);
  const mobileDateDirection = await dialog.locator('.payments-apply-dates').first().evaluate((element) =>
    getComputedStyle(element).flexDirection
  );
  expect(mobileDateDirection).toBe('column');
  const dialogBody = dialog.locator('.ui-dialog-body');
  await dialogBody.evaluate((element) => { element.scrollTop = element.scrollHeight; });
  await expect(dialog.getByRole('button', { name: 'تأكيد تسوية الفاتورة' })).toBeVisible();
  await capture(page, '03-payment-multi-item-allocation-mobile-390px.png');
  await page.setViewportSize({ width: 1280, height: 900 });
  const applicationResponsePromise = page.waitForResponse((response) =>
    response.request().method() === 'POST' && response.url().includes(`/payments/legal-entities/${ENTITY_ID}/${payment.id}/applications`),
    { timeout: 15000 }
  );
  await dialog.getByRole('button', { name: 'تأكيد تسوية الفاتورة' }).click();
  const applicationResponse = await applicationResponsePromise;
  expect(applicationResponse.ok(), `${applicationResponse.url()} ${await applicationResponse.text()}`).toBeTruthy();
  await expect(dialog).not.toBeVisible({ timeout: 15000 });

  const afterResponse = await page.request.get(openItemsUrl);
  expect(afterResponse.ok()).toBeTruthy();
  const afterItems = (await afterResponse.json()).items as Array<{ id: string; openTransactionAmount: number | string }>;
  const afterById = new Map(afterItems.map((item) => [item.id, item.openTransactionAmount]));
  expect(Number(afterById.get(finalizedInvoice.openItemIds[0]))).toBeCloseTo(Number(beforeById.get(finalizedInvoice.openItemIds[0]) ?? 0) - 10, 2);
  expect(Number(afterById.get(finalizedInvoice.openItemIds[1]))).toBeCloseTo(Number(beforeById.get(finalizedInvoice.openItemIds[1]) ?? 0) - 15, 2);
  expect(Number(afterById.get(finalizedInvoice.openItemIds[2]))).toBe(Number(beforeById.get(finalizedInvoice.openItemIds[2])));
  const paymentAfter = await page.request.get(`/api/v1/payments/legal-entities/${ENTITY_ID}/${payment.id}`);
  expect(paymentAfter.ok()).toBeTruthy();
  expect((await paymentAfter.json()).state).toBe('Completed');
});
