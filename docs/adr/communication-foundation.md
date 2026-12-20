# ADR — Shared Communication Integration Foundation

Status: Accepted

Date: 2026-11-30

## Decision

External communication transport is a reusable Platform Kernel capability. Support is its first business consumer, not its owner. The capability is exposed through provider-neutral contracts and persists tenant-owned accounts and delivery operations in `platform`; Support persists only case/conversation/message truth in `business_support`.

The provider boundary owns Meta WhatsApp Cloud API, Twilio WhatsApp, Email, provider authentication, webhook parsing/signatures, provider capability checks, and provider-specific error mapping. Consuming modules never reference provider SDKs, HTTP payloads, credentials, webhook DTOs, or provider status enums.

Account rows store secret references only. A tenant may own multiple accounts, sender identities, providers, and legal-entity/usage bindings. Account selection is explicit or resolved by a platform policy; Support entitlement is not a prerequisite for communication use by another authorized module.

Outbound work is durable and idempotent: the caller supplies an operation key, the platform persists the operation before the external call, and later delivery evidence may advance it through `Pending`, `Sent`, `Delivered`, `Read`, `Failed`, or `Unknown`. Provider calls are outside the database transaction. Inbound events are authenticated by the provider adapter, mapped to an account-owned tenant, deduplicated by provider event identity, normalized, and then dispatched to an authorized consumer through the existing Outbox/Inbox path.

Platform Notifications remains the authority for notification intent, recipients, preferences, and in-app notification lifecycle. Communication is the transport and delivery-evidence layer; it is not a second notification or customer-conversation domain.

## Consequences

- Support remains usable with no communication account, disabled providers, expired credentials, broker outage, or unavailable AI.
- Provider replacement does not change Support domain logic.
- Live Meta/Twilio activation remains an operational prerequisite and is not claimed by local contract tests.
- Webhook endpoint hardening, secure credential resolution, usage bindings, and Outbox/Inbox dispatch are required before production activation.

## EOE-P6 implementation clarifications

- The Email provider is a Platform HTTP relay adapter. Its endpoint is supplied through `TODIR_COMMUNICATION_EMAIL_ENDPOINT`; production use requires HTTPS, and plain HTTP is limited to loopback Development contract tests. Account records keep only a credential reference; the bearer credential is resolved from protected local configuration and is never returned by the API. The relay receives sender, recipient, text, and optional template identifiers. HTTP success means provider acceptance (`Sent`), not delivery. A definite 429 rejection is retryable within the bounded worker attempt count; a server error or transport timeout is `Unknown` and must not be resent without provider reconciliation. Live endpoint configuration remains an operational prerequisite.
- Outbound operation idempotency is scoped to tenant, account and idempotency key. Reusing a key with a different payload is a conflict. A dispatch lease distinguishes an unstarted worker claim from an attempted provider call: expired pre-call leases can recover; an expired lease after the provider boundary becomes `Unknown` and is not replayed. Duplicate concurrent dispatches must result in at most one provider request.
- Device registration is a Platform Notifications contract bound to the authenticated mobile session and active membership. Device tokens are encrypted at rest and never included in responses. Logout, membership deactivation and identity deactivation revoke relevant registrations. P6 defines no push vendor and no native client. A push envelope contains only a notification ID and localized message keys; clients must retrieve the notification through the authorized inbox and then open the owning route, whose API rechecks current authorization.

## Rejected alternatives

- Putting WhatsApp inside Support would make future CRM/Sales/Finance consumers depend on a business module.
- Extending `INotificationSender` alone cannot represent provider/account selection, delivery evidence, idempotency, or uncertain outcomes.
- A separate Communication microservice would violate the approved modular-monolith topology and add an unnecessary operational boundary.
