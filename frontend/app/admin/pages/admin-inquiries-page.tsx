import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import {
  BidiText,
  Button,
  EmptyState,
  ErrorState,
  FilterBar,
  LoadingState,
  Pagination,
  QuickPeekDrawer,
  SearchField,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import { DateTimeDisplay, StatusBadge } from "../../../components/fields/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useControlPlaneAssignees,
  useControlPlaneInquiries
} from "../hooks/use-control-plane-queries.ts";
import type { ControlPlaneInquirySummary } from "../services/control-plane-api.ts";

const REQUEST_TYPES = ["Contact", "Demo", "Trial"] as const;
const STAGES = [
  "New",
  "FollowingUp",
  "Interested",
  "Negotiating",
  "Agreed",
  "FollowUpLater",
  "ClosedLost"
] as const;

export function getStageIntent(
  stage: string
): "neutral" | "info" | "success" | "warning" | "danger" {
  switch (stage) {
    case "Agreed":
      return "success";
    case "ClosedLost":
      return "danger";
    case "Negotiating":
    case "Interested":
      return "info";
    case "FollowUpLater":
      return "warning";
    default:
      return "neutral";
  }
}

export function AdminInquiriesPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const navigate = useNavigate();
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canReadInquiries = hasPermission("control_plane.inquiry.read");
  const canReadCustomers = hasPermission("control_plane.customer.read");
  const canReadAssignees =
    canReadInquiries ||
    canReadCustomers ||
    hasPermission("control_plane.customer.assign") ||
    hasPermission("control_plane.operator.manage");

  const [searchInput, setSearchInput] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [requestTypeFilter, setRequestTypeFilter] = useState("");
  const [stageFilter, setStageFilter] = useState("");
  const [ownerFilter, setOwnerFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [selectedInquiry, setSelectedInquiry] = useState<ControlPlaneInquirySummary | null>(null);

  const queryParams = useMemo(
    () => ({
      search: appliedSearch || undefined,
      requestType: requestTypeFilter || undefined,
      stage: stageFilter || undefined,
      assignedOperatorId: ownerFilter || undefined,
      page,
      pageSize
    }),
    [appliedSearch, ownerFilter, page, pageSize, requestTypeFilter, stageFilter]
  );

  const inquiriesQuery = useControlPlaneInquiries(
    operatorId,
    permissionFingerprint,
    queryParams,
    canReadInquiries
  );

  const operatorsQuery = useControlPlaneAssignees(
    operatorId,
    permissionFingerprint,
    canReadAssignees
  );

  const operatorNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const op of operatorsQuery.data ?? []) {
      map.set(op.identityId, op.name);
    }
    return map;
  }, [operatorsQuery.data]);

  const activeFilterCount =
    (appliedSearch ? 1 : 0) +
    (requestTypeFilter ? 1 : 0) +
    (stageFilter ? 1 : 0) +
    (ownerFilter ? 1 : 0);

  const resetFilters = () => {
    setSearchInput("");
    setAppliedSearch("");
    setRequestTypeFilter("");
    setStageFilter("");
    setOwnerFilter("");
    setPage(1);
  };

  const applyFilters = () => {
    setAppliedSearch(searchInput.trim());
    setPage(1);
  };

  const items = inquiriesQuery.data?.items ?? [];
  const totalCount = inquiriesQuery.data?.totalCount ?? 0;

  return (
    <div data-testid="admin-inquiries-page">
      <ListPage
        title={t("controlPlane:inquiries.title")}
        subtitle={t("controlPlane:inquiries.subtitle")}
        breadcrumbs={[
          { label: t("controlPlane:nav.dashboard"), href: "/admin" },
          { label: t("controlPlane:nav.inquiries") }
        ]}
        filterBar={
          <FilterBar
            activeFilterCount={activeFilterCount}
            onApplyFilters={applyFilters}
            onResetFilters={resetFilters}
            isPending={inquiriesQuery.isFetching}
            searchInput={
              <SearchField
                value={searchInput}
                onChange={(val) => setSearchInput(val)}
                onSearch={(val) => {
                  setAppliedSearch(val.trim());
                  setPage(1);
                }}
                placeholder={t("controlPlane:inquiries.searchPlaceholder")}
                ariaLabel={t("controlPlane:inquiries.searchPlaceholder")}
              />
            }
          >
            <select
              aria-label={t("controlPlane:inquiries.requestTypeFilter")}
              value={requestTypeFilter}
              onChange={(e) => {
                setRequestTypeFilter(e.target.value);
                setPage(1);
              }}
              style={{
                padding: "0.45rem 0.65rem",
                borderRadius: "var(--radius-md)",
                border: "1px solid var(--color-border-strong)",
                background: "var(--color-surface-card)",
                color: "var(--color-content-primary)"
              }}
            >
              <option value="">{t("controlPlane:inquiries.allRequestTypes")}</option>
              {REQUEST_TYPES.map((rt) => (
                <option key={rt} value={rt}>
                  {t(`controlPlane:enums.requestType.${rt}`)}
                </option>
              ))}
            </select>

            <select
              aria-label={t("controlPlane:inquiries.stageFilter")}
              value={stageFilter}
              onChange={(e) => {
                setStageFilter(e.target.value);
                setPage(1);
              }}
              style={{
                padding: "0.45rem 0.65rem",
                borderRadius: "var(--radius-md)",
                border: "1px solid var(--color-border-strong)",
                background: "var(--color-surface-card)",
                color: "var(--color-content-primary)"
              }}
            >
              <option value="">{t("controlPlane:inquiries.allStages")}</option>
              {STAGES.map((st) => (
                <option key={st} value={st}>
                  {t(`controlPlane:enums.stage.${st}`)}
                </option>
              ))}
            </select>

            <select
              aria-label={t("controlPlane:inquiries.ownerFilter")}
              value={ownerFilter}
              onChange={(e) => {
                setOwnerFilter(e.target.value);
                setPage(1);
              }}
              style={{
                padding: "0.45rem 0.65rem",
                borderRadius: "var(--radius-md)",
                border: "1px solid var(--color-border-strong)",
                background: "var(--color-surface-card)",
                color: "var(--color-content-primary)"
              }}
            >
              <option value="">{t("controlPlane:inquiries.allOwners")}</option>
              <option value={operatorId}>{t("controlPlane:customerProfile.assignDialog.assignToMeOption")}</option>
              {(operatorsQuery.data ?? [])
                .filter((op) => op.identityId !== operatorId)
                .map((op) => (
                  <option key={op.identityId} value={op.identityId}>
                    {op.name}
                  </option>
                ))}
            </select>
          </FilterBar>
        }
        pagination={
          totalCount > 0 ? (
            <Pagination
              page={page}
              pageSize={pageSize}
              totalItems={totalCount}
              totalPages={Math.max(1, Math.ceil(totalCount / pageSize))}
              onPageChange={setPage}
              onPageSizeChange={(nextSize) => {
                setPageSize(nextSize);
                setPage(1);
              }}
            />
          ) : undefined
        }
      >
        <Surface padding="none">
          {inquiriesQuery.isLoading ? (
            <div style={{ padding: "2rem" }}>
              <LoadingState message={t("common:states.loading")} />
            </div>
          ) : inquiriesQuery.isError ? (
            <div style={{ padding: "2rem" }}>
              <ErrorState
                title={t("controlPlane:inquiries.loadError")}
                message={t("controlPlane:errors.generic")}
                onRetry={() => void inquiriesQuery.refetch()}
              />
            </div>
          ) : items.length === 0 ? (
            <div style={{ padding: "2rem" }}>
              <EmptyState
                title={t("controlPlane:inquiries.emptyTitle")}
                description={t("controlPlane:inquiries.emptyDescription")}
              />
            </div>
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:inquiries.columns.contact")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.company")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.requestType")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.stage")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.assignedOperator")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.duplicates")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.createdAt")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.actions")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map((inq) => {
                    const ownerLabel = !inq.assignedOperatorId
                      ? t("controlPlane:customerProfile.fields.unassigned")
                      : inq.assignedOperatorId === operatorId
                        ? t("controlPlane:brand.operatorLabel")
                        : operatorNameById.get(inq.assignedOperatorId) ??
                          t("controlPlane:brand.operatorLabel");

                    return (
                      <TableRow
                        key={inq.id}
                        onClick={() => setSelectedInquiry(inq)}
                        style={{ cursor: "pointer" }}
                      >
                        <TableCell>
                          <div style={{ fontWeight: 600 }}>
                            <BidiText>{inq.contactName}</BidiText>
                          </div>
                          <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                            <BidiText>{inq.email || inq.phone || "—"}</BidiText>
                          </div>
                        </TableCell>
                        <TableCell>
                          <BidiText>{inq.companyName || "—"}</BidiText>
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:enums.requestType.${inq.requestType}`, {
                              defaultValue: inq.requestType
                            })}
                            intent="info"
                          />
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:enums.stage.${inq.stage}`, {
                              defaultValue: inq.stage
                            })}
                            intent={getStageIntent(inq.stage)}
                          />
                        </TableCell>
                        <TableCell>{ownerLabel}</TableCell>
                        <TableCell>
                          {inq.duplicateCandidateCount > 0 ? (
                            <StatusBadge
                              label={t("controlPlane:inquiries.duplicateCountBadge", {
                                count: inq.duplicateCandidateCount
                              })}
                              intent="warning"
                            />
                          ) : (
                            t("controlPlane:inquiries.noDuplicates")
                          )}
                        </TableCell>
                        <TableCell>
                          <DateTimeDisplay value={inq.createdAt} />
                        </TableCell>
                        <TableCell>
                          <div
                            style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}
                            onClick={(e) => e.stopPropagation()}
                          >
                            <Button
                              variant="secondary"
                              size="compact"
                              onClick={() => setSelectedInquiry(inq)}
                            >
                              {t("controlPlane:inquiries.quickPeekAction")}
                            </Button>
                            {canReadCustomers ? (
                              <Button
                                variant="primary"
                                size="compact"
                                onClick={() => navigate(`/admin/customers/${inq.customerId}`)}
                              >
                                {t("controlPlane:inquiries.openCustomerAction")}
                              </Button>
                            ) : null}
                          </div>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </div>
          )}
        </Surface>

        <QuickPeekDrawer
          isOpen={selectedInquiry !== null}
          onClose={() => setSelectedInquiry(null)}
          title={selectedInquiry?.contactName ?? "—"}
          subtitle={selectedInquiry?.companyName ?? undefined}
        >
          {selectedInquiry ? (
            <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
              <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                <StatusBadge
                  label={t(`controlPlane:enums.requestType.${selectedInquiry.requestType}`, {
                    defaultValue: selectedInquiry.requestType
                  })}
                  intent="info"
                />
                <StatusBadge
                  label={t(`controlPlane:enums.stage.${selectedInquiry.stage}`, {
                    defaultValue: selectedInquiry.stage
                  })}
                  intent={getStageIntent(selectedInquiry.stage)}
                />
              </div>

              <div>
                <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", marginBottom: "0.25rem" }}>
                  {t("controlPlane:inquiries.contactInfoLabel")}
                </div>
                <div style={{ fontSize: "0.875rem" }}>
                  <div><BidiText>{selectedInquiry.email || "—"}</BidiText></div>
                  <div><BidiText>{selectedInquiry.phone || "—"}</BidiText></div>
                </div>
              </div>

              <div>
                <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)", marginBottom: "0.25rem" }}>
                  {t("controlPlane:inquiries.noteLabel")}
                </div>
                <p style={{ margin: 0, fontSize: "0.875rem", lineHeight: 1.6 }}>
                  <BidiText>{selectedInquiry.note || t("controlPlane:inquiries.noNote")}</BidiText>
                </p>
              </div>

              {canReadCustomers ? (
                <div>
                  <Button
                    variant="primary"
                    onClick={() => navigate(`/admin/customers/${selectedInquiry.customerId}`)}
                    data-testid="drawer-open-customer-btn"
                  >
                    {t("controlPlane:inquiries.openCustomerAction")}
                  </Button>
                </div>
              ) : null}
            </div>
          ) : null}
        </QuickPeekDrawer>
      </ListPage>
    </div>
  );
}
