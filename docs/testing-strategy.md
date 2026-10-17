# Testing strategy

> AutoMapper adoption (2026-10-16): the [implementation checklist](automapper-implementation-plan.md)
> records consolidated mapping, SQL/provider, and HTTP acceptance separately from historical suite
> counts below. The [contributor guide](automapper-guidance.md) describes profile-specific tests,
> combined registration validation, and the separate real-license follow-up.

Shared page-number pagination conventions, adoption checklist, and focused verification commands/results are documented in [pagination.md](pagination.md). Its PostgreSQL endpoint and OpenAPI tests live in `PaginationContractTests` and `HierarchyOpenApiTests`; pure validation/helper guards live in `PageRequestTests`.

> User-management extension (2026-10-07): [user-account-management.md](user-account-management.md)
> records the seven account APIs, added coverage and current execution results. The Checkpoint 2.5
> counts below remain historical. Account HTTP tests use a separate real test host to isolate the
> existing credential IP quota; the production limiter is unchanged.

Runbook này là baseline sau current-schema Checkpoint 2.5 (2026-10-02). Mỗi test project có một boundary riêng; không đưa
database/container vào unit tests và không mock PostgreSQL behavior trong integration tests.

The 2026-10-08 account refactor adds Application handler/validator tests and executes account
functional scenarios through the real DI/MediatR pipeline with scope-local test actors. A scoped
test audit decorator supports rollback injection without replacing the production transaction or
Identity adapter. HTTP cases verify malformed-input field errors without writes/denied events,
accurate credential/duplicate/revision audit reasons, and unchanged command OpenAPI properties.

## 1. Vai trò từng project

| Project | Boundary | Docker | Baseline hiện tại |
|---|---|---:|---:|
| `Domain.UnitTests` | Pure domain conventions/invariants | Không | 28 |
| `Application.UnitTests` | Application pipeline, capability catalog, validation, safe logging, denied audit và error behavior | Không | 37 |
| `Infrastructure.UnitTests` | Infrastructure configuration không I/O | Không | 12 |
| `Web.FunctionalTests` | Web error/authentication/correlation/CORS/HTTPS/health contract qua HTTP in-process | Không | 26 |
| `Application.FunctionalTests` | Web + Application + Infrastructure qua HTTP/DI | Có | 80 |
| `Infrastructure.IntegrationTests` | Adapter/migration trực tiếp với PostgreSQL | Có | 10 |
| `TestAppHost` | Aspire fixture support, không phải test suite | Có | — |

Domain tests cover the domain-event queue, BusinessCode normalization/equality, Property,
Building, and Floor invariants/lifecycle. Room and Money tests belong to Checkpoint 2.6.

Build once, then run projects sequentially to avoid shared intermediate-output contention.
The observed Checkpoint 2.5 gate used Release outputs, separate from the running Debug Web host:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
```

Evidence: [Checkpoint 2.5](checkpoint-2.5-hierarchy-evidence.md). PostgreSQL was healthy for this run.
Non-container suites were run without using a database, but Docker was not deliberately stopped.

## 2. Chạy unit tests không Docker

```powershell
dotnet test tests/Domain.UnitTests --no-restore
dotnet test tests/Application.UnitTests --no-restore
dotnet test tests/Infrastructure.UnitTests --no-restore
dotnet test tests/Web.FunctionalTests --no-restore
```

Ba unit suites không mở network, không khởi động AppHost và không yêu cầu connection string thật.
`Web.FunctionalTests` khởi động Web in-process với test-only endpoints, kiểm tra ProblemDetails,
trace correlation, CORS allowlist, HTTPS/HSTS và database-down health contract mà không cần database
thật. Safe-log tests quét cả structured log state, exception field và Activity tags để ngăn raw
sensitive values đi vào telemetry.

## 3. Chạy tests với PostgreSQL thật

Khởi động Docker Desktop trước:

```powershell
dotnet test tests/Application.FunctionalTests --no-restore
dotnet test tests/Infrastructure.IntegrationTests --no-restore
```

Functional fixture dùng `TestAppHost` tạo PostgreSQL, sau đó `WebApiFactory` chạy Web với connection
string do Aspire inject. Test hiện xác nhận PostgreSQL readiness health, anonymous request bị `401`, migration,
restart/seed idempotency, database reset, Identity lifecycle, DEC-074 contextual role-plus-grant access, protected Owner,
concurrent access change và stale bearer invalidation.
Suite này còn kiểm chứng audit success/denied/rollback, actor access snapshot, payload safety và
append-only guard qua EF/PostgreSQL trigger. Checkpoint 2.1 bổ sung CreateProperty qua HTTP,
protected-Owner global scope, normalized duplicate race, named constraints, `xmin` response version,
atomic Property-bound audit và OpenAPI request/response shape. Checkpoints 2.2–2.4 bổ sung persisted
PropertyScope assignment/history, scope-before-filter/count/page, scoped Property detail/update,
security-stamp invalidation, stale-version conflicts, lifecycle reason/resource snapshots, no-DELETE
surface, và rollback/denied-audit evidence.
Checkpoint 2.5 adds Building/Floor CRUD/lifecycle, nested route/OpenAPI contracts, contextual scope,
normalized duplicate races, active ancestor/descendant checks, and stale versions including no-op updates.
Every hierarchy mutation has a real PostgreSQL rollback test after business/audit SaveChanges.
The coordinated Property/Building and Building/Floor races verify one valid winner and one stable conflict.
Room-dependent descendant/race clauses remain open for Checkpoint 2.6.

Infrastructure integration fixture cũng dùng `TestAppHost`, nhưng tạo `ApplicationDbContext` trực
tiếp. Tests cover connectivity/latest migration, authorization migration rollback/reapply,
Building/Floor named checks and composite/restrictive keys, lifecycle audit SQL bypass rejection,
and an isolated pre-2.5 upgrade preserving Property/Identity records.

## 4. Database isolation

`Respawn` chạy trước mỗi functional test:

- chỉ reset schema `public`;
- xóa application/Identity data;
- không xóa `public.__EFMigrationsHistory`.

Có executable test chứng minh user data bị xóa nhưng migration history còn nguyên. Không dùng
`EnsureDeleted`/`EnsureCreated` để reset tests.

## 5. Merge gates

1. Build solution với `0 warning`, `0 error`.
2. Ba unit suites và Web functional suite pass khi Docker tắt.
3. Hai PostgreSQL suites pass khi Docker chạy.
4. Mỗi project test phải giữ boundary trong bảng trên.
5. Model change vẫn phải qua pending-model/migration gates trong `docs/database-migrations.md`.

## Audit read extension (2026-10-12)

See [audit read evidence](audit-read-api-evidence.md) for scoped query, cursor, masking, HTTP and real PostgreSQL coverage. The large-volume benchmark is explicit and runs separately from the default suite; its command and cache/measurement limits are recorded there.
