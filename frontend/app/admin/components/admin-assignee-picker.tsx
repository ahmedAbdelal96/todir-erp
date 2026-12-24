import React, { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, ComboBox } from "../../../components/primitives/index.ts";
import { useControlPlaneAssignees } from "../hooks/use-control-plane-queries.ts";

interface Props {
  readonly operatorId: string;
  readonly permissionFingerprint: string;
  readonly enabled: boolean;
  readonly label: string;
  readonly value: string;
  readonly onChange: (identityId: string) => void;
  readonly emptyLabel: string;
  readonly selfLabel: string;
  readonly selectedLabel?: string | undefined;
}

export function AdminAssigneePicker({
  operatorId, permissionFingerprint, enabled, label, value, onChange, emptyLabel, selfLabel, selectedLabel
}: Props): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const [input, setInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [chosen, setChosen] = useState<{ id: string; label: string } | null>(null);
  useEffect(() => {
    const timer = setTimeout(() => { setPage(1); setSearch(input.trim()); }, 300);
    return () => clearTimeout(timer);
  }, [input]);
  const query = useControlPlaneAssignees(operatorId, permissionFingerprint, enabled, search, page);
  const options = useMemo(() => {
    const items = (query.data?.items ?? []).map((item) => ({ id: item.identityId, label: item.identityId === operatorId ? selfLabel : item.name }));
    if (!items.some((item) => item.id === operatorId)) items.unshift({ id: operatorId, label: selfLabel });
    if (value && !items.some((item) => item.id === value)) {
      const known = chosen?.id === value ? chosen.label : selectedLabel;
      if (known) items.unshift({ id: value, label: known });
    }
    return items;
  }, [chosen, operatorId, query.data, selectedLabel, selfLabel, value]);
  const totalPages = Math.max(1, Math.ceil((query.data?.totalCount ?? 0) / (query.data?.pageSize ?? 25)));
  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "0.4rem" }}>
      <ComboBox
        label={label}
        placeholder={t("controlPlane:operators.searchPlaceholder")}
        selectedKey={value || null}
        options={options}
        isLoading={query.isFetching}
        allowClear
        onInputChange={setInput}
        onSelectionChange={(key) => {
          const id = key === null ? "" : String(key);
          const item = options.find((option) => option.id === id);
          setChosen(item ?? null);
          onChange(id);
        }}
      />
      {query.isError ? <span role="alert">{t("common:states.error")}</span> : null}
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: "0.5rem" }}>
        <Button type="button" variant="secondary" size="compact" disabled={page <= 1 || query.isFetching} onClick={() => setPage((current) => current - 1)}>{t("common:pagination.previous")}</Button>
        <span>{t("common:pagination.page", { page })} / {totalPages}</span>
        <Button type="button" variant="secondary" size="compact" disabled={page >= totalPages || query.isFetching} onClick={() => setPage((current) => current + 1)}>{t("common:pagination.next")}</Button>
      </div>
      {!value ? <span style={{ fontSize: "0.8rem", color: "var(--color-content-muted)" }}>{emptyLabel}</span> : null}
    </div>
  );
}
