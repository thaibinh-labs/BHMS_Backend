# Room Property context correction evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | current |
| Owner | Backend engineering |
| Authority | [Room contract](../../integration/properties/room-contract.md); approved explicit Property context correction |
| Last reviewed | 2026-10-21 |

## Revision boundaries

The initial correction below retained flat GET discovery. The approved follow-up removes it;
see the separate Property-only refinement and verification at the end. Initial 898-test results
apply to the earlier revision and are not claimed as a rerun of the follow-up.

## Initial correction: change and boundaries

Room create/list/detail/update/lifecycle explicitly name the Property in the route. Flat creation
and item routes are removed; cross-Property GET discovery remains. Property authorization precedes
Application validation, and handlers verify Room membership in the requested context. Mutations
refresh contextual access inside Serializable execution. No database model change is introduced
by this correction; the pre-existing Stage 2 forward migration remains part of the working tree.
Frontend consumption changes are documented, not implemented here. Historical checkpoint evidence
records its original run and is not rewritten as evidence of this revision.

## Executable mapping

| Acceptance | Tests |
| --- | --- |
| Explicit route context, create Location, removed flat routes | RoomPropertyContextTests.CreationMustUseRoutePropertyAndRemovedFlatRoutesMustNotExecute; RoomContractTests.OpenApiShouldExposeRoomRoutesWithWebOwnedPayloads |
| Both-Property actor cannot bypass selected context; safe denials and unchanged state | RoomPropertyContextTests.ActorManagingBothPropertiesMustNotOperateOnRoomOutsideRequestedContext (detail/update/deactivate/reactivate) |
| Nested authorization versus flat filters, empty page and field errors | RoomPropertyContextTests.NestedListMustAuthorizePropertyWhileFlatSearchKeepsFilterSemantics |
| Authorization before validation | RoomMutationTests.ScopedAuthorizationShouldRunBeforeFieldValidationAndNotDiscloseHiddenRooms; RoomCreationTests.ContextualCapabilityAndScopeShouldBeRequiredBeforeValidation |
| Hierarchy ancestry and parent lifecycle | BuildingHierarchyTests.ScopeAndCapabilitiesShouldPreventDisclosureOrPermissionBorrowing; FloorHierarchyTests.WrongBranchesMissingBuildingAndOutOfScopeResourcesShouldNotDiscloseExistence; FloorHierarchyTests.FloorLifecycleShouldBlockActiveDescendantsAndInactiveAncestorsWithMinimizedDenials; RoomConcurrencyTests |
| Global/delegated boundaries and role ownership | PropertyDelegationContractTests.HttpContractShouldKeepGlobalAndPropertyAdministrationSeparateAndEnforceRevisions; CapabilityAuthorizationTests.DelegatesShouldManageExistingMembersAndLocalRolesWithoutEscalation; UserAccountTests.PropertyDelegateShouldBeDeniedEveryGlobalAccountOperation |
| Scoped audit visibility | AuditReadTests.ReadersShouldSeeOnlyCurrentlyAuthorizedPropertiesAndOwnerOnlyGlobalHistory; RoomReleaseContractTests |
| Both collection SQL projections and availability | RoomReadTests.FiltersPagingAndSqlProjectionShouldPreserveLocationAvailabilityAndUnavailableExtensions (flat and nested) |
| Concurrency, rollback, restart and persistence | RoomConcurrencyTests; RoomAccessRaceTests; RoomMutationTests; DatabaseMigrationTests; Stage2MigrationTests |

## Verification

Release build passed with zero warnings and zero errors. Tests run sequentially using
`dotnet test tests/<project> -c Release --no-restore --no-build --logger
"trx;LogFileName=property-context.trx"`; TRX files are stored in each test project's ignored
TestResults directory.

| Project | Passed | Result |
| --- | ---: | --- |
| Domain.UnitTests | 48 | Passed |
| Application.UnitTests | 343 | Passed |
| Infrastructure.UnitTests | 57 | Passed |
| Web.FunctionalTests | 73 | Passed |
| Application.FunctionalTests | 355 | Passed against real PostgreSQL |
| Infrastructure.IntegrationTests | 22 | Passed against real PostgreSQL; two explicit benchmarks excluded |

`dotnet csharpier check .` checked 431 files. The documented IDE0011 verification command passed.
EF `has-pending-model-changes` passed using a process-local connection shape for offline model
comparison; no model change or new migration was needed. Documentation validation passed with
76 pages, 539 local targets, zero errors/warnings; all 25 read-only validator fixtures passed.
`git diff --check` passed. All six suites passed: **898 tests, zero failures**. The two explicit
large-volume benchmarks remain excluded. Correction acceptance is complete.

The diff retains the previously staged Stage 2 implementation and migration. This correction
adds no Domain behavior, capability catalog, global Owner, delegated-access, or Audit route changes.
Frontend consumption, deployment and explicit large-volume benchmarks remain outside acceptance.

## Property-only refinement — 2026-10-21

The flat GET collection is removed. Every Room API now explicitly names a Property, including
Owner list requests. The Web group returns to one nested prefix. The unused cross-Property
query/handler/validator and shared list helper are removed; filtering and pagination live directly
in the Property-scoped handler and validator. Contextual authorization, SQL scoping, nullable
projection, four-state availability and all mutation behavior remain unchanged.

Updated executable coverage: RoomContractTests.OpenApiShouldExposeRoomRoutesWithWebOwnedPayloads;
RoomPropertyContextTests.CreationMustUseRoutePropertyAndRemovedFlatRoutesMustNotExecute (now includes
flat GET); RoomPropertyContextTests.NestedListMustAuthorizePropertyBeforeValidation;
RoomReadTests.CollectionAndDetailShouldApplyContextualReadCapabilityWithoutLeakingCounts;
RoomReadTests.FiltersPagingAndSqlProjectionShouldPreserveLocationAvailabilityAndUnavailableExtensions;
RoomReadTests.InvalidFiltersShouldReturnSafeValidationProblems.

Refinement verification passed: Release solution build (zero warnings/errors), Application.UnitTests
343/343, Web.FunctionalTests 73/73, and Application.FunctionalTests 353/353 against real PostgreSQL.
The three affected suites ran sequentially and saved `property-only-rooms.trx` in their ignored
TestResults directories. The two obsolete list cases (flat-route variant and optional Property
filter validation) were removed; selected-Property paging, filters, authorization and removed-route
coverage passed. The initial six-suite results above remain historical; unaffected Domain and
Infrastructure suites were not rerun for this follow-up.

CSharpier checked 426 files; IDE0011 verification passed. Documentation validation passed with
76 pages, 540 local targets and zero errors/warnings; all 25 validator fixtures passed.
Final diff review and `git diff --check` passed. No model/migration changes were introduced.
Changes remain uncommitted; existing staging is preserved.
