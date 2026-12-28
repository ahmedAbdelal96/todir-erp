import { httpClient } from "../../../core/api/http-client.ts";
import type { ConstructionCollection, ConstructionCommand, ConstructionDocument, ConstructionPage, ConstructionPortfolioPage, ConstructionReference, ConstructionSite, ConstructionSiteAdvanceLink, ConstructionSiteExpenseLink, ConstructionSiteOwnerSourceLink, ConstructionStatement, ConstructionStatementSourcePage, Decimal, OpeningOwnerBatch, OpeningOwnerRow } from "../types.ts";

function base(entityId: string): string {
  return "/api/v1/construction/legal-entities/" + encodeURIComponent(entityId);
}

function queryString(values: Record<string, string | number | undefined>): string {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== "") query.set(key, String(value));
  }
  const text = query.toString();
  return text ? "?" + text : "";
}

function commandOptions(key: string) {
  return { method: "POST", idempotencyKey: key, headers: { "Idempotency-Key": key } };
}

export const constructionApi = {
  openingOwnerBatches(entityId: string, search: string, signal?: AbortSignal): Promise<OpeningOwnerBatch[]> {
    return httpClient(base(entityId) + "/opening-owner-batches" + queryString({ search }), { ...(signal ? { signal } : {}) });
  },
  openingOwnerBatch(entityId: string, id: string, signal?: AbortSignal): Promise<{ batch: OpeningOwnerBatch; rows: OpeningOwnerRow[] }> {
    return httpClient(base(entityId) + "/opening-owner-batches/" + encodeURIComponent(id), { ...(signal ? { signal } : {}) });
  },
  reconcileOwner(entityId: string, id: string, body: { version: number; subledgerBatchId: string; rows: Array<{ rowKey: string; ownerRowKey: string }> }, key: string): Promise<{ linkedRows: number }> {
    return httpClient(base(entityId) + "/opening-batches/" + encodeURIComponent(id) + "/reconcile-owner", { ...commandOptions(key), body: JSON.stringify(body) });
  },
  portfolio(entityId: string, filters: Record<string, string | undefined>, page: number, pageSize: number, signal?: AbortSignal): Promise<ConstructionPortfolioPage> {
    return httpClient(base(entityId) + "/portfolio" + queryString({ ...filters, page: String(page), pageSize: String(pageSize) }), { ...(signal ? { signal } : {}) });
  },
  previewImport(entityId: string, body: { kind: "boq" | "opening"; text: string; columns: Record<string, string>; projectId?: string; contractId?: string }): Promise<{ headers: string[]; rows: Array<{ rowNumber: number; values: Record<string, string | null>; errors: string[] }> }> {
    return httpClient(base(entityId) + "/imports/preview", { method: "POST", body: JSON.stringify(body) });
  },
  async list(entityId: string, collection: ConstructionCollection, filters: Record<string, string | number | undefined>, signal?: AbortSignal): Promise<ConstructionPage> {
    if (collection === "sites") {
      const sites = await httpClient<ConstructionSite[]>(base(entityId) + "/sites", { ...(signal ? { signal } : {}) });
      const search = String(filters.search ?? "").toLocaleLowerCase();
      const items = sites.filter(site => (site.siteCode + " " + site.displayName).toLocaleLowerCase().includes(search)).map(site => ({
        ...site, number: site.siteCode, name: site.displayName, details: {}
      }));
      const page = Number(filters.page ?? 1);
      const pageSize = Number(filters.pageSize ?? 20);
      return { items: items.slice((page - 1) * pageSize, page * pageSize), totalCount: items.length, page, pageSize };
    }
    return httpClient<ConstructionPage>(base(entityId) + "/" + collection + queryString(filters), { ...(signal ? { signal } : {}) });
  },
  async detail(entityId: string, collection: ConstructionCollection, id: string, signal?: AbortSignal): Promise<ConstructionDocument> {
    if (collection === "sites") {
      const site = await httpClient<ConstructionSite>(base(entityId) + "/sites/" + encodeURIComponent(id), { ...(signal ? { signal } : {}) });
      return { ...site, number: site.siteCode, name: site.displayName, details: {} };
    }
    return httpClient<ConstructionDocument>(base(entityId) + "/" + collection + "/" + encodeURIComponent(id), { ...(signal ? { signal } : {}) });
  },
  siteExpenseLinks(entityId: string, siteId: string, signal?: AbortSignal): Promise<ConstructionSiteExpenseLink[]> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/expense-links", { ...(signal ? { signal } : {}) });
  },
  createCashPurchase(entityId: string, siteId: string, body: {
    purchaseKind: "ServiceExpense" | "Goods"; projectId: string; categoryVersionId: string | null; merchantName: string;
    expenseDate: string; amount: number; currencyCode: string; paymentSource: "CompanyPaid" | "PettyCash" | "SupplierPayment";
    businessPurpose: string; idempotencyKey: string; purchaseOrderId?: string; supplierInvoiceNumber?: string;
    supplierInvoiceId?: string; receiptLines?: Array<{ purchaseOrderLineId: string; quantity: number; warehouseId: string; locationId?: string | null }>;
    paymentAccountId?: string; paymentMethod?: string; paymentDate?: string;
    supplierPartyId?: string; directGoodsLines?: Array<{ productVariantId: string; unitOfMeasureId: string; quantity: number;
      warehouseId: string; locationId?: string | null; unitCost: number; currencyCode: string }>;
    existingReceiptIds?: string[]; existingPaymentId?: string;
  }): Promise<{ idempotencyKey: string; state: string; expenseId: string | null; expenseState: string | null; siteExpenseLinkId: string | null;
    amount: number; currencyCode: string; attentionCode: string | null; purchaseOrderId?: string | null; receiptIds?: string[] | null;
    supplierInvoiceId?: string | null; invoiceState?: string | null; paymentId?: string | null; paymentState?: string | null; paymentApplicationState?: string | null }> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/cash-purchases", { ...commandOptions(body.idempotencyKey), body: JSON.stringify(body) });
  },
  correctSiteExpenseLink(entityId: string, originSiteId: string, body: { expenseId: string; targetSiteId: string; idempotencyKey: string; reason: string }): Promise<ConstructionSiteExpenseLink> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(originSiteId) + "/expense-links/correct", { ...commandOptions(body.idempotencyKey), body: JSON.stringify(body) });
  },
  siteAdvanceLinks(entityId: string, siteId: string, signal?: AbortSignal): Promise<ConstructionSiteAdvanceLink[]> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/advance-links", { ...(signal ? { signal } : {}) });
  },
  siteOwnerSourceLinks(entityId: string, siteId: string, signal?: AbortSignal): Promise<ConstructionSiteOwnerSourceLink[]> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/owner-source-links", { ...(signal ? { signal } : {}) });
  },
  projectInventoryReceipts(entityId: string, projectId: string, productVariantId: string, supplierPartyId: string, signal?: AbortSignal): Promise<Array<{
    id: string; productVariantId: string; warehouseId: string; locationId: string | null; unitOfMeasureId: string;
    quantity: number; unitCost: number; currencyCode: string; receiptDate: string; label: string;
  }>> {
    const query = new URLSearchParams({ projectId, productVariantId, supplierPartyId });
    return httpClient(base(entityId) + "/references/project-inventory-receipts?" + query.toString(), { ...(signal ? { signal } : {}) });
  },
  linkSiteOwnerSource(entityId: string, siteId: string, body: { sourceModule: "expenses" | "purchasing" | "inventory"; sourceType: "expense" | "purchase-order" | "supplier-invoice" | "inventory-operation"; sourceId: string; contractId?: string; idempotencyKey: string }): Promise<ConstructionSiteOwnerSourceLink> {
    return httpClient(base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/owner-source-links", { ...commandOptions(body.idempotencyKey), body: JSON.stringify(body) });
  },
  create(entityId: string, collection: ConstructionCollection, body: ConstructionCommand | { projectId: string; siteCode: string; displayName: string }, key: string): Promise<ConstructionDocument | ConstructionSite> {
    return httpClient(base(entityId) + "/" + collection, { ...commandOptions(key), body: JSON.stringify(body) });
  },
  action(entityId: string, collection: ConstructionCollection, id: string, action: string, body: unknown, key: string): Promise<ConstructionDocument | ConstructionSite> {
    return httpClient(base(entityId) + "/" + collection + "/" + encodeURIComponent(id) + "/actions/" + encodeURIComponent(action), {
      ...commandOptions(key), body: JSON.stringify(body)
    });
  },
  async uploadHandoverEvidence(entityId: string, siteId: string, file: File): Promise<string> {
    const intent = await httpClient<{ fileRef: string; url: string; fields: Record<string, string> }>(
      base(entityId) + "/sites/" + encodeURIComponent(siteId) + "/handover-evidence/upload-intents", {
        method: "POST", body: JSON.stringify({ fileName: file.name, contentType: file.type || "application/octet-stream", sizeBytes: file.size })
      });
    const form = new FormData();
    for (const [key, value] of Object.entries(intent.fields)) form.append(key, value);
    form.append("file", file);
    const response = await fetch(intent.url, { method: "POST", body: form });
    if (!response.ok) throw new Error("construction.handover_upload_failed");
    await httpClient<{ fileRef: string; ready: boolean }>(base(entityId) + "/sites/" + encodeURIComponent(siteId) +
      "/handover-evidence/uploads/" + encodeURIComponent(intent.fileRef) + "/complete", { method: "POST", body: "{}" });
    return intent.fileRef;
  },
  async references(entityId: string, kind: string, search: string, filters: { role?: "Customer" | "Supplier" | undefined; projectId?: string | undefined; siteId?: string | undefined; contractId?: string | undefined; purchaseOrderId?: string | undefined; productVariantId?: string | undefined; sourceModule?: "expenses" | "inventory" | undefined }, signal?: AbortSignal): Promise<ConstructionReference[]> {
    if (kind === "sites") {
      const sites = await httpClient<ConstructionSite[]>(base(entityId) + "/sites", { ...(signal ? { signal } : {}) });
      return sites.filter(site => (!filters.projectId || site.projectId === filters.projectId) &&
        (site.displayName + " " + site.siteCode).toLocaleLowerCase().includes(search.toLocaleLowerCase()))
        .map(site => ({ id: site.id, code: site.siteCode, name: site.displayName }));
    }
    return httpClient(base(entityId) + "/references/" + kind + queryString({ search, ...filters }), { ...(signal ? { signal } : {}) });
  },
  statements(entityId: string, filters: Record<string, string | undefined>, signal?: AbortSignal): Promise<ConstructionStatement> {
    return httpClient(base(entityId) + "/statements" + queryString(filters), { ...(signal ? { signal } : {}) });
  },
  statementSources(entityId: string, filters: { projectId: string; kind: string; category: string; currencyCode: string; page: number; pageSize: number;
    siteId?: string; contractId?: string; partyId?: string; fromDate?: string; toDate?: string; state?: string }, signal?: AbortSignal): Promise<ConstructionStatementSourcePage> {
    return httpClient(base(entityId) + "/statement-sources" + queryString(filters), { ...(signal ? { signal } : {}) });
  },
  statementOwnerSourceDetail(entityId: string, filters: { projectId: string; sourceModule: string; sourceType: string; sourceId: string }, signal?: AbortSignal): Promise<{
    sourceModule: string; sourceType: string; displayName: string; state: string; effectiveDate?: string | null; amount?: Decimal | null; currencyCode?: string | null; quantity?: Decimal | null;
  }> {
    return httpClient(base(entityId) + "/statement-owner-source" + queryString(filters), { ...(signal ? { signal } : {}) });
  }
};
