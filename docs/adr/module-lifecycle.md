# ADR-010 — Module Go-Live Lifecycle

Status: Accepted

## Decision

Lifecycle transitions are explicit, validated against dependency and entitlement state, audited, and concurrency protected. Kernel modules that cannot be disabled declare that policy explicitly.

## Consequences

Activation and deactivation are controlled state transitions rather than feature-flag side effects, and historical data is not deleted by deactivation.

## F0 scope and recovery refinements

A module instance has one identity per tenant, module, and scope. Tenant scope has no `scope_id`; legal-entity scope requires one. Enforce uniqueness separately for tenant and legal-entity rows because PostgreSQL composite `UNIQUE` constraints allow multiple `NULL` values. A legal-entity decision resolves that entity's row first and falls back to the tenant row only when no entity override exists; a present non-active override blocks fallback. Tenant-scoped activation may use only tenant-scoped dependencies, and legal-entity activation may use the matching entity override or a tenant-scoped dependency.

Activation, provisioning, and go-live are durable only when the owning production command persists the operation identity and progress, supports idempotent resume, and revalidates entitlement and scope before completing. An in-memory retry or lock does not satisfy this contract. F0 now assigns this command path to the Platform Kernel: authenticated activation and go-live routes require `platform.module.activate`, fresh MFA, and an idempotency key; the command persists progress and result in `platform.module_operation`, serializes operations per tenant/module instance with a PostgreSQL advisory lock, validates scoped dependencies, rechecks the latest signed entitlement before activation completion, and writes the outcome audit in the same transaction. A recoverable contributor receives a stable operation ID and idempotency key; a legacy contributor cannot run through the durable command path because its side effects cannot be proven safe to replay. Retrying the same command after an interrupted process resumes the durable operation. The required schema change is in the Platform Kernel forward-fix. Database migration, concurrency, recovery, and API verification remain pending.

## Evidence

`backend/Core/Modules/ModuleSystem.cs`, `backend/Core/Modules/ModuleLifecycleCommands.cs`, `backend/Core/Hosting/PlatformHostingExtensions.cs`, `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs`, `backend/DbMigrator/Database/bootstrap/platform-kernel-forward-fix-module-instance-scope-identity.sql`, and `backend/Tests/Core/ModuleAndPlatformServiceTests.cs`. F0 source changes are not yet verified by a successful build or database-backed execution.
