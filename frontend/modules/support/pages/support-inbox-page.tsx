import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router-dom";
import { PageHeader } from "../../../components/pages/page-header.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { SearchField } from "../../../components/primitives/search-field.tsx";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/table.tsx";
import { Pagination } from "../../../components/primitives/pagination.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { useSupportAccess } from "../hooks/use-support-access.ts";
import { useClaimSupportCase, useSupportCases } from "../hooks/use-support-queries.ts";
import { CreateSupportCaseDialog } from "../features/create-support-case-dialog.tsx";
import {
  buildSupportHelp,
  caseStatusIntent,
  formatShortDateTime,
  mapSupportError,
  priorityIntent,
  severityIntent,
  translateChannel,
  translatePerspective,
  translatePriority,
  translateSeverity,
  translateStatus
} from "../utils.ts";
import type { SupportCaseStatus } from "../types.ts";

type PerspectiveKey = "all" | "mine" | "unassigned" | "open" | "resolved" | "closed" | "critical";

export function SupportInboxPage(): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const { canCreate, canAssign, userId } = useSupportAccess();

  const perspective = (searchParams.get("view") as PerspectiveKey | null) ?? "all";
  const page = Math.max(1, Number(searchParams.get("page") ?? "1") || 1);
  const [searchTerm, setSearchTerm] = useState("");
  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const apiStatus: SupportCaseStatus | undefined =
    perspective === "open"
      ? "Open"
      : perspective === "resolved"
        ? "Resolved"
        : perspective === "closed"
          ? "Closed"
          : undefined;

  const casesQuery = useSupportCases(apiStatus, page, 25, true, searchTerm, perspective, userId);
  const claimMutation = useClaimSupportCase();

  const filteredCases = useMemo(() => casesQuery.data?.items ?? [], [casesQuery.data]);

  const setPerspective = (next: PerspectiveKey) => {
    const sp = new URLSearchParams(searchParams);
    sp.set("view", next);
    sp.set("page", "1");
    setSearchParams(sp);
  };

  const handleClaim = async (caseId: string) => {
    setFeedback(null);
    try {
      await claimMutation.mutateAsync(caseId);
      setFeedback({ tone: "success", text: t("messages.claimed") });
    } catch (err) {
      setFeedback({ tone: "danger", text: mapSupportError(err, t) });
    }
  };

  const perspectives: readonly PerspectiveKey[] = [
    "all",
    "mine",
    "unassigned",
    "open",
    "critical",
    "resolved",
    "closed"
  ];

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "1.25rem" }} data-testid="support-inbox-page">
      <PageHeader
        title={t("tabs.inbox")}
        subtitle={t("moduleName")}
        help={buildSupportHelp(t, "inbox")}
        primaryAction={
          canCreate
            ? {
                label: t("actions.newCase"),
                onClick: () => setIsCreateOpen(true)
              }
            : undefined
        }
        secondaryActions={
          <Button variant="secondary" onPress={() => void casesQuery.refetch()}>
            {t("actions.refresh")}
          </Button>
        }
      />

      {feedback && <Alert variant={feedback.tone}>{feedback.text}</Alert>}

      <Surface>
        <div
          style={{
            display: "flex",
            flexWrap: "wrap",
            gap: "0.75rem",
            justifyContent: "space-between",
            alignItems: "center",
            marginBottom: "1rem"
          }}
        >
          <div style={{ display: "flex", flexWrap: "wrap", gap: "0.4rem" }}>
            {perspectives.map((key) => (
              <Button
                key={key}
                data-testid={`support-perspective-${key}`}
                size="small"
                variant={perspective === key ? "primary" : "secondary"}
                onPress={() => setPerspective(key)}
              >
                {translatePerspective(t, key)}
              </Button>
            ))}
          </div>
          <div style={{ minWidth: "240px" }}>
            <SearchField
              ariaLabel={t("labels.subject")}
              placeholder={t("labels.subject")}
              value={searchTerm}
              onChange={setSearchTerm}
            />
          </div>
        </div>

        {!casesQuery.isLoading && <span data-testid="support-inbox-ready" aria-hidden="true" style={{ display: "block", width: 1, height: 1, overflow: "hidden" }}>{t("labels.ready")}</span>}

        {casesQuery.isLoading ? (
          <LoadingState message={t("labels.loading")} />
        ) : casesQuery.isError ? (
          <ErrorState title={t("labels.errorGeneric")} onRetry={() => void casesQuery.refetch()} />
        ) : filteredCases.length === 0 ? (
          <EmptyState
            title={t("labels.noData")}
            action={
              canCreate ? (
                <Button variant="primary" onPress={() => setIsCreateOpen(true)}>
                  {t("actions.newCase")}
                </Button>
              ) : undefined
            }
          />
        ) : (
          <div>
            <div style={{ overflowX: "auto", border: "1px solid #cbd5e1", borderRadius: "8px" }}>
            <Table aria-label={t("tabs.inbox")} density="compact" style={{ minWidth: "1080px" }}>
              <TableHeader>
                <TableRow>
                  <TableHead style={{ width: "15%" }}>{t("labels.caseNumber")}</TableHead>
                  <TableHead style={{ width: "18%" }}>{t("labels.customer")}</TableHead>
                  <TableHead style={{ width: "18%" }}>{t("labels.subject")}</TableHead>
                  <TableHead style={{ width: "10%" }}>{t("labels.channel")}</TableHead>
                  <TableHead style={{ width: "10%" }}>{t("labels.priority")}</TableHead>
                  <TableHead style={{ width: "10%" }}>{t("labels.severity")}</TableHead>
                  <TableHead style={{ width: "9%" }}>{t("labels.status")}</TableHead>
                  <TableHead style={{ width: "12%" }}>{t("labels.updatedAt")}</TableHead>
                  <TableHead style={{ width: "180px" }}>{t("actions.openCase")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {filteredCases.map((item) => (
                  <TableRow key={item.id}>
                    <TableCell>
                      <span style={{ fontWeight: 700 }}>
                        <BidiText>{item.number}</BidiText>
                      </span>
                    </TableCell>
                    <TableCell>{item.customerDisplayName ?? t("labels.unknownCustomer")}</TableCell>
                    <TableCell>{item.subject}</TableCell>
                    <TableCell>{translateChannel(t, item.channel)}</TableCell>
                    <TableCell style={{ position: "sticky", insetInlineEnd: 0, zIndex: 1, backgroundColor: "#ffffff", boxShadow: "-4px 0 8px rgba(15,23,42,0.08)" }}>
                      <StatusBadge
                        intent={priorityIntent(item.priority)}
                        label={translatePriority(t, item.priority)}
                        size="small"
                      />
                    </TableCell>
                    <TableCell>
                      <StatusBadge
                        intent={severityIntent(item.severity)}
                        label={translateSeverity(t, item.severity)}
                        size="small"
                      />
                    </TableCell>
                    <TableCell>
                      <StatusBadge
                        intent={caseStatusIntent(item.status)}
                        label={translateStatus(t, item.status)}
                        size="small"
                      />
                    </TableCell>
                    <TableCell>
                      <BidiText>{formatShortDateTime(item.updatedAt, i18n.language)}</BidiText>
                    </TableCell>
                    <TableCell>
                      <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap", whiteSpace: "nowrap" }}>
                        <Button size="small" variant="primary" onPress={() => navigate(`/support/cases/${item.id}`)}>
                          {t("actions.openCase")}
                        </Button>
                        {canAssign && !item.assignedAgentId && (item.status === "New" || item.status === "Open") && (
                          <Button
                            size="small"
                            variant="secondary"
                            isLoading={claimMutation.isPending}
                            onPress={() => void handleClaim(item.id)}
                          >
                            {t("actions.claim")}
                          </Button>
                        )}
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            </div>
            <div style={{ marginTop: "1rem", display: "flex", justifyContent: "flex-end" }}>
              <Pagination
                page={page}
                pageSize={25}
                totalItems={casesQuery.data?.total ?? 0}
                onPageChange={(nextPage) => {
                  const sp = new URLSearchParams(searchParams);
                  sp.set("page", String(nextPage));
                  setSearchParams(sp);
                }}
              />
            </div>
          </div>
        )}
      </Surface>

      <CreateSupportCaseDialog
        isOpen={isCreateOpen}
        onClose={() => setIsCreateOpen(false)}
        onCreated={(id) => navigate(`/support/cases/${id}`)}
      />
    </div>
  );
}
