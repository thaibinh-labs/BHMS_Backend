# Result handling

Expected failures are values, not exceptions.

```mermaid
flowchart LR
    H[Handler] --> R{Result}
    R -->|success| D[DTO] --> W[Web response]
    R -->|failure| E[ApplicationError] --> P[Problem Details]
```

## Rules

- Requests return `Result` or `Result<T>`. Read `Value` only on success and `Error` only on failure.
- Build errors with `ApplicationErrors` or the module's `<Module>Errors`.
- `Web` owns request and response records and maps errors with `ToHttpResult()`. Application types
  know nothing about HTTP.
- Domain types throw only for broken invariants. Unknown failures and cancellation stay exceptions.

| Kind | Status and code |
| --- | --- |
| Validation | 400 `validation_failed` |
| Unauthenticated | 401 `authentication_required` |
| Forbidden | 403 `forbidden` |
| NotFound | 404 `resource_not_found` |
| Duplicate | 409 `duplicate_resource` |
| Lifecycle | 409 `lifecycle_conflict` |
| Concurrency | 409 `concurrency_conflict` |

An error can carry an internal audit reason. It is never sent to the client, and is never derived
from a message.

## Resource-backed messages

User-facing text lives in `.resx` files with English and Vietnamese (`.vi.resx`) versions in the
owning project.

- Use the generated properties; format templates with `MessageText.Format`.
- Commit the `.resx` and its `.Designer.cs` together and never edit the generated file by hand.
  Regenerate it with Visual Studio's **Run Custom Tool** or `ResGen.exe`.
- Leave `Culture` unset so lookups follow the request language.
- Codes, field names and audit reasons never change with the language. See
  [localisation](backend-localization.md).
