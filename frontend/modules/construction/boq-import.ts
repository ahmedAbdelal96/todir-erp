export function isNonnegativeDecimal(value: string): boolean {
  return /^(?:\d+(?:\.\d*)?|\.\d+)$/.test(value);
}

// The server validates all data rows and resolves references. This reads only
// the header so users can choose source columns before requesting a preview.
export function importHeaders(source: string): string[] {
  const first = source.replace(/^\uFEFF/, "").split(/\r?\n/, 1)[0] ?? "";
  const delimiter = first.includes("\t") ? "\t" : ",";
  const result: string[] = [];
  let cell = "";
  let quoted = false;
  for (let index = 0; index < first.length; index++) {
    const char = first[index]!;
    if (char === '"') {
      if (quoted && first[index + 1] === '"') { cell += '"'; index++; }
      else quoted = !quoted;
    } else if (char === delimiter && !quoted) { result.push(cell.trim()); cell = ""; }
    else cell += char;
  }
  if (quoted) return [];
  result.push(cell.trim());
  return result.some(value => !value) || new Set(result).size !== result.length ? [] : result;
}
