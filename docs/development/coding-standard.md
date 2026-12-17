# Coding standard

`.editorconfig` and the build settings are enforced; this page covers what they cannot.

## 1. Baseline

- `net10.0`, nullable enabled, warnings are errors. Fix them rather than suppress them.
- Format with the pinned CSharpier:

```powershell
dotnet tool restore
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore
dotnet csharpier format .
dotnet csharpier check .
```

- Prefer simple code to clever abstractions. A new interface, base class, helper or cache needs two
  current callers.
- One concern per commit, ideally under 10 source files and 200 changed lines.

## 2. Names, comments and commits

- Import with `using`; use a commented alias when a name is hidden.
- Comment only what the code cannot say: a reason, an invariant or a hazard.
- No specification IDs, stage or checkpoint numbers in code, comments, commits or branches.
- Follow the [commit convention](commit-convention.md). No AI attribution.

## 3. Architecture

The layers are in the [overview](../architecture/application-overview.md). Dependencies point
inward. Do not add a repository layer, a pass-through service or a second pipeline.

- Put invariants and state transitions in `Domain`. Validators give early field feedback only.
- A rule a user can break returns an outcome or a validation error. Exceptions are for programmer
  errors.
- Handlers return `Result`; only `Web` knows HTTP. See [result handling](../architecture/result-handling.md).
- Every request declares `[Authorize]`. Scope is applied in SQL before filters, counts and paging.
- A write is an `ITransactionalRequest` with `[Audited(action)]`.
- Use AutoMapper only for mechanical DTO conversion. Authorization, domain changes and masking stay
  explicit.
- Shared values live in `Domain.Constants` with explicit spellings.

## 4. API, data and security

- Return the [error contract](../integration/api-error-contract.md); never exception or provider
  details.
- Never trust client-supplied identity, scope or ownership.
- Use async EF Core with the caller's `CancellationToken`, no-tracking for reads, and
  [pagination](../integration/pagination.md).
- Enforce important invariants with database constraints too. Never edit an applied migration; see
  [database migrations](../operations/database-migrations.md).
- Never commit secrets. Never log request objects, passwords, tokens or personal data; see
  [observability](../operations/safe-observability.md).

## 5. Testing

Use the narrowest project that proves the behaviour ([testing strategy](testing-strategy.md)). Test
database behaviour against real PostgreSQL, not mocks. A bug fix includes the test that would have
caught it.

## 6. Documentation

- `docs/` describes the current system only. Plans, test results and reviews go in the pull request.
- One topic, one file. Update it in the same pull request as the code.
- Keep pages short: rules and behaviour, not field lists the API reference already has.
- Add a decision record only when a choice would otherwise be questioned later.
- Link a new document from `docs/README.md`.
