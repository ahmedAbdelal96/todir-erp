import { useEffect, useMemo, useState, type CSSProperties, type JSX } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import type { ApprovalResponsibilityConfiguration, SaveApprovalResponsibilityRequest } from "../../types.ts";
import { useApprovalResponsibilityCandidates, useSaveApprovalResponsibility } from "../../hooks/use-purchasing-queries.ts";

export function ResponsibilityAssignmentDialog({ entityId, initial, onClose, onSaved }: {
  readonly entityId: string;
  readonly initial: ApprovalResponsibilityConfiguration;
  readonly onClose: () => void;
  readonly onSaved: () => void;
}): JSX.Element {
  const { t } = useTranslation(["purchasing", "common"]);
  const [mode, setMode] = useState<"Individual" | "Pool">(initial.assignmentMode ?? "Individual");
  const [selectedIds, setSelectedIds] = useState<string[]>(initial.members.map((member) => member.membershipId));
  const [selectedMembers, setSelectedMembers] = useState(initial.members);
  const [search, setSearch] = useState<string>();
  const [settledSearch, setSettledSearch] = useState<string>();
  const [candidatePage, setCandidatePage] = useState(1);
  const [loadedCandidates, setLoadedCandidates] = useState<ApprovalResponsibilityConfiguration["members"]>([]);
  const [effectiveFrom, setEffectiveFrom] = useState(() => toLocalInput(initial.effectiveFrom) ?? toLocalInput(new Date().toISOString())!);
  const [effectiveTo, setEffectiveTo] = useState(() => toLocalInput(initial.effectiveTo) ?? "");
  const [reason, setReason] = useState<string>();
  const [error, setError] = useState<string>();
  const candidates = useApprovalResponsibilityCandidates(entityId, settledSearch ?? "", candidatePage);
  const save = useSaveApprovalResponsibility(entityId);

  useEffect(() => {
    const timer = window.setTimeout(() => setSettledSearch(search ?? ""), 250);
    return () => window.clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    setCandidatePage(1);
    setLoadedCandidates([]);
  }, [settledSearch]);

  useEffect(() => {
    if (!candidates.data || candidates.data.page !== candidatePage) return;
    setSelectedMembers((current) => [...new Map([...current, ...candidates.data!.items].map((member) => [member.membershipId, member])).values()]);
    setLoadedCandidates((current) => candidatePage === 1
      ? candidates.data!.items
      : [...current, ...candidates.data!.items.filter((person) => !current.some((loaded) => loaded.membershipId === person.membershipId))]);
  }, [candidatePage, candidates.data]);

  const selectable = useMemo(() => loadedCandidates, [loadedCandidates]);
  const hasIneligibleSelection = selectedIds.some((id) => selectedMembers.some((member) => member.membershipId === id && !member.eligible));
  const toggle = (id: string) => {
    const member = loadedCandidates.find((candidate) => candidate.membershipId === id);
    if (member) setSelectedMembers((current) => [...new Map([...current, member].map((person) => [person.membershipId, person])).values()]);
    if (mode === "Individual") {
      setSelectedIds([id]);
      return;
    }
    setSelectedIds((current) => current.includes(id) ? current.filter((value) => value !== id) : [...current, id]);
  };

  const submit = async () => {
    if (mode === "Individual" && selectedIds.length !== 1) { setError(t("responsibility.selectOne")); return; }
    if (mode === "Pool" && selectedIds.length === 0) { setError(t("responsibility.selectPool")); return; }
    if (!reason?.trim()) { setError(t("responsibility.reasonRequired")); return; }
    if (!effectiveFrom || (effectiveTo && new Date(effectiveTo) <= new Date(effectiveFrom))) {
      setError(t("common:states.required")); return;
    }
    setError(undefined);
    const request: SaveApprovalResponsibilityRequest = {
      assignmentMode: mode,
      membershipIds: selectedIds,
      effectiveFrom: new Date(effectiveFrom).toISOString(),
      effectiveTo: effectiveTo ? new Date(effectiveTo).toISOString() : null,
      expectedVersion: initial.version,
      reason: reason.trim()
    };
    try {
      await save.mutateAsync(request);
      onSaved();
    } catch {
      setError(t("responsibility.saveFailed"));
    }
  };

  return (
    <Dialog isOpen onClose={onClose} title={initial.version ? t("responsibility.editAssignment") : t("responsibility.newAssignment")} description={t("responsibility.separatePermission")} size="large">
      <div style={{ display: "grid", gap: ".9rem" }}>
        <label style={fieldStyle}><span>{t("responsibility.mode")}</span>
          <select value={mode} onChange={(event) => { setMode(event.target.value as "Individual" | "Pool"); setSelectedIds([]); setSelectedMembers([]); }} style={inputStyle}>
            <option value="Individual">{t("responsibility.individual")}</option>
            <option value="Pool">{t("responsibility.pool")}</option>
          </select>
        </label>
        <label style={fieldStyle}><span>{t("responsibility.searchPeople")}</span>
          <input type="search" value={search ?? ""} onChange={(event) => setSearch(event.target.value)} maxLength={100} style={inputStyle} />
        </label>
        <fieldset style={fieldsetStyle}>
          <legend>{t("responsibility.members")}</legend>
          {selectedIds.length > 0 ? <section aria-label={t("responsibility.selectedMembers")} style={{ display: "grid", gap: ".35rem", marginBlockEnd: ".65rem" }}>
            <strong>{t("responsibility.selectedMembers")}</strong>
            {selectedIds.map((id) => {
              const member = selectedMembers.find((candidate) => candidate.membershipId === id);
              return <div key={id} style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: ".75rem", border: "1px solid #cbd5e1", borderRadius: ".4rem", padding: ".45rem .6rem" }}>
                <span>{member?.displayName ?? t("responsibility.selectedPerson")}</span>
                <button type="button" aria-label={t("responsibility.removeSelectedPerson", { name: member?.displayName ?? t("responsibility.selectedPerson") })} onClick={() => setSelectedIds((current) => current.filter((value) => value !== id))} style={secondaryActionStyle}>{t("responsibility.removeSelected")}</button>
              </div>;
            })}
          </section> : null}
          {candidates.isLoading ? <p role="status">{t("common:states.loading")}</p> : null}
          {candidates.isError ? <div role="alert">
            <p>{t("common:components.loadErrorMessage")}</p>
            <button type="button" disabled={candidates.isFetching} onClick={() => void candidates.refetch()} style={secondaryActionStyle}>
              {t("common:actions.retry")}
            </button>
          </div> : null}
          {candidates.data?.totalCount === 0 ? <p>{t("responsibility.noPeople")}</p> : null}
          <div style={{ maxHeight: "15rem", overflowY: "auto", display: "grid", gap: ".35rem" }}>
            {selectable.map((person) => <label key={person.membershipId} style={personStyle}>
              <input type={mode === "Individual" ? "radio" : "checkbox"} name="approval-responsible" checked={selectedIds.includes(person.membershipId)} disabled={!person.eligible} aria-describedby={`responsibility-eligibility-${person.membershipId}`} onChange={() => toggle(person.membershipId)} />
              <span>{person.displayName}</span>
              <span id={`responsibility-eligibility-${person.membershipId}`} style={{ color: person.eligible ? "#166534" : "#9a3412", fontSize: ".85rem" }}>
                {person.eligible ? t("responsibility.eligible") : t("responsibility.cannotApprove")}
              </span>
            </label>)}
          </div>
          {candidates.data && candidatePage * candidates.data.pageSize < candidates.data.totalCount ? (
            <button type="button" disabled={candidates.isFetching} onClick={() => setCandidatePage((page) => page + 1)} style={secondaryActionStyle}>
              {candidates.isFetching ? t("common:states.loading") : t("responsibility.loadMorePeople", { count: candidates.data.totalCount - candidatePage * candidates.data.pageSize })}
            </button>
          ) : null}
        </fieldset>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(13rem, 1fr))", gap: ".75rem" }}>
          <label style={fieldStyle}><span>{t("responsibility.effectiveFrom")}</span><input type="datetime-local" value={effectiveFrom} onChange={(event) => setEffectiveFrom(event.target.value)} style={inputStyle} required /></label>
          <label style={fieldStyle}><span>{t("responsibility.effectiveTo")}</span><input type="datetime-local" value={effectiveTo} onChange={(event) => setEffectiveTo(event.target.value)} style={inputStyle} /></label>
        </div>
        <label style={fieldStyle}><span>{t("responsibility.reason")}</span><textarea value={reason ?? ""} onChange={(event) => setReason(event.target.value)} placeholder={t("responsibility.reasonHint")} maxLength={500} rows={3} style={textareaStyle} required /></label>
        {hasIneligibleSelection ? <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)" }}>{t("responsibility.removeIneligibleSelection")}</p> : null}
        {error ? <p role="alert" style={{ margin: 0, color: "var(--color-status-danger)" }}>{error}</p> : null}
        <div style={{ display: "flex", gap: ".6rem", justifyContent: "flex-end" }}>
          <button type="button" disabled={save.isPending} onClick={onClose} style={secondaryActionStyle}>{t("responsibility.cancel")}</button>
          <button type="button" disabled={save.isPending || hasIneligibleSelection} onClick={() => void submit()} style={primaryActionStyle}>{save.isPending ? t("common:states.saving") : t("responsibility.save")}</button>
        </div>
      </div>
    </Dialog>
  );
}

function toLocalInput(value: string | null): string | null {
  if (!value) return null;
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return null;
  const offset = date.getTimezoneOffset() * 60_000;
  return new Date(date.getTime() - offset).toISOString().slice(0, 16);
}

const fieldStyle: CSSProperties = { display: "grid", gap: ".35rem" };
const inputStyle: CSSProperties = { width: "100%", minHeight: "2.6rem", boxSizing: "border-box", padding: ".55rem .7rem", border: "1px solid #64748b", borderRadius: ".5rem", background: "#fff", color: "var(--color-content-primary)", font: "inherit" };
const textareaStyle: CSSProperties = { ...inputStyle, minHeight: "6rem", resize: "vertical" };
const fieldsetStyle: CSSProperties = { minWidth: 0, margin: 0, padding: ".75rem", border: "1px solid #94a3b8", borderRadius: ".5rem" };
const personStyle: CSSProperties = { display: "grid", gridTemplateColumns: "auto 1fr auto", alignItems: "center", gap: ".6rem", padding: ".5rem", borderBottom: "1px solid #e2e8f0" };
const primaryActionStyle: CSSProperties = { minHeight: "2.5rem", padding: ".45rem .9rem", border: "1px solid #102a43", borderRadius: ".5rem", background: "#102a43", color: "#fff", font: "inherit", cursor: "pointer" };
const secondaryActionStyle: CSSProperties = { minHeight: "2.5rem", padding: ".45rem .9rem", border: "1px solid #94a3b8", borderRadius: ".5rem", background: "#fff", color: "var(--color-content-primary)", font: "inherit", cursor: "pointer" };
