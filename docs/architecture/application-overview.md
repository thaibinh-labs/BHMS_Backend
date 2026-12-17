# Application overview

A .NET 10 modular monolith with ASP.NET Core Minimal APIs, MediatR, FluentValidation, EF Core on
PostgreSQL and ASP.NET Core Identity. Aspire runs it locally.

## Layers

| Project | Responsibility |
|---|---|
| `Domain` | Business entities, invariants and state transitions |
| `Application` | Use cases, authorisation, validation and the ports they need |
| `Infrastructure` | EF Core, Identity, audit storage, file storage and idempotency |
| `Web` | HTTP endpoints, request and response models, error mapping and composition |
| `AppHost`, `ServiceDefaults`, `Shared` | Local orchestration, hosting defaults and shared names |

`Application` depends on `Domain`, `Infrastructure` implements the `Application` ports, and `Web`
composes them.

## Modules

| Module | Covers |
|---|---|
| `Properties` | Properties, buildings, floors and rooms |
| `Tenants` | Tenant profiles and identity documents |
| `Contracts` | Contracts, participants and deposits |
| `Billing` | Meters, readings, services, prices and charges |
| `Invoices`, `Payments` | Invoices, payments, allocation and derived debt |
| `Reports` | Dashboard, report drill-down and search |
| `Users`, `Access` | Accounts, sign-in and roles per Property |
| `Audit` | Audit history |

## Request flow

```text
endpoint -> command or query
         -> logging -> authorisation -> validation -> transaction
         -> handler -> Result
         -> response or Problem Details
```

- Authorisation is declared on the request as a capability and a scope. Property scope is applied
  before filters, counts and paging.
- A command runs in one transaction, so the change and its audit record commit together
  ([decision](../decisions/adr-002-one-transaction-per-command.md)).
- Expected failures are returned as `Result` values ([result handling](result-handling.md)).

To add a module, follow [adding a module](../development/new-module.md). API contracts are under
[integration](../integration/api-error-contract.md).
