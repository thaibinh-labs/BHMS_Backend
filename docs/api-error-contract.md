# API Problem Details contract

Checkpoint 1.5 chuẩn hóa mọi API error theo RFC 9457-style `ProblemDetails`. HTTP mapping chỉ nằm
trong Web; Application biểu diễn semantic error mà không phụ thuộc ASP.NET Core.

## Stable response fields

Mọi response lỗi có:

- HTTP status và `Content-Type: application/problem+json`;
- `type`, `title`, `status`;
- `code`: machine-readable, ổn định để frontend branching;
- `traceId`: correlation identifier, không phải business identifier.

Field tùy chọn:

- `errors` cho validation failure, keyed theo input field;
- `currentVersion` cho concurrency conflict khi server có version an toàn để trả;
- `detail` chỉ lấy từ exception semantic đã chủ động tạo, không lấy từ unexpected exception.

## Error taxonomy

| HTTP | `code` | Khi dùng |
|---:|---|---|
| 400 | `validation_failed` | Input không thỏa validator; có thể có `errors` |
| 401 | `authentication_required` | Chưa có/không còn credential hợp lệ |
| 403 | `forbidden` | Đã xác định actor nhưng actor không có capability/scope |
| 404 | `resource_not_found` | Không tồn tại hoặc cố ý che resource ngoài scope |
| 409 | `duplicate_resource` | Trùng business key |
| 409 | `lifecycle_conflict` | State transition không hợp lệ tại trạng thái hiện tại |
| 409 | `concurrency_conflict` | Client update từ version cũ; có thể có `currentVersion` |
| 500 | `unexpected_error` | Lỗi không dự kiến; body không chứa exception/provider/stack detail |

Không branching theo `title` hoặc `detail`; hai field này dành cho người đọc và có thể đổi câu chữ.

## Application usage

Validation tiếp tục dùng `ValidationException`; missing/hidden resource dùng `NotFoundException`;
authorization dùng `UnauthorizedAccessException`/`ForbiddenAccessException`. Ba loại conflict dùng
một `ConflictException` với `ConflictKind`, tránh tạo exception class theo từng câu thông báo.

Ví dụ concurrency conflict:

```csharp
throw new ConflictException(
    ConflictKind.Concurrency,
    "The contract changed after it was loaded.",
    currentVersion: contract.Version.ToString());
```

Unexpected exception luôn được map sang generic `500`; detail thật chỉ xuất hiện trong safe server
logging/telemetry ở checkpoint observability, không đi ra API response.

## Verification

`Web.FunctionalTests` chạy host in-process, gắn test-only probe endpoints và kiểm tra status,
content type, body schema cho toàn bộ taxonomy. Suite này không cần Docker hoặc PostgreSQL:

```powershell
dotnet test tests/Web.FunctionalTests --no-restore
```
