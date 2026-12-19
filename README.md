# BHMS Backend

The API for BHMS, a boarding-house management system used by owners, managers and cashiers.

It covers properties and rooms, tenants, contracts and deposits, utility billing, invoices,
payments and reports. The web app is in
[BHMS_Frontend](https://github.com/thaibinh-labs/BHMS_Frontend).

[![CI](https://github.com/thaibinh-labs/BHMS_Backend/actions/workflows/backend-ci.yml/badge.svg?branch=main)](https://github.com/thaibinh-labs/BHMS_Backend/actions/workflows/backend-ci.yml)

**Live demo:** <https://bhms-demo.onrender.com>. Sign in as `owner@local` with the password `demo`.
The demo runs the web app on sample data in the browser, without this API.

## Tech stack

- .NET 10 with ASP.NET Core Minimal APIs
- PostgreSQL with EF Core
- ASP.NET Core Identity
- MediatR and FluentValidation
- .NET Aspire for local development

## Project structure

The code is a modular monolith. Dependencies point inwards, towards `Domain`.

```text
src/
  Domain/           entities and business rules
  Application/      use cases, authorisation and validation
  Infrastructure/   database, identity and file storage
  Web/              HTTP endpoints
  AppHost/          starts the app and its services locally
tests/              unit, integration and API tests
```

See the [application overview](docs/architecture/application-overview.md) for how a request flows.

## Getting started

You need the .NET SDK version in [global.json](global.json) and a running Docker.

```bash
dotnet restore BHMS_Backend.slnx
dotnet tool restore
dotnet run --project src/AppHost
```

This starts PostgreSQL and a local storage emulator, applies the migrations and runs the API.
The API reference is at `/scalar`.

To sign in the first time, [create the Owner account](docs/integration/users/identity.md#first-owner).
Other settings are in [configuration](docs/operations/configuration-and-secrets.md).

## Tests

```bash
dotnet test BHMS_Backend.slnx
```

Some test projects use a real PostgreSQL, so Docker must be running.

## Deployment

The API runs on Render. A merge to `main` runs the [CI workflow](.github/workflows/backend-ci.yml),
applies the database migrations and then deploys.

Health check: <https://bhms-api.onrender.com/health> (the first request can be slow). See [deployment](docs/operations/deployment.md).

## Documentation

- [Documentation index](docs/README.md)
- [Coding standard](docs/development/coding-standard.md)
- [Testing strategy](docs/development/testing-strategy.md)
- [Commit convention](docs/development/commit-convention.md)
- [Database migrations](docs/operations/database-migrations.md)

The project started from the
[Clean Architecture Solution Template](https://github.com/jasontaylordev/CleanArchitecture).
