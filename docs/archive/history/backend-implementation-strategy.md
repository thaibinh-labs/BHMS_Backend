# BHMS Backend — Business Analysis và Implementation Strategy

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../implementation/plans/backend-implementation-strategy.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

> Authorization amendment (2026-09-29): [DEC-074 property authorization plan](../../integration/access/property-authorization.md) is current for contextual Role/grant resolution, editable shared/local mappings, delegation, public access contracts and reset. Conflicting global staff unions/property-ID-only writes below are historical checkpoint evidence. Existing deferred business/hierarchy work remains deferred.


## 1. Mục tiêu và phạm vi

Tài liệu này chuyển `Specification v1` của BHMS thành phương án triển khai Backend trên nền
`Clean.Architecture.Solution.Template` phiên bản `10.8.0`.

Phạm vi phân tích:

- Chỉ triển khai `[P1]`; các boundary `[Future P2]`–`[Future P4]` không tự trở thành backlog P1.
- Giữ `BHMS_Specifications` là business source of truth.
- Đánh giá code hiện có, không triển khai business code trong tài liệu này.
- Tối ưu cho một solo developer nhưng không làm mất các invariant tài chính, phân quyền và lịch sử.

Nguồn chính:

- [`BHMS_Specifications/README.md`](../../../../BHMS_Specifications/README.md)
- [`module-map.md`](../../../../BHMS_Specifications/00-foundation/module-map.md)
- [`Specification v1`](../../../../BHMS_Specifications/03-integration/specification-v1.md)
- Các specification `MG-01`–`MG-07` trong
  [`01-domain`](../../../../BHMS_Specifications/01-domain) và
  [`02-reports`](../../../../BHMS_Specifications/02-reports)
- [Clean Architecture template — Architecture overview](https://cleanarchitecture.jasontaylor.dev/docs/architecture/)
- [ADR-001 — Use EF Core in Application layer](https://github.com/jasontaylordev/CleanArchitecture/blob/main/docs/decisions/ADR-001-Use-EFCore-In-Application-Layer.md)
- [Aspire orchestration](https://cleanarchitecture.jasontaylor.dev/docs/features/aspire/)

Specification hiện có 167 functional requirements, 230 business rules, 35 workflows,
48 acceptance scenarios, 16 NFRs và 6 report definitions. Đây là input đủ tốt để triển khai
theo vertical slice; không cần thiết kế lại business từ đầu.

## 2. Kết luận điều hành

Phương án đề xuất là:

1. **Modular Monolith**: một Web API, một PostgreSQL database, một deployment unit.
2. Giữ bốn layer `Domain`, `Application`, `Infrastructure`, `Web` của template.
3. Tổ chức code bên trong các layer theo business module và vertical use case.
4. Dùng rich domain behavior cho lifecycle/invariant; Application handler điều phối các
   aggregate trong một transaction.
5. Tiếp tục dùng EF Core qua `IApplicationDbContext`; **không thêm Generic Repository**.
6. Giữ Aspire cho local development, database orchestration, test và observability.
7. Xóa toàn bộ `Todo`/`WeatherForecast` sample sau khi tạo baseline commit.
8. Xây nền security, migration, audit và concurrency trước khi triển khai module nghiệp vụ.
9. Chưa thêm microservice, message broker, Redis, Elasticsearch hoặc job scheduler trong P1.

Template **không thiếu project Infrastructure**, nhưng Infrastructure hiện mới là scaffold.
Nó còn thiếu nhiều capability bắt buộc của BHMS: production migration, resource-level
authorization, PropertyScope, business AuditEvent, attachment storage, concurrency guard,
idempotency cho financial commands, safe logging và production health/secret configuration.

## 3. Hiện trạng `BHMS_Backend`

### 3.1. Thành phần đang có

| Thành phần          | Hiện trạng                                                                               |
| ------------------- | ---------------------------------------------------------------------------------------- |
| Runtime             | .NET 10, ASP.NET Core 10                                                                 |
| Database            | PostgreSQL qua Npgsql/EF Core                                                            |
| Application flow    | MediatR, FluentValidation, AutoMapper, pipeline behaviours                               |
| Authentication      | ASP.NET Core Identity + bearer token endpoints                                           |
| API                 | Minimal API, OpenAPI, Scalar, ProblemDetails                                             |
| Local orchestration | Aspire `AppHost`, `TestAppHost`, persistent PostgreSQL container                         |
| Observability       | OpenTelemetry, health endpoint scaffold, structured logging                              |
| Tests               | Domain unit, Application unit, functional test, empty Infrastructure integration project |

Dependency của template đúng hướng:

```mermaid
flowchart LR
    Domain["Domain"] --> None["Không phụ thuộc layer ngoài"]
    Application["Application"] --> Domain
    Infrastructure["Infrastructure"] --> Application
    Web["Web"] --> Application
    Web --> Infrastructure
    AppHost["AppHost / ServiceDefaults"] --> Web
```

Theo tài liệu chính thức, dependency phải hướng vào trong; `Domain` chứa business rules,
`Application` điều phối use cases, `Infrastructure` hiện thực adapter và `Web` là presentation.

### 3.2. Kết quả kiểm chứng ngày 2026-07-26

Stage 0 baseline:

- Template nguyên trạng được lưu tại commit `2bb2038`, tag `template-reference`.
- Baseline trước cleanup có 6 Domain unit, 8 Application unit và 19 sample functional tests.
- Functional tests khi khảo sát ban đầu bị chặn bởi Docker daemon unhealthy, không phải business assertion.

Sau Checkpoint 1.1:

- `dotnet build BHMS_Backend.slnx --no-restore`: thành công, 0 warning, 0 error.
- `Application.UnitTests`: 5/5 pass.
- `Domain.UnitTests`, `Application.FunctionalTests` và `Infrastructure.IntegrationTests` không còn sample test;
  test baseline mới sẽ được xây ở Checkpoint 1.4.
- Không còn Todo/Weather/Colour/Priority/AutoMapper reference trong source, tests hoặc README.

### 3.3. Rủi ro cần xử lý ngay

| Mức      | Hiện trạng                                                          | Rủi ro                                                                               |
| -------- | ------------------------------------------------------------------- | ------------------------------------------------------------------------------------ |
| Critical | `MapIdentityApi` công khai cả register                              | Trái với P1: User phải do Owner quản lý                                              |
| High     | `LoggingBehaviour` serialize toàn bộ request                        | Có thể log CCCD, contact, payment proof, financial data; vi phạm `NFR-SEC-004`       |
| High     | CORS dùng `AllowAnyOrigin()`                                        | Mọi website được phép gọi API từ browser                                             |
| High     | Chỉ có role/policy authorization                                    | Chưa enforce PropertyScope, resource relationship, masking và deny-by-default        |
| High     | Không có `AuditEvent` business                                      | `CreatedBy/ModifiedBy` không đáp ứng audit chain/denied command/financial correction |
| High     | Không có concurrency token/DB constraints BHMS                      | Có thể activate trùng Room, double allocate, duplicate Invoice/Reading               |
| Medium   | Health checks mới có `self`                                         | Chưa có database readiness rõ ràng                                                   |
| Medium   | Domain event interceptor publish trong `SavingChanges`              | Side effect chạy trước commit; không được dùng cho external effects                  |

Microsoft ghi rõ `AllowAnyOrigin` là insecure; production phải dùng named policy và allowed
origins cụ thể. EF Core cũng khuyến nghị dùng migrations/script/bundle thay vì phụ thuộc vào
schema recreation khi deployment:

Checkpoint 1.2 đã đóng hai rủi ro configuration: mismatch connection-string key và
hard-coded database/default-administrator credential. Checkpoint 1.3 đã đóng destructive
Development startup và thiết lập migration lifecycle đầu tiên. Checkpoint 1.4 đã đóng test-project
gaps và tạo PostgreSQL integration baseline.

- [ASP.NET Core CORS](https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0)
- [EF Core — Applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)

## 4. Thành phần giữ, sửa và xóa

### 4.1. Giữ và phát triển tiếp

| Thành phần                 | Quyết định       | Điều chỉnh cho BHMS                                                                 |
| -------------------------- | ---------------- | ----------------------------------------------------------------------------------- |
| `Domain` project           | Giữ              | Thay sample bằng entities, value objects, lifecycle methods, domain errors/events   |
| `Application` project      | Giữ              | Feature folders theo module; commands, queries, validators, DTO/projections         |
| `Infrastructure` project   | Giữ              | EF mappings/migrations, Identity, audit, file storage, encryption, adapters         |
| `Web` project              | Giữ              | Explicit Minimal API groups, auth middleware, ProblemDetails, versioned contract    |
| `AppHost`                  | Giữ có điều kiện | Giữ local PostgreSQL/Aspire; Azure resources phụ thuộc hosting decision             |
| `ServiceDefaults`          | Giữ              | OTEL, resilience, health; thêm database readiness và PII-safe telemetry             |
| `Shared`                   | Giữ              | Dùng chung resource names giữa AppHost/TestAppHost; không chứa business model       |
| Central package management | Giữ              | Dễ pin/upgrade package nhất quán                                                    |
| MediatR                    | Giữ              | Một request/handler cho mỗi use case; không dùng handler như service khổng lồ       |
| FluentValidation           | Giữ              | Chỉ shape/input validation không cần đọc sensitive resource                         |
| AutoMapper                 | Giữ có kiểm soát | Dùng cho projection đơn giản; manual mapping cho money, audit, masking, finance     |
| `IApplicationDbContext`    | Giữ              | Không thêm Generic Repository; query trực tiếp và projection qua EF Core            |
| EF configurations          | Giữ              | Mỗi entity một mapping; thêm indexes, check/unique constraints và precision         |
| Identity                   | Giữ engine       | Bỏ public registration; thêm profile/status/data-driven roles/PropertyScope/last-protected-owner guard |
| ProblemDetails             | Giữ              | Thêm business-rule, lifecycle, duplicate, concurrency và partial-batch errors       |
| Test projects              | Giữ              | Thay sample test bằng acceptance evidence `AC-*`; populate infra tests              |
| `TimeProvider`             | Giữ              | Mọi due/overdue/effective period/audit time phải test được                          |

### 4.2. Xóa sau baseline commit

- `Domain/Entities/TodoList.cs`, `TodoItem.cs`.
- `Colour`, `PriorityLevel`, `TodoItemCompletedEvent` và exception liên quan.
- Toàn bộ `Application/TodoLists`, `Application/TodoItems`, `Application/WeatherForecasts`.
- `Web/Endpoints/TodoLists.cs`, `TodoItems.cs`, `WeatherForecasts.cs`.
- EF configurations, seed và tests tương ứng với Todo/Colour.
- Nội dung Todo/Weather trong `Web.http`.
- `wwwroot/favicon.ico`, `UseFileServer()` nếu Backend tiếp tục là API-only.
- Default administrator credential khỏi code; seed bootstrap phải dùng secret hoặc one-time setup.

### 4.3. Giữ có điều kiện theo deployment decision

Hiện `AppHost` dùng Azure Container Apps và Azure PostgreSQL resource APIs. Nếu P1 không deploy Azure:

- Thay local resource bằng `AddPostgres(...).WithDataVolume()` hoặc cơ chế local tương đương.
- Xóa `Aspire.Hosting.Azure.AppContainers`,
  `Aspire.Hosting.Azure.PostgreSQL` và Azure deployment code không dùng.
- Chỉ giữ `Azure Key Vault` package khi production thực sự dùng Azure.

Không nên xóa trước khi khóa hosting target vì đây là quyết định deployment, không phải business.

## 5. Kiến trúc đích

```mermaid
flowchart TB
    Client["Frontend / API client"] --> Web["Web: Minimal APIs, auth, ProblemDetails"]
    Web --> App["Application: vertical use cases"]
    App --> Domain["Domain: entities, value objects, invariants"]
    App --> Ports["Application ports"]
    Infra["Infrastructure adapters"] --> Ports
    Infra --> DB[("PostgreSQL")]
    Infra --> Identity["ASP.NET Core Identity"]
    Infra --> Files["Object/File Storage"]
    Infra --> Telemetry["OpenTelemetry / Logs"]
    Host["Aspire AppHost"] --> Web
    Host --> DB
    MG01["MG-01 Property/Room"] --> MG02["MG-02 Tenant/Occupancy"]
    MG02 --> MG03["MG-03 Contract/Deposit"]
    MG01 --> MG04["MG-04 Meter/Service"]
    MG03 --> MG04
    MG03 --> MG05["MG-05 Invoice/Payment/Debt"]
    MG04 --> MG05
    MG05 --> MG07["MG-07 Dashboard/Reports"]
    MG06["MG-06 User/Permission/Audit"] -. cross-cutting .-> App
```

### 5.1. Modular Monolith, không phải microservices

Lý do:

- Contract activation phải update Contract, Deposit, Occupancy và Room atomically.
- Payment allocation phải revalidate Payment available và Invoice outstanding tại commit time.
- Billing finalization và source uniqueness cần transaction/constraint trong cùng database.
- Specification chưa có scale/SLA hoặc team boundary yêu cầu distributed deployment.
- Một solo developer sẽ tốn chi phí lớn cho message consistency, deployment và observability nếu
  chia service sớm.

Module boundary vẫn phải rõ trong namespace/folder và ownership, nhưng cùng process/database.

### 5.2. Folder convention đề xuất

```text
src/
  Domain/
    Properties/
    Tenants/
    Contracts/
    Metering/
    Billing/
    AccessControl/
    Auditing/
    Common/
  Application/
    Properties/
      Commands/CreateProperty/
      Commands/UpdateRoom/
      Queries/GetRooms/
    Tenants/
    Contracts/
    Metering/
    Billing/
    AccessControl/
    Reports/
    Common/
  Infrastructure/
    Data/
      Configurations/<module>/
      Migrations/
      Interceptors/
    Identity/
    Authorization/
    Auditing/
    Files/
    Security/
    Observability/
  Web/
    Endpoints/
    Infrastructure/
tests/
  Domain.UnitTests/<module>/
  Application.UnitTests/<module>/
  Application.FunctionalTests/<module>/
  Infrastructure.IntegrationTests/<adapter>/
```

Folder mang business language (`Properties`, `Contracts`, `Billing`), không dùng `Services`,
`Managers` hoặc repository chung không có nghĩa nghiệp vụ.

## 6. Mapping Business sang Backend

### 6.1. Aggregate và use-case map

| Module | Aggregate/entity chính                                                                                                                      | Use cases đầu ra                                                      | Constraint quan trọng                                                              |
| ------ | ------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------- | ---------------------------------------------------------------------------------- |
| MG-01  | `Property`, `Building`, `Floor`, `Room`                                                                                                     | CRUD hierarchy, Room lifecycle, availability                          | Code unique theo scope; valid hierarchy; Room state do owner module kiểm soát      |
| MG-02  | `Tenant`, `IdentityDocument`, `ContractMember`, `Occupancy`                                                                                 | Tenant profile/search, initial participants, move-in/history          | Identity unique; một primary holder; occupancy không overlap/quá capacity          |
| MG-03  | `Contract`, `ContractTermsSnapshot`, `ContractDeposit`                                                                                      | Draft/submit/sign/activate/cancel/close, record deposit               | Một active Contract/Room; terms immutable; activation atomic                       |
| MG-04  | `BillingPeriod`, `Meter`, `MeterCoverage`, `MeterReading`, `ServiceDefinition`, `ServicePolicyVersion`, `ServiceUsage`, `ChargeCalculation` | Period/readings/policy/version/calculate/finalize                     | Non-overlap periods; official reading unique; finalized charge immutable           |
| MG-05  | `Invoice`, `InvoiceLine`, `InvoiceAdjustment`, `Payment`, `PaymentAllocation`, `AllocationReversal`, `PaymentRefund`                        | Generate/issue/adjust/cancel; record/allocate/void/refund; Debt query | Base Invoice/source unique; allocation không vượt balance; correction append-only  |
| MG-06  | `ApplicationUser`, `Role`, `PermissionDefinition`, `RolePermission`, `UserRole`, `UserPropertyScope`, `AuditEvent`                              | Login; Owner-managed users/roles/capabilities/scope/status; authorize; audit query | Data-driven RBAC; protected Owner; deny-by-default; PropertyScope before data access |
| MG-07  | Query projections, không có aggregate                                                                                                       | Dashboard, 6 reports, drilldown, search                               | Read-only; same filter/read point; scope trước aggregate/count/page                |

Không lưu `Debt`, settlement status, current occupant count, availability hoặc report balance như
field cho phép sửa. Chúng là projection từ authoritative records.

### 6.2. Aggregate boundary thực dụng

- Không biến toàn bộ Property hierarchy thành một object graph lớn. `Property`, `Building`,
  `Floor` và `Room` có thể là aggregate roots riêng, liên kết bằng ID và DB constraints.
- `Contract` sở hữu terms snapshot và participants/initial occupancy plan. Activation được
  Application handler điều phối cùng `Room`, `Occupancy` và `ContractDeposit` trong một transaction.
- `Invoice` sở hữu lines/adjustments; `Payment` sở hữu refund/correction history.
  `PaymentAllocation` là association cần lock/concurrency check cả Payment và Invoice.
- `BillingPeriod`, `Meter`, `ServicePolicy` và `ChargeCalculation` không nên gộp thành một aggregate
  khổng lồ; finalization là application orchestration trên nhiều records trong một transaction.
- MG-07 chỉ query/projection; không tạo `ReportResult` table editable.

### 6.3. Value Objects và kiểu dữ liệu

Đề xuất:

- `Money`: `long Amount` theo đơn vị VND nguyên + `CurrencyCode`; không dùng `double`.
- `BusinessCode`: normalized, stable; tách code hiển thị khỏi primary key.
- `DateOnly`: start/end/due/payment/refund/business date.
- `DateTimeOffset` UTC: created/modified/signed/audit/reading timestamp.
- `DateRange`: kiểm tra overlap/effective range.
- `Percentage`, `MeterValue`, `Quantity` nếu chúng làm rõ validation/calculation.
- Primary key dùng một convention thống nhất (khuyến nghị UUID/Guid); business code vẫn có unique index.
- Enum/state values ổn định bằng English canonical terms; API trả label riêng nếu cần.

## 7. Infrastructure cần bổ sung

### 7.1. Bắt buộc trước business feature

| Capability           | Cần bổ sung                                                                                                 |
| -------------------- | ----------------------------------------------------------------------------------------------------------- |
| Schema management    | EF migrations; bỏ `EnsureDeleted/EnsureCreated`; local seed idempotent; CI kiểm tra pending model changes   |
| Database constraints | Unique/partial indexes, foreign keys, check constraints và non-overlap guard                                |
| Concurrency          | Optimistic concurrency (`xmin`/`Version`) + map `DbUpdateConcurrencyException` thành `409 Conflict`         |
| Transactions         | Transaction boundary cho activation/finalization/allocation/correction; tránh nhiều partial saves           |
| Authorization        | Stable capability catalog, data-driven role mapping, `PropertyScope`, resource relationship check, deny-by-default |
| Privacy              | DTO theo permission, masking policy, sensitive search policy, không serialize entity thẳng ra API           |
| Audit                | Append-only `AuditEvent`, workflow/correlation reference, changed fields tối thiểu, denied sensitive action |
| Safe logging         | Chỉ log request name, actor ID, trace/workflow ID, outcome/duration; không log request body mặc định        |
| Error contract       | RFC ProblemDetails với error code ổn định cho validation/forbidden/not-found/conflict/lifecycle             |
| Secrets/config       | Một connection key; user-secrets/Aspire secret/local env; external secret store cho production              |
| CORS/security        | Named allowed-origin policy, auth endpoint throttling, HTTPS/HSTS phù hợp môi trường                        |
| Health               | Liveness + PostgreSQL readiness; không public chi tiết nhạy cảm                                             |

Npgsql hỗ trợ dùng PostgreSQL `xmin` làm optimistic concurrency token qua `IsRowVersion()`:
[Npgsql concurrency tokens](https://www.npgsql.org/efcore/modeling/concurrency.html).

### 7.2. Database constraints tối thiểu

Application validation tạo error dễ hiểu; database constraint là tuyến phòng thủ cuối trước race condition.

- Unique normalized `Property.Code` trong management scope.
- Unique `Room.Code` trong Property.
- Unique identity document number trong management scope.
- Partial unique: đúng một primary Contract member.
- Partial unique: tối đa một active Contract trên Room.
- Unique/non-overlap: BillingPeriod trong Property.
- Partial unique: một official periodic MeterReading trên Meter/period.
- Partial unique: một active Room Meter/utility/Room.
- Non-overlap: effective versions trong một ServicePolicy series.
- Partial unique: một finalized ChargeCalculation trên Contract/service/period.
- Partial unique: một non-cancelled base Invoice trên Contract/period.
- Unique source reference: finalized ChargeCalculation chỉ nằm trên một active InvoiceLine.
- Check constraints: money/quantity không âm, Payment/Allocation/Refund dương, valid date ranges.

Các financial balance vẫn phải revalidate trong transaction; unique index một mình không ngăn
hai request đồng thời cùng over-allocate.

### 7.3. File/attachment infrastructure

Specification cho phép IdentityDocument attachment, Contract attachment và Payment proof reference.
Nếu UI P1 thực sự upload file, cần:

- `IFileStorage` trong Application; adapter local/MinIO/Azure Blob/S3 trong Infrastructure.
- DB chỉ lưu metadata/reference, không lưu binary lớn.
- Upload/download luôn kiểm tra PropertyScope và field permission.
- Random object key; không dùng Tenant name/CCCD trong path.
- Content type/size allow-list, checksum, malware scanning boundary.
- Không log URL có credential hoặc full file contents.

Nếu P1 chỉ lưu external reference, ghi rõ decision và chưa thêm object storage.

### 7.4. Không cần bổ sung ngay

- Message broker/outbox: chưa có external integration P1. Chỉ thêm outbox khi có email/SMS/Zalo,
  payment gateway hoặc cross-service event.
- Background scheduler: overdue là derived; Invoice generation là user-triggered.
- Redis/distributed cache: chưa có SLA và chưa đo bottleneck.
- Elasticsearch: PostgreSQL indexes/normalized search đủ cho P1.
- Database Row-Level Security: application authorization là source quyết định của Specification;
  RLS có thể xem xét sau như defense-in-depth.
- Multi-tenant SaaS isolation/subscription: Future P4.
- Kubernetes/microservices: không có business hoặc scale driver P1.

## 8. Security, authorization và audit design

### 8.1. Authentication

Giữ ASP.NET Core Identity nhưng không expose raw `MapIdentityApi`:

- Không public self-registration.
- Owner tạo User; hệ thống có bootstrap Owner một lần.
- Seed ba protected/default role profiles: `Owner`, `Manager`, `CashierAccountant`; không dùng
  role name làm authorization rule.
- `Role` và `RolePermission` là data-driven. User có thể có nhiều role; effective capabilities là
  phép hợp các capability được allow, còn `PropertyScope` luôn được kiểm tra độc lập.
- Capability key là catalog ổn định do application sở hữu và phải có enforcement code thật; P1
  không cho tạo arbitrary permission key từ UI/database.
- User có `active/inactive`; inactive bị chặn login/token refresh.
- Token/cookie strategy phải khóa theo loại client:
  - Browser first-party: ưu tiên secure HttpOnly cookie/BFF.
  - Separate SPA/mobile: bearer access/refresh token với persistent Data Protection keys hoặc
    standards-based token authority.

Không tự viết crypto/JWT implementation.

### 8.2. Authorization flow

```text
Authenticate
  -> effective capability check
  -> resolve authorized PropertyScope server-side
  -> load resource trong scope
  -> input/business validation
  -> execute transaction
  -> append AuditEvent
  -> commit
```

- Không tin `PropertyId` do client gửi để tạo scope.
- Resource ngoài scope phải khó phân biệt với resource không tồn tại.
- Scope phải áp dụng trước filter/count/aggregate/pagination/drilldown.
- Validators chỉ làm validation an toàn không cần query sensitive resource.
- Resource-dependent validation chạy sau authorization trong handler/domain.
- Cashier DTO được projection/mask từ query; không lấy full entity rồi xóa field ở Web.

### 8.3. Audit khác technical metadata

`BaseAuditableEntity.CreatedBy/LastModifiedBy` chỉ là technical metadata. `AuditEvent` phải chứa:

- Actor ID và role/capability snapshot.
- Action/capability, resource type/ID, Property ID.
- Outcome, reason/error code.
- Changed field names và minimal/masked before-after values.
- `WorkflowReference`/correlation ID để nối activation, adjustment, reversal/refund.
- Timestamp UTC.

Audit append-only; không có update/delete API. Financial correction và sensitive denied command phải có
audit. Audit cùng transaction với successful mutation; denied event dùng audit write riêng vì không có
business transaction để commit.

### 8.4. Domain events

- Không dùng event handler để thực thi invariant bắt buộc phải atomic.
- Contract activation, Billing finalization và Payment allocation phải được orchestration trực tiếp.
- Domain event có thể tạo internal audit/projection trong cùng unit of work.
- Không gọi email/storage/network từ interceptor `SavingChanges`.
- Khi future external side effects xuất hiện, chuyển sang transactional outbox.

## 9. API và read model

### 9.1. API convention

- Chọn prefix ổn định trước Frontend, ví dụ `/api/v1`.
- Route dùng plural canonical resources: `/properties`, `/rooms`, `/tenants`, `/contracts`,
  `/billing-periods`, `/invoices`, `/payments`, `/reports`.
- Lifecycle action là explicit command endpoint:
  `/contracts/{id}/activate`, `/invoices/{id}/issue`, `/payments/{id}/void`.
- Không expose EF entity hoặc navigation graph trực tiếp.
- Response command trả stable ID/code, status và version mới.
- List query có bounded page size, stable sort, filters được echo lại khi cần.
- Batch operation trả result theo từng item; atomic batch chỉ dùng khi specification yêu cầu.

### 9.2. Error taxonomy

| HTTP | Nhóm lỗi                                                                            |
| ---- | ----------------------------------------------------------------------------------- |
| 400  | Shape/field validation                                                              |
| 401  | Chưa authentication                                                                 |
| 403  | Authenticated nhưng thiếu capability; không tiết lộ resource                        |
| 404  | Resource không tồn tại hoặc không visible theo security policy                      |
| 409  | Lifecycle conflict, duplicate, concurrency, dependency conflict                     |
| 422  | Có thể dùng cho business rule nếu team muốn tách khỏi 400; phải chọn một convention |
| 429  | Rate limit cho login/search/expensive query                                         |
| 500  | Unexpected error; response không chứa internals                                     |

ProblemDetails nên có `code`, `traceId`, `errors` và optional `currentVersion`; không trả stack trace.

### 9.3. Report/search

- Query MG-07 dùng `AsNoTracking`, server-side projection và indexes.
- Dashboard không load toàn bộ detail records để tính trong memory.
- Summary và drilldown dùng cùng filter/scope/rounding.
- Revenue dựa trên effective Payment trừ Refund, không dựa trên Invoice total.
- Debt là Invoice projection; Deposit giữ riêng.
- CCCD/phone exact search có thể dùng normalized keyed hash cho lookup và encrypted value cho display;
  response vẫn mask theo field capability.
- Chưa cần CQRS database/read-store riêng; CQRS ở mức command/query code là đủ.

## 10. Roadmap triển khai

### 10.1. Nhịp triển khai dành cho mục tiêu học tập

Stage 0–1 không nên triển khai như một đợt setup lớn. Mỗi checkpoint phải tuân theo vòng lặp:

```text
Đọc code hiện tại
  → vẽ/giải thích lại cơ chế bằng lời của mình
  → dự đoán điều gì sẽ xảy ra
  → thay đổi đúng một concern
  → build/test/quan sát log hoặc database
  → ghi lại điều đã học và trade-off
  → tạo một commit nhỏ
```

Quy tắc kiểm soát:

- Một checkpoint chỉ thay đổi một concern; không gộp migration, authentication và logging trong cùng commit.
- Mỗi commit phải build được. Nếu checkpoint thay đổi behavior, phải có test chứng minh behavior mới.
- Trước khi sửa một abstraction của template, phải lần theo ít nhất một call path đang sử dụng nó.
- Không tạo abstraction “để dành”. Chỉ thêm interface/base class khi checkpoint hiện tại có consumer thật.
- Mỗi quyết định chưa được Specification khóa phải ghi là technical decision/ADR, không biến thành business fact.
- Sau mỗi checkpoint, `git status`, diff và test result phải được review trước khi tiếp tục.
- Nếu chưa giải thích được vì sao test pass/fail, dừng tại checkpoint đó; không bù bằng cách thêm code tiếp.

Stage 0 đã hoàn thành và được tóm tắt bên dưới. Stage 1 thay đổi platform theo từng lát mỏng.
Business entity đầu tiên chỉ xuất hiện ở Stage 2.

### Stage 0 — Clean Architecture baseline — Completed

Người triển khai đã tự đọc và xác nhận hiểu template, dependency direction, startup/composition flow,
MediatR pipeline, EF/PostgreSQL access, Aspire orchestration và test structure.

Evidence:

- Template `10.8.0` được bảo toàn tại commit `2bb2038` và tag `template-reference`.
- Build/test baseline đã được khảo sát trước khi cleanup.
- Kiến trúc đích được khóa ở mức định hướng: Modular Monolith, bốn Clean Architecture layers,
  PostgreSQL/EF Core, vertical slices và Infrastructure adapters.
- Stage 0 không còn công việc triển khai; các technical decision chi tiết sẽ được ghi khi checkpoint
  tương ứng cần chúng, tránh tạo ADR/abstraction không có consumer.

### Stage 1 — Dọn template và xây platform foundation

**Mục tiêu học tập:** thay scaffold bằng một platform tối thiểu, an toàn và quan sát được. Mỗi
checkpoint tạo ra một capability có test; không xây framework nội bộ lớn trước MG-01.

#### Checkpoint 1.1 — Xóa sample có kiểm soát — Completed 2026-07-26

Phạm vi đã hoàn thành:

- Xóa Todo/Weather endpoints, Application use cases/DTO/validators, Domain model/event và EF mappings.
- Xóa toàn bộ Todo/Colour functional/domain/mapping tests.
- Giữ `LoggingBehaviour` unit tests bằng một local `TestRequest`, không phụ thuộc sample feature.
- Xóa Todo seed data nhưng chưa thay đổi Identity seed hoặc destructive initializer của Checkpoint 1.3.
- Xóa favicon/`UseFileServer()` vì solution là API-only.
- Gỡ AutoMapper vì sau cleanup không còn consumer.
- Làm sạch `README.md`, `Web.http` và endpoint documentation khỏi sample references.

Thực hiện theo dependency:

1. Xóa Todo/Weather endpoints và `Web.http` requests liên quan.
2. Xóa Application commands/queries/DTO/validators/event handler mẫu.
3. Xóa Domain Todo/Colour/Priority/Event/Exception.
4. Xóa EF configuration, seed data và sample tests.
5. Xóa `UseFileServer()`/favicon
6. Gỡ package chỉ khi tìm kiếm toàn repository chứng minh không còn consumer.

Sau mỗi nhóm, build để thấy dependency break ở đâu thay vì xóa tất cả rồi sửa hàng loạt.

Kiểm chứng:

- `rg` không còn Todo/Weather/Colour/Priority sample.
- Solution build xanh.
- Test discovery vẫn hoạt động dù business test chưa tồn tại.
- Application unit tests: 5/5 pass.
- `Domain.UnitTests`, `Application.FunctionalTests` và `Infrastructure.IntegrationTests` hiện chưa có test;
  chúng được giữ để Checkpoint 1.4 thiết lập test baseline mới.
- Identity login/OpenAPI/health source và registration còn nguyên, đúng phạm vi Checkpoint 1.1.

Commit đề xuất: `chore: remove generated sample features`.

#### Checkpoint 1.2 — Đồng nhất configuration và secret boundary — Completed 2026-07-27

Học/quan sát:

- Thứ tự provider thực tế: appsettings, appsettings theo environment, Development user-secrets,
  environment/Aspire injection, command-line, rồi Key Vault được đăng ký explicit sau cùng.
- Phân biệt resource name, connection-string key, physical database name và credential.

Thực hiện:

- Dùng đúng một constant/key cho `BHMS-BackendDb` hoặc tên đã chọn.
- Sửa `Web`, `AppHost`, `TestAppHost` và functional test cùng convention.
- Xóa production-like credential/default password khỏi committed configuration.
- Giữ local secret qua Aspire parameter/user-secrets/environment.
- Thêm startup validation với thông báo thiếu config rõ ràng nhưng không in secret.

Kiểm chứng:

- Web chạy được qua AppHost.
- Functional test nhận cùng database key.
- Missing connection string fail-fast với safe error.
- Repository scan không thấy committed real secret.

Kết quả hoàn thành:

- `Services` là nguồn tên duy nhất: resource/key `BHMS-BackendDb`, physical database
  `bhms_backend`, configuration path `ConnectionStrings:BHMS-BackendDb`.
- `AppHost`, `TestAppHost`, Infrastructure và `WebApiFactory` dùng chung các constant trên;
  mismatch cũ `BHMS_BackendDb` đã bị loại bỏ.
- Xóa PostgreSQL credential khỏi `appsettings.json`; AppHost dùng Aspire-managed password,
  Web direct-run và `Web.http` dùng user-secrets; production giữ environment/Key Vault boundary.
- Xóa tài khoản/password administrator hard-coded của template; bootstrap Owner đúng nghiệp vụ
  được giữ cho Checkpoint 1.8.
- Startup fail-fast khi connection string thiếu/rỗng, chỉ nêu key và nguồn cấu hình, không in giá trị.
- Có runbook tại `docs/operations/configuration-and-secrets.md`.
- Solution build xanh với 0 warning/error; Application unit tests 9/9 pass.
- Functional PostgreSQL contract test 1/1 pass: TestAppHost inject đúng key và Web resolve physical
  database `bhms_backend`.
- Chạy thật qua AppHost thành công; Web `/health` trả HTTP 200.
- Secret scan không còn committed connection credential hoặc default password trong Web config/client.

Commit gợi ý: `chore: standardize database configuration`.

#### Checkpoint 1.3 — Chuyển database lifecycle sang migrations — Completed 2026-07-28

Học/quan sát trước khi sửa:

- Khác biệt giữa `EnsureCreated`, `EnsureDeleted`, `Migrate` và migration bundle/script.
- `ApplicationDbContext`, model snapshot, migration history table và design-time context được dùng thế nào.
- Vì sao application startup không nên tự ý migrate production.

Thực hiện từng bước:

1. Xóa `EnsureDeletedAsync()` khỏi normal Development startup.
2. Bỏ `EnsureCreatedAsync()` khỏi schema lifecycle chính.
3. Tạo initial **platform migration** chỉ chứa Identity/audit platform tables đang thật sự tồn tại.
4. Local development có explicit migrate command hoặc Development-only migration path đã ghi rõ.
5. Production dùng reviewed SQL/idempotent script hoặc migration bundle theo deployment ADR.
6. Seed bootstrap phải idempotent và tách khỏi schema migration.

Kiểm chứng:

- Tạo database rỗng từ migrations thành công.
- Chạy migration lần hai không xóa hoặc duplicate data.
- App restart giữ nguyên user/data.
- Functional test dùng đúng migration/model, không phụ thuộc `EnsureCreated`.
- Có test hoặc CI check phát hiện model thay đổi nhưng thiếu migration.

Kết quả hoàn thành:

- Xóa hoàn toàn `EnsureDeletedAsync()`/`EnsureCreatedAsync()`; Development startup dùng
  `MigrateAsync()`, production startup không tự apply migration.
- Migration và idempotent access catalog/default-role seed là hai bước riêng.
- Pin local tool `dotnet-ef` 10.0.5 trong `.config/dotnet-tools.json`.
- Tạo `InitialPlatform` migration và model snapshot; migration chỉ chứa bảy bảng Identity
  đang tồn tại, chưa tạo business/AuditEvent table ngoài specification.
- Bỏ suppression `PendingModelChangesWarning`; `has-pending-model-changes` trở thành executable gate.
- Respawn dùng PostgreSQL adapter và bảo toàn `public.__EFMigrationsHistory`.
- Functional migration tests xác nhận database rỗng, latest migration, không có pending model,
  restart giữ user data và seed không duplicate.
- Tạo/review thành công idempotent SQL artifact; runbook local/production nằm tại
  `docs/operations/database-migrations.md`.
- Solution build xanh 0 warning/error; functional PostgreSQL tests 3/3 pass.

Commit nên tách: database safety trước, initial migration sau.

#### Checkpoint 1.4 — Khôi phục test foundation sau cleanup — Completed 2026-07-30

Thực hiện:

- Giữ một Domain test nhỏ cho value-object convention khi convention đã có consumer.
- Giữ Application unit tests cho pipeline/error behavior.
- Tạo Web/Application smoke test: app khởi động, unauthenticated protected request bị chặn.
- Tạo Infrastructure integration test đầu tiên cho migration/database connectivity.
- Xác nhận Respawn không xóa migration history và có thể reset application tables.

Kiểm chứng:

- Mỗi test project có vai trò rõ; không giữ project “để đó” mà không có test.
- Unit tests không cần Docker.
- Functional/Infrastructure tests dùng PostgreSQL thật.

Kết quả hoàn thành:

- `Domain.UnitTests` khóa domain-event queue convention đã có consumer thật; chưa tạo Value Object
  giả khi BHMS chưa có production consumer.
- `Application.UnitTests` chỉ còn pipeline/error behavior; configuration tests được tách sang
  project mới `Infrastructure.UnitTests`, nên cả ba unit suites không cần Docker.
- Functional smoke tests xác nhận Web `/health` trả `200` và anonymous request tới protected
  `/api/Users/logout` bị chặn `401`.
- Functional database test xác nhận Respawn xóa Identity/application data nhưng giữ
  `public.__EFMigrationsHistory`.
- `Infrastructure.IntegrationTests` dùng Aspire PostgreSQL thật, apply migration hai lần,
  kiểm tra connectivity, applied migration và không còn pending migration.
- Vai trò, dependency boundary và lệnh chạy được ghi tại `docs/development/testing-strategy.md`.
- Solution build xanh 0 warning/error; tổng baseline 17 tests:
  Domain unit 1, Application unit 5, Infrastructure unit 4, Functional 6,
  Infrastructure integration 1.

Commit gợi ý: `test: establish post-template test baseline`.

#### Checkpoint 1.5 — Chuẩn hóa ProblemDetails và error taxonomy — Completed 2026-08-05

Triển khai từng nhóm lỗi, mỗi nhóm có test trước khi thêm nhóm tiếp theo:

1. Input validation `400`.
2. Unauthenticated `401`.
3. Forbidden `403`.
4. Not found/hidden resource `404`.
5. Duplicate/lifecycle/concurrency conflict `409`.
6. Unexpected error `500` không lộ stack trace.

Thực hiện:

- Thêm stable `code`, `traceId`, optional field errors/current version.
- Không tạo exception class cho mọi câu chữ; chỉ cho semantic error group ổn định.
- Giữ HTTP concern trong Web, business/domain error không phụ thuộc ASP.NET Core.

Kiểm chứng:

- Contract tests cho status, content type và body schema.
- Response không lộ database/provider/stack internals.

Commit gợi ý: `feat: establish API problem details contract`.

Kết quả hoàn thành:

- Mọi API error dùng `application/problem+json`, stable `code` và `traceId`; validation có
  field-level `errors`, concurrency conflict có optional `currentVersion`.
- Web map đủ `400`, authentication/authorization `401`/`403`, missing/hidden `404`, ba semantic
  conflict `409`, và generic `500` không trả exception/provider/stack detail.
- Application có một `ConflictException` + `ConflictKind` cho duplicate/lifecycle/concurrency,
  không phụ thuộc ASP.NET Core và không tạo exception type theo từng câu chữ.
- `IProblemDetailsService` là writer chung cho exception, authorization challenge/forbid và empty
  status-code response; authentication middleware không còn trả body rỗng cho `401`.
- `Web.FunctionalTests` kiểm tra contract qua HTTP in-process và không cần Docker: 8/8 pass.
- Contract và cách dùng được ghi tại `docs/integration/api-error-contract.md`; solution build xanh 0 warning/error.

#### Checkpoint 1.6 — Safe logging, correlation và observability — Completed 2026-08-07

Học/quan sát:

- Pipeline order của logging/unhandled exception/performance.
- Trace ID từ ASP.NET Core/OpenTelemetry đi qua request ra sao.
- Structured logging khác serialize cả request object như thế nào.

Thực hiện:

1. Ngừng log `{@Request}` mặc định.
2. Chỉ log request/use-case name, actor ID, trace/workflow ID, outcome và duration.
3. Tạo redaction/safe-log convention; không đưa password, token, CCCD, address, proof hoặc attachment vào log.
4. Giữ OpenTelemetry traces/metrics nhưng không gắn PII vào tags.
5. Cấu hình threshold performance qua options thay vì magic value nếu có nhu cầu thật.

Kiểm chứng:

- Automated test với request chứa fake password/CCCD/proof xác nhận log không chứa raw value.
- Một request có cùng `traceId` trong log, ProblemDetails và Aspire trace.

Commit gợi ý: `feat: add pii-safe request observability`.

Kết quả hoàn thành:

- Hợp nhất logging/unhandled/performance thành outer `LoggingBehaviour<TRequest, TResponse>` để
  quan sát trọn outcome/duration; không còn `{@Request}`, username, raw exception message/object.
- Structured logs chỉ allowlist use-case, actor ID, W3C trace ID, optional server-issued workflow ID,
  outcome, duration và exception type. Startup migration/seed logs cũng không đính raw exception.
- Application Activity/meter source ghi safe trace tags và duration/outcome metrics; metric tags
  không chứa actor/workflow/PII. ASP.NET Core/HttpClient instrumentation không record exception event.
- `ProblemDetails.traceId` chuyển sang `Activity.TraceId`, đồng nhất với log và Aspire/OpenTelemetry
  trace thay vì full `Activity.Id`.
- Slow threshold bind từ `Observability:UseCases:SlowRequestThresholdMilliseconds`, validate
  `1`–`600000`; default hiện tại là `500 ms`.
- Automated tests với password/token/CCCD/address/proof/attachment đã xanh: Application unit 6/6,
  Web functional 9/9. Contract test xác nhận cùng trace ID trong log, ProblemDetails và Activity.
- Convention và runbook nằm tại `docs/operations/safe-observability.md`.

#### Checkpoint 1.7 — CORS, HTTPS và health boundaries — Implemented 2026-08-11; PostgreSQL verification pending

Thực hiện:

- Thay `AllowAnyOrigin()` bằng named policy đọc allowed origins từ validated configuration.
- Chỉ expose methods/headers thật sự cần.
- Thêm liveness cho process và readiness cho PostgreSQL.
- Production health endpoint không trả exception/connection detail.
- Review middleware order: exception, HTTPS/HSTS, CORS, authentication, authorization, endpoints.

Kiểm chứng:

- Allowed origin nhận CORS headers; unknown origin không nhận.
- Database down làm readiness unhealthy nhưng liveness vẫn phản ánh process còn sống.
- Health/API behavior có integration tests.

Commit gợi ý: `feat: harden cors and health checks`.

Kết quả triển khai:

- Thay wildcard CORS bằng named policy `BrowserClient`; bind `Cors:AllowedOrigins`, validate-on-start
  và từ chối empty/wildcard/path/query/fragment/trailing-slash origin.
- Policy hiện chỉ allow `GET`, `POST`, `Authorization` và `Content-Type`; không bật credentials.
- Pipeline ghi rõ exception/status code -> HSTS ngoài Development -> HTTPS redirect -> CORS ->
  authentication -> authorization -> endpoints.
- Expose `/health/live` cho process và `/health/ready` cho PostgreSQL; giữ `/health` làm readiness
  compatibility alias. Response chỉ có aggregate status và PostgreSQL check timeout sau 3 giây.
- Solution build xanh 0 warning/error; Domain 1/1, Application 6/6, Infrastructure 4/4 và Web
  functional 21/21 pass. Web tests chứng minh allowed/unknown origin, method/header allowlist,
  HTTPS/HSTS, database-down readiness `503` và liveness vẫn `200`.
- Application functional suite đã được chạy nhưng Aspire dừng tại one-time setup vì Docker runtime
  unhealthy. Vì vậy nhánh PostgreSQL thật trả readiness `200` vẫn phải rerun trước khi đánh dấu gate
  hoàn tất; đây là environment blocker, không phải test assertion failure.
- Configuration, runtime flow và test boundary nằm tại `docs/operations/web-security-and-health.md`.

#### Checkpoint 1.8 — Thu hẹp Identity và chuẩn bị access model — Implemented, verification pending

Không triển khai toàn bộ User management cùng lúc:

1. Bỏ public self-registration.
2. Giữ login/logout/refresh theo authentication ADR.
3. Tạo bootstrap Owner một lần từ secret/setup flow, không hard-code password.
4. Bootstrap protected `Owner` và seed ba default role profiles; không khóa hệ thống vào đúng ba role.
5. Thêm `active/inactive` account guard.
6. Giữ Identity chỉ chịu trách nhiệm authentication/account lifecycle; Role/Permission persistence
   và authorization behavior được hoàn tất ở Checkpoint 1.9.
7. Sau đó mới thêm Owner-created user command.
8. Rate-limit login/refresh nếu endpoint được expose ra ngoài.

Kiểm chứng:

- Anonymous không thể register.
- Active Owner login được; inactive user không login/refresh được.
- Không deactivate hoặc gỡ protected Owner assignment của last active Owner.
- Login failure không tiết lộ account có tồn tại hay không.
- Identity tests dùng database thật cho status/bootstrap/concurrency behavior.

Commit nên tách bootstrap, endpoint restriction và account lifecycle.

Kết quả hiện có trước amendment 2026-08-20:

- Bỏ raw `MapIdentityApi`; chỉ expose bearer `login`, `refresh`, `logout`. Public `register` trả
  `404`; login/refresh bị rate-limit 10 requests/phút theo remote IP.
- Login failure dùng cùng ProblemDetails `401`, không phân biệt unknown/sai password/inactive.
  `IsActive` được kiểm tra khi login, refresh và trên mọi authenticated request; status/access change
  rotate security stamp.
- Seed idempotent đúng `Owner`, `Manager`, `CashierAccountant`; custom role đang bị từ chối. Bootstrap
  Owner chỉ chạy từ explicit secret-backed setup flag và không hard-code credential.
- Migration `IdentityP1` thêm `IsActive` (existing User giữ active) và unique role/User index.
  Lifecycle service dùng serializable transaction/retry để chặn deactivate/downgrade last active
  Owner dưới concurrent requests; hard-delete/create-user port cũ của template đã bị loại.
- Runbook/runtime flow nằm tại `docs/integration/users/identity.md`.
- Reverification ngày 2026-08-20: solution build 0 warning/error; Domain 2/2, Application 6/6,
  Infrastructure 10/10 và Web functional 22/22 pass; EF không có pending model changes. Test/helper
  terminology đã đổi từ “exact fixed roles” sang “default role profiles” để không biến behavior
  superseded thành target contract.
- Application functional suite có 12 PostgreSQL tests, gồm 5 Identity P1 scenarios, nhưng Aspire
  dừng tại one-time setup vì Docker runtime unhealthy. Chưa assertion PostgreSQL nào chạy, nên
  migration/bootstrap/login/status/last-owner concurrency vẫn phải rerun trước khi đánh dấu gate
  hoàn tất.

Phần authentication surface, bootstrap secret và active-account guard được giữ. Hai behavior
`custom role bị từ chối` và `unique role/User index` đã được thay bằng migration forward-only và
data-driven access model ở Checkpoint 1.9. PostgreSQL suite vẫn chưa chạy assertion, nên Checkpoint
1.8 chưa được coi là Completed.

#### Checkpoint 1.9 — Data-driven RBAC và capability authorization trước PropertyScope — Core implemented, audit/verification pending 2026-08-20

Học/quan sát:

- Authentication trả lời “ai”; effective capability trả lời “được làm gì”; PropertyScope trả lời
  “trên Property nào”; resource/domain guard trả lời “được làm trên bản ghi này ở trạng thái này hay không”.
- `[Authorize(Roles=...)]` của template chưa đủ để kiểm tra resource relationship.
- Role chỉ là permission bundle quản trị được, không phải policy name hoặc business guard.

Thực hiện:

1. Tạo `PermissionDefinition` catalog với stable key do code sở hữu; startup upsert metadata nhưng
   không tự tạo permission không có authorization handler/use case tương ứng.
2. Tạo data model `Role`, `RolePermission`, `UserRole`; seed protected/default role profiles và
   mapping baseline từ MG-06. Cho phép custom operational role dùng các capability đã biết.
3. Bỏ `FixedRoleValidator` và unique `AspNetUserRoles.UserId` bằng forward-only migration; không sửa
   migration đã phát hành. Effective capabilities là union của active role assignments, không có
   explicit deny trong P1.
4. Đổi Application authorization từ arbitrary role string/`[Authorize(Roles=...)]` sang stable
   capability policy và enforce deny-by-default.
5. Bảo vệ access administration: protected `Owner` không rename/delete, không được mất critical
   `access.users.manage`/`access.roles.manage`; luôn còn ít nhất một active User mang protected Owner.
6. Role/permission/assignment change phải audit và có hiệu lực với request mới; rotate security
   stamp hoặc dùng access-version check để token/permission cache cũ không giữ quyền.
7. Định nghĩa contract resolve `PropertyScope`, nhưng chưa tạo speculative filters khi chưa có
   `Property`. Capability union không bao giờ tự mở rộng scope.
8. Tạo negative tests trước positive tests.

Kiểm chứng:

- Unknown capability bị deny.
- Default Owner/Manager/Cashier profiles có đúng capability baseline; custom role nhận đúng union
  capability đã gán, không phụ thuộc role name.
- User có nhiều role vẫn bị giới hạn bởi cùng authoritative PropertyScope.
- Không tạo/gán unknown capability; protected Owner/critical capabilities và last-active-Owner guard
  không thể bị bypass bằng concurrent access changes.
- Thay đổi role/permission làm principal/cache cũ mất hiệu lực theo contract đã chọn.
- Authorization chạy trước validation/query cần đọc sensitive resource.
- PropertyScope persistence/filtering được hoàn tất ở Stage 2 sau khi `Property` tồn tại.

Commit gợi ý: `feat: establish capability authorization`.

Kết quả triển khai:

- Tạo code-owned `CapabilityCatalog` gồm 21 stable keys và baseline mapping MG-06. Application
  `[Authorize]` chỉ nhận capability; arbitrary role/policy strings và `IUser.Roles` đã bị loại khỏi
  authorization flow. Unknown key bị deny trước persistence/handler.
- `ApplicationRole`, active `ApplicationUserRole`, `PermissionDefinition` và `RolePermission` tạo
  data-driven allow mapping. Startup upsert metadata và chỉ seed baseline khi default role chưa có
  mapping, nên restart không reset thay đổi data-driven.
- Forward migration `CapabilityAuthorization` giữ nguyên `IdentityP1`, drop unique
  `IX_AspNetUserRoles_UserId`, thêm role/assignment metadata và permission tables. EF báo không có
  pending model changes.
- `AccessService` resolve union capability từ active assignments, cho custom role/multi-role, chặn
  unknown key và grant vượt effective access của actor. Role/assignment mutations dùng transaction;
  last protected Owner concurrent path dùng `Serializable` retry.
- Protected Owner bị chặn rename/delete/disable/unprotect và không thể mất
  `access.users.manage`/`access.roles.manage` ở service/persistence boundary.
- RolePermission/UserRole change rotate security stamp; `ActiveAccountMiddleware` validate stamp với
  database nên bearer access cũ bị `401`. `IPropertyScopeResolver` mới chỉ là Application contract;
  persistence/filter vẫn chờ `Property` ở Stage 2.
- Không expose access-mutation HTTP API trước AuditEvent foundation. Audit success/denied/rollback
  cho access changes vẫn là implementation dependency của Checkpoint 1.10, nên 1.9 chưa Completed.
- Solution build 0 warning/error; Domain 2/2, Application 12/12, Infrastructure 10/10 và Web 22/22
  pass. Application functional suite tăng lên 17 tests, gồm negative/positive RBAC, concurrency và
  stale-token scenarios, nhưng Docker unhealthy làm Aspire dừng tại global setup trước assertions.
- Runtime flow, migration và verification boundary nằm tại `docs/integration/access/property-authorization.md`.

#### Checkpoint 1.10 — Audit foundation

Phân biệt rõ technical metadata với business AuditEvent:

1. Review `CreatedBy/Created/LastModifiedBy/LastModified`.
2. Tạo audit action/outcome/workflow/correlation contracts.
3. Tạo append-only `AuditEvent` persistence với minimal/masked values.
4. Viết audit cho bootstrap/user status/role change là các platform use cases thật.
5. Viết separate safe path cho denied sensitive action.
6. Chặn update/delete AuditEvent ở Application và persistence layer.

Property reference có thể nullable trong platform events; từ Stage 2, Property-bound action phải có
authoritative Property ID.

Kiểm chứng:

- Successful sensitive mutation và AuditEvent commit cùng transaction.
- Mutation rollback không để lại success audit giả.
- Denied event có outcome/reason nhưng không chứa submitted sensitive payload.
- AuditEvent không có update/delete endpoint.

Commit nên tách audit model/migration, successful audit và denied audit.

Kết quả triển khai 2026-09-03:

- Tạo explicit audit contracts, stable action/reason codes và actor role/capability snapshot; không
  suy luận business audit từ `AuditableEntityInterceptor` hoặc serialize request/entity.
- Migration `AuditFoundation` tạo append-only `AuditEvents`, JSONB snapshots/changes, check constraints,
  query indexes và PostgreSQL trigger chặn direct `UPDATE`/`DELETE`.
- Bootstrap, User status, Role creation, Role capability và User role assignment đã stage succeeded
  audit trong cùng explicit transaction. Denied security/domain guard dùng `AuditDbContext` riêng sau
  rollback và không lưu submitted payload.
- Application surface không có audit update/delete contract hoặc endpoint; cả hai DbContext reject
  tracked audit mutation.
- `IAuditedRequest` cho phép `AuthorizationBehaviour` ghi denied event an toàn khi capability check
  chặn sensitive command trước handler; request payload không được serialize.
- Build các affected project 0 warning/error; Domain 2/2, Application 13/13, Infrastructure 10/10 và
  Web 23/23 pass; EF không có pending model changes.
- PostgreSQL acceptance suite có 22 tests, gồm 5 audit tests mới, nhưng Aspire dừng ở global setup vì
  Docker runtime unhealthy. Trạng thái: `[Implemented, PostgreSQL verification pending]`.
- Runtime flow và verification runbook nằm tại `docs/architecture/audit-core-implementation.md`.

#### Checkpoint 1.11 — Platform gate trước MG-01

Review toàn bộ platform thay đổi:

- Chạy build, unit, functional và Infrastructure integration tests từ database rỗng.
- Restart app để xác nhận data không bị xóa.
- Review migrations, configuration, public endpoints, logs và OpenAPI.
- Scan sample code, default credentials, wildcard CORS, full request logging và destructive initializer.
- Review mỗi abstraction có ít nhất một consumer/test thật.
- Tạo tag/commit đánh dấu platform baseline.

**Exit gate Stage 1:**

- Không có startup destructive behavior.
- Sample đã được xóa nhưng architecture/test harness vẫn hoạt động.
- Migrations tạo/upgrade database an toàn.
- Anonymous/forbidden/not-found/conflict/error contract được test.
- Log test chứng minh không chứa password/CCCD/payment proof.
- Public registration bị đóng; Owner bootstrap và default/protected roles được kiểm chứng.
- Data-driven RolePermission/UserRole, effective capability và stale-access invalidation được kiểm chứng.
- Capability authorization deny-by-default hoạt động.
- Platform audit có successful/denied/rollback evidence.
- CORS, liveness, database readiness và trace correlation được kiểm chứng.
- Chưa có speculative caching, messaging, repository hoặc background jobs.
- Chỉ khi gate này xanh mới bắt đầu entity `Property`.

### Stage 2 — MG-01 Property/Room + MG-06 scope foundation

Detailed execution plan: [`stage-2-implementation-plan.md`](../../implementation/plans/stage-2-implementation-plan.md).

Thứ tự:

1. `CreateProperty` là vertical slice BHMS đầu tiên.
2. Áp dụng business code uniqueness, optimistic concurrency và migration đầu tiên có business entity.
3. Property CRUD/lifecycle.
4. Optional Building/Floor hierarchy.
5. Room CRUD/lifecycle/availability.
6. Tạo `UserPropertyScope` persistence và mở rộng capability authorization thành resource authorization.
7. Bắt buộc Property-bound AuditEvent có authoritative Property ID.

Exit gate:

- `AC-MG01-001`–`AC-MG01-006` pass.
- Manager không đọc/sửa ngoài scope.
- Code/hierarchy/status constraints tồn tại cả Application và database.
- Concurrency/unique conflict trả `409` ổn định và stale client không overwrite âm thầm.

### Stage 3 — MG-02 Tenant/Occupancy

Đầu ra:

- Tenant profile, identity documents, duplicate warning/blocking rules.
- Search/masking cho personal data.
- Contract member và initial occupancy structures.
- Occupancy lifecycle/capacity/history.

Exit gate:

- `AC-MG02-001`–`AC-MG02-006` pass.
- Không add/remove active occupant ngoài P1.
- Query current occupants và count dùng cùng rule.

### Stage 4 — MG-03 Contract/Deposit

Đầu ra:

- Contract draft/pending/active/ended/cancelled lifecycle.
- Immutable `ContractTermsSnapshot`.
- Record basic Deposit.
- Atomic activate/cancel/administrative closure.
- Concurrency test: hai activation trên cùng Room chỉ một request thành công.

Exit gate:

- `AC-MG03-001`–`AC-MG03-006` và `AC-E2E-002` pass.
- Closure giữ Debt/Deposit references.
- Không có Room/participant/terms partial update.

Đây là milestone vận hành đầu tiên: setup Property -> Tenant -> Contract -> Deposit -> move-in.

### Stage 5 — MG-04 Meter/Service

Đầu ra:

- BillingPeriod, Meter/coverage/replacement, MeterReading correction.
- ServiceDefinition/Policy series/version.
- Calculation strategies cho 9 methods P1.
- Draft/finalized ChargeCalculation và deterministic rounding.

Nên implement calculation methods qua explicit strategy classes thuần Domain/Application để unit test
không cần database.

Exit gate:

- `AC-MG04-001`–`AC-MG04-006` và `AC-E2E-003` pass.
- Finalization all-or-nothing; finalized data immutable.
- Không tự tạo Invoice.

### Stage 6 — MG-05 Invoice/Payment/Debt

Thứ tự:

1. Generate draft Invoice từ rent + finalized charges.
2. Issue/cancel/adjust.
3. Record Payment và allocation.
4. Reversal, void, replacement, refund.
5. Debt/settlement/overdue projection.

Exit gate:

- `AC-MG05-001`–`AC-MG05-006` và `AC-E2E-004` pass.
- Concurrent double allocation bị chặn ở database/transaction level.
- Mọi correction giữ original history và audit workflow chain.

### Stage 7 — Hoàn thiện MG-06 và MG-07

Đầu ra:

- Owner-managed users/roles/capability assignments/scope/status và last protected Owner guard.
- Audit query/detail theo workflow chain.
- Sáu reports, dashboard, drilldown, cross-module search.
- Stable pagination/sort và authorization trước aggregate.

Exit gate:

- `AC-MG06-*`, `AC-MG07-*` và `AC-E2E-005` pass.
- Summary reconcile với drilldown.
- Cashier không nhìn thấy operational report/sensitive fields ngoài quyền.

### Stage 8 — E2E hardening và release

Đầu ra:

- Toàn bộ `AC-E2E-001`–`AC-E2E-006`.
- Migration test từ empty database và upgrade database.
- Backup/restore runbook cho PostgreSQL và file storage.
- Production secrets/Data Protection keys/allowed origins/health/OTEL.
- Load test cho report/search/financial conflict paths theo dataset thực tế.
- OpenAPI snapshot/contract test và deployment pipeline.

Exit gate:

- 48 acceptance scenarios được map tới automated test hoặc manual evidence có lý do.
- Build/test/migration/security checklist xanh.
- Không còn sample/default credential/destructive initializer.

## 11. Cách triển khai từng vertical slice

Mỗi use case nên đi qua cùng một flow:

1. Chọn `WF-*`, `REQ-*`, `BR-*`, `AC-*` liên quan.
2. Viết failing domain unit test cho calculation/state transition.
3. Thêm/điều chỉnh Domain behavior và invariant.
4. Thêm EF configuration, constraint/index và migration.
5. Viết Application command/query/validator/DTO.
6. Enforce capability + PropertyScope trước khi load/aggregate sensitive data.
7. Thực hiện transaction/audit/concurrency handling.
8. Map Minimal API endpoint và ProblemDetails.
9. Viết functional test với PostgreSQL thật.
10. Cập nhật traceability/backlog và chạy full affected test suite.

Không triển khai “tất cả entities trước, tất cả repositories sau, tất cả APIs cuối”. Vertical slice
giúp có một business flow chạy được sớm và phát hiện sai aggregate/transaction trước khi schema phình lớn.

## 12. Backlog ưu tiên đầu tiên

Backlog này là thứ tự checkpoint, không phải một pull request duy nhất:

1. `[Completed] Stage 0`: Clean Architecture baseline tại `2bb2038`/`template-reference`.
2. `[Completed] 1.1`: Xóa sample theo dependency; build và 5 Application unit tests xanh.
3. `[Completed] 1.2`: Đồng nhất database configuration/secret boundary; build, unit,
   functional PostgreSQL và AppHost health check xanh.
4. `[Completed] 1.3`: Bỏ destructive initializer; initial migration, model-drift gate,
   PostgreSQL restart/idempotency tests và production SQL workflow đã xanh.
5. `[Completed] 1.4`: Mỗi test project có boundary rõ; 17 unit/functional/integration tests xanh.
6. `[Completed] 1.5`: Chuẩn hóa ProblemDetails/error contract; Web contract tests 8/8 xanh.
7. `[Completed] 1.6`: PII-safe logs, W3C correlation và OpenTelemetry conventions; unit 6/6,
   Web functional 9/9 xanh.
8. `[Implemented, verification pending] 1.7`: CORS/HTTPS/liveness/database-down contracts xanh;
   PostgreSQL readiness-healthy test bị chặn bởi Docker runtime unhealthy.
9. `[Implemented, verification pending] 1.8`: Identity surface/bootstrap/status contracts đã build;
   PostgreSQL suite vẫn bị chặn bởi Docker runtime unhealthy.
10. `[Core implemented, PostgreSQL verification pending] 1.9`: Forward migration, data-driven RBAC,
    capability deny-by-default, access invalidation/protected Owner guards và PropertyScope contract
    đã build; audit dependency đã được triển khai ở 1.10, PostgreSQL assertions bị Docker chặn.
11. `[Implemented, PostgreSQL verification pending] 1.10`: Audit foundation, atomic success audit,
    separate denied path và append-only guards đã build; PostgreSQL assertions bị Docker chặn.
12. `1.11`: Hoàn thành transaction/concurrency learning lab.
13. `1.12`: Review platform gate từ database rỗng.
14. `[Completed] Stage 2.0`: Entry gate, technical/API decisions và executable traceability
    checklist đã được khóa ngày 2026-09-05.
15. `[Completed] Stage 2.1`: `CreateProperty` vertical slice, first business migration, protected-
    Owner global-scope authorization, Property-bound audit và PostgreSQL `xmin` evidence đã xanh
    ngày 2026-09-06.
16. `[Completed] Stage 2.2`: persisted `UserPropertyScope`, bounded assignment API, authoritative
    resolver, access invalidation và atomic/minimized audit evidence đã xanh ngày 2026-09-28.
17. `[Completed] Stage 2.3`: scoped Property list/detail/update, immutable code, scope-before-count,
    PostgreSQL `xmin` stale-write conflict và update rollback/audit evidence đã xanh ngày 2026-09-28.
18. `[Current-schema implementation complete] Stage 2.4`: explicit Property deactivate/reactivate,
    global authorization, required reason/resource snapshot, optimistic concurrency, rollback và
    no-DELETE contract đã xanh ngày 2026-09-28. Active-descendant và parent/child race evidence vẫn
    chờ Building/Floor/Room persistence ở Checkpoints 2.5/2.6.

## 13. Definition of Done cho Backend P1

Một slice chỉ hoàn thành khi:

- Trace được tới requirement/workflow/acceptance ID.
- Domain invariant có unit test nếu là pure logic.
- Database invariant có functional test với PostgreSQL thật.
- Authorization/PropertyScope/masking có positive và negative tests.
- Mutation quan trọng có audit evidence.
- Concurrent path quan trọng có conflict test.
- API không expose persistence entity hoặc sensitive fields ngoài quyền.
- Migration up chạy được; không phụ thuộc `EnsureCreated`.
- Log/telemetry không chứa PII/credential/proof.
- Build không warning và affected test suite pass.

## 14. Các quyết định cần khóa trước khi code sâu

| Decision            | Default đề xuất                                                              |
| ------------------- | ---------------------------------------------------------------------------- |
| Architecture        | Modular Monolith                                                             |
| Database            | PostgreSQL, một database/schema P1                                           |
| Data access         | EF Core qua `IApplicationDbContext`, không Generic Repository                |
| Hosting             | Giữ Aspire local; production target cần xác nhận                             |
| Authentication      | Identity; cookie/BFF nếu browser-only, bearer nếu separate SPA/mobile        |
| Authorization       | Code-owned capability catalog + data-driven RBAC + authoritative PropertyScope |
| Public registration | Không                                                                        |
| IDs                 | UUID/Guid thống nhất + stable business code                                  |
| Money               | Integer VND trong `Money` value object                                       |
| Attachments         | Object storage adapter nếu P1 upload; nếu không, external reference decision |
| Events              | In-process cho internal reaction; outbox chỉ khi có external side effect     |
| Reports/search      | PostgreSQL query/projection/index, chưa thêm cache/search engine             |

Kiến trúc này giữ đúng tinh thần Clean Architecture nhưng không sao chép template một cách máy móc:
template là technical scaffold; Specification mới quyết định aggregate, transaction, security,
audit và thứ tự triển khai.
