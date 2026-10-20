# Configuration và secret boundary

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../operations/configuration-and-secrets.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

Tài liệu này là runbook cho Checkpoint 1.2. Mục tiêu là giữ tên configuration nhất quán,
không commit credential và làm ứng dụng dừng sớm khi thiếu connection string.

## 1. Tên và trách nhiệm

Các tên chuẩn nằm trong `src/Shared/Services.cs`:

| Thành phần | Giá trị | Trách nhiệm |
|---|---|---|
| PostgreSQL server resource | `dbserver` | Tên resource trong Aspire |
| Database resource / connection-string name | `BHMS-BackendDb` | Tên reference Aspire và key mà Web đọc |
| Physical database | `bhms_backend` | Tên database thực trên PostgreSQL |
| Configuration path | `ConnectionStrings:BHMS-BackendDb` | Đường dẫn configuration chuẩn |

Không dùng `BHMS_BackendDb` hoặc tự viết lại chuỗi `ConnectionStrings:...` ở consumer.

## 2. Provider và precedence

`WebApplication.CreateBuilder` nạp cấu hình mặc định theo thứ tự chính:

1. `appsettings.json`;
2. `appsettings.{Environment}.json`;
3. ASP.NET Core user-secrets khi chạy `Development`;
4. environment variables — connection string do Aspire inject cũng đi qua boundary này;
5. command-line arguments.

`AddKeyVaultIfConfigured()` được gọi sau các provider mặc định, nên Azure Key Vault là
secret store cuối cùng và có thể override giá trị trước đó. Không log configuration dump
hoặc connection string.

## 3. Cách chạy an toàn

### Qua AppHost — đường chạy local mặc định

```powershell
dotnet run --project src/AppHost
```

AppHost tạo/quản lý PostgreSQL password qua Aspire parameter và inject
`ConnectionStrings:BHMS-BackendDb` vào Web. Credential không nằm trong repository.

### Chạy Web trực tiếp

Chỉ dùng khi đã có PostgreSQL riêng. Lưu connection string trong user-secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:BHMS-BackendDb" "<local-connection-string>" --project src/Web
```

Với `Web.http`, lưu riêng các giá trị local:

```powershell
dotnet user-secrets set "HttpClient:Password" "<local-password>" --project src/Web
dotnet user-secrets set "HttpClient:BearerToken" "<local-token>" --project src/Web
```

`http-client.env.json` chỉ chứa mapping; giá trị bí mật được resolve từ user-secrets.
File override `http-client.env.json.user` cũng đã bị Git ignore.

### CI/container/production

- Inject key `ConnectionStrings__BHMS-BackendDb` bằng environment/secret mechanism của platform.
- Hoặc cấu hình `AZURE_KEY_VAULT_ENDPOINT` để Web đọc secret store bằng managed identity.
- Không cung cấp fallback credential trong `appsettings*.json`.

## 4. Fail-fast

Nếu thiếu hoặc để trống connection string, startup ném `InvalidOperationException` chỉ nêu
configuration path bị thiếu và các nguồn có thể cung cấp. Thông báo không chứa giá trị secret.

Checkpoint này chưa thay đổi database lifecycle (`EnsureDeleted`/`EnsureCreated`). Tài khoản
administrator/password hard-coded của template đã bị xóa. Bootstrap Owner và ba default role
profiles đã được triển khai ở Checkpoint 1.8; xem [`identity-p1.md`](../../integration/users/identity.md) để chạy one-time
setup mà không commit credential. Data-driven role/capability authorization thuộc Checkpoint 1.9.

## 5. AutoMapper license and configuration

AutoMapper registration is owned by Web's `AddMappingServices`. It scans only the Application,
Infrastructure, and Web assemblies and uses public destination constructors. Startup validates
the combined mapping configuration before database initialization and request handling.
Module profiles and DTO migration are tracked in the [AutoMapper checklist](../plans/automapper-implementation-plan.md).
Profile ownership and extension rules are documented in the [contributor guide](../../development/automapper-guidance.md).

The optional configuration path is `AutoMapper:LicenseKey`. Supply a real key through Web
user-secrets or the deployment secret store; do not add it to tracked `appsettings` files:

```powershell
dotnet user-secrets set "AutoMapper:LicenseKey" "<license-key>" --project src/Web
```

The command above is an example; replace the placeholder privately. Deployment can supply
`AutoMapper__LicenseKey`. A nonblank configured value is forwarded to AutoMapper unchanged.
When absent or blank, the application leaves the key unset and the library may discover
`AUTOMAPPER_LICENSE_KEY`, followed by `LUCKYPENNY_LICENSE_KEY`. A shared key must include AutoMapper.

Missing license configuration does not block mapping or startup. The library's license
diagnostics remain enabled. Never log the key, configuration dumps, or license contents.
Real-license acceptance remains pending until a valid key is supplied.
