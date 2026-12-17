# Rate limiting

Uses the ASP.NET Core rate limiting middleware. A request over a limit gets `429` with
`Retry-After`; nothing is queued.

```mermaid
flowchart LR
    A[Authentication] --> G[Global limit] --> N[Named policy] --> Z[Authorization] --> E[Endpoint]
```

## Limits per minute

| Policy | Counted per | Limit | Applies to |
| --- | --- | --- | --- |
| Global, signed in | user | 600, bursts of 100 | Everything |
| Global, anonymous | IP | 60, bursts of 20 | Everything |
| `login` | IP | 10 | Login |
| `refresh` | IP | 60 | Token refresh |
| `credential-change` | user | 10 | Password change and reset |
| `sensitive-create` | user | 20 | Tenant create |
| `sensitive-search` | user | 120 | Tenant and global search |
| `upload` | user | 20 | Tenant and Contract files |
| `report-read` | user | 60 | Reports |

Health checks, the OpenAPI document and Scalar are never limited. Repeated failed passwords also
lock the account, through Identity.

## Configuration

Defaults are in code. The `RateLimiting` section overrides them, for example
`RateLimiting:Policies:login:PermitLimit`. Startup fails on an unknown policy or a value below 1.
Changes need a restart.

## Adding a limit

Add a policy when an endpoint checks credentials, accepts files, searches personal data or creates
records others could enumerate. Add the constant to `RateLimitPolicies`, a default, a test and a
row above, then use `.WithRateLimit(...)` on the endpoint. An anonymous endpoint must have a policy
or be exempt; a test enforces it.

## Limits of this design

Counters are in memory, so the limits hold for one instance only. Before running more, move the
strict policies to PostgreSQL. Behind a proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, or
IP limits see the proxy's address; keep the app reachable only through that proxy.
