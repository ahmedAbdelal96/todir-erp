# ADR-009 — Entitlement versus Activation

Status: Accepted

## Decision

Signed tenant entitlement snapshots answer whether a capability is commercially available; module lifecycle state answers whether the module is operationally activated. Authorization and endpoint guards evaluate both.

## Consequences

Commercial entitlement changes do not silently mutate operational state, and deactivation preserves history according to the module policy.

## F0 enforcement refinement

For a tenant, only the greatest persisted `snapshot_version` is authoritative. The guard verifies that snapshot's HMAC, tenant identity, version, issue time, and expiry before granting any purchasable module. A missing, expired, malformed, untrusted, or invalid latest snapshot denies access; it never falls back to an older snapshot that still contains a grant. The effective-access response follows the same rule and remains a projection, not an authorization authority. Reusing a revision with different signed content is rejected.

## Evidence

`backend/Core/Entitlements`, `backend/Core/Modules/NpgsqlModuleLifecycleEnforcer.cs`, `backend/Core/Hosting/PlatformHostingExtensions.cs`, `backend/Core/Services/PlatformAdminSurfaces.cs`, `backend/Tests/Core/EntitlementGuardTests.cs`, and `backend/Tests/Integration/EntitlementIntegrationTests.cs`. Core Release passed 103/103. The frontend effective-access tests passed 27/27 and root/frontend TypeScript checking passed. A disposable PostgreSQL runtime applied 341 ordered scripts / 29 manifests and passed 29/29 `NavigationSecurityAcceptanceTests` (`inventory-platform-regression-20261214.trx`), including fresh-tenant activation/go-live, replay after TestServer restart, entitlement revocation, scope precedence, tenant/branch isolation, and direct-link denial. Migration policy validated 344 SQL files. This evidence does not replace the distinct inventory resource and export acceptance rows in the Inventory Closure Ledger.

## F0 execution receipt

Authorized scope: close the entitlement/activation truth boundary and harden the effective-access projection without granting frontend authority.

Completed: latest-snapshot fail-closed enforcement remains authoritative; legal-entity scope is validated against the tenant; duplicate exact/fallback rows fail closed; the complete projection no longer truncates the decision set; and missing or unknown lifecycle state in the browser denies access.

Completed verification: the seeded disposable PostgreSQL batch exercised durable module activation and go-live; exact replay after host restart retained the same operation identity with one attempt and one audit; Inventory created a usable WarehouseOnly warehouse; POS entitlement revocation denied activation without ghost state; and all 29 `NavigationSecurityAcceptanceTests` passed. No claim is made for unexecuted Inventory ledger rows or human IN35 acceptance.
