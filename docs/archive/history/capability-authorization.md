# Capability authorization: data-driven RBAC trước PropertyScope

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../integration/access/property-authorization.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

> Authorization amendment (2026-09-29): [DEC-074 property authorization plan](../../integration/access/property-authorization.md) is current for contextual Role/grant resolution, editable shared/local mappings, delegation, public access contracts and reset. Conflicting global staff unions/property-ID-only writes below are historical checkpoint evidence. Existing deferred business/hierarchy work remains deferred.


Tài liệu này là runbook/as-built record cho Checkpoint 1.9. Nguồn contract là `DEC-070`–`DEC-072`,
`REQ-PERM-001`–`REQ-PERM-012`, `BR-PERM-001`–`BR-PERM-014` và `AC-MG06-003` trong
`BHMS_Specifications`.

## 1. Boundary

Checkpoint này trả lời hai câu hỏi:

- User hiện có effective capability nào từ các active Role assignments?
- Access change nào phải bị từ chối để không phá protected Owner hoặc giữ stale access?

`PropertyScope` mới chỉ có Application contract `IPropertyScopeResolver`. Chưa có `Property`,
`PropertyAssignment`, query filter hoặc scope persistence; các phần đó thuộc Stage 2. Capability union
không tạo hoặc mở rộng PropertyScope.

Stage 2 update (2026-09-28): Checkpoint 2.2 now implements this contract with persisted
`UserPropertyScope` rows and one bounded `access.users.manage` assignment use case. The paragraph
above remains the historical Checkpoint 1.9 boundary; current behavior is recorded in
`stage-2-implementation-plan.md` and `stage-2-traceability-checklist.md`.

Role/User administration chưa có public Minimal API. AuditEvent foundation đã được triển khai ở
Checkpoint 1.10, nhưng không expose access mutation ra HTTP trước khi PostgreSQL
success/denied/rollback evidence chạy xanh. Xem [`audit-foundation.md`](../../architecture/audit-core-implementation.md).

## 2. Data model và migration

`ApplicationRole` mở rộng `AspNetRoles` bằng `IsProtected`, `IsDefault`, `IsActive`.
`ApplicationUserRole` mở rộng `AspNetUserRoles` bằng `IsActive`. `PermissionDefinitions` lưu metadata
của stable key; `RolePermissions` lưu allow mapping data-driven.

Migration forward-only `CapabilityAuthorization`:

- không sửa migration `IdentityP1` đã phát hành;
- drop unique index `IX_AspNetUserRoles_UserId` để một User có nhiều Role;
- giữ composite key `(UserId, RoleId)` của Identity;
- thêm role/assignment status và hai bảng permission;
- không tạo `PropertyScope` table sớm.

Startup upsert đúng 21 key trong `CapabilityCatalog`, rồi seed baseline cho ba default profiles khi
role chưa có mapping. Các lần restart sau không reset mapping data-driven. Unknown database key không
trở thành effective capability; access administration cũng từ chối tạo/gán unknown key.

## 3. Runtime authorization flow

```text
Authenticated User ID
  -> AuthorizationBehaviour đọc [Authorize(stable-capability)]
  -> CapabilityCatalog từ chối unknown key
  -> AccessService query active UserRole + Role + RolePermission + PermissionDefinition
  -> union allow-only các capability đã biết
  -> IPropertyScopeResolver (Stage 2)
  -> authoritative resource relationship/domain guard
  -> validation và handler
```

Application `IUser` chỉ còn User ID; role claims không được dùng làm authorization input.
`AuthorizationBehaviour` chạy trước `ValidationBehaviour`, nên request thiếu capability bị deny
trước khi handler/query đọc sensitive resource.

Default profiles bám capability matrix MG-06: Owner có toàn catalog; Manager có operational mapping
nhưng không có access-management/financial-correction; Cashier/Accountant có read/record financial
baseline nhưng không có sensitive/correction/operational-management capability. Custom role dùng
cùng stable keys nên quyết định không phụ thuộc role name.

## 4. Protected Owner và access invalidation

Role name chỉ còn ý nghĩa đặc biệt cho recovery invariant của protected `Owner`:

- role không được rename, delete, disable hoặc unprotect;
- không được mất `access.users.manage` hoặc `access.roles.manage`;
- serializable transaction/retry giữ ít nhất một active User có active protected Owner assignment;
- custom role có cùng capabilities không thay thế recovery assignment.

`SetRoleCapabilitiesAsync` rotate security stamp của mọi User có active assignment vào Role.
`SetUserRolesAsync` rotate stamp của target User. `ActiveAccountMiddleware` validate security stamp
với database trên mỗi authenticated request, nên access token cũ bị `401`; refresh token cũ cũng
không tạo principal mới.

## 5. Verification boundary

Không cần Docker:

```powershell
dotnet build BHMS_Backend.slnx --no-restore
dotnet test tests/Domain.UnitTests --no-build
dotnet test tests/Application.UnitTests --no-build
dotnet test tests/Infrastructure.UnitTests --no-build
dotnet test tests/Web.FunctionalTests --no-build
dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --no-build
```

PostgreSQL thật:

```powershell
dotnet test tests/Application.FunctionalTests --no-build
```

Suite PostgreSQL có negative tests trước positive path cho unknown capability, protected Owner,
concurrent last-Owner removal, default/custom multi-role union và stale bearer invalidation. Không
dùng EF in-memory provider để kết luận migration, transaction isolation hoặc concurrency behavior.

Evidence 2026-08-20: solution build 0 warning/error; Domain 2/2, Application 12/12,
Infrastructure 10/10 và Web 22/22 pass; EF không có pending model changes. Application functional
suite có 17 tests nhưng Docker unhealthy làm Aspire dừng ở global setup trước mọi assertion. Vì vậy
Checkpoint 1.9 là **Implemented, verification pending**, chưa phải Completed.
