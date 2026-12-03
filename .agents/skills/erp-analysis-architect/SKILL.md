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
- Make recommendations deterministic, materiality-policy-driven, and evidence-backed. Reserve mandatory canonical evidence for every selected recommendation before sampling; deduplicate and enforce the hard evidence bound.
- Extend the shared Analysis lifecycle through a typed definition registry without changing existing Collections behavior or history contracts.
- Treat API contracts, permissions, auditability, and PII minimization as part of the analysis design. Analysis results are advisory and cannot execute ERP actions.

## Evidence discipline

For design-only work, report audited paths, decisions, unresolved owner approvals, and exact limitations. Do not claim runtime, database, build, or performance verification unless it was actually run after the final change. Keep the specification, evidence note, status, handoff, acceptance matrix, manifest, and checksums aligned.
