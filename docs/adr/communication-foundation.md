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

## Rejected alternatives

- Putting WhatsApp inside Support would make future CRM/Sales/Finance consumers depend on a business module.
- Extending `INotificationSender` alone cannot represent provider/account selection, delivery evidence, idempotency, or uncertain outcomes.
- A separate Communication microservice would violate the approved modular-monolith topology and add an unnecessary operational boundary.
