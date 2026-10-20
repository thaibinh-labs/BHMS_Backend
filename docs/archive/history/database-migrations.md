# Database migration lifecycle

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../operations/database-migrations.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

Runbook này là kết quả của Checkpoint 1.3. EF Core migrations là nguồn sự thật cho schema;
không trộn `EnsureCreated` hoặc `EnsureDeleted` với database đã được quản lý bằng migrations.

## 1. Lifecycle theo môi trường

| Môi trường | Ai apply migration? | Seed |
|---|---|---|
| Local qua AppHost | Web gọi `MigrateAsync()` chỉ trong `Development` | Chạy sau migration, idempotent |
| Functional test | Web test host dùng cùng Development path trên PostgreSQL mới | Chạy sau migration |
| Production | Deployment step dùng reviewed SQL hoặc migration bundle | Bootstrap riêng theo deployment |

Production startup không gọi `MigrateAsync()`. Điều này tránh nhiều application instance cùng
thay schema và cho phép review SQL, backup, quyền database và thời điểm deployment độc lập với Web.

## 2. Initial platform migration

`InitialPlatform` chứa đúng model đang tồn tại: bảy bảng ASP.NET Core Identity cùng foreign
keys/indexes. EF tạo `__EFMigrationsHistory` khi apply. Chưa có BHMS business table hoặc
`AuditEvent`, nên migration này không tự phát minh chúng.

Các file phải được commit cùng nhau:

- migration `Up`/`Down`;
- migration designer metadata;
- `ApplicationDbContextModelSnapshot`.

## 3. Development workflow

Các forward-only platform migration sau baseline hiện gồm:

- `IdentityP1`: Identity profile/status và bootstrap support;
- `CapabilityAuthorization`: data-driven role/capability assignments;
- `AuditFoundation`: append-only `AuditEvents`, constraints/indexes và PostgreSQL mutation trigger;
- `GuidEntityKeys`: chuyển Domain/Identity/audit reference IDs sang PostgreSQL `uuid`.
- `CreateProperty`: first Stage 2 business table with normalized-code uniqueness, named
  nonblank/status checks, audit metadata, and PostgreSQL `xmin` optimistic concurrency.
- `PropertyScopeAndAuditReasons`: history-preserving `UserPropertyScopes` association with
  restrictive User/Property foreign keys, plus minimized lifecycle business-reason and resource-
  reference audit columns.
- `PropertyScopeAndLifecycleAudit`: database checks that keep business reasons on successful events
  and require successful Property lifecycle events to retain both reason and resource reference.
- `BuildingHierarchy` (`20261002032811`): Buildings with Property-local normalized-code uniqueness,
  restrictive Property FK, composite alternate key, named checks, and xmin. Extends lifecycle audit
  enforcement to Building and makes missing reason/reference fail rather than pass through SQL NULL.
- `FloorHierarchy` (`20261002034222`): Floors with Building-local normalized-code uniqueness,
  composite (PropertyId, BuildingId) FK, restrictive deletion, display-order check, xmin, and Floor
  lifecycle audit enforcement. No Room schema is introduced.

Checkpoint 2.5 verification uses `Release` outputs to avoid DLL locks from an active Debug Web host.
Use `--configuration Release --no-build` with EF after the Release solution build. Migration SQL is
reviewed under ignored `artifacts/migrations/checkpoint25-hierarchy.sql`.
The model-only EF commands used a process-local connection setting without credentials and did not
connect to a database; PostgreSQL application/integration fixtures independently supply real Aspire
connection strings. No runtime fallback configuration was added.

Real PostgreSQL evidence covers empty-database migration, an isolated pre-2.5 upgrade preserving
Property/Identity records, repeated migration, hierarchy persistence after context and Web-host restart,
restrictive/composite-key bypass rejection, and lifecycle audit checks.
See [Checkpoint 2.5 evidence](../../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md) for commands and counts.

`AuditFoundation` có hand-written trigger SQL ngoài phần model-generated của EF. Khi tạo forward-fix,
phải kiểm tra cả model snapshot lẫn trigger behavior trên PostgreSQL thật.

`GuidEntityKeys` giữ nguyên dữ liệu Identity hiện có bằng cách kiểm tra mọi ID dạng text là UUID hợp
lệ trước khi cast, tạm tháo rồi tạo lại foreign keys trong cùng transaction. Nếu có legacy ID không
hợp lệ, migration fail-fast và rollback toàn bộ; phải làm sạch dữ liệu và backup trước khi retry.

Restore tool đã pin theo repository:

```powershell
dotnet tool restore
```

Web runtime cần connection string hợp lệ từ Aspire hoặc user-secrets như mô tả trong
`docs/operations/configuration-and-secrets.md`. EF tooling dùng `ApplicationDbContextFactory` và chỉ đọc
environment variable chuẩn để không phụ thuộc việc khởi động Web host. Đặt secret trong process
hiện tại trước khi gọi `dotnet ef`:

```powershell
${env:ConnectionStrings__BHMS-BackendDb} = "<local-connection-string>"
```

Factory fail-fast chỉ nêu key nếu biến thiếu/rỗng; không có fallback credential trong code.

Sau khi thay đổi EF model:

```powershell
dotnet ef migrations add <MigrationName> `
  --project src/Infrastructure `
  --startup-project src/Web `
  --context ApplicationDbContext `
  --output-dir Data/Migrations

dotnet ef migrations has-pending-model-changes `
  --project src/Infrastructure `
  --startup-project src/Web `
  --context ApplicationDbContext
```

Review migration trước khi chạy AppHost. Không sửa/xóa migration đã được dùng ở shared hoặc
production database; tạo migration mới để forward-fix.

Nếu local NuGet `packageSourceMapping` chặn `dotnet-ef`, thêm package ID `dotnet-ef` vào trusted
`nuget.org` mapping của máy. Không commit một wildcard source override chỉ để né policy cá nhân.

## 4. Production artifact

Ưu tiên reviewed idempotent SQL:

```powershell
dotnet ef migrations script --idempotent `
  --project src/Infrastructure `
  --startup-project src/Web `
  --context ApplicationDbContext `
  --output artifacts/migrations/bhms-idempotent.sql
```

Migration bundle là lựa chọn khi deployment runner không có .NET SDK:

```powershell
dotnet ef migrations bundle `
  --project src/Infrastructure `
  --startup-project src/Web `
  --context ApplicationDbContext `
  --output artifacts/migrations/efbundle
```

Artifact phải được tạo trong CI, review/test trên database tương đương production, sau đó apply
bằng deployment identity. Không commit connection string vào script, bundle hoặc command history.
CI phải inject `ConnectionStrings__BHMS-BackendDb` từ secret store cho design-time factory.

## 5. Gates bắt buộc

- `dotnet ef migrations has-pending-model-changes` trả exit code `0`.
- Database rỗng migrate được tới latest.
- Apply latest lần hai là no-op.
- Restart Web không mất data và seed không duplicate.
- Functional reset không xóa `__EFMigrationsHistory`.
- Build/test xanh trước khi merge.


## DEC-074 authorization transition

The forward PropertyRolesAndDelegatedAccess migration preserves records/history and adds required membership RoleId, role ownership, grants and opaque revisions. Normal migrations/startup do not reset accounts or infer roles. See the [explicit Development reset/rebuild runbook](../../operations/property-authorization-maintenance.md#development-reset-and-rebuild); it is not a production data conversion policy.

## Audit read indexes (2026-10-12)

Forward migrations AuditReadIndexes and AuditDeniedReadIndexes replace incomplete cursor indexes and add measured sparse-denial paths. See [audit deployment and interrupted-build recovery](../../integration/audit/audit-read-api-contract.md#production-index-deployment) before applying concurrent DDL. SQL must run outside a transaction wrapper. [PostgreSQL evidence](../../evidence/audit/audit-read-api-evidence.md) covers upgrade, repeat apply, rollback/reapply, preserved events and the append-only guard.
