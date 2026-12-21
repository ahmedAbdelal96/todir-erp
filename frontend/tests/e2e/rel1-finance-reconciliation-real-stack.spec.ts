import { test, expect } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';

const entityId = 'aad8a34b-344c-9e5b-8d58-57f182fc6528';
const evidenceDirectory = path.resolve(process.cwd(), '..', 'artifacts', 'test-results', 'compliance');

test('REL-1 finance reconciliation uses persisted Ledger and Subledger owner reads', async ({ page }) => {
  test.setTimeout(90_000);
  mkdirSync(evidenceDirectory, { recursive: true });
  await page.goto('/accounting');
  await page.waitForLoadState('networkidle');

  const emailInput = page.locator('#login-email');
  if (await emailInput.isVisible().catch(() => false)) {
    await page.getByRole('button', { name: /Atlas.*مسؤول النظام.*admin@atlas\.com|Atlas.*admin@atlas\.com/i }).click();
    await expect(emailInput).toBeHidden({ timeout: 20_000 });
  }

  const evidence = await page.evaluate(async ({ entityId }) => {
    const api = 'http://127.0.0.1:5080';
    const csrfResponse = await fetch(`${api}/api/v1/auth/csrf`, { credentials: 'include' });
    const { token } = await csrfResponse.json() as { token: string };
    // Use a fresh report date so this oracle executes the current Accounting implementation.
    const asOf = '2026-12-24';
    const reconciliations = [] as Array<{ type: string; id: string; asOfDate: string; sourceBalance: number | null; ledgerBalance: number | null; difference: number | null; status: string; diagnostics: string[] }>;
    const reconciliationHistoryCounts: Record<string, number> = {};
    for (const type of ['AR', 'AP', 'Inventory']) {
      const listResponse = await fetch(`${api}/api/v1/accounting/legal-entities/${entityId}/reconciliations?type=${type}&asOf=${asOf}&limit=50`, { credentials: 'include' });
      if (!listResponse.ok) throw new Error(`${type} reconciliation history returned HTTP ${listResponse.status}`);
      const existing = await listResponse.json() as Array<{ type: string; asOfDate: string; createdAt: string } & (typeof reconciliations)[number]>;
      const matching = existing.filter((item) => item.type === type && item.asOfDate === asOf).sort((left, right) => right.createdAt.localeCompare(left.createdAt));
      reconciliationHistoryCounts[type] = matching.length;
      const previous = matching[0];
      if (previous) {
        reconciliations.push(previous);
        continue;
      }
      const response = await fetch(`${api}/api/v1/accounting/legal-entities/${entityId}/reconciliations/${type}?asOf=${asOf}`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'X-CSRF-TOKEN': token, 'X-Correlation-Id': crypto.randomUUID() }
      });
      if (!response.ok) throw new Error(`${type} reconciliation returned HTTP ${response.status}`);
      reconciliations.push(await response.json());
    }
    const controlAccountsResponse = await fetch(`${api}/api/v1/subledger/reconciliation/control-accounts?legalEntityId=${entityId}&asOfDate=${asOf}`, { credentials: 'include' });
    if (!controlAccountsResponse.ok) throw new Error(`Subledger control-account read returned HTTP ${controlAccountsResponse.status}`);
    const controlAccounts = await controlAccountsResponse.json() as Array<{ direction: string; controlRole: string; controlAccountReference: string; controlConfigurationReference: string; baseCurrencyCode: string; subledgerBaseBalance: number }>;
    const readinessResponse = await fetch(`${api}/api/v1/accounting/legal-entities/${entityId}/readiness?asOf=${asOf}`, { credentials: 'include' });
    if (!readinessResponse.ok) throw new Error(`Accounting readiness returned HTTP ${readinessResponse.status}`);
    const readiness = await readinessResponse.json() as { items: Array<{ code: string; status: string; message: string }> };
    return { asOf, reconciliations, reconciliationHistoryCounts, controlAccounts, readiness };
  }, { entityId });

  expect(evidence.reconciliations.map((item) => item.type)).toEqual(['AR', 'AP', 'Inventory']);
  for (const item of evidence.reconciliations) {
    if (item.sourceBalance !== null && item.ledgerBalance !== null && item.difference !== null)
      expect(Number((item.sourceBalance - item.ledgerBalance).toFixed(2))).toBe(Number(item.difference.toFixed(2)));
    expect(['Reconciled', 'Difference', 'NotReady', 'NotApplicable']).toContain(item.status);
  }
  expect(evidence.controlAccounts.length).toBeGreaterThan(0);
  for (const type of ['AR', 'AP']) {
    const direction = type === 'AR' ? 'Receivable' : 'Payable';
    const sourceTotal = evidence.controlAccounts.filter((item) => item.direction === direction).reduce((total, item) => total + item.subledgerBaseBalance, 0);
    const reconciliation = evidence.reconciliations.find((item) => item.type === type)!;
    expect(Number(sourceTotal.toFixed(2))).toBe(Number(reconciliation.sourceBalance!.toFixed(2)));
  }
  const ar = evidence.reconciliations.find((item) => item.type === 'AR')!;
  const ap = evidence.reconciliations.find((item) => item.type === 'AP')!;
  expect(Number(ar.ledgerBalance!.toFixed(2))).toBe(716727.49);
  expect(Number(ar.difference!.toFixed(2))).toBe(-104462.49);
  expect(Number(ap.ledgerBalance!.toFixed(2))).toBe(582390);
  expect(Number(ap.difference!.toFixed(2))).toBe(-40000);
  expect(evidence.readiness.items.map((item) => item.code)).toEqual(expect.arrayContaining(['reconciliation.ar', 'reconciliation.ap', 'reconciliation.inventory']));
  writeFileSync(path.join(evidenceDirectory, 'rel1-finance-reconciliation.json'), `${JSON.stringify(evidence, null, 2)}\n`, 'utf8');
});

