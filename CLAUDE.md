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

Tests (build once, then reuse it):

```bash
dotnet build BHMS_Backend.slnx -c Release
dotnet test tests/Application.UnitTests -c Release --no-build --filter FullyQualifiedName~<Name>
dotnet test tests/Application.FunctionalTests -c Release --no-build
dotnet test BHMS_Backend.slnx -c Release --no-build
```

The last line runs all six projects in parallel: about 2.5 minutes, against about 5 one at a time. `Application.FunctionalTests` (about 2 min) and `Infrastructure.IntegrationTests` need Docker (real PostgreSQL via Aspire); `Web.FunctionalTests` takes about 1 min, and the unit projects take seconds.

Test in tiers so a change isn't tested longer than it needs:

1. While working: only the tests for the code you touched, with `--filter`.
2. Before a commit: build with 0 warnings, `dotnet csharpier check .`, and the test projects for the layers you changed (Domain → Domain.UnitTests; Application → Application.UnitTests and Application.FunctionalTests; Infrastructure → Infrastructure.UnitTests, and Infrastructure.IntegrationTests for persistence or migrations; Web → Web.FunctionalTests).
3. Full suite: once before opening a PR, or leave it to CI, which runs everything on each PR. Don't run the full suite again after a fix that touches one layer.

Run long suites in the background, and run the frontend checks at the same time.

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
- User-facing messages go in `.resx` files with en and vi variants.
- Update `docs/integration/` when a contract changes, and don't edit a shared migration.
- Warnings are errors, so fix them rather than suppress them.

## Status

Stages 0–2 are done (foundation through Room). Next are Stage 3 Tenant/Occupancy, then Contract/Deposit, Meter/Service, Invoice/Payment/Debt, remaining reports and release hardening. See `docs/implementation/plans/backend-implementation-strategy.md`. `.github/workflows/backend-ci.yml` defines CI, but it runs only once the repository has a GitHub remote, so run checks locally too.
