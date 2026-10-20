# C4 - Access administration evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

- **Date:** 2026-10-19
- **Scope:** C4 of the [result-handling checklist](../../archive/plans/result-handling-refactor-plan.md).
- **Authority:** DEC-074, [capability authorization](../../integration/access/property-authorization.md), and the approved
  [C0 classification and compatibility record](result-handling-c0-baseline.md).

## Implemented boundaries

- Appropriate `IAccessService` reads/writes now return `Result`/`Result<T>`. Access payloads use
  `UserAccessDto`, `RoleAccessDto`, and `AccessUserSummaryDto` in Application/Access. Semantic
  Property access/assignments, scopes, predicates, revisions, and audit snapshots remain meaningful
  internal values.
- Web owns Access Request/Response records and maps successful payloads with the existing AutoMapper
  registration. Assignment mapping reuses the account profile. Null root/nested collections remain
  malformed inputs for validation. All 13 Access operations preserve their successful contracts;
  create-role success remains 200.
- `AccessErrors`, `AccessInputRules`, and `AccessPolicy` provide explicit module classifications.
  Authorization remains before input validation. Shape failures have no denial metadata; security
  and business-state guards supply their specific reasons at the rejecting decision.
- The existing Access mutation coordinator inspects authorization and callback outcomes before its
  final SaveChanges/commit. Rejections roll back/dispose and clear tracking before one required
  independent denial. Intermediate Identity/EF saves roll back with the transaction.
- Serializable isolation, ordered locks, three attempts, revision/security-stamp invalidation, and
  explicit success-audit snapshots remain. Serialization/deadlock/raw EF concurrency exhaustion
  returns concurrency without a business denial. Unknown provider failures and audit faults propagate.
- `RoleOutcomeTranslator` distinguishes Identity duplicate/concurrency/invariant codes from safe
  invalid-name errors. PostgreSQL 23505 becomes a role duplicate only for `RoleNameIndex` during
  role creation; unknown constraints propagate.
- `UpdateScopedRoleAsync` owns the former endpoint role/path relationship rejection, preserving
  visible-role resolution before authoritative write-capability authorization. The inferred-scope
  update port remains for existing internal callers; no endpoint or permission was added.
- Added `access.duplicate_role` and `access.concurrency_conflict`. Existing reason-code filtering
  accepts historical and new values; no reason-code-options endpoint/catalog was introduced.
- Removed `PropertyAccessCompatibility`, `UserAccountAccessCompatibility`, and
  `LegacyAccessPaginationExtensions`. Existing hierarchy/account consumers inspect Access outcomes.
  Audit readers and the legacy authorization behavior retain small explicit read bridges until C5.
- No package, database model, migration, persisted audit schema, masking rule, or authorization scope changed.

## Classification and audit acceptance

`AccessOutcomeContractTests` runs 22 rejection scenarios twice: direct port and HTTP (44 PostgreSQL
cases). Every case checks the semantic/public classification, unchanged persisted revisions and
role count, and exactly one minimized denial or no denial for malformed input. Direct-port cases
also verify no transaction, an empty tracker, and zero writes on a subsequent save.

| Guard | HTTP / code | Denial |
| --- | --- | --- |
| Malformed role name/capabilities/grants/assignments | 400 / validation_failed | None |
| Missing capability / global scope | 403 / forbidden | missing_capability / global_property_scope_required |
| Self assignment / acting delegate's role access change | 403 / forbidden | self_assignment |
| Protected target / known grant beyond actor | 403 / forbidden | protected_owner / grant_beyond_actor |
| Unknown key / Owner-only operational key | 400 / validation_failed | unknown_capability / protected_owner |
| Invalid role/Property relationship / loss of readable membership | 400 / validation_failed | invalid_assignment |
| Invalid protected Owner role state | 409 / lifecycle_conflict | protected_owner |
| Duplicate Property-role name | 409 / duplicate_resource | duplicate_role |
| Explicit stale user/role revision | 409 / concurrency_conflict | concurrency_conflict |
| Hidden Property / wrong role path | 404 / resource_not_found | target_not_found |

Reason suffixes above belong to the existing `access.` namespace. Reason metadata is withheld from
HTTP errors. New duplicate/concurrency reasons are queried through the existing Audit HTTP filter.

The last-active-Owner boundary is tested directly by `AccessOutcomeTests`, including its Lifecycle
classification and exact reason. The existing PostgreSQL concurrent-Owner-demotion test also passes.
An isolated last-Owner Access HTTP rejection is not claimed: with unchanged authority, a target
cannot edit itself and a separate authorized Owner actor retains an active Owner. The implementation
preserves the guard without inventing authority to make that otherwise unreachable setup possible.

Additional evidence:

| Requirement | Tests |
| --- | --- |
| Malformed null/duplicate collections remain distinct from capability semantics | 12 Application policy/input cases; three Web assignment/response mapping cases |
| Safe provider translation | Six `RoleOutcomeTranslatorTests` cases, including unknown descriptions and invalid names |
| Rollback after a real role save | `IntermediateRoleSaveShouldRollbackOnFailureAndRespectTheExistingRetryPolicy`: serialization exhaustion, raw EF concurrency exhaustion, third-attempt success, unknown-constraint propagation |
| Concurrent named uniqueness constraint | `RealRoleNameConstraintRaceShouldReturnOneDuplicateAndOneSuccessWithOneDenial`: real PostgreSQL RoleNameIndex violation, one role, one success audit, one duplicate denial |
| Required denial persistence faults escape retry handling | `RequiredDenialFailureShouldPropagateEvenWhenItLooksRetryable`: original exception, one attempt, rolled-back state, no denial falsely reported as stored |
| Delegation, isolation, invalidation, and audit safety | Existing capability, delegation, property scope, account/access race, protected configuration, success-audit rollback, Audit read/filter, and session tests pass |

The named-constraint race removes Identity's duplicate precheck in its isolated test scopes to force
the real database constraint path; production validators and constraints remain unchanged.
Early focused runs exposed a missing null-grants guard and obsolete legacy-exception assertions.
These were corrected before final verification. Custom Production test hosts supply an explicit
localhost CORS origin; no application CORS rule was weakened.

## Final verification

```powershell
dotnet build BHMS_Backend.slnx -c Release
dotnet test tests/<project> -c Release --no-build `
  --logger 'trx;LogFileName=<suite>.trx' `
  --results-directory artifacts/test-results/result-handling-c4
```

Release build: **zero warnings and zero errors**. All six suites ran sequentially:

| Project | Passed | Boundary |
| --- | ---: | --- |
| Domain.UnitTests | 28 | Infrastructure-free |
| Application.UnitTests | 275 | Infrastructure-free |
| Infrastructure.UnitTests | 51 | Infrastructure-free |
| Web.FunctionalTests | 59 | In-process HTTP/mapping/OpenAPI |
| Application.FunctionalTests | 209 | Real PostgreSQL via Aspire/Docker |
| Infrastructure.IntegrationTests | 13 | Real PostgreSQL adapters/migrations |
| **Total** | **635** | **413 infrastructure-free + 222 PostgreSQL** |

The two explicit Audit scale benchmarks were not selected. No performance, live frontend,
deployment, or external-license acceptance is claimed. Existing migration tests passed;
no database model change or pending-model/deployment command is claimed.

```powershell
./scripts/capture-result-contract-baseline.ps1 -OutputPath artifacts/contract-baselines/c4-openapi.json
```

The capture contains **35 paths, 46 operations, and 52 schemas**, byte-for-byte identical to C0:

```text
SHA256 7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB
```

The in-process C0 OpenAPI snapshot also passes. Scoped whitespace formatting and `git diff --check`
pass. Logs, TRX files, and regenerated capture remain under ignored `artifacts/`.
No generated artifact, secret, migration, or model snapshot was added to the change.

## Remaining checkpoint

C5 remains pending: Audit read outcomes/DTOs/responses, typed authorization/validation behaviors,
compatibility removal, and final architecture enforcement. Existing staged C0-C3 work was
preserved. C4 changes remain unstaged and uncommitted.
