import React, { useState } from "react";
import { Link } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { MoneyDisplay } from "../../../components/fields/money-display.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { Surface } from "../../../components/pages/surface.tsx";
import { ConstructionFrame, ConstructionState, QueryState, useConstructionScope, useConstructionText } from "../components/workspace.tsx";
import { constructionApi } from "../services/construction-api.ts";
import styles from "../construction.module.css";

export function ConstructionPortfolioPage() {
  const { entityId, scopeKey } = useConstructionScope();
  const text = useConstructionText();
  const [input, setInput] = useState("");
  const [search, setSearch] = useState("");
  const query = useQuery({
    queryKey: ["construction", scopeKey, "portfolio", search],
    queryFn: ({ signal }) => constructionApi.portfolio(entityId, search, signal),
    enabled: Boolean(entityId)
  });
  return <ConstructionFrame title={text("tasks.portfolio")}>
    <Surface variant="card" padding="normal">
      <div className={styles.stack}>
        <form className={styles.toolbar} onSubmit={event => { event.preventDefault(); setSearch(input.trim()); }}>
          <TextField label={text("actions.search")} value={input} onChange={setInput} />
          <Button type="submit">{text("actions.search")}</Button>
        </form>
        <QueryState loading={query.isPending} error={query.isError} retry={() => void query.refetch()} />
        {query.data && (query.data.length ? <Table density="compact" aria-label={text("tasks.portfolio")}>
          <TableHeader><TableRow>
            <TableHead>{text("fields.project")}</TableHead><TableHead>{text("fields.state")}</TableHead>
            <TableHead>{text("fields.sites")}</TableHead><TableHead>{text("fields.activePackages")}</TableHead>
            <TableHead>{text("fields.recordedActivities")}</TableHead><TableHead>{text("fields.certifiedDocuments")}</TableHead>
            <TableHead>{text("tasks.statements")}</TableHead>
          </TableRow></TableHeader>
          <TableBody>{query.data.map(item => <TableRow key={item.projectId}>
            <TableCell><div className={styles.stack}>
              <div><strong>{item.name}</strong> <bdi>{item.number}</bdi></div>
              {item.financialAccess && (item.financialValues?.length
                ? <details>
                    <summary>{text("fields.financialSummary")}</summary>
                    <div className={styles.stack}>{item.financialValues.map((value, index) => <div key={value.direction + value.currencyCode + index}>
                      <strong>{text("choices." + value.direction)} · {value.currencyCode}</strong>
                      <div>{text("fields.contractValue")} <MoneyDisplay value={value.contractValue == null ? null : { amount: String(value.contractValue), currency: value.currencyCode }} /></div>
                      <div>{text("fields.certifiedGross")} <MoneyDisplay value={{ amount: String(value.certifiedGross), currency: value.currencyCode }} /></div>
                      <div>{text("fields.certifiedNet")} <MoneyDisplay value={{ amount: String(value.certifiedNet), currency: value.currencyCode }} /></div>
                    </div>)}</div>
                  </details>
                : <span>{text("fields.financialNoRecords")}</span>)}
            </div></TableCell>
            <TableCell><ConstructionState state={item.state} /></TableCell>
            <TableCell>{item.sites}</TableCell><TableCell>{item.activePackages}</TableCell>
            <TableCell>{item.recordedActivities}</TableCell><TableCell>{item.certifiedDocuments}</TableCell>
            <TableCell><Link to={"/construction/statements?projectId=" + encodeURIComponent(item.projectId)}>{text("actions.details")}</Link></TableCell>
          </TableRow>)}</TableBody>
        </Table> : <p className={styles.empty}>{text(search ? "messages.noResults" : "messages.empty")}</p>)}
      </div>
    </Surface>
  </ConstructionFrame>;
}
