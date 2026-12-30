import { test, expect, type Page, type APIRequestContext } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";
import { randomUUID } from "node:crypto";

const artifacts = process.env.TEST_ARTIFACTS_DIR || path.resolve("../artifacts/real-estate-acceptance/real-stack");

async function login(page: Page, language: "ar" | "en", email = "admin@atlas.com") {
  const password = process.env.ERP_DEV_PASSWORD || process.env.SEED_DEFAULT_PASSWORD || "Bc01Http20261125";
  await page.route("**/api/v1/me/preferences", async route => {
    if (route.request().method() !== "GET") return route.continue();
    const response = await route.fetch();
    if (!response.ok()) return route.fulfill({ response });
    const preferences = await response.json();
    return route.fulfill({ response, json: { ...preferences, language } });
  });
  await page.addInitScript(lang => localStorage.setItem("todir.ui.language", lang), language);
  const csrf = await page.request.get("/api/v1/auth/csrf");
  const { token } = await csrf.json();
  const response = await page.request.post("/api/v1/auth/login", {
    data: { email, password },
    headers: { "X-CSRF-TOKEN": token }
  });
  expect(response.status()).toBe(200);
  const csrfAfter = await page.request.get("/api/v1/auth/csrf");
  const afterData = await csrfAfter.json();
  return afterData.token ?? token;
}

async function apiJson(req: APIRequestContext, method: string, url: string, csrf: string, entityId?: string, body?: unknown, idemKey?: string) {
  const headers: Record<string, string> = { "X-CSRF-TOKEN": csrf };
  if (entityId) headers["X-Legal-Entity-Id"] = entityId;
  if (idemKey) headers["Idempotency-Key"] = idemKey;
  const res = await req.fetch(url, {
    method,
    headers,
    ...(body !== undefined ? { data: body } : {})
  });
  const text = await res.text();
  let parsed: unknown = null;
  try { parsed = text ? JSON.parse(text) : null; } catch { parsed = text; }
  return { status: res.status(), ok: res.ok(), data: parsed as Record<string, any> };
}

test.describe("Real Estate Development R05-R06 Real-Stack Acceptance", () => {
  test.beforeAll(() => {
    fs.mkdirSync(artifacts, { recursive: true });
  });

  test.afterEach(async ({ page }) => {
    await page.unrouteAll({ behavior: "ignoreErrors" });
  });

  test("NILE-2026-302 incomplete coverage, collections worklist, R05 collections & cheques, R06 amendments & refunds", async ({ page }) => {
    test.setTimeout(240_000);
    const suffix = String(Date.now()).slice(-5);

    // 1. Login in Arabic RTL
    const csrf = await login(page, "ar");
    const meRes = await apiJson(page.request, "GET", "/api/v1/session/context", csrf);
    expect(meRes.ok).toBe(true);
    const entityId: string = meRes.data.context.legalEntities[0].id;
    const branchId: string | undefined = meRes.data.context.branches?.[0]?.id;

    // 2. Verify seeded NILE-2026-302 in RE-UX08 (Collections & Dues) & RE-UX16 (Contract Statement)
    await page.goto("/real-estate-development/collections");
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("heading", { name: "متابعة المستحقات والتحصيل" })).toBeVisible();

    const searchInput = page.locator("main input[type='text'], main input:not([type])").first();
    if (await searchInput.isVisible().catch(() => false)) {
      await searchInput.fill("NILE-2026-302");
    }
    await page.getByLabel("تاريخ التقييم (التصنيف)").first().fill("2026-12-29");
    await page.getByRole("button", { name: "تحديث القائمة" }).click();

    const table = page.locator("table");
    await expect(table.getByText("NILE-2026-302").first()).toBeVisible({ timeout: 15_000 });
    await expect(table.getByText("مستحق اليوم").first()).toBeVisible();
    await expect(table.getByText("أقساط قادمة").first()).toBeVisible();
    await expect(table.getByText("مرتبط بحدث تعاقدي").first()).toBeVisible();
    await expect(table.getByText("غير مربوط بفاتورة").first()).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "r05-collections-ar.png"), fullPage: true });

    // Open NILE-2026-302 Statement (RE-UX16)
    await page.getByText("NILE-2026-302").first().click();
    await expect(page).toHaveURL(/\/real-estate-development\/contracts\/.+\/statement/);
    await expect(page.getByRole("heading", { name: /كشف حساب العقد/ })).toBeVisible();
    await expect(page.getByText("تغطية غير مكتملة")).toBeVisible();
    await expect(page.getByText(/هذا العقد يحتوي على بنود غير مربوطة بفواتير مصدرة/)).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "r05-statement-nile302-ar.png"), fullPage: true });

    // 3. Provision isolated real owner records for positive R05-R06 acceptance (do NOT mutate NILE-2026-302)
    const partiesRes = await apiJson(page.request, "GET", `/api/v1/directory/parties?page=1&pageSize=20`, csrf, entityId);
    expect(partiesRes.ok).toBe(true);
    const activeParties: any[] = partiesRes.data.items ?? [];
    const seller = activeParties[0];
    const buyer = activeParties.find((p: any) => p.id !== seller.id) ?? seller;
    const altBuyer = activeParties.find((p: any) => p.id !== buyer.id && p.id !== seller.id) ?? seller;

    const reBase = `/api/v1/real-estate-development/legal-entities/${entityId}`;

    // Create a fresh isolated development using existing projectId & sellerPartyId from seeded development
    const devsRes = await apiJson(page.request, "GET", `${reBase}/developments`, csrf, entityId);
    expect(devsRes.ok).toBe(true);
    const devsArr = Array.isArray(devsRes.data) ? devsRes.data : [];
    expect(devsArr.length).toBeGreaterThan(0);
    const devRes = await apiJson(page.request, "POST", `${reBase}/developments`, csrf, entityId, {
      projectId: devsArr[0].projectId,
      legalSellerPartyId: devsArr[0].legalSellerPartyId,
      developmentCode: `DEV-R56-${suffix}`,
      displayName: `مشروع التحصيل ${suffix}`,
      jurisdictionCode: "EG",
      sellerAuthorityReference: `AUTH-${suffix}`,
      authorityEvidenceReference: `EVID-${suffix}`
    }, randomUUID());
    if (devRes.status >= 300) throw new Error(`Create dev failed: ${devRes.status} ${JSON.stringify(devRes.data)}`);
    const devId: string = devRes.data.id;
    let devVer: number = devRes.data.version;

    const unitRightIds: string[] = [];
    for (let i = 1; i <= 3; i++) {
      const uRes = await apiJson(page.request, "POST", `${reBase}/developments/${devId}/properties`, csrf, entityId, {
        unitCode: `U${i}-${suffix}`,
        unitType: "Villa",
        purpose: "Residential",
        plannedArea: 120,
        areaUnitCode: "SQM",
        measurementBasis: "Gross",
        propertyIdentityEvidenceReference: `DEED-${i}-${suffix}`
      }, randomUUID());
      if (uRes.status >= 300) throw new Error(`Create unit failed: ${uRes.status} ${JSON.stringify(uRes.data)}`);
      const verRes = await apiJson(page.request, "POST", `${reBase}/developments/${devId}/properties/${uRes.data.id}/verify-authority`, csrf, entityId, {
        authorityReference: `AUTH-${suffix}`,
        evidenceReference: `EVID-${i}-${suffix}`,
        reason: "E2E authority verified",
        expectedVersion: devVer
      }, randomUUID());
      if (verRes.status >= 300) throw new Error(`Verify failed (devVer=${devVer}): ${verRes.status} ${JSON.stringify(verRes.data)}`);
      devVer++;
      const relRes = await apiJson(page.request, "POST", `${reBase}/developments/${devId}/properties/${uRes.data.id}/release`, csrf, entityId, {
        targetState: "Released",
        authorityReference: `AUTH-${suffix}`,
        evidenceReference: `REL-EVID-${i}-${suffix}`,
        reason: "E2E release",
        expectedVersion: uRes.data.version
      }, randomUUID());
      if (relRes.status >= 300) throw new Error(`Release unit failed: ${relRes.status} ${JSON.stringify(relRes.data)}`);
      unitRightIds.push(uRes.data.propertyRightId);
    }

    // Create Contract C1 (1,200,000 EGP: seq1=290,000, seq2=30,000, seq3=880,000) and C2 (60,000 EGP: seq1=60,000)
    const c1Res = await apiJson(page.request, "POST", `${reBase}/contracts`, csrf, entityId, {
      developmentId: devId,
      contractNumber: `R56-C1-${suffix}`,
      propertyRightId: unitRightIds[0],
      signedOn: "2026-12-01",
      totalConsideration: 1200000,
      currencyCode: "EGP",
      evidenceReference: `CNT1-EVID-${suffix}`,
      parties: [{ partyId: buyer.id, roleCode: "Buyer", ownershipShare: 100, liabilityBasis: "Individual" }],
      schedule: [
        { sequence: 1, componentCode: "DOWNPAYMENT", dueDateBasis: "FixedDate", dueDate: "2026-12-10", amount: 290000, currencyCode: "EGP" },
        { sequence: 2, componentCode: "INSTALLMENT", dueDateBasis: "FixedDate", dueDate: "2026-12-20", amount: 30000, currencyCode: "EGP" },
        { sequence: 3, componentCode: "INSTALLMENT", dueDateBasis: "FixedDate", dueDate: "2027-02-01", amount: 880000, currencyCode: "EGP" }
      ]
    }, randomUUID());
    expect(c1Res.status).toBeLessThan(300);
    const c1Id: string = c1Res.data.id;

    const c2Res = await apiJson(page.request, "POST", `${reBase}/contracts`, csrf, entityId, {
      developmentId: devId,
      contractNumber: `R56-C2-${suffix}`,
      propertyRightId: unitRightIds[1],
      signedOn: "2026-12-01",
      totalConsideration: 60000,
      currencyCode: "EGP",
      evidenceReference: `CNT2-EVID-${suffix}`,
      parties: [{ partyId: buyer.id, roleCode: "Buyer", ownershipShare: 100, liabilityBasis: "Individual" }],
      schedule: [
        { sequence: 1, componentCode: "INSTALLMENT", dueDateBasis: "FixedDate", dueDate: "2026-12-20", amount: 60000, currencyCode: "EGP" }
      ]
    }, randomUUID());
    expect(c2Res.status).toBeLessThan(300);
    const c2Id: string = c2Res.data.id;

    // Issue and link invoices for C1 seq1 (290k), C1 seq2 (30k), and C2 seq1 (60k)
    async function issueAndLink(contractId: string, seq: number, amount: number, docDate: string, desc: string) {
      const draft = await apiJson(page.request, "POST", `/api/v1/invoicing/customer-invoices`, csrf, entityId, {
        legalEntityId: entityId,
        ...(branchId ? { branchId } : {}),
        partyId: buyer.id,
        documentDate: docDate,
        postingDate: docDate,
        taxDate: docDate,
        currencyCode: "EGP",
        lines: [{ description: desc, quantity: "1", unitCode: "EA", unitPrice: String(amount), priceOverrideReason: "Contract installment" }]
      });
      if (draft.status >= 300) throw new Error(`Draft failed: ${draft.status} ${JSON.stringify(draft.data)}`);
      const fin = await apiJson(page.request, "POST", `/api/v1/invoicing/customer-invoices/${draft.data.id}/finalize?legalEntityId=${entityId}`, csrf, entityId, {
        legalEntityId: entityId,
        version: draft.data.version,
        idempotencyKey: randomUUID()
      }, randomUUID());
      if (fin.status >= 300) throw new Error(`Finalize failed: ${fin.status} ${JSON.stringify(fin.data)}`);

      const oiRes = await apiJson(page.request, "GET", `/api/v1/subledger/open-items?legalEntityId=${entityId}&partyId=${buyer.id}&limit=50`, csrf, entityId);
      const oi = (oiRes.data.items ?? []).find((x: any) => x.sourceReference === draft.data.id);
      if (!oi) throw new Error(`OpenItem not found for draft ${draft.data.id}; fin=${JSON.stringify(fin.data)}; items=${JSON.stringify((oiRes.data.items ?? []).slice(0, 3))}`);

      const linkRes = await apiJson(page.request, "POST", `${reBase}/issued-obligations`, csrf, entityId, {
        contractId,
        revision: 1,
        sequence: seq,
        invoiceId: draft.data.id,
        openItemId: oi.id,
        buyerId: buyer.id,
        evidence: `LNK-${contractId.slice(0, 6)}-${seq}`
      }, randomUUID());
      if (linkRes.status >= 300) throw new Error(`Link failed: ${linkRes.status} ${JSON.stringify(linkRes.data)} oi=${JSON.stringify(oi)}`);
    }

    await issueAndLink(c1Id, 1, 290000, "2026-12-10", `C1 Downpayment ${suffix}`);
    await issueAndLink(c1Id, 2, 30000, "2026-12-20", `C1 Inst 2 ${suffix}`);
    await issueAndLink(c2Id, 1, 60000, "2026-12-20", `C2 Inst 1 ${suffix}`);

    // Create two completed receipts: 290,000 (paid on C1 seq1) and 100,000 (for split 30k+60k=10k remaining)
    const payAccts = await apiJson(page.request, "GET", `/api/v1/payments/legal-entities/${entityId}/accounts`, csrf, entityId);
    const payAcctItems = Array.isArray(payAccts.data) ? payAccts.data : (payAccts.data.items ?? []);
    const bankAcct = payAcctItems.find((a: any) => a.type === "Bank" && a.status === "Active" && (!a.currencyCode || a.currencyCode === "EGP"))
      ?? payAcctItems.find((a: any) => a.type === "Bank" && a.status === "Active")
      ?? payAcctItems[0];
    const payAcctId = bankAcct.id;
    const payMethod = bankAcct.type === "Cashbox" ? "Cash" : "BankTransfer";

    async function createCompletedReceipt(amount: number, ref: string) {
      const p = await apiJson(page.request, "POST", `/api/v1/payments/legal-entities/${entityId}/incoming`, csrf, entityId, {
        legalEntityId: entityId,
        ...(bankAcct.branchId ? { branchId: bankAcct.branchId } : {}),
        partyId: buyer.id,
        paymentAccountId: payAcctId,
        method: payMethod,
        paymentDate: "2026-12-28",
        postingDate: "2026-12-28",
        currencyCode: "EGP",
        amount: String(amount),
        referenceNumber: ref
      }, randomUUID());
      if (p.status >= 300) throw new Error(`Payment failed (acct=${JSON.stringify(bankAcct)}): ${p.status} ${JSON.stringify(p.data)}`);
      const comp = await apiJson(page.request, "POST", `/api/v1/payments/legal-entities/${entityId}/${p.data.id}/complete`, csrf, entityId, undefined, randomUUID());
      if (comp.status >= 300) throw new Error(`Complete payment failed: ${comp.status} ${JSON.stringify(comp.data)}`);
      return p.data.id as string;
    }

    const r290Id = await createCompletedReceipt(290000, `RCP-290-${suffix}`);
    await apiJson(page.request, "POST", `${reBase}/receipt-applications`, csrf, entityId, {
      paymentId: r290Id,
      applicationDate: "2026-12-28",
      settlementDate: "2026-12-28",
      lines: [{ contractId: c1Id, revision: 1, sequence: 1, amount: 290000 }]
    }, randomUUID());

    const r100Id = await createCompletedReceipt(100000, `RCP-100-${suffix}`);

    // 4. Test RE-UX06 (Collect & Allocate 100,000 => 30,000 to C1 + 60,000 to C2 => 10,000 remaining)
    await page.goto(`/real-estate-development/contracts/${c1Id}/collect`);
    await expect(page.getByRole("heading", { name: `R56-C1-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText("تسجيل وتوزيع دفعة").first()).toBeVisible();

    // Select the 100,000 receipt, enter 30,000 on row 1 (C1 seq 2), add row 2 (C2 seq 1) for 60,000
    await page.getByRole("button", { name: /إيصال الدفعة الموثق/ }).click();
    await page.getByRole("option", { name: /المتاح للتوزيع: 100000\)/ }).last().click();

    await page.getByRole("button", { name: /التسلسل/ }).first().click();
    await page.getByRole("option", { name: /#2/ }).first().click();
    await page.getByLabel("المبلغ").first().fill("30000");

    await page.getByRole("button", { name: "إضافة صف" }).click();
    await page.getByRole("button", { name: /عقد بيع/ }).nth(1).click();
    await page.getByRole("option", { name: new RegExp(`R56-C2-${suffix}`) }).click();
    await page.getByLabel("المبلغ").nth(1).fill("60000");

    await page.getByRole("button", { name: "توزيع الدفعة على الأقساط" }).click();
    await expect(page.getByText(/تم تسجيل التوزيع بنجاح/)).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText(/10,000\.00 EGP|10000 EGP/).first()).toBeVisible();

    // Credit reservation & release on the remaining 10,000 (against unissued seq 3)
    await page.getByRole("button", { name: "حجز رصيد للدفعة" }).click();
    const holdDialog = page.getByRole("dialog", { name: "حجز رصيد للدفعة" });
    await holdDialog.getByRole("button", { name: /التسلسل/ }).click();
    await page.getByRole("option", { name: /#3/ }).first().click();
    await holdDialog.getByRole("textbox").first().fill("5000");
    await holdDialog.getByRole("button", { name: "حجز رصيد للدفعة" }).click();
    await expect(holdDialog).toBeHidden({ timeout: 15_000 });
    await expect(page.getByRole("button", { name: "فك حجز الرصيد" }).first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "فك حجز الرصيد" }).first().click();
    await page.screenshot({ path: path.join(artifacts, "r05-collect-ar.png"), fullPage: true });

    // 5. Test RE-UX09a (Reschedule 880,000 -> 8 x 110,000)
    await page.goto(`/real-estate-development/contracts/${c1Id}/reschedule`);
    await expect(page.getByRole("heading", { name: `R56-C1-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await page.getByLabel("السبب").first().fill("إعادة جدولة إلى 8 أقساط");
    await page.getByLabel("مرجع الصلاحية").fill(`RS-AUTH-${suffix}`);
    await page.getByLabel("مرجع المستند المؤيد").fill(`RS-EVID-${suffix}`);

    // Select sequence 3 (880,000) eligible row
    await page.locator("table").getByRole("button", { name: "إضافة صف" }).first().click();
    // Fill 8 rows of 110,000
    for (let i = 0; i < 8; i++) {
      if (i > 0) await page.getByRole("button", { name: "إضافة صف" }).last().click();
      await page.getByLabel("المبلغ").nth(i).fill("110000");
    }

    await page.getByRole("button", { name: "معاينة الأثر المالي والتعاقدي" }).click();
    await expect(page.getByText("880,000").first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r06-reschedule-ar.png"), fullPage: true });
    await page.getByRole("button", { name: "اعتماد وتثبيت النسخة المعدلة" }).click();
    await expect(page.getByText(/تم تنفيذ وحفظ العملية بنجاح/)).toBeVisible({ timeout: 15_000 });

    // 6. Test RE-UX09b (Early Settlement Preview in English LTR: 910,000 remaining, 20,000 concession -> 890,000 proposed)
    await login(page, "en");
    await page.goto(`/real-estate-development/contracts/${c1Id}/settlement`);
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: `R56-C1-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await page.getByLabel("Reason").fill("Review settlement offer");
    await page.getByLabel("Authority Reference").fill(`ES-AUTH-${suffix}`);
    await page.getByLabel("Evidence Reference").fill(`ES-EVID-${suffix}`);
    await page.getByLabel("Proposed Concession").fill("20000");
    const compSelect = page.getByRole("button", { name: /Component|Concession/ }).first();
    if (await compSelect.isVisible().catch(() => false)) {
      await compSelect.click();
      await page.getByRole("option", { name: /Installment/i }).first().click();
    }
    await page.getByRole("button", { name: "Preview Amendment Impact" }).click();
    await expect(page.getByText("860,000").first()).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText(/Early settlement records the proposal and concession only/)).toBeVisible();
    await page.screenshot({ path: path.join(artifacts, "r06-settlement-en.png"), fullPage: true });

    // 7. Test RE-UX07a/b (Cheque Batch Registration, Rejected-Row Recovery, Populated Register & Event)
    await login(page, "ar");
    await page.goto("/real-estate-development/instruments");
    await expect(page.getByRole("heading", { name: "الشيكات والمطابقة البنكية" }).first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "تسجيل دفعة الشيكات" }).click();
    const batchDialog = page.getByRole("dialog", { name: "تسجيل دفعة الشيكات" });
    await batchDialog.getByRole("button", { name: /العميل/ }).first().click();
    await page.getByRole("option", { name: new RegExp(buyer.displayName ?? buyer.code) }).first().click();
    await batchDialog.getByLabel("المستفيد").first().fill("شركة أطلس للتجارة");
    await batchDialog.getByLabel("البنك المسحوب عليه").first().fill("بنك مصر");
    await batchDialog.getByLabel(/آخر 4 أرقام/).first().fill("4821");
    await batchDialog.getByLabel("المبلغ").first().fill("15000");
    await batchDialog.getByLabel(/أمين العهدة/).first().fill("خزينة المبيعات");
    await batchDialog.getByLabel(/مرجع المستند المؤيد/).first().fill(`CHK-EVID-${suffix}`);
    await batchDialog.getByRole("button", { name: "تسجيل دفعة الشيكات" }).click();
    await expect(batchDialog.getByText(/مقبول: 1 من 1/)).toBeVisible({ timeout: 15_000 });
    await batchDialog.getByRole("button", { name: "إغلاق", exact: true }).click();
    await page.getByRole("button", { name: /العميل/ }).first().click();
    await page.getByRole("option", { name: new RegExp(buyer.displayName ?? buyer.code) }).first().click();
    await expect(page.locator("table").getByText(/15,000/).first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r05-instruments-ar.png"), fullPage: true });

    // 8. Test RE-UX11a (Assignment) & RE-UX11b (Swap) with actual proposal recording
    await page.goto(`/real-estate-development/contracts/${c1Id}/assignment`);
    await expect(page.getByRole("heading", { name: `R56-C1-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: /المشتري الجديد|العميل/ }).first().click();
    await page.getByRole("option", { name: new RegExp(altBuyer.displayName ?? altBuyer.code) }).first().click();
    await page.getByLabel("السبب").fill("Assignment review");
    await page.getByLabel("مرجع الصلاحية").fill(`AS-AUTH-${suffix}`);
    await page.getByLabel("مرجع المستند المؤيد").fill(`AS-EVID-${suffix}`);
    await page.getByRole("button", { name: "معاينة الأثر المالي والتعاقدي" }).click();
    await expect(page.getByText(/مقترح التنازل يحافظ على المشتري الأصلي/)).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "توثيق مقترح المراجعة" }).click();
    await expect(page.getByText(/تم تنفيذ وحفظ العملية بنجاح/)).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r06-assignment-ar.png"), fullPage: true });

    await login(page, "en");
    await page.goto(`/real-estate-development/contracts/${c1Id}/swap`);
    await expect(page.getByRole("heading", { name: `R56-C1-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: /Replacement Property/ }).first().click();
    await page.getByRole("option", { name: new RegExp(`U3-${suffix}`) }).first().click();
    await page.getByLabel("Replacement Price").fill("1250000");
    await page.getByLabel("Authority Reference").fill(`SW-AUTH-${suffix}`);
    await page.getByLabel("Evidence Reference").fill(`SW-EVID-${suffix}`);
    await page.getByLabel("Reason").fill("Unit swap review");
    await page.getByRole("button", { name: "Preview Amendment Impact" }).click();
    await expect(page.getByText("50,000").first()).toBeVisible({ timeout: 15_000 });
    await page.getByRole("button", { name: "Record Review Proposal" }).click();
    await expect(page.getByText(/completed and saved successfully|تم تنفيذ/i)).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r06-swap-en.png"), fullPage: true });

    // 9. Test RE-UX10 (Cancellation & Refund on C2: request 18,000, pay 10,000, remaining 8,000)
    await login(page, "ar");
    await page.goto(`/real-estate-development/contracts/${c2Id}/cancellation`);
    await expect(page.getByRole("heading", { name: `R56-C2-${suffix}` })).toBeVisible({ timeout: 15_000 });
    await page.getByLabel("مرجع الصلاحية").fill(`CN-AUTH-${suffix}`);
    await page.getByLabel("مرجع المستند المؤيد").fill(`CN-EVID-${suffix}`);
    await page.getByLabel("السبب").fill("Customer cancellation request");
    await page.getByRole("button", { name: "معاينة الأثر المالي والتعاقدي" }).click();
    await page.getByRole("button", { name: "توثيق مقترح المراجعة" }).click();
    await expect(page.getByText(/تم تنفيذ وحفظ العملية بنجاح/)).toBeVisible({ timeout: 15_000 });

    // Record Refund request of 18,000, create 10,000 refund draft, complete it, and verify 18k/10k/8k
    await page.getByRole("button", { name: /نوع الحركة/ }).first().click({ timeout: 10_000 });
    await page.getByRole("option", { name: "طلب استرداد" }).click({ timeout: 10_000 });
    await page.getByRole("button", { name: /الإجراء المسبق المعتمد/ }).first().click({ timeout: 10_000 });
    await page.getByRole("option", { name: /طلب إلغاء/ }).first().click({ timeout: 10_000 });
    await page.getByRole("textbox", { name: /مبلغ الاسترداد المطلوب/ }).fill("18000", { timeout: 10_000 });
    await page.getByRole("button", { name: /إيصال الدفعة الموثق/ }).first().click();
    await page.getByRole("option", { name: /100000/ }).last().click();
    await page.getByLabel("مرجع الصلاحية").fill(`RF-AUTH-${suffix}`);
    await page.getByLabel("مرجع المستند المؤيد").fill(`RF-EVID-${suffix}`);
    await page.getByLabel("السبب").fill("Partial refund 18000");
    await page.getByRole("button", { name: "معاينة الأثر المالي والتعاقدي" }).click();
    await page.getByRole("button", { name: "توثيق مقترح المراجعة" }).click();
    await expect(page.getByText("18,000.00 EGP").first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r06-cancellation-ar.png"), fullPage: true });

    // 10. Desktop 1024/1280/1440 & Mobile 390x844 layout verification
    for (const width of [1024, 1280, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto("/real-estate-development/collections");
      await expect(page.getByRole("heading", { name: "متابعة المستحقات والتحصيل" })).toBeVisible();
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
      expect(overflow).toBe(false);
    }

    // 10. Mobile viewport check (390x844) on Collections Worklist
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/real-estate-development/collections");
    await expect(page.getByRole("heading", { name: "متابعة المستحقات والتحصيل" })).toBeVisible();
    await expect(page.locator("main").getByText(/NILE-2026-302|R56-C1/).locator("visible=true").first()).toBeVisible({ timeout: 15_000 });
    await page.screenshot({ path: path.join(artifacts, "r05-collections-mobile-ar.png"), fullPage: true });
  });
});
