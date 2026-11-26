# Rate limiting implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | draft |
| Owner | Binh Vo |
| Authority | [Rate limiting design](../../architecture/rate-limiting.md); DEC-082 (single-instance limits) |
| Last reviewed | 2026-11-26 (plan only; no code or tests run) |

Replaces the two current mechanisms with the one in the [design](../../architecture/rate-limiting.md):

| Today | After |
| --- | --- |
| `IdentityRateLimitPolicy`: middleware policies by IP for login, refresh, change and reset password | Named policies in one catalogue; change and reset password become per user |
| `TenantRateLimitPolicy`: a singleton the `CreateTenant` handler calls by hand | The `sensitive-create` policy on the endpoint; class deleted |
| No limit on any other endpoint | Global limit on every endpoint; search and upload policies |
| `UseRateLimiter` before `UseAuthentication` | After `UseAuthentication`, before `ActiveAccountMiddleware` |

Decisions taken (2026-11-26): the default numbers in the design; limits per endpoint, not per body
content; no edge layer; one replica; `429` keeps the code `http_error`.

## Commits

One concern per commit. Every commit passes tier 2 (build with 0 warnings, `dotnet csharpier check .`,
Web.FunctionalTests; Application.FunctionalTests where marked).

### 1. `refactor(web): define the rate limit policies in one catalogue`

- Add `src/Web/Infrastructure/RateLimiting/`: `RateLimitPolicies`, `RateLimitingOptions` (defaults,
  `ValidateOnStart`, unknown policy names rejected), `RateLimitPartitions`, `AddApiRateLimiting`,
  `WithRateLimit`.
- One `OnRejected` writes `Retry-After` and logs the policy name and partition kind.
- Move `UseRateLimiter` after `UseAuthentication` in `Program.cs`.
- Login and refresh use `login` and `refresh` (same numbers, same IP partition).
- Change and reset password use `credential-change`, per user.
- Delete `IdentityRateLimitPolicy`; replace each `RequireRateLimiting` and `ProducesProblem(429)` pair with
  `WithRateLimit`.
- Tests: options and validation; partition keys; `credential-change` counts two users separately.
  Update `IdentityRateLimitShouldCountForwardedClientsSeparately` and the test endpoints in
  `ProblemDetailsContractStartupFilter` to the new names.
- Docs: pipeline diagram in `operations/web-security-and-health.md`; limits in
  `integration/users/identity.md`.
- Tests to run: Web.FunctionalTests, and Application.FunctionalTests (the pipeline order changes for
  every request).

### 2. `refactor(tenants): limit Tenant create with the shared policy`

- `CreateTenant` gets `.WithRateLimit(RateLimitPolicies.SensitiveCreate)`; drop the
  `TenantRateLimitPolicy limits` and `HttpContext http` parameters and the manual check.
- Delete `TenantRateLimitPolicy` and its registration.
- Tests: `CreateShouldBeLimitedPerUserAndSearchShouldNot` keeps passing at 20 per minute; add that the
  rejected create leaves its `Idempotency-Key` unused.
- Docs: the rate limit section of `integration/tenants/tenant-contract.md`.
- Tests to run: Web.FunctionalTests, Application.FunctionalTests (Tenants filter while working).

### 3. `feat(web): add the global limit and the search and upload policies`

- `GlobalLimiter`: token bucket per user, or per IP when anonymous.
- `sensitive-search` on both Tenant search endpoints; `upload` on the Tenant and Contract file uploads.
- `DisableRateLimiting` on `/health`, `/health/live`, `/health/ready`, OpenAPI and Scalar.
- Add the `Microsoft.AspNetCore.RateLimiting` meter in ServiceDefaults.
- Raise the global limits in the Web and Application functional test hosts, so one user's long run
  never meets them.
- Tests: global limit per user and per IP; exempt routes never return `429`; every anonymous endpoint
  names a policy or is exempt; search and upload return `429` past their limit.
- Docs: the `429` line of `integration/api-error-contract.md`; Contract upload limit in
  `integration/contracts/contract-contract.md`.
- Tests to run: Web.FunctionalTests, Application.FunctionalTests.

### 4. `docs(web): mark the rate limiting design current`

- Design status to `current`, last reviewed with what was run; this plan to `complete` and archived to
  `archive/plans/`; index entries in `docs/README.md`.
- Full suite once, in the background, before the PR.

## Risks

| Risk | Handling |
| --- | --- |
| A screen sends a burst past the global limit and the user sees `429` | Bucket of 100 with 10 per second refill; check the heaviest screens in the frontend before commit 3 |
| Functional tests share one user and meet the global limit | Test hosts raise the global limits (commit 3) |
| Change and reset password switch from IP to user | Recorded in `identity.md`; the frontend reads only status and `Retry-After` |
| Replays now count toward the limits | Accepted; a replay is a real request |
| A second replica multiplies every limit | Out of scope until replicas change; design section 8 gives the path |

## Frontend

No change expected: the contract stays `429` with `Retry-After` and code `http_error`. Before commit 3,
check that the frontend does not retry a `429` immediately (React Query retries), and note it in the
frontend if it does.

## Not covered

- A shared counter store (design section 8).
- A body-dependent limit for document-number searches.
- Edge limits.
