# C5 - Audit reads and final enforcement evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

- **Date:** 2026-10-19
- **Scope:** C5 and the consolidated completion gate of the
  [result-handling checklist](../../archive/plans/result-handling-refactor-plan.md).
- **Authority:** DEC-074, [Audit read contract](../../integration/audit/audit-read-api-contract.md),
  [visibility policy](../../architecture/audit-visibility-policy.md), and the approved
  [C0 compatibility record](result-handling-c0-baseline.md).

## Implemented boundaries

- All four Audit queries return shared Results. Summary, detail, change, actor, and filter-option
  outputs use module DTOs. Web owns search inputs, responses, nested actor/role/change/option values,
  and the cursor-page response carrier.
- Existing AutoMapper registration discovers the Application Audit metadata profile and Web
  Audit profile. Provider projection consumers use the renamed DTOs. Masking remains explicit
  in Application before mapping a safe detail to Web; no stored detail maps directly to a response.
- `AuditReadSession` returns typed reader authorization, normalization, and revision-check outcomes.
  `IAuditCursorCodec.Unprotect` returns a cursor or the existing safe cursor field failure.
  Recognized protection/JSON/format errors become validation; unexpected faults propagate.
- Cursor purpose/protection key, serialized state, reader/revision/filter/limit/position binding,
  timestamp precision, effective-date defaults, keyset ordering, and no-total semantics remain.
  Invalid protected state, including null filters, rejects with cursor validation.
- Cursor-only continuation still authorizes its protected Property before SQL reads. A revision
  change during a read withholds the materialized page. SQL scope, historical search, static metadata,
  historical masking, actor-access redaction, cache headers, and missing/hidden behavior remain.
- The final pipeline is Logging -> typed Authorization -> typed Validation -> Handler. Authorization
  preserves capability/Property/global boundaries and owns pre-handler mutation denials exactly once.
  Validation preserves field casing and distinct messages without denied audit. All behaviors forward
  cancellation. Returned failures are Rejected; exceptions are Failed; caller cancellation is Canceled.
- Removed `ResultCompatibilityBehaviour`, old `Common.Models.Result`, `IdentityResultExtensions`,
  custom business-failure exception classes, and obsolete exception-based consumers/tests.
  C4's temporary adapters/read bridges are gone. The account/access race test now inspects both
  concurrent Results instead of retaining an obsolete exception catch.
- Web maps business errors from Results. The central handler still protects unexpected failures
  and framework authentication; bearer challenge/forbid and status-code handling remain.
  Framework-owned Identity token contracts were not replaced.
- Updated the contributor guide, API/audit/mapping guidance, testing index, README, and plan.
  The guide includes the complete Building lifecycle flow, failure/audit matrix, transport rules,
  retry distinctions, and Audit read/masking sequence.
- No endpoint, permission, package, database model, migration, persisted audit payload, or cursor-format
  change was introduced.

## Focused acceptance evidence

| Requirement | Evidence |
| --- | --- |
| Typed pipeline and authorization before validation | `ResultPipelineTests` asserts exactly three registered behaviors, handler short-circuiting, one denial, field failure without a second denial, anonymous rejection, and audit-fault propagation |
| Existing authorization boundaries | Updated `AuthorizationBehaviourTests` assert typed missing-capability/anonymous/hidden outcomes, Property context, mixed global/local scope, and minimized single denial |
| Validation/cancellation | `ValidationBehaviourTests` checks exact case-sensitive field grouping, deduplicated messages, no handler call on failure, original token forwarding, and cancellation propagation |
| Invalid cursors and defaults | Existing Audit normalization/crypto tests retain effective dates, full-history behavior, protected round trips, tampering/wrong-key rejection, and reader/revision/purpose/filter/limit mismatches; four structural cases cover version, null filters, empty position, and missing event timestamp |
| Scoped reads and revision races | Five `AuditOutcomeTests` cover invalid continuation before store access, no scope before decoding, revision changes after materialization, cursor-only Property authorization, and unexpected-store failure propagation |
| Masking survives transport mapping | `AuditContractTests` maps an actually projected unknown historical event and verifies hidden actor/reference/reason/change values stay hidden; cursor pages preserve null dates, continuation, and no totals |
| Exact input contract | Web search mapping preserves malformed values and existing PascalCase Audit validator keys; the lower-case cursor key remains unchanged |
| Read rejections never write denials | PostgreSQL `ReadRejectionsAndMetadataShouldNeverAppendDeniedEvents` verifies forbidden, invalid-cursor, missing-detail, and successful metadata queries leave the audit table unchanged |
| Architecture enforcement | Four `ResultArchitectureTests` cover every Application request outcome, absent legacy types, Web-owned business request models, and recursively Web-owned successful endpoint metadata; framework Identity endpoints are explicitly retained |
| Existing behavior across modules | All Property/hierarchy, Users/Identity, Access correction/race/rollback, Audit scope/masking/history/cursor/filter/metadata, invalidation, HTTP, and provider tests pass |

The architecture checks inspect declarations and endpoint metadata; actual HTTP, masking, and provider
tests remain necessary. They are not presented as a proof that arbitrary future endpoint code cannot
misrepresent its metadata.

Obsolete bridge, legacy-response, and custom validation-exception tests were removed with their
implementations. New typed tests target the final mechanism. An initial new Web test assumed
camel-case Audit query keys; source inspection confirmed the established PascalCase keys, and the
test was corrected without changing production validation casing. No failing assertion was weakened
to change an approved contract.

## Final consolidated verification

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/<project> -c Release --no-build --no-restore `
  --logger 'trx;LogFileName=<suite>.trx' `
  --results-directory artifacts/test-results/result-handling-c5
```

Release build: **zero warnings and zero errors**. The six suites ran sequentially after the final
source build:

| Project | Passed | Boundary |
| --- | ---: | --- |
| Domain.UnitTests | 28 | Infrastructure-free |
| Application.UnitTests | 271 | Infrastructure-free |
| Infrastructure.UnitTests | 51 | Infrastructure-free |
| Web.FunctionalTests | 66 | In-process HTTP/mapping/OpenAPI/architecture |
| Application.FunctionalTests | 210 | Real PostgreSQL via Aspire/Docker |
| Infrastructure.IntegrationTests | 13 | Real PostgreSQL adapters/migrations |
| **Total** | **639** | **416 infrastructure-free + 223 PostgreSQL** |

The two explicit Audit scale benchmarks were not selected. No performance/scale improvement,
live frontend, deployment, or external-license acceptance is claimed. Existing migration tests
passed; no EF pending-model or deployment command was run.

```powershell
./scripts/capture-result-contract-baseline.ps1 -OutputPath artifacts/contract-baselines/c5-openapi.json
```

Capture: **35 paths, 46 operations, 52 schemas**, byte-for-byte identical to C0:

```text
SHA256 7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB
```

The C0 in-process OpenAPI comparison also passes, including the historical nested Audit schema
identifiers. A source scan finds no remaining production legacy Result/conversion/exception-bridge
consumer. Scoped whitespace formatting and `git diff --check` pass. Logs, TRX, temporary scripts,
and regenerated JSON remain ignored under `artifacts/`.

## Completion boundary

C0-C5 and the plan's consolidated verification gate are complete. Historical evidence remains
unchanged; C4's known last-Owner reachability limitation remains documented in its evidence.
No unrelated configuration, migration, package, generated output, or secret file was added.

Existing staged work and prior C4 edits were preserved. C5 changes remain unstaged and uncommitted.
No further implementation checkpoint remains in this plan.
