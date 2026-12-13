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

1. Before invoking the current DbMigrator rebuild, stop Inventory mutations
   across the database through the normal operational controls. The rebuild
   takes PostgreSQL `EXCLUSIVE` locks on both `stock_movement_entry` and
   `stock_balance`; it blocks writes for every tenant/entity while the repair
   transaction runs. The tenant/entity arguments scope the repaired data, not
   the lock. Do not use this command for an isolated position repair.
2. Capture read-only counts and the highest movement sequence for the affected
   tenant/entity/position, and confirm other Inventory mutation workers are
   quiesced.
3. Compare the balance page, movement history and operation status using a
   repeatable-read snapshot. Check for an in-flight transaction before calling
   it a mismatch.
4. If source history is correct, run the governed DbMigrator command
   `--rebuild-inventory-balances <tenant-guid> <legal-entity-guid>` with its
   approved maintenance connection. This maintenance command acquires the
   DbMigrator lease and runs the balance rebuild directly; it does not apply
   pending schema migrations, update runtime credentials, or seed data. It
   rebuilds all balance positions for that tenant/entity in one transaction.
   Record the command result and the read-only before/after counts; a non-zero
   change count alone is not proof of successful reconciliation. The command
   fails if the required current schema is unavailable.
5. Reconcile quantity, reservation, status, lot/serial identity and custody.
6. Reopen Inventory mutations only after the rebuild commits, independent
   quantity/reservation/valuation/Ledger reconciliation passes, and normal
   authorization checks pass.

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
5. If an approved source document proves a current-stock value difference, use
   the Inventory value-correction API at
   `POST /api/v1/inventory/legal-entities/{entityId}/value-corrections` with
   the exact product, signed delta, inventory currency, open-period posting
   date, stable idempotency key, reason and (for a source-specific receipt
   correction) original receipt movement. Creation requires
   `inventory.revaluation.create`; the creator cannot approve the request.
6. A different authorized actor must approve and post the saved request at
   `POST /api/v1/inventory/legal-entities/{entityId}/value-corrections/{correctionId}/approve`
   with `inventory.revaluation.approve`. The command revalidates the currency,
   period/cutoff, locked valuation snapshot and saved layer allocations before
   posting one Ledger fact. FIFO spreads a general correction over remaining
   eligible layers by quantity and assigns the exact rounding residual
   deterministically. Moving Average changes carrying value and recalculates
   average cost without changing quantity. A source-specific correction
   retains receipt lineage; only its remaining open share is posted, and the
   consumed share is explicitly returned as unapplied rather than silently
   restating COGS.
7. If no approved source evidence or company accounting policy authorizes the
   correction, keep the affected workflow controlled and escalate to Inventory
   and Finance owners. Never treat a quantity adjustment as a value correction.
   A supported source reversal remains a separate compensating movement; never
   rewrite the original movement or historical journal.
8. Require zero unexplained quantity/value difference before releasing the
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

## Interrupted opening-stock posting

Inventory supports a durable 1–500 line opening batch through the Inventory
opening workspace. Creating a batch requires `inventory.opening.manage`; posting
requires `inventory.opening.post`; supplying a unit cost or currency also
requires `inventory.revaluation.manage`. There is no bulk-file parser. The
browser retains the saved line context in session storage after it receives a
batch ID, then re-reads and revalidates the server batch under the current
legal-entity authorization before enabling edits or posting.

1. In the Inventory opening workspace, reopen the batch in the same browser
   session. Wait for the server read and preflight to finish before taking any
   further action. If a temporary API failure occurs, use the retry action; the
   entry and post actions remain disabled until recovery succeeds.
2. Review the persisted line count and per-line preflight. Correct failed,
   unposted rows through the dialog's hash-checked correction action, then run
   preflight again. A posted row is immutable. Do not remove a persisted row or
   change its identity.
3. Post only after the intended lines pass preflight. Batch posting is
   resumable by its stable batch/line identity; after a lost posting response,
   reopen the same batch and retry the same operation. Do not create a new
   batch to retry an existing one.
4. Reconcile each posted movement, quantity, valuation, currency, location and
   traceability identity with its Inventory operation and Ledger fact before
   operational use. A partial batch remains a partial batch until every
   intended line is either corrected and posted or handled through an
   authorized business correction.
5. If the initial batch-create response is lost while the dialog remains
   mounted, use its existing check/retry action; the header key and line
   identities remain stable. After page reload, the UI looks up the batch using
   that exact request key through the legal-entity-scoped recovery endpoint and
   then applies warehouse-scope authorization before returning batch details.
   If the key returns not found, the uncommitted local draft is restored and
   retry keeps the same header and line identities. If browser session storage
   is unavailable/cleared, no key is available to the UI. Do not submit a new
   batch; reconcile the request with the authorized Inventory owner using its
   request identity, actor, time and correlation evidence before any retry.
   The API supports lookup by exact key, not batch enumeration. Do not infer
   commit state from an empty form.
6. Never remove partially posted rows with ad-hoc SQL. Never edit operation,
   movement, valuation, or Ledger tables directly.

## Recalculation and projection rebuild

1. Establish a repeatable-read source snapshot and record the movement
   high-water sequence, tenant/entity scope, period and migration version.
2. For the current Inventory balance rebuild, quiesce Inventory mutations
   database-wide because its table locks block writes across tenants/entities.
   Run the approved maintenance command for the target tenant/entity and retain
   its stdout/stderr and operator correlation record.
3. Independently verify movement count, balance count, reservation totals,
   valuation totals, source completeness and Ledger reconciliation before and
   after. The current command reports only its changed-row count; this is not
   a substitute for these reconciliation checks.
4. Compare the rebuilt result with the live read model after all pending
   messages are processed. A rebuild is not permission to overwrite source
   history.
5. Retain the run evidence and release Inventory mutation controls only after
   reconciliation passes. This global write interruption is an operational
   limitation of the current rebuild implementation.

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
