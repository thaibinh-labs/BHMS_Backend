# Access contract cleanup: implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | [DEC-087](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-087--ba-vai-trò-cố-định-chỉ-owner-quản-trị-quyền); [access simplification plan](access-simplification-plan.md); owner decision of 2026-11-29 (this page, "Decisions") |
| Last reviewed | 2026-11-29 (approved by the owner and delivered the same day; findings from the comparison with the frontend) |

With three fixed roles (DEC-087), the access API still returns data shaped for the configurable
model: role rows with identifiers and versions, two capability lists that are always equal, and
two routes for the same data. The frontend rework (access simplification plan, group 10) is the next
client of this API. Changing the contract first means the frontend adapts once.

## Findings

Found on 2026-11-29 by comparing the backend branch with the frontend adapters.

| # | Finding | Evidence | Change |
| --- | --- | --- | --- |
| C1 | `GET /roles` returns custom-role fields | `RoleAccessResponse(Id, Name, PropertyId, IsActive, IsProtected, Version, Capabilities)`. `GetRolesQueryHandler` calls `ListRolesAsync(null, …)`, so the Property branch in `AccessStore.ListRolesAsync` is never used. Capabilities already come from `CapabilityCatalog`. Assignments name the role, so a client cannot use the role `Id` | Return `[{ name, capabilities }]` for `Roles.PropertyRoles` from `CapabilityCatalog.DefaultRoleMappings`, with no database read. Owner is not listed: it is the `isGlobalOwner` flag, not an assignable role |
| C2 | Property access has two equal capability lists | Both `AccessReader` paths pass the same list as `RoleCapabilities` and `EffectiveCapabilities` | Remove `RoleCapabilities` from `PropertyAccess` and `PropertyAccessResponse` |
| C3 | Two reads of one user's access | `GET /users/{userId}/access` returns `UserAccessResponse(UserId, AccessVersion, IsGlobalOwner, Assignments)`; `GET /users/{userId}` returns the same fields in `UserAccountResponse` | Remove `GET /users/{userId}/access` and `GetUserAccessQuery`. `PUT /users/{userId}/access` returns `UserAccountResponse`, so the client keeps one document per user |
| C4 | Two user lists | `GET /users` and `GET /properties/{propertyId}/users` both page `AccessUserSummaryResponse`, and both have been Owner-only since item 3.2 of the access plan | Add an optional `propertyId` filter to `GET /users` (active membership at that Property). Remove the Property route and `GetPropertyMembersQuery` |
| C5 | Audit actor roles wrap one string | `AuditActorRoleResponse(string Name)` | The detail response returns `roles` as a string array. Stored events do not change |
| C6 | Capability catalog endpoint has no client after group 10 | `GET /access/capabilities` returns `Module`, `Action` and `PropertyEligible` for the role editor and grant pickers, which group 10 removes. `PropertyEligible` has no use without grants. Role capabilities come from `GET /roles` (C1) | Remove the endpoint, its query and `CapabilityResponse` |

## Decisions

| # | Decision | Consequence |
| --- | --- | --- |
| A1 | C1–C6 land before frontend group 10, on `refactor/access-audit-simplification` (owner, 2026-11-29) | The frontend adapts to the final contract once |
| A2 | No compatibility for removed routes and fields. The development database is recreated, so no old data needs them (owner preference, 2026-11-29) | Removed routes return 404; the frontend changes in the same release |

## Checkpoints

Each item is one commit and passes tier 2.

- [x] 1.1 C1: roles from the catalogue. Replace `RoleAccessDto`/`RoleAccessResponse` with
  `RoleResponse(string Name, IReadOnlyCollection<string> Capabilities)`. Remove
  `IAccessStore.ListRolesAsync`.
- [x] 1.2 C2: one capability list in Property access.
- [x] 1.3 C3: remove the user access read; the access write returns the account document.
- [x] 1.4 C4: `propertyId` filter on `GET /users`; remove the Property member list. The filter is
  applied before search, count and paging.
- [x] 1.5 C5: audit actor roles as strings.
- [x] 1.6 C6: remove the capability catalog endpoint.
- [x] 2.1 Update `docs/integration/access/property-authorization.md`,
  `docs/integration/users/user-account-management.md` and
  `docs/integration/audit/audit-read-api-contract.md`; link this plan from item 10.2 of the access
  plan.
- [x] 2.2 Full backend suite.

## Tests to change

| Test | Change |
| --- | --- |
| `Web.FunctionalTests/Modules/AccessContractTests` | New roles, Property access and user list shapes; removed routes |
| `Application.FunctionalTests/Access/RoleMatrixTests` | Drop the capability catalog and member list routes from the matrix |
| `Application.FunctionalTests/Support/AccessAdministrationTestClient` | Read access through `GET /users/{userId}`; list members through `GET /users?propertyId=` |
| `Application.FunctionalTests/Users/UserAccountTests` | The access write returns the account document |
| Audit detail and parity tests | Actor roles as strings |
| Web route count tests | Two fewer access routes |

## Later (no contract change)

| # | Finding | Next step |
| --- | --- | --- |
| L1 | `ApplicationRole` keeps `PropertyId` (with a foreign key to Property), `AccessVersion`, `IsDefault`, `IsActive` and `DisplayName` from custom roles. `ProtectedOwnerResolver` and `ProtectedRoleValidator` still filter on them. With fixed roles, only the Owner role row carries meaning | Analyse whether Owner can be a user flag so these columns and the validator go; write a separate plan |

## Status and evidence

- 2026-11-29: plan written and approved by the owner.
- 2026-11-29: C1–C6 delivered. Differences from the plan:
  - The owner asked to build and format each item, commit it, and run the tests once after the
    last item, instead of the test projects before each commit.
  - C4 also changed `PaginationContractTests` and `HierarchyOpenApiTests`, which paged the removed
    member route.
  - C6 removed `InfrastructureProjectionTests.CapabilityHttpMappingShouldPreserveCatalogAndOwnerAccessBoundary`
    and the capability mapping tests in `MappingConfigurationTests`.
- 2026-11-29: full backend suite passed: Domain 208, Application.Unit 401, Infrastructure.Unit 72,
  Infrastructure.Integration 41, Web 240, Application.Functional 458. Build with 0 warnings and
  `dotnet csharpier check .` clean.
