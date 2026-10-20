# Result refactor C0 — baseline and compatibility record

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | Historical record; not re-executed |

> Historical snapshot. Use `/openapi/v1.json` for the current schema.
> The capture commands below are archival.

- **Captured:** 2026-10-17 (Asia/Saigon).
- **Source revision:** `30bb8f5dacd270b33876e4d2f55440c8592606fa`.
- **Checkpoint:** C0 baseline collection complete; PostgreSQL execution is environment-blocked.
- **Runtime status:** Existing exception-driven behavior remains implemented. C1–C5 outcomes and the corrections below are not implemented by C0.
- **Starting working tree:** Modified `README.md` and untracked `docs/archive/plans/result-handling-refactor-plan.md`, both from the agreed planning work; preserved.
- **Authority:** [Implementation checklist](../../archive/plans/result-handling-refactor-plan.md), [coding standard](../../development/coding-standard.md), and [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration).

## 1. Captured artifacts and evidence limits

[The OpenAPI snapshot](contracts/result-handling-c0-openapi.json) contains **46 operations, 35 paths, and 52 transitively referenced schemas**. It captures all `/api/v1/` routes: Properties 6, Buildings 6, Floors 6, accounts 6, Access 13, Audit 4, and authentication/current-user/self-password 5. Authentication routes are compatibility controls; framework bearer/token contracts remain framework-owned.

SHA-256: `7A2D37086D617C0AE03937242784661F11CA363F6C08FD422AC8560545DCBAFB`.

Capture uses the existing `ProblemDetailsWebApiFactory` in Production with its existing test configuration. It fetches `/openapi/v1.json` through TestServer without a database, selects `/api/v1/` paths and reachable schemas, retains security metadata, and sorts object keys. Arrays, fields, schema identifiers, types, nullability, defaults, descriptions, and advertised statuses are retained. Test-only routes, host URLs, and unrelated schemas are excluded.

Reproduce into an ignored artifact, leaving the historical C0 snapshot intact:

```powershell
./scripts/capture-result-contract-baseline.ps1
Get-FileHash artifacts/contract-baselines/current-openapi.json -Algorithm SHA256
```

The script creates a disposable capture helper under ignored `artifacts/`; it adds no project to the solution and changes no production configuration. Two captures of unchanged source produced the hash above. Reuse it after each checkpoint for a structural comparison against this snapshot; do not overwrite the historical baseline to make a difference disappear.

**Limits:** OpenAPI metadata proves the declared HTTP schema, not executed business behavior. Source-derived status/audit observations below are explicitly separate from HTTP probe tests and PostgreSQL evidence. The snapshot exposes existing documentation gaps: Properties/hierarchy declare description-only 400/401/403 and omit some runtime 404/409 responses; login/refresh do not advertise all authentication/rate-limit responses. These omissions do not remove the runtime Problem Details contract. C0 does not change them.

## 2. Current inputs, outputs, and HTTP behavior

The complete operation inventory and schema/name mapping are in sections 7–8. Preserve OpenAPI parameter spelling, request field names, required/nullability declarations, numeric representation, and operation identifiers from the snapshot. Source routes retain `:guid` constraints although OpenAPI paths omit that notation.

| Contract | Current source behavior to preserve |
| --- | --- |
| Property create | 201 with `CreatePropertyResult`; Location `/api/v1/properties/{id:D}` |
| Building create | 201 with `BuildingDto`; Location `/api/v1/properties/{propertyId:D}/buildings/{id:D}` |
| Floor create | 201 with `FloorDto`; Location `/api/v1/properties/{propertyId:D}/buildings/{buildingId:D}/floors/{id:D}` |
| Account create | 201 with `UserAccountDocument`; Location `/api/v1/users/{id:D}` |
| Property-role create | **200** with `RoleAccessDocument`; no create Location header |
| Own password change | 204 with no response payload |
| Logout | 200 with no response payload; retain body binding |
| Other business reads/updates/lifecycle | 200 with the existing object, array, or page payload |
| Audit responses | `Cache-Control: private, no-store`; detail is masked for the current reader |
| Login/refresh | Preserve SignInManager-written bearer response and refresh challenge/sign-in behavior; do not derive their runtime body from incomplete OpenAPI declarations |
| Errors | `application/problem+json`; stable `type`, `title`, `status`, `code`, `traceId`; optional field `errors`, safe `currentVersion`, and controlled `detail` |

### Runtime failure profiles

All profiles retain generic safe `500 unexpected_error` for unexpected exceptions. Status sets below describe source paths, not successful execution of every endpoint in this C0 run.

| Profile / operation group | Expected failures and owning verification boundary |
| --- | --- |
| Properties list | 400 validation, 401 authentication, 403 capability; `Application.FunctionalTests/Properties`, plus shared Web Problem Details probes |
| Properties detail | List profile plus 404 missing/hidden resource; same boundary |
| Property create/update/lifecycle | 400/401/403 and 409 duplicate/lifecycle/concurrency where applicable; update/lifecycle also 404; same boundary |
| Building/Floor lists/details | 400/401/403/404, including missing/hidden parents; hierarchy functional/OpenAPI tests |
| Building/Floor mutations | List/detail profile plus 409 duplicate/lifecycle/concurrency; hierarchy functional, rollback, and concurrency tests |
| Account detail | 400/401/403/404; account functional tests |
| Account mutations | 400/401/403/404/409 as applicable; reset-password also 429; account functional, Identity and Application handler tests |
| Access reads and mutations | Current semantic 400/401/403/404/409 as applicable; reads do not manufacture mutation denials; capability/delegation/Access-audit functional tests |
| Audit reads | 400 validation/cursor, 401 authentication, 403 unavailable/currently changed access, 404 inaccessible Property/event; Audit Application unit, Web route, Application functional, and adapter integration tests |
| Authentication/current user | Login/refresh: binding 400, authentication 401, limiter 429; current user/logout: binding/authentication paths as applicable; Identity functional and Web security tests |
| Own password | 400 field/Identity rejection, 401 invalid actor, 409 revision, 429 limiter; account/credential functional tests |

### Validation and pagination compatibility

- Properties/hierarchy validators retain their existing PascalCase member keys, including `Code`, `Name`, `Version`, `Reason`, `Page`, and `PageSize`; do not silently camel-case their Problem Details field keys.
- Accounts use explicit keys including `profile`, `credentials`, `access`, `reason`, `displayName`, `profile.loginIdentifier`, `credentials.initialPassword`, `access.assignments`, `currentPassword`, and `newPassword`. Preserve exact validator/Identity keys rather than reconstructing them from renamed DTO members.
- Access's endpoint/service guards use `assignments`, `extraCapabilities`, `isGlobalOwner`, `propertyId`, `roleId`, `capabilities`, `name`, `search`, `page`, and `pageSize`. C4 changes *when* pure shape errors are validated, not these keys.
- Audit query names are currently advertised as `PropertyId`, `ActorId`, `FromUtc`, `Limit`, `Cursor`, and the other names in section 7. Invalid protected cursors use the field key `cursor`. Preserve existing accepted binding behavior.
- Numbered pages retain `items`, `totalCount`, `page`, `pageSize`, defaults 1/20 and maximum 100; apply scope/filters before count/page, deterministic unique ordering, overflow rejection, and empty beyond-last pages.
- Audit pages retain `items`, `hasMore`, `nextCursor`, `effectiveFromUtc`, `effectiveToUtc`; events default 50/max 100 and actors default 20/max 50. Preserve protected filters/reader/revision/purpose, effective date semantics, `limit + 1`, and no totals.

## 3. Application and adapter boundaries

### Handler inventory (25 handlers)

Each listed request currently returns the payload directly and uses the existing semantic exception path. C2–C5 will wrap successful payloads in the shared outcome; the names in section 8 determine future DTO/transport mapping.

| Requests | Current handler result | Migration |
| --- | --- | --- |
| `CreatePropertyCommand`, `UpdatePropertyCommand`, `GetPropertyQuery` | `CreatePropertyResult` | C2 |
| `SetPropertyStatusCommand` | `PropertyStatusResult` | C2 |
| `GetPropertiesQuery` | `PagedResult<PropertyListItem>` | C2 |
| `CreateBuildingCommand`, `UpdateBuildingCommand`, `SetBuildingStatusCommand`, `GetBuildingQuery` | `BuildingDto` | C2 |
| `GetBuildingsQuery` | `PagedResult<BuildingDto>` | C2 |
| `CreateFloorCommand`, `UpdateFloorCommand`, `SetFloorStatusCommand`, `GetFloorQuery` | `FloorDto` | C2 |
| `GetFloorsQuery` | `PagedResult<FloorDto>` | C2 |
| `CreateUserAccountCommand`, `UpdateUserAccountCommand`, `SetUserAccountStatusCommand`, `ResetUserPasswordCommand`, `GetUserAccountQuery` | `UserAccountDocument` | C3 |
| `ChangeOwnPasswordCommand` | No response (`IRequest`; handler returns `Task`) | C3 |
| `GetAuditEventsQuery` | `AuditPage<AuditSummary>` | C5 |
| `GetAuditActorsQuery` | `AuditPage<AuditActorItem>` | C5 |
| `GetAuditDetailQuery` | `AuditDetail` | C5 |
| `GetAuditFilterOptionsQuery` | `AuditFilterOptions` | C5 |

### Port inventory

All asynchronous entries below return `Task` or `Task<T>`; listed shapes are the task payload. Keep predicates and internal facts meaningful rather than wrapping them merely for naming consistency.

| Port / methods | Current return | Owning consumers / migration rule |
| --- | --- | --- |
| `IAccessService.GetUserAccessAsync`, `SetUserAccessAsync` | `UserAccessDocument` | Access Web and account composition; C3/C4 outcomes |
| `GetPropertyAccessAsync`, `GetMemberAccessAsync`, `SetMemberAccessAsync` | `PropertyAccess` | Authorization, Audit reader, hierarchy, Access Web; retain semantic internal access state and map to Web response |
| `CreatePropertyRoleAsync`, `UpdateRoleAsync` | `RoleAccessDocument` | Access Web; C4 outcomes |
| `GetRolesAsync` | `IReadOnlyCollection<RoleAccessDocument>` | Access Web, role-boundary checks and fixtures; C4 |
| `GetUsersAsync` | `PagedResult<AccessUserItem>` | Global Users and Property-members directories; C4 |
| `InitializeUserAccessAsync`, `ResetDevelopmentAccessAsync` | No payload | Caller-owned account transaction / Development maintenance coordinator; migrate expected rejections without adding independent commits |
| `GetPropertyScopeAsync` | `PropertyScope` | Scoped queries and authorization; retain deny-by-default empty scope semantics |
| `GetAccessVersionAsync` | `Guid` | Current-reader/session/version facts; retain internal meaning |
| `GetCapabilitiesAsync` | `IReadOnlySet<string>` | Capability facts; retain internal meaning |
| `GetAccessSnapshotAsync` | `AuditActorSnapshot` | Authoritative authorization/audit snapshot; retain internal meaning |
| `HasProtectedOwnerAssignmentAsync`, `HasReadableMembershipAsync`, `HasGlobalPropertyAccessAsync`, `HasCapabilityAsync` | `bool` | Application policy/authorization predicates |
| `CountActiveOwnersAsync` | `int` | Protected last-Owner policy |
| `IIdentityService.GetUserNameAsync` | `string?` | Nullable lookup fact |
| `CreateInactiveUserAsync`, `ResetPasswordAsync`, `ChangePasswordAsync`, `InvalidateSessionsAsync` | No payload | Account workflow adapters; C3 typed expected rejection, unknown faults remain exceptions |
| `IUserAccountStore.GetAsync` | `UserAccountSnapshot?` | Nullable internal account snapshot; retain |
| `IUserAccountStore.UpdateAsync` | No payload | Revision-protected account update participating in caller transaction; C3 |
| `IUserAccountStore.LockAsync` / `ClearTracking` | No payload / synchronous `void` | Ordered lock/reset mechanics; retain |
| `IAuditReadStore.ReadEventsAsync` | `IReadOnlyList<AuditSummary>` | Materialized scoped rows for query projection/paging |
| `ReadActorsAsync` | `IReadOnlyList<AuditActorItem>` | Materialized scoped directory rows |
| `ReadDetailAsync` | `AuditStoredDetail?` | Internal nullable unmasked storage document; never transport |
| `IAuditCursorCodec.Protect` / `Unprotect` | `string` / `AuditCursor` (synchronous) | C5 retains protection, translates narrowly recognized invalid-token cases |
| `IAuditService.StageSucceeded` / `WriteDeniedAsync` | `void` / no payload | Application validation plus independent writer paths; audit failures remain exceptional |
| `IAuditEventWriter.StageSucceeded` / `WriteDeniedAsync` | `void` / no payload | Validated events only; no business policy or HTTP mapping |
| `IApplicationDbContext.BeginSerializableTransactionAsync` / `SaveChangesAsync` | `IApplicationTransaction` / `int` | Existing EF/persistence mechanics; preserve |
| `IApplicationTransaction.CommitAsync` / `RollbackAsync` | No payload | Preserve transaction lifecycle and disposal semantics |
| `IDatabaseExceptionClassifier` methods | `bool` | Named-constraint, deadlock, and serialization classification; preserve unknown-error propagation |

`IApplicationDbContext` also exposes Property/Building/Floor DbSets and original-version setters. These are persistence mechanics, not transport or Result contracts.

### Legacy exception and Result consumers

| Current mechanism | Consumers / transition constraint |
| --- | --- |
| `ValidationException` (including `IdentityValidationException`) | Validation behavior, pagination helper, Access guards/endpoint Required checks, account Identity handling, Web mapping, logging, coordinators, tests |
| `ForbiddenAccessException`, `UnauthorizedAccessException`, `NotFoundException` | Authorization behavior, scoped handlers/adapters, Audit session/detail, Web mapping, logging; mutation denials have separate ownership |
| `ConflictException` with `ConflictKind` | Duplicate/lifecycle/concurrency handlers, coordinators, Web taxonomy, logging, fixtures |
| `UserAccountRejection` | Account-only wrapper holding semantic failure plus audit reason; runner unwraps it; replace only with explicit module error metadata in C3 |
| Domain `InvalidOperationException` | Property/Building/Floor invalid lifecycle; Property lifecycle handler catches a broad type; C2 replaces only expected transitions |
| EF/Npgsql exceptions | Classifiers/coordinators; preserve provider-specific translation and existing transaction/retry boundaries |
| `Common.Models.Result` | Identity `ToApplicationResult` helper and functional test/setup compatibility, not production handler outcomes |
| `IdentityResult` | Identity adapter and role manager; translate known provider codes without leaking framework errors |

Source owners: `Application/Common/Behaviours`, `Application/Users/Support`, `Application/Properties/Commands`, `Application/Properties/Hierarchy`, `Application/Audit`, `Infrastructure/Identity`, and `Web/Infrastructure`. Migrate test clients that deliberately rethrow semantic exceptions; they are not evidence that the production adapter returns the old Result.

### Transactions, audit, retries, and observability

| Execution owner | Current behavior and lock for migration |
| --- | --- |
| Property/hierarchy mutation handlers | Own explicit Serializable transactions, Domain mutation, success-audit staging and commit. Scoped capability/missing/state denials are written at the relevant guard/catch. Duplicate and concurrency catches generally roll back and return semantic conflicts without adding a denied event; retain per-operation audit requirements |
| Property create | Translates `UX_Properties_NormalizedCode` to duplicate; no automatic retry. It does **not** currently translate every serialization failure across the whole operation; retain unmapped unexpected-error behavior |
| Property update/status | Existing concurrency/serialization catches return concurrency and safely resolve current version or missing resource; no automatic retry |
| Building/Floor handlers | Named normalized-code constraints and existing concurrency/serialization catches; no automatic retry. State denial reasons distinguish parent inactive, active descendants, and invalid transition |
| `UserAccountMutationRunner.RunAsync` | Three full transaction attempts for serialization/deadlock; ordered actor/target locks; rollback/reset; exhausted infrastructure failure propagates with no denial. Expected business/security failures roll back and dispose before independent denied audit |
| `AccessService.ChangeAsync` | Three attempts for DbUpdateConcurrency/serialization/deadlock; clear tracking; exhaustion returns concurrency without denial. Current Forbidden/NotFound/Validation catch maps to generic missing-capability/target-not-found/invalid-assignment. Explicit stale `ConflictException` bypasses this denial catch |
| `AuthorizationBehaviour` | Pre-handler denial owner for audited requests. Capability snapshot drives decision. PropertyCollection defers capability-aware resource filtering to the handler/session; do not replace with an incorrect global-only capability check |
| `ApplicationAuditService` / `AuditEventWriter` | Validate/freeze draft; success uses business context; denied uses separate AuditDbContext. Never suppress audit validation or persistence faults |
| `AuditReadSession` / handlers | Current-reader scope before storage queries, protected continuation authorization, recheck reader revision, masking before output; no mutation audit added |
| `LoggingBehaviour` | Every normal handler return is currently Succeeded; known semantic exceptions Rejected; caller cancellation Canceled; other exceptions Failed. C1 must inspect returned outcomes |

If a callback simply changes to `Result.Failure`, the current account/Access coordinators would still execute final SaveChanges/Commit. C1–C4 must update the consumer and transaction owner together; a signature-only conversion is unsafe.

## 4. Before/after correction matrix

The target classifications are approved by the implementation plan. They are future behavior; this baseline preserves the existing implementation for comparison. Stable public status/code and persisted audit reason are separate contracts.

| Guard / source location | Current HTTP and denial | Approved target |
| --- | --- | --- |
| Access endpoint `Required` checks; role name/capability-list shape inside `ChangeAsync` | Endpoint checks can precede capability resolution; service shape validation can write `access.invalid_assignment` | Authenticate/authorize first, then pure shape validation before mutation; 400 with same field keys and **no denied event** for malformed input |
| `RequireManagementAsync`: missing management capability | 403; `access.missing_capability` | Unchanged |
| `RequireManagementAsync`: non-Owner requesting global administration | 403; generic `access.missing_capability` | 403; `access.global_property_scope_required` |
| Access self assignment or delegate role edit affecting own access | 403; generic `access.missing_capability` | 403; `access.self_assignment` |
| Member mutation of protected Owner target / disallowed protected target | 403; generic `access.missing_capability` | 403; `access.protected_owner` |
| Known effective capability beyond actor, including assigned Role | 403; generic `access.missing_capability` | 403; `access.grant_beyond_actor` |
| `ValidateCapabilities`: unknown catalog key | 400; `access.invalid_assignment` | 400; `access.unknown_capability` |
| Known Owner-only key in operational role/grants | 400; `access.invalid_assignment` | 400; `access.protected_owner` |
| Combined extra-capability eligibility guard | 400; `access.invalid_assignment` for unknown and Owner-only alike | Split decision: unknown → `access.unknown_capability`; known Owner-only → `access.protected_owner`; same public 400 |
| Invalid role/property relationship, inactive assignment, missing readable membership | 400; `access.invalid_assignment` (existing Access validation) | Preserve 400 and `access.invalid_assignment`; do not convert these business rejections into malformed-input no-audit cases |
| Access last-active-Owner removal | 400; `access.invalid_assignment` | 409 `lifecycle_conflict`; `access.last_active_owner` |
| Protected Owner disable/critical-capability removal | 400; `access.invalid_assignment` | 409 `lifecycle_conflict`; `access.protected_owner` |
| RoleManager `DuplicateRoleName` | 400 name validation; `access.invalid_assignment` | 409 `duplicate_resource`; new `access.duplicate_role` |
| PostgreSQL duplicate role race (`RoleNameIndex`) | Unique-provider fault not classified by current Access retry/denial catch; safe generic 500 | Recognized named constraint only → 409 `duplicate_resource`; new `access.duplicate_role` |
| Invalid role name / known non-duplicate Identity validation | Grouped into generic role-name 400 | Retain 400 field rejection, no duplicate classification; input syntax errors have no denial |
| Access explicit stale User/Role revision | 409 concurrency; bypasses Access denial catch; current version omitted | 409 concurrency; new `access.concurrency_conflict`; current version only after authorized resolution |
| Access optimistic-concurrency exception | Retried; exhausted path yields 409 without denial | Retain retry policy; if retries reach a stale explicit version guard, use business concurrency rejection/denial; raw exhaustion still has no denial |
| Account expected duplicate/credential/revision/security guards | Existing module HTTP codes and precise Identity/User reasons | Preserve; replace heuristic inference with explicit metadata |
| Account serialization/deadlock exhaustion | Original infrastructure exception; no denial | Preserve |
| Property/hierarchy serialization mapping | Per-handler mapping to 409 without retry where implemented | Preserve exact operation coverage; do not extend the create-Property catch in this refactor |
| Missing/hidden resources and current-reader access | Existing 404 hiding / 403 access semantics | Preserve; no additional existence disclosure |
| Denied audit failure | Propagates; business operation not performed | Preserve; do not return a normal forbidden Result pretending audit persistence succeeded |

New audit reasons are additive future producer identifiers, not a database schema change. The current `AuditFilterOptions` exposes actions/resources/outcomes/actor kinds, **not** a reason-code list. Audit queries already accept well-formed historical reason codes. Do not invent a new HTTP reason-options field or endpoint to implement the plan's metadata/search compatibility requirement.

## 5. Baseline verification — 2026-10-17

| Check | Result | Evidence boundary |
| --- | --- | --- |
| Release solution build | Passed; 0 warnings, 0 errors | Existing solution, no runtime changes |
| Domain unit | 28 passed | Pure Domain |
| Application unit | 213 passed | Handler/pipeline/policy doubles |
| Infrastructure unit | 37 passed | No external adapter/database execution |
| Web functional | 43 passed | HTTP probes/configuration/security in-process without PostgreSQL |
| OpenAPI capture | Passed twice; 46 operations / 35 paths / 52 schemas; identical hash | Existing in-process Web host, metadata only |
| Application functional | Environment-blocked; 147 setup failures, 0 passed | Aspire OneTimeSetUp failed; no business assertions executed |
| Infrastructure integration | Environment-blocked; 15 setup failures, 0 passed | Aspire setup failed; no adapter/database assertions executed |

Docker CLI was present, but `docker info` could not connect to `dockerDesktopLinuxEngine`; Aspire reported: `Container runtime 'docker' was found but appears to be unhealthy.` These are pre-refactor environment failures, not implementation regressions. No PostgreSQL acceptance is claimed. No configuration, authentication, CORS, database constraints, or infrastructure prerequisites were weakened to obtain a pass.

Commands executed, with TRX files under ignored `artifacts/test-results/result-handling-c0`:

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore -v minimal
dotnet test tests/Domain.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=domain.trx' --results-directory artifacts/test-results/result-handling-c0
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=application-unit.trx' --results-directory artifacts/test-results/result-handling-c0
dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'trx;LogFileName=infrastructure-unit.trx' --results-directory artifacts/test-results/result-handling-c0
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'trx;LogFileName=web-baseline.trx' --results-directory artifacts/test-results/result-handling-c0
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build --logger 'trx;LogFileName=application-functional.trx' --results-directory artifacts/test-results/result-handling-c0
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build --logger 'trx;LogFileName=infrastructure-integration.trx' --results-directory artifacts/test-results/result-handling-c0
./scripts/capture-result-contract-baseline.ps1
```

For the integration run, console output was redirected to `artifacts/test-results/result-handling-c0/infrastructure-integration.log`; the exit code was preserved. All failed-suite TRX results record setup errors; do not interpret the adapter's `executed` counters as successful entry into test bodies.

## 6. C0 acceptance and handoff

- [x] Starting working tree recorded and existing planning edits preserved.
- [x] All 46 operations have captured input/output/advertised errors, source failure profiles, and named verification boundaries.
- [x] All 52 reachable schemas have their fields preserved in JSON and future naming/alias ownership recorded below.
- [x] All 25 handlers, relevant ports, exception consumers, transaction/audit owners, and per-operation retry differences inventoried.
- [x] Before/after correction matrix recorded, including capability guards and additive audit reasons.
- [x] Baseline build and all six suites attempted; source/HTTP/PostgreSQL evidence distinguished.
- [x] Contributor, API, and audit transition guidance updated without claiming C1 runtime adoption.

C0 is complete as a baseline/documentation checkpoint. Its completion does not close the overall PostgreSQL acceptance gates. Once Docker is healthy, rerun the two blocked baseline suites before using them to judge C2–C5 regressions. C1 remains unstarted. No source, DTO, handler, migration, or runtime behavior was changed by this checkpoint.

## 7. Operation inventory

Generated from the captured document. `P/B/F/U/X/A/S` identify verification owners: Property, Building, Floor, User-account, Access, Audit, and Session/authentication respectively. All use Web Problem Details probes for shared errors; P/B/F/U/X/A also require their Application functional PostgreSQL boundary for business acceptance. Snapshot JSON is authoritative for parameter types/defaults/required flags, nested arrays and nullability.

| Owner | Method / path | Body schema; query parameters | Success | Advertised errors |
| --- | --- | --- | --- | --- |
| X | `GET /api/v1/access/capabilities` | none | 200 CapabilityAccessItem[] | 400, 401, 403, 404, 409 |
| A | `GET /api/v1/audit-events` | none; PropertyId, ActorId, ActorKind, Action, ResourceType, ResourceId, Outcome, ReasonCode, WorkflowReference, FromUtc, ToUtc, Limit, Cursor | 200 AuditPageOfAuditSummary | 400, 401, 403, 404 |
| A | `GET /api/v1/audit-events/{eventId}` | none | 200 AuditDetail | 400, 401, 403, 404 |
| A | `GET /api/v1/audit-events/actors` | none; PropertyId, FromUtc, ToUtc, Search, Limit, Cursor | 200 AuditPageOfAuditActorItem | 400, 401, 403, 404 |
| A | `GET /api/v1/audit-events/filter-options` | none | 200 AuditFilterOptions | 400, 401, 403, 404 |
| P | `GET /api/v1/properties` | none; search, status, page, pageSize | 200 PagedResultOfPropertyListItem | 400, 401, 403 |
| P | `POST /api/v1/properties` | CreatePropertyRequest | 201 CreatePropertyResult | 400, 401, 403 |
| P | `GET /api/v1/properties/{propertyId}` | none | 200 CreatePropertyResult | 400, 401, 403 |
| P | `PUT /api/v1/properties/{propertyId}` | UpdatePropertyRequest | 200 CreatePropertyResult | 400, 401, 403 |
| X | `GET /api/v1/properties/{propertyId}/access` | none | 200 PropertyAccess | 400, 401, 403, 404, 409 |
| B | `GET /api/v1/properties/{propertyId}/buildings` | none; search, status, page, pageSize | 200 PagedResultOfBuildingDto | 400, 401, 403 |
| B | `POST /api/v1/properties/{propertyId}/buildings` | CreateBuildingRequest | 201 BuildingDto | 400, 401, 403 |
| B | `GET /api/v1/properties/{propertyId}/buildings/{buildingId}` | none | 200 BuildingDto | 400, 401, 403 |
| B | `PUT /api/v1/properties/{propertyId}/buildings/{buildingId}` | UpdateBuildingRequest | 200 BuildingDto | 400, 401, 403 |
| B | `POST /api/v1/properties/{propertyId}/buildings/{buildingId}/deactivate` | BuildingLifecycleRequest | 200 BuildingDto | 400, 401, 403 |
| F | `GET /api/v1/properties/{propertyId}/buildings/{buildingId}/floors` | none; search, status, page, pageSize | 200 PagedResultOfFloorDto | 400, 401, 403 |
| F | `POST /api/v1/properties/{propertyId}/buildings/{buildingId}/floors` | CreateFloorRequest | 201 FloorDto | 400, 401, 403 |
| F | `GET /api/v1/properties/{propertyId}/buildings/{buildingId}/floors/{floorId}` | none | 200 FloorDto | 400, 401, 403 |
| F | `PUT /api/v1/properties/{propertyId}/buildings/{buildingId}/floors/{floorId}` | UpdateFloorRequest | 200 FloorDto | 400, 401, 403 |
| F | `POST /api/v1/properties/{propertyId}/buildings/{buildingId}/floors/{floorId}/deactivate` | FloorLifecycleRequest | 200 FloorDto | 400, 401, 403 |
| F | `POST /api/v1/properties/{propertyId}/buildings/{buildingId}/floors/{floorId}/reactivate` | FloorLifecycleRequest | 200 FloorDto | 400, 401, 403 |
| B | `POST /api/v1/properties/{propertyId}/buildings/{buildingId}/reactivate` | BuildingLifecycleRequest | 200 BuildingDto | 400, 401, 403 |
| P | `POST /api/v1/properties/{propertyId}/deactivate` | PropertyLifecycleRequest | 200 PropertyStatusResult | 400, 401, 403 |
| P | `POST /api/v1/properties/{propertyId}/reactivate` | PropertyLifecycleRequest | 200 PropertyStatusResult | 400, 401, 403 |
| X | `GET /api/v1/properties/{propertyId}/roles` | none | 200 RoleAccessDocument[] | 400, 401, 403, 404, 409 |
| X | `POST /api/v1/properties/{propertyId}/roles` | RoleCreate | 200 RoleAccessDocument | 400, 401, 403, 404, 409 |
| X | `PUT /api/v1/properties/{propertyId}/roles/{roleId}` | RoleWrite | 200 RoleAccessDocument | 400, 401, 403, 404, 409 |
| X | `GET /api/v1/properties/{propertyId}/users` | none; search, page, pageSize | 200 PagedResultOfAccessUserItem | 400, 401, 403, 404, 409 |
| X | `GET /api/v1/properties/{propertyId}/users/{userId}/access` | none | 200 PropertyAccess | 400, 401, 403, 404, 409 |
| X | `PUT /api/v1/properties/{propertyId}/users/{userId}/access` | MemberAccessWrite | 200 PropertyAccess | 400, 401, 403, 404, 409 |
| X | `GET /api/v1/roles` | none | 200 RoleAccessDocument[] | 400, 401, 403, 404, 409 |
| X | `PUT /api/v1/roles/{roleId}` | RoleWrite | 200 RoleAccessDocument | 400, 401, 403, 404, 409 |
| X | `GET /api/v1/users` | none; search, page, pageSize | 200 PagedResultOfAccessUserItem | 400, 401, 403, 404, 409 |
| U | `POST /api/v1/users` | CreateUserAccountCommand | 201 UserAccountDocument | 400, 401, 403, 404, 409 |
| U | `GET /api/v1/users/{userId}` | none | 200 UserAccountDocument | 400, 401, 403, 404, 409 |
| U | `PUT /api/v1/users/{userId}` | UpdateUserProfileRequest | 200 UserAccountDocument | 400, 401, 403, 404, 409 |
| X | `GET /api/v1/users/{userId}/access` | none | 200 UserAccessDocument | 400, 401, 403, 404, 409 |
| X | `PUT /api/v1/users/{userId}/access` | UserAccessWrite | 200 UserAccessDocument | 400, 401, 403, 404, 409 |
| U | `POST /api/v1/users/{userId}/deactivate` | UserStatusRequest | 200 UserAccountDocument | 400, 401, 403, 404, 409 |
| U | `POST /api/v1/users/{userId}/reactivate` | UserStatusRequest | 200 UserAccountDocument | 400, 401, 403, 404, 409 |
| U | `POST /api/v1/users/{userId}/reset-password` | ResetUserPasswordRequest | 200 UserAccountDocument | 400, 401, 403, 404, 409, 429 |
| S | `POST /api/v1/users/change-password` | ChangeOwnPasswordCommand | 204 no declared body | 400, 401, 403, 409, 429 |
| S | `POST /api/v1/users/login` | LoginRequest | 200 AccessTokenResponse | 400 |
| S | `POST /api/v1/users/logout` | required body; inline unconstrained schema | 200 no declared body | 400, 401, 403 |
| S | `GET /api/v1/users/me` | none | 200 CurrentUserResponse | 400, 401, 403 |
| S | `POST /api/v1/users/refresh` | RefreshRequest | 200 no declared body | 400 |

## 8. Schema and naming compatibility map

Each future Web type must retain the **captured schema identifier** in the first column. Application DTO names do not become HTTP identifiers. A Web-only `PropertyAccessAssignmentContract` can be reused for the structurally identical nested request/response value, preserving the one existing schema without conflating top-level Requests and Responses. Internal access/audit snapshot types retain semantic responsibility and map to separate Web contracts.

| Captured schema ID | Current wire fields | Future Application responsibility | Future Web type (alias to captured ID) |
| --- | --- | --- | --- |
| `AccessTokenResponse` | accessToken, expiresIn, refreshToken, tokenType | `Framework-owned; unchanged` | `AccessTokenResponse` |
| `AccessUserItem` | displayName, id, isActive, isGlobalOwner | `AccessUserSummaryDto` | `AccessUserSummaryResponse` |
| `AuditActorItem` | displayName, id, isActive | `AuditActorSummaryDto` | `AuditActorResponse` |
| `AuditActorRole` | id, name | `AuditActorRole (semantic; retain)` | `AuditActorRoleResponse` |
| `AuditActorSnapshot` | capabilities, id, kind, roles | `AuditActorSnapshot (semantic; retain)` | `AuditActorSnapshotResponse` |
| `AuditChange` | after, before, isRedacted, name | `AuditChangeDto` | `AuditChangeResponse` |
| `AuditDetail` | actor, businessReason, changes, event, isActorAccessRedacted, isBusinessReasonRedacted, requiredCapability, traceId | `AuditEventDetailDto` | `AuditEventDetailResponse` |
| `AuditFilterOptions` | actions, actorKinds, outcomes, resourceTypes | `AuditFilterOptionsDto` | `AuditFilterOptionsResponse` |
| `AuditOption` | code, label | `AuditOptionDto` | `AuditOptionResponse` |
| `AuditPageOfAuditActorItem` | effectiveFromUtc, effectiveToUtc, hasMore, items, nextCursor | `AuditPage<AuditActorSummaryDto>` | `AuditPageResponse<AuditActorResponse>` |
| `AuditPageOfAuditSummary` | effectiveFromUtc, effectiveToUtc, hasMore, items, nextCursor | `AuditPage<AuditEventSummaryDto>` | `AuditPageResponse<AuditEventSummaryResponse>` |
| `AuditSummary` | action, actorId, actorKind, id, occurredAtUtc, outcome, propertyId, reasonCode, resourceId, resourceReference, resourceType, workflowReference | `AuditEventSummaryDto` | `AuditEventSummaryResponse` |
| `BuildingDto` | code, id, name, propertyId, status, version | `BuildingDto` | `BuildingResponse` |
| `BuildingLifecycleRequest` | reason, version | `Web input` | `BuildingLifecycleRequest` |
| `CapabilityAccessItem` | action, key, module, propertyEligible | `CapabilityDefinition (catalogue; retain)` | `CapabilityResponse` |
| `ChangeOwnPasswordCommand` | accessVersion, currentPassword, newPassword | `ChangeOwnPasswordCommand (internal)` | `ChangeOwnPasswordRequest` |
| `CreateBuildingRequest` | code, name | `Web input` | `CreateBuildingRequest` |
| `CreateFloorRequest` | code, displayOrder, name | `Web input` | `CreateFloorRequest` |
| `CreatePropertyRequest` | address, code, description, name | `Web input` | `CreatePropertyRequest` |
| `CreatePropertyResult` | address, code, description, id, name, status, version | `PropertyDto` | `PropertyResponse` |
| `CreateUserAccountCommand` | access, credentials, profile, reason | `CreateUserAccountCommand (internal)` | `CreateUserAccountRequest` |
| `CurrentUserResponse` | accessVersion, displayName, globalCapabilities, hasGlobalPropertyAccess, id, isActive | `Existing current-user composition` | `CurrentUserResponse` |
| `FloorDto` | buildingId, code, displayOrder, id, name, propertyId, status, version | `FloorDto` | `FloorResponse` |
| `FloorLifecycleRequest` | reason, version | `Web input` | `FloorLifecycleRequest` |
| `InitialCredentials` | initialPassword | `InitialCredentials (internal input)` | `InitialCredentialsRequest` |
| `InitialUserAccess` | assignments, isGlobalOwner | `InitialUserAccess (internal input)` | `InitialUserAccessRequest` |
| `LoginRequest` | email, password, twoFactorCode, twoFactorRecoveryCode | `Framework-owned; unchanged` | `LoginRequest` |
| `MemberAccessWrite` | accessVersion, extraCapabilities, roleId | `Internal Access arguments` | `ReplaceMemberAccessRequest` |
| `PagedResultOfAccessUserItem` | items, page, pageSize, totalCount | `PagedResult<AccessUserSummaryDto>` | `PageResponse<AccessUserSummaryResponse>` |
| `PagedResultOfBuildingDto` | items, page, pageSize, totalCount | `PagedResult<BuildingDto>` | `PageResponse<BuildingResponse>` |
| `PagedResultOfFloorDto` | items, page, pageSize, totalCount | `PagedResult<FloorDto>` | `PageResponse<FloorResponse>` |
| `PagedResultOfPropertyListItem` | items, page, pageSize, totalCount | `PagedResult<PropertySummaryDto>` | `PageResponse<PropertySummaryResponse>` |
| `ProblemDetails` | detail, instance, status, title, type | `Web/framework only` | `ProblemDetails` |
| `PropertyAccess` | accessVersion, effectiveCapabilities, extraCapabilities, hasGlobalAccess, propertyId, roleCapabilities, roleId, roleName | `PropertyAccess (semantic; retain)` | `PropertyAccessResponse` |
| `PropertyAccessAssignment` | extraCapabilities, propertyId, roleId | `PropertyAccessAssignment (semantic input/state)` | `PropertyAccessAssignmentContract` |
| `PropertyLifecycleRequest` | reason, version | `Web input` | `PropertyLifecycleRequest` |
| `PropertyListItem` | address, code, description, id, name, status, version | `PropertySummaryDto` | `PropertySummaryResponse` |
| `PropertyStatusResult` | code, id, status, version | `PropertyStatusDto` | `PropertyStatusResponse` |
| `RefreshRequest` | refreshToken | `Framework-owned; unchanged` | `RefreshRequest` |
| `ResetUserPasswordRequest` | accessVersion, newPassword, reason | `ResetUserPasswordCommand (internal)` | `ResetUserPasswordRequest` |
| `RoleAccessDocument` | capabilities, id, isActive, isProtected, name, propertyId, version | `RoleAccessDto` | `RoleAccessResponse` |
| `RoleCreate` | capabilities, name | `Internal Access arguments` | `CreatePropertyRoleRequest` |
| `RoleWrite` | capabilities, isActive, version | `Internal Access arguments` | `UpdateRoleRequest` |
| `UpdateBuildingRequest` | name, version | `Web input` | `UpdateBuildingRequest` |
| `UpdateFloorRequest` | displayOrder, name, version | `Web input` | `UpdateFloorRequest` |
| `UpdatePropertyRequest` | address, description, name, version | `Web input` | `UpdatePropertyRequest` |
| `UpdateUserProfileRequest` | accessVersion, displayName, reason | `UpdateUserAccountCommand (internal)` | `UpdateUserAccountRequest` |
| `UserAccessDocument` | accessVersion, assignments, isGlobalOwner, userId | `UserAccessDto` | `UserAccessResponse` |
| `UserAccessWrite` | accessVersion, assignments, isGlobalOwner | `Internal Access arguments` | `ReplaceUserAccessRequest` |
| `UserAccountDocument` | accessVersion, assignments, createdAtUtc, createdByUserId, displayName, id, isActive, isGlobalOwner, lastModifiedAtUtc, lastModifiedByUserId, loginIdentifier | `UserAccountDto` | `UserAccountResponse` |
| `UserProfile` | displayName, loginIdentifier | `UserProfile (internal input)` | `UserProfileRequest` |
| `UserStatusRequest` | accessVersion, reason | `SetUserAccountStatusCommand (internal)` | `SetUserAccountStatusRequest` |

Flattened Audit query inputs have no component schema in this capture. C5 uses Web-owned `GetAuditEventsRequest` and `GetAuditActorsRequest` parameter carriers while preserving the exact names/defaults in section 7. No new query-schema alias is required. Collection Responses reuse the captured generic page/array schema identities, not the new Application DTO names.
