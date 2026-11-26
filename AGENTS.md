# Repository instructions for contributors and coding agents

This file applies to the entire `BHMS_Backend` repository. Read it before making changes. The detailed rules are in [docs/development/coding-standard.md](docs/development/coding-standard.md); follow both documents.

Documentation starts at [docs/README.md](docs/README.md). Follow the [documentation standard](docs/documentation-standard.md) for documentation changes and run `pwsh -File scripts/Test-Documentation.ps1`. Write documentation, plans, comments and commit messages in English and keep them self-contained: no references to a conversation, session or agent, and no session artifacts (see "Self-contained content" in the documentation standard).

## Source of truth and scope

- Follow the relevant requirement in `BHMS_Specifications` and the applicable approved decision/checkpoint docs in this repository. Treat the specifications as the business source of truth.
- Check the current implementation and Git working tree before editing. Preserve unrelated changes and keep work within the user's requested scope or named checkpoint.
- Do not turn future-phase requirements, examples, assumptions, or template behavior into implemented BHMS contracts. Do not invent endpoints, data, permissions, or business rules.
- When documentation, a specification, and implementation appear to conflict, identify the conflict and favor the most specific approved business decision; do not silently change a public or persisted contract.

## Architecture boundaries

- Preserve the dependency direction: `Domain` has no outer-layer dependency; `Application` depends on `Domain`; `Infrastructure` implements application-facing adapters; `Web` is the HTTP/presentation boundary.
- Organize business behavior by module and use case. Keep business invariants in the Domain, use-case orchestration and policy in Application, external I/O in Infrastructure, and HTTP concerns in Web.
- Use the existing `IApplicationDbContext`/EF Core approach. Do not add a generic repository or another architecture/pattern without a concrete requirement and an approved design decision.
- Keep application semantics independent of ASP.NET Core. Map semantic outcomes to HTTP contracts in Web, following `docs/integration/api-error-contract.md`.
- Preserve transaction, audit, authorization, concurrency, migration, and sensitive-data handling contracts documented under `docs/`.

## Coding and security rules

- Treat `docs/development/coding-standard.md` and `.editorconfig` as the repository convention. Prefer the smallest coherent change; avoid unrelated cleanup and broad rewrites.
- Write commit messages and comments as section 1.2 of the coding standard describes; it links the shared BHMS commit convention.
- Comment only a non-obvious reason or invariant, in plain words. Never put a specification ID (`REQ-`, `BR-`, `WF-`, `AC-`, `DEC-`) or a stage, slice or checkpoint number in a comment, commit, branch or pull request; traceability lives in `docs/implementation/traceability/`.
- Use the local CSharpier version pinned in `.config/dotnet-tools.json` for C#/XML layout; verify with `dotnet csharpier check .`. Follow the coding standard's `IDE0011` command for control-flow braces. Do not run broad analyzer fixes as part of formatting, and preserve generated files and versioned migrations excluded by `.csharpierignore`.
- Keep nullable reference types enabled and resolve warnings. Do not suppress warnings or analyzers without a narrow, explained reason.
- Validate input at the appropriate boundary and enforce business invariants in the Domain. Authorization must be deny-by-default and must verify both capability and resource scope where applicable.
- Never log secrets, credentials, tokens, raw request bodies, or sensitive personal/financial data. Do not expose exception, database, or stack details in API responses.
- Store secrets outside source control. Do not add fallback credentials or weaken CORS, HTTPS, authentication, authorization, or database constraints to make a local workflow pass.
- Database model changes require a reviewed EF Core migration and the checks in `docs/operations/database-migrations.md`. Do not edit an already shared/production migration; add a forward migration.

## Tests and verification

- Put tests in the project matching the boundary in `docs/development/testing-strategy.md`. Unit tests must not depend on external infrastructure; integration tests must exercise the real adapter/database behavior they claim to verify.
- Add or update focused tests for behavior and contract changes. Do not claim verification that was not run; state any environment limitation precisely.
- When verification is requested or required by the task, use the documented commands and report what ran and its result. Do not broaden test or cleanup scope unnecessarily.

## Completion

- Review the diff for scope, accidental secrets, generated artifacts, migration completeness, and consistency with this standard.
- Summarize the change and its verification status. Call out unresolved decisions or evidence limits instead of presenting assumptions as facts.
