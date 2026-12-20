# EOE-P0 Development Roadmap and Dependency Graph

The roadmap is dependency-driven. P0-R1 is this audit, decision closure, and execution-ready specification; no P1–P7 implementation was started.

| Phase | Focus | Exit evidence |
|---|---|---|
| P0 | Discovery, reconciliation, capability gaps, architecture, acceptance and first-mission specification | Durable docs, corrected assumptions, evidence classification, unresolved decisions, no product code |
| P1 | Responsibility-aware Purchasing requisition approval + durable in-app Notification/My Work | Real PostgreSQL/API/browser proof for owner-derived work, approval/version integrity, notification/read semantics, retry, authorization, and seed scenarios |
| P2 | Unified My Work and notification foundation expansion | Cross-module adapters, read/ack, claim/lease, dedupe, Unknown reconciliation, shell integration |
| P3 | Business policies, delegation, and operational exceptions | Effective-dated policies, substitutes, missing-owner cockpit, audit timeline |
| P4 | Operational productivity in existing modules | Owner-authorized bounded record search, truthful related-document navigation, verified print output, scoped saved filters, safe existing actions, and measured browser acceptance. P4 is COMPLETE within its approved scope. |
| P5 | Role workspaces, reporting, Analysis reconciliation, go-live cockpit | ACTIVE. Owner aggregates, role-aware Home and scoped browser evidence are implemented; population and populated-work acceptance gaps remain in the latest acceptance matrix/checkpoint. |
| P6 | External channels, mobile-responsive workflows, integrations | Communication boundary, mobile/browser acceptance, provider failure proofs |
| P7 | Production hardening and enterprise acceptance | Full gates, performance/security evidence, all required acceptance scenarios, Product Owner acceptance |

## Dependency graph

```text
P0 evidence + decisions
  ├─> API/OpenAPI drift correction + current Inventory baseline (complete as documentation/source evidence; Inventory mission remains separate)
  ├─> typed responsibility contract + fail-closed approval owner registry
  │     └─> P1 Purchasing owner adapter and routing exceptions
  ├─> notification occurrence/read/lease design
  │     └─> P1 in-app notification proof
  ├─> owner work-item contract
  │     └─> P1 bounded My Work proof
  └─> evidence and seed harness
        └─> P1 real-stack acceptance

P1 ─> P2 ─> P3
P2 + audit/trace contract ─> P4
P0 Analysis reconciliation + P2 work data ─> P5
P2/P3 + Communication boundary ─> P6
P1–P6 fresh evidence ─> P7
```

## R1 dependency decisions

- Replenishment is not on the P1 critical path. A future replenishment mission must first approve the owner, available-stock metric, threshold/UOM semantics, recovery/hysteresis, pending-supply treatment, and reconciliation policy.
- Inventory receipt and transfer remain existing owner capabilities under the concurrent Inventory mission. P1 may consume typed owner events/contracts but must not duplicate Inventory truth.
- P1 uses current Purchasing requisition routes and Platform Approval. The owner command remains authoritative; a notification click is never an approval shortcut.
- P1 uses durable in-app state and bounded polling. External channels, realtime transport, native push, and universal workflow configuration are P2/P6 concerns.

The graph intentionally keeps future modules out of the implementation path. Packs 30–32 remain deferred and are not dependencies for enterprise operational excellence.

EOE-P5 is not closed. Do not begin P6/P7 until the P5 acceptance matrix's remaining gates are reconciled with fresh evidence.

