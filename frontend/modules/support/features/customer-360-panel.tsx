import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import { Surface } from "../../../components/pages/surface.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { StatusBadge } from "../../../components/fields/status-badge.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import type { PartyContextInfo } from "../types.ts";
import { supportApi } from "../services/support-api.ts";
import { caseStatusIntent, formatShortDateTime, translateStatus } from "../utils.ts";

interface Customer360PanelProps {
  readonly currentCaseId: string;
  readonly legalEntityId: string;
  readonly customerPartyId?: string | null;
  readonly party?: PartyContextInfo | null;
}

type ContextTab = "cases" | "orders" | "invoices" | "payments" | "service" | "quality";

export function Customer360Panel({
  currentCaseId,
  legalEntityId,
  customerPartyId,
  party
}: Customer360PanelProps): React.JSX.Element {
  const { t, i18n } = useTranslation("support");
  const navigate = useNavigate();
  const [activeTab, setActiveTab] = useState<ContextTab>("cases");

  const casesQuery = useQuery({
    queryKey: ["support", "c360", "cases", customerPartyId],
      queryFn: async () => (await supportApi.listCases(undefined, 1, 10, customerPartyId ?? undefined)).items,
    enabled: Boolean(customerPartyId) && activeTab === "cases",
    retry: false
  });

  const ordersQuery = useQuery({
    queryKey: ["support", "c360", "orders", legalEntityId, customerPartyId],
    queryFn: async () => {
      const all = await supportApi.lookupSalesOrders(legalEntityId);
      return all.filter((o) => o.partyId === customerPartyId);
    },
    enabled: Boolean(customerPartyId && legalEntityId) && activeTab === "orders",
    retry: false
  });

  const invoicesQuery = useQuery({
    queryKey: ["support", "c360", "invoices", legalEntityId, customerPartyId],
    queryFn: () => supportApi.lookupCustomerInvoices(legalEntityId, customerPartyId!),
    enabled: Boolean(customerPartyId && legalEntityId) && activeTab === "invoices",
    retry: false
  });

  const paymentsQuery = useQuery({
    queryKey: ["support", "c360", "payments", legalEntityId, customerPartyId],
    queryFn: async () => {
      const all = await supportApi.lookupCustomerPayments(legalEntityId);
      return all.filter((p) => (p.partyId ?? p.customerPartyId) === customerPartyId);
    },
    enabled: Boolean(customerPartyId && legalEntityId) && activeTab === "payments",
    retry: false
  });

  const serviceQuery = useQuery({
    queryKey: ["support", "c360", "service", legalEntityId, customerPartyId],
    queryFn: async () => {
      const [requests, equipment] = await Promise.all([
        supportApi.lookupServiceRequests(legalEntityId),
        supportApi.lookupInstalledBase(legalEntityId, customerPartyId!)
      ]);
      return {
        requests: requests.filter((r) => r.customerPartyId === customerPartyId),
        equipment
      };
    },
    enabled: Boolean(customerPartyId && legalEntityId) && activeTab === "service",
    retry: false
  });

  const qualityQuery = useQuery({
    queryKey: ["support", "c360", "quality", legalEntityId, customerPartyId],
    queryFn: async () => {
      const all = await supportApi.lookupQualityIssues(legalEntityId);
      return all.filter((q) => !q.customerPartyId || q.customerPartyId === customerPartyId);
    },
    enabled: Boolean(customerPartyId && legalEntityId) && activeTab === "quality",
    retry: false
  });

  return (
    <div data-testid="customer-360-panel">
      <Surface title={t("customer360.title")}>
      {!customerPartyId ? (
        <Alert variant="warning">{t("customer360.unknownCustomerHint")}</Alert>
      ) : (
        <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
          <div style={{ fontSize: "0.875rem", display: "flex", flexDirection: "column", gap: "0.2rem" }}>
            <strong data-testid="customer-360-name">{party?.displayName ?? t("labels.customer")}</strong>
            {party?.email && (
              <span style={{ color: "var(--color-text-muted, #64748b)" }}>
                <BidiText>{party.email}</BidiText>
              </span>
            )}
            {party?.phone && (
              <span style={{ color: "var(--color-text-muted, #64748b)" }}>
                <BidiText>{party.phone}</BidiText>
              </span>
            )}
          </div>

          <div style={{ display: "flex", gap: "0.35rem", flexWrap: "wrap" }}>
            {(["cases", "orders", "invoices", "payments", "service", "quality"] as const).map((tab) => (
              <Button
                key={tab}
                size="small"
                variant={activeTab === tab ? "primary" : "secondary"}
                onPress={() => setActiveTab(tab)}
                data-testid={`c360-tab-${tab}`}
              >
                {t(`customer360.tabs.${tab}`)}
              </Button>
            ))}
          </div>

          <div style={{ fontSize: "0.8125rem", display: "flex", flexDirection: "column", gap: "0.4rem" }}>
            {activeTab === "cases" && (
              casesQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              casesQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              (casesQuery.data ?? []).filter((c) => c.id !== currentCaseId).length === 0 ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                (casesQuery.data ?? [])
                  .filter((c) => c.id !== currentCaseId)
                  .slice(0, 5)
                  .map((c) => (
                    <div
                      key={c.id}
                      onClick={() => navigate(`/support/cases/${c.id}`)}
                      style={{
                        padding: "0.45rem 0.6rem",
                        border: "1px solid #e2e8f0",
                        borderRadius: "6px",
                        cursor: "pointer",
                        display: "flex",
                        justifyContent: "space-between",
                        alignItems: "center",
                        gap: "0.5rem"
                      }}
                    >
                      <div>
                        <strong><BidiText>{c.number}</BidiText></strong> — {c.subject}
                      </div>
                      <StatusBadge size="small" intent={caseStatusIntent(c.status)} label={translateStatus(t, c.status)} />
                    </div>
                  ))
              )
            )}

            {activeTab === "orders" && (
              ordersQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              ordersQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              (ordersQuery.data ?? []).length === 0 ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                (ordersQuery.data ?? []).slice(0, 5).map((o) => (
                  <div key={o.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                    <strong><BidiText>{o.number}</BidiText></strong> · {o.fulfillmentState} · <BidiText>{o.orderDate}</BidiText>
                  </div>
                ))
              )
            )}

            {activeTab === "invoices" && (
              invoicesQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              invoicesQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              (invoicesQuery.data ?? []).length === 0 ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                (invoicesQuery.data ?? []).slice(0, 5).map((inv) => (
                  <div key={inv.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                    <strong><BidiText>{inv.number ?? inv.invoiceNumber ?? "—"}</BidiText></strong> · <BidiText>{String(inv.totalAmount ?? "")} {inv.currencyCode ?? ""}</BidiText>
                  </div>
                ))
              )
            )}

            {activeTab === "payments" && (
              paymentsQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              paymentsQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              (paymentsQuery.data ?? []).length === 0 ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                (paymentsQuery.data ?? []).slice(0, 5).map((p) => (
                  <div key={p.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                    <strong><BidiText>{p.number ?? p.reference ?? p.id.slice(0, 8)}</BidiText></strong> · <BidiText>{String(p.amount)} {p.currencyCode}</BidiText> · {p.businessState ?? ""}
                  </div>
                ))
              )
            )}

            {activeTab === "service" && (
              serviceQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              serviceQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              ((serviceQuery.data?.requests.length ?? 0) === 0 && (serviceQuery.data?.equipment.length ?? 0) === 0) ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                <>
                  {(serviceQuery.data?.requests ?? []).slice(0, 3).map((r) => (
                    <div key={r.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                      <strong><BidiText>{r.requestNumber}</BidiText></strong> — {r.title} ({r.state})
                    </div>
                  ))}
                  {(serviceQuery.data?.equipment ?? []).slice(0, 3).map((eq) => (
                    <div key={eq.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                      <strong>{eq.productName ?? t("customer360.equipment")}</strong> · <BidiText>{eq.serialNumber ?? "—"}</BidiText>
                    </div>
                  ))}
                </>
              )
            )}

            {activeTab === "quality" && (
              qualityQuery.isLoading ? <LoadingState message={t("labels.loading")} /> :
              qualityQuery.isError ? <span style={{ color: "#64748b" }}>{t("customer360.permissionHidden")}</span> :
              (qualityQuery.data ?? []).length === 0 ? (
                <span style={{ color: "#64748b" }}>{t("labels.noData")}</span>
              ) : (
                (qualityQuery.data ?? []).slice(0, 5).map((q) => (
                  <div key={q.id} style={{ padding: "0.45rem 0.6rem", border: "1px solid #e2e8f0", borderRadius: "6px" }}>
                    <strong>{q.title}</strong> · {q.severity} ({q.state ?? t("statuses.Open")}) ·{" "}
                    <BidiText>{formatShortDateTime(new Date().toISOString(), i18n.language).slice(0, 0)}</BidiText>
                  </div>
                ))
              )
            )}
          </div>
        </div>
      )}
      </Surface>
    </div>
  );
}
