# Inventory Operational Recovery Runbook

This runbook applies to Inventory operational incidents in a non-production or
production-like environment. PostgreSQL remains the system of record. Recovery
must preserve immutable movements, source ownership, tenant isolation, period
locks, approvals, and Ledger reconciliation.

## Safety rules

- Stop new mutations for the affected warehouse or document through the normal
  permission/workflow controls when the incident requires isolation. Do not
  delete stock rows, rewrite balances, or edit movement history.
- Use read-only queries and the owning Inventory/Ledger capabilities for
  diagnosis. Manual SQL stock correction is prohibited.
- For a production incident, capture tenant, legal entity, warehouse,
  document/operation identity, UTC time window, actor, correlation ID, and
  current migration checksum before remediation.
- Any repair is a forward business operation, approved adjustment, reversal,
  transfer retry, or projection rebuild owned by the relevant module. Re-run
  authorization and period/approval checks at the time of recovery.

## Common first response

1. Record the incident and stop only the affected workflow if duplicate or
   unsafe mutations are possible.
2. Read the operation, movement, reservation, transfer/count status, outbox,
   Inbox and Ledger evidence through supported repository/API contracts.
3. Compare the immutable movement sum with the balance projection and compare
   valued inventory with the Ledger control balance by tenant, entity,
   currency and posting period.
4. Check whether an idempotency request is pending, completed, conflicted or
   awaiting worker delivery. Retry the same logical command only when the
   payload is unchanged.
5. Escalate an unexplained mismatch to the module owner; do not compensate by
   inserting or updating Inventory tables directly.

## Projection or balance mismatch

Symptoms include a balance that differs from the signed movement sum, a stale
`last_movement_sequence`, or a missing/duplicated position.

1. Freeze only the affected mutation scope through normal authorization.
2. Capture read-only counts and the highest movement sequence for the affected
   tenant/entity/position.
3. Compare the balance page, movement history and operation status using a
   repeatable-read snapshot. Check for an in-flight transaction before calling
   it a mismatch.
4. If source history is correct, run the governed Inventory projection rebuild
   capability for that tenant/entity/position and record before/after counts.
5. Reconcile quantity, reservation, status, lot/serial identity and custody.
6. Reopen the workflow only after the rebuild and authorization checks pass.

Never update `stock_balance` or movement rows manually. If immutable source
history is itself inconsistent, stop and escalate for a forward corrective
business operation.

## Valuation mismatch

1. Separate quantity, costing method, currency and posting period. Do not mix
   non-valuated quantity with financial value.
2. Read valuation layers/snapshots and the Inventory semantic Fact, then read
   the Ledger Journal Entry/control balance for the same entity, currency and
   period.
3. Check FIFO or Moving Average layer consumption, frozen unit cost, reversal
   lineage, rounding context and whether the source document was duplicated.
4. If Inventory source truth is correct and the Ledger delivery is pending,
   recover the approved Outbox/Inbox delivery using the same message identity.
5. If a cost correction is required, create the governed revaluation or
   reversal. Never rewrite the original movement or historical layer.
6. Require zero unexplained quantity/value difference before releasing the
   affected financial workflow.

## Stuck transfer or custody discrepancy

1. Read the transfer/document header and every line: Draft, Shipped,
   PartiallyReceived, Received, remaining in-transit quantity, source and
   destination warehouse scope.
2. Confirm physical custody with the responsible warehouse lead. Software
   status must not be changed to Received without the corresponding physical
   receipt.
3. Retry a lost response with the original command identity and unchanged
   payload. A changed payload must be rejected as a conflict.
4. Re-authorize source shipment and destination receipt independently. A
   revoked scope fails closed.
5. For a genuine discrepancy, use the approved partial receipt, shortage,
   damage, return or reversal workflow and retain the custody evidence.
6. Reconcile source decrease, destination increase, in-transit remainder and
   valuation. Do not delete a draft or manually move stock.

## Failed opening import

1. Keep the import batch and its idempotency identity. Read its validation
   errors and committed row count.
2. Determine whether the failure occurred before commit, after a committed
   row, or during downstream Ledger delivery.
3. Retry the unchanged batch identity only when the source payload is
   unchanged; a changed payload requires a new governed import version and
   explicit correction lineage.
4. Reconcile opening movements, quantities, values, currencies, lots/serials,
   and Ledger facts before allowing operational use.
5. Never remove partially imported rows with ad-hoc SQL. Use the owner import
   recovery/reversal capability.

## Recalculation and projection rebuild

1. Establish a repeatable-read source snapshot and record its watermark,
   tenant/entity scope, period and migration version.
2. Run the governed rebuild/recalculation command or worker capability with
   bounded scope and an audit correlation ID.
3. Verify movement count, balance count, reservation totals, valuation totals,
   source completeness and Ledger reconciliation before/after.
4. Compare the rebuilt result with the live read model after all pending
   messages are processed. A rebuild is not permission to overwrite source
   history.
5. Retain the run evidence and release only the affected scope.

## RLS or tenant-isolation incident

1. Stop the affected API/worker operation and capture the tenant/entity/actor
   and endpoint or capability.
2. Verify the runtime role is the restricted application role, tenant context
   is present, and RLS remains enabled and forced for application tables.
3. Reproduce with a disposable database and two tenants/entities using the
   supported API. Confirm missing context, cross-tenant IDs and revoked scope
   fail closed without error detail or cost leakage.
4. Do not disable RLS, grant broad table access, or use an admin connection in
   the application path. Database repair belongs to the forward-only DbMigrator
   process and requires a fresh migration/checksum verification.
5. Keep the incident closed until the security regression and the affected
   business reconciliation both pass.

## Closure evidence

Attach the operation/document IDs, read-only before/after totals, migration
checksum, command result, worker delivery state, authorization result, and
Ledger reconciliation to the incident record. A screenshot or passing unit
test alone does not establish recovery.
