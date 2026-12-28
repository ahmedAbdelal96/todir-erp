import React, { useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, generateKey } from "../../../core/api/http-client.ts";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { FileInput } from "../../../components/primitives/file-input.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { formatDate } from "../../../components/formatting/date-formatter.ts";
import { getLocalDateInputValue } from "../../../components/formatting/date-formatter.ts";
import { currentIntlLocale } from "../../../core/i18n/i18n.ts";
import { Link } from "react-router-dom";
import { EXPENSES_DESTINATIONS, PAYMENTS_DESTINATIONS, isDestinationPermitted } from "../../../app/router/destination-registry.ts";
import { writePermission } from "../routes.tsx";
import { constructionApi } from "../services/construction-api.ts";
import { availableActions, type ConstructionAction } from "../lifecycle.ts";
import { ConstructionFrame, ConstructionState, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { ReferenceLabel } from "../components/reference-label.tsx";
import { ReferencePicker } from "../components/reference-picker.tsx";
import { DecimalField } from "../components/decimal-field.tsx";
import { isNonnegativeDecimal } from "../boq-import.ts";
import { ProductPicker } from "../../catalog/public.ts";
import type { ProductPickerSelection } from "../../catalog/public.ts";
import type { ConstructionCollection, ConstructionDetails, ConstructionDocument, ConstructionSiteExpenseLink, EstimateLine, ContractLine, CertificateLine } from "../types.ts";
import styles from "../construction.module.css";

const actionLabels: Record<ConstructionAction, string> = {
  issue: "issue", award: "award", agree: "agree", revise: "revise", certify: "certify",
  dispute: "dispute", correct: "correct", "correct-handover": "correctHandover", complete: "complete", close: "close", cancel: "cancelRecord",
  validate: "validate", apply: "apply", handoff: "handoff", allocate: "allocate", "link-project": "linkProject", "reconcile-owner": "reconcileOwner", quote: "quote", terminate: "terminate"
};

function Money({ value, currency }: { value?: string | null | undefined; currency?: string }) {
  return <MoneyDisplay value={value != null && currency ? { amount: String(value), currency } : null} />;
}

function DocumentLines({ collection, details, contractId }: { collection: ConstructionCollection; details: ConstructionDetails; contractId?: string | null }) {
  const text = useConstructionText();
  if (!details.lines?.length) return null;
  const certificates = collection === "certificates";
  return (
    <Table density="compact" aria-label={text("fields.lines")}>
      <TableHeader><TableRow>
        <TableHead>{text(certificates ? "fields.contractLine" : "fields.description")}</TableHead>
        <TableHead>{text(certificates ? "fields.previousQuantity" : "fields.basis")}</TableHead>
        <TableHead>{text(certificates ? "fields.currentQuantity" : "fields.quantity")}</TableHead>
        <TableHead>{text("fields.amount")}</TableHead>
      </TableRow></TableHeader>
      <TableBody>{details.lines.map((line, index) => {
        if (certificates) {
          const item = line as CertificateLine;
          return <TableRow key={item.contractLineId + index}>
            <TableCell><ReferenceLabel kind="contract-lines" id={item.contractLineId} {...(contractId ? { contractId } : {})} /></TableCell>
            <TableCell><bdi>{item.previousQuantity ?? "—"}</bdi></TableCell>
            <TableCell><bdi>{item.currentQuantity ?? "—"}</bdi></TableCell>
            <TableCell><Money value={item.grossAmount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></TableCell>
          </TableRow>;
        }
        const item = line as EstimateLine & ContractLine;
        const knownBasis = ["UnitRate", "Fixed", "Milestone", "TimeRate", "EligibleCostPlus", "FeeOnly"].includes(item.basis);
        return <TableRow key={item.id ?? index}>
          <TableCell>{item.description}</TableCell>
          <TableCell>{knownBasis ? text("choices." + item.basis) : "—"}</TableCell>
          <TableCell><bdi>{item.quantity ?? "—"}</bdi></TableCell>
          <TableCell><Money value={item.amount ?? item.sellingAmount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></TableCell>
        </TableRow>;
      })}</TableBody>
    </Table>
  );
}

function OpeningRows({ details, contractId }: { details: ConstructionDetails; contractId?: string | null }) {
  const text = useConstructionText();
  const translate = text;
  if (!details.rows?.length) return null;
  return <Table density="compact" aria-label={text("fields.rows")}>
    <TableHeader><TableRow>
      {["rowKey", "kind", "contractLine", "quantity", "amount", "reference"].map(field => <TableHead key={field}>{text("fields." + field)}</TableHead>)}
    </TableRow></TableHeader>
    <TableBody>{details.rows.map(row => <TableRow key={row.rowKey}>
      <TableCell><bdi>{row.rowKey}</bdi></TableCell>
      <TableCell>{translate("choices." + (["ContractLine", "CertifiedQuantity", "CertifiedValue", "ManagedSpend", "Receivable", "Payable"].includes(row.kind) ? row.kind : "NotApplicable"))}</TableCell>
      <TableCell>{row.contractLineId ? <ReferenceLabel kind="contract-lines" id={row.contractLineId} {...(contractId ? { contractId } : {})} /> : "—"}</TableCell>
      <TableCell><bdi>{row.quantity ?? "—"}</bdi></TableCell>
      <TableCell><Money value={row.amount} {...(row.currencyCode ? { currency: row.currencyCode } : {})} /></TableCell>
      <TableCell><bdi>{row.reference ?? "—"}</bdi></TableCell>
    </TableRow>)}</TableBody>
  </Table>;
}

export function ConstructionDocumentPage({ collection }: { collection: ConstructionCollection }) {
  const { id = "" } = useParams();
  const { entityId, scopeKey, can, canAll, timeZone, access } = useConstructionScope();
  const text = useConstructionText();
  const translate = text;
  const navigate = useNavigate();
  const cache = useQueryClient();
  const [action, setAction] = useState<ConstructionAction | null>(null);
  const [reason, setReason] = useState("");
  const [invoiceNumber, setInvoiceNumber] = useState("");
  const [invoiceDate, setInvoiceDate] = useState("");
  const [invoiceAmount, setInvoiceAmount] = useState("");
  const [awardProject, setAwardProject] = useState("");
  const [newProjectName, setNewProjectName] = useState("");
  const [createProject, setCreateProject] = useState(false);
  const [awardedOn, setAwardedOn] = useState("");
  const [quoteParty, setQuoteParty] = useState("");
  const [quoteDate, setQuoteDate] = useState("");
  const [quoteValidUntil, setQuoteValidUntil] = useState("");
  const [ownerSearchInput, setOwnerSearchInput] = useState("");
  const [ownerSearch, setOwnerSearch] = useState("");
  const [ownerBatch, setOwnerBatch] = useState("");
  const [ownerMapping, setOwnerMapping] = useState<Record<string, string>>({});
  const [allocations, setAllocations] = useState<Array<{ projectId: string; amount: string }>>([]);
  const [handoverDate, setHandoverDate] = useState("");
  const [handoverScope, setHandoverScope] = useState("");
  const [handoverRecipient, setHandoverRecipient] = useState("");
  const [handoverUnresolved, setHandoverUnresolved] = useState("");
  const [handoverObligations, setHandoverObligations] = useState("");
  const [handoverFiles, setHandoverFiles] = useState<File[]>([]);
  const [expenseCorrection, setExpenseCorrection] = useState<ConstructionSiteExpenseLink | null>(null);
  const [targetExpenseSiteId, setTargetExpenseSiteId] = useState("");
  const [ownerSourceDialogOpen, setOwnerSourceDialogOpen] = useState(false);
  const [ownerSourceKind, setOwnerSourceKind] = useState<"expense" | "purchase-order" | "supplier-invoice" | "inventory-operation">("purchase-order");
  const [ownerSourceProduct, setOwnerSourceProduct] = useState<ProductPickerSelection | null>(null);
  const [ownerSourceId, setOwnerSourceId] = useState("");
  const [ownerSourceContractId, setOwnerSourceContractId] = useState("");
  const [expenseCorrectionReason, setExpenseCorrectionReason] = useState("");
  const key = useRef(generateKey());
  const query = useQuery({
    queryKey: ["construction", scopeKey, collection, "detail", id],
    queryFn: ({ signal }) => constructionApi.detail(entityId, collection, id, signal),
    enabled: Boolean(entityId && id)
  });
  const siteExpenseLinks = useQuery({
    queryKey: ["construction", scopeKey, "site-expense-links", id],
    queryFn: ({ signal }) => constructionApi.siteExpenseLinks(entityId, id, signal),
    enabled: collection === "sites" && Boolean(entityId && id)
  });
  const siteAdvanceLinks = useQuery({
    queryKey: ["construction", scopeKey, "site-advance-links", id],
    queryFn: ({ signal }) => constructionApi.siteAdvanceLinks(entityId, id, signal),
    enabled: collection === "sites" && Boolean(entityId && id)
  });
  const siteOwnerSourceLinks = useQuery({
    queryKey: ["construction", scopeKey, "site-owner-source-links", id],
    queryFn: ({ signal }) => constructionApi.siteOwnerSourceLinks(entityId, id, signal),
    enabled: collection === "sites" && Boolean(entityId && id)
  });
  const linkOwnerSourceMutation = useMutation({
    mutationFn: () => {
      const module = ownerSourceKind === "inventory-operation" ? "inventory" as const
        : ownerSourceKind === "expense" ? "expenses" as const : "purchasing" as const;
      const type = ownerSourceKind;
      if (!ownerSourceId) throw new Error("construction.owner_source_required");
      return constructionApi.linkSiteOwnerSource(entityId, id, {
        sourceModule: module, sourceType: type, sourceId: ownerSourceId,
        ...(ownerSourceContractId ? { contractId: ownerSourceContractId } : {}), idempotencyKey: generateKey()
      });
    },
    onSuccess: async () => {
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey, "site-owner-source-links", id] });
      setOwnerSourceDialogOpen(false); setOwnerSourceId(""); setOwnerSourceProduct(null); setOwnerSourceContractId("");
    }
  });
  const correctExpenseLinkMutation = useMutation({
    mutationFn: () => {
      if (!expenseCorrection || !targetExpenseSiteId) throw new Error("construction.expense_correction_target_required");
      return constructionApi.correctSiteExpenseLink(entityId, id, {
        expenseId: expenseCorrection.expenseId, targetSiteId: targetExpenseSiteId,
        idempotencyKey: generateKey(), reason: expenseCorrectionReason
      });
    },
    onSuccess: async () => {
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey, "site-expense-links"] });
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey, "statements"] });
      setExpenseCorrection(null); setTargetExpenseSiteId(""); setExpenseCorrectionReason("");
    }
  });
  const ownerBatches = useQuery({
    queryKey: ["construction", scopeKey, "owner-batches", ownerSearch],
    queryFn: ({ signal }) => constructionApi.openingOwnerBatches(entityId, ownerSearch, signal),
    enabled: action === "reconcile-owner"
  });
  const ownerDetail = useQuery({
    queryKey: ["construction", scopeKey, "owner-batch", ownerBatch],
    queryFn: ({ signal }) => constructionApi.openingOwnerBatch(entityId, ownerBatch, signal),
    enabled: action === "reconcile-owner" && Boolean(ownerBatch)
  });
  const mutation = useMutation({
    mutationFn: async () => {
      if (action === "reconcile-owner") return constructionApi.reconcileOwner(entityId, id, {
        version: query.data!.version, subledgerBatchId: ownerBatch,
        rows: Object.entries(ownerMapping).filter(([, value]) => Boolean(value)).map(([rowKey, ownerRowKey]) => ({ rowKey, ownerRowKey }))
      }, key.current);
      const handoverAction = collection === "sites" && (action === "complete" || action === "correct-handover");
      const evidenceFileRefs = handoverAction
        ? await Promise.all(handoverFiles.map(file => constructionApi.uploadHandoverEvidence(entityId, id, file)))
        : undefined;
      const existingEvidenceRefs = action === "correct-handover"
        ? ((query.data as (ConstructionDocument & { handover?: import("../types.ts").ConstructionSite["handover"] }) | undefined)?.handover?.evidenceFileRefs ?? [])
        : [];
      return constructionApi.action(entityId, collection, id, action!, {
      version: query.data!.version,
      ...(reason.trim() ? { reason: reason.trim() } : {}),
      ...(handoverAction ? { details: {
        handedOverOn: handoverDate,
        workScope: handoverScope.trim(),
        recipient: handoverRecipient.trim(),
        unresolvedItems: handoverUnresolved.split("\n").map(item => item.trim()).filter(Boolean),
        outstandingContractualObligations: handoverObligations.split("\n").map(item => item.trim()).filter(Boolean),
        evidenceFileRefs: [...existingEvidenceRefs, ...(evidenceFileRefs ?? [])]
      } } : {}),
      ...(action === "handoff" ? { details: {
        ...(invoiceNumber.trim() ? { supplierInvoiceNumber: invoiceNumber.trim() } : {}),
        ...(invoiceDate ? { supplierInvoiceDate: invoiceDate } : {}),
        ...(invoiceAmount ? { amount: invoiceAmount } : {})
      } } : {}),
      ...(action === "allocate" ? { details: { allocations } } : {}),
      ...(action === "award" ? { details: { awardedOn } } : {}),
        ...(action === "quote" ? { details: { partyId: quoteParty, quoteDate, ...(quoteValidUntil ? { validUntil: quoteValidUntil } : {}) } } : {}),
      ...(action === "link-project" ? { details: createProject ? { createProjectName: newProjectName.trim() } : { projectId: awardProject } } : {})
      }, key.current);
    },
    onSuccess: async result => {
      if ("id" in result && result.id === id) {
        cache.setQueryData(["construction", scopeKey, collection, "detail", id], result);
      }
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey] });
      setAction(null);
      if ("id" in result && result.id !== id) navigate("/construction/" + collection + "/" + result.id, { replace: true });
    }
  });
  const startAction = (next: ConstructionAction) => {
    if (next === "revise" || next === "correct") {
      navigate("/construction/" + collection + "/" + id + "/edit?action=" + next);
      return;
    }
    key.current = generateKey();
    setReason(""); setInvoiceNumber(""); setInvoiceDate(""); setInvoiceAmount("");
    setAwardProject(""); setNewProjectName(""); setCreateProject(false);
    setAwardedOn(getLocalDateInputValue(new Date(), timeZone));
    setQuoteParty(query.data?.details.customerPartyId ?? "");
    setQuoteDate(getLocalDateInputValue(new Date(), timeZone)); setQuoteValidUntil("");
    setOwnerSearchInput(""); setOwnerSearch(""); setOwnerBatch(""); setOwnerMapping({});
    setAllocations(query.data?.details.allocations?.map(item => ({ ...item, amount: String(item.amount) })) ?? [{ projectId: "", amount: "" }]);
    const handover = collection === "sites" ? (query.data as ConstructionDocument & { handover?: import("../types.ts").ConstructionSite["handover"] } | undefined)?.handover : undefined;
    setHandoverDate(handover?.handedOverOn ?? getLocalDateInputValue(new Date(), timeZone));
    setHandoverScope(handover?.workScope ?? ""); setHandoverRecipient(handover?.recipient ?? "");
    setHandoverUnresolved(handover?.unresolvedItems.join("\n") ?? "");
    setHandoverObligations(handover?.outstandingContractualObligations.join("\n") ?? "");
    setHandoverFiles([]);
    mutation.reset();
    setAction(next);
  };
  const record = query.data;
  const details = record?.details;
  const contractCurrency = useQuery({
    queryKey: ["construction", scopeKey, "certificate-contract-currency", record?.contractId],
    queryFn: ({ signal }) => constructionApi.detail(entityId, "contracts", record!.contractId!, signal),
    enabled: collection === "certificates" && Boolean(record?.contractId) && can("construction.contract.read")
  });
  const resolvedCurrencyCode = details?.currencyCode ?? contractCurrency.data?.details.currencyCode;
  const displayDetails = details && resolvedCurrencyCode ? { ...details, currencyCode: resolvedCurrencyCode } : details;
  const siteHandover = collection === "sites" ? (record as (ConstructionDocument & { handover?: import("../types.ts").ConstructionSite["handover"] }) | undefined)?.handover : undefined;
  const permission = writePermission(collection);
  const canManage = typeof permission === "string" ? can(permission) : canAll(...permission.allOf);
  const canReconcile = canAll("construction.opening.manage", "construction.finance.read", "subledger.opening.manage");
  const canHandoff = can("construction.finance.manage") && (details?.direction === "Customer"
    ? canAll("projects.billing.manage", "invoicing.customer_invoice.create")
    : details?.direction === "Subcontract" && canAll("purchasing.invoice.create_from_po", "invoicing.supplier_invoice.create"));
  const needsReason = action === "cancel" || action === "dispute" || action === "terminate" || action === "correct-handover";
  const errorMessage = mutation.error instanceof ApiError && mutation.error.status === 409
    ? text("messages.conflict") : mutation.error instanceof ApiError && mutation.error.status === 403
      ? text("messages.forbidden") : mutation.error instanceof Error && mutation.error.message === "construction.handover_upload_failed"
        ? text("messages.handoverUploadFailed") : text("messages.saveError");
  const backPath = collection === "sites" ? "/construction" : "/construction/" + collection;
  return (
    <ConstructionFrame title={record?.name ?? text("tasks." + collection)}
      actions={<Button variant="secondary" onPress={() => navigate(backPath)}>{text("actions.back")}</Button>}>
      <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />
      {record && details && <Surface variant="card" padding="normal">
        <div className={styles.stack}>
          <div className={styles.header}><div className={styles.row}><strong><bdi>{record.number}</bdi></strong><ConstructionState state={record.state} /></div>
            {collection === "certificates" && <Button variant="secondary" onPress={() => window.print()}>{text("actions.print")}</Button>}
          </div>
          <dl className={styles.details}>
            {siteHandover && <>
              <div><dt>{text("fields.handoverDate")}</dt><dd><bdi>{formatDate(siteHandover.handedOverOn, { locale: currentIntlLocale() })}</bdi></dd></div>
              <div><dt>{text("fields.handedOverScope")}</dt><dd>{siteHandover.workScope}</dd></div>
              <div><dt>{text("fields.recipient")}</dt><dd>{siteHandover.recipient}</dd></div>
              <div><dt>{text("fields.unresolvedItems")}</dt><dd>{siteHandover.unresolvedItems.length ? siteHandover.unresolvedItems.join("، ") : text("messages.noneRecorded")}</dd></div>
              <div><dt>{text("fields.outstandingObligations")}</dt><dd>{siteHandover.outstandingContractualObligations.length ? siteHandover.outstandingContractualObligations.join("، ") : text("messages.noneRecorded")}</dd></div>
              {siteHandover.commercialRetentionSources?.length ? <div><dt>{text("fields.retentionSources")}</dt><dd><div className={styles.stack}>
                {siteHandover.commercialRetentionSources.map(source => <div key={source.certificateId + "|" + source.currencyCode}>
                  <Link to={"/construction/certificates/" + source.certificateId}>{text("fields.certificate")} <bdi>{source.contractNumber}</bdi></Link>
                  <span> · {text("fields.withheldRetention")} </span><MoneyDisplay value={{ amount: String(source.withheldAmount), currency: source.currencyCode }} />
                  <span> · {text("fields.releasedRetention")} </span><MoneyDisplay value={{ amount: String(source.releasedAmount), currency: source.currencyCode }} />
                  <span> · {text("fields.outstandingRetention")} </span><MoneyDisplay value={{ amount: String(source.outstandingAmount), currency: source.currencyCode }} />
                </div>)}
              </div></dd></div> : null}
              {siteHandover.financialObligationCoverage ? <div><dt>{text("fields.ownerFinancialObligations")}</dt><dd>
                <p>{text("coverage." + siteHandover.financialObligationCoverage)}</p>
                {siteHandover.financialObligations?.length ? <div className={styles.stack}>
                  {siteHandover.financialObligations.map(item => <div key={item.invoiceId}>
                    <bdi>{item.displayNumber}</bdi> · {text(item.direction === "Customer" ? "choices.Receivable" : "choices.Payable")} ·
                    <MoneyDisplay value={{ amount: String(item.openAmount), currency: item.currencyCode }} />
                  </div>)}
                </div> : <span>{text("messages.noOwnerFinancialObligations")}</span>}
              </dd></div> : null}
              <div><dt>{text("fields.handoverDocuments")}</dt><dd>{siteHandover.evidenceFileRefs.length
                ? siteHandover.evidenceFileRefs.map((fileRef, index) => <React.Fragment key={fileRef}>{index > 0 ? " · " : ""}<a href={`/api/v1/construction/legal-entities/${encodeURIComponent(entityId)}/sites/${encodeURIComponent(id)}/handover-evidence/${encodeURIComponent(fileRef)}/download`}>{text("fields.handoverDocument")} {index + 1}</a></React.Fragment>)
                : text("messages.noHandoverDocuments")}</dd></div>
              {siteHandover.correctionReason && <div><dt>{text("fields.correctionReason")}</dt><dd>{siteHandover.correctionReason}</dd></div>}
            </>}
            {record.projectId && <div><dt>{text("fields.project")}</dt><dd><ReferenceLabel kind="projects" id={record.projectId} /></dd></div>}
            {record.siteId && <div><dt>{text("fields.site")}</dt><dd><ReferenceLabel kind="sites" id={record.siteId} /></dd></div>}
            {record.contractId && <div><dt>{text("fields.contract")}</dt><dd><ReferenceLabel kind="contracts" id={record.contractId} /></dd></div>}
            {details.partyId && <div><dt>{text("fields.party")}</dt><dd><ReferenceLabel kind="parties" id={details.partyId} /></dd></div>}
            {details.customerPartyId && <div><dt>{text("fields.party")}</dt><dd><ReferenceLabel kind="parties" id={details.customerPartyId} /></dd></div>}
            {details.workPackageId && <div><dt>{text("fields.workPackage")}</dt><dd><ReferenceLabel kind="work-packages" id={details.workPackageId} /></dd></div>}
            {details.contractLineId && <div><dt>{text("fields.contractLine")}</dt><dd><ReferenceLabel kind="contract-lines" id={details.contractLineId} {...(record.contractId ? { contractId: record.contractId } : {})} /></dd></div>}
            {details.subcontractLineId && <div><dt>{text("fields.subcontractLine")}</dt><dd><ReferenceLabel kind="contract-lines" id={details.subcontractLineId} {...(details.subcontractId ? { contractId: details.subcontractId } : {})} /></dd></div>}
            {details.paymentId && <div><dt>{text("fields.payment")}</dt><dd><ReferenceLabel kind="payments" id={details.paymentId} /></dd></div>}
            {details.sourceName && <div><dt>{text("fields.sourceName")}</dt><dd>{details.sourceName}</dd></div>}
            {details.direction && <div><dt>{text("fields.direction")}</dt><dd>{text("choices." + details.direction)}</dd></div>}
            {details.kind && <div><dt>{text("fields.kind")}</dt><dd>{["Measurement", "Labor", "Equipment", "Material", "Note", "Receipt", "Advance", "ManagedSpend", "Observation"].includes(details.kind) ? text("choices." + details.kind) : "—"}</dd></div>}
            {details.reference && <div><dt>{text("fields.reference")}</dt><dd><bdi>{details.reference}</bdi></dd></div>}
            {details.sourceReference && <div><dt>{text("fields.sourceReference")}</dt><dd><bdi>{details.sourceReference}</bdi></dd></div>}
            {details.externalReference && <div><dt>{text("fields.externalReference")}</dt><dd><bdi>{details.externalReference}</bdi></dd></div>}
            {(["signedOn", "effectiveOn", "occurredOn", "periodStart", "periodEnd"] as const).map(field => details[field] &&
              <div key={field}><dt>{text("fields." + field)}</dt><dd><bdi>{formatDate(details[field], { locale: currentIntlLocale() })}</bdi></dd></div>)}
            {details.quantity != null && <div><dt>{text("fields.quantity")}</dt><dd><bdi>{details.quantity}</bdi></dd></div>}
            {details.amount != null && <div><dt>{text("fields.amount")}</dt><dd><Money value={details.amount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></dd></div>}
            {collection === "funding" && details.unallocatedAmount != null && <div><dt>{text("fields.unallocatedAmount")}</dt>
              <dd><Money value={details.unallocatedAmount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></dd></div>}
            {details.notes && <div><dt>{text("fields.notes")}</dt><dd>{details.notes}</dd></div>}
            {details.evidenceReference && <div><dt>{text("fields.evidence")}</dt><dd>{details.evidenceReference}</dd></div>}
            {details.ownerInvoiceId && <div><dt>{text("fields.ownerInvoice")}</dt><dd>{text("states.Linked")}</dd></div>}
          </dl>
          {collection === "certificates" && record.contractId && can("construction.contract.read") && contractCurrency.isPending &&
            <QueryState loading error={false} retry={() => void contractCurrency.refetch()} />}
          {collection === "certificates" && record.contractId && !can("construction.contract.read") && !details.currencyCode &&
            <p role="note">{text("messages.financialFiguresRestricted")}</p>}
          {collection === "certificates" && record.contractId && can("construction.contract.read") && contractCurrency.isError &&
            <QueryState loading={false} error retry={() => void contractCurrency.refetch()} />}
          <DocumentLines collection={collection} details={displayDetails ?? details} {...(record.contractId ? { contractId: record.contractId } : {})} />
          {collection === "opening-batches" && <OpeningRows details={details} {...(record.contractId ? { contractId: record.contractId } : {})} />}
          {collection === "funding" && details.allocations?.length ? <Table density="compact" aria-label={text("fields.allocations")}>
            <TableHeader><TableRow><TableHead>{text("fields.project")}</TableHead><TableHead>{text("fields.amount")}</TableHead></TableRow></TableHeader>
            <TableBody>{details.allocations.map(item => <TableRow key={item.projectId}>
              <TableCell><ReferenceLabel kind="projects" id={item.projectId} /></TableCell>
              <TableCell><Money value={item.amount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></TableCell>
            </TableRow>)}</TableBody>
          </Table> : null}
          {collection === "funding" && <div className={styles.actions}>
            {[...PAYMENTS_DESTINATIONS, ...EXPENSES_DESTINATIONS].filter(destination =>
              ["payments-overview", "expenses-overview"].includes(destination.id) && isDestinationPermitted(destination, access)
            ).map(destination => <Link key={destination.id} to={destination.path}>
              {text(destination.id === "payments-overview" ? "actions.openPayments" : "actions.openExpenses")}
            </Link>)}
          </div>}
          {collection === "sites" && record.projectId && (record.state === "Draft" || record.state === "Active") && <div className={styles.actions}>
            {can("construction.site.create") && (can("purchasing.po.read") || can("invoicing.supplier_invoice.read") || can("inventory.history.read")) &&
              <Button variant="secondary" onPress={() => { setOwnerSourceId(""); setOwnerSourceProduct(null); setOwnerSourceDialogOpen(true); }}>
                {text("actions.linkOwnerSource")}
              </Button>}
            {can("construction.finance.manage") && <Button variant="secondary" onPress={() => navigate(`/construction/sites/${encodeURIComponent(record.id)}/cash-purchase`)}>{text("actions.recordCashPurchase")}</Button>}
            {can("construction.site.create") && EXPENSES_DESTINATIONS.filter(destination => destination.id === "expenses-self-service" && isDestinationPermitted(destination, access)).map(destination => {
              const expenseParams = new URLSearchParams({ action: "new-expense", projectId: record.projectId!, constructionSiteId: record.id, constructionContext: record.name });
              return <Link key={destination.id} to={destination.path + "?" + expenseParams.toString()}>{text("actions.recordSiteExpense")}</Link>;
            })}
            {can("construction.site.create") && EXPENSES_DESTINATIONS.filter(destination => destination.id === "expenses-advances" && isDestinationPermitted(destination, access)).map(destination => {
              const advanceParams = new URLSearchParams({ constructionSiteId: record.id, constructionContext: record.name });
              return <Link key={destination.id} to={destination.path + "?" + advanceParams.toString()}>{text("actions.requestSiteAdvance")}</Link>;
            })}
            {canAll("construction.funding.manage", "construction.finance.manage") && <Link
              to={"/construction/funding/new?" + new URLSearchParams({ projectId: record.projectId, siteId: record.id }).toString()}>
              {text("actions.recordSiteFunding")}
            </Link>}
            {PAYMENTS_DESTINATIONS.filter(destination => ["payments-incoming", "payments-outgoing"].includes(destination.id) && isDestinationPermitted(destination, access)).map(destination => {
              const paymentParams = new URLSearchParams({ constructionSiteId: record.id, constructionProjectId: record.projectId! });
              return <Link key={destination.id} to={destination.path + "?" + paymentParams.toString()}>
                {text(destination.id === "payments-incoming" ? "actions.collectForSite" : "actions.payForSite")}
              </Link>;
            })}
          </div>}
          {collection === "sites" && record.projectId && <section className={styles.stack} aria-label={text("fields.siteOperations")}>
            <h2>{text("fields.siteOperations")}</h2>
            <div className={styles.actions}>
              {can("purchasing.po.create") && <Link to={`/purchasing/orders?tab=orders&projectId=${encodeURIComponent(record.projectId)}&siteId=${encodeURIComponent(record.id)}`} style={{ display: "inline-flex", alignItems: "center", minHeight: "2.5rem", padding: "0.5rem 0.875rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)", color: "var(--color-content-primary)", textDecoration: "none" }}>{text("actions.newPurchaseOrder")}</Link>}
              {can("inventory.receipt.confirm") && <Link to={`/inventory?operation=receipt&projectId=${encodeURIComponent(record.projectId)}&siteId=${encodeURIComponent(record.id)}`} style={{ display: "inline-flex", alignItems: "center", minHeight: "2.5rem", padding: "0.5rem 0.875rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)", color: "var(--color-content-primary)", textDecoration: "none" }}>{text("actions.receiveSiteMaterial")}</Link>}
              {can("inventory.issue.confirm") && <Link to={`/inventory?operation=issue&projectId=${encodeURIComponent(record.projectId)}&siteId=${encodeURIComponent(record.id)}`} style={{ display: "inline-flex", alignItems: "center", minHeight: "2.5rem", padding: "0.5rem 0.875rem", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)", background: "var(--color-surface-card)", color: "var(--color-content-primary)", textDecoration: "none" }}>{text("actions.issueSiteMaterial")}</Link>}
            </div>
          </section>}
          {collection === "sites" && <section className={styles.stack} aria-label={text("fields.siteAdvances")}>
            <h2>{text("fields.siteAdvances")}</h2>
            <QueryState loading={siteAdvanceLinks.isPending} error={siteAdvanceLinks.isError} retry={() => void siteAdvanceLinks.refetch()} />
            {siteAdvanceLinks.data?.length ? <Table density="compact" aria-label={text("fields.siteAdvances")}>
              <TableHeader><TableRow><TableHead>{text("fields.purpose")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.issuedAmount")}</TableHead><TableHead>{text("fields.appliedAmount")}</TableHead><TableHead>{text("fields.returnedAmount")}</TableHead><TableHead>{text("fields.state")}</TableHead></TableRow></TableHeader>
              <TableBody>{siteAdvanceLinks.data.map(item => <TableRow key={item.id}>
                <TableCell>{item.purpose}</TableCell><TableCell><Money value={item.amount} currency={item.currencyCode} /></TableCell>
                <TableCell><Money value={item.issuedAmount} currency={item.currencyCode} /></TableCell><TableCell><Money value={item.appliedAmount} currency={item.currencyCode} /></TableCell>
                <TableCell><Money value={item.returnedAmount} currency={item.currencyCode} /></TableCell><TableCell><ConstructionState state={item.state} /></TableCell>
              </TableRow>)}</TableBody>
            </Table> : siteAdvanceLinks.isSuccess ? <p>{text("messages.noSiteAdvances")}</p> : null}
          </section>}
          {collection === "sites" && <section className={styles.stack} aria-label={text("fields.ownerSources")}>
            <h2>{text("fields.ownerSources")}</h2>
            <QueryState loading={siteOwnerSourceLinks.isPending} error={siteOwnerSourceLinks.isError} retry={() => void siteOwnerSourceLinks.refetch()} />
            {siteOwnerSourceLinks.data?.length ? <Table density="compact" aria-label={text("fields.ownerSources")}>
              <TableHeader><TableRow><TableHead>{text("fields.sourceType")}</TableHead><TableHead>{text("fields.sourceRecord")}</TableHead><TableHead>{text("fields.contract")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("fields.linkedAt")}</TableHead></TableRow></TableHeader>
              <TableBody>{siteOwnerSourceLinks.data.map(item => <TableRow key={item.id}>
                <TableCell>{text(item.sourceType === "purchase-order" ? "choices.PurchaseOrder" : item.sourceType === "supplier-invoice" ? "choices.SupplierInvoice" : item.sourceType === "expense" ? "choices.Expense" : "choices.InventoryOperation")}</TableCell>
                <TableCell>{item.displayName}</TableCell><TableCell>{item.contractId ? <ReferenceLabel kind="contracts" id={item.contractId} /> : "—"}</TableCell><TableCell><ConstructionState state={item.state} /></TableCell>
                <TableCell><bdi>{formatDate(item.linkedAt, { locale: currentIntlLocale() })}</bdi></TableCell>
              </TableRow>)}</TableBody>
            </Table> : siteOwnerSourceLinks.isSuccess ? <p>{text("messages.noOwnerSources")}</p> : null}
          </section>}
          {collection === "sites" && <section className={styles.stack} aria-label={text("fields.siteExpenses")}>
            <h2>{text("fields.siteExpenses")}</h2>
            <QueryState loading={siteExpenseLinks.isPending} error={siteExpenseLinks.isError} retry={() => void siteExpenseLinks.refetch()} />
            {siteExpenseLinks.data?.length ? <Table density="compact" aria-label={text("fields.siteExpenses")}>
              <TableHeader><TableRow><TableHead>{text("fields.merchant")}</TableHead><TableHead>{text("fields.occurredOn")}</TableHead><TableHead>{text("fields.amount")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("actions.correctExpenseLink")}</TableHead></TableRow></TableHeader>
              <TableBody>{siteExpenseLinks.data.map(item => <TableRow key={item.id}>
                <TableCell>{item.merchantName}</TableCell><TableCell><bdi>{formatDate(item.expenseDate, { locale: currentIntlLocale() })}</bdi></TableCell>
                <TableCell><Money value={item.amount} currency={item.currencyCode} /></TableCell>
                <TableCell><ConstructionState state={item.expenseState} />{item.associationState && item.associationState !== "Current" ? <p className={styles.notice}>{text("messages.expenseProjectChanged")}</p> : null}</TableCell>
                <TableCell>{item.associationState && item.associationState !== "Current" && item.currentProjectId && can("construction.site.create") ?
                  <Button variant="secondary" size="compact" onPress={() => { setExpenseCorrection(item); setTargetExpenseSiteId(""); }}>{text("actions.correctExpenseLink")}</Button> : null}</TableCell>
              </TableRow>)}</TableBody>
            </Table> : siteExpenseLinks.isSuccess ? <p>{text("messages.noSiteExpenses")}</p> : null}
          </section>}
          {collection === "certificates" && <div className={styles.stack}>
            <dl className={styles.details}>{(["grossAmount", "adjustmentTotal", "netAmount"] as const).map(field =>
              <div key={field}><dt>{text("fields." + field)}</dt><dd><Money value={displayDetails?.[field]} {...(displayDetails?.currencyCode ? { currency: displayDetails.currencyCode } : {})} /></dd></div>)}</dl>
            {details.adjustments?.length ? <dl className={styles.details}>{details.adjustments.map((item, index) =>
              <div key={item.kind + index}><dt>{text("choices." + item.kind)}</dt>
                <dd><Money value={item.amount} {...(details.currencyCode ? { currency: details.currencyCode } : {})} /></dd></div>)}</dl> : null}
            <p className={styles.notice}>{text("messages.commercialOnly")}</p>
          </div>}
          <div className={styles.actions}>{availableActions(collection, record.state)
            .filter(item => item === "reconcile-owner" ? canReconcile : canManage)
            .filter(item => item !== "handoff" || (canHandoff && details.handoffState === "Ready"))
            .filter(item => item !== "correct-handover" || Boolean(siteHandover))
            .filter(item => item !== "link-project" || !record.projectId)
            .filter(item => item !== "quote" || (can("sales.quotation.create") && !details.quotationId))
            .filter(item => !(collection === "certificates" && (item === "revise" || item === "correct") &&
              (details.adjustments?.length || !details.lines?.length) && !can("construction.finance.manage")))
            .map(item => <Button key={item} variant={item === "cancel" ? "outline" : "secondary"} onPress={() => startAction(item)}>{text("actions." + actionLabels[item])}</Button>)}</div>
        </div>
      </Surface>}
      <Dialog isOpen={action !== null} onClose={() => setAction(null)} title={translate("actions." + (action ? actionLabels[action] : "save"))} size="medium">
        <form className={styles.stack} onSubmit={event => { event.preventDefault(); mutation.mutate(); }}>
          <p>{text(action === "handoff" ? "messages.handoff" : "messages.confirm")}</p>
          {action === "award" && <TextField label={text("fields.awardedOn")} type="date" value={awardedOn} onChange={setAwardedOn} isRequired />}
          {collection === "sites" && (action === "complete" || action === "correct-handover") && <div className={styles.stack}>
            {action === "correct-handover" && <p>{text("messages.correction")}</p>}
            <TextField label={text("fields.handoverDate")} type="date" value={handoverDate} onChange={setHandoverDate} isRequired />
            <TextArea label={text("fields.handedOverScope")} value={handoverScope} onChange={setHandoverScope} isRequired />
            <TextField label={text("fields.recipient")} value={handoverRecipient} onChange={setHandoverRecipient} isRequired />
            <TextArea label={text("fields.unresolvedItems")} description={text("messages.oneItemPerLine")} value={handoverUnresolved} onChange={setHandoverUnresolved} />
            <TextArea label={text("fields.outstandingObligations")} description={text("messages.oneItemPerLine")} value={handoverObligations} onChange={setHandoverObligations} />
            <FileInput label={text("fields.handoverDocuments")} description={text("messages.handoverEvidenceOptional")} accept=".pdf,.png,.jpg,.jpeg,.txt" maxSizeBytes={25 * 1024 * 1024} multiple files={handoverFiles} onFilesChange={setHandoverFiles} />
          </div>}
          {action === "quote" && <div className={styles.stack}>
            <ReferencePicker kind="parties" role="Customer" label={text("fields.party")} value={quoteParty} onChange={setQuoteParty} required />
            <TextField label={text("fields.quoteDate")} type="date" value={quoteDate} onChange={setQuoteDate} isRequired />
            <TextField label={text("fields.validUntil")} type="date" value={quoteValidUntil} onChange={setQuoteValidUntil} />
          </div>}
          {action === "link-project" && !record?.projectId && <div className={styles.stack}>
            {createProject
              ? <TextField label={text("fields.projectName")} value={newProjectName} onChange={setNewProjectName} isRequired />
              : <ReferencePicker kind="projects" label={text("fields.project")} value={awardProject} onChange={setAwardProject} required />}
            {can("projects.create") && <Button variant="secondary" onPress={() => setCreateProject(!createProject)}>
              {text(createProject ? "actions.selectProject" : "actions.createProject")}
            </Button>}
          </div>}
          {action === "handoff" && <>
            {details?.direction === "Subcontract" && <>
              <TextField label={text("fields.supplierInvoiceNumber")} value={invoiceNumber} onChange={setInvoiceNumber} isRequired />
              <TextField label={text("fields.supplierInvoiceDate")} type="date" value={invoiceDate} onChange={setInvoiceDate} isRequired />
            </>}
            <DecimalField label={text("fields.handoffAmount")} value={invoiceAmount} onChange={setInvoiceAmount} />
          </>}
          {action === "allocate" && <div className={styles.stack}>
            {allocations.map((item, index) => <div className={styles.line} key={index}>
              <div className={styles.grid}>
                <ReferencePicker kind="projects" label={text("fields.project")} value={item.projectId} required
                  onChange={projectId => setAllocations(previous => previous.map((a, i) => i === index ? { ...a, projectId } : a))} />
                <DecimalField label={text("fields.amount")} value={item.amount} required
                  onChange={amount => setAllocations(previous => previous.map((a, i) => i === index ? { ...a, amount } : a))} />
              </div>
              <Button variant="ghost" onPress={() => setAllocations(previous => previous.filter((_, i) => i !== index))}>{text("actions.remove")}</Button>
            </div>)}
            <Button variant="secondary" onPress={() => setAllocations(previous => [...previous, { projectId: "", amount: "" }])}>{text("actions.addLine")}</Button>
          </div>}
          {action === "reconcile-owner" && <div className={styles.stack}>
            <p>{text("messages.reconcileOwner")}</p>
            <div className={styles.toolbar}>
              <TextField label={text("actions.search")} value={ownerSearchInput} onChange={setOwnerSearchInput} />
              <Button variant="secondary" onPress={() => setOwnerSearch(ownerSearchInput.trim())}>{text("actions.search")}</Button>
            </div>
            <Select label={text("fields.ownerBatch")} selectedKey={ownerBatch || null} isRequired
              options={(ownerBatches.data ?? []).map(batch => ({ id: batch.id, label: batch.batchIdentity }))}
              onSelectionChange={key => { setOwnerBatch(key == null ? "" : String(key)); setOwnerMapping({}); }} />
            {(ownerBatches.isError || ownerDetail.isError) && <p role="alert">{text("messages.loadError")}</p>}
            {ownerDetail.data && (details?.rows ?? []).filter(row => ["Receivable", "Payable"].includes(row.kind)).map(row => <Select key={row.rowKey}
              label={text("fields.rowKey") + " · " + row.rowKey} selectedKey={ownerMapping[row.rowKey] || null}
              options={ownerDetail.data!.rows.map(owner => ({
                id: owner.rowKey, label: [owner.rowKey, owner.sourceReference, owner.amount, owner.currency].filter(Boolean).join(" · ")
              }))}
              onSelectionChange={key => setOwnerMapping(previous => ({ ...previous, [row.rowKey]: key == null ? "" : String(key) }))} />)}
          </div>}
          {needsReason && <TextArea label={text("fields.reason")} isRequired value={reason} onChange={setReason} />}
          {mutation.isError && <p role="alert">{errorMessage}</p>}
          <div className={styles.actions}>
            <Button variant="secondary" onPress={() => setAction(null)}>{text("actions.cancel")}</Button>
            <Button type="submit" isLoading={mutation.isPending} isDisabled={(needsReason && !reason.trim()) ||
              (collection === "sites" && (action === "complete" || action === "correct-handover") && (!handoverDate || !handoverScope.trim() || !handoverRecipient.trim())) ||
              (action === "link-project" && !record?.projectId && !(createProject ? newProjectName.trim() : awardProject)) ||
              (action === "award" && !awardedOn) ||
              (action === "quote" && (!quoteParty || !quoteDate || Boolean(quoteValidUntil && quoteValidUntil < quoteDate))) ||
              (action === "reconcile-owner" && (!ownerBatch || !(details?.rows ?? []).some(row => ["Receivable", "Payable"].includes(row.kind)) ||
                (details?.rows ?? []).some(row => ["Receivable", "Payable"].includes(row.kind) && !ownerMapping[row.rowKey]) ||
                new Set(Object.values(ownerMapping).filter(Boolean)).size !== Object.values(ownerMapping).filter(Boolean).length)) ||
              (action === "allocate" && (!allocations.length || allocations.some(item => !item.projectId || !isNonnegativeDecimal(item.amount)))) ||
              (action === "handoff" && Boolean(invoiceAmount) && !isNonnegativeDecimal(invoiceAmount))}>{text("actions." + (action ? actionLabels[action] : actionLabels.revise))}</Button>
          </div>
        </form>
      </Dialog>
      <Dialog isOpen={expenseCorrection !== null} onClose={() => setExpenseCorrection(null)} title={text("actions.correctExpenseLink")} description={text("messages.expenseCorrectionHelp")} size="medium"
        footer={<><Button variant="secondary" onPress={() => setExpenseCorrection(null)}>{text("actions.cancel")}</Button><Button variant="primary" isDisabled={!targetExpenseSiteId || expenseCorrectionReason.trim().length < 5 || correctExpenseLinkMutation.isPending} onPress={() => correctExpenseLinkMutation.mutate()}>{text("actions.save")}</Button></>}>
        <div className={styles.stack}>
          <ReferencePicker kind="sites" label={text("fields.targetSite") as string} value={targetExpenseSiteId} onChange={setTargetExpenseSiteId} {...(expenseCorrection?.currentProjectId ? { projectId: expenseCorrection.currentProjectId } : {})} required />
          <TextArea label={text("fields.correctionReason")} value={expenseCorrectionReason} onChange={setExpenseCorrectionReason} isRequired />
          {correctExpenseLinkMutation.isError ? <p role="alert">{text("messages.expenseCorrectionFailed")}</p> : null}
        </div>
      </Dialog>
      <Dialog isOpen={ownerSourceDialogOpen} onClose={() => { setOwnerSourceDialogOpen(false); setOwnerSourceId(""); setOwnerSourceProduct(null); setOwnerSourceContractId(""); }}
        title={text("actions.linkOwnerSource")} description={text("messages.ownerSourceHelp")} size="medium"
        footer={<><Button variant="secondary" onPress={() => { setOwnerSourceDialogOpen(false); setOwnerSourceContractId(""); }} isDisabled={linkOwnerSourceMutation.isPending}>{text("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={!ownerSourceId || linkOwnerSourceMutation.isPending} onPress={() => linkOwnerSourceMutation.mutate()}>
            {linkOwnerSourceMutation.isPending ? text("actions.save") : text("actions.linkOwnerSource")}</Button></>}>
        <div className={styles.stack}>
          <Select label={text("fields.sourceType")} selectedKey={ownerSourceKind} onSelectionChange={key => {
            setOwnerSourceKind(String(key) as "expense" | "purchase-order" | "supplier-invoice" | "inventory-operation"); setOwnerSourceId(""); setOwnerSourceProduct(null);
          }} options={[
            ...(can("expenses.read") || can("expenses.audit.read") ? [{ id: "expense", label: text("choices.Expense") }] : []),
            ...(can("purchasing.po.read") ? [{ id: "purchase-order", label: text("choices.PurchaseOrder") }] : []),
            ...(can("invoicing.supplier_invoice.read") ? [{ id: "supplier-invoice", label: text("choices.SupplierInvoice") }] : []),
            ...(can("inventory.history.read") ? [{ id: "inventory-operation", label: text("choices.InventoryOperation") }] : [])
          ]} />
          {ownerSourceKind === "purchase-order" && record?.projectId ? <ReferencePicker kind="purchase-orders" label={text("fields.sourceRecord")} value={ownerSourceId}
            onChange={setOwnerSourceId} projectId={record.projectId} required /> : null}
          {ownerSourceKind === "expense" && record?.projectId ? <ReferencePicker kind="project-owner-sources" sourceModule="expenses" label={text("fields.sourceRecord")} value={ownerSourceId}
            onChange={setOwnerSourceId} projectId={record.projectId} required /> : null}
          {ownerSourceKind === "supplier-invoice" && record?.projectId ? <ReferencePicker kind="supplier-invoices" label={text("fields.sourceRecord")} value={ownerSourceId}
            onChange={setOwnerSourceId} projectId={record.projectId} required /> : null}
          {ownerSourceKind === "inventory-operation" && record?.projectId ? <>
            <ProductPicker label={text("fields.materialProduct")} value={ownerSourceProduct?.variantId} onChange={selection => {
              setOwnerSourceProduct(selection); setOwnerSourceId("");
            }} isRequired />
            <ReferencePicker kind="inventory-operations" label={text("fields.sourceRecord")} value={ownerSourceId} onChange={setOwnerSourceId}
              projectId={record.projectId} {...(ownerSourceProduct ? { productVariantId: ownerSourceProduct.variantId } : {})} required />
          </> : null}
          {record?.projectId && can("construction.contract.read") ? <ReferencePicker kind="contracts" label={text("fields.contract")} value={ownerSourceContractId}
            onChange={setOwnerSourceContractId} projectId={record.projectId} /> : null}
          {linkOwnerSourceMutation.isError ? <p role="alert" className={styles.notice}>{text("messages.ownerSourceLinkFailed")}</p> : null}
        </div>
      </Dialog>
    </ConstructionFrame>
  );
}
