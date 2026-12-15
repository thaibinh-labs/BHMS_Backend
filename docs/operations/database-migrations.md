# Database migration lifecycle

| Metadata | Value |
| --- | --- |
| Type | runbook |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-12-15 (deployment from CI section; other sections not reviewed) |

EF Core migrations own schema history. Do not mix EnsureCreated/EnsureDeleted with a
migration-managed database or rewrite a shared/applied migration. Add a reviewed forward migration.

## Environment ownership

| Environment | Schema application | Initialization |
| --- | --- | --- |
| Local AppHost | Development Web calls MigrateAsync | Idempotent seed follows migration |
| PostgreSQL functional tests | Isolated Aspire database through test host | Test fixture and seed |
| Production | Reviewed SQL or migration bundle through deployment identity | Explicit bootstrap separately |

Production startup does not migrate. AppHost startup is a mutating Development workflow;
do not run it against a production database. The authoritative inventory is the
[migration directory](../../src/Infrastructure/Data/Migrations), not a copied list in this guide.
InitialPlatform contains the original Identity baseline; subsequent migrations add authorization,
audit, GUID keys, hierarchy, account profile, and read indexes.
`SearchTrigramIndexes` runs `CREATE EXTENSION IF NOT EXISTS pg_trgm` for the search indexes. `pg_trgm` ships with PostgreSQL
and is a trusted extension from PostgreSQL 13, so the database owner can create it; where the deployment identity
is not the owner, a superuser creates it once before the migration bundle runs. Historical execution is retained in
[migration history](../archive/history/database-migrations.md) and
[hierarchy evidence](../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md).

## Development workflow

Restore the repository-pinned tools. Set the process-local
`ConnectionStrings__BHMS-BackendDb` privately before EF tooling; the design-time factory fails
when missing/blank and has no fallback credentials. Web uses the separately documented
[configuration providers](configuration-and-secrets.md).

```powershell
dotnet tool restore
dotnet ef migrations add <MigrationName> --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --output-dir Data/Migrations
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext
```

Review migration Up/Down, designer, and model snapshot together. Inspect generated SQL, named
constraints, data preservation, and handwritten SQL/triggers. AuditFoundation's append-only trigger
requires real PostgreSQL assertions; EF model checks alone cannot verify it. GuidEntityKeys validates
legacy text UUIDs before conversion; invalid data requires backup/reconciliation before retry.
Keep secrets out of shell history, tracked configuration, SQL, and diagnostics.

## Production artifacts and recovery

```powershell
dotnet ef migrations script --idempotent --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --output artifacts/migrations/bhms-idempotent.sql
dotnet ef migrations bundle --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --output artifacts/migrations/efbundle
```

Generate reviewed artifacts in the deployment build and exercise them against a comparable
database before applying with the deployment identity. Review backup/recovery, access rights,
execution window, and migration-specific constraints. Do not assume an automatic Down is safe
after a data change; use the reviewed forward-fix/recovery procedure.

### Deployment from CI

A merge to `main` runs the `deploy` job of `backend-ci.yml` once the build, test and message-resource
jobs pass. The job builds the migration bundle, applies it with the `DATABASE_CONNECTION`
repository secret (an Npgsql connection string, not a `postgres://` URI), and then calls the host's
deploy hook (`RENDER_DEPLOY_HOOK`, also a repository secret). A failed migration stops the job
before the hook, so the running version keeps serving. Deploy jobs queue one at a time and are never
cancelled. The job has no manual approval: GitHub Environments with required reviewers are not
available for private repositories on the Free plan.

AuditReadIndexes/AuditDeniedReadIndexes use concurrent DDL. Their
[deployment and interrupted-build recovery](../integration/audit/audit-read-api-contract.md#production-index-deployment)
instructions take precedence over a generic transaction-wrapped script. Review the exact migration
range rather than blindly wrapping all SQL. DEC-074 access changes preserve history; the
[Development reset](property-authorization-maintenance.md) is a separate explicit maintenance
operation and is not a production data conversion strategy.

## Audit history is forward-only

`AuditEvents` is append-only at the database: a row trigger rejects `UPDATE` and `DELETE`, and
a statement trigger (`AuditTruncateGuard`) rejects `TRUNCATE`. The `Down` of the shared
`AuditFoundation` migration drops the table, and the migration can't be edited, so **never
migrate a shared or production database below `AuditFoundation`**. Fix a bad audit migration
with a new forward migration. Test cleanup skips the triggers only for its own session
(`session_replication_role = replica`, superuser in the test container).

## Required verification

- EF reports no pending model changes.
- A fresh PostgreSQL database migrates to latest; a second apply is a no-op.
- Populated upgrade and migration-specific recovery preserve required data and constraints.
- Restart and idempotent seed preserve records; functional reset preserves migration history.
- Real PostgreSQL tests verify triggers, relationships, concurrency, and transactional guarantees.
- Build and affected suites pass following the [testing strategy](../development/testing-strategy.md).

These are acceptance requirements, not results from this documentation change. Use Release outputs
and `--configuration Release --no-build` after a Release build when a Debug host holds DLL locks.
Resolve private NuGet mappings locally without committing wildcard source-policy overrides.
