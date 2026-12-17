# Deployment

The API runs on Render as a container built from the [Dockerfile](../../Dockerfile).

## Pipeline

A merge to `main` runs the `deploy` job of [backend-ci.yml](../../.github/workflows/backend-ci.yml)
after the build, test and message resource jobs pass:

1. Build the EF Core migration bundle.
2. Apply it to the database. A failure stops the job, so the running version keeps serving.
3. Call the Render deploy hook.

Deploy jobs run one at a time and are not cancelled. There is no manual approval step.

## Secrets

| Name | Where | Value |
|---|---|---|
| `DATABASE_CONNECTION` | GitHub repository secret | Npgsql connection string, not a `postgres://` URI |
| `RENDER_DEPLOY_HOOK` | GitHub repository secret | Deploy hook of the service |

The settings the container needs at start are listed under
[container image](configuration-and-secrets.md#7-container-image).

## Rollback

Redeploy the previous version in Render. This does not undo a migration: fix the schema with a new
forward migration. See [database migrations](database-migrations.md).
