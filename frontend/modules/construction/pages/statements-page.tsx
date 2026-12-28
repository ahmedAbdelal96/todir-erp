import React, { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { formatDateTime } from "../../../components/formatting/date-formatter.ts";
import { currentIntlLocale } from "../../../core/i18n/i18n.ts";
import { ReferencePicker } from "../components/reference-picker.tsx";
import { ReferenceLabel } from "../components/reference-label.tsx";
import { ConstructionFrame, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { constructionApi } from "../services/construction-api.ts";
import type { ConstructionStatement, ConstructionStatementSourceFact } from "../types.ts";
import styles from "../construction.module.css";

const kinds = ["ActivityCount", "ContractValue", "ClaimedGross", "RemainingQuantity", "CertifiedGross", "CertifiedNet", "Retention", "RetentionRelease", "AdvanceRecovery", "Deduction", "Addition", "ManagedSpend", "AllocatedFunding", "ActualCost", "OpenCommitment", "BillingEligible", "Forecast", "ForecastEtc", "ForecastEac", "OpenReceivable", "OpenPayable", "Invoice", "Settlement"];
const categories = ["Measurement", "Labor", "Equipment", "Material", "Note", "Customer", "Subcontract", "Receipt", "Advance", "ManagedSpend", "Observation", "Inclusive", "Additional", "EAC", "Eligible", "DirectCost", "Other"];
const issues = ["FinancialFiguresRestricted", "ProjectCostsRestricted", "ForecastUnavailable", "ForecastNotConfigured", "ForecastRestricted", "ForecastProjectScoped", "ForecastCommitmentConflict", "BillingRestricted", "SettlementRestricted", "PaymentSourceRestricted", "SupplierInvoiceSourceRestricted", "CustomerInvoiceSourceRestricted", "SupplierInvoiceSourceUnavailable", "PayableSourceIncomplete", "InvoiceLinkLimit", "InvoiceSourceConflict", "ReceivableSourceIncomplete", "FundingPaymentSourceIncomplete", "PaymentSourceUnavailable", "PolicyEffectsNotIncluded", "InvoiceCorrectionsNotIncluded", "ExpenseSourceIncomplete", "ExpenseSourceUnavailable", "ProjectOwnerScopeUnavailable", "SiteOwnerSourceCoveragePartial", "OwnerSourceAttributionMissing", "InvoiceScopeUnavailable", "SupplierInvoiceScopeUnavailable", "CurrentBalanceDateScopeUnavailable", "ExpenseSourceScopeUnavailable", "AdvanceSourceDateUnavailable", "AdvanceSourceScopeUnavailable", "InventorySourceUnavailable", "InventorySourceScopeUnavailable", "InventorySourceDateUnavailable", "OwnerSourceRestricted"];
const sourceKinds = ["ActualCost", "OpenCommitment", "BillingEligible", "ForecastEtc", "ForecastEac"];
const sourceModules = ["projects", "expenses", "purchasing", "invoicing", "inventory", "fixed-assets", "construction", "Other"];
const sourceTypes = ["CostFact", "Commitment", "ApprovedForecast", "BillableCharge", "SupplierInvoice", "Expense", "Receipt", "Issue", "Return", "Other"];
const sourceStates = ["Eligible", "Requested", "PartiallyInvoiced", "Finalized", "Reversed", "Corrected", "Open", "PartiallyActualized", "Actualized", "Cancelled", "Approved", "Other"];
const recordStates = ["Active", "Draft", "Issued", "Disputed", "Certified", "Completed", "Closed", "Terminated", "Cancelled"];
const coverageStatuses = ["Complete", "Partial", "Restricted", "Unavailable", "Stale", "NotApplicable"];
const coverageCategories = ["projectCosts", "commitments", "forecast", "customerInvoices", "supplierInvoices", "payments", "expenses", "inventory", "commercial", "activities"];

function downloadStatementCsv(rows: string[][]) {
  const escape = (value: string) => `"${value.replaceAll('"', '""')}"`;
  const data = `\uFEFF${rows.map(row => row.map(escape).join(",")).join("\r\n")}`;
  const url = URL.createObjectURL(new Blob([data], { type: "text/csv;charset=utf-8" }));
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = "construction-statement.csv";
  anchor.click();
  URL.revokeObjectURL(url);
}

export function ConstructionStatementsPage() {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const translate = text;
  const [params, setParams] = useSearchParams();
  const selected = params.get("projectId") ?? "";
  const siteId = params.get("siteId") ?? "";
  const contractId = params.get("contractId") ?? "";
  const partyId = params.get("partyId") ?? "";
  const fromDate = params.get("fromDate") ?? "";
  const toDate = params.get("toDate") ?? "";
  const currencyCode = params.get("currencyCode") ?? "";
  const state = params.get("state") ?? "";
  const [projectId, setProjectId] = useState(selected);
  const [sourceSelection, setSourceSelection] = useState<ConstructionStatement["values"][number] | null>(null);
  const [ownerSourceSelection, setOwnerSourceSelection] = useState<ConstructionStatementSourceFact | null>(null);
  const [sourcePage, setSourcePage] = useState(1);
  const cache = useQueryClient();
  const reportFilters = { projectId: selected, ...(siteId ? { siteId } : {}), ...(contractId ? { contractId } : {}),
    ...(partyId ? { partyId } : {}), ...(fromDate ? { fromDate } : {}), ...(toDate ? { toDate } : {}),
    ...(currencyCode ? { currencyCode: currencyCode.trim().toUpperCase() } : {}), ...(state ? { state } : {}) };
  const key = ["construction", scopeKey, "statements", reportFilters];
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => constructionApi.statements(entityId, reportFilters, signal),
    enabled: Boolean(entityId && selected)
  });
  const sourceQuery = useQuery({
    queryKey: ["construction", scopeKey, "statement-sources", reportFilters, sourceSelection?.kind, sourceSelection?.category, sourceSelection?.currencyCode, sourcePage],
    queryFn: ({ signal }) => constructionApi.statementSources(entityId, {
      ...reportFilters, kind: sourceSelection!.kind, category: sourceSelection!.category,
      ...reportFilters, currencyCode: sourceSelection!.currencyCode!, page: sourcePage, pageSize: 25
    }, signal),
    enabled: Boolean(entityId && selected && sourceSelection?.currencyCode)
  });
  const ownerSourceQuery = useQuery({
    queryKey: ["construction", scopeKey, "statement-owner-source", selected, ownerSourceSelection?.sourceModule, ownerSourceSelection?.sourceType, ownerSourceSelection?.sourceId],
    queryFn: ({ signal }) => constructionApi.statementOwnerSourceDetail(entityId, {
      projectId: selected, sourceModule: ownerSourceSelection!.sourceModule, sourceType: ownerSourceSelection!.sourceType,
      sourceId: ownerSourceSelection!.sourceId
    }, signal),
    enabled: Boolean(entityId && selected && ownerSourceSelection)
  });
  const refresh = useMutation({
    mutationFn: () => constructionApi.statements(entityId, { ...reportFilters, refresh: "true" }),
    onSuccess: data => cache.setQueryData(key, data)
  });
  const exportStatement = () => {
    if (!query.data) return;
    const rows: string[][] = [[text("fields.kind"), text("fields.category"), text("fields.currencyCode"), text("fields.amount"), text("fields.sourceCount"), text("fields.coverage")]];
    for (const coverage of query.data.categoryCoverage ?? []) rows.push([
      text("fields.categoryCoverage"),
      text("coverageCategories." + (coverageCategories.includes(coverage.category) ? coverage.category : "Other")),
      text("sources." + (sourceModules.includes(coverage.sourceModule) ? coverage.sourceModule : "Other")),
      "", "", text("coverage." + (coverageStatuses.includes(coverage.status) ? coverage.status : "Unavailable"))
    ]);
    for (const value of query.data.values) rows.push([
      text("statementKinds." + (kinds.includes(value.kind) ? value.kind : "Other")),
      text("statementCategories." + (categories.includes(value.category) ? value.category : "Other")),
      value.currencyCode ?? "",
      value.amount == null ? "" : String(value.amount),
      String(value.sourceCount),
      text("coverage." + (coverageStatuses.includes(query.data.coverage) ? query.data.coverage : "Unavailable"))
    ]);
    downloadStatementCsv(rows);
  };
  return <ConstructionFrame title={text("tasks.statements")}>
    <Surface variant="card" padding="normal">
      <div className={styles.stack}>
        <div className={`${styles.toolbar} ${styles.statementFilters}`}>
          <ReferencePicker kind="projects" label={text("fields.project")} value={projectId} onChange={value => { setProjectId(value); }} required />
          <ReferencePicker kind="sites" label={text("fields.site")} value={siteId} projectId={selected} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("siteId", value) : next.delete("siteId"); next.delete("contractId"); return next; })} />
          <ReferencePicker kind="contracts" label={text("fields.contract")} value={contractId} projectId={selected} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("contractId", value) : next.delete("contractId"); return next; })} />
          <ReferencePicker kind="parties" label={text("fields.party")} value={partyId} projectId={selected} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("partyId", value) : next.delete("partyId"); return next; })} />
          <LocalDateField label={text("fields.fromDate")} value={fromDate} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("fromDate", value) : next.delete("fromDate"); return next; })} />
          <LocalDateField label={text("fields.toDate")} value={toDate} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("toDate", value) : next.delete("toDate"); return next; })} />
          <TextField label={text("fields.currencyCode")} value={currencyCode} onChange={value => setParams(previous => { const next = new URLSearchParams(previous); value ? next.set("currencyCode", value.toUpperCase().slice(0, 3)) : next.delete("currencyCode"); return next; })} />
          <Select label={text("fields.documentState")} selectedKey={state || "all"}
            options={[{ id: "all", label: text("choices.allStates") }, ...recordStates.map(id => ({ id, label: text("states." + id) }))]}
            onSelectionChange={key => setParams(previous => { const next = new URLSearchParams(previous); const value = key == null || String(key) === "all" ? "" : String(key); value ? next.set("state", value) : next.delete("state"); return next; })} />
          <Button isDisabled={!projectId} onPress={() => {
            setParams(previous => { const next = new URLSearchParams(previous); next.set("projectId", projectId); return next; });
          }}>{text("actions.load")}</Button>
          {selected && <><Button variant="secondary" onPress={() => window.print()}>{text("actions.printStatement")}</Button>
            {query.data && <Button variant="secondary" onPress={exportStatement}>{text("actions.exportPage")}</Button>}</>}
        </div>
        {!selected && <p>{text("messages.noSelection")}</p>}
        {selected && <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />}
        {selected && query.data && <>
          {query.data.isStale && <p className={styles.notice} role="status">{text("messages.stale")}</p>}
          <Button variant="secondary" isLoading={refresh.isPending} onPress={() => refresh.mutate()}>{text("actions.refresh")}</Button>
          {refresh.isError && <p role="alert">{text("messages.loadError")}</p>}
          <dl className={styles.details}>
            <div><dt>{text("fields.coverage")}</dt><dd>{translate("coverage." + (coverageStatuses.includes(query.data.coverage) ? query.data.coverage : "Unavailable"))}</dd></div>
            <div><dt>{text("fields.readAt")}</dt><dd><bdi>{formatDateTime(query.data.readAt, { locale: currentIntlLocale() })}</bdi></dd></div>
          </dl>
          {query.data.issues.length > 0 && <div className={styles.notice} role="status">
            {query.data.issues.map((issue, index) => <p key={index}>{translate("issues." + (issues.includes(issue) ? issue : "Other"))}</p>)}
          </div>}
          {query.data.categoryCoverage?.length ? <section className={styles.stack} aria-label={text("fields.categoryCoverage")}>
            <h2>{text("fields.categoryCoverage")}</h2>
            <Table density="compact" aria-label={text("fields.categoryCoverage")}>
              <TableHeader><TableRow><TableHead>{text("fields.category")}</TableHead><TableHead>{text("fields.coverage")}</TableHead><TableHead>{text("messages.source")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.categoryCoverage.map(item => <TableRow key={item.category}>
                <TableCell>{translate("coverageCategories." + (coverageCategories.includes(item.category) ? item.category : "Other"))}</TableCell>
                <TableCell>{translate("coverage." + (coverageStatuses.includes(item.status) ? item.status : "Unavailable"))}</TableCell>
                <TableCell>{item.reason ? translate("issues." + (issues.includes(item.reason) ? item.reason : "Other")) : text("messages.sourceCoverageVerified")}</TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.contracts?.length ? <section className={styles.stack} aria-label={text("tasks.contracts")}>
            <h2>{text("tasks.contracts")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("tasks.contracts")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow>
                <TableHead>{text("fields.contract")}</TableHead><TableHead>{text("fields.direction")}</TableHead>
                <TableHead>{text("fields.party")}</TableHead><TableHead>{text("fields.contractValue")}</TableHead>
                <TableHead>{text("fields.certifiedGross")}</TableHead><TableHead>{text("fields.certifiedNet")}</TableHead>
              </TableRow></TableHeader>
              <TableBody>{query.data.contracts.map(contract => <TableRow key={contract.contractId}>
                <TableCell><Link to={"/construction/contracts/" + contract.contractId}>{contract.number} · {contract.name}</Link></TableCell>
                <TableCell>{text("choices." + contract.direction)}</TableCell>
                <TableCell><ReferenceLabel kind="parties" id={contract.partyId} /></TableCell>
                <TableCell><MoneyDisplay value={contract.contractValue == null ? null : { amount: String(contract.contractValue), currency: contract.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(contract.certifiedGross), currency: contract.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(contract.certifiedNet), currency: contract.currencyCode }} /></TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.invoiceSources?.length ? <section className={styles.stack} aria-label={text("fields.invoiceSources")}>
            <h2>{text("fields.invoiceSources")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.invoiceSources")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.invoiceNumber")}</TableHead><TableHead>{text("fields.occurredOn")}</TableHead>
                <TableHead>{text("fields.invoicedAmount")}</TableHead><TableHead>{text("fields.settledAmount")}</TableHead><TableHead>{text("fields.openAmount")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.invoiceSources.map(item => <TableRow key={item.invoiceId}>
                <TableCell><Link to={`/invoicing/customer-invoices/${encodeURIComponent(item.invoiceId)}`}><bdi>{item.displayNumber}</bdi></Link></TableCell><TableCell><bdi>{formatDateTime(item.invoiceDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.invoicedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.settledAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.openAmount), currency: item.currencyCode }} /></TableCell>
              </TableRow>)}</TableBody>
            </Table>
            {query.data.invoiceSources.some(item => item.applications?.length) && <Table density="compact" aria-label={text("fields.paymentApplications")}>
              <TableHeader><TableRow><TableHead>{text("fields.invoiceNumber")}</TableHead><TableHead>{text("fields.paymentNumber")}</TableHead>
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.appliedAmount")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.invoiceSources.flatMap(item => (item.applications ?? []).map(application => <TableRow key={item.invoiceId + "|" + application.paymentId}>
                <TableCell><Link to={`/invoicing/customer-invoices/${encodeURIComponent(item.invoiceId)}`}><bdi>{item.displayNumber}</bdi></Link></TableCell><TableCell><Link to={`/payments/${encodeURIComponent(application.paymentId)}`}><bdi>{application.paymentNumber}</bdi></Link></TableCell>
                <TableCell><bdi>{formatDateTime(application.appliedAt, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(application.appliedAmount), currency: application.currencyCode }} /></TableCell>
              </TableRow>))}</TableBody>
            </Table>}
          </section> : null}
          {query.data.supplierInvoiceSources?.length ? <section className={styles.stack} aria-label={text("fields.supplierInvoiceSources")}>
            <h2>{text("fields.supplierInvoiceSources")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.supplierInvoiceSources")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.invoiceNumber")}</TableHead><TableHead>{text("fields.occurredOn")}</TableHead>
                <TableHead>{text("fields.invoicedAmount")}</TableHead><TableHead>{text("fields.settledAmount")}</TableHead><TableHead>{text("fields.openAmount")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.supplierInvoiceSources.map(item => <TableRow key={item.invoiceId}>
                <TableCell><Link to={`/invoicing/supplier-invoices/${encodeURIComponent(item.invoiceId)}`}><bdi>{item.displayNumber}</bdi></Link></TableCell><TableCell><bdi>{formatDateTime(item.invoiceDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.invoicedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.settledAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.openAmount), currency: item.currencyCode }} /></TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.fundingPayments?.length ? <section className={styles.stack} aria-label={text("fields.fundingPayments")}>
            <h2>{text("fields.fundingPayments")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.fundingPayments")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.paymentNumber")}</TableHead><TableHead>{text("fields.kind")}</TableHead>
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.projectAllocatedAmount")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.fundingPayments.map(item => <TableRow key={item.fundingId}>
                <TableCell><Link to={`/payments/${encodeURIComponent(item.paymentId)}`}><bdi>{item.paymentNumber}</bdi></Link></TableCell><TableCell>{text("choices." + item.fundingKind)}</TableCell>
                <TableCell><bdi>{formatDateTime(item.paymentDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.projectAllocatedAmount), currency: item.currencyCode }} /></TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.inventoryOperations?.length ? <section className={styles.stack} aria-label={text("fields.inventoryOperations")}>
            <h2>{text("fields.inventoryOperations")}</h2>
            <p>{text("messages.inventoryOperationsDetail")}</p>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.inventoryOperations")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.kind")}</TableHead><TableHead>{text("fields.occurredOn")}</TableHead>
                <TableHead>{text("fields.quantity")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("fields.sourceDetails")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.inventoryOperations.map(item => <TableRow key={item.operationId}>
                <TableCell>{translate("inventoryOperationTypes." + (["Receipt", "Issue", "Transfer", "Return", "Adjustment", "Reversal"].includes(item.operationType) ? item.operationType : "Other"))}{item.isReversal ? " · " + text("fields.reversal") : ""}</TableCell>
                <TableCell><bdi>{item.operationalDate ? formatDateTime(item.operationalDate, { locale: currentIntlLocale() }) : "—"}</bdi></TableCell>
                <TableCell><bdi>{item.quantity}</bdi></TableCell>
                <TableCell>{item.valuationAmount != null && item.currencyCode ? <MoneyDisplay value={{ amount: String(item.valuationAmount), currency: item.currencyCode }} /> : "—"}</TableCell>
                <TableCell>{translate("states." + (["Confirmed", "Completed", "Reversed"].includes(item.status) ? item.status : "Other"))}</TableCell>
                <TableCell><Button variant="secondary" size="compact" onPress={() => setOwnerSourceSelection({
                  id: item.operationId, kind: "ActualCost", category: item.operationType, currencyCode: item.currencyCode ?? "",
                  amount: item.valuationAmount == null ? "" : String(item.valuationAmount), effectiveDate: item.operationalDate ?? "",
                  state: item.status, sourceModule: "inventory", sourceType: item.operationType, sourceId: item.operationId
                })}>{text("actions.viewSources")}</Button></TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.operationalActivities?.length ? <section className={styles.stack} aria-label={text("fields.operationalActivities")}>
            <h2>{text("fields.operationalActivities")}</h2>
            <p>{text("messages.operationalActivitiesDetail")}</p>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.operationalActivities")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.site")}</TableHead><TableHead>{text("fields.kind")}</TableHead>
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.quantity")}</TableHead><TableHead>{text("fields.sourceReference")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.operationalActivities.map(item => <TableRow key={item.activityId}>
                <TableCell><Link to={"/construction/activities/" + item.activityId}>{item.activityName}</Link><br /><span>{item.siteName}</span></TableCell>
                <TableCell>{translate("choices." + (["Labor", "Equipment", "Measurement", "Material", "Note"].includes(item.activityType) ? item.activityType : "Other"))}</TableCell>
                <TableCell><bdi>{formatDateTime(item.occurredOn, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><bdi>{item.quantity}</bdi></TableCell><TableCell>{item.sourceReference ? <bdi>{item.sourceReference}</bdi> : "—"}</TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.siteExpenses?.length ? <section className={styles.stack} aria-label={text("fields.siteExpenses")}>
            <h2>{text("fields.siteExpenses")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.siteExpenses")} style={{ width: "100%", minWidth: "760px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.site")}</TableHead><TableHead>{text("fields.merchant")}</TableHead>
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("fields.sourceDetails")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.siteExpenses.map(item => <TableRow key={item.linkId}>
                <TableCell><Link to={"/construction/sites/" + item.siteId}>{item.siteName}</Link></TableCell>
                <TableCell>{item.merchantName}</TableCell><TableCell><bdi>{formatDateTime(item.expenseDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></TableCell>
                <TableCell>{translate("states." + item.state)}</TableCell>
                <TableCell><Button variant="secondary" size="compact" onPress={() => setOwnerSourceSelection({
                  id: item.expenseId, kind: "ActualCost", category: "Expense", currencyCode: item.currencyCode,
                  amount: String(item.amount), effectiveDate: item.expenseDate, state: item.state,
                  sourceModule: "expenses", sourceType: "Expense", sourceId: item.expenseId
                })}>{text("actions.viewSources")}</Button></TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.siteAdvances?.length ? <section className={styles.stack} aria-label={text("fields.siteAdvances")}>
            <h2>{text("fields.siteAdvances")}</h2>
            <Table density="compact" className={styles.statementTable} aria-label={text("fields.siteAdvances")} style={{ width: "100%", minWidth: "900px", tableLayout: "auto" }}>
              <TableHeader><TableRow><TableHead>{text("fields.site")}</TableHead><TableHead>{text("fields.purpose")}</TableHead>
                <TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.issuedAmount")}</TableHead>
                <TableHead>{text("fields.appliedAmount")}</TableHead><TableHead>{text("fields.returnedAmount")}</TableHead><TableHead>{text("fields.state")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.siteAdvances.map(item => <TableRow key={item.linkId}>
                <TableCell><Link to={"/construction/sites/" + item.siteId}>{item.siteName}</Link></TableCell>
                <TableCell>{item.purpose}</TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.issuedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.appliedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.returnedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell>{translate("states." + item.state)}</TableCell>
              </TableRow>)}</TableBody>
            </Table>
          </section> : null}
          {query.data.values.length ? <Table density="compact" className={styles.statementTable} aria-label={text("tasks.statements")} style={{ width: "100%", minWidth: "900px", tableLayout: "auto" }}>
            <TableHeader><TableRow>
              <TableHead>{text("fields.kind")}</TableHead><TableHead>{text("fields.category")}</TableHead><TableHead>{text("messages.source")}</TableHead><TableHead>{text("fields.amount")}</TableHead>
              <TableHead>{text("fields.sourceCount")}</TableHead><TableHead>{text("fields.sourceUpdatedAt")}</TableHead><TableHead>{text("fields.sourceDetails")}</TableHead>
            </TableRow></TableHeader>
            <TableBody>{query.data.values.map((item, index) => <TableRow key={item.kind + "|" + item.category + "|" + item.currencyCode + "|" + index}>
              <TableCell>{translate("statementKinds." + (kinds.includes(item.kind) ? item.kind : "Other"))}</TableCell>
              <TableCell>{item.kind === "RemainingQuantity" ? <bdi>{item.category}</bdi> : translate("statementCategories." + (categories.includes(item.category) ? item.category : "Other"))}</TableCell>
              <TableCell>{translate("sources." + (["construction", "projects", "subledger"].includes(item.sourceModule ?? "") ? item.sourceModule : "Other"))}</TableCell>
              <TableCell>{item.kind === "ActivityCount" || item.kind === "RemainingQuantity" ? <bdi>{item.amount ?? "—"}</bdi> :
                <MoneyDisplay value={item.amount != null && item.currencyCode ? { amount: String(item.amount), currency: item.currencyCode } : null} />}</TableCell>
              <TableCell><bdi>{item.sourceCount}</bdi></TableCell>
              <TableCell><bdi>{formatDateTime(item.sourceUpdatedAt, { locale: currentIntlLocale() })}</bdi></TableCell>
              <TableCell>{sourceKinds.includes(item.kind) && item.sourceCount > 0 && item.currencyCode ?
                <Button variant="secondary" size="compact" onPress={() => { setSourceSelection(item); setSourcePage(1); }}>
                  {text("actions.viewSources")}
                </Button> : <span>{text("messages.noValue")}</span>}</TableCell>
            </TableRow>)}</TableBody>
          </Table> : <p className={styles.empty}>{text("messages.statementEmpty")}</p>}
          <Dialog isOpen={Boolean(sourceSelection)} onOpenChange={open => { if (!open) setSourceSelection(null); }}
            title={text("tasks.statementSources")} size="large">
            <div className={styles.stack}>
              {sourceSelection && <p>{translate("statementKinds." + (kinds.includes(sourceSelection.kind) ? sourceSelection.kind : "Other"))} · {sourceSelection.currencyCode}</p>}
              {sourceQuery.data?.issues?.length ? <div className={styles.notice} role="status">
                {sourceQuery.data.issues.map((issue, index) => <p key={index}>{translate("issues." + (issues.includes(issue) ? issue : "Other"))}</p>)}
              </div> : null}
              {sourceQuery.isPending ? <QueryState loading error={false} retry={() => void sourceQuery.refetch()} /> : sourceQuery.isError ?
                <QueryState loading={false} error retry={() => void sourceQuery.refetch()} /> : sourceQuery.data?.items.length ? <>
                  <div style={{ overflowX: "auto" }}><Table density="compact" aria-label={text("tasks.statementSources")}>
                    <TableHeader><TableRow>
                      <TableHead>{text("fields.source")}</TableHead><TableHead>{text("fields.category")}</TableHead>
                      <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("actions.details")}</TableHead>
                    </TableRow></TableHeader>
                    <TableBody>{sourceQuery.data.items.map(fact => <TableRow key={fact.id}>
                      <TableCell>{text("sources." + (sourceModules.includes(fact.sourceModule) ? fact.sourceModule : sourceModules.at(-1)!))} · {text("sourceTypes." + (sourceTypes.includes(fact.sourceType) ? fact.sourceType : sourceTypes.at(-1)!))}
                        {fact.versionNumber != null && <> · <bdi>{fact.versionNumber}</bdi></>}</TableCell>
                      <TableCell>{translate("statementCategories." + (categories.includes(fact.category) ? fact.category : categories.at(-1)!))}</TableCell>
                      <TableCell><bdi>{formatDateTime(fact.effectiveDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                      <TableCell><MoneyDisplay value={{ amount: String(fact.amount), currency: fact.currencyCode }} /></TableCell>
                      <TableCell>{text("states." + (sourceStates.includes(fact.state) ? fact.state : sourceStates.at(-1)!))}</TableCell>
                      <TableCell>{["expenses", "inventory", "purchasing", "invoicing"].includes(fact.sourceModule) && fact.sourceId ?
                        <Button variant="secondary" size="compact" onPress={() => { setSourceSelection(null); setOwnerSourceSelection(fact); }}>{text("actions.viewOwnerRecord")}</Button> : "—"}</TableCell>
                    </TableRow>)}</TableBody>
                  </Table></div>
                  <div className={styles.toolbar}>
                    <Button variant="secondary" isDisabled={sourcePage <= 1} onPress={() => setSourcePage(page => Math.max(1, page - 1))}>{text("actions.previousPage")}</Button>
                    <span>{text("fields.page")} <bdi>{sourcePage}</bdi></span>
                    <Button variant="secondary" isDisabled={!sourceQuery.data.hasMore} onPress={() => setSourcePage(page => page + 1)}>{text("actions.nextPage")}</Button>
                  </div>
                </> : <p className={styles.empty}>{text("messages.noStatementSources")}</p>}
            </div>
          </Dialog>
          <Dialog isOpen={Boolean(ownerSourceSelection)} onOpenChange={open => { if (!open) setOwnerSourceSelection(null); }}
            title={text("fields.sourceRecord")} size="medium">
            <div className={styles.stack}>
              {ownerSourceQuery.isPending ? <QueryState loading error={false} retry={() => void ownerSourceQuery.refetch()} /> : ownerSourceQuery.isError || !ownerSourceQuery.data ?
                <QueryState loading={false} error retry={() => void ownerSourceQuery.refetch()} /> : <dl className={styles.details}>
                  <div><dt>{text("fields.sourceType")}</dt><dd>{translate("sources." + (sourceModules.includes(ownerSourceQuery.data.sourceModule) ? ownerSourceQuery.data.sourceModule : "Other"))} · {translate("sourceTypes." + (sourceTypes.includes(ownerSourceQuery.data.sourceType) ? ownerSourceQuery.data.sourceType : "Other"))}</dd></div>
                  <div><dt>{text("fields.sourceRecord")}</dt><dd>{ownerSourceQuery.data.displayName}</dd></div>
                  <div><dt>{text("fields.state")}</dt><dd>{translate("states." + (sourceStates.includes(ownerSourceQuery.data.state) ? ownerSourceQuery.data.state : "Other"))}</dd></div>
                  {ownerSourceQuery.data.effectiveDate ? <div><dt>{text("fields.occurredOn")}</dt><dd><bdi>{formatDateTime(ownerSourceQuery.data.effectiveDate, { locale: currentIntlLocale() })}</bdi></dd></div> : null}
                  {ownerSourceQuery.data.amount != null && ownerSourceQuery.data.currencyCode ? <div><dt>{text("fields.amount")}</dt><dd><MoneyDisplay value={{ amount: String(ownerSourceQuery.data.amount), currency: ownerSourceQuery.data.currencyCode }} /></dd></div> : null}
                  {ownerSourceQuery.data.quantity != null ? <div><dt>{text("fields.quantity")}</dt><dd><bdi>{ownerSourceQuery.data.quantity}</bdi></dd></div> : null}
                </dl>}
            </div>
          </Dialog>
        </>}
      </div>
    </Surface>
  </ConstructionFrame>;
}
