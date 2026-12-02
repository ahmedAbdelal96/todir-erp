# Backend engineering operating manual

Read the repository root `AGENTS.md` first. This file governs backend work and is sufficient, together with the root, to take an approved module from discovery to `BACKEND COMPLETE`.

Never create a new file or folder whose basename contains `todir` in any casing; backend names must describe responsibility rather than product branding.

## 0. Backend map

```text
backend/
├── Api/            # HTTP host and composition root
├── Worker/         # Consumers, scheduled jobs, and long-running work
├── DbMigrator/     # Controlled migration execution
├── Core/           # Platform Kernel and reusable technical capabilities
├── Modules/        # Business modules and owned contracts/persistence
├── Shared/         # Small genuinely shared technical concepts
└── Tests/          # Architecture, Core, Integration, Security, and module tests
```

`Api/` owns startup, middleware, authentication/authorization wiring, OpenAPI, health, and module registration; it is not a business-logic location. `Worker/` owns message consumers, scheduled jobs, external async processing, and long-running work; domain rules remain in the owning module. `DbMigrator/` owns controlled, ordered migration execution; production API startup must not blindly migrate. All backend database assets live under `DbMigrator/Database/`; `ops/database` is forbidden. `Core/` owns platform capabilities and never depends on business modules. `Shared/` is reserved for small approved technical concepts such as primitives, contracts, and building blocks; business concepts such as Customer, Product, Invoice, Employee, or Warehouse stay in their modules. `Tests/` protects all boundaries and runtime behavior.

The approved backend technology is the existing ASP.NET Core/.NET modular monolith, PostgreSQL, REST/JSON/OpenAPI, MassTransit/RabbitMQ, Quartz where approved, and the existing host/migration topology. Do not add parallel infrastructure.

## 0.1 Performance and scalability foundation

Performance decisions are evidence-led and local-first. Use the checked-in `backend/Tests/Performance/platform-performance-benchmark.ps1` only with a disposable `todir_perf_*` database, and record commit, seed, endpoint, concurrency, p50/p95/p99, errors, pool settings, and service state. A benchmark is diagnostic evidence, not a production capacity promise.

Critical list, report, and financial queries must be bounded, tenant/legal-entity scoped, server-paginated where applicable, and reviewed with `EXPLAIN (ANALYZE, BUFFERS)` on isolated representative data. Avoid N+1 authorization or database work, per-row permission queries, unbounded exports, and long transactions. Add indexes only with a query-plan reason and a migration/rollback consideration.

Request-scoped reuse is permitted only for immutable-in-request derived data and must retain tenant, membership, legal-entity, branch, permission-version, and invalidation boundaries. Authorization, financial truth, inventory availability, idempotency, Outbox, and Inbox state remain PostgreSQL-authoritative. Do not add Redis, read replicas, partitioning, a search cluster, or a global worker-concurrency rewrite without a new measured decision record.

MassTransit/RabbitMQ tuning must preserve publisher confirmation, quorum queues, Inbox uniqueness, retry, and durable business outcomes. Tune one consumer at a time from backlog age, processing duration, duplicate/error counters, and database-pool pressure; broker delivery alone is not acceptance proof. Metrics use bounded dimensions and never expose tenant IDs, document IDs, SQL text, or search values.

### Shared Communication boundary

External communication transport is a Platform Kernel capability. Business modules consume the provider-neutral contracts under `Shared.Contracts.Communication`; they must not reference Meta, Twilio, SMTP, provider webhook payloads, provider credentials, or provider delivery enums. Account configuration stores secret references only. Provider calls occur after durable operation persistence, use stable idempotency keys, and represent uncertain outcomes explicitly. Platform Notifications remains the authority for notification intent and preferences; Communication owns transport and delivery evidence. Support is a consumer, not the owner, so Communication must remain usable when Support is disabled or not entitled.

### Analysis production-readiness governance

For Analysis job changes, preserve the PostgreSQL durable queue as the authority, tenant-scoped admission and fairness, idempotent acknowledgement, lease fencing, cooperative cancellation, lifecycle/entitlement revalidation before publication, and fail-closed source/evidence completeness. Any new worker role must register every module dependency required by its composition root and expose a readiness result that reflects disabled or unavailable processing. Database functions used by job claim/lease paths must not remain executable by PUBLIC. Additive API fields must be safe by default and must not expose failure detail, stack traces, tenant identifiers, SQL, or secrets. Validate both a fresh template0 database and an existing-schema forward upgrade; never mutate an applied baseline checksum.

## 1. New module start checklist

Before writing code, record answers to these questions in the work plan or approved module documentation:

1. What business problem does this module solve?
2. Who owns its domain data, and what does it explicitly not own?
3. What modules does it depend on and what modules depend on it?
4. What are the key aggregates/entities and their identities?
5. What lifecycle states and allowed transitions exist?
6. What invariants must always hold?
7. Which operations require one transaction?
8. Which events/integrations exist and which are immediate versus asynchronous?
9. What data is tenant-owned, legal-entity-scoped, global, or reference data?
10. What historical data must remain immutable and how are corrections represented?
11. What searches, lists, sorts, filters, and projections are required?
12. What volumes, concurrency, retention, and operational workloads are realistic?

Ordinary implementation, workflow, and UX-support decisions belong to the Senior Agent and are not a reason to stop or ask the user. Escalate only a materially unresolved locked business, accounting, legal, security, or architecture decision; state the exact gap and continue independent work. Before module work, read the exact current module pack under `docs/modules/`, the Platform Kernel pack, master blueprint, production engineering baseline, relevant ADRs, and actual backend/OpenAPI contracts.

### Mandatory canonical Module Pack gate

Backend work must begin from the exact current module pack under `docs/modules/`. Record the pack path and reconcile its documented business purpose, domain model, ownership boundaries, workflows, lifecycle transitions, invariants, permissions intent, integrations, edge cases, MVP scope, deferred scope, development seed scenarios, acceptance scenarios, and Definition of Done against the current database, backend implementation, tests, and development seed. The Module Pack is the authority for **WHAT** and **WHY**; this manual is the authority for **HOW**.

Implement every documented backend capability that is in scope, including missing work discovered during reconciliation. Preserve the documented module ownership, invariants, tenant boundaries, transaction semantics, and cross-module contracts. Add realistic, deterministic development seed coverage for every user-visible scenario required by the pack. A passing build, existing API, or passing current tests is not enough for `BACKEND COMPLETE`; that status requires documented backend scope and seed coverage to be complete, or each uncovered item to be explicitly deferred by the Product Owner with its reason and impact recorded. Do not invent behavior or silently reinterpret an unclear requirement; report the exact unresolved documentation or contract gap.

### Backend ownership and evidence loop

Apply the root Senior Product Architect, Senior Product Designer, Senior Software / Systems Architect, Senior Developer / Engineer, and QA / Integration Owner directive to backend work, with particular ownership of domain, data, API, security, and runtime correctness. Apply this ownership and evidence loop to every future backend task, including defect fixes, migrations, API contracts, security, messaging, integration, and operational changes. Do not return partial progress for a solvable in-scope defect: discover, fix, verify, inspect, and repeat. Verify the affected behavior with the relevant backend gates; a full module completion claim still requires the complete documented backend scope and gates.

Own the documented backend business scope, not merely the endpoints that today's frontend calls. Reconcile each required workflow against domain rules, lifecycle and invariants, PostgreSQL schema and constraints/indexes, RLS and permissions, repositories, services, APIs/contracts, migrations, Development Seed, integration and audit/event behavior, automated tests, and real runtime results. Use the root coverage matrix to record a PASS/FAIL for every required capability. Diagnose and correct defects in these owned layers, then rerun the affected flow and required gates; do not hand ordinary failures back to the user as a request for the next fix.

For each backend workflow, derive its critical persisted-state, financial, authorization, isolation, retry, idempotency, and concurrency scenarios before implementation. Implement the workflow and its meaningful tests together, then continue to the next unfinished requirement in the same mission. A passing endpoint, build, migration, or one vertical slice is not a backend delivery boundary. Maintain the applicable mission checkpoint in existing engineering documentation and resume from it after interruption.

Make normal engineering choices within the approved business and architecture model. If an API or seed scenario needed by a documented user task is missing, implement it in the backend mission instead of narrowing the documented scope. For product ambiguity, inspect the employee's actual workflow and relevant market patterns when useful, while preserving the Module Pack's locked ownership, financial, security, and lifecycle decisions. Escalate only a material unresolved business or architectural choice; continue independent work meanwhile.

## 2. Physical module structure

Use only folders that contain real responsibility:

```text
Controllers/
Services/
Repositories/
Entities/
DTOs/
Validators/
Data/
Permissions/
Events/
```

Do not create empty folders or introduce `Application/`, `Infrastructure/`, `Features/`, `Commands/`, `Queries/`, `Handlers/`, `UseCases/`, or `Abstractions/` trees by default. An additional folder requires a concrete approved responsibility. The default flow is `Controller → Service → Repository → Data/Database`; entities protect domain invariants.

## 3. Domain modeling

Entities represent real business concepts, not only database rows. Define identity, lifecycle, allowed transitions, required and optional facts, invariants, uniqueness, activation/deactivation or cancellation behavior, and historical requirements. Prefer behavior-rich entities where state transitions matter; do not create public-setter data bags. Keep HTTP, DTO transport, repository access, and persistence orchestration out of entities.

A module is a coherent capability across domain, application workflow, persistence, API/contracts, permissions, tests, operations, and documentation. Do not copy policy between modules. Do not use a customer fork or an ownership bypass.

## 4. Database design order

Design in this order:

```text
business model
→ data ownership
→ conceptual relationships
→ logical model
→ normalization
→ physical PostgreSQL schema
→ constraints
→ indexes
→ transaction/concurrency design
→ query/access design
→ controlled migration
```

Never begin by creating EF entities blindly. Each module owns its PostgreSQL schema/data. A business module must not write another module's schema or use its `DbContext`, repositories, or tables. Cross-module foreign keys are forbidden unless an explicit architecture decision approves them; stable identifiers and contracts are the normal boundary. Do not sacrifice module ownership for a convenient SQL join.

## 5. Normalization and source of truth

Default to a sound 3NF-style relational model for transactional ERP data:

- one fact has one authoritative storage location;
- do not duplicate editable business facts;
- do not use comma-separated values or JSON for normal relational facts;
- replace repeated columns such as `Phone1`, `Phone2`, and `Phone3` with an appropriate child structure;
- avoid giant universal tables and separate independent concepts;
- model real many-to-many relationships with junction tables;
- model history explicitly when business history matters.

Denormalize only for a measured read-performance need, with clear ownership, an explicit consistency strategy, and a known canonical source. Never denormalize merely because it seems faster.

## 6. Keys, relationships, and lifecycle

Choose identifiers deliberately. Use stable surrogate identifiers for persistent entities where appropriate; business numbers and codes are attributes, not automatically primary keys. Mutable natural keys must not be primary keys. Public/document numbers need appropriate scoped uniqueness and internal IDs are never user inputs. Tenant-owned uniqueness normally includes tenant and, where applicable, legal entity scope, for example `UNIQUE (tenant_id, normalized_code)`.

Model one-to-one, one-to-many, and many-to-many cardinality explicitly. Avoid nullable foreign keys that hide unrelated relationship types and polymorphic foreign keys where a clearer relational model exists. Name relationships after business meaning and define delete behavior intentionally. Tenant-safe relationships should use composite tenant-aware constraints where PostgreSQL can enforce that a row in Tenant A cannot reference a row in Tenant B; application checks alone are insufficient.

Do not apply one generic soft-delete rule to every record. Master/reference data commonly uses Active/Inactive. Transactional or legal records commonly require cancel, reverse, archive, and retained history. Deactivate is not delete. Never casually hard-delete legally or audit-relevant records.

## 7. Types, nullability, and constraints

Choose PostgreSQL types deliberately. Use `numeric/decimal` with approved precision and scale for money and financial values; never binary floating point for money. Use `timestamptz`/the approved instant type for real moments and `date` for business dates that are not timestamps. Do not store numbers as text, booleans as strings, or unlimited text everywhere by habit.

NULL has business meaning. Required facts are `NOT NULL`; optional columns are nullable only when absence is genuinely valid. Never use `0`, empty string, or `1900-01-01` as missing-value sentinels.

Database constraints are part of correctness. Use appropriate `PRIMARY KEY`, `FOREIGN KEY`, `UNIQUE`, `CHECK`, and `NOT NULL` constraints for positive quantities, valid ranges, status-compatible fields, ownership, and scoped business uniqueness. FluentValidation and application checks complement but do not replace database invariants.

## 8. Indexes, search, and bounded access

Indexes come from real workloads. For each important list/search/lookup determine predicates, tenant/legal-entity scope, joins, ordering, pagination, and uniqueness. Tenant scope frequently leads composite indexes; match column order to filters and sorting; index real foreign-key lookup paths; use unique indexes for business uniqueness; use partial indexes when only active/current rows matter. Avoid duplicate or redundant indexes and indexing every column because indexes cost storage and writes. Review high-volume paths with `EXPLAIN`/`EXPLAIN ANALYZE` when appropriate.

Choose B-tree, GIN, `pg_trgm`, or full-text search from evidence. Do not use expensive `%contains%` scans on large tables without a suitable strategy. Search normalization must be deterministic and Arabic-safe where applicable.

Every potentially large list API is bounded with a default and maximum page size, explicit sorting, and filtering. Use offset pagination when sufficient; use keyset/cursor pagination when high-volume stability requires it. Never return an entire large table or load it into memory.

## 9. Transactions, concurrency, numbering, and audit

Set transaction boundaries at the business-operation level. A required invariant and atomic accounting posting remain in one transaction; do not make them eventually consistent merely because messaging exists. Keep transactions as short as correctness allows and avoid external network calls while a database transaction is open.

Design for concurrent ERP users. Protect against lost updates, duplicate creation, double posting, duplicate numbers, and reservation/oversubscription conflicts with unique constraints, optimistic concurrency, atomic updates, justified locks, and idempotency. Never rely on users not clicking twice. Business numbers are not generic IDs; gapless/legal numbering uses an approved controlled strategy, scoped by tenant, legal entity, document type, or other required business boundary. Ordinary identity sequences are not a legal gapless guarantee.

For sensitive changes preserve actor, time, operation, and the required before/after or business event. Audit is not a substitute for modeling business history. Never log passwords, tokens, secrets, credentials, or sensitive personal data unnecessarily.

## 10. Tenant isolation and RLS

Tenant isolation is defense in depth, not a convention. Never trust client-provided tenant, organization, user, or permission values without server-side authorization. Every tenant-owned table and query preserves tenant context and approved composite tenant-safe relationships. PostgreSQL RLS is enabled and `FORCE ROW LEVEL SECURITY` is used wherever required by the Platform Kernel. The runtime role must not bypass RLS; missing tenant context returns no unauthorized data; tenant context is set safely per request/transaction. Verify this with real PostgreSQL, never only mocked filters or ORM predicates. Never weaken RLS or security tests to gain convenience or parallelism.

## 11. Migrations and reference data

`DbMigrator` owns migration execution. The database system is intentionally a squashed baseline and must remain stable:

- The only migration root is `backend/DbMigrator/Database/bootstrap/`.
- The current baseline consists of `runtime-roles-and-schemas.sql`, one `<module>-schema.sql` per registered module, and the final `platform-rls-finalization.sql` pass.
- `platform-kernel-schema.sql` is the complete Platform Kernel baseline and creates objects only in `platform`; it must not be split into `platform_tenancy`, `platform_iam`, `platform_org`, or other capability schemas.
- Every foundation or business module owns one layer-prefixed schema and one baseline file. A new module is not allowed to write another module's schema.
- `platform_migration.applied_script` identifies a migration by `(module_id, script_name)` and stores the checksum. Migration identity must use the file name, never an absolute or repository path.
- Never edit a baseline or an applied migration after it is used by a shared environment. Future changes use a new `<module>-forward-fix-<description>.sql` file, are additive/expand-contract, and are discovered by `DbMigrator` in deterministic order.
- `platform-rls-finalization.sql` runs after all module baselines so cross-module foreign-key creation can complete before `FORCE ROW LEVEL SECURITY` is applied. Tenant-owned tables must end with both RLS enabled and forced.
- SQL baselines must not contain application seed data, destructive reset commands, `DROP SCHEMA`, or references to the retired `ops/database` path.
- Only `DbMigrator` may create or alter application database objects. API and Worker startup must never migrate, seed, squash, or repair the database.
- A baseline squash/reset is allowed only before shared or production environments exist, with explicit owner approval and a fresh database. Once a shared environment exists, preserve its migration chain and add forward-fixes instead of deleting history.

Migrations are deterministic, idempotent where the repository strategy requires it, forward-safe, production-aware, and tested against an empty database and existing data. Add indexes/constraints safely and consider lock time and runtime for large tables. Do not casually rewrite or destroy production data and do not let API startup blindly migrate production.

Reference data has explicit ownership and versioning. Do not seed mutable customer business data as code migrations. Country-specific legal/reference data belongs in the approved country/provider architecture.

## 12. Backend layers

Controllers own HTTP routing, binding, authorization boundaries, service calls, and response mapping. They must not contain business rules, `DbContext`, SQL, Npgsql, or persistence logic.

Services orchestrate use cases, entities, focused repositories, approved module contracts, transactions, permissions, audit, and Outbox behavior. They must not contain raw persistence logic, HTTP concerns, SQL, Npgsql, or giant unrelated workflows.

Repositories own focused persistence access and expose business-useful patterns, not raw “query everything” escape hatches. Do not create an automatic `GenericRepository<T>` and do not hide business policy in queries. `Data/` owns database-specific configuration, contexts, mappings, migrations, and setup. DTOs are explicit requests/responses and never persistence entities; do not mirror database columns blindly. Validators cover input shape; domain invariants and database constraints remain separate protections.

## 12.1 Development seed data

Canonical realistic development data is a maintained backend deliverable, not a migration fixture or disposable demo. Seed infrastructure lives only in `backend/DbMigrator/SeedData/` and is run explicitly with `DbMigrator --seed development`; API and Worker startup must never seed implicitly. The command is accepted only in an explicitly configured `Development`, `Test`, or `Testing` environment and must fail immediately for Production or an unspecified environment. Local development credentials are read from the ignored shared `backend/appsettings.Development.json` under `Seed:`, alongside the shared connection string; they are never printed or committed and are hashed through the same ASP.NET Identity password path used by normal account writes. CI or other controlled environments may provide an equivalent configuration source without changing seed code.

Development seed data is deterministic, idempotent, stable-ID based, Arabic-first, realistic, and valid. It maintains the two canonical tenants `شركة أطلس للتجارة` (`atlas.com`) and `شركة دلتا للتوريدات` (`delta.com`), seeds both tenants for every implemented user-visible module, respects module ownership and the real dependency order, and never invents future-module facts. It must include meaningful pagination, Arabic/English search variation, sorting/filter variation, active/inactive lifecycle states, and other valid edge states. Tenant-owned writes must preserve RLS and explicit tenant context; real runtime verification must prove Atlas cannot see Delta and Delta cannot see Atlas. Seed reruns ensure their own records without deleting arbitrary developer data.

Every future user-visible business module must add its own `<ModuleName>Seed.cs` stage and focused seed verification before `BACKEND COMPLETE`. A backend module is not `BACKEND COMPLETE — READY FOR FRONTEND` until both backend implementation and `DEVELOPMENT SEED READY` have passed. Performance/load generators are separate from normal development seed data, and Tax or any other unimplemented module must not receive seed data in advance.

For every backend module mission report, include the canonical Module Pack path, documented backend scope, documented acceptance scenarios, MVP and deferred items, database/backend/seed coverage, and unresolved gaps. Do not report `BACKEND COMPLETE` while any documented in-scope capability or required seed scenario is missing.

## 13. Authorization, authentication, APIs, and errors

Backend authorization is authoritative. Authentication derives one tenant from the login domain and binds the account to that tenant for the session. Check the tenant-bound authorization subject, role/permission, legal-entity scope, and business-state permission where applicable. There is no organization-selection or tenant-switching authentication flow. UI hiding is not security.

Authentication APIs model the user journey. Normal login begins with email and password, not `TenantId`, `OrganizationId`, or internal IDs. The backend parses the email domain, resolves exactly one active tenant, and continues automatically. If an initial password change or MFA is required, return its distinct short-lived challenge/state. MFA is not a random optional field on the initial login form.

Design REST/JSON/OpenAPI around business capabilities, not automatic database CRUD. Keep routes and contracts stable, list endpoints bounded, and error responses consistent `ProblemDetails` with stable machine-readable codes and frontend-usable context. Do not expose SQL errors, stack traces, table names, ORM language, database constraint names, or unnecessary internal identifiers; translate failures into business/application meaning.

## 14. Messaging and integration

Use RabbitMQ/MassTransit only for genuine asynchronous integration. Use transactional Outbox/Inbox where applicable, make consumers idempotent and retry-aware, and preserve trace/correlation context. Events do not replace normal synchronous method calls; immediate invariants use synchronous contracts. Post-commit integration must not report success before its required transaction commits.

## 15. Performance and test order

Before backend completion review query count, N+1 behavior, unnecessary includes, selected columns, indexes, list bounds, payload size, repeated round trips, transaction duration, and cache correctness. Caching must preserve tenant isolation. Measure before introducing special optimization.

### Redis platform cache governance

Redis is an optional acceleration layer only. PostgreSQL remains authoritative for business truth, authorization, revisions, Outbox, and Inbox state. Business modules must not reference StackExchange.Redis or create module-owned clients. A cache read must use an entry from the approved `PlatformCachePolicies` registry; dependency names, sensitive projections, mutable financial truth, inventory availability, idempotency, and authorization decisions are not cacheable by convention. Every approved policy declares its owning module, authorization boundary, consistency model, maximum TTL, and same-transaction invalidation/revision rule. Adding a policy requires the shared contract, a forward migration where applicable, duplicate/out-of-order and stale-fill tests, tenant/legal-entity/permission isolation proof, Redis-outage fallback proof, and an update to the Redis acceptance matrix. Redis markers are operational hints; PostgreSQL revisions decide whether an envelope is fresh. Production Redis requires TLS plus ACL credentials supplied through secret configuration and must never be written to logs.

The permanent implementation and review rules are in `docs/engineering/REDIS_PLATFORM_DEVELOPER_GUIDE.md`. Treat caching as an evidence-based optimization, not a default: explicitly choosing PostgreSQL only is a valid outcome when the measurable workload, consistency model, or operational cost does not justify caching. When caching is justified, reuse `IPlatformCache` and an approved `PlatformCachePolicies` entry; never add a Redis client, dependency, or module-owned policy. Use trusted tenant/entity/branch/membership/permission scope, `CacheKeyFingerprint.For` for canonical lowercase SHA-256 fingerprints, bounded pagination and payloads, and the owning module's same-transaction PostgreSQL revision. Do not cache sensitive data, mutable financial truth, stock availability, authorization, or idempotency. Verify mutation invalidation, Outbox/Inbox delivery, stale-fill and duplicate/out-of-order behavior, leader/waiter cancellation, tenant/permission isolation, Redis outage/recovery, and a Redis-enabled versus authoritative-query performance comparison before widening adoption. The architecture gate forbids module-owned Redis clients, the shared cache bounds fingerprints and serialized entries, and the local Redis benchmark must record the verified concurrency ceiling rather than implying production capacity.

Use this verification order as applicable:

1. domain/unit focused tests;
2. repository/database tests;
3. service/use-case tests;
4. API/integration tests;
5. security/RLS tests;
6. architecture tests;
7. runtime/messaging tests.

Use real infrastructure for infrastructure boundaries and deterministic isolated data. Do not sleep for synchronization when deterministic signaling exists. Do not mock away the database security boundary and do not weaken tests to make them pass.

## 16. Backend completion gate

Before reporting `BACKEND COMPLETE` or `BACKEND COMPLETE + DEVELOPMENT SEED READY`, verify: ownership and non-ownership are correct; invariants and transitions are modeled; schema is normalized; relationships, nullability, types, constraints, and indexes are correct and justified; migrations pass on a fresh disposable PostgreSQL database; the canonical Development Seed produces every required scenario on that database; real PostgreSQL RLS and permissions pass; API/OpenAPI and stable errors pass; architecture passes; performance-sensitive queries are reviewed; integration/idempotency/retry behavior is covered; audit/observability is adequate; the documented workflows run through the real API; required backend gates are green; and no frontend code was added to a backend-only mission. Inspect the fresh-database and runtime results yourself. A known required failure remains backend work, not a completion report.

### Final backend verification after the last change

Backend verification in the final report must run after the last relevant backend source, configuration, seed, or migration change. Such a change invalidates earlier results for affected behavior. After the final change, rerun the affected build and tests, then repeat the applicable real PostgreSQL, API, tenant/RLS/security, migration, seed, and integration checks. Inspect the resulting test output, runtime responses, database state, and logs yourself. If verification reveals a defect, fix it and repeat the affected checks; never report based on evidence captured before that fix. Record which post-change checks passed and their exact results. `BACKEND COMPLETE` remains blocked until its required post-change checks pass.

Do not report a backend mission as complete when any authorized workflow, integration, security boundary, seed scenario, or acceptance gate remains unfinished. If execution is technically interrupted, report `INTERRUPTED` with the checkpoint and next executable action; reserve `BLOCKED` for an unavoidable external dependency after independent work is exhausted.

## 17. Durable module ownership

`Directory` (`foundation_directory`) is the single writer for Party identity, Person/Organization identity, roles/classifications including Customer/Supplier, identifiers, contact points, addresses, archive/restore, and merge redirects. It does not own sales, purchasing, pricing, tax, accounting, inventory, customer/supplier duplicate masters, or user identity merely because a Party is a customer.

`Catalog` (`foundation_catalog`) is the single writer for product templates, variants, SKU, barcodes, units of measure and product-specific conversions, categories, brands, aliases, translations, references, readiness/search metadata, and archive/restore. It does not own selling or purchase price, tax rate, stock quantity, accounting accounts, preferred supplier, sales workflow, or purchasing workflow.

`FinanceBase` (`foundation_finbase`) owns currencies, money/rounding behavior, legal-entity currency, exchange rates, financial policies, payment terms, payment schedules, and approved legal-entity finance settings. It does not own Chart of Accounts, Fiscal Periods, Ledger posting, Tax, invoice lifecycle, payment lifecycle, or duplicate money/rounding implementations.

`Sample` is a small real runtime-verification module for module registration, API integration, Worker/MassTransit, schema/migrations, Outbox/Inbox, and integration behavior. It is not a business-domain template; do not copy its business semantics into real ERP modules.

## 18. Fast execution mode (backend)

Backend work must strictly adhere to Section 12 of the repository root `AGENTS.md`:
1. **One-Pass Study:** Read the canonical Module Pack and directly relevant backend code once. Form a gap list and start implementation immediately. Do not explore unrelated modules.
2. **Gap-Driven Execution:** Touch only missing, broken, or unverified backend scope. Do not redesign working persistence, schemas, or services.
3. **Action-Oriented Analysis:** Translate findings into code, migrations, seed, or focused tests without long deliberation.
4. **No Repeated Loops:** If a backend test fails twice, stop. Inspect logs and code, make a targeted fix, and rerun only the failing test.
5. **Focused Tests During Dev:** Run only the specific module unit or integration test during development. Never run the full backend test suite on every code edit.
6. **Full Gates Once at the End:** Execute the complete backend gate suite (build, migrations on fresh DB, seed, architecture, integration, API drift, security/RLS) only after the last backend change.
7. **Environment Limits:** Use an existing clean database and established local tooling; do not debug machine or environment internals unless truly blocking.
8. **No Performance Rabbit Holes:** Ensure indexes, pagination, bounded queries, and no N+1; do not build synthetic load tests or micro-benchmarks unless explicitly commissioned.
9. **Pattern Reuse:** Reuse existing DbContext, entity configurations, repository, domain event, Outbox, and validation patterns.
10. **Silent Execution:** Work silently without progress commentary; report only when complete or blocked by a genuine external decision.

## 19. Data protection and recovery governance

PostgreSQL remains the system of record. Database backup, restore, and PITR work uses the approved PostgreSQL-native provider (`pg_basebackup` plus WAL `archive_command`) unless a later ADR approves a different provider. `pg_dump` custom-format backups are a logical portability layer; they do not replace physical recovery evidence. Never run a restore, WAL replay, retention deletion, or failure drill against the shared development container, its named database, or its persistent Docker volumes.

Every local recovery drill must use uniquely named disposable containers, bind-mounted temporary storage, a repository/evidence ownership marker, bounded cleanup, and an ignored evidence directory. The drill must prove checksums, encryption/wrong-key rejection, physical restore, a named PITR target, the latest archived point, missing/corrupt WAL rejection, runtime-role/RLS boundaries, and API readiness where the restored schema supports it. A failed backup or restore is an operator-visible failure and must not leave a false-success manifest.

Backup keys, Data Protection keys/certificates, object-storage credentials, and broker credentials are separate secret-manager responsibilities. Never place them in source control, committed manifests, test output, command transcripts, or application logs. API/Worker external-effecting consumers remain stopped or fenced during restore; reconcile Outbox/Inbox and idempotency state before resuming them. Local evidence supplies engineering confidence only; it is not a production RPO/RTO certification.

## 20. Identity, session, and OAuth security governance

The PostgreSQL `platform.web_session` row is authoritative for browser-session validity, inactivity, reauthentication deadline, MFA freshness, and revocation across API instances. Never reintroduce process-local-only session validity, cookie sliding as a security decision, or an authorization decision based only on frontend state. Meaningful activity writes must be throttled and bounded; background polling must not extend a session. Cookie-authenticated mutations require the existing CSRF contract. Any bearer/OAuth surface must use a separate authentication scheme and must not accept Password Grant, Implicit Grant, embedded WebViews, raw mobile secrets, or homemade token cryptography. Use the approved OpenIddict boundary and a durable store for mobile OAuth; do not report OAuth acceptance from documentation or mocked tokens.
# Observability standards

All backend services and future modules must reuse `Shared.BuildingBlocks.Observability`. Register only bounded metrics with stable service, operation, dependency, outcome, and route-template dimensions. Never use tenant IDs, user IDs, document IDs, raw URLs, request bodies, search terms, SQL parameters, secrets, or arbitrary exception strings as metric labels. The API metrics endpoint and Worker metrics endpoint remain disabled unless explicitly configured and must require the internal metrics token outside loopback development access.

Use the existing W3C correlation and OpenTelemetry Activity pipeline for HTTP, handlers, PostgreSQL, Outbox, RabbitMQ, Worker, and Inbox boundaries. Do not create module-specific tracing protocols, logging sinks, dashboards, or monitoring stacks. A Worker health signal must represent recent successful progress; a running process alone is not proof of availability. Backup and recovery metrics may be published only from authoritative scheduler/provider evidence and must report unknown when that source is absent.

## 21. Analysis reliability governance

Analysis request recovery is evaluated before operational admission controls. An idempotent retry may recover only the exact tenant, legal entity, actor, membership, and request hash; any mismatch returns the generic conflict code without run identity or status. New work remains subject to the submission pause, capacity, entitlement, and lifecycle checks. The API submission switch and the AnalysisWorker enable switch are process-local controls: an API instance must not infer worker availability from its own worker setting, and worker readiness must reflect the started worker loop and a recent heartbeat. Changing worker enablement requires a controlled restart and an explicit readiness check.

Every authorization decision re-reads the active tenant-bound identity and membership projection. Suspended or revoked identities/memberships cannot use stale role assignments. Analysis history, result, evidence, recommendation, review, and cancellation permissions remain separate resource checks; a history permission is not an implicit grant for protected published resources. Cursors are opaque but must be bound to their resource scope, tenant, legal entity/run, and stable ordering identity; malformed, unsupported, or cross-scope cursors return `analysis.cursor_invalid` without internal details.

Analysis publication is fail-closed and immutable. Each selected recommendation must have persisted evidence with a canonical stable source identity before publication; overlapping rule matches are deduplicated, mandatory evidence is reserved before existing sampling fills the bounded budget, and the hard 500-row evidence limit remains enforced. Every emitted recommendation must resolve to persisted evidence. Analysis performance and fairness evidence must report sample counts, percentiles, errors, throughput, source population, queue/claim contention, resource signals, and local-only limits. Multi-worker fairness tests must exercise durable PostgreSQL job authority, lease fencing, retry, cancellation, and the one-tenant-only capacity case without introducing subscription quotas or speculative cluster coordination.
