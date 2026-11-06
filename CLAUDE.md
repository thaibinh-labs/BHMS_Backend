# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Read and follow [AGENTS.md](AGENTS.md) and [docs/development/coding-standard.md](docs/development/coding-standard.md). Docs start at [docs/README.md](docs/README.md); `docs/archive/` is history only, and short stubs in `docs/` forward to current files.

## Commands

```bash
dotnet restore BHMS_Backend.slnx
dotnet tool restore
dotnet build BHMS_Backend.slnx
dotnet run --project src/AppHost
```

AppHost needs Docker and starts PostgreSQL in a persistent volume. Development startup applies migrations and seed.

Run test projects one at a time:

```bash
dotnet test tests/Domain.UnitTests -c Release
dotnet test tests/Application.UnitTests -c Release
dotnet test tests/Infrastructure.UnitTests -c Release
dotnet test tests/Web.FunctionalTests -c Release
dotnet test tests/Application.FunctionalTests -c Release
dotnet test tests/Infrastructure.IntegrationTests -c Release
dotnet test tests/Application.UnitTests --filter FullyQualifiedName~<Name>
```

`Application.FunctionalTests` and `Infrastructure.IntegrationTests` need Docker (real PostgreSQL via Aspire).

Formatting:

```bash
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore
dotnet csharpier format .
dotnet csharpier check .
```

Checks:

```bash
pwsh -File scripts/Test-Documentation.ps1
powershell -NoProfile -File scripts/Test-MessageResources.ps1
```

Migrations (set `ConnectionStrings__BHMS-BackendDb` privately first; see `docs/operations/database-migrations.md`):

```bash
dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --output-dir Data/Migrations
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext
```

## How a request flows

Endpoint group (`src/Web/Endpoints`, an `IEndpointGroup`, auto-discovered) → MediatR command or query → pipeline Logging, Authorization, Validation → handler → `MutationExecutor` for writes → `Result` mapped to HTTP in Web.

Use `src/Application/Properties/Rooms` and `src/Web/Endpoints/Rooms.cs` as the reference for a new slice.

## Rules

- Authorization is declared on the request with `[Authorize(capability, scope)]`, not on the endpoint. Every capability lives in `Application/Common/Security/Capabilities.cs` and `CapabilityCatalog.cs`.
- Handlers return `Result` for expected failures. Domain entities throw only for invariant violations. Map outcomes to the stable `code` values in `docs/integration/api-error-contract.md`; validation errors are 400.
- Writes go through `MutationExecutor`, so business data and success audit commit together; denial audits are written separately by `AuditDbContext`.
- Optimistic concurrency uses a client-supplied `Version`. States travel as canonical lowercase strings, such as `pending_move_in`.
- User-facing messages go in `.resx` files with en and vi variants. `tools/MessageGenerator` appears unused; don't build on it.
- Update `docs/integration/` when a contract changes, and don't edit a shared migration.
- Warnings are errors, so fix them rather than suppress them.
- `src/Web/Web.http` is stale; use the routes in `src/Web/Endpoints`.

## Status

Stages 0–2 are done (foundation through Room). Next are Stage 3 Tenant/Occupancy, then Contract/Deposit, Meter/Service, Invoice/Payment/Debt, remaining reports and release hardening. See `docs/implementation/plans/backend-implementation-strategy.md`. This repository has no CI, so run checks locally.
