# API errors

Errors are Problem Details (`application/problem+json`) with `status`, a stable `code` and a
`traceId`. Clients branch on `status` and `code`, never on the text. Validation errors add
`errors` per field.

| Status | `code` | Meaning |
| ---: | --- | --- |
| 400 | `validation_failed` | Invalid input, including unknown or missing JSON members |
| 401 | `authentication_required` | Missing or expired sign-in |
| 403 | `forbidden` | Missing capability |
| 404 | `resource_not_found` | Missing, or hidden from this user |
| 409 | `duplicate_resource` | A unique value is taken |
| 409 | `lifecycle_conflict` | Not allowed in the current state |
| 409 | `concurrency_conflict` | Someone else changed it |
| 500 | `unexpected_error` | Unexpected failure |

Other statuses, such as 413 and 429, use `http_error`. A 429 has a `Retry-After` header in
seconds; see [rate limiting](../architecture/rate-limiting.md).

## Behaviour

- Messages follow `Accept-Language` (`en` or `vi`). Codes and field names never change.
- No response exposes exceptions, database details or submitted values.
- Permission is checked before input validation.
- On `concurrency_conflict`, reload the resource, check the intended change and send it again. The
  server never retries a write and never returns the current version.

## Create idempotency

Send an `Idempotency-Key` header (a UUID) once per user intent, and resend the same key and body if
you don't know the outcome.

- Required for Tenants, Contracts, deposits, Meters, services, billing periods, invoice drafts,
  settlement invoices and payments.
- Optional for users, Properties, Buildings, Floors and Rooms.

| Case | Response |
| --- | --- |
| Same key and body after success, within 30 days | The original response |
| Same key, different body or route | `409 concurrency_conflict` |
| Same key while the first request runs | `409 concurrency_conflict` |
| Same key after 30 days | `409 lifecycle_conflict`; nothing is created again |
| Earlier attempt failed | The request runs normally |
