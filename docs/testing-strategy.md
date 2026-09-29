# Testing strategy

Runbook này là baseline sau current-schema Checkpoint 2.4. Mỗi test project có một boundary riêng; không đưa
database/container vào unit tests và không mock PostgreSQL behavior trong integration tests.

## 1. Vai trò từng project

| Project | Boundary | Docker | Baseline hiện tại |
|---|---|---:|---:|
| `Domain.UnitTests` | Pure domain conventions/invariants | Không | 16 |
| `Application.UnitTests` | Application pipeline, capability catalog, validation, safe logging, denied audit và error behavior | Không | 24 |
| `Infrastructure.UnitTests` | Infrastructure configuration không I/O | Không | 12 |
| `Web.FunctionalTests` | Web error/authentication/correlation/CORS/HTTPS/health contract qua HTTP in-process | Không | 24 |
| `Application.FunctionalTests` | Web + Application + Infrastructure qua HTTP/DI | Có | 47 |
| `Infrastructure.IntegrationTests` | Adapter/migration trực tiếp với PostgreSQL | Có | 2 |
| `TestAppHost` | Aspire fixture support, không phải test suite | Có | — |

Domain chưa có business Value Object thật, nên baseline không tạo type giả để khóa một convention
chưa có consumer. Test đầu tiên khóa domain-event queue vì `DispatchDomainEventsInterceptor` đang
tiêu thụ contract này. Khi Property/Room Value Object đầu tiên xuất hiện, thêm equality/invariant
tests cùng feature đó.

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
restart/seed idempotency, database reset, Identity lifecycle, data-driven capability union, protected Owner,
concurrent access change và stale bearer invalidation.
Suite này còn kiểm chứng audit success/denied/rollback, actor access snapshot, payload safety và
append-only guard qua EF/PostgreSQL trigger. Checkpoint 2.1 bổ sung CreateProperty qua HTTP,
protected-Owner global scope, normalized duplicate race, named constraints, `xmin` response version,
atomic Property-bound audit và OpenAPI request/response shape. Checkpoints 2.2–2.4 bổ sung persisted
PropertyScope assignment/history, scope-before-filter/count/page, scoped Property detail/update,
security-stamp invalidation, stale-version conflicts, lifecycle reason/resource snapshots, no-DELETE
surface, và rollback/denied-audit evidence. Descendant/race tests vẫn chờ hierarchy tables ở 2.5/2.6.

Infrastructure integration fixture cũng dùng `TestAppHost`, nhưng tạo `ApplicationDbContext` trực
tiếp. Test này kiểm chứng Npgsql adapter, connectivity và latest migration mà không đi qua Web.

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
