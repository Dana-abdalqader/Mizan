# ADR 0001: Module boundaries and the shared transaction

- Status: Accepted
- Date: 2026-12-28

## Context

Mizan is a modular monolith with five modules: Identity, Accounts, Ledger, Transfers, Audit.
The rules we already have:

- Each module owns one PostgreSQL schema and its own `DbContext`.
- No module reads or joins another module's tables. It calls the other module's `.Contracts`.
- `ModuleBoundaryTests` enforces at project-reference level: a module references only
  `.Contracts` projects and `Mizan.SharedKernel`; contracts reference only the shared kernel and
  no data-access package; the shared kernel references no project.

The conflict: one internal transfer touches four modules in one go. It writes the idempotency
record and the transfer (Transfers), the journal entry and both balances (Ledger), checks the
accounts (Accounts), writes an audit record (Audit), and writes an outbox message. Invariants 4
and 7 say all of this must commit **together or not at all**. A half-written transfer is a
money bug: a debit with no transfer row, or a transfer marked Completed with no journal entry.

So we need one PostgreSQL transaction that spans several modules, without one module getting
access to another module's tables.

## Options considered

1. **One big `DbContext` for everything.** One transaction for free, but every module can see
   every table. It removes the boundary we are trying to keep. Rejected.
2. **`TransactionScope` (ambient `System.Transactions`).** Each module opens its own connection
   and they all enlist in an ambient transaction. With two connections Npgsql escalates to a
   distributed (two-phase) transaction, which PostgreSQL only supports with
   `max_prepared_transactions` and which is slow and fragile. The ambient scope also flows
   invisibly through `async` code, which makes bugs hard to see. Rejected.
3. **Eventual consistency between modules (saga).** Each module commits on its own and
   compensates on failure. Correct for calls to another system (the fake external bank in
   Phase 5), but for money that never leaves our database it adds failure states we do not need.
   Rejected for internal transfers.
4. **One shared connection and transaction per unit of work, owned by a small shared
   persistence project. Each module's own `DbContext` and Dapper calls join it.** Chosen.

## Decision

### A new shared project: `Mizan.SharedKernel.Persistence`

It holds only plumbing, no business tables:

- `DbSession` (scoped): one `NpgsqlConnection` and at most one `NpgsqlTransaction` for the
  current unit of work. It is created from an `NpgsqlDataSource`.
- `IUnitOfWork.ExecuteAsync(work, ct)`: opens the connection, begins the transaction (Read
  Committed), runs `work`, commits. On `40P01` (deadlock) or `40001` (serialization failure)
  it rolls back and runs the whole `work` again, a limited number of times, with jittered
  backoff. Each attempt runs in a **new DI scope**, so every `DbContext` starts with an empty
  change tracker and nothing from the failed attempt leaks into the retry.
- The outbox and inbox tables (schema `messaging`), because every module publishes through
  the same outbox inside the same transaction.

### How a module joins the transaction

- Each module registers its own `DbContext` mapped only to its own schema
  (`HasDefaultSchema("ledger")`, etc.).
- The `DbContext` is built on the session's connection (`UseNpgsql(session.Connection)`), and
  before it saves it calls `Database.UseTransaction(session.Transaction)`. A small
  `SaveChangesInterceptor` in the shared project does this, so no module can forget it.
- Dapper queries receive `session.Connection` and `session.Transaction` explicitly.
- A module never receives another module's `DbContext`. It only receives the other module's
  contract interface, for example `ILedgerPosting` from `Mizan.Ledger.Contracts`. The
  implementation lives inside the Ledger module and uses the Ledger `DbContext`.

So sharing the **transaction** does not mean sharing the **tables**. Transfers asks Ledger to
"post this entry" and Ledger decides how.

### Who commits

Only the outermost command handler (the endpoint's handler, or a Worker consumer) calls
`IUnitOfWork.ExecuteAsync`. Contract methods such as `ILedgerPosting.PostEntryAsync` never
commit; they require an active session transaction and throw if there is none. This makes
"one request, one commit" visible in code and testable.

### Boundary rules we add to `ModuleBoundaryTests`

The existing rules stay as they are. When the project is created in Phase 1 we extend them:

- A module may reference `.Contracts`, `Mizan.SharedKernel` and `Mizan.SharedKernel.Persistence`.
- `Mizan.SharedKernel.Persistence` may reference only `Mizan.SharedKernel`, and no module or
  contracts project.
- `.Contracts` projects still may not reference `Mizan.SharedKernel.Persistence` (already true:
  they may reference only the shared kernel).
- New test: every module's `DbContext` maps entities only to that module's schema.

### Database side

- One database, one schema per module: `identity`, `accounts`, `ledger`, `transfers`, `audit`,
  plus `messaging` for outbox and inbox.
- **No foreign keys across schemas.** A transfer stores `journal_entry_id` as a plain UUID.
  Integrity across modules is the job of the code inside one transaction, and of the nightly
  reconciliation (Phase 7). This keeps each module separable.
- Two roles: `mizan_migrator` owns the schemas and runs migrations; `mizan_app` is used by the
  running API and Worker, with only the grants it needs (no UPDATE or DELETE on journal tables).

## Consequences

- Good: all invariants that need atomicity hold, using plain PostgreSQL transactions and no
  distributed transaction.
- Good: modules still cannot touch each other's tables; the architecture tests show it.
- Cost: the boundary inside the database is a convention plus a test, not a permission. The
  `mizan_app` role can technically read every schema. We accept this for a monolith.
- Cost: every write path must go through `IUnitOfWork`. A handler that saves outside it will
  commit on its own. The "requires an active transaction" guard in contract methods catches
  the most dangerous case.
- Cost: retrying the whole unit of work means handlers must be safe to re-run from the start,
  which also pushes us toward side-effect-free handlers (no HTTP calls inside the transaction).
