# Web security and health boundaries

| Metadata | Value |
| --- | --- |
| Type | historical |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical checkpoint record. Read the [maintained successor](../../operations/web-security-and-health.md) for current behavior.
> Original dates, statements, test outcomes, and deferred acceptance below describe their recorded checkpoint; this migration does not revalidate them.

Tài liệu này mô tả baseline của Checkpoint 1.7. Nó chỉ khóa CORS, HTTPS/HSTS và
liveness/readiness; rate limiting và thu hẹp Identity thuộc Checkpoint 1.8.

## 1. CORS boundary

Web dùng named policy `BrowserClient`. Allowed origins được bind từ
`Cors:AllowedOrigins` và validate khi host khởi động:

- phải có ít nhất một origin;
- chỉ chấp nhận absolute `http` hoặc `https` origin;
- không chấp nhận `*`, path, query, fragment, user info hoặc trailing slash.

Policy hiện chỉ cấp quyền cho surface mà API đang dùng:

- methods: `GET`, `POST`;
- request headers: `Authorization`, `Content-Type`;
- không bật cross-origin credentials.

Development có defaults cho Vite tại `https://localhost:5173` và
`http://localhost:5173`. Production không có default origin; deployment phải cấp cấu hình, ví dụ:

```text
Cors__AllowedOrigins__0=https://app.example.com
Cors__AllowedOrigins__1=https://admin.example.com
```

Origin phải ghi đúng scheme, host và port của browser client, không có `/` cuối. Khi API thêm
method/header thật sự mới, mở policy cùng checkpoint của endpoint đó và thêm preflight contract test.
CORS chỉ quyết định browser nào được đọc response; nó không thay authentication/authorization.

Tham khảo: [ASP.NET Core CORS](https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0).

## 2. HTTPS và middleware order

Runtime pipeline có thứ tự:

```text
ExceptionHandler / StatusCodePages
  -> HSTS (non-Development)
  -> HTTPS redirection
  -> BrowserClient CORS
  -> Authentication
  -> Authorization
  -> OpenAPI / health / API endpoints
```

HTTP được redirect sang HTTPS. Response HTTPS ngoài Development có
`Strict-Transport-Security`; localhost được framework loại khỏi HSTS theo mặc định. Nếu production
terminate TLS tại reverse proxy, deployment phải cấu hình trusted forwarded headers/proxy network để
Web nhìn thấy scheme gốc là HTTPS; quyết định này phụ thuộc hosting target và chưa hard-code tại P1.

Tham khảo: [Enforce HTTPS in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl?view=aspnetcore-10.0).

## 3. Health boundaries

| Endpoint | Check | Ý nghĩa | Healthy | Unhealthy |
|---|---|---|---:|---:|
| `/health/live` | process `self` | Process và HTTP pipeline còn phản hồi | `200` | `503` |
| `/health/ready` | PostgreSQL connectivity | Instance sẵn sàng nhận traffic phụ thuộc database | `200` | `503` |
| `/health` | readiness alias | Giữ compatibility với Aspire baseline | `200` | `503` |

PostgreSQL check có timeout 3 giây để resilience retries không làm probe treo lâu. Endpoint chỉ trả
aggregate status `Healthy`/`Unhealthy`; không serialize check name, exception, connection string hoặc
database detail. Database down vì vậy làm readiness `503 Unhealthy`, trong khi liveness vẫn trả
`200 Healthy` và không yêu cầu restart process.

Tham khảo: [ASP.NET Core health checks](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0).

## 4. Test evidence và boundary

`WebSecurityAndHealthTests` chạy Web in-process ở môi trường Production, không cần Docker:

- allowed origin nhận đúng origin/method/header allowlist;
- unknown origin và unlisted method không được browser policy cấp quyền tương ứng;
- HTTP redirect sang HTTPS và HTTPS response có HSTS trên non-localhost host;
- database endpoint giả bị down làm readiness `503` trong giới hạn thời gian, nhưng liveness vẫn `200`;
- response health chỉ có aggregate status.

`BrowserCorsOptionsTests` khóa các unsafe configuration forms. `Application.FunctionalTests` dùng
PostgreSQL thật qua Aspire làm proving boundary cho `/health/ready` trả `200 Healthy` khi database
sẵn sàng; lần kiểm chứng 2026-08-11 bị chặn tại Aspire setup vì Docker runtime unhealthy.
Web tests không chứng minh TLS termination, certificate validity, reverse-proxy trust hoặc database
container thật; các phần đó thuộc deployment/Aspire boundary.
