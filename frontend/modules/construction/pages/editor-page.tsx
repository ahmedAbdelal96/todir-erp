import React, { useEffect, useRef, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, generateKey } from "../../../core/api/http-client.ts";
import { Button } from "../../../components/primitives/button.tsx";
import { Checkbox } from "../../../components/primitives/checkbox.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { formatDate } from "../../../components/formatting/date-formatter.ts";
import { getLocalDateInputValue } from "../../../components/formatting/date-formatter.ts";
import { ReferencePicker, type ReferenceKind } from "../components/reference-picker.tsx";
import { DecimalField } from "../components/decimal-field.tsx";
import { ConstructionFrame, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { constructionApi } from "../services/construction-api.ts";
import { availableActions } from "../lifecycle.ts";
import { isNonnegativeDecimal } from "../boq-import.ts";
import { currentIntlLocale } from "../../../core/i18n/i18n.ts";
import { ConstructionImportDialog } from "../components/import-dialog.tsx";
import type { CertificateLine, ConstructionCollection, ConstructionCommand, ConstructionDetails, ConstructionDocument, ContractLine, EstimateLine } from "../types.ts";
import styles from "../construction.module.css";

type Line = Partial<EstimateLine & ContractLine & CertificateLine> & { inputKind?: "quantity" | "amount" };
type LineField = "quantity" | "materialRate" | "laborRate" | "equipmentRate" | "subcontractRate" | "overheadRate" | "sellingRate" | "fixedAmount" | "marginPercent" | "markupPercent" | "rate" | "feePercent" | "requestedQuantity" | "acceptedQuantity" | "requestedAmount" | "acceptedAmount";
const decimalFields: readonly LineField[] = ["quantity", "materialRate", "laborRate", "equipmentRate", "subcontractRate", "overheadRate", "sellingRate", "fixedAmount", "marginPercent", "markupPercent", "rate", "feePercent", "requestedQuantity", "acceptedQuantity", "requestedAmount", "acceptedAmount"];
const bases = ["UnitRate", "Fixed", "Milestone", "TimeRate", "EligibleCostPlus", "FeeOnly"] as const;
const responsibilities = ["Company", "Counterparty", "Shared", "NotApplicable"] as const;

function emptyLine(collection: ConstructionCollection): Line {
  return collection === "certificates" ? { contractLineId: "", mode: "Current", inputKind: "quantity" }
    : { description: "", basis: "UnitRate", materialResponsibility: "NotApplicable" };
}

function Choice({ label, value, values, onChange, prefix = "choices" }: { label: string; value: string; values: readonly string[]; onChange: (value: string) => void; prefix?: string }) {
  const text = useConstructionText();
  const options = values.map(id => {
    const key = [prefix, id].join(".");
    return { id, label: text(key) };
  });
  return <Select label={label} options={options} selectedKey={value || null} isRequired
    onSelectionChange={key => onChange(key == null ? "" : String(key))} />;
}

function initialDetails(collection: ConstructionCollection, currency: string, today: string): ConstructionDetails {
  switch (collection) {
    case "estimates": return { currencyCode: currency, lines: [emptyLine(collection) as EstimateLine] };
    case "contracts": return { currencyCode: currency, direction: "Customer", effectiveOn: today, lines: [emptyLine(collection) as ContractLine] };
    case "certificates": return { periodStart: today, periodEnd: today, lines: [emptyLine(collection) as CertificateLine], adjustments: [] };
    case "activities": return { kind: "Measurement", occurredOn: today };
    case "work-packages": return { assignment: "Self" };
    case "funding": return { kind: "Receipt", occurredOn: today, currencyCode: currency };
    case "opening-batches": return { sourceName: "", rows: [{ rowKey: "", kind: "ContractLine" }] };
    case "sites": return {};
  }
}

function pick(object: object, keys: readonly string[]): Record<string, unknown> {
  return Object.fromEntries(Object.entries(object).filter(([key, value]) => keys.includes(key) && value !== "" && value != null));
}

function commandDetails(collection: ConstructionCollection, details: ConstructionDetails): ConstructionDetails {
  const fields: Record<ConstructionCollection, readonly string[]> = {
    sites: [], estimates: ["currencyCode", "quotationId", "customerPartyId"], contracts: ["direction", "partyId", "currencyCode", "reference", "signedOn", "effectiveOn", "sourceEstimateId"],
    "work-packages": ["contractLineId", "assignment", "subcontractId", "subcontractLineId", "quantity"],
    activities: ["workPackageId", "kind", "occurredOn", "quantity", "unitId", "sourceReference", "notes", "evidenceReference"],
    certificates: ["periodStart", "periodEnd", "evidenceReference", "externalReference"],
    funding: ["kind", "paymentId", "amount", "currencyCode", "occurredOn", "reference", "notes", "projectCostFactId"],
    "opening-batches": ["sourceName"]
  };
  const result = pick(details, fields[collection]);
  if (details.lines && (collection === "estimates" || collection === "contracts" || collection === "certificates")) {
    const keys = collection === "estimates"
      ? ["id", "section", "description", "basis", "unitId", "quantity", "materialRate", "laborRate", "equipmentRate", "subcontractRate", "overheadRate", "sellingRate", "fixedAmount", "marginPercent", "markupPercent"]
      : collection === "contracts"
        ? ["id", "description", "basis", "unitId", "quantity", "rate", "fixedAmount", "feePercent", "materialResponsibility", "purchaseOrderId", "purchaseOrderLineId"]
        : ["contractLineId", "mode", "requestedQuantity", "acceptedQuantity", "requestedAmount", "acceptedAmount", "eligibleFundingIds"];
    result.lines = details.lines.map(line => pick(line, keys));
  }
  if (collection === "certificates") result.adjustments = details.adjustments ?? [];
  if (collection === "opening-batches") result.rows = details.rows ?? [];
  return result as ConstructionDetails;
}

function validate(collection: ConstructionCollection, name: string, projectId: string, siteId: string, contractId: string, details: ConstructionDetails, siteCode: string): boolean {
  if (!name.trim() || (!["opening-batches", "estimates"].includes(collection) && !projectId)) return false;
  if (collection === "estimates" && !details.customerPartyId) return false;
  if (collection === "sites" && !siteCode.trim()) return false;
  if ((collection === "work-packages" || collection === "activities") && !siteId) return false;
  if ((collection === "work-packages" || collection === "certificates") && !contractId) return false;
  if (collection === "contracts" && (!details.partyId || !details.effectiveOn || !details.currencyCode)) return false;
  if (collection === "work-packages" && (!details.contractLineId || (details.assignment === "Subcontract" && (!details.subcontractId || !details.subcontractLineId)))) return false;
  if (collection === "activities" && (!details.occurredOn ||
    (!details.workPackageId && !["Measurement", "Note"].includes(details.kind ?? "")))) return false;
  if (collection === "funding" && (!details.amount || !details.currencyCode || !details.occurredOn || ((details.kind === "Receipt" || details.kind === "Advance") && !details.paymentId))) return false;
  if (collection === "opening-batches" && (!details.sourceName || !details.rows?.length || details.rows.some(row => !row.rowKey))) return false;
  if (collection === "opening-batches" && details.rows?.some(row =>
    (!contractId && row.kind !== "ManagedSpend") ||
    (! ["ManagedSpend", "AdvanceReference"].includes(row.kind) && !row.contractLineId) ||
    (["Receivable", "Payable", "AdvanceReference"].includes(row.kind) && (!row.amount || !row.currencyCode || !row.reference)))) return false;
  if ((collection === "estimates" || collection === "contracts") && (!details.lines?.length || details.lines.some(line => !("description" in line) || !line.description))) return false;
  if (collection === "certificates") {
    const releaseOnly = !details.lines?.length && details.adjustments?.some(item => item.kind === "RetentionRelease" && /[1-9]/.test(item.amount));
    if (!details.periodStart || !details.periodEnd || (!details.lines?.length && !releaseOnly) ||
      details.lines?.some(line => !("contractLineId" in line) || !line.contractLineId)) return false;
  }
  if (details.lines?.some(line => decimalFields.some(field => {
    const value = (line as Line)[field];
    return value != null && value !== "" && !isNonnegativeDecimal(value);
  }))) return false;
  return [details.quantity, details.amount, ...(details.adjustments ?? []).map(item => item.amount), ...(details.rows ?? []).flatMap(row => [row.quantity, row.amount])]
    .every(value => value == null || value === "" || isNonnegativeDecimal(value));
}

function importedValues(values: Record<string, string | null>): Record<string, string> {
  return Object.fromEntries(Object.entries(values).filter((entry): entry is [string, string] => entry[1] != null && entry[1] !== ""));
}

export function ConstructionEditorPage({ collection }: { collection: ConstructionCollection }) {
  const { id } = useParams();
  const [params] = useSearchParams();
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const action = params.get("action") === "correct" ? "correct" : "revise";
  const query = useQuery({
    queryKey: ["construction", scopeKey, collection, "detail", id],
    queryFn: ({ signal }) => constructionApi.detail(entityId, collection, id!, signal),
    enabled: Boolean(id && entityId)
  });
  if (id && (query.isPending || query.isError)) return <ConstructionFrame title={text("tasks." + collection)}>
    <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />
  </ConstructionFrame>;
  if (id && query.data && !availableActions(collection, query.data.state).includes(action)) {
    return <ConstructionFrame title={text("tasks." + collection)}><p role="alert">{text("messages.conflict")}</p></ConstructionFrame>;
  }
  return <EditorForm key={[scopeKey, collection, id ?? "new", action].join("|")} collection={collection}
    {...(id && query.data ? { record: query.data, action } : {})}
    {...(!id && params.get("projectId") ? { initialProjectId: params.get("projectId")! } : {})}
    {...(!id && params.get("siteId") ? { initialSiteId: params.get("siteId")! } : {})} />;
}

function EditorForm({ collection, record, action, initialProjectId, initialSiteId }: { collection: ConstructionCollection; record?: ConstructionDocument; action?: "revise" | "correct"; initialProjectId?: string; initialSiteId?: string }) {
  const { entityId, scopeKey, currency, timeZone, can } = useConstructionScope();
  const canFinance = can("construction.finance.manage");
  const text = useConstructionText();
  const translate = text;
  const navigate = useNavigate();
  const cache = useQueryClient();
  const today = getLocalDateInputValue(new Date(), timeZone);
  const [name, setName] = useState(record?.name ?? "");
  const [siteCode, setSiteCode] = useState("");
  const [projectId, setProjectId] = useState(record?.projectId ?? initialProjectId ?? "");
  const [siteId, setSiteId] = useState(record?.siteId ?? initialSiteId ?? "");
  const [contractId, setContractId] = useState(record?.contractId ?? "");
  const [details, setDetails] = useState<ConstructionDetails>(record?.details ?? initialDetails(collection, currency, today));
  const partyRole = details.direction === "Subcontract" ? "Supplier" : "Customer";
  const [reason, setReason] = useState("");
  const [pasteOpen, setPasteOpen] = useState(false);
  const [openingPasteOpen, setOpeningPasteOpen] = useState(false);
  const [releaseOnly, setReleaseOnly] = useState(collection === "certificates" && Boolean(record) && !record?.details.lines?.length);
  const [invalid, setInvalid] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const intent = useRef<{ signature: string; key: string } | null>(null);
  const [dirty, setDirty] = useState(false);
  useEffect(() => {
    const beforeUnload = (event: BeforeUnloadEvent) => { if (dirty) { event.preventDefault(); event.returnValue = ""; } };
    window.addEventListener("beforeunload", beforeUnload);
    return () => window.removeEventListener("beforeunload", beforeUnload);
  }, [dirty]);
  const change = <K extends keyof ConstructionDetails>(field: K, value: ConstructionDetails[K]) => {
    setDirty(true);
    setDetails(previous => ({ ...previous, [field]: value }));
  };
  const lines = (details.lines ?? []) as Line[];
  const activeContractQuery = useQuery({
    queryKey: ["construction", scopeKey, "certificate-contract", contractId],
    queryFn: ({ signal }) => constructionApi.detail(entityId, "contracts", contractId, signal),
    enabled: collection === "certificates" && Boolean(contractId)
  });
  const workPackageContractQuery = useQuery({
    queryKey: ["construction", scopeKey, "work-package-contract", contractId],
    queryFn: ({ signal }) => constructionApi.detail(entityId, "contracts", contractId, signal),
    enabled: collection === "work-packages" && Boolean(contractId)
  });
  const workPackageAssignmentsQuery = useQuery({
    queryKey: ["construction", scopeKey, "work-package-assignments", projectId, contractId],
    queryFn: ({ signal }) => constructionApi.list(entityId, "work-packages", { projectId, contractId, page: 1, pageSize: 100 }, signal),
    enabled: collection === "work-packages" && Boolean(projectId && contractId)
  });
  const assignedContractLine = workPackageContractQuery.data?.details.lines?.find(item =>
    "id" in item && item.id === details.contractLineId);
  const assignedQuantity = (workPackageAssignmentsQuery.data?.items ?? [])
    .filter(item => item.id !== record?.id && item.details.contractLineId === details.contractLineId)
    .reduce((total, item) => total + Number(item.details.quantity ?? 0), 0);
  const proposedQuantity = Number(details.quantity ?? 0);
  const contractLineLimit = assignedContractLine && "quantity" in assignedContractLine
    ? Number(assignedContractLine.quantity ?? 0) : 0;
  const exceedsWorkPackageCapacity = contractLineLimit > 0 && assignedQuantity + proposedQuantity > contractLineLimit;
  const hasFeeBasis = lines.some(line => {
    const contractLine = activeContractQuery.data?.details.lines?.find(item => "id" in item && item.id === line.contractLineId);
    return Boolean(contractLine && "basis" in contractLine &&
      (contractLine.basis === "FeeOnly" || contractLine.basis === "EligibleCostPlus"));
  });
  const feeSourcesQuery = useQuery({
    queryKey: ["construction", scopeKey, "fee-basis-sources", projectId, contractId],
    queryFn: ({ signal }) => constructionApi.list(entityId, "funding", { projectId, contractId, page: 1, pageSize: 100 }, signal),
    enabled: collection === "certificates" && canFinance && can("construction.funding.read") && Boolean(projectId && contractId && hasFeeBasis)
  });
  const certifiedCertificatesQuery = useQuery({
    queryKey: ["construction", scopeKey, "fee-basis-claims", projectId, contractId],
    queryFn: ({ signal }) => constructionApi.list(entityId, "certificates", { projectId, contractId, page: 1, pageSize: 100 }, signal),
    enabled: collection === "certificates" && canFinance && can("construction.certificate.read") && Boolean(projectId && contractId && hasFeeBasis)
  });
  const effectiveDetails = releaseOnly && collection === "certificates" ? { ...details, lines: [] } : details;
  const setLines = (next: Line[]) => change("lines", next as ConstructionDetails["lines"]);
  const updateLine = (index: number, patch: Partial<Line>) => setLines(lines.map((line, i) => i === index ? { ...line, ...patch } : line));
  const setHeaderProject = (value: string) => {
    setDirty(true); setProjectId(value); setSiteId(""); setContractId("");
    change("contractLineId", "");
  };
  const setHeaderContract = (value: string) => {
    setDirty(true); setContractId(value); change("contractLineId", "");
    if (collection === "certificates") setLines([emptyLine(collection)]);
    if (collection === "opening-batches") change("rows", (details.rows ?? []).map(row => ({ ...row, contractLineId: "" })));
  };
  const mutation = useMutation({
    mutationFn: async (body: ConstructionCommand | { projectId: string; siteCode: string; displayName: string }) => {
      const payload = record ? { version: record.version, ...(reason.trim() ? { reason: reason.trim() } : {}), details: commandDetails(collection, effectiveDetails) } : body;
      const signature = JSON.stringify(payload);
      if (uncertain && intent.current?.signature !== signature) throw new Error("unconfirmed");
      if (!intent.current || intent.current.signature !== signature) intent.current = { signature, key: generateKey() };
      if (record && action) return constructionApi.action(entityId, collection, record.id, action, payload, intent.current.key);
      return constructionApi.create(entityId, collection, body, intent.current.key);
    },
    onError: error => setUncertain(!(error instanceof ApiError && error.status >= 400 && error.status < 500)),
    onSuccess: async result => {
      setDirty(false); setUncertain(false);
      await cache.invalidateQueries({ queryKey: ["construction", scopeKey] });
      navigate("/construction/" + collection + "/" + result.id, { replace: true });
    }
  });
  const submit = (event: React.FormEvent) => {
    event.preventDefault();
    const valid = validate(collection, name, projectId, siteId, contractId, effectiveDetails, siteCode) && (action !== "correct" || Boolean(reason.trim()));
    setInvalid(!valid);
    if (!valid) return;
    const body = collection === "sites" ? { projectId, siteCode: siteCode.trim(), displayName: name.trim() }
      : { name: name.trim(), ...(projectId ? { projectId } : {}), ...(siteId ? { siteId } : {}), ...(contractId ? { contractId } : {}), details: commandDetails(collection, effectiveDetails) };
    mutation.mutate(body);
  };
  const back = () => navigate(record ? "/construction/" + collection + "/" + record.id : collection === "sites" ? "/construction" : "/construction/" + collection);
  const field = (key: keyof ConstructionDetails, type?: string, required = false) =>
    <TextField key={key} label={text("fields." + key)} value={String(details[key] ?? "")} {...(type ? { type } : {})} isRequired={required}
      onChange={value => change(key, value as never)} />;
  const decimal = (key: "quantity" | "amount", required = false) => <DecimalField label={text("fields." + key)} value={details[key]} required={required} onChange={value => change(key, value)} />;
  const ref = (kind: ReferenceKind, label: string, value: string, onChange: (value: string) => void, required = false,
    role?: "Customer" | "Supplier", purchaseOrderId?: string, validateRequiredInForm = false) =>
    <ReferencePicker kind={kind} label={text("fields." + label)} value={value} onChange={onChange} required={required}
      {...(validateRequiredInForm ? { validationBehavior: "aria" as const } : {})}
      {...(role ? { role } : {})} {...(projectId && kind !== "projects" ? { projectId } : {})}
      {...(siteId && (kind === "work-packages" || kind === "inventory-operations") ? { siteId } : {})}
      {...(contractId && kind === "contract-lines" ? { contractId } : {})} {...(purchaseOrderId ? { purchaseOrderId } : {})} />;
  const renderLine = (line: Line, index: number) => {
    const update = (key: keyof Line, value: string) => updateLine(index, { [key]: value });
    const lineField = (key: keyof Line, required = false) => <TextField key={key} label={text("fields." + key)} value={String(line[key] ?? "")} isRequired={required} onChange={value => update(key, value)} />;
    const lineDecimal = (key: LineField, required = false) => <DecimalField key={key} label={text("fields." + key)} value={line[key]} required={required} onChange={value => update(key, value)} />;
    const measured = line.basis === "UnitRate" || line.basis === "TimeRate";
    const contractLine = collection === "certificates"
      ? activeContractQuery.data?.details.lines?.find(item => "id" in item && item.id === line.contractLineId)
      : undefined;
    const needsFeeBasis = contractLine && "basis" in contractLine &&
      (contractLine.basis === "FeeOnly" || contractLine.basis === "EligibleCostPlus");
    const amountBasis = contractLine && "basis" in contractLine && (contractLine.basis === "Fixed" || contractLine.basis === "Milestone");
    const claimedFundingIds = new Set((certifiedCertificatesQuery.data?.items ?? [])
      .filter(certificate => certificate.state === "Certified" && (!record || certificate.id !== record.id))
      .flatMap(certificate => certificate.details.lines?.flatMap(item => "eligibleFundingIds" in item ? item.eligibleFundingIds ?? [] : []) ?? []));
    const feeSources = (feeSourcesQuery.data?.items ?? []).filter(source => source.state === "Recorded" &&
      source.details.kind === "ManagedSpend" && source.details.currencyCode === activeContractQuery.data?.details.currencyCode);
    return <section key={index} className={styles.line}>
      <div className={styles.lineHeader}><h3>{text("fields.lines")} <bdi>{index + 1}</bdi></h3>
        <Button size="compact" variant="ghost" onPress={() => setLines(lines.filter((_, i) => i !== index))}>{text("actions.remove")}</Button></div>
      <div className={styles.grid}>
        {collection === "certificates" ? <>
          {ref("contract-lines", "contractLine", line.contractLineId ?? "", value => update("contractLineId", value), true)}
          <Choice label={text("fields.mode")} value={line.mode ?? "Current"} values={["Current", "Cumulative"]} onChange={value => update("mode", value)} />
          {!needsFeeBasis && (amountBasis ? <>{lineDecimal("requestedAmount", true)}{lineDecimal("acceptedAmount", true)}</>
            : <>{lineDecimal("requestedQuantity", true)}{lineDecimal("acceptedQuantity", true)}</>)}
          {needsFeeBasis && <section className={styles.stack + " " + styles.feeSources} aria-label={text("fields.eligibleCostSources")}>
            <h4>{text("fields.eligibleCostSources")}</h4>
            <p>{text("messages.feeBasisHint")}</p>
            {!can("construction.funding.read") || !can("construction.certificate.read") ? <p role="alert">{text("messages.feeSourcesRestricted")}</p>
              : feeSourcesQuery.isPending || certifiedCertificatesQuery.isPending ? <QueryState loading error={false} retry={() => undefined} />
                : feeSourcesQuery.isError || certifiedCertificatesQuery.isError ? <div role="alert">
                  <p>{text("messages.loadError")}</p>
                  <Button variant="secondary" onPress={() => { void feeSourcesQuery.refetch(); void certifiedCertificatesQuery.refetch(); }}>{text("actions.retry")}</Button>
                </div>
                  : feeSources.length === 0 ? <p>{text("messages.noEligibleCostSources")}</p>
                    : feeSources.map(source => {
                      const alreadyClaimed = claimedFundingIds.has(source.id);
                      const selectedIds = line.eligibleFundingIds ?? [];
                      return <Checkbox key={source.id} isSelected={selectedIds.includes(source.id)} isDisabled={alreadyClaimed}
                        onChange={selected => updateLine(index, { eligibleFundingIds: selected
                          ? [...new Set([...selectedIds, source.id])]
                          : selectedIds.filter(id => id !== source.id) })}
                        label={<span>
                          {source.name} <bdi>{source.number}</bdi> · {source.details.occurredOn
                            ? formatDate(source.details.occurredOn, { locale: currentIntlLocale() }) : text("messages.noValue")} · <MoneyDisplay
                              value={source.details.amount != null && source.details.currencyCode
                                ? { amount: String(source.details.amount), currency: source.details.currencyCode } : null}
                              displayCurrencyCode />
                          {alreadyClaimed && <> · {text("messages.feeSourceAlreadyClaimed")}</>}
                        </span>} />;
                    })}
          </section>}
        </> : <>
          {collection === "estimates" && lineField("section")}
          {lineField("description", true)}
          <Choice label={text("fields.basis")} value={line.basis ?? "UnitRate"} values={bases}
            onChange={value => update("basis", value)} />
          {measured && <>
            {ref("units", "unit", line.unitId ?? "", value => update("unitId", value), true)}
            {lineDecimal("quantity", true)}
          </>}
          {collection === "estimates" ? <>
            {measured && (["materialRate", "laborRate", "equipmentRate", "subcontractRate", "overheadRate", "sellingRate"] as const).map(key => lineDecimal(key))}
            {!measured && lineDecimal("fixedAmount")}
            <DecimalField label={text("fields.marginPercent")} value={line.marginPercent} onChange={value => updateLine(index, { marginPercent: value, markupPercent: "" })} />
            <DecimalField label={text("fields.markupPercent")} value={line.markupPercent} onChange={value => updateLine(index, { markupPercent: value, marginPercent: "" })} />
          </> : <>
            {measured ? lineDecimal("rate", true) : lineDecimal("fixedAmount")}
            {(line.basis === "EligibleCostPlus" || line.basis === "FeeOnly") && lineDecimal("feePercent")}
            <Choice label={text("fields.responsibility")} value={line.materialResponsibility ?? "NotApplicable"} values={responsibilities}
              onChange={value => update("materialResponsibility", value)} />
            {details.direction === "Subcontract" && <>
              {ref("purchase-orders", "purchaseOrderId", line.purchaseOrderId ?? "", value => updateLine(index, { purchaseOrderId: value, purchaseOrderLineId: "" }))}
              {ref("purchase-order-lines", "purchaseOrderLineId", line.purchaseOrderLineId ?? "", value => update("purchaseOrderLineId", value), false, undefined, line.purchaseOrderId)}
            </>}
          </>}
        </>}
      </div>
    </section>;
  };
  return <ConstructionFrame title={record ? translate("actions." + (action === "correct" ? "correct" : "edit")) : text("actions.create") + " " + text("singular." + collection)}>
    <Surface variant="card" padding="normal">
      <form className={styles.stack} onSubmit={submit}>
        <div className={styles.grid}>
          <TextField label={text("fields.name")} value={name} isRequired isDisabled={Boolean(record)} onChange={value => { setDirty(true); setName(value); }} />
          {collection === "sites" && <TextField label={text("fields.siteCode")} value={siteCode} isRequired onChange={value => { setDirty(true); setSiteCode(value); }} />}
          {collection !== "opening-batches" && ref("projects", "project", projectId, setHeaderProject, collection !== "estimates")}
          {collection !== "sites" && collection !== "opening-batches" && (collection !== "estimates" || projectId) &&
            ref("sites", "site", siteId, value => { setDirty(true); setSiteId(value); }, collection === "activities" || collection === "work-packages", undefined, undefined,
              collection === "activities" || collection === "work-packages")}
          {collection === "estimates" && ref("parties", "party", details.customerPartyId ?? "", value => change("customerPartyId", value), true, "Customer")}
          {(collection === "work-packages" || collection === "certificates" || collection === "activities" || collection === "opening-batches") &&
            ref("contracts", "contract", contractId, setHeaderContract, collection === "work-packages" || collection === "certificates")}
          {(collection === "estimates" || collection === "contracts" || collection === "funding") && field("currencyCode", undefined, true)}
          {collection === "contracts" && <>
            <Choice label={text("fields.direction")} value={details.direction ?? "Customer"} values={["Customer", "Subcontract"]}
              onChange={value => { change("direction", value as ConstructionDetails["direction"]); change("partyId", ""); }} />
            {ref("parties", "party", details.partyId ?? "", value => change("partyId", value), true, partyRole)}
            {field("reference")}{field("signedOn", "date")}{field("effectiveOn", "date", true)}
            {ref("estimates", "sourceEstimate", details.sourceEstimateId ?? "", value => change("sourceEstimateId", value))}
          </>}
          {collection === "work-packages" && <>
            {ref("contract-lines", "contractLine", details.contractLineId ?? "", value => change("contractLineId", value), true)}
            <Choice label={text("fields.assignment")} value={details.assignment ?? "Self"} values={["Self", "Subcontract"]} onChange={value => {
              change("assignment", value as ConstructionDetails["assignment"]);
              if (value === "Self") { change("subcontractId", ""); change("subcontractLineId", ""); }
            }} />
            {details.assignment === "Subcontract" && <>
              {ref("contracts", "subcontract", details.subcontractId ?? "", value => { change("subcontractId", value); change("subcontractLineId", ""); }, true)}
              <ReferencePicker kind="contract-lines" label={text("fields.subcontractLine")} value={details.subcontractLineId ?? ""}
                {...(details.subcontractId ? { contractId: details.subcontractId } : {})} {...(projectId ? { projectId } : {})}
                onChange={value => change("subcontractLineId", value)} required />
            </>}
            {decimal("quantity")}
            {details.contractLineId && (workPackageContractQuery.isPending || workPackageAssignmentsQuery.isPending)
              ? <QueryState loading error={false} retry={() => undefined} />
              : workPackageContractQuery.isError || workPackageAssignmentsQuery.isError
                ? <div role="alert"><p>{text("messages.assignmentCapacityUnavailable")}</p>
                  <Button variant="secondary" onPress={() => { void workPackageContractQuery.refetch(); void workPackageAssignmentsQuery.refetch(); }}>{text("actions.retry")}</Button></div>
                : assignedContractLine && <p className={styles.notice} role={exceedsWorkPackageCapacity ? "alert" : undefined}>
                  {text(exceedsWorkPackageCapacity ? "messages.assignmentCapacityExceeded" : "messages.assignmentCapacitySummary")}
                  {" "}<bdi>{assignedQuantity} + {proposedQuantity} / {contractLineLimit}</bdi>
                </p>}
          </>}
          {collection === "activities" && <>
            {ref("work-packages", "workPackage", details.workPackageId ?? "", value => change("workPackageId", value),
              details.kind !== "Measurement" && details.kind !== "Note")}
            {details.kind === "Measurement" && !details.workPackageId && <p className={styles.subheading}>{text("messages.standaloneMeasurementHint")}</p>}
            <Choice label={text("fields.kind")} value={details.kind ?? "Measurement"} values={["Measurement", "Labor", "Equipment", "Material", "Note"]} onChange={value => change("kind", value)} />
            {field("occurredOn", "date", true)}{decimal("quantity")}
            {ref("units", "unit", details.unitId ?? "", value => change("unitId", value))}
            {field("sourceReference")}{field("evidenceReference")}
          </>}
          {collection === "certificates" && <>{field("periodStart", "date", true)}{field("periodEnd", "date", true)}{field("externalReference")}{field("evidenceReference")}</>}
          {collection === "funding" && <>
            <Choice label={text("fields.kind")} value={details.kind ?? "Receipt"} values={["Receipt", "Advance", "ManagedSpend", "Observation"]} onChange={value => change("kind", value)} />
            {(details.kind === "Receipt" || details.kind === "Advance") &&
              ref("payments", "paymentId", details.paymentId ?? "", value => change("paymentId", value), true)}
            {details.kind === "ManagedSpend" && <ReferencePicker kind="project-cost-facts" label={text("fields.projectCostSource")}
              value={details.projectCostFactId ?? ""} onChange={value => change("projectCostFactId", value)}
              {...(projectId ? { projectId } : {})} />}
            {field("occurredOn", "date", true)}{decimal("amount", true)}{field("reference")}
          </>}
          {collection === "opening-batches" && field("sourceName", undefined, true)}
        </div>
        {collection === "activities" || collection === "funding" ? <TextArea label={text("fields.notes")} value={details.notes ?? ""} onChange={value => change("notes", value)} /> : null}
        {(collection === "estimates" || collection === "contracts" || collection === "certificates") && <div className={styles.stack}>
          <div className={styles.header}><h2>{text("fields.lines")}</h2>
            {collection === "estimates" && <Button variant="secondary" onPress={() => setPasteOpen(true)}>{text("actions.paste")}</Button>}</div>
          {collection === "certificates" && canFinance && <Button variant="secondary" onPress={() => { setDirty(true); setReleaseOnly(!releaseOnly); }}>
            {text(releaseOnly ? "actions.includeWorkLines" : "actions.releaseOnly")}
          </Button>}
          {!releaseOnly && lines.map(renderLine)}
          {!releaseOnly && <Button variant="secondary" onPress={() => setLines([...lines, emptyLine(collection)])}>{text("actions.addLine")}</Button>}
        </div>}
        {collection === "certificates" && <div className={styles.stack}>
          <p className={styles.notice}>{text("messages.commercialOnly")}</p>
          {canFinance && <>
          {(details.adjustments ?? []).map((item, index) => <div className={styles.line} key={index}>
            <div className={styles.grid}>
              <Choice label={text("fields.kind")} value={item.kind} values={["Retention", "RetentionRelease", "AdvanceRecovery", "Deduction", "Addition"]}
                onChange={value => change("adjustments", (details.adjustments ?? []).map((a, i) => i === index ? { ...a, kind: value as typeof a.kind } : a))} />
              <DecimalField label={text("fields.amount")} value={item.amount} onChange={value => change("adjustments", (details.adjustments ?? []).map((a, i) => i === index ? { ...a, amount: value } : a))} />
            </div>
            <Button variant="ghost" onPress={() => change("adjustments", (details.adjustments ?? []).filter((_, i) => i !== index))}>{text("actions.remove")}</Button>
          </div>)}
          <Button variant="secondary" onPress={() => change("adjustments", [...(details.adjustments ?? []), { kind: "Retention", amount: "" }])}>{text("actions.addAdjustment")}</Button>
          </>}
        </div>}
        {collection === "opening-batches" && <div className={styles.stack}>
          <div className={styles.header}><h2>{text("fields.rows")}</h2>
            <Button variant="secondary" onPress={() => setOpeningPasteOpen(true)}>{text("actions.pasteOpening")}</Button>
          </div>
          {(details.rows ?? []).map((row, index) => {
            const update = (patch: Partial<typeof row>) => change("rows", (details.rows ?? []).map((r, i) => i === index ? { ...r, ...patch } : r));
            return <section className={styles.line} key={index}>
              <div className={styles.grid}>
                <TextField label={text("fields.rowKey")} value={row.rowKey} isRequired onChange={value => update({ rowKey: value })} />
                <Choice label={text("fields.kind")} value={row.kind} values={["ContractLine", "CertifiedQuantity", "CertifiedValue", "ManagedSpend", "Receivable", "Payable", "AdvanceReference"]} onChange={value => update({ kind: value, ...(value === "AdvanceReference" ? { contractLineId: "" } : {}) })} />
                {! ["ManagedSpend", "AdvanceReference"].includes(row.kind) && ref("contract-lines", "contractLine", row.contractLineId ?? "", value => update({ contractLineId: value }), true)}
                {["ContractLine", "CertifiedQuantity"].includes(row.kind) && <DecimalField label={text("fields.quantity")} value={row.quantity} onChange={value => update({ quantity: value })} />}
                {["CertifiedValue", "ManagedSpend", "Receivable", "Payable", "AdvanceReference"].includes(row.kind) && <>
                  <DecimalField label={text("fields.amount")} value={row.amount} onChange={value => update({ amount: value })} />
                  <TextField label={text("fields.currency")} value={row.currencyCode ?? ""} onChange={value => update({ currencyCode: value })} />
                </>}
                <TextField label={text("fields.reference")} value={row.reference ?? ""} onChange={value => update({ reference: value })} />
              </div>
              {row.kind === "AdvanceReference" && <p className={styles.notice}>{text("messages.openingAdvanceReferenceHint")}</p>}
              <Button variant="ghost" onPress={() => change("rows", (details.rows ?? []).filter((_, i) => i !== index))}>{text("actions.remove")}</Button>
            </section>;
          })}
          <Button variant="secondary" onPress={() => change("rows", [...(details.rows ?? []), { rowKey: "", kind: "ContractLine" }])}>{text("actions.addRow")}</Button>
        </div>}
        {action === "correct" && <TextArea label={text("fields.reason")} description={text("messages.correction")} value={reason} onChange={setReason} isRequired />}
        {invalid && <p role="alert">{text("messages.required")}</p>}
        {mutation.isError && <p role="alert">{text(mutation.error instanceof ApiError && mutation.error.status === 409 ? "messages.conflict" : "messages.saveError")}</p>}
        <div className={styles.actions}>
          <Button variant="secondary" onPress={back}>{text("actions.cancel")}</Button>
          <Button type="submit" isLoading={mutation.isPending}>{text("actions.save")}</Button>
        </div>
      </form>
    </Surface>
    {pasteOpen && <ConstructionImportDialog kind="boq" initialProjectId={projectId} close={() => setPasteOpen(false)}
      add={rows => setLines([...lines.filter(line => Boolean(line.description)), ...rows.map(row => importedValues(row) as unknown as EstimateLine)])} />}
    {openingPasteOpen && <ConstructionImportDialog kind="opening" initialProjectId={projectId} {...(contractId ? { initialContractId: contractId } : {})}
      close={() => setOpeningPasteOpen(false)} add={(rows, selectedProject, selectedContract) => {
        if (projectId !== selectedProject) setHeaderProject(selectedProject);
        if (selectedContract && contractId !== selectedContract) setContractId(selectedContract);
        change("rows", [...(details.rows ?? []).filter(row => Boolean(row.rowKey)), ...rows.map(row => importedValues(row) as unknown as NonNullable<ConstructionDetails["rows"]>[number])]);
      }} />}
  </ConstructionFrame>;
}
