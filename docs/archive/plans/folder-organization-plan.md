# Folder organization plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | Owner approval on 2026-11-26 of an exception to the "Moves and renames" rule in the [coding standard](../../development/coding-standard.md) |
| Last reviewed | 2026-11-26 (delivered; tests run once after all moves, see Result) |

Groups three flat "catch-all" folders by concern, and splits the test projects' harness from their
suites. Moves only: no type, member or behavior changes.

Not in scope: splitting `AccessService` (about 2,000 lines over five partial files) and moving the
Access invariants out of `ApplicationDbContext.SaveChanges`. Both change code, not folders, and get
their own plan.

## Rules for every commit

- `git mv`, so history follows each file.
- The namespace follows the folder (`dotnet_style_namespace_match_folder`).
- A new namespace used across a project goes into that project's `GlobalUsings.cs`, instead of a
  `using` in every file. Web already does this for `BHMS_Backend.Web.Infrastructure`.
- Folder names avoid type and namespace names they would shadow: `ProblemDetails` (a framework
  type), `Endpoints` and `Contracts` (Web namespaces and the `Contracts` endpoint class).
- NUnit `[SetUpFixture]` classes stay in their project's root namespace, because a setup fixture only
  covers its own namespace and below: `FunctionalTestSetup` and `SharedWebHost` do not move.
- Documentation links to moved files are fixed in the same commit.
- Tier 2 per commit: build with 0 warnings, `dotnet csharpier check .`, and the test projects named
  in the commit.

## Result

Delivered 2026-11-26. By decision, each commit was built (0 warnings) and formatted, and the tests ran
once after all moves:

| Project | Result |
| --- | --- |
| Web.FunctionalTests | 245 passed, after one fix: `ContractValueArchitectureTests` named the old namespace of `OpenApiSecurityNames` in a string (fixed in its own commit) |
| Application.FunctionalTests | 506 passed |
| Infrastructure.UnitTests | 82 passed |
| Infrastructure.IntegrationTests | 42 passed |

`dotnet ef migrations has-pending-model-changes` reported no change after the EF configuration move.
Test counts match the counts before the moves. Only two current documents linked to moved files
(`identity.md`, `web-security-and-health.md`); evidence and archive pages keep their dated paths.

## Commits

### 1. `docs(development): allow the approved folder reorganization`

- Coding standard, "Moves and renames": add that a reorganization approved by the owner and recorded in
  a plan may move files on their own.
- Add this plan and its index entry.

### 2. `refactor(web): group the Web infrastructure by concern`

`src/Web/Infrastructure/` (21 flat files) becomes:

| Folder (namespace `BHMS_Backend.Web.Infrastructure.*`) | Files |
| --- | --- |
| `Errors/` | `ApiErrorCodes`, `ApiProblemDetailsDefaults`, `ApplicationProblemDetails`, `AuthenticationRequiredException`, `ProblemDetailsAuthorizationMiddlewareResultHandler`, `ProblemDetailsExceptionHandler`, `ProblemDetailsKeys` |
| `OpenApi/` | `ApiExceptionOperationTransformer`, `BearerSecurityOperationTransformer`, `BearerSecuritySchemeTransformer`, `OpenApiSecurityNames` |
| `EndpointGroups/` | `IEndpointGroup`, `EndpointRouteBuilderExtensions`, `MethodInfoExtensions`, `WebApplicationExtensions` |
| `Filters/` | `IdempotencyFilter`, `NoStoreFilter` |
| `Security/` | `ActiveAccountMiddleware`, `BrowserCorsOptions` (with `BrowserCorsPolicy` and `ConfigureBrowserCorsPolicy`), `SensitiveFieldJsonModifier` |
| root | `WebLogMessages` |
| unchanged | `Localization/`, `Messages/`, `RateLimiting/` |

- `src/Web/GlobalUsings.cs` gains the new namespaces; the test project gets the ones it uses.
- Docs: links in about 8 current documents (`identity.md`, `web-security-and-health.md`,
  `api-error-contract.md` and others) are updated.
- Tests: Web.FunctionalTests, Application.FunctionalTests (it references Web types).

### 3. `refactor(infrastructure): group the remaining EF configurations by module`

`src/Infrastructure/Data/Configurations/` keeps its module folders (`Contracts/`, `Occupancies/`,
`Properties/`, `Tenants/`); the 10 root files move:

| Folder | Files |
| --- | --- |
| `Access/` | `ApplicationRoleConfiguration`, `ApplicationUserConfiguration`, `ApplicationUserRoleConfiguration`, `PermissionDefinitionConfiguration`, `RolePermissionConfiguration`, `UserPropertyGrantConfiguration`, `UserPropertyScopeConfiguration` |
| `Audit/` | `AuditEventConfiguration` |
| `Common/` | `IdempotencyRecordConfiguration`, `PropertySequenceCounterConfiguration` |

- `ApplyConfigurationsFromAssembly` finds them wherever they live; the model does not change.
- Checks: `dotnet ef migrations has-pending-model-changes` reports none; Infrastructure.UnitTests and
  Infrastructure.IntegrationTests.

### 4. `test(application): separate the functional test harness from the suites`

`tests/Application.FunctionalTests/Infrastructure/` (30 files: harness and suites mixed) is removed:

| Folder | Files |
| --- | --- |
| `Support/` | `DatabaseLocks`, `DatabaseResetter`, `ResultTestAssertions`, `TestApp`, `TestAuditService`, `TestBase`, `TestCurrentUser`, `WebApiFactory` |
| `Access/` | `AccessAuditProducerTests`, `AccessAuditReferenceTests`, `AccessFailurePersistenceTests`, `AccessOutcomeContractTests`, `AccessTestSupport`, `CapabilityAuthorizationTests`, `PropertyDelegationContractTests`, `PropertyScopePolicyTests` |
| `Audit/` | `AuditActorNameRaceTests`, `AuditContractTests`, `AuditFoundationTests`, `AuditReadTests`, `HistoricalAuditFixture` |
| `Users/` | `IdentityTests`, `UserAccountTestClient`, `UserAccountTests`, `UserMutationPersistenceTests` |
| `Persistence/` | `DatabaseConfigurationTests`, `DatabaseMigrationTests`, `InfrastructureProjectionTests` |
| `Http/` | `LocalizationContractTests`, `WebSmokeTests` |

- `FunctionalTestSetup` stays at the root (setup fixture).
- `GlobalUsings.cs` gains `...FunctionalTests.Support`, replacing the `...FunctionalTests.Infrastructure`
  using in about 31 files.
- Tests: Application.FunctionalTests (test count must stay 506).

### 5. `test(web): separate the Web test harness from the suites`

`tests/Web.FunctionalTests/` (37 flat files) becomes:

| Folder | Files |
| --- | --- |
| `Support/` | `CollectingLogProvider`, `ObservabilityProbe`, `ProblemDetailsContractStartupFilter`, `ProblemDetailsWebApiFactory` |
| `Architecture/` | `ContractValueArchitectureTests`, `LayerReferenceTests`, `MappingConfigurationTests`, `MutationCompositionTests`, `ResultArchitectureTests` |
| `Modules/` | `AccessContractTests`, `AuditContractTests`, `AuditRouteTests`, `BuildingRouteTests`, `FloorRouteTests`, `PropertyResponseContractTests`, `RoomContractTests`, `TenantContractTests`, `TenantInputMappingTests`, `UserAccountContractTests` |
| `Errors/` | `ErrorMessagePresentationTests`, `HttpErrorMessageResourcesTests`, `LocalizedProblemDetailsTests`, `ProblemDetailsContractTests`, `ResultProblemDetailsTests` |
| `Requests/` | `EndpointAuthorizationTests`, `IdempotencyIntentTests`, `RequestBindingContractTests`, `UnknownMemberBindingTests` |
| `RateLimiting/` | `RateLimitCoverageTests`, `RateLimitingTests` |
| `Hosting/` | `AcceptLanguageUiCultureProviderTests`, `BrowserCorsOptionsTests`, `ObservabilityContractTests`, `RequestLocalizationTests`, `WebSecurityAndHealthTests` |
| root | `GlobalUsings`, `SharedWebHost` (setup fixture) |

- Tests: Web.FunctionalTests (test count must stay 245).

### 6. `docs(development): archive the folder organization plan`

- Plan to `complete`, archived to `archive/plans/`, with what was run.

## Risks

| Risk | Handling |
| --- | --- |
| A test silently stops running after a move | Compare the test count per project before and after each test commit |
| A setup fixture loses scope | Setup fixtures do not move |
| A shadowed name changes which type a file binds to | Folder names avoid existing type and namespace names; the build with 0 warnings confirms |
| Open branches conflict with the moves | Land the reorganization before other work branches from `main`; Git follows renames on rebase |
| Broken documentation links | Grep for each moved path in `docs/` in the same commit; `Test-Documentation.ps1` when `pwsh` is available |
