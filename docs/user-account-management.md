# User account management APIs

Handlers return `Result<UserAccountDto>`; self-password changes return `Result`.
Web owns Request/Response models. The account runner checks failures before commit,
rolls back intermediate saves, and records explicit denial reasons. See [result handling](result-handling.md).

Implemented slice: 2026-10-07. Business authority is [MG-06](../../BHMS_Specifications/01-domain/user-permission-audit-specification.md)
and DEC-074. The approved user-management plan adds Owner profile editing and authenticated
self-password changes to the specification's account lifecycle and credential separation requirements.

## Architecture and validation (2026-10-08 refactor)

Account commands and queries use individual Application handlers under `Application/Users`.
Handlers own account policy, expected-revision checks, lifecycle decisions, onboarding orchestration,
transaction retries, and minimized audit. The existing FluentValidation pipeline validates input
before handlers; normalization trims accepted profile/reason values separately and never trims passwords.

`IIdentityService` exposes primitive Identity operations only: inactive identity creation, password
reset/change, security-stamp invalidation, and username lookup. `IUserAccountStore` is a narrow
Application port for snapshots, ordered locks, revision-protected updates, and tracker reset.
Both Infrastructure adapters share the scoped `ApplicationDbContext` used by `IApplicationDbContext`.
No Identity entity or provider-specific exception is exposed to Application. Readable membership
queries are shared with contextual scope resolution and deliberately ignore account activation when
checking reactivation eligibility.

Pure malformed input returns `400 validation_failed` with field errors, without account writes or
a denied event. Authorization is evaluated before input validation by the existing pipeline; denied
security/business commands still require minimized audit. Credential strength/current-password
verification remains authoritative in Identity. Denied reasons distinguish `identity.credential_rejected`,
`identity.duplicate_login`, `identity.concurrency_conflict`, and `identity.identity_rejected` from
existing missing-capability, self-assignment, last-Owner, target-not-found, and invalid-assignment reasons.
Serialization/deadlock retries clear tracking and rerun the whole transaction up to three times.
Exhausted retries preserve the infrastructure failure; neither exhausted retries nor unexpected
infrastructure failures generate misleading denied events.

## Public contracts

Existing login/refresh/logout/current-user and access-administration routes remain available.
The following seven operations extend the current surface from 35 to 42 operations.

| Method/path | Request | Success |
| --- | --- | --- |
| POST /api/v1/users | profile {loginIdentifier, displayName}, credentials {initialPassword}, access {isGlobalOwner, assignments}, reason | 201 account document; Location points to detail |
| GET /api/v1/users/{userId} | None | 200 account document |
| PUT /api/v1/users/{userId} | accessVersion, displayName, reason | 200 account document |
| POST /api/v1/users/{userId}/deactivate | accessVersion, reason | 200 account document |
| POST /api/v1/users/{userId}/reactivate | accessVersion, reason | 200 account document |
| POST /api/v1/users/{userId}/reset-password | accessVersion, newPassword, reason | 200 account document |
| POST /api/Users/change-password | accessVersion, currentPassword, newPassword | 204; log in again |

Assignments retain the existing {propertyId, roleId, extraCapabilities} shape. Account documents
return id, loginIdentifier, displayName, isActive, isGlobalOwner, accessVersion, assignments,
createdAtUtc, createdByUserId, lastModifiedAtUtc and lastModifiedByUserId. Nullable metadata indicates
unknown historical values or a system actor. No credential state, secret, hash, stamp or reset token
is exposed. Read current OpenAPI at `/openapi/v1.json` for schemas and endpoint security metadata.

Global account operations require an active protected Owner with global `access.users.manage`.
Property delegates cannot create/edit/reset/deactivate/reactivate global accounts. Existing delegated
Property membership/role/grant administration remains governed by DEC-074.

Creation trims and validates the email login identifier and sets Identity username/email together.
Identity normalization and the existing unique `UserNameIndex` enforce identifier uniqueness,
including concurrent case/whitespace variants. The identifier is immutable after creation.
Display names are trimmed, nonblank, at most 200 characters and contain no control characters.
Administrative reasons use the existing nonblank, 500-character/no-control-character convention.
Password strength uses the configured Identity validators; password values are never trimmed.

Owner creation has no operational assignments. Staff creation requires at least one valid readable
assignment; each membership must have an active assignable role with effective `property.read`.
New assignments require active Properties. Unknown/Owner-only grants, duplicate assignments,
inactive roles and roles owned by another Property are rejected by the existing access rules.
The account starts inactive inside the transaction and becomes active only after complete valid
access is persisted. This intermediate state is never committed or returned to callers.

## Lifecycle, concurrency and credentials

Account writes run in Serializable transactions with ordered user/role locks, authoritative access
checks and up to three retries for PostgreSQL serialization/deadlock failures. Expected GUID revisions
are opaque equality values, shared with existing access mutations. Stale revisions return
`409 concurrency_conflict`; clients reload rather than automatically replaying stale writes.

Profile edits rotate accessVersion without revoking sessions. Account status, password and existing
access changes rotate accessVersion and the Identity security stamp. The existing middleware and
refresh endpoint reject old access/refresh tokens on subsequent requests. Creation and modification
metadata uses server UTC time and actor identity; existing access mutations also update modification metadata.

Users cannot deactivate/reactivate themselves. Last-active-Owner protection remains authoritative
under concurrent account/access mutations. Reactivation checks valid readable memberships independently
of the currently inactive account. A repeated status request with a current revision returns the
unchanged document without another success event; stale revisions conflict even for no-ops.
Accounts and their assignment/audit history are retained; no DELETE or public registration is added.

Owner password reset requires another target account and never reactivates an inactive account.
Reset tokens exist only inside the server adapter. Self-password change derives the target from the
authenticated actor and validates the current password. Successful reset/change revokes all previous
sessions, with no automatic token replacement or forced-change state. Credential endpoints use the
existing Identity rate limiter. Email invitation/recovery, MFA/SSO, self-profile editing and audit-history
viewing are outside this slice.

Stable errors follow [api-error-contract.md](api-error-contract.md): `400 validation_failed` (including
wrong current password and password policy), `401 authentication_required`, `403 forbidden`,
`404 resource_not_found`, and `409 duplicate_resource`, `lifecycle_conflict` or `concurrency_conflict`.
Identity/provider details and submitted credential values are not returned in failures.

## Audit and migration

New minimized actions are `identity.user.create`, `identity.user.profile.update`,
`identity.user.password.reset` and `identity.user.password.change`; lifecycle keeps
`identity.user.status.set`. Onboarding records access identifiers/known grants and a server-derived
workflow reference. Profile audit identifies the changed field without copying personal values.
Credential audit contains the action/actor/opaque target/outcome only, with the administrative reason
on successful Owner resets. No password, hash, reset token or security stamp is audited.

Required success audit shares the account transaction, including Identity store saves. Denied
sensitive business/security mutations roll back and dispose their transaction first and append minimized denied events through the existing independent
audit context. Raw requests, credential/profile values and exceptions do not enter logs or traces.

Forward migration `20261007125152_UserAccountProfile` adds display name and nullable UTC/actor metadata.
Backfill follows username → email → GUID. The storage column permits 256 characters to preserve existing
Identity labels, while new profile input is limited to 200. Historical dates/actors remain null;
credentials, access revisions, account status and existing audit data are untouched by this migration.
Apply production migrations through the reviewed deployment SQL/bundle workflow in
[database-migrations.md](database-migrations.md), never by a maintenance reset.

## Requirement and verification mapping

| Requirement | Coverage |
| --- | --- |
| REQ-USER-001; BR-USER-001–003; WF-USER-001 | HTTP Owner creation, normalized duplicate race, staff role/grant onboarding and invalid-input rollback |
| REQ-USER-002–005; BR-USER-004–007 | Status endpoints, stale/no-op revision semantics, protected Owner and readable-reactivation tests |
| REQ-USER-006; REQ-PRIVACY-006; BR-AUDIT-006 | Separate credential contracts, password change/reset, token invalidation, minimized audit and structured-log/trace tests |
| REQ-PERM-002, 011–012; BR-PERM-014 | Global/delegated boundary, account/access revision races and all-mutation audit rollback tests |
| REQ-AUDIT-001–004, 008 | Required success/denied events, minimized metadata, unchanged append-only enforcement |
| UserAccount minimum metadata | Forward migration, long legacy labels, unknown historical metadata and credential/access/audit preservation |

Tests live in `UserAccountValidationTests`, `UserAccountHandlerTests`, `RequestLoggerTests`, `UserAccountTests` and
`UserAccountMigrationTests`, alongside the existing Identity/DEC-074 regression suites.
Run the Release build, sequential six suites and EF migration checks from [testing-strategy.md](testing-strategy.md).
PostgreSQL tests use isolated Aspire databases; this is not evidence of deployment to the user's database.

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
