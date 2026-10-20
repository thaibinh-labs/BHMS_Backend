# User account management evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

Extracted from the original checkpoint record. Outcomes and limitations are historical; no tests were rerun during documentation migration.

### Observed execution on 2026-10-07

| Check | Result |
| --- | --- |
| Release solution build, --no-restore | Passed; zero warnings/errors |
| Domain / Application / Infrastructure unit suites | 28 / 48 / 12 passed |
| Web functional suite | 23 passed, 3 failed due to the pre-existing CORS edit described below |
| Application functional suite, real PostgreSQL | 102 passed, zero skipped |
| Infrastructure integration suite, real PostgreSQL | 11 passed, zero skipped |
| EF pending model changes | None |
| Idempotent migration SQL | Generated and reviewed under ignored artifacts/migrations/user-account-management.sql |
| Documentation and diff checks | UTF-8, local links, fences and git diff --check passed |

The three Web failures are AllowedOriginShouldReceiveOnlyTheConfiguredCorsSurface,
ViteDevelopmentOriginShouldAllowAuthenticatedGetAndPostRequests and UnlistedMethodShouldNotReceiveCorsHeaders.
The existing uncommitted BrowserCorsOptions change allows GET,POST,PUT,DELETE, while these tests expect
GET,POST and reject DELETE. That user change was preserved; the complete regression gate is therefore
not green. The account, credential, rollback, revision and migration cases passed independently.
The migration was applied only to isolated test databases, not the user's Development/production database.

### Observed refactor verification on 2026-10-08

The six documented suites ran sequentially after the final code change.

| Check | Result |
| --- | --- |
| Release solution build, --no-restore | Passed; zero warnings/errors |
| Domain / Application / Infrastructure unit suites | 28 / 65 / 18 passed |
| Web functional suite | 23 passed; the same 3 CORS failures described above |
| Application functional suite, real PostgreSQL | 104 passed; zero skipped |
| Infrastructure integration suite, real PostgreSQL | 11 passed; zero skipped |
| EF pending model changes | None; no migration added by this refactor |
| Scoped whitespace verification / diff check | Passed |

The account tests cover validators and handler policies, malformed HTTP input without denied events,
credential/business denial reasons, duplicate races, concurrent account/access changes, audit rollback,
Identity update failures, session invalidation, and unchanged public request schemas. Unit tests also
verify stable creation IDs across retries, tracker reset, and propagation of exhausted infrastructure
failures without denied events. Results and TRX files are saved under ignored
`artifacts/test-results/account-refactor`. Existing migration artifacts and the unrelated CORS edit
remain preserved. No migration was deployed to the user's database.
