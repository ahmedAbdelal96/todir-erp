# EOE-P0 Development Roadmap and Dependency Graph

The roadmap is dependency-driven. P0 is this audit and design baseline; no P1–P7 implementation was started.

| Phase | Focus | Exit evidence |
|---|---|---|
| P0 | Discovery, reconciliation, capability gaps, architecture, acceptance and first-mission specification | Durable docs, corrected assumptions, evidence classification, unresolved decisions, no product code |
| P1 | First responsibility-aware Inventory/Purchasing vertical slice | Real PostgreSQL/API/browser proof for routing, work, notification, retry, authorization, and seed scenarios |
| P2 | Unified My Work and notification foundation expansion | Cross-module adapters, read/ack, claim/lease, dedupe, Unknown reconciliation, shell integration |
| P3 | Business policies, delegation, and operational exceptions | Effective-dated policies, substitutes, missing-owner cockpit, audit timeline |
| P4 | Global search, documents, printing, sharing, productivity | Permission-aware bounded search and traceable document/share workflows |
| P5 | Role workspaces, reporting, Analysis reconciliation, go-live cockpit | Role/responsibility workspace acceptance and evidence-backed intelligence |
| P6 | External channels, mobile-responsive workflows, integrations | Communication boundary, mobile/browser acceptance, provider failure proofs |
| P7 | Production hardening and enterprise acceptance | Full gates, performance/security evidence, all required acceptance scenarios, Product Owner acceptance |

## Dependency graph

```text
P0 evidence + decisions
  ├─> API/OpenAPI drift correction + current Inventory baseline
  ├─> typed responsibility contract
  │     └─> P1 owner adapters and routing exceptions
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

The graph intentionally keeps future modules out of the implementation path. Packs 30–32 remain deferred and are not dependencies for enterprise operational excellence.

