# Safe logging and observability

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

Telemetry uses an allowlist, never request serialization followed by a blacklist. This applies
REQ-PRIVACY-006 and NFR-SEC-004 to credentials, tokens, identity documents, addresses, attachments,
and payment evidence. Source: [logging behavior](../../src/Application/Common/Behaviours/LoggingBehaviour.cs).

## Use-case flow and permitted fields

The outer Application logging behavior starts a child Activity from BHMS_Backend.Application,
runs authorization/validation/handler, and records completion and duration. A typed failed Result
is Rejected; success is Succeeded. Caller-requested cancellation is Canceled; other exceptions
are Failed. Exceptions are logged safely and rethrown. A configured slow threshold adds a warning.

Permitted fields are use-case type, internal actor ID, W3C TraceId, optional server-issued opaque
workflow ID, outcome/duration, and exception type. Do not log request objects, usernames, raw
exceptions/messages/stacks, credentials, tokens, or sensitive values. IWorkflowRequest.WorkflowId
must not contain user text, phone numbers, document identifiers, notes, or payment references.

Metrics use low-cardinality bhms.use_case and bhms.outcome tags; actor/workflow IDs are excluded.
Activity tags do not contain payloads. CorrelationContext.TraceId uses Activity.Current.TraceId,
so logs, ProblemDetails.traceId, and exported traces share the W3C trace identifier.

## Where logs are written

| Event | Place | Event IDs |
| --- | --- | --- |
| Use-case outcome, duration, slow use case | `LoggingBehaviour` in the MediatR pipeline | 1000–1999, `SafeLogMessages` (Application) |
| Startup, migration, seed and adapter events | The Infrastructure component that makes the decision | 2000–2999, `InfrastructureLogMessages` |
| Unexpected exceptions outside the pipeline; rate limit rejections (policy name only) | `ProblemDetailsExceptionHandler`; the rate limiter `OnRejected` | 3000–3999, `WebLogMessages` |

Endpoints do not log. Each project declares its log messages once, as `[LoggerMessage]` methods in
its log-message class; the build enforces this with CA1848 and CA2254. Sign-in attempts are not
logged: the `Microsoft.AspNetCore.Identity` meter counts them by result (failure, locked out),
which is the signal for repeated guessing and carries no identifier.

## Instrumentation and configuration

Register the Application source/meter and retain ASP.NET Core, HttpClient, and runtime
instrumentation. Preserve query-value redaction, avoid sensitive path segments, do not enable
RecordException, and do not enable EF sensitive-data logging. Query redaction cannot protect URLs
whose paths already contain sensitive identifiers.

Observability:UseCases:SlowRequestThresholdMilliseconds defaults to 500; valid values are
1–600000 and are validated at startup. Never inspect behavior by printing payloads or secrets.

## Verification boundary

Application unit tests exercise sensitive request values against log properties/messages,
exception fields, and Activity tags. Web functional tests exercise the MediatR-to-ProblemDetails
path and matching TraceId without Docker. Follow the
[testing strategy](../development/testing-strategy.md) and record actual execution separately.
The [original observability checkpoint](../archive/history/safe-observability.md) is historical.
