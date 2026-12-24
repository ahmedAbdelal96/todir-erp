import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQueryClient } from "@tanstack/react-query";
import { Link, NavLink, Outlet, useLocation, useNavigate, useOutletContext } from "react-router-dom";
import { ApiError } from "../../../core/api/http-client.ts";
import { clearCsrfToken, logoutUser } from "../../../core/api/auth-service.ts";
import { changeLanguage, currentDirection, currentLanguage } from "../../../core/i18n/i18n.ts";
import { AuthView } from "../../auth/index.ts";
import { UserMenu } from "../../shell/user-menu.tsx";
import { useUserDisplayPreferences } from "../../shell/use-user-display-preferences.ts";
import { NetworkStatusBanner } from "../../../components/primitives/network-status-banner.tsx";
import { ErrorState, LoadingState, Button } from "../../../components/primitives/index.ts";
import {
  CheckCircleIcon,
  ChevronDownIcon,
  ClockIcon,
  FolderIcon,
  GlobeIcon,
  HomeIcon,
  LayersIcon,
  PaymentsIcon,
  ShieldCheckIcon,
  UsersIcon
} from "../../../components/primitives/icons.tsx";
import {
  getAdminPermissionFingerprint,
  getPermittedAdminDestinations,
  hasAdminPermission,
  resolveAdminLandingPath,
  type AdminNavIconKey
} from "../admin-navigation.ts";
import { controlPlaneApi, type ControlPlaneSession } from "../services/control-plane-api.ts";
import { controlPlaneKeys, useControlPlaneAlerts } from "../hooks/use-control-plane-queries.ts";

export interface AdminOutletContext {
  readonly operatorId: string;
  readonly permissions: readonly string[];
  readonly permissionFingerprint: string;
  readonly operatorEmail: string;
  readonly hasPermission: (permission: string) => boolean;
  readonly refreshSession: () => Promise<void>;
}

export function useAdminOutletContext(): AdminOutletContext {
  return useOutletContext<AdminOutletContext>();
}

export function AdminPermissionGuard({
  permission,
  children
}: {
  readonly permission: string;
  readonly children: React.ReactNode;
}): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { hasPermission } = useAdminOutletContext();
  if (!hasPermission(permission)) {
    return (
      <div style={{ padding: "2rem" }} data-testid="admin-permission-denied">
        <ErrorState
          title={t("controlPlane:shell.accessDeniedTitle")}
          message={t("controlPlane:shell.accessDeniedBody")}
        />
      </div>
    );
  }
  return <>{children}</>;
}

type AdminScreen = "loading" | "signed-out" | "authenticated" | "forbidden" | "error";

function renderNavIcon(icon: AdminNavIconKey): React.JSX.Element {
  switch (icon) {
    case "dashboard":
      return <HomeIcon size={18} />;
    case "inquiries":
      return <FolderIcon size={18} />;
    case "customers":
      return <UsersIcon size={18} />;
    case "plans":
      return <LayersIcon size={18} />;
    case "trials":
      return <ClockIcon size={18} />;
    case "subscriptions":
      return <CheckCircleIcon size={18} />;
    case "collections":
      return <PaymentsIcon size={18} />;
    case "operators":
      return <ShieldCheckIcon size={18} />;
    case "operations":
      return <ClockIcon size={18} />;
  }
}

export function AdminShell(): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const queryClient = useQueryClient();
  const location = useLocation();
  const navigate = useNavigate();

  const [screen, setScreen] = useState<AdminScreen>("loading");
  const [session, setSession] = useState<ControlPlaneSession | null>(null);
  const [operatorEmail, setOperatorEmail] = useState<string>(() => {
    try {
      return window.sessionStorage.getItem("erp.session.email") || "operator@todir.app";
    } catch {
      return "operator@todir.app";
    }
  });
  const [isSidebarCollapsed, setIsSidebarCollapsed] = useState(false);
  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);

  const displayPreferences = useUserDisplayPreferences(
    "control-plane",
    session?.operatorId ?? "anonymous",
    screen === "authenticated" && Boolean(session?.operatorId)
  );
  const theme = displayPreferences.preferences.theme;
  const density = displayPreferences.preferences.density;
  const language = currentLanguage();
  const direction = currentDirection();

  const loadSeqRef = useRef(0);

  const loadAdminSession = useCallback(async () => {
    const seq = ++loadSeqRef.current;
    setScreen("loading");
    try {
      const result = await controlPlaneApi.getSession();
      if (seq !== loadSeqRef.current) return;
      if (!result.operatorId || !Array.isArray(result.permissions) || result.permissions.length === 0) {
        queryClient.removeQueries({ queryKey: controlPlaneKeys.all });
        setSession(null);
        setScreen("forbidden");
        return;
      }
      setSession(result);
      setScreen("authenticated");
    } catch (err) {
      if (seq !== loadSeqRef.current) return;
      queryClient.removeQueries({ queryKey: controlPlaneKeys.all });
      setSession(null);
      if (err instanceof ApiError && err.status === 401) {
        setScreen("signed-out");
        return;
      }
      if (err instanceof ApiError && err.status === 403) {
        setScreen("forbidden");
        return;
      }
      setScreen("error");
    }
  }, [queryClient]);

  useEffect(() => {
    void loadAdminSession();
  }, [loadAdminSession]);

  useEffect(() => {
    setIsMobileNavOpen(false);
  }, [location.pathname]);

  useEffect(() => {
    if (screen !== "authenticated" || !session) return;
    if (location.pathname === "/admin" && !hasAdminPermission(session.permissions, "control_plane.dashboard.read")) {
      const fallback = resolveAdminLandingPath(session.permissions);
      if (fallback && fallback !== "/admin") {
        navigate(fallback, { replace: true });
      }
    }
  }, [location.pathname, navigate, screen, session]);

  async function signOut() {
    clearCsrfToken();
    try {
      await logoutUser();
    } catch {
      // Clear local operator state even if session already expired
    }
    queryClient.removeQueries({ queryKey: controlPlaneKeys.all });
    setSession(null);
    setScreen("signed-out");
  }

  const permittedDestinations = useMemo(
    () => (session ? getPermittedAdminDestinations(session.permissions) : []),
    [session]
  );

  const permissionFingerprint = useMemo(
    () => (session ? getAdminPermissionFingerprint(session.permissions) : "none"),
    [session]
  );

  const alertsBadgeQuery = useControlPlaneAlerts(
    session?.operatorId ?? "",
    permissionFingerprint,
    1,
    1,
    screen === "authenticated" && Boolean(session?.operatorId)
  );
  const unreadAlertCount = alertsBadgeQuery.data?.unreadCount ?? 0;

  const outletContext = useMemo<AdminOutletContext | null>(() => {
    if (!session) return null;
    return {
      operatorId: session.operatorId,
      permissions: session.permissions,
      permissionFingerprint,
      operatorEmail,
      hasPermission: (permission: string) => hasAdminPermission(session.permissions, permission),
      refreshSession: loadAdminSession
    };
  }, [loadAdminSession, operatorEmail, permissionFingerprint, session]);

  if (screen === "loading") {
    return (
      <main
        dir={direction}
        style={{
          minHeight: "100vh",
          display: "grid",
          placeItems: "center",
          background: "var(--color-surface-page, #f0f4f8)",
          padding: "2rem"
        }}
      >
        <LoadingState message={t("controlPlane:shell.loadingSession")} />
      </main>
    );
  }

  if (screen === "signed-out") {
    return (
      <AuthView
        onAuthenticated={(email) => {
          setOperatorEmail(email);
          try {
            window.sessionStorage.setItem("erp.session.email", email);
          } catch {
            // Ignore storage errors
          }
          void loadAdminSession();
        }}
      />
    );
  }

  if (screen === "forbidden") {
    return (
      <main
        dir={direction}
        data-testid="admin-access-denied"
        style={{
          minHeight: "100vh",
          display: "grid",
          placeItems: "center",
          background: "var(--color-surface-page, #f0f4f8)",
          padding: "2rem"
        }}
      >
        <div style={{ maxWidth: "34rem", width: "100%", display: "flex", flexDirection: "column", gap: "1rem" }}>
          <ErrorState
            title={t("controlPlane:shell.accessDeniedTitle")}
            message={t("controlPlane:shell.accessDeniedBody")}
          />
          <div style={{ display: "flex", justifyContent: "center", gap: "0.75rem", flexWrap: "wrap" }}>
            <Link to="/" style={{ textDecoration: "none" }}>
              <Button variant="secondary">{t("controlPlane:shell.backToErp")}</Button>
            </Link>
            <Button variant="primary" onClick={() => void signOut()}>
              {t("common:shell.signOut")}
            </Button>
          </div>
        </div>
      </main>
    );
  }

  if (screen === "error" || !outletContext || !session) {
    return (
      <main
        dir={direction}
        style={{
          minHeight: "100vh",
          display: "grid",
          placeItems: "center",
          background: "var(--color-surface-page, #f0f4f8)",
          padding: "2rem"
        }}
      >
        <ErrorState
          title={t("controlPlane:shell.sessionErrorTitle")}
          message={t("controlPlane:shell.sessionErrorBody")}
          onRetry={() => void loadAdminSession()}
        />
      </main>
    );
  }

  return (
    <div
      className="todir-app-shell"
      dir={direction}
      data-theme={theme}
      data-density={density}
      data-sidebar-collapsed={isSidebarCollapsed ? "true" : "false"}
      data-testid="admin-shell"
    >
      <header
        className="topbar"
        style={{
          height: "auto",
          minHeight: "60px",
          paddingBlock: "0.5rem",
          display: "flex",
          alignItems: "center",
          justifyContent: "space-between",
          flexWrap: "wrap",
          gap: "0.5rem"
        }}
      >
        <div
          className="topbar-brand-group"
          style={{
            display: "flex",
            alignItems: "center",
            gap: "0.625rem",
            flexWrap: "wrap",
            minWidth: 0
          }}
        >
          <button
            type="button"
            className="sidebar-toggle-btn"
            aria-label={t(isSidebarCollapsed ? "common:shell.expandSidebar" : "common:shell.collapseSidebar")}
            aria-expanded={!isSidebarCollapsed}
            onClick={() => {
              if (window.innerWidth <= 900) {
                setIsMobileNavOpen((prev) => !prev);
              } else {
                setIsSidebarCollapsed((prev) => !prev);
              }
            }}
          >
            <ChevronDownIcon size={16} className="sidebar-toggle-icon" />
          </button>

          <Link to="/admin" className="brand-link" style={{ display: "flex", alignItems: "center", gap: "0.625rem", textDecoration: "none", color: "#ffffff" }}>
            <span
              style={{
                width: "30px",
                height: "30px",
                borderRadius: "8px",
                background: "var(--color-brand-primary, #2563eb)",
                display: "grid",
                placeItems: "center",
                fontWeight: 800,
                fontSize: "0.9375rem"
              }}
            >
              T
            </span>
            <span style={{ fontWeight: 700, fontSize: "0.9375rem", whiteSpace: "nowrap" }}>
              {t("controlPlane:brand.workspaceName")}
            </span>
          </Link>

          <span
            style={{
              display: "inline-flex",
              alignItems: "center",
              gap: "0.35rem",
              padding: "0.2rem 0.6rem",
              borderRadius: "9999px",
              fontSize: "0.75rem",
              fontWeight: 600,
              backgroundColor: "rgba(255, 255, 255, 0.14)",
              color: "#e2e8f0",
              whiteSpace: "nowrap"
            }}
          >
            <ShieldCheckIcon size={14} />
            {t("controlPlane:brand.sellerPlaneBadge")}
          </span>
        </div>

        <div
          className="topbar-controls"
          style={{
            display: "flex",
            flexDirection: "row",
            alignItems: "center",
            gap: "0.5rem",
            flexShrink: 0
          }}
        >
          <Link
            to="/admin/alerts"
            data-testid="admin-alerts-bell"
            aria-label={t("controlPlane:alertsPage.title")}
            style={{
              display: "inline-flex",
              alignItems: "center",
              gap: "0.35rem",
              padding: "0.35rem 0.65rem",
              borderRadius: "6px",
              background: "rgba(255, 255, 255, 0.12)",
              color: "#ffffff",
              textDecoration: "none",
              fontSize: "0.8rem",
              fontWeight: 600,
              whiteSpace: "nowrap"
            }}
          >
            <span>{t("controlPlane:nav.alerts")}</span>
            {unreadAlertCount > 0 ? (
              <span
                data-testid="admin-alerts-unread-badge"
                style={{
                  background: "#ef4444",
                  color: "#ffffff",
                  borderRadius: "9999px",
                  padding: "0.05rem 0.45rem",
                  fontSize: "0.75rem",
                  fontWeight: 700
                }}
              >
                {unreadAlertCount}
              </span>
            ) : null}
          </Link>

          <button
            type="button"
            className="topbar-lang-btn"
            data-testid="admin-language-toggle"
            aria-label={language === "ar" ? t("common:language.switchToEnglish") : t("common:language.switchToArabic")}
            onClick={() => void changeLanguage(language === "ar" ? "en" : "ar")}
          >
            <GlobeIcon size={14} style={{ color: "#93c5fd" }} />
            <span className="topbar-lang-label">
              {language === "ar" ? t("common:language.switchToEnglish") : t("common:language.switchToArabic")}
            </span>
          </button>

          <UserMenu
            userName={t("controlPlane:brand.operatorLabel")}
            userEmail={operatorEmail}
            onToggleLanguage={() => void changeLanguage(language === "ar" ? "en" : "ar")}
            theme={theme}
            onToggleTheme={() => displayPreferences.update({ theme: theme === "default" ? "dark" : "default" })}
            density={density}
            onToggleDensity={() => displayPreferences.update({ density: density === "comfortable" ? "compact" : "comfortable" })}
            onOpenShortcuts={() => undefined}
            onSignOut={() => void signOut()}
          />
        </div>
      </header>

      <NetworkStatusBanner />

      <div className="layout">
        <aside
          id="admin-sidebar"
          className="sidebar"
          aria-label={t("common:accessibility.mainNavigation")}
          data-mobile-open={isMobileNavOpen ? "true" : "false"}
        >
          <section className="sidebar-section sidebar-modules-section">
            <nav aria-label={t("controlPlane:brand.workspaceName")} data-testid="admin-sidebar-nav">
              {permittedDestinations.map((dest) => {
                const isActive =
                  dest.path === "/admin"
                    ? location.pathname === "/admin"
                    : location.pathname === dest.path || location.pathname.startsWith(`${dest.path}/`);
                return (
                  <NavLink
                    key={dest.id}
                    to={dest.path}
                    end={dest.path === "/admin"}
                    className={`sidebar-link${isActive ? " active" : ""}`}
                    style={{
                      display: "flex",
                      alignItems: "center",
                      gap: "0.75rem",
                      padding: "0.625rem 0.875rem",
                      borderRadius: "var(--radius-md, 0.375rem)",
                      textDecoration: "none",
                      fontSize: "0.875rem",
                      fontWeight: isActive ? 600 : 500,
                      color: isActive ? "#ffffff" : "var(--color-content-secondary, #334e68)",
                      backgroundColor: isActive ? "var(--color-navy-900, #102a43)" : "transparent",
                      marginBottom: "0.25rem"
                    }}
                  >
                    {renderNavIcon(dest.icon)}
                    {!isSidebarCollapsed && <span className="sidebar-link-label">{t(dest.labelKey as never)}</span>}
                  </NavLink>
                );
              })}
            </nav>
          </section>
        </aside>

        <main className="content" data-testid="admin-main-content">
          {permittedDestinations.length === 0 ? (
            <ErrorState
              title={t("controlPlane:shell.noPermittedWorkspaceTitle")}
              message={t("controlPlane:shell.noPermittedWorkspaceBody")}
            />
          ) : (
            <Outlet context={outletContext} />
          )}
        </main>
      </div>
    </div>
  );
}
