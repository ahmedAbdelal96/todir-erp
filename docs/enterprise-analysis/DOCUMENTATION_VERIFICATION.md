# Documentation verification

## Scope

The numbered documents preserve the P1 design record. The later P2 evidence package records the authorized Analysis foundation and Collections Hygiene implementation; it does not rewrite the historical P1 claims. Task-owned P2 changes are documented in `evidence/collections-acceptance/`, while unrelated Planning changes remain preserved.

## Checks required before delivery

- Confirm `git diff --check` has no whitespace errors.
- Parse `manifest.json` and confirm every P1 document listed exists.
- Recompute `CHECKSUMS.sha256` after the final documentation change and verify it.
- Validate relative Markdown links in the package; external links are informational only.
- Search for stale claims that Planning has no runtime owner, and for accidental claims that proposed Analysis routes/tables already exist.
- Review the acceptance matrix and approval brief for unsupported `APPROVED` claims.

## Evidence boundary

P0 evidence is linked, not recalculated or rewritten. Current P2 runtime facts are based on the disposable PostgreSQL/HTTP/browser evidence recorded in `evidence/collections-acceptance/`. The P1 design documents remain historical and their proposed-contract language is intentionally preserved; implementation evidence must be read from the P2 acceptance records.

## Final review rule

If any source, configuration or documentation changes after these checks, repeat the affected link, manifest, checksum and acceptance review before delivery.
