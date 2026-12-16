# BankSaaS

A learning project: a core banking system with a double-entry ledger, safe concurrent transfers and an event-driven back end. It uses fake data only.

**Status:** day 1 of 16. Only the local infrastructure exists so far.

## Planned stack

| Layer | Technology |
| --- | --- |
| API | ASP.NET Core on .NET 10, modular monolith |
| Data | PostgreSQL, EF Core, Dapper |
| Read model | MongoDB (from day 8) |
| Messaging | RabbitMQ with an outbox |
| Cache | Redis |
| Front end | Angular 22 |

## Run the infrastructure

You need Docker Desktop.

1. Copy `.env.example` to `.env` and change the passwords.
2. Run `docker compose up -d`.
3. Run `docker compose ps` and wait until every service is `healthy`.

| Service | Address |
| --- | --- |
| PostgreSQL | `localhost:5432` |
| Redis | `localhost:6379` |
| RabbitMQ | `localhost:5672`, management page at http://localhost:15672 |
