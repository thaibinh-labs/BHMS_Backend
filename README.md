# BHMS_Backend

The project based on the [Clean.Architecture.Solution.Template](https://github.com/jasontaylordev/CleanArchitecture) version 10.8.0.

## Build

Run `dotnet build` to build the solution.

## Run

To run the application:

```bash
dotnet run --project .\src\AppHost
```

The Aspire dashboard will open automatically, showing the application URLs and logs.

## Database migrations

Local Development applies committed migrations through AppHost. Production schema changes use
reviewed SQL or a migration bundle, never Web startup. See
[Database migration lifecycle](docs/database-migrations.md) and
[Configuration and secret boundary](docs/configuration-and-secrets.md).

## Code Styles & Formatting

The template includes [EditorConfig](https://editorconfig.org/) support to help maintain consistent coding styles for multiple developers working on the same project across various editors and IDEs. The **.editorconfig** file defines the coding styles applicable to this solution.

## Commit messages

Use the shared [BHMS Commit Convention](../BHMS_Specifications/00-foundation/commit-convention.md) for every commit. It defines the shared Conventional Commits format, backend vertical-slice and migration guidance, and traceability footers.

## Code Scaffolding

The template includes support to scaffold new commands and queries.

Start in the `.\src\Application\` folder.

Create a new command:

```
dotnet new ca-usecase --name CreateProperty --feature-name Properties --usecase-type command --return-type Guid
```

Create a new query:

```
dotnet new ca-usecase -n GetProperties -fn Properties -ut query -rt PropertiesVm
```

If you encounter the error *"No templates or subcommands found matching: 'ca-usecase'."*, install the template and try again:

```bash
dotnet new install Clean.Architecture.Solution.Template::10.8.0
```

## Test

The solution contains unit, integration, and functional tests.

To run the tests:
```bash
dotnet test
```

Application functional and Infrastructure integration tests start PostgreSQL through Aspire, so
Docker Desktop must be running for those suites. Web functional tests run in-process without Docker.
See [Testing strategy](docs/testing-strategy.md) for the unit/functional/integration boundaries
and commands that do not require Docker.

API errors use a stable Problem Details taxonomy documented in
[API Problem Details contract](docs/api-error-contract.md).
Safe logging, correlation, metrics, and tracing conventions are documented in
[Safe logging and observability](docs/safe-observability.md).
Allowed browser origins, HTTPS/HSTS middleware, and health probe boundaries are documented in
[Web security and health boundaries](docs/web-security-and-health.md).
Authentication/bootstrap/account lifecycle are documented in
[Identity P1](docs/identity-p1.md); data-driven RBAC and capability enforcement are documented in
[Capability authorization](docs/capability-authorization.md).


## Current property authorization

[DEC-074 implementation plan and runbook](docs/property-authorization-plan.md) records editable default/local roles, additive grants, delegated property administration, protected global Owner access, breaking /me replacement and explicit Development maintenance. Legacy global staff role unions no longer authorize Property operations. Reporting and frontend work remain separate.

## AutoMapper

[AutoMapper contributor guidance](docs/automapper-guidance.md) explains profile ownership,
registration, query projections, and adding mappings. The [adoption checklist](docs/automapper-implementation-plan.md)
records all nine migrated pairs and completed AM-0 through AM-6 acceptance: a clean Release build
and 439 passing tests. Real-license validation remains a separate follow-up when a key is supplied.
Existing business and API contracts remain authoritative.
