import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { QuantityDisplay } from "../../../../components/fields/quantity-display.tsx";
import { SearchField } from "../../../../components/primitives/search-field.tsx";
import { Pagination } from "../../../../components/primitives/pagination.tsx";
import { LoadingState } from "../../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../../components/primitives/error-state.tsx";
import { EmptyState } from "../../../../components/primitives/empty-state.tsx";
import { InventoryProductDisplay } from "../../components/inventory-product-display.tsx";
import { InventoryStatusBadge } from "../../components/inventory-status-badge.tsx";
import { usePhysicalCountLines, useInventoryMutations } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";
import { toQty } from "../../utils.ts";
import { ApiError } from "../../../../core/api/http-client.ts";
import type { PhysicalCountLine } from "../../types.ts";

export interface CountDetailModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly countId: string;
  readonly countNumber: string;
  readonly countMode: string;
  readonly countStatus: string;
  readonly totalLines: number;
  readonly countedLines: number;
  readonly canPost?: boolean;
  readonly canEnter?: boolean;
  readonly canApprove?: boolean;
  readonly onCountPosted?: () => void;
}

function lineLabel(line: PhysicalCountLine): string {
  return line.productDisplayName || line.productSku || line.id;
}

type PendingCountScan = { code: string; quantity: number; commandId: string };

function pendingCountScanStorageKey(countId: string): string {
  return `erp.draft.inventory.countPendingScan:${countId}`;
}

function readPendingCountScan(countId: string): PendingCountScan | null {
  try {
    const key = pendingCountScanStorageKey(countId);
    const legacyKey = `inventory-count-pending-scan:${countId}`;
    const legacy = window.sessionStorage.getItem(legacyKey);
    const raw = window.sessionStorage.getItem(key) ?? legacy;
    if (!raw) return null;
    const value = JSON.parse(raw) as Partial<PendingCountScan>;
    if (typeof value.code !== "string" || value.code.trim().length === 0 || value.code.length > 160
      || value.quantity !== 1 || typeof value.commandId !== "string"
      || !/^count-scan-[0-9a-f-]{36}$/i.test(value.commandId)) {
      window.sessionStorage.removeItem(key);
      window.sessionStorage.removeItem(legacyKey);
      return null;
    }
    if (legacy !== null && window.sessionStorage.getItem(key) === null) {
      window.sessionStorage.setItem(key, legacy);
      window.sessionStorage.removeItem(legacyKey);
    }
    return { code: value.code, quantity: value.quantity, commandId: value.commandId };
  } catch {
    return null;
  }
}

function savePendingCountScan(countId: string, pending: PendingCountScan): boolean {
  try {
    window.sessionStorage.setItem(pendingCountScanStorageKey(countId), JSON.stringify(pending));
    return true;
  } catch {
    return false;
  }
}

function clearPendingCountScan(countId: string): void {
  try {
    window.sessionStorage.removeItem(pendingCountScanStorageKey(countId));
    window.sessionStorage.removeItem(`inventory-count-pending-scan:${countId}`);
  } catch {
    // A stale key remains safe because replaying it is idempotent.
  }
}

export function CountDetailModal({
  isOpen,
  onClose,
  legalEntityId,
  countId,
  countNumber,
  countMode,
  countStatus,
  totalLines,
  countedLines,
  canPost = true,
  canEnter = true,
  canApprove = false,
  onCountPosted
}: CountDetailModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const isBlind = countMode === "Blind";
  const [page, setPage] = useState(1);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [scanCode, setScanCode] = useState("");
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [rowErrors, setRowErrors] = useState<Record<string, string>>({});
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [scanRecoveryPending, setScanRecoveryPending] = useState(false);
  const [progress, setProgress] = useState({ totalLines, countedLines, status: countStatus });
  const pendingScan = useRef<PendingCountScan | null>(null);
  const postKey = useRef(`count-post-${countId}`);
  const pageSize = 50;

  useEffect(() => {
    setProgress({ totalLines, countedLines, status: countStatus });
  }, [totalLines, countedLines, countStatus]);

  useEffect(() => {
    setPage(1);
    setDrafts({});
    setRowErrors({});
    setErrorMessage(null);
    postKey.current = `count-post-${countId}`;
    const recovered = readPendingCountScan(countId);
    pendingScan.current = recovered;
    setScanCode(recovered?.code ?? "");
    setScanRecoveryPending(recovered !== null);
  }, [countId]);

  const { data, isLoading, isFetching, isError, refetch } = usePhysicalCountLines(legalEntityId, countId, { page, pageSize, search });
  const { enterPhysicalCountLinesBatch, scanPhysicalCount, submitPhysicalCount, approvePhysicalCount, postPhysicalCount } = useInventoryMutations(legalEntityId);
  const lines = data?.items ?? [];
  const totalPages = Math.max(1, Math.ceil((data?.totalCount ?? 0) / pageSize));
  const remainingLines = Math.max(0, progress.totalLines - progress.countedLines);
  const isPosted = progress.status === "Posted";
  const isPendingApproval = progress.status === "PendingApproval";
  const isApproved = progress.status === "Approved";
  const canSubmit = canEnter && !isPosted && !isPendingApproval && progress.totalLines > 0 && remainingLines === 0;
  const canFinalize = canPost && !isPosted && isApproved;

  useEffect(() => {
    if (lines.length === 0) return;
    setDrafts((current) => {
      const next = { ...current };
      for (const line of lines) {
        if (next[line.id] === undefined && line.counted !== null && line.counted !== undefined) next[line.id] = String(line.counted);
      }
      return next;
    });
  }, [lines]);

  const handleSave = async () => {
    setErrorMessage(null);
    const entries = lines.flatMap((line) => {
      const raw = drafts[line.id]?.trim() ?? "";
      if (raw === "") return [];
      const value = Number(raw);
      if (!Number.isFinite(value) || value < 0) {
        setRowErrors((current) => ({ ...current, [line.id]: "invalid_quantity" }));
        return [];
      }
      return [{ lineId: line.id, countedBaseQuantity: value }];
    });
    if (entries.length === 0) {
      setErrorMessage(t("counts.enterAtLeastOne"));
      return;
    }
    try {
      const result = await enterPhysicalCountLinesBatch.mutateAsync({ countId, request: { lines: entries } });
      setProgress({ totalLines: result.summary.lines, countedLines: result.summary.countedLines, status: result.summary.status });
      const errors: Record<string, string> = {};
      for (const item of result.errors) errors[item.lineId] = item.code;
      setRowErrors(errors);
      await refetch();
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const handleScan = async () => {
    const code = scanCode.trim();
    if (!code) return;
    setErrorMessage(null);
    if (pendingScan.current && pendingScan.current.code !== code) {
      setErrorMessage(t("counts.pendingScanRecoveryNotice"));
      setScanCode(pendingScan.current.code);
      return;
    }
    const pending = pendingScan.current ?? { code, quantity: 1, commandId: `count-scan-${crypto.randomUUID()}` };
    if (!pendingScan.current && !savePendingCountScan(countId, pending)) {
      setErrorMessage(t("counts.scanRecoveryUnavailable"));
      return;
    }
    pendingScan.current = pending;
    setScanRecoveryPending(true);
    try {
      const result = await scanPhysicalCount.mutateAsync({ countId, request: pending });
      clearPendingCountScan(countId);
      setScanCode("");
      pendingScan.current = null;
      setScanRecoveryPending(false);
      setProgress({ totalLines: result.summary.lines, countedLines: result.summary.countedLines, status: result.summary.status });
      setRowErrors({});
      await refetch();
    } catch (err) {
      const knownRejected = err instanceof ApiError && err.status >= 400 && err.status < 500 && err.status !== 408 && err.status !== 429;
      if (knownRejected) {
        clearPendingCountScan(countId);
        pendingScan.current = null;
        setScanRecoveryPending(false);
      } else {
        setScanCode(pending.code);
      }
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const handleSubmit = async () => {
    setErrorMessage(null);
    try {
      const updated = await submitPhysicalCount.mutateAsync({ countId });
      setProgress({ totalLines: updated.lines, countedLines: updated.countedLines, status: updated.status });
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const handleApprove = async () => {
    setErrorMessage(null);
    try {
      const updated = await approvePhysicalCount.mutateAsync({ countId });
      setProgress({ totalLines: updated.lines, countedLines: updated.countedLines, status: updated.status });
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const handlePost = async () => {
    setErrorMessage(null);
    if (!canFinalize) {
      setErrorMessage(isPendingApproval ? t("counts.approvalRequired") : t("counts.approveBeforePosting"));
      return;
    }
    try {
      await postPhysicalCount.mutateAsync({ countId, idempotencyKey: postKey.current });
      onCountPosted?.();
      onClose();
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  const updateDraft = (lineId: string, value: string) => {
    setDrafts((current) => ({ ...current, [lineId]: value }));
    setRowErrors((current) => ({ ...current, [lineId]: "" }));
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => !open && onClose()} title={t("counts.detailTitle")} description={t("counts.detailSubtitle")} size="wide">
      <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorMessage && <div role="alert" style={{ padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>{errorMessage}</div>}
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "1rem", flexWrap: "wrap", padding: "0.75rem", backgroundColor: "var(--color-surface-subtle, #f8fafc)", borderRadius: "var(--radius-md)", border: "1px solid var(--color-border-default)" }}>
          <div style={{ display: "flex", gap: "1rem", alignItems: "center" }}><bdi style={{ fontSize: "0.875rem", fontWeight: 700 }}>{countNumber}</bdi><span style={{ fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>{t(`counts.modes.${countMode}` as any, { defaultValue: countMode })}</span><InventoryStatusBadge status={progress.status} type="count" /></div>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            {canSubmit && <Button variant="secondary" onPress={() => void handleSubmit()} isLoading={submitPhysicalCount.isPending}>{t("counts.submitCount")}</Button>}
            {isPendingApproval && canApprove && <Button variant="primary" onPress={() => void handleApprove()} isLoading={approvePhysicalCount.isPending}>{t("counts.approveCount")}</Button>}
            {canFinalize && <Button variant="primary" onPress={() => void handlePost()} isLoading={postPhysicalCount.isPending}>{t("counts.postCount")}</Button>}
          </div>
        </div>
        {isBlind && <div style={{ padding: "0.625rem", backgroundColor: "#fffbeb", border: "1px solid #fde68a", borderRadius: "var(--radius-sm)", fontSize: "0.8125rem", color: "#92400e" }}>{t("counts.blindCountNote")}</div>}
        {isPendingApproval && <div role="status" style={{ padding: "0.625rem", backgroundColor: "#fffbeb", border: "1px solid #fde68a", borderRadius: "var(--radius-sm)", fontSize: "0.8125rem", color: "#92400e" }}>{t("counts.approvalRequired")}</div>}
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(10rem, 1fr))", gap: "0.75rem" }}>
          <div style={{ padding: "0.75rem", backgroundColor: "var(--color-surface-subtle, #f8fafc)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)" }}><span style={{ display: "block", color: "var(--color-content-muted)", fontSize: "0.75rem" }}>{t("counts.countProgress")}</span><strong style={{ fontSize: "1.125rem" }}>{progress.countedLines.toLocaleString()} / {progress.totalLines.toLocaleString()}</strong></div>
          <div style={{ padding: "0.75rem", backgroundColor: remainingLines === 0 ? "#ecfdf5" : "#fffbeb", border: `1px solid ${remainingLines === 0 ? "#a7f3d0" : "#fde68a"}`, borderRadius: "var(--radius-md)" }}><span style={{ display: "block", color: "var(--color-content-muted)", fontSize: "0.75rem" }}>{t("counts.remainingLines")}</span><strong style={{ fontSize: "1.125rem" }}>{remainingLines.toLocaleString()}</strong></div>
          <div style={{ padding: "0.75rem", backgroundColor: "#f0fdf4", border: "1px solid #bbf7d0", borderRadius: "var(--radius-sm)", fontSize: "0.8125rem", color: "#166534" }}>{t("counts.postConfirmNotice")}</div>
        </div>
        {!isPosted && remainingLines > 0 && <div style={{ padding: "0.625rem", backgroundColor: "#fffbeb", border: "1px solid #fde68a", borderRadius: "var(--radius-sm)", fontSize: "0.8125rem", color: "#92400e" }}>{t("counts.enterAllLinesBeforePosting")}</div>}
        <div style={{ display: "grid", gridTemplateColumns: "minmax(0, 1fr) minmax(14rem, 22rem)", gap: "0.75rem", alignItems: "end" }}>
          <SearchField value={searchInput} onChange={setSearchInput} onSearch={(value) => { setPage(1); setSearch(value.trim()); }} placeholder={t("counts.searchLinesPlaceholder")} isPending={isFetching} ariaLabel={t("counts.searchLinesPlaceholder")} />
          <div style={{ display: "flex", gap: "0.5rem", alignItems: "end" }}><TextField label={t("counts.scanPlaceholder")} value={scanCode} onChange={setScanCode} placeholder={t("counts.scanPlaceholder")} onKeyDown={(event) => { if (event.key === "Enter") { event.preventDefault(); void handleScan(); } }} isDisabled={!canEnter || isPosted || scanRecoveryPending} /><Button variant="secondary" onPress={() => void handleScan()} isLoading={scanPhysicalCount.isPending} isDisabled={!canEnter || isPosted}>{scanRecoveryPending ? t("counts.retryPendingScan") : t("counts.scanAction")}</Button></div>
        </div>
        {!isPosted && canEnter && <div style={{ display: "flex", justifyContent: "flex-end" }}><Button variant="secondary" onPress={() => void handleSave()} isLoading={enterPhysicalCountLinesBatch.isPending}>{t("counts.saveVisibleEntries")}</Button></div>}
        {isLoading ? <LoadingState variant="skeleton" skeletonRows={6} /> : isError ? <ErrorState message={t("counts.linesLoadError")} onRetry={() => void refetch()} isRetrying={isFetching} /> : lines.length === 0 ? <EmptyState title={t("counts.noMatchingLines")} /> : (
          <div style={{ overflow: "auto", maxHeight: "min(58vh, 42rem)", border: "1px solid var(--color-border-default)", borderRadius: "var(--radius-md)" }}><table style={{ width: "100%", minWidth: "900px", borderCollapse: "collapse", fontSize: "0.875rem" }}>
            <thead style={{ position: "sticky", top: 0, zIndex: 1 }}><tr style={{ backgroundColor: "var(--color-surface-subtle, #f8fafc)", borderBottom: "1px solid var(--color-border-default)" }}><th style={{ padding: "0.625rem 0.75rem", textAlign: "start" }}>{t("operations.product")}</th><th style={{ padding: "0.625rem 0.75rem", textAlign: "start" }}>{t("stock.status")}</th>{!isBlind && <th style={{ padding: "0.625rem 0.75rem", textAlign: "end" }}>{t("counts.expectedQty")}</th>}<th style={{ padding: "0.625rem 0.75rem", textAlign: "end" }}>{t("counts.countedQty")}</th>{!isBlind && <th style={{ padding: "0.625rem 0.75rem", textAlign: "end" }}>{t("counts.differenceQty")}</th>}</tr></thead>
            <tbody>{lines.map((line) => { const diff = line.difference ?? (line.counted !== null && line.counted !== undefined && line.expected !== null && line.expected !== undefined ? line.counted - line.expected : null); const rowError = rowErrors[line.id]; return <tr key={line.id} style={{ borderBottom: "1px solid var(--color-border-subtle, #e2e8f0)" }}><td style={{ padding: "0.625rem 0.75rem", fontWeight: 600 }}><InventoryProductDisplay productVariantId={line.productVariantId} displayName={line.productDisplayName} sku={line.productSku} />{rowError && <div role="alert" style={{ color: "var(--color-status-danger)", fontSize: "0.75rem", marginTop: "0.25rem" }}>{t(`counts.errors.${rowError}` as any, { defaultValue: rowError })}</div>}</td><td style={{ padding: "0.625rem 0.75rem" }}><InventoryStatusBadge status={line.stockStatus} /></td>{!isBlind && <td style={{ padding: "0.625rem 0.75rem", textAlign: "end" }}>{line.expected === null || line.expected === undefined ? "—" : <QuantityDisplay value={toQty(line.expected, line.baseUomCode ?? "EA")} />}</td>}<td style={{ padding: "0.625rem 0.75rem", minWidth: "12rem" }}>{canEnter && !isPosted ? <TextField aria-label={`${t("counts.countedQty")}: ${lineLabel(line)}`} value={drafts[line.id] ?? ""} onChange={(value) => updateDraft(line.id, value)} type="number" min="0" step="any" placeholder={t("counts.uncounted")} size="compact" errorMessage={rowError ? t(`counts.errors.${rowError}` as any, { defaultValue: rowError }) : undefined} /> : line.counted !== null && line.counted !== undefined ? <QuantityDisplay value={toQty(line.counted, line.baseUomCode ?? "EA")} /> : <span style={{ color: "var(--color-content-subtle)" }}>—</span>}</td>{!isBlind && <td style={{ padding: "0.625rem 0.75rem", textAlign: "end", fontWeight: 700, color: (diff ?? 0) < 0 ? "var(--color-status-danger)" : (diff ?? 0) > 0 ? "var(--color-status-success)" : "var(--color-content-muted)" }}>{diff !== null ? <QuantityDisplay value={toQty(diff, line.baseUomCode ?? "EA")} /> : "—"}</td>}</tr>; })}</tbody>
          </table></div>
        )}
        {data && data.totalCount > pageSize && <Pagination page={page} totalPages={totalPages} totalItems={data.totalCount} pageSize={pageSize} onPageChange={setPage} isDisabled={isFetching} size="compact" />}
        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "0.5rem" }}><Button variant="secondary" onPress={onClose}>{t("common.close")}</Button></div>
      </div>
    </Dialog>
  );
}
