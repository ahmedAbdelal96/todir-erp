import React, { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { ConstructionFrame, ConstructionState, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { ReferencePicker } from "../components/reference-picker.tsx";
import { constructionApi } from "../services/construction-api.ts";
import styles from "../construction.module.css";

const kinds = ["ActivityCount", "ContractValue", "ClaimedGross", "RemainingQuantity", "CertifiedGross", "CertifiedNet", "Retention", "RetentionRelease", "AdvanceRecovery", "Deduction", "Addition", "ManagedSpend", "AllocatedFunding", "ActualCost", "OpenCommitment", "BillingEligible", "Forecast", "ForecastEtc", "ForecastEac", "OpenReceivable", "OpenPayable", "Invoice", "Settlement"];
const categories = ["Measurement", "Labor", "Equipment", "Material", "Note", "Customer", "Subcontract", "Receipt", "Advance", "ManagedSpend", "Observation", "Inclusive", "Additional", "EAC", "Eligible", "DirectCost", "Other"];
const issueKeys = ["FinancialFiguresRestricted", "ProjectCostsRestricted", "ForecastUnavailable", "ForecastNotConfigured", "ForecastRestricted", "ForecastProjectScoped", "ForecastCommitmentConflict", "BillingRestricted", "SettlementRestricted", "PaymentSourceRestricted", "SupplierInvoiceSourceRestricted", "CustomerInvoiceSourceRestricted", "SupplierInvoiceSourceUnavailable", "PayableSourceIncomplete", "InvoiceLinkLimit", "InvoiceSourceConflict", "ReceivableSourceIncomplete", "FundingPaymentSourceIncomplete", "PaymentSourceUnavailable", "PolicyEffectsNotIncluded", "InvoiceCorrectionsNotIncluded", "ExpenseSourceIncomplete", "ExpenseSourceUnavailable", "ProjectOwnerScopeUnavailable", "SiteOwnerSourceCoveragePartial", "OwnerSourceAttributionMissing", "InvoiceScopeUnavailable", "SupplierInvoiceScopeUnavailable", "CurrentBalanceDateScopeUnavailable", "ExpenseSourceScopeUnavailable", "AdvanceSourceDateUnavailable", "AdvanceSourceScopeUnavailable", "InventorySourceUnavailable", "InventorySourceScopeUnavailable", "InventorySourceDateUnavailable", "InventorySourcePageIncomplete", "InventoryValuationIncomplete", "OwnerSourceRestricted"];
const coverageStatuses = ["Complete", "Partial", "Restricted", "Unavailable", "Stale", "NotApplicable"];
const coverageCategories = ["projectCosts", "commitments", "forecast", "customerInvoices", "supplierInvoices", "payments", "expenses", "inventory", "commercial", "activities"];

function downloadCsv(filename: string, rows: string[][]) {
  const escape = (value: string) => `"${value.replaceAll('"', '""')}"`;
  const data = `\uFEFF${rows.map(row => row.map(escape).join(",")).join("\r\n")}`;
  const url = URL.createObjectURL(new Blob([data], { type: "text/csv;charset=utf-8" }));
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = filename;
  anchor.click();
  URL.revokeObjectURL(url);
}

export function ConstructionPortfolioPage() {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const translate = text;
  const [params, setParams] = useSearchParams();
  const [input, setInput] = useState(params.get("search") ?? "");
  const search = params.get("search") ?? "";
  const siteId = params.get("siteId") ?? "";
  const contractId = params.get("contractId") ?? "";
  const partyId = params.get("partyId") ?? "";
  const fromDate = params.get("fromDate") ?? "";
  const toDate = params.get("toDate") ?? "";
  const currencyCode = params.get("currencyCode") ?? "";
  const state = params.get("state") ?? "";
  const page = Math.max(1, Number(params.get("page") ?? "1") || 1);
  const reportFilters = { ...(search ? { search } : {}), ...(siteId ? { siteId } : {}), ...(contractId ? { contractId } : {}),
    ...(partyId ? { partyId } : {}), ...(fromDate ? { fromDate } : {}), ...(toDate ? { toDate } : {}),
    ...(currencyCode ? { currencyCode: currencyCode.trim().toUpperCase() } : {}), ...(state ? { state } : {}) };
  const query = useQuery({
    queryKey: ["construction", scopeKey, "portfolio", reportFilters, page],
    queryFn: ({ signal }) => constructionApi.portfolio(entityId, reportFilters, page, 25, signal),
    enabled: Boolean(entityId)
  });
  const setFilter = (key: string, value: string) => setParams(previous => {
    const next = new URLSearchParams(previous);
    if (value) next.set(key, value); else next.delete(key);
    if (key !== "page") next.delete("page");
    return next;
  });
  const openStatements = (projectId: string) => {
    const next = new URLSearchParams(params);
    next.set("projectId", projectId);
    return `/construction/statements?${next.toString()}`;
  };
  const exportPage = () => {
    const rows: string[][] = [[text("fields.project"), text("fields.kind"), text("fields.category"), text("fields.currencyCode"), text("fields.amount"), text("fields.sourceCount")]];
    for (const item of query.data?.items ?? []) {
      for (const coverage of item.categoryCoverage ?? []) rows.push([
        `${item.number} · ${item.name}`,
        text("fields.categoryCoverage"),
        text("coverageCategories." + (coverageCategories.includes(coverage.category) ? coverage.category : "Other")) + " · " + text("coverage." + (coverageStatuses.includes(coverage.status) ? coverage.status : "Unavailable")),
        "", "", ""
      ]);
      if (!item.statementValues?.length) rows.push([`${item.number} · ${item.name}`, text("messages.noValue"), "", "", "", ""]);
      else for (const value of item.statementValues) rows.push([
        `${item.number} · ${item.name}`,
        text("statementKinds." + (kinds.includes(value.kind) ? value.kind : "Other")),
        text("statementCategories." + (categories.includes(value.category) ? value.category : "Other")),
        value.currencyCode ?? "",
        value.amount == null ? "" : String(value.amount),
        String(value.sourceCount)
      ]);
    }
    downloadCsv("construction-portfolio-page.csv", rows);
  };
  return <ConstructionFrame title={text("tasks.portfolio")}>
    <Surface variant="card" padding="normal">
      <div className={styles.stack}>
        <form className={`${styles.toolbar} ${styles.statementFilters}`} onSubmit={event => {
          event.preventDefault();
          setParams(previous => { const next = new URLSearchParams(previous); const term = input.trim(); term ? next.set("search", term) : next.delete("search"); next.delete("page"); return next; });
        }}>
          <TextField label={text("actions.search")} value={input} onChange={setInput} />
          <ReferencePicker kind="sites" label={text("fields.site")} value={siteId} onChange={value => setFilter("siteId", value)} />
          <ReferencePicker kind="contracts" label={text("fields.contract")} value={contractId} onChange={value => setFilter("contractId", value)} />
          <ReferencePicker kind="parties" label={text("fields.party")} value={partyId} onChange={value => setFilter("partyId", value)} />
          <LocalDateField label={text("fields.fromDate")} value={fromDate} onChange={value => setFilter("fromDate", value)} />
          <LocalDateField label={text("fields.toDate")} value={toDate} onChange={value => setFilter("toDate", value)} />
          <TextField label={text("fields.currencyCode")} value={currencyCode} onChange={value => setFilter("currencyCode", value.toUpperCase().slice(0, 3))} />
          <TextField label={text("fields.state")} value={state} onChange={value => setFilter("state", value.slice(0, 40))} />
          <Button type="submit">{text("actions.search")}</Button>
          {query.data && <><Button variant="secondary" onPress={() => window.print()}>{text("actions.printStatement")}</Button>
            <Button variant="secondary" onPress={exportPage}>{text("actions.exportPage")}</Button></>}
        </form>
        <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />
        {query.data?.issues.length ? <div className={styles.notice} role="status">
          <p>{text(query.data.coverage === "Complete" ? "coverage.Complete" : "coverage.Partial")}</p>
          {query.data.issues.map((issue, index) => <p key={index}>{translate("issues." + (issueKeys.includes(issue) ? issue : "Other"))}</p>)}
        </div> : null}
        {query.data && (query.data.items.length ? <>
          <Table density="compact" aria-label={text("tasks.portfolio")}>
            <TableHeader><TableRow>
              <TableHead>{text("fields.project")}</TableHead><TableHead>{text("fields.state")}</TableHead>
              <TableHead>{text("fields.sites")}</TableHead><TableHead>{text("fields.activePackages")}</TableHead>
              <TableHead>{text("fields.recordedActivities")}</TableHead><TableHead>{text("fields.certifiedDocuments")}</TableHead>
              <TableHead>{text("tasks.statements")}</TableHead>
            </TableRow></TableHeader>
            <TableBody>{query.data.items.map(item => <TableRow key={item.projectId}>
              <TableCell><div className={styles.stack}>
                <div><strong>{item.name}</strong> <bdi>{item.number}</bdi></div>
                <div className={styles.stack}>{item.financialValues?.map((value, index) => <div key={value.direction + value.currencyCode + index}>
                  <strong>{text("choices." + value.direction)} · {value.currencyCode}</strong>
                  <div>{text("fields.contractValue")} <MoneyDisplay value={value.contractValue == null ? null : { amount: String(value.contractValue), currency: value.currencyCode }} /></div>
                  <div>{text("fields.certifiedGross")} <MoneyDisplay value={{ amount: String(value.certifiedGross), currency: value.currencyCode }} /></div>
                  <div>{text("fields.certifiedNet")} <MoneyDisplay value={{ amount: String(value.certifiedNet), currency: value.currencyCode }} /></div>
                </div>)}</div>
                {item.statementValues?.length ? <details>
                  <summary>{text("fields.sourceDetails")}</summary>
                  <div className={styles.stack}>{item.statementValues.map((value, index) => <div key={`${value.kind}|${value.category}|${value.currencyCode}|${index}`}>
                    <strong>{translate("statementKinds." + (kinds.includes(value.kind) ? value.kind : "Other"))}</strong>
                    <span> · {translate("statementCategories." + (categories.includes(value.category) ? value.category : "Other"))}</span>
                    <div>{value.currencyCode && value.amount != null ? <MoneyDisplay value={{ amount: String(value.amount), currency: value.currencyCode }} /> : <bdi>{value.amount ?? "—"}</bdi>}</div>
                    <small>{text("fields.sourceCount")} <bdi>{value.sourceCount}</bdi></small>
                  </div>)}</div>
                </details> : null}
                {item.categoryCoverage?.length ? <details>
                  <summary>{text("fields.categoryCoverage")}</summary>
                  <div className={styles.stack}>{item.categoryCoverage.map(coverage => <div key={coverage.category}>
                    <strong>{translate("coverageCategories." + (coverageCategories.includes(coverage.category) ? coverage.category : "Other"))}</strong>
                    <div>{translate("coverage." + (coverageStatuses.includes(coverage.status) ? coverage.status : "Unavailable"))}</div>
                    {coverage.reason ? <small>{translate("issues." + (issueKeys.includes(coverage.reason) ? coverage.reason : "Other"))}</small> : null}
                  </div>)}</div>
                </details> : null}
              </div></TableCell>
              <TableCell><ConstructionState state={item.state} /></TableCell>
              <TableCell>{item.sites}</TableCell><TableCell>{item.activePackages}</TableCell>
              <TableCell>{item.recordedActivities}</TableCell><TableCell>{item.certifiedDocuments}</TableCell>
              <TableCell><Link to={openStatements(item.projectId)}>{text("actions.details")}</Link></TableCell>
            </TableRow>)}</TableBody>
          </Table>
          <div className={styles.toolbar}>
            <Button variant="secondary" isDisabled={page <= 1} onPress={() => setFilter("page", String(page - 1))}>{text("actions.previousPage")}</Button>
            <span>{text("fields.page")} <bdi>{query.data.page}</bdi></span>
            <Button variant="secondary" isDisabled={!query.data.hasMore} onPress={() => setFilter("page", String(page + 1))}>{text("actions.nextPage")}</Button>
          </div>
        </> : <p className={styles.empty}>{text("messages.noResults")}</p>)}
      </div>
    </Surface>
  </ConstructionFrame>;
}
