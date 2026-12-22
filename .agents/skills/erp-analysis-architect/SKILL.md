---
name: erp-analysis-architect
description: Design, audit, or implement backend Analysis capabilities in TODIR ERP when source ownership, financial truth, tenant/entity/branch isolation, snapshot reads, result/evidence contracts, or reusable analyzers are involved.
---

# TODIR Analysis architecture

Use this skill for backend Analysis work. It supplements, and never replaces, the repository root and backend manuals.

## Required reasoning

- Read the root and backend governance, the Analysis specification template, the owning module packs, and the actual owner contracts before changing a design.
- Keep source truth in its owning module. Analysis consumes a typed capability; it must not query another module's tables, `DbContext`, repository, or private HTTP endpoint.
- Make tenant, legal entity, and branch scope explicit. Model entity-wide, selected branches, and unassigned/branchless documents separately; an empty selection never means all branches.
- Treat finalized financial snapshots as immutable facts. Preserve document/line identity, signed correction semantics, net/tax/gross/discount/charge/rounding separately, and traverse typed correction lineage deterministically.
- For bulk reads require a read-only PostgreSQL `RepeatableRead` session with RLS context, stable snapshot/watermark, keyset cursor, cancellation, expiry, cursor validation, bounded pages (maximum 500), explicit document/line limits, and no N+1. A safety limit owned by one analyzer is not a shared platform limit.
- Preserve transaction currencies separately. Do not use current FX or silently turn missing conversion evidence into zero.
- Define completeness explicitly (`Complete`, `PartialWithWarnings`, `NotReady`) and fail closed for missing mandatory facts, unsupported snapshots, invalid or ambiguous lineage, and incomplete source coverage. Noncatalog/service lines remain in total metrics.
- Report source coverage independently for every selected channel on document pages, line pages, and the read-session aggregate. Preserve included, excluded, unsupported, unavailable, and unverified populations with counts, line counts, per-currency amounts, exclusions, warnings, boundary proof, and watermark state; never silently omit or zero-fill a channel.
- Model correction lineage with stable tenant/entity document identities and optional line identities. Traverse multi-level graphs deterministically, distinguish document-only from line-resolved evidence, and fail closed for missing, ambiguous, cyclic, or otherwise unproven mappings; relationship gross is never correction net.
- Accept authorization only from the existing trusted session/subject/membership/permission boundary. Query filters may narrow trusted entity/branch scope but never widen it; revalidate authorization at session and continuation boundaries, and treat cursors/fingerprints as continuation integrity only, never as grants.
- Classify `source_module = null` as `UnknownLegacyOrigin` unless trusted creation provenance proves `ConfirmedDirect`; keep eligible financial totals and suppress only provenance-dependent attribution or recommendations.
- Use privacy-minimal, source-owned historical customer display snapshots. Do not expose raw party evidence or PII, relabel historical facts from live Directory data, or drop financial totals because a display label is unavailable.
- Make recommendations deterministic, materiality-policy-driven, and evidence-backed. Reserve mandatory canonical evidence for every selected recommendation before sampling; deduplicate and enforce the hard evidence bound.
- Extend the shared Analysis lifecycle through a typed definition registry without changing existing Collections behavior or history contracts.
- Treat API contracts, permissions, auditability, and PII minimization as part of the analysis design. Analysis results are advisory and cannot execute ERP actions.

## Evidence discipline

For design-only work, report audited paths, decisions, unresolved owner approvals, and exact limitations. Do not claim runtime, database, build, or performance verification unless it was actually run after the final change. Keep the specification, evidence note, status, handoff, acceptance matrix, manifest, and checksums aligned.

## Frontend product boundary

Analysis APIs remain the authority for completeness, source coverage, attribution, financial values, recommendation materiality, suppression, and lifecycle state. The frontend must inherit trusted entity/branch context, avoid redundant company/date-basis/definition-version controls, and must not derive or repair financial truth client-side. It must render separate populated, no-data, incomplete, suppressed, disabled, and no-material states, preserve explicit user actions, and expose source-owned explanations in natural market language. Review is not acceptance unless the API lifecycle contract says so.

## Business-First Analysis, Decision Support and Resource Efficiency

### Business-first design

- Start from real business problems, operational decisions, preventable losses, and employee difficulties—not available columns or attractive charts.
- Every significant metric answers a practical business question. Every recommendation names the problem, supporting evidence, review action, responsible function, measurable benefit when supported, and limitations.
- Do not manufacture recommendations to fill a dashboard. Distinguish observed facts, calculated indicators, possible explanations, and proposed actions; do not claim unsupported causality.
- Help employees discover and resolve material exceptions with less repeated entry and fewer unnecessary approvals. Do not expose technical identifiers or raw database structures.

### Saved-result-first architecture

- Page visit, reload, navigation, or presentation filtering never initiates computation. Show the latest authorized, persisted compatible result from PostgreSQL.
- Only an explicit user Refresh/Update action requests extraction. A first-time empty state offers an explicit Start Analysis action.
- Keep the previous authorized result visible during refresh. Publish/switch only after atomic successful completion; failure or cancellation preserves the prior result.
- Prevent equivalent concurrent computations across browser sessions. A retry recovers its exact authorized intent; a new refresh is a new explicit intent.
- Keep immutable history with definition, filters, policy, scope, and source-cutoff identity. Never serve a result across tenant, entity, branch, warehouse, permission, or population scope.
- Do not auto-run on filter change. Apply local presentation filters only when they do not alter computation scope.

### Resource efficiency

- Render saved results promptly; disable unnecessary automatic refetch on remount, focus, and reconnect. Lightweight authorization/metadata reads must not extract source facts.
- Poll only active authorized job status and stop on terminal state. Load detail, recommendations, and evidence on demand with bounded pagination.
- Never download all source facts for browser aggregation. Use bounded owner sessions, stable keyset pagination, set-based queries, cancellation, and existing worker resource controls.
- Protect operational Sales, POS, Inventory, and Accounting workloads. Do not add Redis, services, Python, external AI, or a parallel data platform without separate authorization.

### Evidence and delivery efficiency

- Use the smallest sufficient representative fixtures and reuse valid evidence. Do not rerun unchanged successful workloads just to increase counts.
- Large-scale capacity certification is separate from functional correctness. Never trade stock conservation, financial accuracy, source completeness, isolation, authorization, or idempotency for speed.

## Analytical Product UX Standards

### REL-3 operational profile and performance boundary

For release reliability profiles, distinguish proposed workload assumptions, Product Owner approved targets, and measured results. Record authenticated concurrency, operation mix, record/attachment volume, resource sources, query counts, latency percentiles and errors with release identity. Reuse unchanged accepted performance evidence and do not rerun large collections or high-volume workloads locally to satisfy a staging gate. Investigate only measured bottlenecks; preserve owner truth, tenant/entity query scope and cache isolation. Local smoke is not a service commitment.

- An analytical workspace is a decision-support product, not a raw metric DTO renderer. A long, undifferentiated metric dump is not an accepted presentation.
- The first viewport communicates business scope, saved-result freshness and completeness, and the highest-priority actionable outcomes.
- Headline KPIs are semantic, distinct, and limited to three. A metric count or bounded sample does not establish unique entities or total population. Do not aggregate incompatible units, scopes, or currencies.
- Use charts only when the persisted contract supports a truthful comparison. Do not fabricate time series, identities, allocations, percentages, thresholds, or forecasts in the browser.
- A generic metric transport contract must not dictate the product experience. When required source facts lack business dimensions, add typed, backward-compatible, persisted projections to the saved result rather than rendering raw facts. Visual acceptance must prove populated decision support for the required decisions, not merely tabs, cards, and tables.
- Organize persisted facts into concise business tables and prioritize evidence-backed recommendations. Keep observed exposure, review state, and proposed action distinct from financial or operational execution.
- Use progressive disclosure for source coverage, limitations, technical metadata, evidence, and history while keeping material incompleteness visible beside affected facts.
- Presentation navigation and filters reuse the immutable saved result and never trigger analysis. Evidence/detail pages are loaded on demand under existing permissions.
- Populated Arabic RTL, English LTR, desktop, and mobile viewport screenshots must be captured from the real application after the final relevant change and visually inspected before UX acceptance.

For financial reconciliation evidence, compare balances only within an identical tenant, legal entity, transaction currency, accounting cutoff, and immutable control configuration. Sum all signed Subledger source contexts while counting each resolved Ledger role/configuration snapshot once; retain source-specific control references and surface malformed historical references as diagnostics. A test-only tax capability is financial fixture evidence, never statutory acceptance.
