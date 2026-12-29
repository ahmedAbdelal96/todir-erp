import React, { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ListPage } from "../../../components/pages/list-page.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { LoadingState } from "../../../components/primitives/loading-state.tsx";
import { EmptyState } from "../../../components/primitives/empty-state.tsx";
import { ErrorState } from "../../../components/primitives/error-state.tsx";
import { BidiText } from "../../../components/primitives/bidi-text.tsx";
import { useDevelopments , useRealEstateScope } from "../hooks/use-real-estate-queries.ts";
import { AuthorityBadge, useRealEstateErrorMessage } from "../components/real-estate-badges.tsx";
import { CreateDevelopmentDialog } from "../components/setup-dialogs.tsx";

export function DevelopmentsPage(): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const navigate = useNavigate();
  const scope = useRealEstateScope();
  const getErrorMessage = useRealEstateErrorMessage();
  const [createOpen, setCreateOpen] = useState(false);

  const canManage = scope.can("realestate.development.manage");
  const { data, isLoading, isError, error, refetch } = useDevelopments(scope.entityId);

  return (
    <>
      <ListPage
        title={t("tasks.developments")}
        subtitle={t("description")}
        primaryAction={canManage ? { label: t("actions.createDevelopment"), onPress: () => setCreateOpen(true) } : undefined}
        secondaryActions={<Button variant="secondary" onPress={() => refetch()}>{t("actions.refresh")}</Button>}
      >
        <Surface padding="none">
          {isLoading ? (
            <LoadingState message={t("messages.loading")} />
          ) : isError ? (
            <ErrorState title={t("messages.errorTitle")} message={getErrorMessage(error)} onRetry={() => refetch()} />
          ) : !data || data.length === 0 ? (
            <EmptyState
              title={t("messages.emptyDevelopments")}
              action={canManage ? <Button variant="primary" onPress={() => setCreateOpen(true)}>{t("actions.createDevelopment")}</Button> : undefined}
            />
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("fields.developmentCode")}</TableHead>
                  <TableHead>{t("fields.displayName")}</TableHead>
                  <TableHead>{t("fields.jurisdictionCode")}</TableHead>
                  <TableHead>{t("fields.authorityState")}</TableHead>
                  <TableHead>{t("actions.openWorkspace")}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.map(dev => (
                  <TableRow
                    key={dev.id}
                    onClick={() => navigate(`/real-estate-development/developments/${encodeURIComponent(dev.id)}`)}
                    style={{ cursor: "pointer" }}
                  >
                    <TableCell><BidiText>{dev.developmentCode}</BidiText></TableCell>
                    <TableCell>{dev.displayName}</TableCell>
                    <TableCell><BidiText>{dev.jurisdictionCode}</BidiText></TableCell>
                    <TableCell><AuthorityBadge status={dev.authorityState} /></TableCell>
                    <TableCell>
                      <Button
                        variant="secondary"
                        size="small"
                        onPress={() => navigate(`/real-estate-development/developments/${encodeURIComponent(dev.id)}`)}
                      >
                        {t("actions.openWorkspace")}
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </Surface>
      </ListPage>

      <CreateDevelopmentDialog entityId={scope.entityId} isOpen={createOpen} onClose={() => setCreateOpen(false)} />
    </>
  );
}
