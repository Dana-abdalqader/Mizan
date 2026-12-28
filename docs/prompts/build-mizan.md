# Build Mizan end to end

You are working in my existing Mizan repo: a core banking system with a double-entry ledger. Today it has the solution structure (5 modules, Api, Worker), docker-compose, CI, and a `/health` endpoint with tests. Everything else is missing.

Build the complete, working system: database, back end, worker, Angular front end, health checks, security, performance work and delivery files. When it is done I will use it as a training ground: I will break it on purpose and watch what fails, and I will ask you for feature tickets that I implement myself. So clear code, strong tests and visible guards matter more than cleverness.

## 1. How to work during this build

**This prompt overrides the "How to work with me" section of `CLAUDE.md` for the build only.** You write all the code, including ledger, locking, idempotency and outbox. Do not wait for plan approval and do not ask me interview questions during the build. Every rule under `## Rules` in `CLAUDE.md` still applies.

- Work on a branch named `build/full-system`. Make small commits. Do not push, merge or rewrite history; I do that.
- Follow the phases in section 6, in order. A phase is done only when its "Done when" list is proven by commands you ran.
- At the end of each phase, stop and give me at most 10 lines: what works now, how to try it, what you decided, what is not done. Continue when I say `next`. If I say `run all`, continue through the phases without stopping.
- Keep `docs/PROGRESS.md` current: phase, done items, open problems, next step. When a session starts, read it first and continue from there.
- When something is ambiguous, choose the simplest option that respects the invariants, record it in `docs/adr/`, and carry on. Ask me only if a choice would destroy data or change the scope.
- Never claim something you did not run. If Docker, a browser or a tool is missing on my machine, say so and list what stays unverified. Never invent a performance number.
- Never make a test pass by weakening, skipping or deleting it. Fix the cause.
- Do not delete my Docker volumes, `.env` or user-secrets.
- Check the current stable, mutually compatible versions of packages before you add them. Use only free licences: no MediatR, AutoMapper, MassTransit, or FluentAssertions 8+. Plain handlers, manual mapping and xUnit asserts are enough.

## 2. Stack and shape

| Layer | Use |
| --- | --- |
| API and Worker | .NET 10, ASP.NET Core, modular monolith |
| Database | PostgreSQL 17: the source of truth for all money |
| Data access | EF Core for writes, Dapper for statements and reports |
| Read model | MongoDB for notifications and activity feed, written only by event consumers |
| Messaging | RabbitMQ with a hand-written outbox and inbox |
| Cache | Redis for slow-changing data and shared rate limits |
| Front end | Angular 22, TypeScript strict, standalone components, signals |
| Tests | xUnit, Testcontainers, Playwright, k6 |
| Observability | OpenTelemetry, Serilog, Grafana |

Keep the five modules: Identity, Accounts, Ledger, Transfers, Audit.

- Each module owns one PostgreSQL schema and its own DbContext. No module reads or joins another module's tables; it calls the other module's `.Contracts`.
- One internal transfer touches several modules but must commit in **one** PostgreSQL transaction. Design how modules share the connection and transaction without breaking the boundary, and explain it in ADR 0001. If you need a new shared project, extend `ModuleBoundaryTests` to describe the new rule. Do not loosen the existing rules.
- Inside a module: domain, application handlers, infrastructure, endpoints. No generic repository, and no interface with a single implementation unless a test or a boundary needs it.

## 3. Scope

| Role | Can do |
| --- | --- |
| Customer | See own accounts, statement, notifications; transfer internally and to a fake external bank |
| Teller (maker) | Create customers, request account opening, deposit, withdraw, request account freeze |
| Manager (checker) | Approve or reject requests, reverse a transfer, read the audit log |

Out of scope: loans, cards, currency exchange, real KYC, microservices, Kubernetes. Fake data only.

## 4. Invariants

These may never break. Enforce each one in the database wherever PostgreSQL can, not only in C#, and cover each with a test.

1. In every journal entry, total debits equal total credits, per currency.
2. Journal entries and lines are append-only. Corrections are reversing entries. The application's database role has no UPDATE or DELETE on them.
3. A customer balance never goes below zero, even with 100 parallel requests. Internal bank accounts (cash, external clearing) are exempt.
4. The same request sent twice produces one transfer.
5. Money is `decimal` in C#, `numeric(19,4)` in PostgreSQL, and a string in JSON so JavaScript never rounds it. Validate decimals by currency: JOD has 3. Reject excess decimals; do not round silently.
6. The person who requests a sensitive operation cannot approve it.
7. The stored balance always equals the sum of the journal lines. It is updated in the same transaction as the entry.

## 5. Quality bar

### Security
- ASP.NET Core Identity with lockout. Access JWT of about 10 minutes, kept in memory in the browser. Refresh token in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie, stored hashed, rotated on every use, with the whole family revoked when an old one is reused.
- Authorization by policy, denied by default. Customer queries are filtered by the owner taken from the token. Someone else's account returns 404. Add an automated test that tries another customer's data on **every** customer endpoint, and fails when a new endpoint is not covered.
- TOTP step-up for transfers above a configurable limit. A code cannot be used twice.
- Rate limits on login, refresh and transfers. Request size limits, strict CORS, security headers including a CSP that the Angular app really runs under.
- Validate all input. Parameterised SQL only. Errors are ProblemDetails with a trace id and no internals.
- Append-only audit record for every sensitive operation, written in the same transaction.
- No secrets in the repo or images. Mask account numbers in logs. Add a test that captures logs and proves that passwords, tokens and full account numbers do not appear.
- Separate database roles for migrations and for the running app.

### Health checks
- `/health/live`: the process responds. It checks no dependency, so a database outage does not cause a restart loop.
- `/health/ready`: PostgreSQL down gives `Unhealthy` and 503. Redis, RabbitMQ or MongoDB down gives `Degraded` and 200, because internal transfers must still work without them.
- Keep `/health` behaving as its existing tests expect.
- Every check has a short timeout, and public responses reveal no details.
- The Worker has its own live and ready checks, including "the outbox loop ran recently".
- Every container in docker-compose has a health check, and services start in dependency order.

### Performance
- Statement uses keyset pagination and a running balance from a window function, and stays correct across pages.
- A repeatable seeder creates at least one million journal lines.
- Every important query has a suitable index, justified by `EXPLAIN (ANALYZE, BUFFERS)` before and after.
- No N+1 queries: test the query count on list endpoints. Read queries use no tracking.
- Async all the way with `CancellationToken`. No `.Result` or `.Wait()`.
- Never decide a debit from a cached balance.
- k6 scripts for reads and transfers. Record p50, p95, p99, error rate and the machine used in `docs/performance.md`. Fix the two slowest points and show the difference.

### Resilience
- Every external call has a timeout. Retry only what is safe to repeat, with backoff and jitter.
- If Redis is down, the API continues: skip the cache and fall back to an in-process rate limiter.

## 6. Phases

### Phase 0: Baseline
Read the whole repo. Run build and tests. Create the branch, `docs/PROGRESS.md`, ADR 0001 (module boundaries and the shared transaction) and an ERD in Mermaid at `docs/erd.md`.
**Done when:** existing tests pass, or you have reported exactly why they cannot run.

### Phase 1: Database and Ledger
`Money` value object, ledger accounts, journal entries and lines, stored balances, `PostEntry` (entry + balances in one transaction), reversal. Migrations with constraints, including a deferred constraint trigger that rejects unbalanced entries at commit. Database roles.
**Done when:** tests prove invariants 1, 2, 5 and 7 with raw SQL attempts as well as through the code, and a failure halfway leaves nothing behind.

### Phase 2: Identity and security base
Login, refresh, logout, roles, policies, TOTP enrolment, lockout, ProblemDetails, security headers, OpenAPI. A development-only seeder for demo users of each role, with passwords read from local configuration.
**Done when:** tests cover refresh rotation, reuse detection, lockout and deny-by-default.

### Phase 3: Accounts and Audit
Customers, account opening and freezing through maker-checker, deposit, withdrawal, statement, audit log. `ApprovedBy <> RequestedBy` is both a server rule and a database constraint. Two managers deciding at once: one wins, the other gets 409.
**Done when:** the full teller and manager flow works through the API, and the ownership test covers every customer endpoint.

### Phase 4: Internal transfers
- One transaction holds the idempotency record, transfer, journal entry, balances, audit record and outbox message.
- Lock both accounts with `SELECT ... FOR UPDATE` in a fixed order. Retry the whole transaction on `40P01` and `40001`, a limited number of times.
- `Idempotency-Key` is required and scoped to the user, with a unique constraint and `INSERT ... ON CONFLICT DO NOTHING`. Same key and body returns the same answer; same key with a different body is an error.
- States: Pending, Completed, Failed, Reversed, with only the allowed transitions.
- Daily limit that holds under concurrency, TOTP step-up, reversal by a manager. Decide and document what happens when the receiver has already spent the money.
- Write an ADR comparing row locks with optimistic concurrency using `xmin`.

**Done when:** these pass repeatedly: 100 parallel withdrawals from one account; A→B and B→A together without deadlock errors reaching the client; 20 parallel requests with one key creating one transfer; parallel transfers that cannot exceed the daily limit.

### Phase 5: Outbox, Worker and external bank
- Worker claims outbox rows with `FOR UPDATE SKIP LOCKED` and publishes with publisher confirms. Consumers are idempotent through an inbox. Limited retries, then a dead-letter queue.
- Notifications and activity feed in MongoDB, upserted by message id. A command rebuilds them from PostgreSQL.
- A small fake bank service that can be slow, fail, or time out after actually accepting the transfer. Use timeout, retry and circuit breaker.
- **A timeout means unknown, not failed.** The transfer stays Pending, the Worker asks for its status by reference, and money returns through a reversing entry only after a confirmed failure.

**Done when:** tests prove no message is lost if the Worker dies between publish and marking as sent, duplicates have no effect, internal transfers work with RabbitMQ and MongoDB stopped, and the timeout case never refunds early.

### Phase 6: Angular front end
In `web/`. Generate the API client from OpenAPI.
- Customer: login, accounts, statement with filters and incremental loading, three-step transfer (enter, review, result), notifications.
- Teller: customers, deposit, withdrawal, requests. Manager: approvals, reversal, audit log.
- Route guards for usability only; the server decides. One shared refresh call when several requests get 401 together.
- The idempotency key is created once per operation and reused on retry.
- Arabic and English, with correct RTL. Loading, error and empty states on every screen. Keyboard and screen-reader accessible. Clean, calm, responsive design.

**Done when:** Playwright passes for login, a transfer that changes both balances, a double click producing one transfer, and maker-checker. Look at the main screens in both languages and fix what looks wrong.

### Phase 7: Health, observability and reconciliation
All health checks from section 5. Traces that continue from API through outbox and RabbitMQ to the Worker. Structured logs with trace id. A Grafana dashboard: request rate, errors, latency, age of the oldest outbox message. At least two alerts. A nightly reconciliation job that compares balances with journal lines and reports differences without fixing them.
**Done when:** you stopped each dependency in turn and recorded the real health result, one transfer shows as a single trace, and a manually corrupted balance in a test database is detected.

### Phase 8: Performance
Seeder, query plans, Redis, k6 and `docs/performance.md`, as in section 5.
**Done when:** the document holds measured before and after numbers and the exact commands to repeat them.

### Phase 9: Security review and delivery
- Review the system against the OWASP API Security Top 10. Write findings to `docs/security-review.md` with severity and `file:line`. Fix critical and high ones.
- Multi-stage Dockerfiles with a non-root user. One command starts the whole system locally.
- CI: build, all tests, front-end build and lint, dependency, secret and image scanning.
- Migrations run as a separate step, never at app start. Backup and restore scripts, tested with a real restore. A runbook for deploy, rollback and restore. Do not deploy anywhere.

**Done when:** a fresh clone starts by following only the README.

### Phase 10: Turn it into a training ground
**a. `docs/break-lab.md`.** At least 15 experiments, one table row each: the guard, `file:line`, how to break it, what I should observe, which test should fail. Include: remove the row lock, remove lock ordering, remove the unique key, publish directly instead of using the outbox, remove the inbox check, remove the ownership filter, use a cached balance for a debit, drop an index, add `.Result`, refund on timeout, and stop each dependency. **Carry out every experiment yourself on a throwaway branch.** If no test fails when a guard is removed, the test suite has a hole: add the missing test.

**b. `docs/backlog.md`.** At least 12 features that you did **not** build, ordered from easy to hard, each with the user need, modules touched and concept it teaches. For example: saved beneficiaries, statement export, scheduled transfers, transfer fees, suspicious-activity rules, two approvers above a limit. Do not include a solution.

**c. Slash commands** in `.claude/commands/`:
- `break.md`: on a new branch, plant one realistic fault, optionally in the area I name. Do not say where it is, and keep the commit message neutral. Give me only the symptom a user would report. Answer my questions with questions. Give a hint only when I ask, one level at a time. When I solve it, ask me for symptom, cause, fix and prevention.
- `feature.md`: give me a ticket for the backlog item I name, or suggest one for my level: story, acceptance criteria, edge cases, and questions I must answer before coding. No code, and no naming of the files or pattern to use. When I say `done`, review my diff in order of severity with `file:line`, and explain each problem without writing the fix.
- `rebuild.md`: for one named piece (`posting`, `locking`, `idempotency` or `outbox`), on a new branch, replace the implementation with a stub that throws and keep the tests. I write it again from zero, and you only review.

**d. `CLAUDE.md`.** Keep Stack, Shape and Rules, and update them to match reality. Replace "How to work with me" with:

```markdown
## How to work with me
- The base system is built. From now on I write the code and you coach.
- Do not write or edit production code unless I say "write it for me".
- Explain the trade-off first, then ask me what I would do.
- When I am stuck: a question first, then a hint, then a small example that is not from this codebase.
- Review my diffs by severity with file:line. Do not fix them for me.
- After each feature, ask me 3 interview questions about it, one at a time.
```

**e. README.** What it is, architecture diagram, one-command start, demo roles, key decisions, measured numbers, and an honest line that the base was built with AI assistance.

**Done when:** all tests pass, the working tree is clean, every break-lab experiment was carried out, and you created the local tag `v1-reference` so I can always return to a working version.

## 7. Learning notes

At the end of every phase, add one short note in `docs/learning/`, continuing the numbering after `01-health-check.md`. Match that file's style exactly: Jordanian Arabic, simple words, English technical terms, and the same headings (المشكلة، رحلة الطلب، القرارات، الفخ، سؤال المقابلة). Explain the real code of that phase. These notes are how I will understand the system before I break it.

## Start

Begin with Phase 0 now.
