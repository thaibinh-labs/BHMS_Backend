# BHMS Backend

BHMS is a .NET 10 modular monolith using Clean Architecture, PostgreSQL, ASP.NET Core Identity,
and Aspire for local orchestration. The project originated from Clean.Architecture.Solution.Template
10.8.0; current BHMS standards and contracts govern implementation.

Start with the [documentation index](docs/README.md),
[application overview](docs/architecture/application-overview.md), and
[contributor instructions](AGENTS.md).

## Local build and run

Restore solution dependencies and repository-pinned tools before building a fresh checkout.
Provide private configuration as described in the [configuration guide](docs/operations/configuration-and-secrets.md).

```powershell
dotnet restore BHMS_Backend.slnx
dotnet tool restore
dotnet build BHMS_Backend.slnx
dotnet run --project src/AppHost
```

AppHost manages local PostgreSQL through Docker/Aspire. Development startup applies committed
migrations and idempotent seed; read the [migration runbook](docs/operations/database-migrations.md)
before connecting to an existing database. Production schema changes use reviewed deployment artifacts.

## Contributing and verification

Follow the [coding standard](docs/development/coding-standard.md),
[testing strategy](docs/development/testing-strategy.md), and shared
[commit convention](../BHMS_Specifications/00-foundation/commit-convention.md).
Use the pinned CSharpier tool for C#/XML layout; the coding standard documents brace verification.
Select tests at the actual behavior boundary. Unit and Web functional tests do not require Docker;
Application functional and Infrastructure integration suites use real PostgreSQL via Aspire.

```powershell
dotnet csharpier check .
pwsh -File scripts/Test-Documentation.ps1
pwsh -File scripts/Test-Documentation.Tests.ps1
```

The documentation scripts need PowerShell 7 (`pwsh`); Windows PowerShell 5.1 cannot run them.
The message resource check is the opposite: it needs Windows PowerShell 5.1 (`powershell`).
The documentation check is read-only. Historical test records are supporting evidence, not a
claim that tests or deployment have been reverified. The maintained
[implementation strategy](docs/implementation/plans/backend-implementation-strategy.md) identifies
current delivery boundaries and remaining work. Template scaffolding is not a BHMS contract;
follow the current result, authorization, mapping, and vertical-slice guidance before adding a use case.
