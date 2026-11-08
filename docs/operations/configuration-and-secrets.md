# Configuration and secret boundary

| Metadata | Value |
| --- | --- |
| Type | runbook |
| Status | current |
| Owner | Hosting / backend operations |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

## Canonical names and configuration precedence

[Shared service names](../../src/Shared/Services.cs) define Aspire PostgreSQL server `dbserver`,
database/connection name `BHMS-BackendDb`, physical database `bhms_backend`, and configuration
path `ConnectionStrings:BHMS-BackendDb`. Consumers reuse these names; `BHMS_BackendDb` is not an alias.

Web loads appsettings, environment-specific appsettings, Development user-secrets, environment
variables, then command-line arguments. AddKeyVaultIfConfigured runs after default providers, so
configured Azure Key Vault values may override them. Never log configuration or secret dumps.

## Safe local and deployment setup

Run `dotnet run --project src/AppHost` for normal local orchestration. Aspire manages the PostgreSQL
password parameter and injects the connection into Web. For a separately managed PostgreSQL
instance, set `ConnectionStrings:BHMS-BackendDb` privately through Web user-secrets.

```powershell
dotnet user-secrets set "ConnectionStrings:BHMS-BackendDb" "<local-connection-string>" --project src/Web
```

Deployment supplies `ConnectionStrings__BHMS-BackendDb` through secrets/environment or configures
`AZURE_KEY_VAULT_ENDPOINT` for managed-identity secret access. Do not add fallback credentials.

## Failure and lifecycle boundaries

Missing/blank connection configuration fails early with the missing path, without the secret value.
EF tooling uses the process environment through ApplicationDbContextFactory, not a Web startup
fallback. See [migration lifecycle](database-migrations.md) for schema changes and
[Identity bootstrap](../integration/users/identity.md#one-time-owner-bootstrap) for explicit setup.
Normal Development startup migrates; Production schema changes are a reviewed deployment step.

## 5. Idempotency digest key

DEC-080 create idempotency stores an HMAC digest of each request, never the request itself.
`Idempotency:DigestKeyId` (at most 32 characters) and `Idempotency:DigestKey` (base64, at least
32 bytes) are required; startup fails without them. `appsettings.Development.json` carries a
development-only key. Deployment supplies `Idempotency__DigestKeyId` and `Idempotency__DigestKey`
from the secret store. Keep the same key and id across deployments: after a change, earlier keys
return a safe 409 instead of being treated as new. Rotation needs a reviewed migration (DEC-079).

## 6. AutoMapper license and configuration

AutoMapper registration is owned by Web's `AddMappingServices`. It scans only the Application,
Infrastructure, and Web assemblies and uses public destination constructors. Startup validates
the combined mapping configuration before database initialization and request handling.
Module profiles and DTO migration are tracked in the [AutoMapper checklist](../archive/plans/automapper-implementation-plan.md).
Profile ownership and extension rules are documented in the [contributor guide](../development/automapper-guidance.md).

The optional configuration path is `AutoMapper:LicenseKey`. Supply a real key through Web
user-secrets or the deployment secret store; do not add it to tracked `appsettings` files:

```powershell
dotnet user-secrets set "AutoMapper:LicenseKey" "<license-key>" --project src/Web
```

The command above is an example; replace the placeholder privately. Deployment can supply
`AutoMapper__LicenseKey`. A nonblank configured value is forwarded to AutoMapper unchanged.
When absent or blank, the application leaves the key unset and the library may discover
`AUTOMAPPER_LICENSE_KEY`, followed by `LUCKYPENNY_LICENSE_KEY`. A shared key must include AutoMapper.

Missing license configuration does not block mapping or startup. The library's license
diagnostics remain enabled. Never log the key, configuration dumps, or license contents.
Real-license acceptance remains pending until a valid key is supplied.
