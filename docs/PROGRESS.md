# Build progress

Source prompt: `docs/prompts/build-mizan.md`. Branch: `build/full-system`.

## Current phase

**Phase 0: Baseline — done.** Waiting for `next` before Phase 1.

## Done

### Phase 0: Baseline (2026-12-28)
- Read the whole repo: 5 modules plus Contracts, SharedKernel, Api with `/health`, empty Worker,
  docker-compose (PostgreSQL 17, Redis 8, RabbitMQ 4), CI workflow, 2 test projects.
- Tools on this machine: .NET SDK 10.0.405, Docker 29.10.1 (engine running).
- `dotnet build Mizan.slnx`: succeeded, 0 warnings, 0 errors.
- `dotnet test Mizan.slnx`: 19 passed, 0 failed
  (ArchitectureTests 17, Api.IntegrationTests 2 with Testcontainers PostgreSQL 17).
- ADR 0001: module boundaries and the shared transaction (`docs/adr/0001-...`).
- ERD in Mermaid: `docs/erd.md` (planned schema, updated per phase).
- Learning note: `docs/learning/02-module-boundaries.md`.

## Open problems

- docker-compose has no MongoDB service yet (needed in Phase 5). Added later, not now.
- README "day 1 of 16" status is stale; rewritten in Phase 10.

## Next step

Phase 1: Database and Ledger. Start by creating `Mizan.SharedKernel.Persistence` and extending
`ModuleBoundaryTests` as described in ADR 0001.
