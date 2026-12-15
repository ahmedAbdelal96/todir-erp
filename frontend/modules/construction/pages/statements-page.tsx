import React, { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { formatDateTime } from "../../../components/formatting/date-formatter.ts";
import { currentIntlLocale } from "../../../core/i18n/i18n.ts";
import { ReferencePicker } from "../components/reference-picker.tsx";
import { ReferenceLabel } from "../components/reference-label.tsx";
import { ConstructionFrame, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { constructionApi } from "../services/construction-api.ts";
import styles from "../construction.module.css";

const kinds = ["ActivityCount", "ContractValue", "ClaimedGross", "RemainingQuantity", "CertifiedGross", "CertifiedNet", "Retention", "RetentionRelease", "AdvanceRecovery", "Deduction", "Addition", "ManagedSpend", "AllocatedFunding", "ActualCost", "OpenCommitment", "Forecast", "OpenReceivable", "OpenPayable", "Invoice", "Settlement"];
const categories = ["Measurement", "Labor", "Equipment", "Material", "Note", "Customer", "Subcontract", "Receipt", "Advance", "ManagedSpend", "Observation"];
const issues = ["FinancialFiguresRestricted", "ProjectCostsRestricted", "ForecastUnavailable", "BillingRestricted", "SettlementRestricted", "InvoiceLinkLimit", "ReceivableSourceIncomplete", "PolicyEffectsNotIncluded", "InvoiceCorrectionsNotIncluded", "ExpenseSourceIncomplete"];

export function ConstructionStatementsPage() {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const translate = text;
  const [params, setParams] = useSearchParams();
  const selected = params.get("projectId") ?? "";
  const [projectId, setProjectId] = useState(selected);
  const cache = useQueryClient();
  const key = ["construction", scopeKey, "statements", selected];
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => constructionApi.statements(entityId, { projectId: selected }, signal),
    enabled: Boolean(entityId && selected)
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
            <Table density="compact" aria-label={text("tasks.contracts")}>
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
          {query.data.siteExpenses?.length ? <section className={styles.stack} aria-label={text("fields.siteExpenses")}>
            <h2>{text("fields.siteExpenses")}</h2>
            <Table density="compact" aria-label={text("fields.siteExpenses")}>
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
            <Table density="compact" aria-label={text("fields.siteAdvances")}>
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
          {query.data.values.length ? <Table density="compact" aria-label={text("tasks.statements")}>
            <TableHeader><TableRow>
              <TableHead>{text("fields.kind")}</TableHead><TableHead>{text("fields.category")}</TableHead><TableHead>{text("messages.source")}</TableHead><TableHead>{text("fields.amount")}</TableHead>
              <TableHead>{text("fields.sourceCount")}</TableHead><TableHead>{text("fields.sourceUpdatedAt")}</TableHead>
            </TableRow></TableHeader>
            <TableBody>{query.data.values.map((item, index) => <TableRow key={item.kind + "|" + item.category + "|" + item.currencyCode + "|" + index}>
              <TableCell>{translate("statementKinds." + (kinds.includes(item.kind) ? item.kind : "Other"))}</TableCell>
              <TableCell>{item.kind === "RemainingQuantity" ? <bdi>{item.category}</bdi> : translate("statementCategories." + (categories.includes(item.category) ? item.category : "Other"))}</TableCell>
              <TableCell>{translate("sources." + (["construction", "projects", "subledger"].includes(item.sourceModule ?? "") ? item.sourceModule : "Other"))}</TableCell>
              <TableCell>{item.kind === "ActivityCount" || item.kind === "RemainingQuantity" ? <bdi>{item.amount ?? "—"}</bdi> :
                <MoneyDisplay value={item.amount != null && item.currencyCode ? { amount: String(item.amount), currency: item.currencyCode } : null} />}</TableCell>
              <TableCell><bdi>{item.sourceCount}</bdi></TableCell>
              <TableCell><bdi>{formatDateTime(item.sourceUpdatedAt, { locale: currentIntlLocale() })}</bdi></TableCell>
            </TableRow>)}</TableBody>
          </Table> : <p className={styles.empty}>{text("messages.statementEmpty")}</p>}
        </>}
      </div>
    </Surface>
  </ConstructionFrame>;
}
