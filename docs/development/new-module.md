# Adding a module

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); [coding standard](coding-standard.md); current source |
| Last reviewed | 2026-11-13 (written from the Rooms slice; not yet used for a new module) |

Copy the Rooms slice: `src/Application/Properties/Rooms/` and `src/Web/Endpoints/Rooms.cs`. This
checklist names every place a new module touches. The [quality checklist](coding-standard.md)
in section 8.1 still applies to each change.

## Layout

```text
src/Domain/<Module>/                       entities, value objects, invariants
src/Application/<Module>/
  Commands/<UseCase>/                      command, validator, handler, one type per file
  Queries/<UseCase>/                       query, validator, handler, one type per file
  Auditing/<Module>AuditDefinitions.cs     audited fields and visibility
  Mapping/<Module>MappingProfile.cs        entity to DTO
  <Module>Errors.cs                        the module's ApplicationError factories
src/Infrastructure/Data/Configurations/    one IEntityTypeConfiguration per entity
src/Web/Endpoints/<Module>.cs              one IEndpointGroup under /api/v1
src/Web/Contracts/<Module>Contracts.cs     request and response records
src/Web/Mapping/                           DTO to response profile
docs/integration/<module>/                 the HTTP contract
```

## Checklist

1. Find the `[P1]` requirement and confirm its checkpoint is authorized.
2. Domain: put invariants in entity methods and state rules in an outcome enum such as
   `LifecycleTransitionOutcome`. Business records use `uint Version` mapped to `xmin`.
3. Requests: declare `[Authorize(capability, scope)]` on every request. Apply Property scope in SQL
   before filters, counts and paging.
4. Writes: make the command an `ITransactionalRequest`; `TransactionBehaviour` commits the change
   and its success audit together.
5. Audit: add the action constants to `AuditAction`, put `[Audited(action)]` on each command and
   name its members by the convention (`<ResourceType>Id`, `PropertyId`, `Reason`). Declare fields,
   the entity map and the operations in a `<Module>AuditDefinitions` class and register it in
   `CreateAuditCatalog` in `Application/DependencyInjection.cs`. The handler only adds what the
   pipeline cannot see, through `IAuditScope`. The catalog fails at startup when a definition or
   command is invalid. See [audit implementation](../architecture/audit-core-implementation.md).
6. Errors and messages: expected failures return `Result` with codes from the
   [API error contract](../integration/api-error-contract.md). Every message has an English and a
   Vietnamese `.resx` entry.
7. Capabilities: add new ones to `Capabilities.cs` and `CapabilityCatalog.cs`; the seeder grants
   them to default roles.
8. Web: the endpoint group already requires an authenticated user; add `AllowAnonymous` only with a
   reason. Map responses through a profile, and mark non-nullable request members `[JsonRequired]`.
9. Persistence: add the DbSet to `ApplicationDbContext` and `IApplicationDbContext`, and one
   reviewed migration.
10. Contract: write `docs/integration/<module>/` and update the frontend adapter and its Zod schema
    in the same change.
11. Tests: unit tests for rules, handlers and validators; Web tests for routes; functional tests
    against PostgreSQL for authorization, audit and concurrency. See the
    [testing strategy](testing-strategy.md).
