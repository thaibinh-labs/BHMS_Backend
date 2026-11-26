# Backend application overview

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-21 (explicit Property context correction; dated verification recorded separately) |

BHMS Backend is a modular monolith on .NET 10 with ASP.NET Core Minimal APIs, MediatR,
FluentValidation, EF Core/Npgsql, Identity protected bearer tokens, and local Aspire orchestration.
The source projects and approved specifications define the actual boundaries.

## Responsibilities and dependency direction

| Boundary | Responsibility |
| --- | --- |
| Domain | Business entities, pure invariants, and state transitions; no outer-layer dependency |
| Application | Use cases, authorization/policy, validation, results, and inward-owned I/O ports |
| Infrastructure | EF Core/PostgreSQL, Identity, audit persistence, and external adapters |
| Web | HTTP Request/Response models, Problem Details mapping, authentication, and composition |
| AppHost / ServiceDefaults / Shared | Local orchestration, hosting/telemetry defaults, shared resource names |

Application depends on Domain; Infrastructure implements Application ports; Web composes the
application and adapters. Keep the existing IApplicationDbContext/EF Core approach; do not add a
generic repository or speculative services. See the [coding standard](../development/coding-standard.md).

## Current modules and request flow

Users and Access implement accounts, authentication, protected Owner, and DEC-074 contextual
membership/role/grant administration. Properties implements Property, Building, Floor and
[Room workflows](../integration/properties/room-contract.md), including scoped reads, commercial updates, lifecycle and parent guards.
Audit implements scoped list/detail/actor/filter reads; shared audit contracts serve all producers.
Tenant, Contract, billing and reporting remain roadmap work.

```text
HTTP authentication + active-account validation
  -> Web Request mapping
  -> Application logging -> authorization -> validation -> handler
  -> module policy + authoritative resource scope
  -> Domain behavior + Infrastructure I/O in the module transaction
  -> typed Result / safe DTO
  -> Web Response or Problem Details
```

Collections apply capability-aware scope before filters, totals, and pagination. Property/hierarchy,
Users, and Access mutations use shared transaction execution with module-specific attempt profiles.
The Users and Access mutation runners re-check authority inside the transaction after ordered row
locks. Access administration runs as Application commands and queries like every module: decisions in
the handlers, Identity and membership rows behind the `IAccessStore` port, authority reads through
`IAccessReader`, and the Access table invariants in a save interceptor every context applies.
Modules own current-access refresh, concurrency guards, domain rules, and audit snapshots.
Required success audit commits with the business write; required denials are written separately
after rollback. Shared execution translates known persistence conflicts; unknown faults remain exceptional. See [result handling](result-handling.md),
[audit core](audit-core-implementation.md), and [authorization](../integration/access/property-authorization.md).

## Reading and extending the system

Start with the [documentation index](../README.md), the relevant approved specification, and the
module API contract. Reuse existing vertical-slice and mapping conventions. Add a module's API
contract under integration, its unfinished delivery plan under implementation/plans, and dated
test results under evidence. Do not create future modules or endpoints merely to populate docs.

Room operations name their Property in the route and use the existing Property authorization
pipeline. Handlers verify Room/ancestor membership inside that context; mutations refresh access
inside Serializable execution. Room collection reads also require the route Property; cross-Property discovery is not exposed.
See the [Room contract](../integration/properties/room-contract.md).
