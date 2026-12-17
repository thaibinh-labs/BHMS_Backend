# Database migrations

EF Core migrations own the schema, in
[Migrations](../../src/Infrastructure/Data/Migrations). Never edit an applied migration; add a new
one.

| Environment | Applied by |
| --- | --- |
| Local (AppHost) | The app at startup, then the seed |
| Tests | The test host |
| Production | The [deployment pipeline](deployment.md) |

Never point AppHost at a production database, and never use `EnsureCreated` or `EnsureDeleted`.

## Creating one

Set `ConnectionStrings__BHMS-BackendDb` privately first.

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --output-dir Data/Migrations
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext
```

Review the Up, Down, designer and snapshot together, including the generated SQL.

## Before merging

- A fresh database migrates to the latest, and applying again does nothing.
- An upgrade of populated data keeps it.

## Things to know

- Audit history is append-only, enforced by triggers. **Never migrate a shared database below
  `AuditFoundation`**, which would drop it. Fix a bad audit migration with a new one.
- `pg_trgm` is created by a migration. If the deployment user does not own the database, a superuser
  creates it once.
- Some audit indexes are built concurrently; see [audit API](../integration/audit/audit-read-api-contract.md#indexes).
- Do not rely on an automatic `Down` after data has changed.
