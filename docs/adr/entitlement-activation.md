# ADR-009 — Entitlement versus Activation

Status: Accepted

## Decision

Signed tenant entitlement snapshots answer whether a capability is commercially available; module lifecycle state answers whether the module is operationally activated. Authorization and endpoint guards evaluate both.

## Consequences

Commercial entitlement changes do not silently mutate operational state, and deactivation preserves history according to the module policy.

## F0 enforcement refinement

For a tenant, only the greatest persisted `snapshot_version` is authoritative. The guard verifies that snapshot's HMAC, tenant identity, version, issue time, and expiry before granting any purchasable module. A missing, expired, malformed, untrusted, or invalid latest snapshot denies access; it never falls back to an older snapshot that still contains a grant. The effective-access response follows the same rule and remains a projection, not an authorization authority. Reusing a revision with different signed content is rejected.

## Evidence

`backend/Core/Entitlements`, `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs`, `backend/Core/Hosting/PlatformHostingExtensions.cs`, `backend/Tests/Core/EntitlementGuardTests.cs`, and `backend/Tests/Integration/EntitlementIntegrationTests.cs`. F0 regression tests are present but have not yet run in the current environment.
