# Access administration in Application: implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | Owner decisions of 2026-11-26 (this page, "Decisions"); [coding standard](../../development/coding-standard.md) layer rules; Users module as the reference |
| Last reviewed | 2026-11-26 (delivered in one commit; every test project passed, see Result) |

Moves the Access administration use cases out of `AccessService` (Infrastructure) into Application
commands and queries that run through the MediatR pipeline, like every other module. The public
HTTP contract does not change.

## Why

`AccessService` (five partial files, about 2,000 lines) implements `IAccessService`, whose 19 methods
serve two different roles:

| Role | Methods | Callers |
| --- | --- | --- |
| Reading authority | `GetPropertyAccessAsync`, `GetPropertyScopeAsync`, `GetAccessSnapshotAsync`, `HasGlobalPropertyAccessAsync`, `HasCapabilityAsync`, `GetAccessVersionAsync`, `HasReadableMembershipAsync`, `CountActiveOwnersAsync`, `HasProtectedOwnerAssignmentAsync` | About 50 handlers in every module, `AuthorizationBehaviour`, `IdempotencyFilter` |
| Administering access | `SetUserAccessAsync`, `SetMemberAccessAsync`, `CreatePropertyRoleAsync`, `UpdateScopedRoleAsync`, `GetRolesAsync`, `GetUsersAsync`, `GetUserAccessAsync`, `GetMemberAccessAsync`, `InitializeUserAccessAsync`, `ResetDevelopmentAccessAsync` | `Web/Endpoints/AccessAdministration.cs` directly, without MediatR |

Problems:

1. Access administration bypasses the pipeline: no use-case logging, no declared authorization, and a
   second pattern next to the one every other module follows. The coding standard forbids Web from
   reaching business behavior around Application.
2. About 50 handlers depend on a 19-method interface but need two to four reading methods.
3. Business decisions (self-assignment, Owner protection, capability eligibility, token invalidation)
   live in Infrastructure, because they need ASP.NET Identity types.
4. Methods of 135 to 210 lines (`SetUserAccessAsync`, `SetMemberAccessAsync`, `ApplyRoleUpdateAsync`,
   `ApplyAssignmentAsync`).
5. About 170 lines of Access invariants run inside `ApplicationDbContext.SaveChanges`.

## Decisions (2026-11-26)

| Topic | Decision |
| --- | --- |
| Shape | Follow the Users module: decisions in Application, Identity and EF work behind a port with snapshot records, a mutation runner for lock, audit capture, in-transaction authorization and `MutationExecutor` |
| Authorization | Option 1: requests declare existing scopes, `[Authorize(capability)]` on global routes and `[Authorize(capability, AuthorizationScope.Property)]` with `IPropertyRequest` on Property routes. The runner checks again inside the transaction, after the row locks. No new `AuthorizationScope` value |
| Input checks | Shape checks stay in the handler, after authorization, so an unauthorized caller with a malformed body still gets `403` and a denied audit event. No FluentValidation validators for these requests |
| `ApplicationDbContext` invariants | Move to a `SaveChangesInterceptor` |
| `ResetDevelopmentAccess` | Removed entirely: command-line switch, service method, audit action, labels, messages and tests. No migration deletes audit rows (audit history is never deleted); old events with that action read through the existing masked fallback for unknown actions. A developer who wants a clean database recreates the local volume |

### Authorization, in detail

The pipeline denies early and writes the denied audit event; the runner re-reads authority after locking
the rows, so no one loses access between the check and the write. This is what
`UserAccountMutationRunner` already does.

Known effect: a Manager calling a global route is now denied by the pipeline with reason
`MissingCapability` instead of `GlobalPropertyScopeRequired`. The status stays `403`; only the audit
reason differs. The Users module behaves the same way. Commit 1 pins today's reasons, and the commit that
moves each route updates the expectation and says so.

`GetRoles` allows either `access.roles.manage` or `access.users.manage`. Several `[Authorize]`
attributes mean all of them, so the request declares `[Authorize(Capabilities.PropertyRead, ...)]`
for its scope and the handler keeps the either-of check. If that cannot reproduce today's behavior, the
request goes on the `RequestAuthorizationTests` exception list with its reason.

## Result

Delivered 2026-11-26 as one commit on `refactor/backend-cleanup`. `AccessService` and
`IAccessService` are gone; `IAccessReader` (reads), `IAccessStore` (Identity rows) and the Access
commands and queries replace them, and `AccessInvariantsInterceptor` holds the save-time checks.

| Project | Result |
| --- | --- |
| Domain.UnitTests | 208 passed |
| Application.UnitTests | 484 passed |
| Infrastructure.UnitTests | 82 passed |
| Infrastructure.IntegrationTests | 42 passed |
| Web.FunctionalTests | 245 passed |
| Application.FunctionalTests | 505 passed (one fewer: the development reset test was removed) |

Behavior changes, all intended:

- A staff member on a global Access route is denied by the pipeline with reason `MissingCapability`
  (was `GlobalPropertyScopeRequired`); the status stays 403. A pipeline denial carries its reason in
  the audit event, not on the returned error.
- A role update by someone without `access.roles.manage` returns 403 before the role's visibility
  check (was 404 for a role outside the route).
- The member access response gets its display name in the Application query, not in Web.
- The save-time invariants run in an interceptor that `ApplicationDbContext` adds in `OnConfiguring`,
  so contexts built by hand still apply them.

Test changes: the Access "port" tests send the requests through the pipeline as the given actor
(`AccessAdministrationTestClient`); tests that swap the audit service or user manager build the
handlers by hand (`ComposedAccess`); tests that read rows after a request use fresh reads, because
the request now runs in its own scope.

## Target structure

| Layer | Content |
| --- | --- |
| `Application/Common/Interfaces/IAccessReader` | The nine reading methods; replaces `IAccessService` for its readers |
| `Application/Common/Interfaces/IAccessStore` | Port: lock users and roles; read role, assignment and grant snapshots; create and update roles; replace assignments and grants; invalidate a user's tokens; paged user and role listings. Participates in the caller's transaction and never commits |
| `Application/Access/Support/AccessMutationRunner` | From `ChangeAsync` and `RequireManagementAsync` |
| `Application/Access/Commands/` | `ReplaceUserAccess`, `ReplaceMemberAccess`, `CreatePropertyRole`, `UpdateRole` |
| `Application/Access/Queries/` | `GetUsers`, `GetUserAccess`, `GetMemberAccess`, `GetRoles`, `GetCurrentPropertyAccess` |
| `Infrastructure/Identity/Access/AccessReader`, `AccessStore` | EF and Identity work only; no business decisions |
| `Infrastructure/Data/Interceptors/AccessInvariantsInterceptor` | The invariants from `ApplicationDbContext` |
| `Web/Endpoints/AccessAdministration` | `sender.Send` for every route |

The exact `IAccessStore` members are fixed in commit 4 from what the moved code reads and writes; the
list above is the expected surface.

## Commits

By decision (2026-11-26), the work lands as **one commit** on `refactor/backend-cleanup`:
`refactor(access): move access administration into Application`. The steps below are the working
order inside that commit; the tests run between steps, and the commit is made once everything passes.

Each step passes tier 2: build with 0 warnings, `dotnet csharpier check .`, Application.FunctionalTests
and Web.FunctionalTests; Infrastructure.UnitTests and Infrastructure.IntegrationTests where marked. While
working, run only the Access and Users suites with `--filter`.

| # | Commit | Content |
| --- | --- | --- |
| 1 | `test(access): pin the administration outcomes before the move` | For every administration route: denial status and audit reason for a missing capability, a Manager on a global route, a hidden Property; `403` before `400` for an unauthorized malformed body; stale version; an Owner's Property access matches their global capabilities |
| 2 | `refactor(access): remove the development access reset` | Command-line switch in `Program.cs`, `ResetDevelopmentAccessAsync`, `AccessService.Reset.cs`, the audit action, labels, messages, definitions and tests; operations doc section. Test: an old event with that action reads masked |
| 3 | `refactor(access): split the authority reader from the access service` | `IAccessReader` with the nine reading methods; about 50 callers, `AuthorizationBehaviour` and `IdempotencyFilter` switch to it. Mechanical |
| 4 | `refactor(access): move the Identity persistence behind an access store` | `IAccessStore` and `AccessStore`; `AccessService` delegates its EF and Identity work to it. No behavior change. Also Infrastructure tests |
| 5 | `refactor(access): run access changes through an Application runner` | `AccessMutationRunner` in Application; `AccessService` uses it |
| 6 | `refactor(access): serve the access listings through queries` | `GetUsers` (global and Property), `GetRoles`, `GetCurrentPropertyAccess`; endpoints use `sender.Send` |
| 7 | `refactor(access): serve user and member access through queries` | `GetUserAccess`, `GetMemberAccess` |
| 8 | `refactor(access): manage roles through commands` | `CreatePropertyRole` (idempotent), `UpdateRole` for the global and Property routes |
| 9 | `refactor(access): replace user and member access through commands` | `ReplaceUserAccess`, `ReplaceMemberAccess`; highest risk, done last; long methods split by decision step |
| 10 | `refactor(users): initialize new account access through the access store` | `CreateUserAccount` uses the store; `AccessService` and `IAccessService` deleted |
| 11 | `refactor(infrastructure): check the access invariants in an interceptor` | Out of `ApplicationDbContext`; also Infrastructure tests |
| 12 | `docs(access): record the administration flow in Application` | Architecture and integration docs; plan archived; full suite once, in the background |

## Risks

| Risk | Handling |
| --- | --- |
| Authorization order or result changes | Commit 1 pins it; each moved route keeps its tests green; the one known reason change is recorded |
| Denied audit content changes | Commit 1 checks actor, resource, Property and reason for each route |
| Lock order changes and deadlocks | The runner and store keep today's order: actor and target users, then roles, then reads |
| `LoggingBehaviour` now logs access administration | Check the use-case log carries no capability lists, names or other personal data |
| Idempotent role creation replays | Commit 8 keeps the existing replay test green |
| Large change | Twelve commits, each one concern and green |

## Not covered

- Changes to the Access business rules or the HTTP contract.
- A shared counter store or other unrelated refactors.
