# Audit foundation

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../architecture/audit-core-implementation.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

Business rejections stop commit and roll back intermediate saves before independent denied writes.
Required denied-write failures propagate. Malformed input, Audit read rejections, and technical
retry exhaustion do not create denied events. Module guards supply explicit denial reasons;
reason-code filters preserve access to historical values.

Reads apply resource scope, protected cursors, and current-reader masking before Web maps safe DTOs.
See [result handling](../../architecture/result-handling.md) and [Audit read API](../../integration/audit/audit-read-api-contract.md).

> Shared core (2026-10-14): [implementation, extension checklist, and verification](../../architecture/audit-core-implementation.md)
> centralize write/read contracts and typed field encoding. `ApplicationAuditService` validates drafts;
> `AuditEventWriter` preserves the two persistence paths and existing module transaction ownership.

> Visibility refinement (2026-10-13): [module-owned policy and field matrix](../../architecture/audit-visibility-policy.md)
> replaces broad resource rules with per-action definitions, current access-read requirements,
> and an explicit actor-access redaction flag. Scope and audit writes retain their existing contracts.

> Read API extension (2026-10-12): [contract and deployment](../../integration/audit/audit-read-api-contract.md),
> [implementation checklist](../plans/audit-read-api-implementation-plan.md), and
> [verification evidence](../../evidence/audit/audit-read-api-evidence.md) cover scoped history, cursors, masking,
> and indexes. The write-foundation checkpoints below are historical evidence.

> User-management extension (2026-10-07): [user-account-management.md](../../integration/users/user-account-management.md)
> adds account creation/profile/password actions and required success/denied events. Audit-history
> viewing was deferred at that checkpoint. The historical inventory below is not the complete current surface.

Tài liệu này là runbook/as-built record cho Checkpoint 1.10. Boundary hiện tại là business
`AuditEvent` cho các platform mutation: bootstrap Owner, User status, Role creation, Role capability
mapping và User role assignment. Audit query/detail API và Property-bound audit thuộc các stage sau.

## 1. Hai write path

Successful mutation và audit dùng cùng `ApplicationDbContext` và explicit transaction:

```text
capture actor access snapshot
  -> mutate Identity/access data
  -> stage Succeeded AuditEvent
  -> SaveChanges
  -> commit transaction
```

Nếu audit staging/persistence thất bại thì transaction bị dispose/rollback, kể cả khi Identity store
đã gọi `SaveChanges` nội bộ. Audit row chỉ tồn tại khi business mutation commit thành công.

Denied sensitive mutation không dùng business transaction để commit. Service rollback transaction
nếu đã mở, sau đó `AuditService.WriteDeniedAsync` tạo `AuditDbContext`/transaction riêng và chỉ ghi
safe metadata đã allowlist. Denied event không serialize request, submitted role name/capability list,
credential, token hoặc exception.

Sensitive MediatR command triển khai `IAuditedRequest`. Khi capability check từ chối trước handler,
`AuthorizationBehaviour` lấy cùng actor access snapshot dùng cho quyết định và ghi denied event từ
safe resource metadata của contract; các property payload khác không được đưa vào audit.

## 2. Contract và field ownership

`AuditEvent` lưu:

- server-issued UUID v7 và UTC timestamp từ `TimeProvider`;
- actor kind/ID cùng role/capability snapshot tại lúc ra quyết định;
- canonical action, required capability, resource type/ID và optional Property ID;
- `Succeeded` hoặc `Denied`; denied bắt buộc có stable reason code;
- explicit minimal field changes do từng use case cung cấp;
- optional minimized business reason chỉ cho successful sensitive lifecycle action, tách biệt với
  machine-readable denial `ReasonCode`;
- optional stable resource reference snapshot để lịch sử vẫn hiểu được khi resource inactive;
- optional workflow reference và W3C TraceId.

Không có foreign key từ audit tới User/Role/resource. Audit phải giữ được historical identifiers sau
khi source data đổi hoặc biến mất. Platform event cho phép `PropertyId = null`; từ Stage 2,
Property-bound action phải truyền authoritative Property ID sau scope resolution.

Action code hiện tại:

- `identity.bootstrap_owner`;
- `identity.user.status.set`;
- `access.role.create`;
- `access.role.capabilities.set`;
- `access.user.roles.set`.

## 3. Append-only enforcement

Không có Application contract hoặc HTTP endpoint để update/delete audit. `AuditEvent` chỉ có private
setter; `ApplicationDbContext` và `AuditDbContext` reject tracked `Modified`/`Deleted` state. Migration
`AuditFoundation` còn tạo PostgreSQL trigger từ chối direct `UPDATE`/`DELETE` để raw SQL không bypass
EF guard.

`AuditEvents` dùng `jsonb` cho actor roles, capabilities và safe field changes. Check constraints khóa
quan hệ outcome/reason, bắt buộc User actor có actor ID, và yêu cầu successful Property lifecycle
event có nonblank business reason/resource reference. Denied lifecycle event giữ `ReasonCode` riêng
và không giả business reason. Index phục vụ time, actor, resource, workflow và future Property audit
query.

## 4. Failure classification

- Input shape/format invalid: validation failure, mặc định không audit.
- Capability/security/domain guard từ chối: `Denied` với stable reason code.
- Unexpected infrastructure failure hoặc serialization retry exhausted: không ghi nhầm thành denied.
- Denied audit write thất bại: action vẫn không được thực hiện và lỗi audit được propagate; không trả
  success/forbidden giả trong khi durable audit bị thiếu.

`Result.ErrorCode` là machine-stable reason; `Result.Errors` tiếp tục là message cho caller. Audit
không suy luận code từ message text.

This Result statement describes the historical service convention, not current handler returns.
The remaining `Common.Models.Result` is used by Identity conversion/test support; current runtime
mutation owners classify exceptions. During migration, module-owned error definitions supply
explicit `DenialReasonCode`, separate from public API `code`, with no message/field-name inference.
Existing historical audit rows remain unchanged. Current filter options do not contain a reason-code
list; preserve historical search without adding an unapproved metadata field or endpoint.

## 5. Verification

`AuditFoundationTests` định nghĩa PostgreSQL acceptance evidence:

- successful Role mutation và audit commit cùng nhau;
- injected audit failure rollback mutation đã được Identity store save trong transaction;
- explicit rollback không để lại succeeded audit;
- denied unknown capability có stable reason và không chứa submitted payload;
- EF delete và direct PostgreSQL delete đều bị chặn.

Bootstrap functional test xác nhận seed idempotent chỉ tạo một system audit và không lưu email/password
trong changes.

Kết quả 2026-09-03:

- Web/Infrastructure/Application functional projects build: 0 warning, 0 error;
- Domain 2/2, Application 13/13, Infrastructure 10/10 và Web 23/23 pass;
- EF báo không có pending model changes;
- PostgreSQL/Aspire suite chưa chạy tới assertion vì Docker runtime được tìm thấy nhưng unhealthy.

Vì vậy trạng thái là **Implemented, PostgreSQL verification pending**, chưa phải Completed. Khi Docker
healthy, chạy:

```powershell
dotnet test tests/Application.FunctionalTests --no-restore
dotnet test tests/Infrastructure.IntegrationTests --no-restore
```

## User account failure classification (2026-10-08)

User account input follows the existing FluentValidation pipeline: malformed profile, reason,
credential presence, and assignment shape return field validation errors without a denied audit.
Authorization runs before validation and continues to audit protected-command denials.
Application handlers own the account transaction and stage required success events atomically.
Expected business/security failures roll back and dispose that transaction before writing denied
through the independent audit context. No raw profile or credential values enter these events.

| Failure | Stable reason |
| --- | --- |
| Identity password policy/current-password rejection | `identity.credential_rejected` |
| Duplicate normalized login | `identity.duplicate_login` |
| Stale account revision/optimistic concurrency | `identity.concurrency_conflict` |
| Other minimized Identity validation rejection | `identity.identity_rejected` |
| Self status change/administrative password reset | `access.self_assignment` |
| Last active Owner lifecycle guard | `access.last_active_owner` |
| Invalid operational assignment/readable reactivation | `access.invalid_assignment` |

Existing missing-capability, global-scope, and target-not-found reasons remain available.
Unexpected failures and exhausted Serializable/deadlock retries do not become denied events.
