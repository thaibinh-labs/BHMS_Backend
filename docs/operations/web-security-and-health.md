# Web security and health boundaries

| Metadata | Value |
| --- | --- |
| Type | runbook |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

Source: [BrowserCorsOptions and policy](../../src/Web/Infrastructure/Security/BrowserCorsOptions.cs),
[Web pipeline](../../src/Web/Program.cs), and [service defaults](../../src/ServiceDefaults).
This describes current source; the [original checkpoint](../archive/history/web-security-and-health.md)
retains earlier CORS and environment-blocked evidence.

## Browser CORS policy

BrowserClient loads Cors:AllowedOrigins and validates a nonempty set of absolute HTTP/HTTPS
origins. Wildcards, trailing slash, path, query, fragment, and user information are rejected.
Development supplies localhost Vite origins; Production must configure its origins explicitly.

The current allowlist is GET, POST, PUT, DELETE and Authorization, Content-Type,
X-Correlation-ID, Idempotency-Key. The policy exposes Retry-After, Location and
Content-Language so the SPA can read them. Cross-origin credentials are not enabled. PATCH is not allowed by this policy.
Policy support does not create an endpoint or authorize a caller. Adding an actual method/header
requires a deliberate policy update and preflight coverage.

```text
Cors__AllowedOrigins__0=https://app.example.com
Cors__AllowedOrigins__1=https://admin.example.com
```

## Transport and middleware

```text
ExceptionHandler / StatusCodePages
  -> HSTS outside Development
  -> HTTPS redirection -> Routing -> CORS
  -> Authentication -> RateLimiter -> ActiveAccountMiddleware -> Authorization
  -> Development-only OpenAPI / health / API endpoints
```

HTTP redirects to HTTPS. HSTS applies outside Development, with the framework's localhost
exclusion. A published AppHost sets `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` for the Azure Container
Apps ingress. The framework then applies `X-Forwarded-For` and `X-Forwarded-Proto` before all other
middleware, from any sender, so the container must be reachable only through that ingress. Other hosts
need their own reviewed forwarding setup. This guide does not establish deployed certificates or proxy
trust. Rate limiting is described in the [rate limiting design](../architecture/rate-limiting.md);
token/account checks are documented in the [session contract](../integration/users/identity.md).

## Request and response limits

Kestrel accepts request bodies up to 1 MB and answers 413 beyond that. Login, refresh and audit
responses carry `Cache-Control: private, no-store` because they contain tokens or audit history;
every 4xx and 5xx response is also `no-store`.

## API reference

`/openapi/v1.json`, `/scalar` and the `/` redirect are mapped only in Development or when
`OpenApi:Enabled` is true. They return 404 in Production by default. A published AppHost defaults to
Production unless `ASPNETCORE_ENVIRONMENT` is set.

## Health probes

| Endpoint | Dependency | Healthy / unhealthy |
| --- | --- | --- |
| /health/live | Process self check | 200 / 503 |
| /health/ready | PostgreSQL connectivity | 200 / 503 |
| /health | Readiness alias | 200 / 503 |

The PostgreSQL check has a three-second timeout. Responses contain only aggregate status,
never exception, check, connection, or database details. A database outage makes readiness
unhealthy without requiring liveness to fail or the process to restart.

## Verification limits

WebSecurityAndHealthTests and BrowserCorsOptionsTests exercise the HTTP/policy/configuration
boundary in-process. They do not prove real database availability, production TLS/proxy trust,
or certificate validity. PostgreSQL readiness belongs to the real Aspire test boundary; deployment
needs separate evidence. No tests were rerun during this documentation-only migration.
