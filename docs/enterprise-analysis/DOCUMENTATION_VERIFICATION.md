# Documentation verification

## Scope

The numbered documents preserve the P1 design record. The later P2/P3 evidence package records the authorized Analysis foundation and Collections Hygiene implementation; it does not rewrite the historical P1 claims. Task-owned P2/P3 changes are documented in `evidence/collections-acceptance/`, while unrelated Planning changes remain preserved.

## Checks required before delivery

- Confirm `git diff --check` has no whitespace errors.
- Parse `manifest.json` and confirm every P1 document listed exists.
- Recompute `CHECKSUMS.sha256` after the final documentation change and verify it.
- Validate relative Markdown links in the package; external links are informational only.
- Search for stale claims that Planning has no runtime owner, and for accidental claims that proposed Analysis routes/tables already exist.
- Review the acceptance matrix and approval brief for unsupported `APPROVED` claims.
- Verify the P5-SALES-01 specification is linked from the package entry points, has a valid YAML header, and remains explicitly `NOT_READY_FOR_PRODUCTION_IMPLEMENTATION` until its owner approvals are closed.

## Evidence boundary

P0 evidence is linked, not recalculated or rewritten. Current P2/P3 runtime facts are based on the disposable PostgreSQL/HTTP/browser evidence recorded in `evidence/collections-acceptance/`. The P1 design documents remain historical and their proposed-contract language is intentionally preserved; current implementation evidence must be read from the Collections Pilot acceptance records.

## P3 verification note — 2026-11-30

The current acceptance record is [collections-business-acceptance.md](evidence/collections-acceptance/collections-business-acceptance.md) with machine-readable companion [collections-business-acceptance.json](evidence/collections-acceptance/collections-business-acceptance.json) and [final consistency correction evidence](evidence/collections-acceptance/collections-financial-consistency-correction.md). The engineering gate is `COMPLETE` with phase status `READY_FOR_FINANCE_OWNER_APPROVAL`; financial/domain owner approval is intentionally not asserted by this record.

## P5-SALES-01 verification note — 2026-12-03

The [Sales intelligence specification](SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md) is a documentation/readiness artifact only. Its source audit is based on the current Invoicing/Sales/Analysis code and contracts; it does not claim a runtime Sales analysis, new API, worker registration, frontend implementation, or production-capacity result. Recompute this document's link, manifest and checksum checks after any change to the specification or its owner decisions.

## Final review rule

If any source, configuration or documentation changes after these checks, repeat the affected link, manifest, checksum and acceptance review before delivery.
