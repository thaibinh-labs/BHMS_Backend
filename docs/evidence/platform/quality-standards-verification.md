# Quality standards verification

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); [coding standard](../../development/coding-standard.md) section 8.1; current source and executed checks |
| Last reviewed | 2026-11-12 (local run on `quality/backend-standards`; not pushed, CI not run) |

## Scope

Branch `quality/backend-standards` from `main` (`354b4b4`): the change quality checklist, the
gates and package fixes, the confirmed bug fixes, the authorization floor, the identity policy,
the audit `TRUNCATE` guard, small duplicate removals and test fixes, and a layer reference
test. Each change was taken from the archived refactor branch (tag
`archive/backend-refactor-2026-11-11`) only in its smallest form.

A review of that first port then removed the audit JSON guard, the login log line, the package-file
wrapping and the authenticated-user marker, and added: one log-message class per project with
CA1848 and CA2254, the Identity sign-in meter, role-cascade audit events, unchanged access writes
keeping sessions, `no-store` on token responses with a 1 MB body limit, AutoMapper for `/me` and
member access, one display-name rule, one descendant check, one row-lock helper, using directives
instead of qualified names, and the naming, comment, commit, version and owner conventions.

## Environment

Windows 11, .NET 10 SDK, Docker Desktop with PostgreSQL 17.6 through Aspire. Local machine only.

## Results

| Check | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release` | 0 warnings, 0 errors (unused usings and missing braces now fail the build) |
| `dotnet csharpier check .` | 521 files clean |
| IDE0011 brace verification | no changes |
| `dotnet ef migrations has-pending-model-changes` (placeholder connection) | no changes |
| `scripts/Test-MessageResources.ps1` | 133 values, 7 catalogs, 6 vi catalogs with matching keys |
| `scripts/Test-Documentation.ps1` | not run: needs PowerShell 7, which this machine lacks; CI runs it |
| Domain.UnitTests | 74 passed |
| Application.UnitTests | 460 passed |
| Infrastructure.UnitTests | 75 passed |
| Web.FunctionalTests | 208 passed (about 1 min; about 2 min before the shared host) |
| Application.FunctionalTests | 384 passed, real PostgreSQL |
| Infrastructure.IntegrationTests | 36 passed, real PostgreSQL (the audit JSON guard test was removed with the guard) |

Total: 1,237 tests, 0 failed. The review baseline on `main` was 1,207.

## Limits

- CI was not run; the workflow changes are unverified until the branch is pushed.
- The documentation gate was not run locally.
- Aspire moved to 13.6.5 because GHSA-f7vh-h5g3-7jrh fails 13.6.4 as NU1903 since 2026-11-12.
- No live frontend run: the CORS change is covered by preflight tests, not by a browser.
- The 1 MB body limit is a Kestrel setting, which the in-memory test server does not apply, so it
  has no automated test.
- The Identity meter name was read from the .NET 10 framework assembly; no metrics exporter was
  run to show the counter.
