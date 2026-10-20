# Safe logging and observability

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../operations/safe-observability.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

Checkpoint 1.6 dùng allowlist: chỉ đưa những field đã được xác nhận an toàn vào logs, traces và
metrics. Không serialize request rồi cố blacklist/mask sau, vì business request sẽ tiếp tục có thêm
field mới và blacklist rất dễ bỏ sót.

Quy tắc này thực thi `REQ-PRIVACY-006` và `NFR-SEC-004`: credential/session token, full CCCD hoặc
document, address, attachment và full payment proof không được xuất hiện trong telemetry.

## 1. Use-case telemetry flow

`LoggingBehaviour<TRequest, TResponse>` là outer Application pipeline behavior:

1. Tạo child `Activity` từ source `BHMS_Backend.Application`.
2. Chạy authorization, validation và handler ở bên trong activity đó.
3. Phân loại outcome thành `Succeeded`, `Rejected`, `Failed` hoặc `Canceled`.
4. Ghi một structured completion/failure log và duration metric.
5. Nếu duration vượt configured threshold, ghi thêm slow-use-case warning.
6. Rethrow exception để Web tiếp tục map sang ProblemDetails.

Không log request object, username, exception message hoặc exception object. Unexpected failure chỉ
ghi `ExceptionType`; chi tiết raw có thể chứa SQL, provider, credential hoặc input nhạy cảm.

## 2. Allowlisted fields

Use-case logs và traces chỉ dùng:

- use-case/request type name;
- internal actor ID;
- W3C trace ID;
- optional server-issued workflow ID;
- outcome và duration;
- exception type cho failure.

`IWorkflowRequest.WorkflowId` chỉ dành cho opaque ID do server cấp. Không gán phone, CCCD,
contract note, payment reference/proof hoặc user-provided text vào field này.

Metrics chỉ có low-cardinality tags `bhms.use_case` và `bhms.outcome`; actor/workflow ID không đi
vào metric tags. Activity tags cũng không chứa request payload.

## 3. Correlation

`CorrelationContext.TraceId` dùng `Activity.Current.TraceId`, không dùng full `Activity.Id` chứa
trace/span/flags. Vì child use-case Activity giữ cùng W3C trace ID với ASP.NET Core server Activity:

- structured application log có cùng `TraceId`;
- `ProblemDetails.traceId` trả cùng giá trị;
- OpenTelemetry exporter gửi trace đó sang Aspire dashboard.

OpenTelemetry tự correlation log với active Activity. Trường `TraceId` trong message được giữ thêm
để console/provider không hỗ trợ đầy đủ OpenTelemetry vẫn tra cứu được.

## 4. OpenTelemetry safety

- Register source/meter `BHMS_Backend.Application`.
- Giữ ASP.NET Core, HttpClient và runtime instrumentation.
- Không bật `RecordException`; không đưa exception message/stack vào Activity event.
- Giữ query-value redaction mặc định của ASP.NET Core/HttpClient instrumentation.
- Không đặt PII trong URL path; query redaction không thể bảo vệ path segment.
- Không bật EF Core sensitive-data logging.

## 5. Configuration

Slow threshold nằm tại:

```json
{
  "Observability": {
    "UseCases": {
      "SlowRequestThresholdMilliseconds": 500
    }
  }
}
```

Giá trị hợp lệ từ `1` đến `600000` và được validate khi host khởi động.

## 6. Verification

Không cần Docker:

```powershell
dotnet test tests/Application.UnitTests --no-restore
dotnet test tests/Web.FunctionalTests --no-restore
```

Unit tests đưa password, token, CCCD, address, proof và attachment vào request rồi quét formatted
message, structured properties, exception field và Activity tags. Web contract test gửi request đó
qua MediatR, buộc handler ném exception chứa các raw values, rồi xác nhận logs/ProblemDetails sạch
và `TraceId` giống nhau giữa log, ProblemDetails và active OpenTelemetry Activity.
