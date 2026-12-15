import React, { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Button } from "../../../components/primitives/button.tsx";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../../components/primitives/table.tsx";
import { constructionApi } from "../services/construction-api.ts";
import { importHeaders } from "../boq-import.ts";
import { ReferencePicker } from "./reference-picker.tsx";
import { useConstructionScope, useConstructionText } from "./workspace.tsx";
import styles from "../construction.module.css";

const boqFields = ["description", "basis", "section", "unitCode", "quantity", "materialRate", "laborRate", "equipmentRate", "subcontractRate", "overheadRate", "sellingRate", "fixedAmount", "marginPercent", "markupPercent"] as const;
const openingFields = ["rowKey", "kind", "contractLine", "quantity", "amount", "currencyCode", "reference"] as const;

export function ConstructionImportDialog({ kind, initialProjectId, initialContractId, close, add }: {
  kind: "boq" | "opening"; initialProjectId: string; initialContractId?: string;
  close: () => void; add: (rows: Array<Record<string, string | null>>, projectId: string, contractId: string) => void;
}) {
  const text = useConstructionText();
  const { entityId } = useConstructionScope();
  const [projectId, setProjectId] = useState(initialProjectId);
  const [contractId, setContractId] = useState(initialContractId ?? "");
  const [source, setSource] = useState("");
  const [columns, setColumns] = useState<Record<string, string>>({});
  const [preview, setPreview] = useState<Awaited<ReturnType<typeof constructionApi.previewImport>> | null>(null);
  const [fileError, setFileError] = useState(false);
  const fields = kind === "boq" ? boqFields : openingFields;
  const headers = importHeaders(source);
  const reset = () => { setPreview(null); mutation.reset(); };
  const setSourceText = (value: string) => {
    setSource(value); reset();
    const available = importHeaders(value);
    const normalized = (s: string) => s.toLocaleLowerCase().replace(/[\s_-]/g, "");
    setColumns(Object.fromEntries(fields.flatMap(field => {
      const match = available.find(header => normalized(header) === normalized(field) || normalized(header) === normalized(text("fields." + field)));
      return match ? [[field, match]] : [];
    })));
  };
  const mutation = useMutation({
    mutationFn: () => constructionApi.previewImport(entityId, {
      kind, text: source, columns, ...(projectId ? { projectId } : {}), ...(contractId ? { contractId } : {})
    }),
    onSuccess: setPreview
  });
  const required = kind === "boq" ? ["description", "basis"] : ["rowKey", "kind"];
  const valid = Boolean((kind === "boq" || projectId) && headers.length && required.every(field => columns[field]));
  const hasErrors = Boolean(preview?.rows.some(row => row.errors.length));
  return <Dialog isOpen onClose={close} title={text(kind === "boq" ? "actions.paste" : "actions.pasteOpening")} size="large">
    <div className={styles.stack}>
      {kind === "opening" && !initialProjectId && <ReferencePicker kind="projects" label={text("fields.project")} value={projectId} required
        onChange={value => { setProjectId(value); setContractId(""); reset(); }} />}
      {kind === "opening" && <ReferencePicker kind="contracts" label={text("fields.contract")} value={contractId}
        projectId={projectId} onChange={value => { setContractId(value); reset(); }} />}
      <label>{text("fields.importFile")}
        <input type="file" accept=".csv,.tsv,.txt,text/csv,text/tab-separated-values,text/plain"
          onChange={async event => {
            const file = event.currentTarget.files?.[0];
            if (!file) return;
            if (file.size > 1_000_000 || !/\.(csv|tsv|txt)$/i.test(file.name)) { setFileError(true); return; }
            try { const content = await file.text(); setFileError(false); setSourceText(content); }
            catch { setFileError(true); }
          }} />
      </label>
      {fileError && <p role="alert">{text("messages.importFileError")}</p>}
      <TextArea label={text("fields.rows")} description={text("messages.importHint")} value={source}
        onChange={value => { setFileError(false); setSourceText(value); }} rows={6} />
      {headers.length > 0 && <div className={styles.grid}>
        {fields.map(field => <Select key={field} label={text("fields." + field)}
          options={[{ id: "__none__", label: text("messages.noColumn") }, ...headers.map(header => ({ id: header, label: header }))]} selectedKey={columns[field] ?? null}
          onSelectionChange={key => {
            setColumns(previous => {
              const next = { ...previous };
              if (key == null || key === "__none__") delete next[field]; else next[field] = String(key);
              return next;
            }); reset();
          }} />)}
      </div>}
      {preview && <Table density="compact" aria-label={text("fields.rows")}>
        <TableHeader><TableRow><TableHead>{text("fields.rowKey")}</TableHead><TableHead>{text("fields.description")}</TableHead>
          <TableHead>{text("fields.state")}</TableHead></TableRow></TableHeader>
        <TableBody>{preview.rows.map(row => <TableRow key={row.rowNumber}>
          <TableCell><bdi>{row.rowNumber}</bdi></TableCell>
          <TableCell>{row.values.description ?? row.values.rowKey ?? "—"}</TableCell>
          <TableCell>{row.errors.length ? text("messages.importRowError") : text("messages.importRowValid")}</TableCell>
        </TableRow>)}</TableBody>
      </Table>}
      {mutation.isError && <p role="alert">{text("messages.loadError")}</p>}
      <div className={styles.actions}>
        <Button variant="secondary" onPress={close}>{text("actions.cancel")}</Button>
        <Button variant="secondary" isDisabled={!valid} isLoading={mutation.isPending} onPress={() => mutation.mutate()}>{text("actions.validate")}</Button>
        <Button isDisabled={!preview?.rows.length || hasErrors} onPress={() => {
          if (preview && !hasErrors) { add(preview.rows.map(row => row.values), projectId, contractId); close(); }
        }}>{text("actions.import")}</Button>
      </div>
    </div>
  </Dialog>;
}
