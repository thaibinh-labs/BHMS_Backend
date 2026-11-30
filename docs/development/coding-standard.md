# BHMS Backend Coding Standard

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-12 (added the change quality checklist) |

This standard is for developers and coding agents contributing to `BHMS_Backend`. It combines the repository's established contracts with practical .NET guidance. The repository's `.editorconfig`, build settings, approved decisions, and business specifications are the enforceable sources of truth; this document explains how to apply them.

## 1. Non-negotiable project baseline

- Target the framework and package versions already selected in the repository. Shared build properties currently target `net10.0`, enable nullable reference types and implicit usings, and treat warnings as errors. Do not downgrade or override these settings to hide a problem.
- Follow `.editorconfig` for formatting and naming: four spaces, LF endings, final newline, file-scoped namespaces, PascalCase public types/members, camelCase parameters/locals, and underscore-prefixed private instance fields. Private static fields use the configured `s_` prefix. Preserve existing conventions where a setting is only a suggestion.
- Use clear, descriptive names. Use `Async` suffixes for asynchronous methods. Use `var` only when the assigned type is apparent, consistent with the current `.editorconfig` preference for explicit types otherwise.
- Prefer simple, readable code over clever abstractions. Add comments to explain a non-obvious reason, invariant, or constraint; do not narrate syntax.
- Keep public APIs and persisted contracts deliberate. Changes to route, payload, error code, authorization, schema, audit event, or concurrency behavior require review against their owning specification and docs.

### 1.1. Consistent formatting and readable layout

- Use the local CSharpier version pinned in `.config/dotnet-tools.json`; `.editorconfig` defines shared settings. Avoid competing layout formatters.
- Use UTF-8, LF endings, a final newline, four-space C# indentation, two-space XML indentation, and a 100-column wrapping target.
- Use Allman braces and braces for control flow. Let the formatter wrap long declarations, calls, and fluent chains.
- Keep related statements together, including an operation and its immediate error check. Use exactly one blank line between distinct logical steps, registration responsibilities, and test Arrange/Act/Assert sections.
- Avoid blank lines inside fluent chains or between a comment and its code. Choose logical groups during code review; let CSharpier handle layout and redundant whitespace.
- Apply incrementally to edited code without changing behavior or reformatting unrelated files.
- Keep short expressions readable. Review naming, method extraction, and other design changes separately from formatting; preserve business behavior and contract values.
- Preserve generated files and versioned EF migrations through `.csharpierignore`. Other file types follow their editor settings; preserve Markdown hard line breaks.
- Run the commands below from the repository root. On a fresh checkout, restore solution dependencies first. Before completing a formatting change, review the diff, preserve staging, build, and run the suites in [Testing strategy](testing-strategy.md).

```powershell
dotnet tool restore
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore
dotnet csharpier format .
dotnet csharpier check .
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes
```

### 1.2. Names, comments and commits

- Import a namespace with a `using` directive; do not write a fully qualified type name in code.
  When a member or another type hides the name, add a file-level alias with a one-line comment,
  such as `using RoleNames = BHMS_Backend.Domain.Constants.Roles;`. `global::` belongs only in
  generated code. Full names inside strings and `cref` are fine.
- Comment only what the code cannot say: a non-obvious reason, an invariant, a constraint or a
  maintenance hazard that a reader would otherwise break. Do not restate a name, a signature or
  the next line, and do not comment to describe a step ("check the status", "build the result").
- State a business rule in plain words, as the rule itself. A comment never carries a
  specification ID (`REQ-`, `BR-`, `WF-`, `AC-`, `DEC-`) and never names a delivery phase, such as
  a stage, slice or checkpoint. Tracing code to the specification belongs to
  `docs/implementation/traceability/`.
- A vague comment ("per the business rule", "as required") says nothing: either state the rule or
  delete the comment.
- Treat equivalent members alike: comment all of them or none.
- Comments carry no figures that go stale, such as timings or counts.
- Add XML documentation only to a public API whose name and signature are not enough. A test
  class or a test method needs none: its name says the behavior.
- Commit subjects, bodies, branch names and pull request text follow the same rule: describe the
  change by its content, with no specification ID and no stage, slice or checkpoint number.
- Commits follow the shared BHMS commit convention in
  [commit convention](commit-convention.md):
  `<type>(<scope>): <imperative summary>`, lowercase, at most 72 characters, one coherent change.
  The body is a list of capitalized `- ` bullet points. Do not add AI attribution lines.

## 2. Architecture and dependency direction

This repository is a modular monolith based on Clean Architecture. Keep the existing project boundaries:

| Project | Responsibility | Must not own |
| --- | --- | --- |
| `Domain` | Business entities/value objects, invariants, domain events | EF Core, ASP.NET Core, transport or provider details |
| `Application` | Use cases, validation, authorization decisions, orchestration, application ports | HTTP response formatting or provider-specific persistence |
| `Infrastructure` | EF Core/Npgsql, external adapters, persistence configuration | Business policy that belongs to Domain/Application |
| `Web` | HTTP endpoints, authentication middleware, API mapping, composition | Core business rules or direct business-data access that bypasses Application |
| `ServiceDefaults`, `AppHost`, `Shared` | Hosting/observability defaults, local orchestration, intentionally shared contracts | New business behavior unless an existing decision assigns it there |

Dependencies point inward: Domain has no project dependency; Application depends on Domain; Infrastructure implements ports owned inward; Web composes the application and infrastructure. Keep each use case close to its business module. Do not create a generic repository, duplicate the existing MediatR pipeline, add a pass-through service layer, or create a new project merely to follow a generic pattern. In particular, use the established `IApplicationDbContext` and EF Core design unless an approved decision changes it.

For mechanical DTO conversion, follow the [AutoMapper contributor guidance](automapper-guidance.md).
Keep profiles in their owning layer/module and preserve explicit domain mutations, authorization,
audit production, and reader-specific masking. Validate query projections against PostgreSQL;
mapping configuration validation alone does not prove provider behavior.

## 3. Domain and application behavior

- Make invalid business state difficult to represent. Put invariants and valid state transitions in the Domain, not only in an endpoint or validator.
- Use Application handlers to coordinate one use case: load required state, authorize, invoke domain behavior, persist, and return an application result.
- Keep input validation distinct from business invariants. Validators provide early, field-oriented feedback; domain methods remain authoritative when invariants matter.
- Domain and Infrastructure exceptions are guards against programmer error, not user messages: use the .NET throw helpers where they fit, otherwise short English text with the parameter name, and no resource keys. A rule a user can break is checked by a validator through a shared Domain predicate, or returned as an outcome such as `LifecycleTransitionOutcome` and mapped to a module error with a localized message.
- Use explicit application ports for external effects. Keep application code independent of ASP.NET Core and database-provider exception types.
- Use transactions for operations whose writes must succeed or fail together. Preserve documented isolation, audit atomicity, idempotency, and concurrency contracts; do not split an atomic use case into independently committed steps.
- For BHMS resource authorization, a capability grant does not itself grant access to every resource. Enforce the required resource scope and default to denial. Do not infer a new global or property-scoped permission from role names or UI visibility.
- Do not publish external side effects before the database transaction commits. Follow the documented outbox/event boundary when one exists; do not invent one for a task that does not need it.

### 3.1. Contract values and shared validation

Follow [contract value ownership](contract-values-and-validation.md): shared business canonical
values belong in `Domain.Constants`; module values and technical contracts retain their semantic
owners. Reuse enums, canonical mappings, named limits and equivalent pure predicates. Preserve
validation field paths, messages, grouping and Domain enforcement. Register new categories in the
parser-based architecture guards and assert wire values independently in contract tests.

## 4. ASP.NET Core and API contracts

- Keep HTTP-specific types and status mapping in `Web`. Application returns semantic outcomes; Web maps them to the established error taxonomy in `docs/integration/api-error-contract.md`.
- Return the documented Problem Details shape and stable machine-readable `code`. Clients branch on stable codes/status, never English `title` or `detail` text.
- Do not return unexpected exception details, provider messages, stack traces, credentials, or sensitive values. Unexpected failures use the generic API contract and safe server-side diagnostics.
- Validate and normalize untrusted input at the boundary, while retaining Domain enforcement. Do not trust client-provided actor identity, scope, version, ownership, or authorization decisions.
- Preserve authentication, HTTPS/HSTS, CORS allowlists, correlation, rate limiting, and endpoint authorization policies. Do not use permissive CORS or anonymous access as a shortcut.
- Keep response payloads explicit and stable. Do not serialize persistence entities directly as an API contract.

## 5. Persistence and EF Core

- Use asynchronous EF Core APIs for I/O and pass the caller's `CancellationToken` through handlers, adapters, and database calls. Do not block on tasks or mix sync and async I/O without a documented reason.
- Project only the fields needed for read responses, bound result sizes, and use the [shared pagination convention](../integration/pagination.md). Use no-tracking reads when entities will not be modified.
- Be deliberate with relationship loading; avoid accidental N+1 queries and unbounded collection loads. Use raw SQL only when a concrete need is demonstrated and parameterize it; never concatenate untrusted values into SQL.
- Enforce important data invariants with database constraints as well as application checks when concurrency or persistence integrity requires it. Handle provider-specific errors through the established classifier/adapter boundary.
- Treat EF migrations as versioned production artifacts. After changing the model, generate and review the migration, designer, and model snapshot together; inspect generated SQL and any handwritten SQL/trigger behavior. Never rewrite an applied migration; add a forward fix.
- Keep `EnsureCreated`/`EnsureDeleted` out of migration-managed databases and tests. Follow `docs/operations/database-migrations.md` for local, test, and production migration behavior.
- Preserve optimistic concurrency and stable named constraints as documented. Do not catch every `DbUpdateException` and report it as a duplicate or conflict.

## 6. Security, privacy, and observability

- Never commit secrets, connection strings with credentials, signing keys, tokens, or personal data. Use the configured secret store or environment/user-secret mechanism described in `docs/operations/configuration-and-secrets.md`.
- Do not log request/command objects wholesale. Log safe, structured, allowlisted metadata; do not log passwords, bearer tokens, personal identifiers, contact details, payment evidence, or financial payloads. Correlation IDs and opaque internal IDs are not authorization proofs.
- Keep logs useful without leaking payloads. Avoid high-cardinality metric labels and sensitive values in traces, exception data, or metric dimensions. Follow `docs/operations/safe-observability.md`.
- Catch only exceptions that the current layer can handle meaningfully. Preserve exception context for safe diagnostics, map expected failures deliberately, and let unexpected failures reach the centralized handling path.
- Use parameterized queries and framework output encoding. Apply least privilege to authorization and database access; reject unknown capabilities and default to denial.

## 7. Testing standard

Use the existing test projects and select the narrowest test boundary that proves the behavior:

| Test project | Appropriate proof |
| --- | --- |
| `Domain.UnitTests` | Pure domain invariants and state transitions |
| `Application.UnitTests` | Handler/pipeline decisions using test doubles for ports; validation and semantic outcomes |
| `Infrastructure.UnitTests` | Adapter/configuration logic that does not require external I/O |
| `Web.FunctionalTests` | HTTP contracts and middleware behavior in-process without a real database |
| `Application.FunctionalTests` | End-to-end application behavior through HTTP/DI with real PostgreSQL via Aspire |
| `Infrastructure.IntegrationTests` | Infrastructure adapter, migration, and PostgreSQL behavior directly |

- Tests should be isolated, deterministic, self-checking, and named for the behavior/scenario/result. Use Arrange–Act–Assert where it improves clarity.
- Unit tests must not pretend to verify database semantics by mocking EF provider behavior. Use the real PostgreSQL integration/functional boundary for constraints, migrations, transactions, concurrency, and provider mappings.
- Assert stable API behavior (status, content type, stable code/schema, and relevant side effects), not incidental message wording or implementation details.
- Avoid adding tests that duplicate existing coverage without a new scenario. Do not weaken an assertion to make a change pass; explain and update the contract if it intentionally changed.
- Follow `docs/development/testing-strategy.md` for fixtures, database reset, supported commands, and current test boundaries. Report exactly which verification was run; distinguish mock-backed, focused, PostgreSQL-backed, and environment-blocked evidence.

## 8. Change and review workflow

1. Read the relevant specification, decision/checkpoint document, and existing implementation before changing a contract.
2. Inspect `git status` and preserve unrelated user changes.
3. Make a small vertical change that includes necessary behavior, API/persistence changes, documentation, and focused coverage.
4. For schema changes, follow `docs/operations/database-migrations.md`; for API/security/error changes, follow their owning docs under `docs/`.
5. Review the final diff for scope, security, migration artifacts, generated files, and accidental formatting churn.
6. Report files changed, checks run and results, and any unverified behavior or unresolved source conflict.

### 8.1. Quality checklist for a change

A reviewer ticks these before a change is merged. A change that breaks one needs a written reason in the commit or PR.

| Area | Standard |
| --- | --- |
| Scope | The change fixes a named rule or a confirmed defect. Unrelated cleanup goes in its own change. |
| Abstraction | A new interface, base class, generic helper, cache or pipeline concept has at least two current callers and a one-line reason. |
| Size | One concern per commit. As a guide, under about 10 source files and 200 changed lines, excluding generated files and tests. |
| Moves and renames | Namespaces, folders and types are renamed only in files already being changed for another reason. Do not migrate old code only for consistency, unless the owner approved a reorganization recorded in a plan under `implementation/plans`. |
| Contracts | Non-nullable request members are `[JsonRequired]`. Unknown request members are rejected by one global JSON option, so a request type needs no attribute for it. Error codes come from the API error contract. A breaking change needs an approved decision record. |
| Authorization | Every request declares `[Authorize]`, except the self-service requests listed in `RequestAuthorizationTests`; the pipeline requires a signed-in user for all of them. Property scope is applied in SQL before filters, counts and paging. |
| Writes | A command is an `ITransactionalRequest` with `[Audited(action)]`; `TransactionBehaviour` commits its writes and the success audit the pipeline records together. The handler reads the actor from `ICurrentAccess` and never looks access up again, and adds to the audit event only through `IAuditScope`. |
| Loading and rules | A handler loads a resource through `<Aggregate>Queries.FindInPropertyAsync`, which returns it tracked or a not-found error; a rule shared by a module's commands lives in `<Module>Rules`. A rule about which rows count, such as `TenantQueries.ActiveAt`, is one expression that every query reuses. |
| Errors | Handlers return `Result` for expected failures. Exceptions are not used for control flow. |
| Tests | A bug fix includes the test that would have caught it. Tests do not use delays to prove ordering. |
| Naming | New code follows the Rooms slice. Existing files keep their names unless they are already being changed. |
| Names and comments | Types come from `using` directives or a commented alias, not qualified names. Comments follow section 1.2. |
| Environments | Nothing is built for an environment that does not exist yet; hosting hardening waits for a hosting decision. |
| Tooling | No new toolchain without a decision; stay on .NET, PowerShell and the existing scripts. |

## 9. Microsoft .NET references

These references informed the general .NET practices above. BHMS-specific contracts in this repository remain authoritative where they add stricter requirements.

- [C# coding conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)
- [C# identifier naming conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names)
- [.NET dependency injection guidelines](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines)
- [ASP.NET Core security topics](https://learn.microsoft.com/en-us/aspnet/core/security/?view=aspnetcore-10.0)
- [Handle errors in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling?view=aspnetcore-10.0)
- [EF Core efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying)
- [EF Core asynchronous programming](https://learn.microsoft.com/en-us/ef/core/miscellaneous/async)
- [.NET unit testing best practices](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices)
- [Architectural principles for modern .NET web applications](https://learn.microsoft.com/en-us/dotnet/standard/modern-web-apps-azure-architecture/architectural-principles)

## Repository references

### Results and Web contracts

Follow [result handling](../architecture/result-handling.md): Application requests return `Result`/`Result<T>`;
Web owns Request/Response models and maps failures to Problem Details. Use `ApplicationErrors`
for shared error construction; retain module factories for semantic messages and audit defaults. OpenAPI uses Web contract names; verify schema changes with HTTP/OpenAPI
contract tests.

Preserve authorization-before-validation and module-owned business/audit policy.
`TransactionBehaviour` runs each command once in a Serializable transaction; a failed outcome rolls
back, and a rejection with a reason code is audited as denied after the rollback. Recognized
technical concurrency returns a neutral conflict without a denial or currentVersion; unknown
provider faults, broken invariants, audit failures, and cancellation remain exceptional.

- [Backend implementation strategy](../implementation/plans/backend-implementation-strategy.md)
- [Testing strategy](testing-strategy.md)
- [API error contract](../integration/api-error-contract.md)
- [Database migration lifecycle](../operations/database-migrations.md)
- [Capability authorization](../integration/access/property-authorization.md)
- [Safe observability](../operations/safe-observability.md)
- [Configuration and secrets](../operations/configuration-and-secrets.md)
