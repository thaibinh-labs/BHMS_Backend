# Testing strategy

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

Use the smallest test boundary that proves the behavior. Unit tests require no external
infrastructure; PostgreSQL suites exercise real adapters and database behavior through Aspire.

## Test boundaries

| Project | Responsibility | Docker |
| --- | --- | --- |
| `Domain.UnitTests` | Domain invariants, value objects, and lifecycle transitions | No |
| `Application.UnitTests` | Handlers, authorization, validation, and pipeline behavior using test doubles | No |
| `Infrastructure.UnitTests` | Adapter and configuration logic without external I/O | No |
| `Web.FunctionalTests` | HTTP contracts, mappings, authentication, middleware, and OpenAPI in-process | No |
| `Application.FunctionalTests` | Application workflows through HTTP/DI with real PostgreSQL | Yes |
| `Infrastructure.IntegrationTests` | Persistence adapters, constraints, and migrations with real PostgreSQL | Yes |
| `TestAppHost` | Shared Aspire fixture support; not a test suite | Yes |

HTTP/OpenAPI tests assert routes, response schemas, and pagination fields directly.
Schema identifiers follow Web contract names.
See [pagination](../integration/pagination.md) and [AutoMapper guidance](automapper-guidance.md) for focused checks.

## Commands

Build once, then run projects sequentially to avoid shared intermediate-output contention:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore

dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
```

Start Docker Desktop before running PostgreSQL suites:

```powershell
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
```

## Fixtures and isolation

`TestAppHost` provisions PostgreSQL. Functional tests use the real DI/MediatR pipeline;
integration tests exercise persistence adapters directly. Do not mock PostgreSQL semantics.

Account HTTP tests use a separate host to isolate credential rate limits. Test audit decorators
support rollback injection without replacing production transactions or Identity adapters.

`Respawn` resets application and Identity data in `public` before each functional test while
preserving `public.__EFMigrationsHistory`. Do not use `EnsureDeleted`/`EnsureCreated` for resets.

## Verification rules

- Build without warnings or errors and run the affected suites.
- Verify transaction rollback, audit atomicity, authorization scope, and concurrency at the real database boundary.
- Follow [database migration checks](../operations/database-migrations.md) for model changes.
- Run large-volume benchmarks separately; record their environment and measurement limits.
- Report commands, results, and environment limitations separately from product behavior.
