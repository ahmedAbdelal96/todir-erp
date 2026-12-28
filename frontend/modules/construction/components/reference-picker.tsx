import React, { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ComboBox } from "../../../components/primitives/combobox.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { constructionApi } from "../services/construction-api.ts";
import type { ConstructionReference } from "../types.ts";
import { useConstructionScope, useConstructionText } from "./workspace.tsx";

export type ReferenceKind = "projects" | "parties" | "units" | "sites" | "contracts" | "contract-lines" | "work-packages" | "estimates" | "payments" | "purchase-orders" | "purchase-order-lines" | "supplier-invoices" | "inventory-operations" | "project-cost-facts" | "project-owner-sources";

export function ReferencePicker({
  kind, label, value, onChange, role, projectId, siteId, contractId, purchaseOrderId, productVariantId, sourceModule, required = false, validationBehavior
}: {
  kind: ReferenceKind; label: string; value: string; onChange: (value: string) => void;
  role?: "Customer" | "Supplier"; projectId?: string; siteId?: string; contractId?: string; purchaseOrderId?: string; productVariantId?: string; required?: boolean;
  sourceModule?: "expenses" | "inventory"; validationBehavior?: "native" | "aria";
}) {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const [search, setSearch] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [selected, setSelected] = useState<ConstructionReference | undefined>();
  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(search), 300);
    return () => window.clearTimeout(timer);
  }, [search]);
  const enabled = Boolean(entityId) && (kind !== "contract-lines" || Boolean(contractId)) &&
    (kind !== "purchase-order-lines" || Boolean(purchaseOrderId)) &&
    (kind !== "supplier-invoices" || Boolean(projectId)) &&
    (kind !== "project-cost-facts" || Boolean(projectId)) &&
    (kind !== "project-owner-sources" || Boolean(projectId && sourceModule)) &&
    (kind !== "inventory-operations" || Boolean(productVariantId && projectId));
  const query = useQuery({
    queryKey: ["construction", scopeKey, "references", kind, role, projectId, siteId, contractId, purchaseOrderId, productVariantId, sourceModule, debouncedSearch],
    queryFn: ({ signal }) => constructionApi.references(entityId, kind, debouncedSearch, { role, projectId, siteId, contractId, purchaseOrderId, productVariantId, sourceModule }, signal),
    enabled
  });
  const options = [...(query.data ?? [])];
  useEffect(() => {
    if (!value) {
      if (selected) {
        setSelected(undefined);
        setSearch("");
      }
      return;
    }
    const current = options.find(option => option.id === value);
    if (current && selected?.id !== value) {
      setSelected(current);
      setSearch(current.name);
    }
  }, [value, options, selected?.id]);
  if (selected && selected.id === value && !options.some(option => option.id === value)) options.unshift(selected);
  const displayOptions = options.map(option => ({ id: option.id, label: option.name, description: option.code }));
  return (
    <div>
      <ComboBox
        label={label} selectedKey={value || null} options={displayOptions} isRequired={required} inputValue={search} showSearchHeader={false}
        {...(validationBehavior ? { validationBehavior } : {})}
        isDisabled={!enabled} isLoading={query.isFetching} onInputChange={next => {
          setSearch(next);
          const current = selected ?? options.find(option => option.id === value);
          if (value && current && next !== current.name && next !== current.name + " " + current.code) {
            setSelected(undefined);
            onChange("");
          }
        }}
        onSelectionChange={key => {
          const next = key == null ? "" : String(key);
          const option = options.find(item => item.id === next);
          setSelected(option);
          setSearch(option?.name ?? "");
          onChange(next);
        }}
      />
      {query.isError && <Button variant="ghost" size="compact" onPress={() => void query.refetch()}>{text("actions.retry")}</Button>}
    </div>
  );
}
