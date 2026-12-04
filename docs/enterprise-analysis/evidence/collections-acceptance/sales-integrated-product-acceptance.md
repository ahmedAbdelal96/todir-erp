# P5-SALES — Integrated product acceptance evidence

Date: 2026-12-04  
Status: **NOT COMPLETE**

## Supported development contract

The Sales Intelligence frontend uses the existing `/api/v1/analysis` surface and sends `code=sales-intelligence` for history. New runs use `DocumentDate`; persisted historical versions are rendered from their returned definition/date basis. The client uses the definition-scoped Sales permissions, exact Backend review decisions (`Accepted`, `Rejected`, `Deferred`), canonical `evidenceReferences`, explicit completeness states, separate currencies and nullable-safe fields. Historical labels do not call live Directory data.

## Fresh local gates

| Check | Result |
|---|---|
| `pnpm run typecheck` | PASS |
| `pnpm run test:frontend` | 319/319 PASS |
| `pnpm run architecture:frontend` | PASS |
| `pnpm run localization:verify` | PASS |
| `pnpm run api:drift` | PASS — 64 API paths |
| `pnpm --dir frontend build` | PASS |
| `dotnet build backend/Backend.sln --configuration Release --no-restore` | PASS — 0 warnings, 0 errors |
| `CommercialSalesAnalyzerTests` | 15/15 PASS |
| `CollectionsHygieneAnalyzerTests` | 7/7 PASS |
| `ArchitectureTests` | 23/23 PASS |

## Financial and runtime evidence retained

- Sales oracle (`01a23e5c-cc50-73a8-905c-5471ebc34333`): 2,200 EGP, six evidence rows, zero unresolved recommendation evidence references.
- Collections v3 Development Seed oracle (`01a23e5d-1ae8-7fe6-9db0-8362791502c8`): gross open/due/overdue debit 622,815 EGP; open credit 30,550 EGP; signed net open/due 592,265 EGP; exactly 39 evidence rows; exactly 35 recommendations; zero unresolved references.
- These runtime identifiers are prior accepted evidence and were not relabeled as fresh after the current frontend/history source change.

## Blocked gates

Docker Desktop processes exist, but `com.docker.service` is `Stopped`; Docker Engine `/version` and `/containers/json` return HTTP 500. The 127.0.0.1:15432 listener is owned by `com.docker.backend` and is not accepted as a proven PostgreSQL session. No shared volume was deleted, no business data was reset, credentials were not bypassed, and RLS was not weakened.

The full Analysis test project reported 22 passing tests and 14 environment-gated failures because the disposable runtime/admin connection variables were not available. Real-stack frontend Playwright, fresh API/worker publication, current history cursor isolation, permission revocation after the backend correction, mobile RTL/English inspection, and persisted review proof are therefore **NOT RUN**, not waived. Mocked browser fixtures may support contract development but do not satisfy this gate.

Remaining blockers are the environment recovery, two unchanged external Subledger latency failures, the unaccepted calibrated 100k local repetition, and owner decisions in the decision register. Production exposure and `MODULE COMPLETE` remain prohibited.
