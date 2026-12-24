import React from "react";
import { useQuery } from "@tanstack/react-query";
import { constructionApi } from "../services/construction-api.ts";
import { useConstructionScope, useConstructionText } from "./workspace.tsx";
import type { ReferenceKind } from "./reference-picker.tsx";

export function ReferenceLabel({ kind, id, contractId }: { kind: ReferenceKind; id?: string | null; contractId?: string }) {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const query = useQuery({
    queryKey: ["construction", scopeKey, "reference-label", kind, contractId],
    queryFn: ({ signal }) => constructionApi.references(entityId, kind, "", contractId ? { contractId } : {}, signal),
    enabled: Boolean(entityId && id)
  });
  const loadingLabel = text("messages.loading");
  const unavailableLabel = text("messages.noValue");
  if (!id) return <>—</>;
  if (query.isPending) return <>{loadingLabel}</>;
  const option = query.data?.find(item => item.id === id);
  if (!option) return <>{unavailableLabel}</>;
  if (kind === "payments" && option.code) return <><bdi>{option.code}</bdi> · {option.name}</>;
  return <>{option.name}</>;
}
