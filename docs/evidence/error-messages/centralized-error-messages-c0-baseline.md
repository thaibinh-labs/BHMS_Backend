# Centralized error messages C0 baseline and inventory

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering / Application messages and Web error contracts |
| Authority | [Implementation plan](../../implementation/plans/centralized-error-messages-plan.md); [result handling](../../architecture/result-handling.md); [API error contract](../../integration/api-error-contract.md); current source and tests |
| Last reviewed | 2026-10-22 (C0 source inventory and infrastructure-free baseline tests executed; later checkpoints not implemented) |

## Execution context

- Execution date: 2026-10-22, Asia/Saigon.
- Branch: `main`; baseline commit: `148251113cca30f965302bcf91d07473c760b7c3`.
- Initial checkout: modified `docs/README.md` and untracked
  `docs/implementation/plans/centralized-error-messages-plan.md`; no staged changes.
  These existing changes were preserved and extended, not reset or staged.
- Environment: Windows, PowerShell, .NET SDK `10.0.400`; test assemblies target `net10.0`.
- Scope: C0 inventory, compatibility expectations, focused baseline assertions, and documentation.
  No production source, dependency, schema, migration, resource file, or runtime policy changed.
- This is dated C0 evidence. It does not establish implementation or acceptance of C1-C5,
  PostgreSQL behavior, live frontend integration, CI, or production deployment.

## Authority and compatibility baseline

Reviewed the shared [error contract](../../integration/api-error-contract.md),
[result guide](../../architecture/result-handling.md), accepted
[mutation execution decision](../../implementation/decisions/shared-mutation-execution.md), and
the current module contracts for [hierarchy](../../integration/properties/hierarchy-contract.md),
[Rooms](../../integration/properties/room-contract.md),
[Users](../../integration/users/user-account-management.md),
[authentication](../../integration/users/identity.md),
[Access](../../integration/access/property-authorization.md), and
[Audit reads](../../integration/audit/audit-read-api-contract.md).
No business rule or persisted/public code is changed by this checkpoint.

| Boundary | Baseline to preserve |
| --- | --- |
| Outcomes | Existing Result/ApplicationError representation; no success/error envelope serialized |
| HTTP classification | Validation 400 / validation_failed; unauthenticated 401 / authentication_required; forbidden 403 / forbidden; NotFound 404 / resource_not_found |
| Business conflicts | Duplicate/lifecycle/concurrency 409 with duplicate_resource/lifecycle_conflict/concurrency_conflict respectively |
| Other HTTP paths | Generic 409 fallback remains conflict; unmapped status fallback remains http_error; unexpected failure 500 / unexpected_error |
| Serialization | application/problem+json, RFC type links, nonempty traceId; errors and safe detail only on existing paths |
| Safe detail | Result mapping exposes safe text only for NotFound, Duplicate, Lifecycle, Concurrency; it withholds unauthenticated/forbidden safeMessage |
| Private metadata | No DenialReasonCode, Result wrapper, provider detail, credentials, or stack trace in the body |
| Validation | Exact case-sensitive field keys; Result constructor copies collections without deduplication |
| Aggregation | ValidationBehaviour groups by field and applies Distinct; pagination and Identity translators retain their own existing non-Distinct behavior |
| Pipeline | Logging -> Authorization -> Validation -> Handler; denied authorization stops validation/handler |
| Concurrency | Current mutations omit currentVersion; generic optional serializer remains supported; no recovery reads |
| Mutation mechanics | Properties one attempt; Users/Access three serialization/deadlock attempts; raw concurrency immediate neutral rejection without denial |
| Audit | Explicit reasons remain module-owned; rollback/cleanup precedes independent denial; audit failures and cancellation remain exceptional |

### Findings that affect later checkpoints

1. **Login has its own messages.** `src/Web/Endpoints/Users.cs` directly supplies
   `Authentication failed` and `The login credentials are invalid.` for failed login.
   Include both in Web resource migration, preserving the explicit title/detail and 401 code.
   This is existing backend coverage, not a new authentication flow.
2. **Framework titles already take precedence.** Executed typed Result tests observed
   `Unauthorized`, `Forbidden`, `Not Found`, and `Conflict`, while validation uses
   `One or more validation errors occurred.`.
   `ApiProblemDetailsDefaults` uses null-coalescing assignment; extracting its descriptive fallback
   strings must not overwrite titles populated by the framework.
3. **Access has unused constants.** `AccessService.LastActiveOwnerError` and
   `AccessService.GrantBeyondActorError` have no production references outside their declarations.
   Preserve them as excluded unused compatibility declarations during this increment.
   `AccessPolicy` independently uses the same wording as the first constant.
   `UnknownCapabilityError` is used and is a migration target.
4. **Adapter description is replaced before HTTP.** `ProtectedRoleValidator` creates a BHMS-owned
   `ProtectedOwnerInvariant` description. `RoleOutcomeTranslator` replaces it with its own safe
   lifecycle message. Inventory the description separately; do not confuse it with public detail.
5. **Access stale wording is normalized.** The User-access and role-changed strings exist at
   rejecting guards. Access ChangeAsync recognizes their AccessConcurrencyConflict reason and
   replaces them through RejectStaleRevision with the neutral default while marking the explicit
   stale denial. The executor separately normalizes unmarked technical concurrency. Preserve both
   paths; do not expose intermediate strings or lose explicit stale-denial ownership.
6. **Matching English does not imply matching business policy.** Property/hierarchy/Room errors,
   Users last-Owner protection, Access last-Owner protection, and per-path validation casing retain
   distinct semantic identities. Sharing a resource must not merge their kinds or denial reasons.
7. **Default concurrency resolution is deferred.** The current compile-time default is an English
   literal. The plan's nullable runtime-default adjustment belongs to C2; C0 changes no signatures.
   Currently explicit null yields absent SafeMessage; C2's documented null-to-default behavior is
   the narrow planned internal change, not an already implemented baseline.

## Inventory method and notation

Searched all production `src/**/*.cs`, excluding build output and versioned migrations, using
message-construction sinks plus a second pass over English string literals. Reviewed actual consumers,
not only filenames. The second pass included Domain, Infrastructure outside Identity, Shared,
ServiceDefaults, and AppHost to classify diagnostics, SQL/configuration, health behavior, and metadata.

Search seeds used:

```powershell
rg -n 'ApplicationErrors\.|new ApplicationError|WithMessage\(|Description =|Problem\(|ValidationProblem\(|Results\.(BadRequest|Conflict|NotFound)|TypedResults\.(BadRequest|Conflict|NotFound)|new ValidationFailure|SafeMessage' src --glob '*.cs' --glob '!**/Migrations/**'
rg -n 'LastActiveOwnerError|UnknownCapabilityError|GrantBeyondActorError' src tests --glob '*.cs'
rg -n 'AccountText\(|RequiredPassword\(' src/Application/Users
```

A read-only Python pass enumerated normal/interpolated C# string literals containing spaces, then
each candidate was classified against its construction/consumption path. This is a manual,
source-grounded inventory, not a new analyzer or an exhaustive C# parser. The sink search catches
nonliteral construction; the literal pass alone is not the coverage claim.

The definition inventory contains **79 distinct text/template records at 94 declaration sites in
39 source files**: 77 response-message definitions, one adapter-only description, and one unused-only
text. Shared-message consumers without new literals are recorded separately below.

- `S`: source reviewed; no claim of a dedicated exact-message assertion for that row.
- `T1`: ApplicationErrorsTests; exact shared/factory messages, metadata, casing, copies.
- `T2`: Application validators/pipeline/pagination tests; exact wording only where marked.
- `T3`: IdentityOutcomeTranslatorTests / RoleOutcomeTranslatorTests; exact messages and precedence
  where asserted. Other Access guard text remains source evidence.
- `T4`: ResultProblemDetailsTests / ProblemDetailsContractTests; in-process HTTP evidence.
- Kinds are ApplicationErrorKind unless a row explicitly says HTTP, adapter-only, or unused.
- `none` means no field/reason/argument on that definition; shared constructors preserve caller data.
- Reason names refer to `AuditReasonCode` members. Exact persisted strings are listed below.
- `M` means migrate in C1-C3; `A` means adapter-description migration with unchanged translation;
  `X` means retain/exclude. None of these dispositions claims migration has happened.
- Target accessors/factories are proposed identifiers in the owning projects, not implemented APIs.
- Source aliases plus line numbers identify this baseline; line numbers may drift after migration.

## Message definition inventory

### Common

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E01 / M | `Queried object {id:D} was not found, Key: {resource}` | Guid id:D; resource string | NotFound; none | caller-supplied or none | `CommonMessages.NotFound(resource, id) / ApplicationErrors.NotFound` | F10:18 | T1 |
| E02 / M | `The resource changed concurrently. Reload and retry.` | none | Concurrency; none | caller-supplied or none | `CommonMessages.ConcurrencyConflict / ApplicationErrors.Concurrency` | F10:40 | T1, T3, T4 |
| E03 / M | `The requested page offset exceeds the supported range.` | none | Validation; Page (Access adapter: page) | none | `CommonMessages.PageOffsetOutOfRange` | F08:15 | S; T2 validates paging |

### Properties

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E04 / M | `A Property with the same code already exists.` | none | Duplicate; none | PropertyDuplicateCode | `PropertyMessages.DuplicatePropertyCode / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F11:46 | S |
| E05 / M | `The Property cannot make the requested lifecycle transition.` | none | Lifecycle; none | PropertyLifecycleConflict | `PropertyMessages.PropertyLifecycleConflict / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F13:115 | S |
| E06 / M | `A Building with the same code already exists in this Property.` | none | Duplicate; none | BuildingDuplicateCode | `PropertyMessages.DuplicateBuildingCode / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F17:45 | S |
| E07 / M | `The parent Property must be active.` | none | Lifecycle; none | HierarchyParentInactive | `PropertyMessages.BuildingParentInactive / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F17:73; F18:70; F19:70 | S |
| E08 / M | `Active descendants prevent Building deactivation.` | none | Lifecycle; none | HierarchyActiveDescendants | `PropertyMessages.BuildingActiveDescendants / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F18:98 | S |
| E09 / M | `The Building cannot make the requested transition.` | none | Lifecycle; none | BuildingLifecycleConflict | `PropertyMessages.BuildingLifecycleConflict / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F18:110 | S |
| E10 / M | `A Floor with the same code already exists in this Building.` | none | Duplicate; none | FloorDuplicateCode | `PropertyMessages.DuplicateFloorCode / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F21:43 | S |
| E11 / M | `The parent Property and Building must be active.` | none | Lifecycle; none | HierarchyParentInactive | `PropertyMessages.FloorParentsInactive / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F21:75; F22:89; F23:86 | S |
| E12 / M | `Active Rooms prevent Floor deactivation.` | none | Lifecycle; none | HierarchyActiveDescendants | `PropertyMessages.FloorActiveRooms / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F22:109 | S |
| E13 / M | `The Floor cannot make the requested transition.` | none | Lifecycle; none | FloorLifecycleConflict | `PropertyMessages.FloorLifecycleConflict / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F22:121 | S |
| E14 / M | `A Room with the same code already exists in this Property.` | none | Duplicate; none | RoomDuplicateCode | `PropertyMessages.DuplicateRoomCode / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F28:44 | S |
| E15 / M | `All selected Room ancestors must be active.` | none | Lifecycle; none | HierarchyParentInactive | `PropertyMessages.RoomAncestorsInactive / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F28:110; F34:104 | S |
| E16 / M | `The Room cannot make the requested lifecycle transition.` | none | Lifecycle; none | RoomLifecycleConflict | `PropertyMessages.RoomLifecycleConflict / owning PropertyErrors, BuildingErrors, FloorErrors or RoomErrors` | F30:79 | S |
| E17 / M | `A Floor requires a Building.` | none | Validation; FloorId | none | `PropertyMessages.FloorRequiresBuilding` | F29:14; F32:25 | S |
| E18 / M | `Code is required.` | none | Validation; code | none | `PropertyMessages.CodeRequired` | F12:11 | S |
| E19 / M | `Code must not exceed {BusinessCode.MaxLength} characters.` | BusinessCode.MaxLength = 32 | Validation; code | none | `PropertyMessages.CodeTooLong(maxLength)` | F12:13 | S |
| E20 / M | `Code cannot contain control characters.` | none | Validation; code | none | `PropertyMessages.CodeControlCharacters` | F12:15 | T2 exact subset |
| E21 / M | `Name is required.` | none | Validation; name | none | `PropertyMessages.NameRequired` | F12:20 | T2 exact subset |
| E22 / M | `Name must not exceed {Property.NameMaxLength} characters.` | Property.NameMaxLength = 200 | Validation; name | none | `PropertyMessages.NameTooLong(maxLength)` | F12:22 | S |
| E23 / M | `Name cannot contain control characters.` | none | Validation; name (create), Name (update) | none | `PropertyMessages.NameControlCharacters` | F12:24; F16:15 | S |
| E24 / M | `Address must not exceed {Property.AddressMaxLength} characters.` | Property.AddressMaxLength = 500 | Validation; address | none | `PropertyMessages.AddressTooLong(maxLength)` | F12:29 | T2 exact subset |
| E25 / M | `Address cannot contain control characters.` | none | Validation; address (create), Address (update) | none | `PropertyMessages.AddressControlCharacters` | F12:31; F16:20 | S |
| E26 / M | `Description must not exceed {Property.DescriptionMaxLength} characters.` | Property.DescriptionMaxLength = 2000 | Validation; description | none | `PropertyMessages.DescriptionTooLong(maxLength)` | F12:36 | T2 exact subset |
| E27 / M | `Description cannot contain control characters.` | none | Validation; description (create), Description (update) | none | `PropertyMessages.DescriptionControlCharacters` | F12:38; F16:25 | S |
| E28 / M | `Reason is required and must not exceed 500 characters.` | none | Validation; Reason | none | `PropertyMessages.LifecycleReasonRequired` | F14:9 | S |
| E29 / M | `Reason cannot contain control characters.` | none | Validation; Reason | none | `PropertyMessages.ReasonControlCharacters` | F14:11 | S |
| E30 / M | `Name is required and must be within the field limit.` | none | Validation; Name | none | `PropertyMessages.UpdatedNameRequired` | F16:13 | S |
| E31 / M | `Address must be within the field limit.` | none | Validation; Address | none | `PropertyMessages.UpdatedAddressTooLong` | F16:18 | S |
| E32 / M | `Description must be within the field limit.` | none | Validation; Description | none | `PropertyMessages.UpdatedDescriptionTooLong` | F16:23 | S |

### Users

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E33 / M | `Every staff assignment must provide active readable access.` | none | Validation; access.assignments | InvalidAssignment | `UserMessages.StaffAssignmentsReadable` | F35:116 | S |
| E34 / M | `A valid email login identifier is required.` | none | Validation; profile.loginIdentifier | none | `UserMessages.ValidEmailRequired` | F36:25 | S |
| E35 / M | `Each assignment and its extra capabilities are required.` | none | Validation; access.assignments | none | `UserMessages.AssignmentShapeRequired` | F36:58 | S |
| E36 / M | `Staff reactivation requires a valid readable Property assignment.` | none | Lifecycle; none | InvalidAssignment | `UserMessages.ReactivationAssignmentRequired / UserAccountErrors` | F37:92 | S |
| E37 / M | `The login identifier is already in use.` | none | Duplicate; none | UserDuplicateLogin | `UserMessages.DuplicateLogin / UserAccountErrors` | F39:16 | T1, T3 |
| E38 / M | `At least one active Owner must remain.` | none | Lifecycle; none | LastActiveOwner | `UserMessages.LastActiveOwner / UserAccountErrors` | F41:9 | S |
| E39 / M | `A value of at most {maxLength} characters without control characters is required.` | maxLength = 200, 256, 500; preserve numeric formatting | Validation; reason; displayName; profile.loginIdentifier | none | `UserMessages.AccountTextRequired(maxLength)` | F42:17 | S |
| E40 / M | `A password is required.` | none | Validation; credentials.initialPassword; currentPassword; newPassword | none | `UserMessages.PasswordRequired` | F42:29 | T2 exact |
| E41 / M | `The supplied value is invalid.` | none | Validation; caller field; grouped by IdentityOutcomeTranslator | UserIdentityRejected, or UserCredentialRejected for mixed password errors | `UserMessages.InvalidIdentityValue` | F50:42 | T3 |

### Access

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E42 / M | `A role with the same name already exists in this Property.` | none | Duplicate; none | DuplicateRole | `AccessMessages.DuplicateRole / AccessErrors` | F01:16 | T1, T3 |
| E43 / M | `This field is required.` | none | Validation; caller field: capabilities, assignments, access.assignments | none | `AccessMessages.FieldRequired` | F02:15; F02:40 | S |
| E44 / M | `Each capability is required.` | none | Validation; caller field: capabilities or extraCapabilities | none | `AccessMessages.CapabilityRequired` | F02:20 | S |
| E45 / M | `Capabilities must be unique.` | none | Validation; caller field: capabilities or extraCapabilities | none | `AccessMessages.CapabilitiesUnique` | F02:26 | S |
| E46 / M | `Property assignments must be unique.` | none | Validation; assignments or access.assignments | none | `AccessMessages.AssignmentsUnique` | F02:54 | S |
| E47 / M | `At least one active User must retain the protected Owner role.` | none | Lifecycle; none | LastActiveOwner | `AccessMessages.LastActiveOwner / AccessErrors` | F03:18; F47:28 | S |
| E48 / M | `The protected Owner must remain active and retain critical administration capabilities.` | none | Lifecycle; none | ProtectedOwner | `AccessMessages.ProtectedOwnerInvariant / AccessErrors` | F03:35; F48:31 | T3 exact |
| E49 / M | `Account onboarding requires an account without existing assignments.` | none | Validation; access | InvalidAssignment | `AccessMessages.OnboardingAssignmentsEmpty` | F43:62 | S |
| E50 / M | `Owner has global scope; staff require readable Property assignments.` | none | Validation; access.assignments | InvalidAssignment | `AccessMessages.OnboardingScopeRequired` | F43:73 | S |
| E51 / M | `Owner has global scope and cannot have operational assignments.` | none | Validation; assignments | InvalidAssignment | `AccessMessages.OwnerAssignmentsForbidden` | F44:137 | S |
| E52 / M | `An active staff account must retain a valid readable assignment.` | none | Validation; assignments | InvalidAssignment | `AccessMessages.ReadableAssignmentRequired` | F44:237; F44:382 | S |
| E53 / M | `Removed memberships cannot retain active grants.` | none | Validation; extraCapabilities | InvalidAssignment | `AccessMessages.RemovedMembershipGrants` | F44:351 | S |
| E54 / M | `The User access changed. Reload and retry.` | none | Concurrency; none | AccessConcurrencyConflict; Access coordinator replaces with neutral marked-stale error | `AccessMessages.UserAccessChanged / AccessErrors` | F44:441 | S |
| E55 / M | `A newly assigned Property must be active.` | none | Validation; propertyId | InvalidAssignment | `AccessMessages.AssignedPropertyActive` | F44:476 | S |
| E56 / M | `Role must be active and assignable within this Property.` | none | Validation; roleId | InvalidAssignment | `AccessMessages.AssignableRoleRequired` | F44:497 | S |
| E57 / M | `Every grant must be a known property-eligible capability.` | none | Validation; extraCapabilities | UnknownCapability for unknown; ProtectedOwner for ineligible | `AccessMessages.EligibleGrantRequired` | F44:507; F44:518 | S |
| E58 / M | `Operational roles cannot contain Owner-only capabilities.` | none | Validation; capabilities (role); roleId (assignment) | ProtectedOwner | `AccessMessages.OperationalOwnerCapabilities` | F44:530; F46:417 | S |
| E59 / M | `Each active membership requires property.read.` | none | Validation; roleId | InvalidAssignment | `AccessMessages.MembershipReadRequired` | F44:544 | S |
| E60 / M | `Every capability must exist in the code-owned catalog.` | none | Validation; capabilities | UnknownCapability | `AccessMessages.KnownCapabilityRequired` | F47:31 | S |
| E61 / X | `The actor cannot grant capabilities outside their effective access.` | none | unused declaration; none | no production consumer | `retain existing unused constant` | F47:34 | S |
| E62 / M | `Development reset requires an active protected Owner.` | none | Validation; owners | InvalidAssignment | `AccessMessages.ResetOwnerRequired` | F45:39 | S |
| E63 / M | `Role name must contain 1 to 128 characters.` | none | Validation; name | none | `AccessMessages.RoleNameRequired` | F46:47 | S |
| E64 / M | `The role changed. Reload and retry.` | none | Concurrency; none | AccessConcurrencyConflict; Access coordinator replaces with neutral marked-stale error | `AccessMessages.RoleChanged / AccessErrors` | F46:233 | S |
| E65 / M | `Role change would leave an active staff account without readable access.` | none | Validation; capabilities | InvalidAssignment | `AccessMessages.RoleMembersReadable` | F46:356 | S |
| E66 / M | `Search is limited to 100 characters.` | none | Validation; search | none | `AccessMessages.SearchTooLong` | F46:555 | S |
| E67 / M | `The role name is invalid.` | none | Validation; name | none | `AccessMessages.InvalidRoleName` | F48:37 | S |
| E68 / A | `The protected Owner role cannot be renamed, disabled, or unprotected.` | none | adapter IdentityError description; none | ProtectedOwnerInvariant provider code; translator replaces description | `AccessMessages.ProtectedOwnerRoleChange` | F49:31 | S |

### Audit

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E69 / M | `The continuation is invalid or access changed. Restart the search.` | none | Validation; cursor | none | `AuditMessages.InvalidCursor / AuditErrors.InvalidCursor` | F04:10 | T1 |
| E70 / M | `Both date boundaries must be supplied together.` | none | Validation; FromUtc | none | `AuditMessages.PairedDatesRequired` | F06:25 | S |
| E71 / M | `The end must be later than the start.` | none | Validation; ToUtc | none | `AuditMessages.DateOrderInvalid` | F06:28 | S |

### Web

| ID / disposition | Baseline English text or template | Arguments / formatting | Kind / field key | Explicit denial reason | Target accessor / factory | Definition sites | Verification |
| --- | --- | --- | --- | --- | --- | --- | --- |
| E72 / M | `One or more validation errors occurred.` | none | 400 validation_failed; none | none | `HttpErrorMessages.ValidationTitle` | F54:28 | S; T4 framework title also identical |
| E73 / M | `Authentication is required.` | none | 401 authentication_required; none | none | `HttpErrorMessages.AuthenticationRequiredTitle` | F54:33 | S; T4 HTTP mechanism only |
| E74 / M | `Access to this resource is forbidden.` | none | 403 forbidden; none | none | `HttpErrorMessages.ForbiddenTitle` | F54:38 | S; T4 HTTP mechanism only |
| E75 / M | `The specified resource was not found.` | none | 404 resource_not_found; none | none | `HttpErrorMessages.NotFoundTitle` | F54:43 | S; T4 HTTP mechanism only |
| E76 / M | `The request conflicts with the current resource state.` | none | 409 conflict fallback; none | none | `HttpErrorMessages.ConflictTitle` | F54:48 | S; T4 HTTP mechanism only |
| E77 / M | `An unexpected error occurred.` | none | 500 unexpected_error; none | none | `HttpErrorMessages.UnexpectedTitle` | F54:53 | S; T4 HTTP mechanism only |
| E78 / M | `Authentication failed` | none | 401 authentication_required; explicit title; none | none | `HttpErrorMessages.LoginFailedTitle` | F53:104 | S; T4 HTTP mechanism only |
| E79 / M | `The login credentials are invalid.` | none | 401 authentication_required; explicit detail; none | none | `HttpErrorMessages.InvalidLoginCredentials` | F53:105 | S; T4 HTTP mechanism only |

## Source alias index

All paths below are repository-root-relative. Line references in the inventory refer to the C0 snapshot.
The 2026-10-26 Audit refactor split F05/F06 and replaced F07; those links now point to the
current query directory or access component, while the labels and inventory retain C0 provenance.

| Alias | Source |
| --- | --- |
| F01 | [src/Application/Access/AccessErrors.cs](../../../src/Application/Access/AccessErrors.cs) |
| F02 | [src/Application/Access/AccessInputRules.cs](../../../src/Application/Access/AccessInputRules.cs) |
| F03 | [src/Application/Access/AccessPolicy.cs](../../../src/Application/Access/AccessPolicy.cs) |
| F04 | [src/Application/Audit/AuditErrors.cs](../../../src/Application/Audit/AuditErrors.cs) |
| F05 | [src/Application/Audit/AuditQueryHandlers.cs](../../../src/Application/Audit/Queries) |
| F06 | [src/Application/Audit/AuditQueryValidation.cs](../../../src/Application/Audit/Queries) |
| F07 | [src/Application/Audit/AuditReadSession.cs](../../../src/Application/Audit/AuditReadAccess.cs) |
| F08 | [src/Application/Common/Pagination/PageRequestValidator.cs](../../../src/Application/Common/Pagination/PageRequestValidator.cs) |
| F09 | [src/Application/Common/Persistence/MutationAttempt.cs](../../../src/Application/Common/Persistence/MutationAttempt.cs) |
| F10 | [src/Application/Common/Results/ApplicationErrors.cs](../../../src/Application/Common/Results/ApplicationErrors.cs) |
| F11 | [src/Application/Properties/Commands/CreateProperty/CreatePropertyCommandHandler.cs](../../../src/Application/Properties/Commands/CreateProperty/CreatePropertyCommandHandler.cs) |
| F12 | [src/Application/Properties/Commands/CreateProperty/CreatePropertyCommandValidator.cs](../../../src/Application/Properties/Commands/CreateProperty/CreatePropertyCommandValidator.cs) |
| F13 | [src/Application/Properties/Commands/SetPropertyStatus/SetPropertyStatusCommandHandler.cs](../../../src/Application/Properties/Commands/SetPropertyStatus/SetPropertyStatusCommandHandler.cs) |
| F14 | [src/Application/Properties/Commands/SetPropertyStatus/SetPropertyStatusCommandValidator.cs](../../../src/Application/Properties/Commands/SetPropertyStatus/SetPropertyStatusCommandValidator.cs) |
| F15 | [src/Application/Properties/Commands/UpdateProperty/UpdatePropertyCommandHandler.cs](../../../src/Application/Properties/Commands/UpdateProperty/UpdatePropertyCommandHandler.cs) |
| F16 | [src/Application/Properties/Commands/UpdateProperty/UpdatePropertyCommandValidator.cs](../../../src/Application/Properties/Commands/UpdateProperty/UpdatePropertyCommandValidator.cs) |
| F17 | [src/Application/Properties/Hierarchy/Buildings/Commands/CreateBuilding/CreateBuildingCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Buildings/Commands/CreateBuilding/CreateBuildingCommandHandler.cs) |
| F18 | [src/Application/Properties/Hierarchy/Buildings/Commands/SetBuildingStatus/SetBuildingStatusCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Buildings/Commands/SetBuildingStatus/SetBuildingStatusCommandHandler.cs) |
| F19 | [src/Application/Properties/Hierarchy/Buildings/Commands/UpdateBuilding/UpdateBuildingCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Buildings/Commands/UpdateBuilding/UpdateBuildingCommandHandler.cs) |
| F20 | [src/Application/Properties/Hierarchy/Buildings/Queries/GetBuilding/GetBuildingQueryHandler.cs](../../../src/Application/Properties/Hierarchy/Buildings/Queries/GetBuilding/GetBuildingQueryHandler.cs) |
| F21 | [src/Application/Properties/Hierarchy/Floors/Commands/CreateFloor/CreateFloorCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Floors/Commands/CreateFloor/CreateFloorCommandHandler.cs) |
| F22 | [src/Application/Properties/Hierarchy/Floors/Commands/SetFloorStatus/SetFloorStatusCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Floors/Commands/SetFloorStatus/SetFloorStatusCommandHandler.cs) |
| F23 | [src/Application/Properties/Hierarchy/Floors/Commands/UpdateFloor/UpdateFloorCommandHandler.cs](../../../src/Application/Properties/Hierarchy/Floors/Commands/UpdateFloor/UpdateFloorCommandHandler.cs) |
| F24 | [src/Application/Properties/Hierarchy/Floors/Queries/GetFloor/GetFloorQueryHandler.cs](../../../src/Application/Properties/Hierarchy/Floors/Queries/GetFloor/GetFloorQueryHandler.cs) |
| F25 | [src/Application/Properties/Hierarchy/Floors/Queries/GetFloors/GetFloorsQueryHandler.cs](../../../src/Application/Properties/Hierarchy/Floors/Queries/GetFloors/GetFloorsQueryHandler.cs) |
| F26 | [src/Application/Properties/Hierarchy/HierarchyMutationAccess.cs](../../../src/Application/Properties/Hierarchy/HierarchyMutationAccess.cs) |
| F27 | [src/Application/Properties/Queries/GetProperty/GetPropertyQueryHandler.cs](../../../src/Application/Properties/Queries/GetProperty/GetPropertyQueryHandler.cs) |
| F28 | [src/Application/Properties/Rooms/Commands/CreateRoom/CreateRoomCommandHandler.cs](../../../src/Application/Properties/Rooms/Commands/CreateRoom/CreateRoomCommandHandler.cs) |
| F29 | [src/Application/Properties/Rooms/Commands/CreateRoom/CreateRoomCommandValidator.cs](../../../src/Application/Properties/Rooms/Commands/CreateRoom/CreateRoomCommandValidator.cs) |
| F30 | [src/Application/Properties/Rooms/Commands/SetRoomStatus/SetRoomStatusCommandHandler.cs](../../../src/Application/Properties/Rooms/Commands/SetRoomStatus/SetRoomStatusCommandHandler.cs) |
| F31 | [src/Application/Properties/Rooms/Commands/UpdateRoom/UpdateRoomCommandHandler.cs](../../../src/Application/Properties/Rooms/Commands/UpdateRoom/UpdateRoomCommandHandler.cs) |
| F32 | [src/Application/Properties/Rooms/Commands/UpdateRoom/UpdateRoomCommandValidator.cs](../../../src/Application/Properties/Rooms/Commands/UpdateRoom/UpdateRoomCommandValidator.cs) |
| F33 | [src/Application/Properties/Rooms/Queries/GetRoom/GetRoomQueryHandler.cs](../../../src/Application/Properties/Rooms/Queries/GetRoom/GetRoomQueryHandler.cs) |
| F34 | [src/Application/Properties/Rooms/RoomMutationAccess.cs](../../../src/Application/Properties/Rooms/RoomMutationAccess.cs) |
| F35 | [src/Application/Users/Commands/CreateUserAccount/CreateUserAccountCommandHandler.cs](../../../src/Application/Users/Commands/CreateUserAccount/CreateUserAccountCommandHandler.cs) |
| F36 | [src/Application/Users/Commands/CreateUserAccount/CreateUserAccountCommandValidator.cs](../../../src/Application/Users/Commands/CreateUserAccount/CreateUserAccountCommandValidator.cs) |
| F37 | [src/Application/Users/Commands/SetUserAccountStatus/SetUserAccountStatusCommandHandler.cs](../../../src/Application/Users/Commands/SetUserAccountStatus/SetUserAccountStatusCommandHandler.cs) |
| F38 | [src/Application/Users/Support/UserAccountDocuments.cs](../../../src/Application/Users/Support/UserAccountDocuments.cs) |
| F39 | [src/Application/Users/Support/UserAccountErrors.cs](../../../src/Application/Users/Support/UserAccountErrors.cs) |
| F40 | [src/Application/Users/Support/UserAccountMutationRunner.cs](../../../src/Application/Users/Support/UserAccountMutationRunner.cs) |
| F41 | [src/Application/Users/Support/UserAccountPolicy.cs](../../../src/Application/Users/Support/UserAccountPolicy.cs) |
| F42 | [src/Application/Users/Support/UserAccountValidationRules.cs](../../../src/Application/Users/Support/UserAccountValidationRules.cs) |
| F43 | [src/Infrastructure/Identity/Access/AccessService.AccountCreation.cs](../../../src/Infrastructure/Identity/Access/AccessService.AccountCreation.cs) |
| F44 | [src/Infrastructure/Identity/Access/AccessService.Assignments.cs](../../../src/Infrastructure/Identity/Access/AccessService.Assignments.cs) |
| F45 | [src/Infrastructure/Identity/Access/AccessService.Reset.cs](../../../src/Infrastructure/Identity/Access/AccessService.Reset.cs) |
| F46 | [src/Infrastructure/Identity/Access/AccessService.Roles.cs](../../../src/Infrastructure/Identity/Access/AccessService.Roles.cs) |
| F47 | [src/Infrastructure/Identity/Access/AccessService.cs](../../../src/Infrastructure/Identity/Access/AccessService.cs) |
| F48 | [src/Infrastructure/Identity/Access/RoleOutcomeTranslator.cs](../../../src/Infrastructure/Identity/Access/RoleOutcomeTranslator.cs) |
| F49 | [src/Infrastructure/Identity/Roles/ProtectedRoleValidator.cs](../../../src/Infrastructure/Identity/Roles/ProtectedRoleValidator.cs) |
| F50 | [src/Infrastructure/Identity/Users/IdentityOutcomeTranslator.cs](../../../src/Infrastructure/Identity/Users/IdentityOutcomeTranslator.cs) |
| F51 | [src/Infrastructure/Identity/Users/IdentityService.cs](../../../src/Infrastructure/Identity/Users/IdentityService.cs) |
| F52 | [src/Infrastructure/Identity/Users/UserAccountStore.cs](../../../src/Infrastructure/Identity/Users/UserAccountStore.cs) |
| F53 | [src/Web/Endpoints/Users.cs](../../../src/Web/Endpoints/Users.cs) |
| F54 | [src/Web/Infrastructure/ApiProblemDetailsDefaults.cs](../../../src/Web/Infrastructure/ApiProblemDetailsDefaults.cs) |

## Shared factory and stale-guard consumer trace

This appendix preserves call-site context for messages constructed centrally, especially resource names,
optional denial defaults, and stale guards. Calls are verbatim except collapsed whitespace.
The definition tables above contain every selected literal declaration; these consumers add no new
message definition. Reads and hidden-resource paths must retain their existing reason/null choice.

| Site | Existing call / rejecting guard |
| --- | --- |
| F01:12 | `ApplicationErrors.NotFound(resource, id, AuditReasonCode.TargetNotFound)` |
| F01:21 | `ApplicationErrors.Concurrency( message, denialReason: audit ? AuditReasonCode.AccessConcurrencyConflict : null )` |
| F05:183 | `ApplicationErrors.NotFound("AuditEvent", request.EventId)` |
| F05:206 | `ApplicationErrors.NotFound("AuditEvent", request.EventId)` |
| F07:43 | `ApplicationErrors.NotFound("Property", propertyId.Value)` |
| F07:120 | `AuditErrors.InvalidCursor()` |
| F07:142 | `AuditErrors.InvalidCursor()` |
| F09:15 | `RejectStaleRevision<TState>(string denialReason)` |
| F09:26 | `ApplicationErrors.Concurrency(denialReason: denialReason)` |
| F13:69 | `ApplicationErrors.NotFound( "Property", request.PropertyId, AuditReasonCode.TargetNotFound )` |
| F13:80 | `RejectStaleRevision<Property>( AuditReasonCode.PropertyConcurrencyConflict )` |
| F15:80 | `ApplicationErrors.NotFound( "Property", request.PropertyId, AuditReasonCode.TargetNotFound )` |
| F15:91 | `RejectStaleRevision<Property>( AuditReasonCode.PropertyConcurrencyConflict )` |
| F18:61 | `RejectStaleRevision<Building>( AuditReasonCode.BuildingConcurrencyConflict )` |
| F19:61 | `RejectStaleRevision<Building>( AuditReasonCode.BuildingConcurrencyConflict )` |
| F20:26 | `ApplicationErrors.NotFound("Building", request.BuildingId)` |
| F22:67 | `ApplicationErrors.NotFound( "Floor", request.FloorId, AuditReasonCode.TargetNotFound )` |
| F22:76 | `RejectStaleRevision<Floor>(AuditReasonCode.FloorConcurrencyConflict)` |
| F23:67 | `ApplicationErrors.NotFound( "Floor", request.FloorId, AuditReasonCode.TargetNotFound )` |
| F23:76 | `RejectStaleRevision<Floor>(AuditReasonCode.FloorConcurrencyConflict)` |
| F24:27 | `ApplicationErrors.NotFound("Floor", request.FloorId)` |
| F25:26 | `ApplicationErrors.NotFound("Building", request.BuildingId)` |
| F26:54 | `ApplicationErrors.NotFound("Property", propertyId, AuditReasonCode.TargetNotFound)` |
| F26:89 | `ApplicationErrors.NotFound("Building", buildingId, AuditReasonCode.TargetNotFound)` |
| F27:38 | `ApplicationErrors.NotFound("Property", request.PropertyId)` |
| F28:78 | `ApplicationErrors.NotFound( "Building", buildingId, AuditReasonCode.TargetNotFound )` |
| F28:98 | `ApplicationErrors.NotFound("Floor", floorId, AuditReasonCode.TargetNotFound)` |
| F30:57 | `RejectStaleRevision<Room>(AuditReasonCode.RoomConcurrencyConflict)` |
| F31:57 | `RejectStaleRevision<Room>(AuditReasonCode.RoomConcurrencyConflict)` |
| F33:34 | `ApplicationErrors.NotFound("Room", request.RoomId)` |
| F34:42 | `ApplicationErrors.NotFound("Room", roomId, AuditReasonCode.TargetNotFound)` |
| F34:70 | `ApplicationErrors.NotFound( "Building", selectedBuilding, AuditReasonCode.TargetNotFound )` |
| F34:90 | `ApplicationErrors.NotFound( "Floor", selectedFloor, AuditReasonCode.TargetNotFound )` |
| F38:18 | `UserAccountErrors.NotFound(userId)` |
| F38:23 | `UserAccountErrors.Concurrency()` |
| F39:9 | `ApplicationErrors.NotFound("User", id, AuditReasonCode.TargetNotFound)` |
| F39:12 | `ApplicationErrors.Concurrency(denialReason: AuditReasonCode.UserConcurrencyConflict)` |
| F40:36 | `UserAccountErrors.DuplicateLogin()` |
| F40:73 | `RejectStaleRevision<TOutcome>(AuditReasonCode.UserConcurrencyConflict)` |
| F44:45 | `AccessErrors.NotFound("User", userId)` |
| F44:308 | `AccessErrors.NotFound("User", userId)` |
| F44:360 | `AccessErrors.NotFound("User", userId)` |
| F44:435 | `AccessErrors.NotFound("User", userId)` |
| F44:441 | `AccessErrors.Concurrency("The User access changed. Reload and retry.")` |
| F44:468 | `AccessErrors.NotFound("Property", assignment.PropertyId)` |
| F44:490 | `AccessErrors.NotFound("Role", assignment.RoleId)` |
| F47:150 | `AccessErrors.NotFound("Property", propertyId)` |
| F47:183 | `AccessErrors.NotFound("Property", propertyId)` |
| F47:194 | `AccessErrors.NotFound("Property", propertyId)` |
| F47:508 | `AccessErrors.DuplicateRole()` |
| F47:543 | `RejectStaleRevision<TOutcome>( AuditReasonCode.AccessConcurrencyConflict )` |
| F46:38 | `AccessErrors.NotFound("Property", propertyId)` |
| F46:127 | `AccessErrors.NotFound("Role", roleId)` |
| F46:185 | `AccessErrors.NotFound("Role", roleId)` |
| F46:233 | `AccessErrors.Concurrency("The role changed. Reload and retry.")` |
| F48:19 | `AccessErrors.DuplicateRole()` |
| F48:24 | `ApplicationErrors.Concurrency()` |
| F50:20 | `UserAccountErrors.DuplicateLogin()` |
| F50:25 | `ApplicationErrors.Concurrency()` |
| F51:50 | `UserAccountErrors.NotFound(userId)` |
| F51:71 | `UserAccountErrors.NotFound(userId)` |
| F51:89 | `UserAccountErrors.NotFound(userId)` |
| F52:57 | `UserAccountErrors.NotFound(account.Id)` |
| F52:64 | `UserAccountErrors.Concurrency()` |

## Shared helpers and policy consumers

- `UserAccountValidationRules.AccountText` is used by create/update/status/reset validators.
  Preserve limits: displayName 200, profile.loginIdentifier 256, reason 500. Its guard requires
  nonblank trimmed-length text without control characters; it does not change the submitted value.
- `RequiredPassword` serves initial, current, and new password fields. It rejects null/empty
  only; whitespace remains accepted at this validation boundary. Identity owns strength checks.
- `UserAccountPolicy.LastActiveOwnerError` is consumed by
  `SetUserAccountStatusCommandHandler` with LastActiveOwner, and remains distinct from Access text.
- `AccessInputRules.Assignments` forwards extra-capability failures with the literal
  `extraCapabilities` key, not an automatically prefixed nested path.
- `PageRequestValidator<T>` is reused by module queries and direct Access listing. Access remaps
  Page/PageSize to page/pageSize. Other paths retain their existing case and ordering.
- `AuditFiltersValidator` is nested with an empty property override in both events/actors queries,
  retaining FromUtc/ToUtc. Invalid protected continuations use lowercase cursor.
- `AccessPolicy` and `RoleOutcomeTranslator` share the protected-Owner invariant wording and
  reason; they can reuse the same Access resource without moving policy into the translator.
- The inactive-parent and Room-ancestor messages are shared only within their existing semantic
  guards. Identical validation wording in create/update paths must preserve their different keys.

### Audit reason baseline

These are invariant persisted/internal values, not resource keys or new public error codes.
Preserve `AuditReasonCode` and all module-owned choices; reasons are not inferred from text.

| Member | Existing value |
| --- | --- |
| RoomDuplicateCode | room.duplicate_code |
| RoomConcurrencyConflict | room.concurrency_conflict |
| RoomLifecycleConflict | room.lifecycle_conflict |
| PropertyDuplicateCode | property.duplicate_code |
| BuildingDuplicateCode | building.duplicate_code |
| FloorDuplicateCode | floor.duplicate_code |
| PropertyConcurrencyConflict | property.concurrency_conflict |
| BuildingConcurrencyConflict | building.concurrency_conflict |
| FloorConcurrencyConflict | floor.concurrency_conflict |
| DuplicateRole | access.duplicate_role |
| AccessConcurrencyConflict | access.concurrency_conflict |
| UserCredentialRejected | identity.credential_rejected |
| UserDuplicateLogin | identity.duplicate_login |
| UserConcurrencyConflict | identity.concurrency_conflict |
| UserIdentityRejected | identity.identity_rejected |
| MissingCapability | access.missing_capability |
| GrantBeyondActor | access.grant_beyond_actor |
| UnknownCapability | access.unknown_capability |
| ProtectedOwner | access.protected_owner |
| LastActiveOwner | access.last_active_owner |
| SelfAssignment | access.self_assignment |
| TargetNotFound | access.target_not_found |
| InvalidAssignment | access.invalid_assignment |
| GlobalPropertyScopeRequired | access.global_property_scope_required |
| GrantBeyondPropertyScope | access.grant_beyond_property_scope |
| InactiveProperty | access.inactive_property |
| PropertyLifecycleConflict | property.lifecycle_conflict |
| HierarchyParentInactive | hierarchy.parent_inactive |
| HierarchyActiveDescendants | hierarchy.active_descendants |
| BuildingLifecycleConflict | building.lifecycle_conflict |
| FloorLifecycleConflict | floor.lifecycle_conflict |

## Intentional exclusions and nonliteral producers

| Producer/category | Observed behavior / disposition |
| --- | --- |
| Domain property entities, value objects, status parsing | Argument/invalid-state guards are diagnostic invariants; retain text and outcomes |
| Application Results and auditing internals | Constructor/invalid-access, audit contract/catalog, mutation executor/attempt, and missing-context diagnostics remain exceptions |
| Application logging, observability, startup option validation | Retain safe templates, metric descriptions, and configuration diagnostics |
| Infrastructure ApplicationDbContext and audit writer/context | Constraint/invariant diagnostics and append-only enforcement are not public response templates |
| PostgreSqlDatabaseExceptionClassifier and named constraints | Keep SQL states, recursive recognized-failure classification, exact constraint names, and unknown exception propagation |
| Infrastructure initialization and bootstrap | Setup errors, role/bootstrap labels, and sanitized logs are startup diagnostics, not request messages |
| Identity provider codes | DuplicateUserName/DuplicateEmail precede ConcurrencyFailure; role duplicate precedes concurrency then ProtectedOwnerInvariant |
| Identity password descriptions | Password-prefixed errors retain provider descriptions; PasswordMismatch maps to currentPassword; generic unknown descriptions are replaced |
| FluentValidation rules without WithMessage | Retain framework defaults: built-in rules and Must defaults, including hierarchy/Room/paging rules; not full localization coverage |
| No-message forbidden/unauthenticated guards | ApplicationError has no display message; Web/framework supplies title; preserve capability/scope/resource visibility and audit defaults |
| NotFound resource arguments | Property, Building, Floor, Room, User, Role, AuditEvent are canonical identifiers, not display translations |
| Web OpenAPI summaries/descriptions/security scheme | API documentation metadata is outside runtime error-message migration |
| Web Program/DependencyInjection startup failures | Preserve configuration/reset diagnostics and option validation; do not migrate as client errors |
| Web framework binding/auth/refresh/current-user/rate-limit/status-code paths | Retain existing Problem Details boundaries; do not add messages or exception-to-Result conversion |
| Web fallback ReasonPhrases | Framework-owned titles for unmapped statuses remain framework-owned |
| ServiceDefaults health responses | HTTP health status text derives from health-check state; operational probe contract, not business error catalog |
| AppHost and Shared | Hosting/UI labels and configuration/constants; no additional BHMS-owned business response message producer found |
| SQL, configuration keys, routes, status/capability/audit values | Protocol or business constants, intentionally untranslated |
| Versioned migrations and generated build output | Excluded from migration edits; current producer/model source reviewed instead |
| Access unused constants | Retain declarations; do not delete or present their wording as active guard behavior |
| ProtectedRoleValidator description | BHMS-owned adapter description, separate inventory row; preserve code and translator replacement behavior |

## Baseline test review and additions

Reviewed existing factory, Result, pipeline, validation, pagination, Users, Access, Audit,
Identity translator, and HTTP/OpenAPI test families in the three executed projects.
This establishes where coverage exists; it does not imply every inventoried text has an exact
assertion or that unit/in-process tests prove database behavior.

C0 added **17 parameterized test cases** and strengthened **two existing test bodies**:

| Test boundary | Change / compatibility gap covered |
| --- | --- |
| CreatePropertyCommandTests | Assert exact custom messages, lowercase field keys, ordering, and interpolated 500/2000 limits for the existing invalid-input scenario |
| UserAccountValidationTests | Assert identical password-presence messages under separate currentPassword/newPassword keys |
| IdentityOutcomeTranslatorTests | Three mixed-code cases, each tested in both input orders; preserve duplicate/concurrency/password precedence and exact safe message/reason |
| RoleOutcomeTranslatorTests | Three mixed-code cases, each tested in both input orders; preserve duplicate/concurrency/protected-Owner precedence and exact message/reason |
| ResultProblemDetailsTests | Seven observed framework-title precedence cases; four exact safe conflict-detail cases |

Existing tests additionally cover neutral factory defaults, optional versions, collection copying,
case-sensitive validation grouping/deduplication, authorization short-circuiting, cancellation,
password-description forwarding, safe unknown errors, private metadata exclusion, binding failures,
authentication, routes, and OpenAPI metadata.

Login message declarations and the active guard messages marked S remain source baselines.
No real SignInManager/database login was exercised by the new synthetic Result HTTP cases.
Do not claim that a test of a synthetic Result endpoint verifies a live account workflow.

## Commands and results

Commands ran locally on 2026-10-22. No restore was needed for the successful builds/test runs;
existing local tool/dependency assets were available. Test projects ran sequentially.

| Command | Observed result |
| --- | --- |
| `git status --short`, `git branch --show-current`, `git rev-parse HEAD`, staged/unstaged diff inspection | Baseline and pre-existing documentation work recorded above |
| Source sink searches and read-only string/call-site enumeration | 79 definition records; 94 declaration sites; 39 definition-source files; 64 shared/stale call sites |
| `dotnet --version` | 10.0.400 |
| `dotnet build BHMS_Backend.slnx -c Release --no-restore -v quiet` | Passed before and after baseline-test additions; 0 warnings, 0 errors |
| `dotnet test tests/Application.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 343; failed: 0; skipped: 0 |
| `dotnet test tests/Infrastructure.UnitTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 63; failed: 0; skipped: 0 |
| `dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build --logger 'console;verbosity=minimal'` | Passed: 84; failed: 0; skipped: 0 |
| CSharpier check of the five changed test files | Initially found one layout issue in CreatePropertyCommandTests; the other four were formatted |
| `dotnet csharpier format tests/Application.UnitTests/Properties/CreatePropertyCommandTests.cs` | Formatted that file only; whitespace-only correction after test execution |
| `dotnet csharpier check .` | Passed: 426 files |
| `dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes` | Passed: exit 0, no changes |
| `pwsh -File scripts/Test-Documentation.ps1` | Passed: 78 pages, 616 local targets, 0 errors, 0 warnings |
| `git diff --check` and explicit new-document whitespace/encoding inspection | Passed; plan/evidence are UTF-8 without BOM, LF, final newline, no trailing whitespace |

Total executed test cases: **490**, all passed, none skipped. The only edit to test source after
execution was the documented formatting correction; test behavior and production source were unchanged.

## C0 acceptance and limitations

- [x] Current branch, baseline commit, staging, and unrelated work inspected and preserved.
- [x] All discovered BHMS-owned response-message producers inventoried across existing backend layers.
- [x] Current text/templates, arguments, fields, kinds, explicit reasons, ownership, target accessors,
  and source/test evidence recorded.
- [x] Genuine shared messages distinguished from equal wording with different business meaning.
- [x] Existing test families reviewed; focused assertions added for material compatibility gaps.
- [x] Fresh Application, Infrastructure, and in-process Web baseline suites executed successfully.
- [x] Final documentation, braces, and diff verification recorded after all edits.

C0 migration inventory, executable baseline, and documentation verification are complete.
C1-C5 remain open. No resource has been introduced and no message has been migrated.

Not executed: Domain.UnitTests (no Domain change), Application.FunctionalTests,
Infrastructure.IntegrationTests, real PostgreSQL races/transactions/audit acceptance, live login,
frontend, CI, deployment, benchmarks, or translated-resource behavior. PostgreSQL execution is not
a C0 inventory gate and remains required by C4; there is no database behavior claim here.
