# Configuration and secrets

Settings come from appsettings, user secrets (Development), environment variables and command
line, in that order; Azure Key Vault overrides them when `AZURE_KEY_VAULT_ENDPOINT` is set. Never
commit or log a secret.

## Settings

| Setting | Needed | Notes |
| --- | --- | --- |
| `ConnectionStrings:BHMS-BackendDb` | Always | Aspire provides it locally |
| `Idempotency:DigestKeyId`, `Idempotency:DigestKey` | Always | Key is base64, at least 32 bytes. Keep it across deployments |
| `Cors:AllowedOrigins` | Production | Origins without a trailing slash |
| `FileStorage:S3:ServiceUrl`, `Region`, `AccessKeyId`, `SecretAccessKey` | For S3 storage | Create a private bucket `files` first |
| `ConnectionStrings:blobs` | For Azure Blob storage | Used when there is no S3 section |
| `AutoMapper:LicenseKey` | Optional | Or `AUTOMAPPER_LICENSE_KEY` |
| `Identity:BootstrapOwner:*` | Once | See [first Owner](../integration/users/identity.md#first-owner) |

In environment variables, `:` is written `__`. The development digest key in
`appsettings.Development.json` must not be used elsewhere.

```powershell
dotnet user-secrets set "ConnectionStrings:BHMS-BackendDb" "<local-connection-string>" --project src/Web
```

## Local run

`dotnet run --project src/AppHost` starts PostgreSQL and Azurite in Docker. File data lives in the
`bhms-azurite-data` volume; removing it deletes every file.

## Container

The `Dockerfile` runs the API as a non-root user on port 10000 and holds no configuration.

```powershell
docker build -t bhms-backend:local .
```

- Behind a TLS proxy set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, so rate limits see the client.
- Production does not migrate on startup; see [database migrations](database-migrations.md).
- `/health/live` does not touch the database; `/health/ready` returns 503 until it is reachable.
- Storage has no health check. A crash during an upload can leave an unused file; there is no
  cleanup job yet.
