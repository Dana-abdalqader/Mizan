# Entity relationship diagram

This is the planned schema, written in Phase 0. It is updated as each phase lands, so it always
matches the migrations.

Rules shown here:

- One schema per module. Relationships **inside** a schema are real foreign keys.
- Relationships **across** schemas (dotted lines below) are only IDs, with no foreign key.
  See ADR 0001.
- Money columns are `numeric(19,4)`. Currency is an ISO 4217 code (`JOD` has 3 decimals).

## Per module

```mermaid
erDiagram
    %% ---------- identity ----------
    IDENTITY_USERS {
        uuid id PK
        text user_name UK
        text email UK
        text password_hash
        text totp_secret_protected "nullable"
        int access_failed_count
        timestamptz lockout_end "nullable"
    }
    IDENTITY_ROLES {
        uuid id PK
        text name UK "Customer, Teller, Manager"
    }
    IDENTITY_USER_ROLES {
        uuid user_id PK, FK
        uuid role_id PK, FK
    }
    IDENTITY_REFRESH_TOKENS {
        uuid id PK
        uuid user_id FK
        uuid family_id "revoke the whole family on reuse"
        bytea token_hash UK "never the raw token"
        timestamptz expires_at
        timestamptz used_at "nullable"
        timestamptz revoked_at "nullable"
    }
    IDENTITY_TOTP_USED_STEPS {
        uuid user_id PK, FK
        bigint time_step PK "a code cannot be used twice"
    }
    IDENTITY_USERS ||--o{ IDENTITY_USER_ROLES : has
    IDENTITY_ROLES ||--o{ IDENTITY_USER_ROLES : has
    IDENTITY_USERS ||--o{ IDENTITY_REFRESH_TOKENS : owns
    IDENTITY_USERS ||--o{ IDENTITY_TOTP_USED_STEPS : used

    %% ---------- accounts ----------
    ACCOUNTS_CUSTOMERS {
        uuid id PK
        uuid user_id UK "identity user, nullable"
        text full_name
        text national_id UK "fake data only"
        uuid created_by
        timestamptz created_at
    }
    ACCOUNTS_ACCOUNTS {
        uuid id PK
        uuid customer_id FK
        text account_number UK "masked in logs"
        char3 currency
        text status "PendingApproval, Active, Frozen, Closed"
        uuid ledger_account_id UK "ledger id, no FK"
        numeric daily_transfer_limit
        timestamptz opened_at
    }
    ACCOUNTS_REQUESTS {
        uuid id PK
        text kind "OpenAccount, FreezeAccount"
        uuid account_id "nullable"
        uuid customer_id FK
        jsonb details
        text status "Pending, Approved, Rejected"
        uuid requested_by
        uuid decided_by "CHECK decided_by <> requested_by"
        timestamptz decided_at
        xid xmin "concurrency token: one manager wins"
    }
    ACCOUNTS_CUSTOMERS ||--o{ ACCOUNTS_ACCOUNTS : owns
    ACCOUNTS_CUSTOMERS ||--o{ ACCOUNTS_REQUESTS : about

    %% ---------- ledger ----------
    LEDGER_ACCOUNTS {
        uuid id PK
        text code UK "e.g. CASH-JOD, CLEARING-JOD, CUST-..."
        text kind "Customer, Internal"
        char3 currency
        numeric balance "CHECK kind = Internal OR balance >= 0"
        timestamptz updated_at
    }
    LEDGER_JOURNAL_ENTRIES {
        uuid id PK
        text reference
        text description
        uuid reverses_entry_id UK "nullable, FK, reversed at most once"
        uuid created_by
        timestamptz created_at
    }
    LEDGER_JOURNAL_LINES {
        bigint id PK
        uuid entry_id FK
        uuid ledger_account_id FK
        char3 currency
        char1 side "D or C"
        numeric amount "CHECK amount > 0"
    }
    LEDGER_JOURNAL_ENTRIES ||--|{ LEDGER_JOURNAL_LINES : "has 2 or more"
    LEDGER_ACCOUNTS ||--o{ LEDGER_JOURNAL_LINES : "posted to"
    LEDGER_JOURNAL_ENTRIES |o--o| LEDGER_JOURNAL_ENTRIES : reverses

    %% ---------- transfers ----------
    TRANSFERS_IDEMPOTENCY {
        uuid user_id PK
        text idempotency_key PK
        bytea request_hash "same key, other body = error"
        int response_status
        jsonb response_body
        timestamptz created_at
    }
    TRANSFERS_TRANSFERS {
        uuid id PK
        uuid requested_by
        text idempotency_key
        text kind "Internal, External"
        uuid from_account_id "accounts id, no FK"
        uuid to_account_id "nullable, accounts id"
        text external_iban "nullable"
        numeric amount
        char3 currency
        text status "Pending, Completed, Failed, Reversed"
        uuid journal_entry_id "ledger id, no FK"
        uuid reversal_entry_id "nullable"
        text external_reference "nullable"
        timestamptz created_at
        timestamptz updated_at
    }
    TRANSFERS_DAILY_USAGE {
        uuid account_id PK
        date day PK
        numeric total "row locked while checking the limit"
    }

    %% ---------- audit ----------
    AUDIT_LOG {
        bigint id PK
        timestamptz occurred_at
        uuid actor_id
        text action
        text entity_type
        text entity_id
        text trace_id
        jsonb data "no secrets, masked numbers"
    }

    %% ---------- messaging (shared plumbing) ----------
    MESSAGING_OUTBOX {
        uuid id PK "also the message id"
        text type
        jsonb payload
        text traceparent
        timestamptz occurred_at
        timestamptz sent_at "nullable"
        int attempts
        text last_error
    }
    MESSAGING_INBOX {
        uuid message_id PK
        text consumer PK
        timestamptz processed_at
    }
```

## Links across modules (IDs only, no foreign keys)

```mermaid
flowchart LR
    U[identity.users] -.user_id.-> C[accounts.customers]
    A[accounts.accounts] -.ledger_account_id.-> L[ledger.accounts]
    T[transfers.transfers] -.from/to_account_id.-> A
    T -.journal_entry_id.-> E[ledger.journal_entries]
    T -.requested_by.-> U
    AU[audit.log] -.actor_id.-> U
```

## Invariants enforced by the database

| # | Invariant | Where |
| --- | --- | --- |
| 1 | Debits equal credits per currency in every entry | Deferred constraint trigger on `ledger.journal_lines`, checked at commit |
| 2 | Journal is append-only | `mizan_app` has no UPDATE/DELETE grant; trigger rejects them too |
| 3 | Customer balance never below zero | `CHECK` on `ledger.accounts` |
| 4 | One transfer per idempotency key | Primary key `(user_id, idempotency_key)` |
| 5 | Money is exact | `numeric(19,4)` columns, `amount > 0` checks |
| 6 | Requester cannot approve | `CHECK (decided_by <> requested_by)` on `accounts.requests` |
| 7 | Balance equals sum of lines | Updated in the same transaction as the entry; nightly reconciliation |
