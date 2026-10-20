# Identity P1: authentication, bootstrap và account lifecycle

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../integration/users/identity.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

> User-management extension (2026-10-07): [user-account-management.md](../../integration/users/user-account-management.md)
> documents the seven implemented account/profile/lifecycle/password APIs and their transaction,
> revision, audit and session-invalidation contracts. The checkpoint surface below is historical.

> Authorization amendment (2026-09-29): [DEC-074 property authorization plan](../../integration/access/property-authorization.md) is current for contextual Role/grant resolution, editable shared/local mappings, delegation, public access contracts and reset. Conflicting global staff unions/property-ID-only writes below are historical checkpoint evidence. Existing deferred business/hierarchy work remains deferred.


Tài liệu này là runbook/as-built record cho Checkpoint 1.8. Boundary hiện tại gồm authentication
surface, bootstrap Owner, trạng thái account và last-active-Owner guard. Access model đã được amend
ngày 2026-08-20 và đã được triển khai ở Checkpoint 1.9: ba role P1 là protected/default profiles
trên nền data-driven RBAC, không phải ba role duy nhất hoặc authorization rule. Xem
[`capability-authorization.md`](../../integration/access/property-authorization.md). Audit foundation đã được triển khai ở
Checkpoint 1.10; Owner-managed HTTP API vẫn chưa mở cho tới khi PostgreSQL audit acceptance suite
chạy xanh. Property persistence thuộc Stage 2.

## 1. Public API surface

`MapIdentityApi` không còn được map trực tiếp. Public surface chỉ có:

| Endpoint | Authentication | Trách nhiệm |
|---|---|---|
| `POST /api/Users/login` | Anonymous, rate-limited | Nhận credential và phát bearer access/refresh token cho active User |
| `POST /api/Users/refresh` | Anonymous, rate-limited | Validate protected refresh token, security stamp và `IsActive` rồi rotate token |
| `POST /api/Users/logout` | Bearer | Xác nhận client logout; bearer client phải xóa token local |

Không có route `/api/Users/register`. Login luôn trả cùng ProblemDetails `401` cho unknown
identifier, sai password, inactive/locked account hoặc 2FA failure; response không mô tả trạng
thái account. Login và refresh dùng chung fixed-window limit 10 requests/phút theo remote IP.

Bearer access token không tự đọc lại database. Vì vậy `ActiveAccountMiddleware` validate User và
security stamp sau authentication, rồi chặn request mới bằng `401` nếu User inactive, không còn tồn
tại hoặc access token đã stale. Refresh cũng kiểm tra security stamp và `IsActive`. Status,
role-assignment hoặc RolePermission change rotate stamp của User bị ảnh hưởng.

## 2. Access model sau Checkpoint 1.9

Code/migration hiện có đang seed ba role name:

- `Owner`
- `Manager`
- `CashierAccountant`

Seed idempotent tạo ba default profiles; `Owner` là protected recovery role. Custom operational role
được phép dùng capability đã biết. Legacy `Administrator` chỉ được tự xóa khi không còn User
assignment; assigned legacy role vẫn fail-safe để operator reconcile thay vì âm thầm đổi quyền.

Migration `IdentityP1` thêm:

- `AspNetUsers.IsActive`; existing User được giữ active khi upgrade;
- unique index lịch sử trên `AspNetUserRoles.UserId` của checkpoint cũ.

Migration forward-only `CapabilityAuthorization` giữ nguyên `IdentityP1`, drop unique index cũ,
thêm active `ApplicationUserRole`, `PermissionDefinitions`, `RolePermissions` và metadata
protected/default/active cho `ApplicationRole`. `FixedRoleValidator` đã bị loại; một User có thể có
nhiều active Role assignments.

Authorization dùng 21 stable keys trong code-owned `CapabilityCatalog`, rồi resolve union allow-only
từ active UserRole/RolePermission. Unknown/deprecated key luôn deny; Application `IUser` không còn
expose roles cho authorization. Capability union không tự mở rộng `PropertyScope`.

`IdentityService.SetActiveAsync` và `AccessService.SetUserRolesAsync` chạy transaction `Serializable`.
Trước khi deactivate hoặc gỡ protected Owner assignment, service đếm active protected Owners trong
cùng transaction và retry serialization failure tối đa ba lần. Custom role có cùng access-management
capabilities không thay thế recovery assignment. Hard-delete/CreateUser API cũ của template đã bị
loại khỏi application port.

## 3. Bootstrap Owner đúng một lần

Không có default email/password trong repository. Options nằm dưới
`Identity:BootstrapOwner`:

| Key | Ý nghĩa |
|---|---|
| `Enabled` | Bật explicit one-time setup |
| `Email` | Login identifier của Owner đầu tiên |
| `Password` | Credential chỉ lấy từ secret provider |

Development luôn seed protected/default role profiles; chỉ tạo Owner khi `Enabled=true`. Ngoài Development, startup
không chạm database cho Identity setup trừ khi flag này được bật rõ ràng. Production migration
phải được apply bằng reviewed deployment flow trước khi bootstrap.

Local/AppHost setup bằng Web user-secrets:

```powershell
dotnet user-secrets set "Identity:BootstrapOwner:Enabled" "true" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Email" "<owner-login>" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Password" "<one-time-password>" --project src/Web
dotnet run --project src/AppHost
```

Sau khi log xác nhận Owner được tạo và login thành công, xóa cả ba giá trị:

```powershell
dotnet user-secrets remove "Identity:BootstrapOwner:Enabled" --project src/Web
dotnet user-secrets remove "Identity:BootstrapOwner:Email" --project src/Web
dotnet user-secrets remove "Identity:BootstrapOwner:Password" --project src/Web
```

CI/container dùng `Identity__BootstrapOwner__Enabled`, `Identity__BootstrapOwner__Email` và
`Identity__BootstrapOwner__Password` từ deployment secret store rồi gỡ chúng sau setup. Options
validation từ chối partial config, invalid email, hoặc credential còn sót khi `Enabled=false`;
validation message/log không in secret.

Nếu đã có ít nhất một active Owner, setup bỏ qua tạo account. Nếu identifier bootstrap đã thuộc
non-Owner/inactive account, setup dừng thay vì tự nâng quyền account đó.

## 4. Verification boundary

Không cần Docker:

```powershell
dotnet test tests/Domain.UnitTests
dotnet test tests/Application.UnitTests
dotnet test tests/Infrastructure.UnitTests
dotnet test tests/Web.FunctionalTests
```

Các suite này kiểm tra catalog/default mapping, unknown/missing capability deny, authorization trước
handler, options validation và HTTP contract gồm public registration `404`.
Identity behavior cần PostgreSQL thật:

```powershell
dotnet test tests/Application.FunctionalTests
```

Suite PostgreSQL kiểm tra migration/model drift, bootstrap idempotency, active/inactive login,
custom/multiple role union, unknown capability, protected role/critical mapping, concurrent
deactivation/assignment removal và stale bearer invalidation. Không dùng in-memory provider để kết
luận role/status/concurrency.

Evidence rerun 2026-08-20: solution build 0 warning/error; Domain 2/2, Application 12/12,
Infrastructure 10/10 và Web 22/22 pass; EF báo không có pending model changes. Runtime suite 17 tests
vẫn bị chặn tại global setup vì Docker runtime unhealthy, trước assertions. Phải rerun suite này
trước khi đổi Checkpoint 1.8/1.9 sang Completed.

Production bearer deployment còn phải cấu hình persistent Data Protection keys hoặc chuyển sang
standards-based token authority theo hosting ADR; local single-instance flow hiện dùng ASP.NET Core
Identity protected bearer tokens, không tự viết JWT/crypto.
