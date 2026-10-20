# Shared audit core verification evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

Original execution records; no tests rerun during documentation migration. Temporary staged/unstaged statements describe the original checkpoint, not the current worktree.

## Implementation checklist

- [x] Move shared contracts/catalog/visibility primitives into the common Application audit boundary.
- [x] Register all existing module operations in one immutable catalog with startup definition checks.
- [x] Add typed field encoders and module factories preserving stored formats and minimization.
- [x] Route every production success/denial producer through the Application gateway and canonical metadata.
- [x] Split validated persistence into `IAuditEventWriter` without moving transaction/retry/business policy.
- [x] Validate fixed versus conditional field sets, metadata, denial shape, and value encoding before persistence.
- [x] Freeze private copies of changes and actor access snapshots before passing them to the writer.
- [x] Preserve unknown-history read fallback using privileged test-only fixtures.
- [x] Add guard, encoding, immutability, conditional producer, and real PostgreSQL rollback coverage.
- [x] Complete final regression and EF model verification; record results below.
- [x] Review final diff, document links, sensitive-data handling, and unchanged query/model artifacts.


## Original core verification


Verified on 2026-10-14, sequentially by test project:

| Gate | Result |
| --- | --- |
| Release solution build | Passed; zero warnings/errors |
| Domain unit tests | 28 passed |
| Application unit tests | 144 passed |
| Infrastructure unit tests | 21 passed |
| Web functional tests | 27 passed |
| Application functional tests, real PostgreSQL | 120 passed |
| Infrastructure integration tests, real PostgreSQL | 13 passed; explicit 1M/10M benchmarks not selected |
| EF pending-model check | No changes since the last migration |
| Whitespace, new document links, query/model/index artifact comparison | Passed |

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build
git diff --check
git diff --exit-code -- src/Infrastructure/Auditing/AuditReadStore.cs src/Infrastructure/Data/Configurations/AuditEventConfiguration.cs src/Infrastructure/Data/Migrations
```

The EF command used process-local design-time connection metadata and did not connect to a production database. The PostgreSQL suites used real disposable Aspire/Docker databases.

New unit coverage verifies rejected metadata/field/value contracts, denial payloads, fixed versus conditional sets, required lifecycle/account reasons, immutable snapshots, nullable business values, and exact encodings. New PostgreSQL tests exercise all five conditional Property update branches and invalid-audit rollback across Property creation, account deactivation, and role creation with no denial recursion. Existing regression tests continue to cover bootstrap, denied writes, business transactions, Identity rollback, scoped/masked history, concurrency, append-only protection, and HTTP/OpenAPI contracts.

Large-volume benchmark execution is separate and was not repeated. Production deployment and frontend integration are outside this implementation. Pre-existing staged work was preserved; this follow-up remains unstaged.

## Typed snapshot follow-up

Snapshot refactor verification on 2026-10-16:

| Gate | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 151 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 27 passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Blocked in shared setup: Aspire found Docker unhealthy; 124 cases reported failed before assertions, zero passed |
| `git diff --check` and working-file scope review | Passed; shared core, read SQL, HTTP endpoints, persistence configuration, and migrations unchanged by this refactor |

Unit coverage checks exact payloads through the gateway, fixed/conditional field emission, nullable clearing, raw-value comparison before minimization, and nested collection immutability. PostgreSQL producer coverage now includes nonnull address/description replacement (`set -> set`) and Floor changes/unchanged updates; it compiles but remains unverified in this run, along with the retained Access producer and rollback/denial tests. Rerun the Application functional command above when Docker is healthy. Existing staged changes were preserved; this refactor is uncommitted.


### Resource ownership refactor verification (2026-10-16)

The Property/Building/Floor ownership split was verified independently of the snapshot refactor above:

| Gate | Result |
| --- | --- |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build` | 169 passed |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build` | 27 passed |
| `dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build` | Blocked in shared setup: Aspire found Docker unhealthy; 124 cases reported failed before assertions, zero passed |
| `git diff --check` and working-file scope review | Passed; Access/Users, shared validation/persistence, read SQL, HTTP endpoints, and migrations unchanged |

New table-driven tests cover all twelve hierarchy operation contracts, field/reason visibility, foreign-action rejection, unique catalog registration, filter options, and duplicate-provider rejection. Factory/gateway tests retain exact creation/status/update payloads, minimization, nullable clearing, and unchanged updates. PostgreSQL verification remains pending; rerun the Application functional command when Docker is healthy. Existing staged work was preserved, and the ownership split remains uncommitted.
