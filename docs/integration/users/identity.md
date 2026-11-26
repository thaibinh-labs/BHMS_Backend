# Authentication and current-user contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

Source: [Users endpoints](../../../src/Web/Endpoints/Users.cs),
[active-account middleware](../../../src/Web/Infrastructure/Security/ActiveAccountMiddleware.cs), and
[rate limit policies](../../../src/Web/Infrastructure/RateLimiting/RateLimitPolicies.cs).
Business authorization follows [DEC-074 access](../access/property-authorization.md).

## Public surface

| Method and route | Access | Behavior |
| --- | --- | --- |
| POST /api/v1/users/login | Anonymous; `login` rate limit | ASP.NET Identity LoginRequest; returns protected bearer access/refresh tokens for an active account |
| POST /api/v1/users/refresh | Anonymous; `refresh` rate limit | RefreshRequest; validates protected token expiry, security stamp, and active account before issuing tokens |
| POST /api/v1/users/logout | Authenticated | Takes no body (an empty JSON object is still accepted), ends the user's sessions on every device, and returns 200; client discards its tokens |
| GET /api/v1/users/me | Authenticated | Server-derived current identity and global access snapshot |
| POST /api/v1/users/change-password | Authenticated; `credential-change` rate limit | Revision/current-password protected change; returns 204 and invalidates existing tokens |

There is no public registration endpoint. Login credentials use the framework LoginRequest wire
shape. Its optional two-factor fields are ignored, because MFA is `[Future P4]`. Login rejection
returns a generic 401 without revealing unknown, inactive, locked, or incorrect-credential account state.
Login is limited to 10 requests per minute and refresh to 60, each counted per client IP in fixed
windows. Refresh has its own count, so silent token renewal doesn't use up login attempts. Changing
your own password and an Owner resetting another user's password share the `credential-change` limit
of 10 per minute, counted per signed-in user in a fixed window. No request is queued. The limits are
configurable; see the [rate limiting design](../../architecture/rate-limiting.md). Rate rejection is 429 with a `Retry-After` header in
whole seconds; clients should wait at least that long before retrying.

Token lifetimes are the ASP.NET Core bearer defaults: the access token lasts 1 hour and the refresh
token 14 days. Login and refresh responses carry `expiresIn` in seconds for the access token. Each
refresh issues a new pair. Logout, a password change or reset, and deactivation invalidate both
tokens early through the security stamp. Clients should still treat a 401 as the source of truth.

Passwords need at least 8 characters, plus the other ASP.NET Core Identity defaults. Five failed
sign-ins lock an account for 15 minutes; login is refused during that time even with the right
password.

The current-user response contains `id`, `displayName`, `isActive`, `hasGlobalPropertyAccess`,
`globalCapabilities`, and opaque `accessVersion`. Global capabilities never substitute for a
Property's contextual access response. Legacy Roles/Capabilities union fields are not the current
contract. Request/response definitions remain Web-owned; the runtime schema is `/openapi/v1.json`.

## Session and error boundaries

ActiveAccountMiddleware revalidates account status and security stamp on authenticated requests.
Deactivation and relevant credential/access changes invalidate stale access and refresh tokens.
Logout rotates the security stamp, so all of that user's access and refresh tokens stop working on
every device. Per-device logout is not supported.
Expected failures use the [API error taxonomy](../api-error-contract.md); self-password revision,
credential, and audit behavior is covered by [account management](user-account-management.md).

Identity uses ASP.NET Core protected bearer tokens, not a custom JWT authority. Data Protection keys
are stored in the `DataProtectionKeys` PostgreSQL table, so tokens and Audit cursors survive redeploys
and work across server copies. Stored keys are not encrypted at rest, so restrict access to that table.
This documentation does not prove a production hosting configuration. Historical checkpoint evidence
is retained in
[Identity P1 history](../../archive/history/identity-p1.md).

## One-time Owner bootstrap

Configure `Identity:BootstrapOwner:Enabled`, `Email`, and `Password` through Web user-secrets or
deployment secrets only. The options validator rejects partial configuration and credentials left
configured while Enabled is false. Existing active Owner prevents another automatic bootstrap;
an existing conflicting identifier is not silently promoted.

```powershell
dotnet user-secrets set "Identity:BootstrapOwner:Enabled" "true" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Email" "<owner-login>" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Password" "<one-time-password>" --project src/Web
dotnet run --project src/AppHost
```

After confirming bootstrap and login, remove all three values from the same secret provider.
Outside Development, database migrations must already be applied; startup seeds only with the
explicit bootstrap flag. No fallback credentials belong in tracked configuration.
See [configuration](../../operations/configuration-and-secrets.md) and
[migration lifecycle](../../operations/database-migrations.md).
