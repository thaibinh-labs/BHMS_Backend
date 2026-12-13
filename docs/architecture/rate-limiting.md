# Rate limiting

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); DEC-082 (single-instance limits); [completed plan](../archive/plans/rate-limiting-plan.md) |
| Last reviewed | 2026-11-26 (implemented; Web.FunctionalTests and Application.FunctionalTests passed; full suite not run) |

How the API limits request rates.

## 1. Goals and boundaries

- One mechanism: the ASP.NET Core rate limiting middleware. Endpoints name a policy; they never
  acquire permits themselves.
- Every endpoint has a floor (the global limit). Sensitive endpoints add a stricter named policy.
- The public contract does not change: a rejection is `429` with `Retry-After` and the shared
  Problem Details body, code `http_error`
  ([API error contract](../integration/api-error-contract.md)).
- Limits are configuration with safe defaults in code.

Out of scope, by decision:

| Not done | Reason |
| --- | --- |
| Edge limits (Front Door, API Management) | No edge layer in front of Container Apps |
| A limit that depends on the body, such as document-number searches only | Endpoint-level limits are enough; a body-dependent check would bring back handler code |
| A shared counter store | One replica (DEC-082); see section 8 for the path when that changes |
| A dedicated `rate_limited` error code | Clients already branch on status 429 and `Retry-After` |

Account lockout after failed passwords stays with ASP.NET Identity (`lockoutOnFailure`). It protects an
account whatever the request rate or replica count, so rate limits do not duplicate it.

## 2. Layers

| Layer | Purpose | Where |
| --- | --- | --- |
| Global limit | A floor for every request, so no endpoint is unlimited | `GlobalLimiter` |
| Named policy | A stricter limit for one kind of sensitive operation | `RequireRateLimiting(name)` through `WithRateLimit` |
| Account lockout | Stops password guessing per account | ASP.NET Identity |

A request must pass the global limit and, when its endpoint has one, its named policy. A rejection
from either is the same `429`.

## 3. Policy catalogue

| Policy | Partition | Algorithm | Default | Endpoints |
| --- | --- | --- | --- | --- |
| Global, signed in | User id | Token bucket | 100 tokens, 10 per second (600 per minute) | Every endpoint not exempt |
| Global, anonymous | Client IP | Token bucket | 20 tokens, 1 per second (60 per minute) | Every endpoint not exempt |
| `login` | Client IP | Fixed window | 10 per minute | `POST users/login` |
| `refresh` | Client IP | Fixed window | 60 per minute | `POST users/refresh` |
| `credential-change` | User id | Fixed window | 10 per minute | `POST users/change-password`, `POST users/{userId}/reset-password` |
| `sensitive-create` | User id | Fixed window | 20 per minute | `POST properties/{propertyId}/tenants` |
| `sensitive-search` | User id | Fixed window | 120 per minute | `POST properties/{propertyId}/tenants/search`, `POST tenants/search` |
| `upload` | User id | Fixed window | 20 per minute | `PUT .../tenants/{tenantId}/attachments/{side}`, `POST .../contracts/{contractId}/attachments` |
| `report-read` | User id | Fixed window | 60 per minute | `POST reports/operational/summary` and `POST reports/operational/{rooms,contracts,occupants}/search` |

Why these algorithms:

- **Token bucket for the global limit:** a page load sends a burst of reads. A bucket absorbs the
  burst and still caps the sustained rate.
- **Fixed window for the named policies:** the limiter reports an exact `Retry-After`. A sliding window
  would stop the doubled burst a fixed window allows at its edge, but its limiter reports no
  `Retry-After`, which the contract requires. At 10 to 120 per minute the edge burst is acceptable.

`refresh` has its own partition so silent token renewal from one office IP does not use up the login
attempts. `credential-change` is per user: the caller is signed in, so office staff behind one IP no
longer share one count. Queue limit is 0 everywhere: a request over the limit fails at once.

Exempt from every limit (`DisableRateLimiting`): `/health`, `/health/live`, `/health/ready`, the
OpenAPI document and the Scalar reference. Probes and tooling must never see `429`.

## 4. Partition keys

One helper decides the key:

- Signed in: the user id claim, as `user:<id>`.
- Anonymous, or a policy that is IP-only by design (`login`, `refresh`): the client IP, as `ip:<address>`.
- No address (in-process test server): `ip:unknown`.

The client IP is `HttpContext.Connection.RemoteIpAddress` after forwarded headers are applied. On Azure
Container Apps the published AppHost sets `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, so the framework
takes the address from `X-Forwarded-For` as written by the ingress. This trusts any sender, so the
container must stay reachable only through the ingress
([Web security and health](../operations/web-security-and-health.md)). Another host needs its own
reviewed forwarding setup before IP partitions mean anything there.

## 5. Pipeline position

```text
ExceptionHandler / StatusCodePages
  -> HSTS outside Development
  -> HTTPS redirection -> Routing -> CORS
  -> Authentication -> RateLimiter -> ActiveAccountMiddleware -> Authorization
  -> endpoints
```

- After `Authentication`: the user id is known, so user partitions work in the middleware.
- Before `ActiveAccountMiddleware`: a rejected request costs no security-stamp lookup in the database.
- Before `Authorization`: repeated forbidden requests are limited too.
- After `CORS`: preflight requests are answered before they are counted, and a `429` still carries the
  CORS headers, including the exposed `Retry-After`.

A rejected create never reaches the idempotency filter, so it does not consume its `Idempotency-Key`.
An idempotent replay is a request like any other and counts toward the limits.

## 6. Code structure

All in `src/Web/Infrastructure/RateLimiting/`:

| Type | Responsibility |
| --- | --- |
| `RateLimitPolicies` | The policy names as constants; the only names endpoints use |
| `RateLimitingOptions` | Bound from the `RateLimiting` section; validated on start |
| `RateLimitingExtensions.AddApiRateLimiting` | Registers the middleware, the global limiter, every named policy and `OnRejected` |
| `RateLimitingExtensions.WithRateLimit` | `RequireRateLimiting(name)` plus `ProducesProblem(429)` for OpenAPI |
| `RateLimitPartitions` | The partition key helper (section 4) |

`OnRejected` is the single place that writes `Retry-After` (whole seconds, rounded up) and logs the
rejection. The body comes from the status code pages, as for every other status.

Endpoint usage:

```csharp
groupBuilder
    .MapPost(CreateTenant)
    .Produces<TenantCreatedResponse>(StatusCodes.Status201Created)
    .WithRateLimit(RateLimitPolicies.SensitiveCreate)
    .WithIdempotency(Capabilities.TenantManage, propertyScoped: true, required: true);
```

## 7. Configuration

```json
{
  "RateLimiting": {
    "Global": {
      "User": { "TokenLimit": 100, "TokensPerSecond": 10 },
      "Anonymous": { "TokenLimit": 20, "TokensPerSecond": 1 }
    },
    "Policies": {
      "login": { "PermitLimit": 10, "WindowSeconds": 60 },
      "refresh": { "PermitLimit": 60, "WindowSeconds": 60 },
      "credential-change": { "PermitLimit": 10, "WindowSeconds": 60 },
      "sensitive-create": { "PermitLimit": 20, "WindowSeconds": 60 },
      "sensitive-search": { "PermitLimit": 120, "WindowSeconds": 60 },
      "upload": { "PermitLimit": 20, "WindowSeconds": 60 },
      "report-read": { "PermitLimit": 60, "WindowSeconds": 60 }
    }
  }
}
```

- The defaults above live in code; the section only overrides. An empty section keeps the defaults.
- Start-up fails on a limit below 1, a window below 1 second, or a policy name the catalogue does not
  know (a typo must not silently fall back to the default).
- Changing a value needs a restart; limits are not reloaded at run time.
- Test hosts raise the global limits so a long test run by one user never meets them. Tests that check
  a limit set the value they need.

## 8. Single replica and the path to more

Counters live in process memory (DEC-082). With N replicas each limit is effectively N times higher,
and a restart resets the counts. Both are acceptable while the API runs one replica; Identity lockout
still protects accounts in the database.

Before running more than one replica:

1. Move the strict policies (`login`, `credential-change`, `sensitive-create`) to a counter in
   PostgreSQL: an atomic upsert per `(policy, partition, window start)`, the same pattern as
   `PropertySequences`. Redis is not needed at this scale and is not part of the infrastructure.
2. Keep the global limit in memory: as a floor, N times its value is still a floor.
3. Only `AddApiRateLimiting` changes; endpoints keep their policy names.

## 9. Observability

- `OnRejected` logs one warning per rejection (event 3001) with the endpoint's policy name, or `none`,
  never the user id or address. The framework does not say whether the global limit or the named
  policy rejected the request, following [safe observability](../operations/safe-observability.md).
- ServiceDefaults adds the `Microsoft.AspNetCore.RateLimiting` meter, so lease and rejection counts reach
  the OpenTelemetry exporter.

## 10. Contributor rules

- A new endpoint gets the global limit automatically. Add a named policy when the endpoint creates
  records others can enumerate, checks credentials, accepts files, or searches personal data.
- Use `WithRateLimit(RateLimitPolicies.X)`; never acquire a permit in a handler.
- A new anonymous endpoint must name a policy or be exempt; a test fails otherwise.
- A new policy is a row in section 3, a constant, a default and a test, in the same commit.

## 11. Tests

| Test | Project |
| --- | --- |
| Options defaults, overrides and start-up validation | Web.FunctionalTests |
| Partition keys: two users do not share a count; anonymous requests use the IP; forwarded IPs count separately | Web.FunctionalTests |
| Each named policy returns `429` with `Retry-After` and the shared Problem Details body | Web.FunctionalTests |
| Health, OpenAPI and Scalar are never limited | Web.FunctionalTests |
| Every anonymous endpoint names a policy or is exempt | Web.FunctionalTests |
| Tenant create is limited per user; a rejected create keeps its `Idempotency-Key` unused | Application.FunctionalTests |
