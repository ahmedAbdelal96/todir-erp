import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  Dialog,
  ErrorState,
  LoadingState,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  TextField
} from "../../components/primitives/index.ts";
import { DateTimeDisplay, MoneyDisplay, StatusBadge } from "../../components/fields/index.ts";
import { changeLanguage, currentLanguage } from "../../core/i18n/i18n.ts";
import { AdminMfaStepUpDialog } from "../admin/components/admin-mfa-step-up-dialog.tsx";
import {
  controlPlaneApi,
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlaneCustomerSummary,
  type ControlPlaneTenantCommercialSummary,
  type TenantDataExportJob
} from "../admin/services/control-plane-api.ts";

export interface ExpiredTenantAdminPortalProps {
  readonly direction: "rtl" | "ltr";
  readonly initialSubscription: ControlPlaneTenantCommercialSummary;
  readonly onSignOut: () => void;
  readonly onHardBlocked: () => void;
}

export function ExpiredTenantAdminPortal({
  direction,
  initialSubscription,
  onSignOut,
  onHardBlocked
}: ExpiredTenantAdminPortalProps): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const language = currentLanguage();

  const [subscription] = useState<ControlPlaneTenantCommercialSummary>(initialSubscription);
  const [contact, setContact] = useState<ControlPlaneCustomerSummary | null>(null);
  const [contactLoading, setContactLoading] = useState(true);
  const [contactError, setContactError] = useState<string | null>(null);

  const [editContactOpen, setEditContactOpen] = useState(false);
  const [contactName, setContactName] = useState("");
  const [contactEmail, setContactEmail] = useState("");
  const [contactPhone, setContactPhone] = useState("");

  const [exportJob, setExportJob] = useState<TenantDataExportJob | null>(null);
  const [exportLoading, setExportLoading] = useState(true);
  const [exportError, setExportError] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  const exportKeyRef = useRef<string>(`exp-${crypto.randomUUID()}`);

  useEffect(() => {
    let cancelled = false;
    setContactLoading(true);
    setContactError(null);
    void controlPlaneApi
      .getTenantCommercialContact()
      .then((res) => {
        if (cancelled) return;
        setContact(res);
      })
      .catch((err) => {
        if (cancelled) return;
        if (extractControlPlaneErrorCode(err) === "tenant_access_blocked") {
          onHardBlocked();
          return;
        }
        setContactError(t(getControlPlaneErrorMessageKey(err)));
      })
      .finally(() => {
        if (!cancelled) setContactLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [onHardBlocked, t]);

  const tenantId = subscription.tenantId ?? "";

  useEffect(() => {
    if (!tenantId) { setExportLoading(false); return; }
    let cancelled = false;
    setExportLoading(true);
    setExportError(null);
    const controller = new AbortController();
    void controlPlaneApi
      .listTenantExports(tenantId, 5, controller.signal)
      .then((jobs) => {
        if (cancelled) return;
        setExportJob(jobs[0] ?? null);
      })
      .catch((err) => {
        if (cancelled || (err instanceof DOMException && err.name === "AbortError")) return;
        if (extractControlPlaneErrorCode(err) === "tenant_access_blocked") {
          onHardBlocked();
          return;
        }
        setExportError(t(getControlPlaneErrorMessageKey(err)));
      })
      .finally(() => { if (!cancelled) setExportLoading(false); });
    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [onHardBlocked, tenantId, t]);

  const pendingExportId = exportJob?.status === "Requested" || exportJob?.status === "Running" ? exportJob.id : null;
  useEffect(() => {
    if (!tenantId || !pendingExportId) return;
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;
    let stopped = false;
    const poll = async () => {
      try {
        const job = await controlPlaneApi.getTenantExport(tenantId, pendingExportId, controller.signal);
        if (stopped) return;
        setExportJob(job);
        setExportError(null);
        if (job.status !== "Requested" && job.status !== "Running") return;
      } catch (err) {
        if (stopped) return;
        if (extractControlPlaneErrorCode(err) === "tenant_access_blocked") { onHardBlocked(); return; }
        setExportError(t(getControlPlaneErrorMessageKey(err)));
      }
      timer = setTimeout(() => void poll(), 4000);
    };
    timer = setTimeout(() => void poll(), 4000);
    return () => { stopped = true; clearTimeout(timer); controller.abort(); };
  }, [tenantId, pendingExportId, onHardBlocked, t]);

  const requestExport = async () => {
    if (!tenantId) return;
    setExportError(null);
    setExportLoading(true);
    try {
      const job = exportJob?.status === "Failed" && exportJob.attempt < 3
        ? await controlPlaneApi.retryTenantExport(tenantId, exportJob.id)
        : await controlPlaneApi.requestTenantExport(tenantId, exportKeyRef.current);
      setExportJob(job);
      exportKeyRef.current = `exp-${crypto.randomUUID()}`;
    } catch (err) {
      const code = extractControlPlaneErrorCode(err);
      if (code === "auth.mfa_step_up_required") {
        setMfaPending(() => requestExport);
        return;
      }
      if (code === "tenant_access_blocked") {
        onHardBlocked();
        return;
      }
      setExportError(t(getControlPlaneErrorMessageKey(err)));
    } finally {
      setExportLoading(false);
    }
  };

  const refreshExportStatus = async () => {
    if (!tenantId) return;
    setExportError(null);
    setExportLoading(true);
    try {
      const updated = exportJob
        ? await controlPlaneApi.getTenantExport(tenantId, exportJob.id)
        : (await controlPlaneApi.listTenantExports(tenantId, 5))[0] ?? null;
      setExportJob(updated);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "tenant_access_blocked") {
        onHardBlocked();
        return;
      }
      setExportError(t(getControlPlaneErrorMessageKey(err)));
    } finally {
      setExportLoading(false);
    }
  };

  const downloadExport = async () => {
    if (!tenantId || !exportJob) return;
    setExportError(null);
    try {
      const { blob, fileName } = await controlPlaneApi.downloadTenantExport(tenantId, exportJob.id);
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = fileName;
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      URL.revokeObjectURL(url);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "tenant_access_blocked") {
        onHardBlocked();
        return;
      }
      setExportError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const saveContact = async (name: string, email: string, phone: string) => {
    if (!contact) return;
    setContactError(null);
    try {
      const updated = await controlPlaneApi.updateTenantCommercialContact({
        expectedVersion: contact.version,
        contactName: name,
        email: email.trim() || null,
        phone: phone.trim() || null
      });
      setContact(updated);
      setEditContactOpen(false);
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => () => saveContact(name, email, phone));
        return;
      }
      setContactError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  const planDisplayName =
    language.startsWith("ar") ? subscription.planNameAr || subscription.planName : subscription.planName;

  const canDownload =
    Boolean(exportJob?.fileId) &&
    (exportJob?.status === "Completed" || exportJob?.status === "Partial");

  return (
    <main
      dir={direction}
      data-testid="expired-tenant-admin-portal"
      style={{
        minHeight: "100vh",
        background: "var(--color-surface-page, #f0f4f8)",
        padding: "1.5rem"
      }}
    >
      <div style={{ maxWidth: "960px", margin: "0 auto", display: "flex", flexDirection: "column", gap: "1.25rem" }}>
        <header
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: "0.75rem",
            background: "var(--color-brand-primary, #102a43)",
            color: "#ffffff",
            padding: "1rem 1.25rem",
            borderRadius: "8px"
          }}
        >
          <div>
            <h1 style={{ margin: 0, fontSize: "1.2rem" }}>
              {t("controlPlane:expiredTenant.title")}
            </h1>
            <p style={{ margin: "0.2rem 0 0", fontSize: "0.85rem", color: "#cbd5e1" }}>
              {t("controlPlane:expiredTenant.subtitle")}
            </p>
          </div>
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <Button
              variant="secondary"
              size="compact"
              onClick={() => void changeLanguage(language === "ar" ? "en" : "ar")}
            >
              {language === "ar"
                ? t("common:language.switchToEnglish")
                : t("common:language.switchToArabic")}
            </Button>
            <Button variant="secondary" size="compact" onClick={onSignOut}>
              {t("common:shell.signOut")}
            </Button>
          </div>
        </header>

        <Alert variant="warning" title={t("controlPlane:expiredTenant.restrictedNoticeTitle")}>
          {t("controlPlane:expiredTenant.restrictedNoticeBody")}
        </Alert>

        <Surface title={t("controlPlane:expiredTenant.subscriptionTitle")}>
          <div
            style={{
              display: "grid",
              gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))",
              gap: "0.75rem"
            }}
          >
            <div>
              <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                {t("controlPlane:expiredTenant.planLabel")}
              </div>
              <div style={{ fontWeight: 600, marginTop: "0.2rem" }}>{planDisplayName}</div>
            </div>
            <div>
              <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                {t("controlPlane:expiredTenant.statusLabel")}
              </div>
              <div style={{ marginTop: "0.2rem" }}>
                <StatusBadge
                  label={t(`controlPlane:enums.termStatus.${subscription.status}`, {
                    defaultValue: subscription.status
                  })}
                  intent="danger"
                />
              </div>
            </div>
            <div>
              <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                {t("controlPlane:expiredTenant.validUntilLabel")}
              </div>
              <div style={{ fontWeight: 600, marginTop: "0.2rem" }}>
                <DateTimeDisplay value={subscription.validUntil} />
              </div>
            </div>
            {subscription.agreedAmount !== null &&
            subscription.agreedAmount !== undefined &&
            subscription.currencyCode ? (
              <div>
                <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:expiredTenant.agreedAmountLabel")}
                </div>
                <div style={{ fontWeight: 600, marginTop: "0.2rem" }}>
                  <MoneyDisplay
                    value={{
                      amount: String(subscription.agreedAmount),
                      currency: subscription.currencyCode
                    }}
                    displayCurrencyCode
                  />
                </div>
              </div>
            ) : null}
          </div>
        </Surface>

        <Surface
          title={t("controlPlane:expiredTenant.contactTitle")}
          headerActions={
            contact ? (
              <Button
                variant="secondary"
                size="compact"
                onClick={() => {
                  setContactName(contact.contactName);
                  setContactEmail(contact.email ?? "");
                  setContactPhone(contact.phone ?? "");
                  setEditContactOpen(true);
                }}
              >
                {t("controlPlane:expiredTenant.editContactAction")}
              </Button>
            ) : undefined
          }
        >
          {contactLoading ? (
            <LoadingState message={t("common:states.loading")} />
          ) : contactError ? (
            <ErrorState
              title={t("controlPlane:expiredTenant.contactTitle")}
              message={contactError}
            />
          ) : contact ? (
            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))",
                gap: "0.75rem"
              }}
            >
              <div>
                <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:expiredTenant.companyNameLabel")}
                </div>
                <div style={{ fontWeight: 600 }}>{contact.companyName || "—"}</div>
              </div>
              <div>
                <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:expiredTenant.contactNameLabel")}
                </div>
                <div style={{ fontWeight: 600 }}>{contact.contactName}</div>
              </div>
              <div>
                <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:expiredTenant.emailLabel")}
                </div>
                <div>{contact.email ? <BidiText>{contact.email}</BidiText> : "—"}</div>
              </div>
              <div>
                <div style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:expiredTenant.phoneLabel")}
                </div>
                <div>{contact.phone ? <BidiText>{contact.phone}</BidiText> : "—"}</div>
              </div>
            </div>
          ) : null}
        </Surface>

        <Surface
          title={t("controlPlane:expiredTenant.exportTitle")}
          headerActions={
            tenantId ? (
              <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
                <Button
                  variant="primary"
                  size="compact"
                  data-testid="request-partial-export-btn"
                  disabled={exportLoading || Boolean(pendingExportId)}
                  onClick={() => void requestExport()}
                >
                  {t(exportJob?.status === "Failed" && exportJob.attempt < 3
                    ? "controlPlane:expiredTenant.retryExportAction"
                    : exportJob ? "controlPlane:expiredTenant.newExportAction" : "controlPlane:expiredTenant.requestExportAction")}
                </Button>
                {exportJob || exportError ? (
                  <Button
                    variant="secondary"
                    size="compact"
                    disabled={exportLoading}
                    onClick={() => void refreshExportStatus()}
                  >
                    {t("common:actions.refresh")}
                  </Button>
                ) : null}
                {canDownload ? (
                  <Button
                    variant="primary"
                    size="compact"
                    data-testid="download-partial-export-btn"
                    onClick={() => void downloadExport()}
                  >
                    {t("controlPlane:expiredTenant.downloadExportAction")}
                  </Button>
                ) : null}
              </div>
            ) : undefined
          }
        >
          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            {exportJob?.status !== "Completed" ? (
              <Alert variant="warning" title={t("controlPlane:expiredTenant.partialExportWarningTitle")}>
                {t("controlPlane:expiredTenant.partialExportWarningBody")}
              </Alert>
            ) : null}
            {pendingExportId ? <p role="status">{t("controlPlane:expiredTenant.exportPending")}</p> : null}
            {exportLoading && !exportJob ? <p role="status">{t("common:states.loading")}</p> : null}

            {exportError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {exportError}
              </Alert>
            ) : null}

            {exportJob ? (
              <div style={{ display: "flex", flexDirection: "column", gap: "0.75rem" }}>
                <div style={{ display: "flex", gap: "0.75rem", flexWrap: "wrap", alignItems: "center" }}>
                  <StatusBadge
                    label={t(`controlPlane:expiredTenant.exportStatus.${exportJob.status}`, {
                      defaultValue: exportJob.status
                    })}
                    intent={
                      exportJob.status === "Completed"
                        ? "success"
                        : exportJob.status === "Partial"
                        ? "warning"
                        : exportJob.status === "Failed"
                          ? "danger"
                          : "info"
                    }
                  />
                  <span style={{ fontSize: "0.85rem", color: "var(--color-content-muted)" }}>
                    {t("controlPlane:expiredTenant.requestedAt")}:{" "}
                    <DateTimeDisplay value={exportJob.requestedAt} />
                  </span>
                  {exportJob.failureCode ? (
                    <span style={{ fontSize: "0.85rem", color: "var(--color-status-danger)" }}>
                      {t(getControlPlaneErrorMessageKey({ problemDetails: { code: exportJob.failureCode } }), {
                        defaultValue: t("controlPlane:expiredTenant.exportFailedMessage")
                      })}
                    </span>
                  ) : null}
                </div>

                {exportJob.coverage.length > 0 ? (
                  <div style={{ overflowX: "auto" }}>
                    <Table>
                      <TableHeader>
                        <TableRow>
                          <TableHead>{t("controlPlane:expiredTenant.coverageColumns.dataset")}</TableHead>
                          <TableHead>{t("controlPlane:expiredTenant.coverageColumns.module")}</TableHead>
                          <TableHead>{t("controlPlane:expiredTenant.coverageColumns.status")}</TableHead>
                          <TableHead>{t("controlPlane:expiredTenant.coverageColumns.records")}</TableHead>
                        </TableRow>
                      </TableHeader>
                      <TableBody>
                        {exportJob.coverage.map((item) => (
                          <TableRow key={`${item.ownerModule}-${item.datasetCode}`}>
                            <TableCell>
                              <BidiText>{item.datasetCode}</BidiText>
                            </TableCell>
                            <TableCell>
                              <BidiText>{item.ownerModule}</BidiText>
                            </TableCell>
                            <TableCell>
                              <StatusBadge
                                label={t(`controlPlane:expiredTenant.coverageStatus.${item.status}`, {
                                  defaultValue: item.status
                                })}
                                intent={item.status === "Included" ? "success" : "neutral"}
                              />
                            </TableCell>
                            <TableCell>{item.recordCount}</TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </div>
                ) : null}
              </div>
            ) : null}
          </div>
        </Surface>
      </div>

      <Dialog
        isOpen={editContactOpen}
        onOpenChange={setEditContactOpen}
        title={t("controlPlane:expiredTenant.editContactAction")}
        size="small"
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void saveContact(contactName, contactEmail, contactPhone);
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <TextField
            label={t("controlPlane:expiredTenant.contactNameLabel")}
            value={contactName}
            onChange={setContactName}
            required
          />
          <TextField
            label={t("controlPlane:expiredTenant.emailLabel")}
            value={contactEmail}
            onChange={setContactEmail}
          />
          <TextField
            label={t("controlPlane:expiredTenant.phoneLabel")}
            value={contactPhone}
            onChange={setContactPhone}
          />
          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={() => setEditContactOpen(false)}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="primary">
              {t("common:actions.save")}
            </Button>
          </div>
        </form>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPending)}
        onClose={() => setMfaPending(null)}
        onVerified={() => {
          const action = mfaPending;
          setMfaPending(null);
          if (action) void action();
        }}
      />
    </main>
  );
}
