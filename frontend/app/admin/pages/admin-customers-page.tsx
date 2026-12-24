import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router-dom";
import { ListPage, Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  EmptyState,
  ErrorState,
  FilterBar,
  LoadingState,
  Pagination,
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
  useControlPlaneCustomers,
  useCreateCustomerMutation
} from "../hooks/use-control-plane-queries.ts";
import { getControlPlaneErrorMessageKey } from "../services/control-plane-api.ts";
import { getStageIntent } from "./admin-inquiries-page.tsx";

const STAGES = [
  "New",
  "FollowingUp",
  "Interested",
  "Negotiating",
  "Agreed",
  "FollowUpLater",
  "ClosedLost"
] as const;

const STATUSES = ["Prospect", "Customer", "FormerCustomer"] as const;
const SOURCES = ["Direct", "Referral", "Partner", "Outbound", "Website"] as const;

export function getCustomerStatusIntent(
  status: string
): "neutral" | "info" | "success" | "warning" | "danger" {
  switch (status) {
    case "Customer":
      return "success";
    case "FormerCustomer":
      return "warning";
    default:
      return "info";
  }
}

export function AdminCustomersPage(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const navigate = useNavigate();
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canReadCustomers = hasPermission("control_plane.customer.read");
  const canCreateCustomer = hasPermission("control_plane.customer.create");
  const canReadAssignees =
    canReadCustomers ||
    hasPermission("control_plane.customer.assign") ||
    hasPermission("control_plane.operator.manage");

  const [searchInput, setSearchInput] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [stageFilter, setStageFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [ownerFilter, setOwnerFilter] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [contactName, setContactName] = useState("");
  const [companyName, setCompanyName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [acquisitionSource, setAcquisitionSource] = useState("Direct");
  const [note, setNote] = useState("");
  const [formError, setFormError] = useState<string | null>(null);

  const queryParams = useMemo(
    () => ({
      search: appliedSearch || undefined,
      stage: stageFilter || undefined,
      status: statusFilter || undefined,
      assignedOperatorId: ownerFilter || undefined,
      page,
      pageSize
    }),
    [appliedSearch, ownerFilter, page, pageSize, stageFilter, statusFilter]
  );

  const customersQuery = useControlPlaneCustomers(
    operatorId,
    permissionFingerprint,
    queryParams,
    canReadCustomers
  );

  const operatorsQuery = useControlPlaneAssignees(
    operatorId,
    permissionFingerprint,
    canReadAssignees
  );

  const createMutation = useCreateCustomerMutation(operatorId, permissionFingerprint);

  const operatorNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const op of operatorsQuery.data ?? []) {
      map.set(op.identityId, op.name);
    }
    return map;
  }, [operatorsQuery.data]);

  const activeFilterCount =
    (appliedSearch ? 1 : 0) +
    (stageFilter ? 1 : 0) +
    (statusFilter ? 1 : 0) +
    (ownerFilter ? 1 : 0);

  const resetFilters = () => {
    setSearchInput("");
    setAppliedSearch("");
    setStageFilter("");
    setStatusFilter("");
    setOwnerFilter("");
    setPage(1);
  };

  const applyFilters = () => {
    setAppliedSearch(searchInput.trim());
    setPage(1);
  };

  const openCreateDialog = () => {
    setContactName("");
    setCompanyName("");
    setEmail("");
    setPhone("");
    setAcquisitionSource("Direct");
    setNote("");
    setFormError(null);
    setIsCreateOpen(true);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (
      !contactName.trim() ||
      !acquisitionSource.trim() ||
      (!email.trim() && !phone.trim())
    ) {
      setFormError(t("controlPlane:customers.createDialog.validationRequired"));
      return;
    }

    setFormError(null);
    try {
      const created = await createMutation.mutateAsync({
        contactName: contactName.trim(),
        companyName: companyName.trim() || null,
        email: email.trim() || null,
        phone: phone.trim() || null,
        acquisitionSource: acquisitionSource.trim(),
        note: note.trim() || null
      });
      setIsCreateOpen(false);
      navigate(`/admin/customers/${created.id}`);
    } catch (err) {
      setFormError(t(getControlPlaneErrorMessageKey(err) as never));
    }
  };

  const items = customersQuery.data?.items ?? [];
  const totalCount = customersQuery.data?.totalCount ?? 0;

  return (
    <div data-testid="admin-customers-page">
      <ListPage
        title={t("controlPlane:customers.title")}
        subtitle={t("controlPlane:customers.subtitle")}
        breadcrumbs={[
          { label: t("controlPlane:nav.dashboard"), href: "/admin" },
          { label: t("controlPlane:nav.customers") }
        ]}
        primaryAction={
          canCreateCustomer
            ? {
                label: t("controlPlane:customers.createAction"),
                onClick: openCreateDialog
              }
            : undefined
        }
        filterBar={
          <FilterBar
            activeFilterCount={activeFilterCount}
            onApplyFilters={applyFilters}
            onResetFilters={resetFilters}
            isPending={customersQuery.isFetching}
            searchInput={
              <SearchField
                value={searchInput}
                onChange={(val) => setSearchInput(val)}
                onSearch={(val) => {
                  setAppliedSearch(val.trim());
                  setPage(1);
                }}
                placeholder={t("controlPlane:customers.searchPlaceholder")}
                ariaLabel={t("controlPlane:customers.searchPlaceholder")}
              />
            }
          >
            <select
              aria-label={t("controlPlane:customers.stageFilter")}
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
              <option value="">{t("controlPlane:customers.allStages")}</option>
              {STAGES.map((st) => (
                <option key={st} value={st}>
                  {t(`controlPlane:enums.stage.${st}`)}
                </option>
              ))}
            </select>

            <select
              aria-label={t("controlPlane:customers.statusFilter")}
              value={statusFilter}
              onChange={(e) => {
                setStatusFilter(e.target.value);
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
              <option value="">{t("controlPlane:customers.allStatuses")}</option>
              {STATUSES.map((st) => (
                <option key={st} value={st}>
                  {t(`controlPlane:enums.status.${st}`)}
                </option>
              ))}
            </select>

            <select
              aria-label={t("controlPlane:customers.ownerFilter")}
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
              <option value="">{t("controlPlane:customers.allOwners")}</option>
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
          {customersQuery.isLoading ? (
            <div style={{ padding: "2rem" }}>
              <LoadingState message={t("common:states.loading")} />
            </div>
          ) : customersQuery.isError ? (
            <div style={{ padding: "2rem" }}>
              <ErrorState
                title={t("controlPlane:customers.loadError")}
                message={t("controlPlane:errors.generic")}
                onRetry={() => void customersQuery.refetch()}
              />
            </div>
          ) : items.length === 0 ? (
            <div style={{ padding: "2rem" }}>
              <EmptyState
                title={t("controlPlane:customers.emptyTitle")}
                description={t("controlPlane:customers.emptyDescription")}
                action={
                  canCreateCustomer ? (
                    <Button variant="primary" size="compact" onClick={openCreateDialog}>
                      {t("controlPlane:customers.createAction")}
                    </Button>
                  ) : undefined
                }
              />
            </div>
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:customers.columns.contact")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.company")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.source")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.stage")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.status")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.assignedOperator")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.updatedAt")}</TableHead>
                    <TableHead>{t("controlPlane:customers.columns.actions")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map((cust) => {
                    const ownerLabel = !cust.assignedOperatorId
                      ? t("controlPlane:customerProfile.fields.unassigned")
                      : cust.assignedOperatorId === operatorId
                        ? t("controlPlane:brand.operatorLabel")
                        : operatorNameById.get(cust.assignedOperatorId) ??
                          t("controlPlane:brand.operatorLabel");

                    return (
                      <TableRow
                        key={cust.id}
                        onClick={() => navigate(`/admin/customers/${cust.id}`)}
                        style={{ cursor: "pointer" }}
                      >
                        <TableCell>
                          <div style={{ fontWeight: 600 }}>
                            <BidiText>{cust.contactName}</BidiText>
                          </div>
                          <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
                            <BidiText>{cust.email || cust.phone || "—"}</BidiText>
                          </div>
                        </TableCell>
                        <TableCell>
                          <BidiText>{cust.companyName || "—"}</BidiText>
                        </TableCell>
                        <TableCell>
                          {t(`controlPlane:enums.source.${cust.acquisitionSource}`, {
                            defaultValue: cust.acquisitionSource
                          })}
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:enums.stage.${cust.stage}`, {
                              defaultValue: cust.stage
                            })}
                            intent={getStageIntent(cust.stage)}
                          />
                        </TableCell>
                        <TableCell>
                          <StatusBadge
                            label={t(`controlPlane:enums.status.${cust.status}`, {
                              defaultValue: cust.status
                            })}
                            intent={getCustomerStatusIntent(cust.status)}
                          />
                        </TableCell>
                        <TableCell>{ownerLabel}</TableCell>
                        <TableCell>
                          <DateTimeDisplay value={cust.updatedAt} />
                        </TableCell>
                        <TableCell onClick={(e) => e.stopPropagation()}>
                          <Button
                            variant="secondary"
                            size="compact"
                            onClick={() => navigate(`/admin/customers/${cust.id}`)}
                          >
                            {t("controlPlane:customers.openProfileAction")}
                          </Button>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </div>
          )}
        </Surface>

        <Dialog
          isOpen={isCreateOpen}
          onClose={createMutation.isPending ? () => undefined : () => setIsCreateOpen(false)}
          title={t("controlPlane:customers.createDialog.title")}
          size="medium"
        >
          <form onSubmit={(e) => void handleCreateSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <p style={{ margin: 0, fontSize: "0.875rem", color: "var(--color-content-secondary)" }}>
              {t("controlPlane:customers.createDialog.subtitle")}
            </p>

            <div>
              <label htmlFor="cp-create-contact" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customers.createDialog.contactName")} *
              </label>
              <input
                id="cp-create-contact"
                type="text"
                required
                value={contactName}
                onChange={(e) => setContactName(e.target.value)}
                disabled={createMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box"
                }}
              />
            </div>

            <div>
              <label htmlFor="cp-create-company" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customers.createDialog.companyName")}
              </label>
              <input
                id="cp-create-company"
                type="text"
                value={companyName}
                onChange={(e) => setCompanyName(e.target.value)}
                disabled={createMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box"
                }}
              />
            </div>

            <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
              <div>
                <label htmlFor="cp-create-email" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("controlPlane:customers.createDialog.email")}
                </label>
                <input
                  id="cp-create-email"
                  type="email"
                  dir="ltr"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  disabled={createMutation.isPending}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    boxSizing: "border-box"
                  }}
                />
              </div>

              <div>
                <label htmlFor="cp-create-phone" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("controlPlane:customers.createDialog.phone")}
                </label>
                <input
                  id="cp-create-phone"
                  type="tel"
                  dir="ltr"
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                  disabled={createMutation.isPending}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    boxSizing: "border-box"
                  }}
                />
              </div>
            </div>

            <div style={{ fontSize: "0.75rem", color: "var(--color-content-muted)" }}>
              {t("controlPlane:customers.createDialog.contactHint")}
            </div>

            <div>
              <label htmlFor="cp-create-source" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customers.createDialog.acquisitionSource")} *
              </label>
              <select
                id="cp-create-source"
                value={acquisitionSource}
                onChange={(e) => setAcquisitionSource(e.target.value)}
                disabled={createMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  background: "var(--color-surface-card)"
                }}
              >
                {SOURCES.map((src) => (
                  <option key={src} value={src}>
                    {t(`controlPlane:enums.source.${src}`)}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="cp-create-note" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customers.createDialog.note")}
              </label>
              <textarea
                id="cp-create-note"
                rows={2}
                value={note}
                onChange={(e) => setNote(e.target.value)}
                disabled={createMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box",
                  resize: "vertical"
                }}
              />
            </div>

            {formError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {formError}
              </Alert>
            ) : null}

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
              <Button
                type="button"
                variant="secondary"
                onClick={() => setIsCreateOpen(false)}
                disabled={createMutation.isPending}
              >
                {t("common:actions.cancel")}
              </Button>
              <Button
                type="submit"
                variant="primary"
                isLoading={createMutation.isPending}
                data-testid="submit-create-customer-btn"
              >
                {t("controlPlane:customers.createDialog.submit")}
              </Button>
            </div>
          </form>
        </Dialog>
      </ListPage>
    </div>
  );
}
