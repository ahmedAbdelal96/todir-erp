import React, { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { formatDateTime } from "../../../components/formatting/date-formatter.ts";
import { currentIntlLocale } from "../../../core/i18n/i18n.ts";
import { ReferencePicker } from "../components/reference-picker.tsx";
import { ReferenceLabel } from "../components/reference-label.tsx";
import { ConstructionFrame, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { constructionApi } from "../services/construction-api.ts";
import type { ConstructionStatement } from "../types.ts";
import styles from "../construction.module.css";

const kinds = ["ActivityCount", "ContractValue", "ClaimedGross", "RemainingQuantity", "CertifiedGross", "CertifiedNet", "Retention", "RetentionRelease", "AdvanceRecovery", "Deduction", "Addition", "ManagedSpend", "AllocatedFunding", "ActualCost", "OpenCommitment", "BillingEligible", "Forecast", "ForecastEtc", "ForecastEac", "OpenReceivable", "OpenPayable", "Invoice", "Settlement"];
const categories = ["Measurement", "Labor", "Equipment", "Material", "Note", "Customer", "Subcontract", "Receipt", "Advance", "ManagedSpend", "Observation", "Inclusive", "Additional", "EAC", "Eligible", "DirectCost", "Other"];
const issues = ["FinancialFiguresRestricted", "ProjectCostsRestricted", "ForecastUnavailable", "ForecastCommitmentConflict", "BillingRestricted", "SettlementRestricted", "SupplierInvoiceSourceRestricted", "PayableSourceIncomplete", "InvoiceLinkLimit", "ReceivableSourceIncomplete", "PolicyEffectsNotIncluded", "InvoiceCorrectionsNotIncluded", "ExpenseSourceIncomplete"];
const sourceKinds = ["ActualCost", "OpenCommitment", "BillingEligible", "ForecastEtc", "ForecastEac"];
const sourceModules = ["projects", "expenses", "purchasing", "inventory", "fixed-assets", "construction", "Other"];
const sourceTypes = ["CostFact", "Commitment", "ApprovedForecast", "BillableCharge", "Other"];
const sourceStates = ["Eligible", "Requested", "PartiallyInvoiced", "Finalized", "Reversed", "Corrected", "Open", "PartiallyActualized", "Actualized", "Cancelled", "Approved", "Other"];

export function ConstructionStatementsPage() {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const translate = text;
  const [params, setParams] = useSearchParams();
  const selected = params.get("projectId") ?? "";
  const [projectId, setProjectId] = useState(selected);
  const [sourceSelection, setSourceSelection] = useState<ConstructionStatement["values"][number] | null>(null);
  const [sourcePage, setSourcePage] = useState(1);
  const cache = useQueryClient();
  const key = ["construction", scopeKey, "statements", selected];
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => constructionApi.statements(entityId, { projectId: selected }, signal),
    enabled: Boolean(entityId && selected)
  });
  const sourceQuery = useQuery({
    queryKey: ["construction", scopeKey, "statement-sources", selected, sourceSelection?.kind, sourceSelection?.category, sourceSelection?.currencyCode, sourcePage],
    queryFn: ({ signal }) => constructionApi.statementSources(entityId, {
      projectId: selected, kind: sourceSelection!.kind, category: sourceSelection!.category,
      currencyCode: sourceSelection!.currencyCode!, page: sourcePage, pageSize: 25
    }, signal),
    enabled: Boolean(entityId && selected && sourceSelection?.currencyCode)
  });
  const refresh = useMutation({
    mutationFn: () => constructionApi.statements(entityId, { projectId: selected, refresh: "true" }),
    onSuccess: data => cache.setQueryData(key, data)
  });
  return <ConstructionFrame title={text("tasks.statements")}>
    <Surface variant="card" padding="normal">
      <div className={styles.stack}>
        <div className={styles.toolbar}>
          <ReferencePicker kind="projects" label={text("fields.project")} value={projectId} onChange={setProjectId} required />
          <Button isDisabled={!projectId} onPress={() => {
            if (projectId === selected) { refresh.mutate(); return; }
            setParams(previous => { const next = new URLSearchParams(previous); next.set("projectId", projectId); return next; });
          }}>{text("actions.load")}</Button>
        </div>
        {!selected && <p>{text("messages.noSelection")}</p>}
        {selected && <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />}
        {selected && query.data && <>
          {query.data.isStale && <p className={styles.notice} role="status">{text("messages.stale")}</p>}
          <Button variant="secondary" isLoading={refresh.isPending} onPress={() => refresh.mutate()}>{text("actions.refresh")}</Button>
          {refresh.isError && <p role="alert">{text("messages.loadError")}</p>}
          <dl className={styles.details}>
            <div><dt>{text("fields.coverage")}</dt><dd>{text(query.data.coverage === "Complete" ? "coverage.Complete" : query.data.coverage === "Partial" || query.data.coverage === "PartialWithWarnings" ? "coverage.Partial" : "coverage.Unavailable")}</dd></div>
            <div><dt>{text("fields.readAt")}</dt><dd><bdi>{formatDateTime(query.data.readAt, { locale: currentIntlLocale() })}</bdi></dd></div>
          </dl>
          {query.data.issues.length > 0 && <div className={styles.notice} role="status">
            {query.data.issues.map((issue, index) => <p key={index}>{translate("issues." + (issues.includes(issue) ? issue : "Other"))}</p>)}
          </div>}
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
                <TableCell><bdi>{item.displayNumber}</bdi></TableCell><TableCell><bdi>{formatDateTime(item.invoiceDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.invoicedAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.settledAmount), currency: item.currencyCode }} /></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.openAmount), currency: item.currencyCode }} /></TableCell>
              </TableRow>)}</TableBody>
            </Table>
            {query.data.invoiceSources.some(item => item.applications?.length) && <Table density="compact" aria-label={text("fields.paymentApplications")}>
              <TableHeader><TableRow><TableHead>{text("fields.invoiceNumber")}</TableHead><TableHead>{text("fields.paymentNumber")}</TableHead>
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.appliedAmount")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.invoiceSources.flatMap(item => (item.applications ?? []).map(application => <TableRow key={item.invoiceId + "|" + application.paymentId}>
                <TableCell><bdi>{item.displayNumber}</bdi></TableCell><TableCell><bdi>{application.paymentNumber}</bdi></TableCell>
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
                <TableCell><bdi>{item.displayNumber}</bdi></TableCell><TableCell><bdi>{formatDateTime(item.invoiceDate, { locale: currentIntlLocale() })}</bdi></TableCell>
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
                <TableCell><bdi>{item.paymentNumber}</bdi></TableCell><TableCell>{text("choices." + item.fundingKind)}</TableCell>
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
                <TableHead>{text("fields.quantity")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.inventoryOperations.map(item => <TableRow key={item.operationId}>
                <TableCell>{translate("inventoryOperationTypes." + (["Receipt", "Issue", "Transfer", "Return", "Adjustment", "Reversal"].includes(item.operationType) ? item.operationType : "Other"))}{item.isReversal ? " · " + text("fields.reversal") : ""}</TableCell>
                <TableCell><bdi>{item.operationalDate ? formatDateTime(item.operationalDate, { locale: currentIntlLocale() }) : "—"}</bdi></TableCell>
                <TableCell><bdi>{item.quantity}</bdi></TableCell>
                <TableCell>{item.valuationAmount != null && item.currencyCode ? <MoneyDisplay value={{ amount: String(item.valuationAmount), currency: item.currencyCode }} /> : "—"}</TableCell>
                <TableCell>{translate("states." + (["Confirmed", "Completed", "Reversed"].includes(item.status) ? item.status : "Other"))}</TableCell>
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
                <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead></TableRow></TableHeader>
              <TableBody>{query.data.siteExpenses.map(item => <TableRow key={item.linkId}>
                <TableCell><Link to={"/construction/sites/" + item.siteId}>{item.siteName}</Link></TableCell>
                <TableCell>{item.merchantName}</TableCell><TableCell><bdi>{formatDateTime(item.expenseDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><MoneyDisplay value={{ amount: String(item.amount), currency: item.currencyCode }} /></TableCell>
                <TableCell>{translate("states." + item.state)}</TableCell>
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
              {sourceQuery.isPending ? <QueryState loading error={false} retry={() => void sourceQuery.refetch()} /> : sourceQuery.isError ?
                <QueryState loading={false} error retry={() => void sourceQuery.refetch()} /> : sourceQuery.data?.items.length ? <>
                  <div style={{ overflowX: "auto" }}><Table density="compact" aria-label={text("tasks.statementSources")}>
                    <TableHeader><TableRow>
                      <TableHead>{text("fields.source")}</TableHead><TableHead>{text("fields.category")}</TableHead>
                      <TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead>
                    </TableRow></TableHeader>
                    <TableBody>{sourceQuery.data.items.map(fact => <TableRow key={fact.id}>
                      <TableCell>{text("sources." + (sourceModules.includes(fact.sourceModule) ? fact.sourceModule : sourceModules.at(-1)!))} · {text("sourceTypes." + (sourceTypes.includes(fact.sourceType) ? fact.sourceType : sourceTypes.at(-1)!))}
                        {fact.versionNumber != null && <> · <bdi>{fact.versionNumber}</bdi></>}</TableCell>
                      <TableCell>{translate("statementCategories." + (categories.includes(fact.category) ? fact.category : categories.at(-1)!))}</TableCell>
                      <TableCell><bdi>{formatDateTime(fact.effectiveDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                      <TableCell><MoneyDisplay value={{ amount: String(fact.amount), currency: fact.currencyCode }} /></TableCell>
                      <TableCell>{text("states." + (sourceStates.includes(fact.state) ? fact.state : sourceStates.at(-1)!))}</TableCell>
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
        </>}
      </div>
    </Surface>
  </ConstructionFrame>;
}
