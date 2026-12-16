# Bank project
Stack: .NET 10, ASP.NET Core, EF Core, Dapper, PostgreSQL (source of truth), MongoDB (read model, written only by event consumers), RabbitMQ, Redis, Angular 22.
Shape: modular monolith. A module never reads another module's tables.

## Rules
- Money is decimal. Never double or float.
- Journal entries are append-only. Fix mistakes with a reversal.
- Every transfer endpoint requires an Idempotency-Key header.
- Integration tests use Testcontainers, never the EF in-memory provider.
- No secrets in the repo. Never log tokens, passwords or full account numbers.

## How to work with me
- I am learning. Explain the trade-off before you write code.
- Propose a plan and wait for my approval.
- For ledger, locking, idempotency and outbox: review my code, do not write it.
- After each feature, ask me 3 interview questions about it.
