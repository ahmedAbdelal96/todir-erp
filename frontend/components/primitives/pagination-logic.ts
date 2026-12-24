/** The explicit page count is authoritative for page-only API contracts. */
export function resolvePaginationPages(totalPages: number | undefined, totalItems: number | undefined, pageSize: number): number {
  const count = totalPages ?? (totalItems === undefined ? 1 : Math.ceil(totalItems / Math.max(1, pageSize)));
  return Number.isFinite(count) ? Math.max(1, Math.floor(count)) : 1;
}
