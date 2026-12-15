import React from "react";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { normalizeDecimalInput } from "../../../components/formatting/decimal-parser.ts";

export function DecimalField({ label, value, onChange, required = false }: { label: string; value?: string | undefined; onChange: (value: string) => void; required?: boolean }) {
  return <TextField label={label} value={value ?? ""} inputDir="ltr" inputMode="decimal" isRequired={required}
    onChange={next => onChange(normalizeDecimalInput(next))} />;
}
