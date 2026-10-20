# Audit visibility policy evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

Extracted from the original checkpoint record. Outcomes and limitations are historical; no tests were rerun during documentation migration.

## Verification

Verified on 2026-10-13:

| Gate | Result |
| --- | --- |
| Release solution build | Passed; zero warnings/errors |
| Application unit tests | 129 passed |
| Web functional tests | 27 passed |
| Application functional tests with PostgreSQL | 112 passed |
| Diff whitespace and document links | Passed |

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
git diff --check
```

Unit coverage inventories all 23 current actions and their producer field sets; tests action/resource mismatches, unexpected markers, current capability requirements, snapshot flags, duplicate definitions/fields, unknown capability requirements and a synthetic module. Real PostgreSQL tests cover audit-only/users/roles/Owner readers, cross-Property value isolation, revocation, unknown historical events, malformed stored values, actor lookup independence and HTTP/OpenAPI publication of the boolean flag. One rewritten lifecycle fixture initially omitted its required resource reference; it was corrected and the complete PostgreSQL suite then passed.

The SQL adapter and existing index/migration files have no changes relative to the pre-refactor staged baseline. No extra database lookups were added: the immutable catalog is built once, summary projection uses a keyed lookup and detail uses the already resolved Property context. The previous 1M/10M measurements remain historical adapter evidence and were not rerun; this change does not claim a new end-to-end benchmark or production deployment. Existing staged work was preserved and this refactor was left unstaged.
