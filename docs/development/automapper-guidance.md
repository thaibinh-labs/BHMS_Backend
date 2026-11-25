# AutoMapper contributor guidance

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-25 (Contract command results use the mapper) |

BHMS uses AutoMapper for mechanical, one-source DTO conversion. Profiles do not own authorization,
domain mutations, audit production, or reader-specific masking. Follow the [coding standard](coding-standard.md)
and the compatibility boundaries in the [adoption checklist](../archive/plans/automapper-implementation-plan.md).

## 1. Registration and ownership

AutoMapper 16.2.0 is centrally versioned in `Directory.Packages.props`. Application, Infrastructure,
and Web reference it; Domain does not. Web's `AddMappingServices` registers AutoMapper once using
the assemblies containing `IApplicationDbContext`, `ApplicationDbContext`, and `Program`.

Registration permits public destination constructors only. Startup calls
`AssertConfigurationIsValid()` immediately after building the host, before database initialization
or request handling. Do not create a new `MapperConfiguration` in a handler, adapter, or endpoint.

| Profile owner | Source → destination |
| --- | --- |
| Application / Properties | `Property` → `PropertyDto`, `PropertySummaryDto`, `PropertyStatusDto` |
| Application / Buildings | `Building` → `BuildingDto` |
| Application / Floors | `Floor` → `FloorDto` |
| Application / Tenants | `EmergencyContact` → `EmergencyContactDto`, `IdentityDocument` → `IdentityDocumentDto`; sensitive-field selection stays in `GetTenantQueryHandler` |
| Application / Contracts | `ContractTerms`, `ContractDeposit`, `ContractAttachment` → read DTOs; `Contract` → `ContractCreatedDto` / `ContractUpdatedDto`; `ContractDeposit` → `DepositRecordedDto`; the `GetContract` composition stays in the handler |
| Infrastructure / Identity | `ApplicationUser` → `UserAccountSnapshot` |
| Infrastructure / Audit reads | `AuditEvent` → `AuditSummaryDto`; `ApplicationUser` → `AuditActorDto` |
| Application / Audit metadata | Internal catalog options → `AuditFilterOptionsDto` / `AuditOptionDto` |
| Web / Audit | Web search requests → Audit queries; safe Audit DTOs/pages → Web responses after explicit Application masking |
| Web / Capability metadata | `CapabilityDefinition` → Web `CapabilityResponse` |
| Web / Tenants | Tenant DTOs and pages → Tenant Web responses |
| Web / Property hierarchy | Application Property/Building/Floor DTOs and pages → separate Web responses and `PageResponse<T>` |
| Web / User accounts | Web account inputs → commands/internal inputs; `UserAccountDto` → `UserAccountResponse` with Web-owned assignment contracts |
| Web / Access | Access DTOs, semantic Property access, and user pages → Web Access responses; assignment inputs reuse the existing null-preserving assignment map |

Profiles live under their owning module's `Mapping` folder, except Web's presentation profiles,
which live under `src/Web/Mapping`. A source type owned by Infrastructure must be mapped there,
not introduced as an Application dependency. Presentation-specific destinations belong to Web.

The account Web profile permits null collections so malformed null assignments remain visible to
Application validation. Preserve credential whitespace. OpenAPI uses the default schema identifiers
for Web contract types; verify changes with HTTP/OpenAPI contract tests.

## 2. Choose the conversion boundary

| Situation | Approach |
| --- | --- |
| Already materialized entity returned by a successful mutation | Inject `IMapper`; call `Map<TDestination>` at the existing return point after persistence/commit |
| EF read with a profile-backed DTO | Apply resource/scope predicates and filtering first, then ordering/paging, then `ProjectTo<TDestination>` immediately before async execution |
| Page-number list | Use the configuration overload of `ToPagedResultAsync<TSource,TItem>`; it validates, counts scoped rows, pages, projects, and executes sequentially |
| Mutation result needs a value that is not on the entity, such as the Property of a shared Tenant | Build the small result DTO in the handler (`TenantCreatedDto`, `TenantUpdatedDto`) |
| Query computes policy-derived fields | Retain an explicit expression projection and the existing pagination overload |
| Response combines multiple sources or reader permissions | Keep explicit composition in the owning use case or presentation code |
| Domain creation/update/status transition or Identity write | Keep existing factories, domain methods, and write adapter logic |
| Audit before/after snapshots, field changes, stored JSON, or redaction | Keep explicit audit factories, JSON reconstruction, and `AuditReadProjector` |

For a profile-backed list:

```csharp
return await query
    .OrderBy(building => building.NormalizedCode)
    .ThenBy(building => building.Id)
    .ToPagedResultAsync<Building, BuildingDto>(request, mapper.ConfigurationProvider, cancellationToken);
```

The caller still owns scope, relationship checks, filters, `AsNoTracking`, and unique ordering.
Never materialize an unbounded entity collection and map/filter it afterward. Do not count after
paging or filter a returned page in memory. See the [pagination guide](../integration/pagination.md) for defaults,
validation, consistency limits, and the separate Audit cursor contract.

`ProjectTo` builds an expression for EF; it does not make every .NET operation translatable.
Use expression-based member/constructor mappings and verify with Npgsql/PostgreSQL. Simple
output formatting may be evaluated in the final projection after narrow database field selection;
filters, counts, ordering, and limits must remain database operations. Do not use service-backed
resolvers or `AfterMap` to hide database reads or security decisions.

## 3. Add a module-owned profile

1. Confirm the destination and its fields are approved, and that the conversion is mechanical.
   Review nullable values, identifiers, revisions, and any sensitive source fields.
2. Add a public sealed `Profile` subclass with a public parameterless constructor under the
   owning module's `Mapping` folder. Declare only the needed one-way `CreateMap` pairs.
3. Let matching names/types map by convention. Configure differences explicitly, particularly
   constructor parameters of positional records. The existing Building profile uses:

   ```csharp
   CreateMap<Building, BuildingDto>()
       .ForCtorParam(nameof(BuildingDto.Code), option => option.MapFrom(source => source.Code.Value))
       .ForCtorParam(nameof(BuildingDto.Status), option => option.MapFrom(source => source.Status.ToCanonicalValue()));
   ```

4. No registration edit is needed for a profile inside the three scanned assemblies. For an
   approved new outer assembly, add the required project reference and an explicit marker type
   to the single Web registration. Do not scan all loaded assemblies or add Domain to the scan.
5. Inject `IMapper` only into consumers that need it. Reuse `mapper.ConfigurationProvider` for
   projections; retain cancellation and the current persistence/authorization boundaries.
6. Validate the profile independently and through production registration. Add exact-value and
   contract tests for changed output, runtime/projection parity where applicable, and real-provider
   query tests. Update direct construction in existing rollback/concurrency fixtures with the
   real registered mapper.

Do not add reverse entity mappings, generic mapper wrappers, reflection-based business mappers,
or `IMapFrom<T>` scanning conventions. Do not ignore destination members merely to make validation
pass. A convention-matched field still needs a deliberate API/privacy review; configuration
validation cannot establish that a new response field is appropriate or authorized.

## 4. Preserve existing semantics

- Codes use `BusinessCode.Value`, not its normalized representation or an implicit string conversion.
- Property/Building/Floor statuses retain canonical `active`/`inactive` values and the existing
  unknown-status rejection. Do not replace the conversion helper with enum `ToString()`.
- Map mutation responses after the existing SaveChanges/commit steps so PostgreSQL `xmin` versions
  are current. Do not use DTO mapping to assign versions or mutate tracked entities.
- Account login fallback is `UserName ?? Email ?? Id.ToString("D")`; display-name fallback adds
  `DisplayName` first. Empty strings remain empty strings.
- Audit actors use `DisplayName ?? ""`, independently of the account fallback. Their cursor
  ordering and continuation must use the same display-name representation.
- `AuditSummary` is a structural read document. `AuditReadProjector` still applies current-reader
  masking to public summaries/details. Never map `AuditStoredDetail` directly to `AuditDetail` or
  serialize persistence entities as an API response.
- Capability metadata calls `CapabilityCatalog.IsPropertyEligible`. Eligibility does not authorize
  a caller; the endpoint's existing access check remains before mapping.
- Multi-source account/access/current-user responses and protected-Owner query calculations remain
  explicit. Do not add intermediate wrapper models solely to force these through AutoMapper.

## 5. Verification and configuration

Use the commands and recorded acceptance evidence in the [checklist](../archive/plans/automapper-implementation-plan.md).
Application unit tests cover the Property hierarchy profiles; Infrastructure unit tests cover
Identity/Audit profiles; Web functional tests validate combined discovery, the Web profile, and
startup behavior. PostgreSQL tests verify projections and HTTP behavior through the real adapter.

When changing a projection, inspect and execute the generated SQL. Account snapshots must not
select credential columns; Audit summaries must not select stored detail payloads. Verify
scope/filter/order/limits, nullable values, current versions, empty pages, and cursor ties at the
appropriate test boundary. A LINQ-to-Objects test or valid configuration is not database evidence.

The optional `AutoMapper:LicenseKey` comes from existing secret providers; see
[configuration and secrets](../operations/configuration-and-secrets.md#6-automapper-license-and-configuration).
Do not commit or log the key, suppress license diagnostics, or claim real-license validation from
synthetic configuration tests. The application runs without an explicit key; actual valid-key
acceptance remains a separate external follow-up.

Repository `NuGet.Config` routes packages to official nuget.org and replaces inherited package
source mappings within this repository. Keep warning-as-error and dependency audit checks enabled.
The prerequisite MessagePack/cryptography security patches are explained in the checklist; do not
remove them simply because their APIs are not called directly by mapping code.
