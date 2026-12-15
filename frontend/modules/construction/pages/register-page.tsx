import React, { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Pagination } from "../../../components/primitives/pagination.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { collectionPermissions, writePermission } from "../routes.tsx";
import { constructionApi } from "../services/construction-api.ts";
import { ConstructionFrame, ConstructionState, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import type { ConstructionCollection } from "../types.ts";
import styles from "../construction.module.css";

export function ConstructionRegisterPage({ collection }: { collection: ConstructionCollection }) {
  const { entityId, scopeKey, can, canAll } = useConstructionScope();
  const text = useConstructionText();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1);
  const search = params.get("search") ?? "";
  const [input, setInput] = useState(search);
  useEffect(() => setInput(search), [search]);
  useEffect(() => {
    if (input === search) return;
    const timer = window.setTimeout(() => {
      setParams(previous => {
        const next = new URLSearchParams(previous);
        if (input.trim()) next.set("search", input.trim()); else next.delete("search");
        next.delete("page");
        return next;
      }, { replace: true });
    }, 300);
    return () => window.clearTimeout(timer);
  }, [input, search, setParams]);
  const query = useQuery({
    queryKey: ["construction", scopeKey, collection, { page, pageSize: 20, search }],
    queryFn: ({ signal }) => constructionApi.list(entityId, collection, { page, pageSize: 20, search }, signal),
    enabled: Boolean(entityId)
  });
  const write = writePermission(collection);
  const canManage = typeof write === "string" ? can(write) : canAll(...write.allOf);
  const create = () => navigate("/construction/" + collection + "/new");
  const items = query.data?.items ?? [];
  const setPage = (nextPage: number) => setParams(previous => {
    const next = new URLSearchParams(previous);
    if (nextPage === 1) next.delete("page"); else next.set("page", String(nextPage));
    return next;
  });
  return (
    <ConstructionFrame title={text("tasks." + collection)} actions={canManage && <Button onPress={create}>{text("actions.create") + " " + text("singular." + collection)}</Button>}>
      <Surface variant="card" padding="normal">
        <div className={styles.stack}>
          <div className={styles.toolbar}>
            <TextField label={text("actions.search")} value={input} onChange={setInput} />
            <Button variant="secondary" onPress={() => void query.refetch()}>{text("actions.refresh")}</Button>
          </div>
          <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />
          {query.isSuccess && (items.length ? (
            <>
              <Table density="compact" aria-label={text("tasks." + collection)}>
                <TableHeader><TableRow><TableHead>{text("fields.number")}</TableHead><TableHead>{text("fields.name")}</TableHead><TableHead>{text("fields.state")}</TableHead><TableHead>{text("actions.details")}</TableHead></TableRow></TableHeader>
                <TableBody>{items.map(item => (
                  <TableRow key={item.id}>
                    <TableCell><bdi>{item.number}</bdi></TableCell>
                    <TableCell>{item.name}</TableCell>
                    <TableCell><ConstructionState state={item.state} /></TableCell>
                    <TableCell><Button size="compact" variant="ghost" onPress={() => navigate("/construction/" + collection + "/" + item.id)}>{text("actions.details")}</Button></TableCell>
                  </TableRow>
                ))}</TableBody>
              </Table>
              <Pagination page={page} totalItems={query.data.totalCount} totalPages={Math.max(1, Math.ceil(query.data.totalCount / 20))} onPageChange={setPage} />
            </>
          ) : (
            <div className={styles.empty}>
              <p>{text(search ? "messages.noResults" : "messages.empty")}</p>
              {search ? <Button variant="secondary" onPress={() => setInput("")}>{text("actions.clear")}</Button>
                : canManage && <Button onPress={create}>{text("actions.create") + " " + text("singular." + collection)}</Button>}
            </div>
          ))}
        </div>
      </Surface>
    </ConstructionFrame>
  );
}
