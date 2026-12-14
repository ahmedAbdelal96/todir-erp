# ADR-010 — Module Go-Live Lifecycle

Status: Accepted

## Decision

Lifecycle transitions are explicit, validated against dependency and entitlement state, audited, and concurrency protected. Kernel modules that cannot be disabled declare that policy explicitly.

## Consequences

Activation and deactivation are controlled state transitions rather than feature-flag side effects, and historical data is not deleted by deactivation.

## F0 scope and recovery refinements

A module instance has one identity per tenant, module, and scope. Tenant scope has no `scope_id`; legal-entity scope requires one. Enforce uniqueness separately for tenant and legal-entity rows because PostgreSQL composite `UNIQUE` constraints allow multiple `NULL` values. A legal-entity decision resolves that entity's row first and falls back to the tenant row only when no entity override exists; a present non-active override blocks fallback. Tenant-scoped activation may use only tenant-scoped dependencies, and legal-entity activation may use the matching entity override or a tenant-scoped dependency.

Activation, provisioning, and go-live are durable only when the owning production command persists the operation identity and progress, supports idempotent resume, and revalidates entitlement and scope before completing. An in-memory retry or lock does not satisfy this contract. F0 now assigns this command path to the Platform Kernel: authenticated activation and go-live routes require `platform.module.activate`, fresh MFA, and an idempotency key; the command persists progress and result in `platform.module_operation`, including a request fingerprint, expected entitlement revision, and lease epoch; serializes operations per tenant/module instance with a PostgreSQL advisory lock; reclaims only expired leases; fences stale workers; validates scoped dependencies; rechecks the latest signed entitlement before activation completion; and writes the outcome audit in the same transaction. A recoverable contributor receives a stable operation ID and idempotency key; a legacy contributor cannot run through the durable command path because its side effects cannot be proven safe to replay. Retrying the same command after an interrupted process resumes from the persisted operation step. The required schema change is in `backend/DbMigrator/Database/bootstrap/platform-kernel-forward-fix-module-operation-recovery.sql`.

## Evidence

`backend/Core/Modules/ModuleSystem.cs`, `backend/Core/Modules/ModuleLifecycleCommands.cs`, `backend/Core/Hosting/PlatformHostingExtensions.cs`, `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs`, `backend/DbMigrator/Database/bootstrap/platform-kernel-forward-fix-module-instance-scope-identity.sql`, `backend/DbMigrator/Database/bootstrap/platform-kernel-forward-fix-module-operation-recovery.sql`, and `backend/Tests/Core/ModuleAndPlatformServiceTests.cs`. `dotnet build backend/Backend.sln --no-restore` passed with 0 warnings and 0 errors; the Core suite passed 103/103; and the seeded disposable migration applied 341 scripts and passed 29/29 `NavigationSecurityAcceptanceTests`, including restart/replay, go-live, entitlement revocation, scope precedence, and lifecycle denial.

## F0 execution receipt

Authorized scope: make activation/provisioning/go-live restart-safe within the Platform Kernel boundary while preserving the documented lifecycle and ownership rules.

Completed: durable operations carry request identity, entitlement revision, persisted step, lease epoch, retryable/permanent failure state, and serialized result; stale lease holders are fenced; and the frontend receives explicit lifecycle states without becoming an authority.

Verified locally: Core Release 103/103; seeded disposable PostgreSQL/API lifecycle regression 29/29, including fresh-tenant activation, exact host-restart replay, usable Inventory WarehouseOnly initialization and entitlement revocation; IntegrationTests Release build with zero warnings/errors. The remaining Inventory release status is tracked by its Closure Ledger; no unrelated owner approval is inferred from these platform results.
