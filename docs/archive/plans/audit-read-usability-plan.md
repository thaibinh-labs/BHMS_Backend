# Audit read usability - minimal compatibility implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Audit / Application metadata, Infrastructure reads, and Web contracts |
| Authority | [Repository instructions](../../../AGENTS.md); [MG-06](../../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md); [DEC-074](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-074--editable-property-roles-and-delegated-administration); current source; user-directed scope reduction |
| Last reviewed | 2026-10-24 (C0-C4 completed; 973 affected-suite tests passed, including PostgreSQL acceptance) |

## 1. Outcome and scope decision

Improve Audit readability while retaining the existing API mechanism. This revision replaces
the earlier broad semantic-response plan. The initial backend increment has only two changes:

1. Improve English action/resource labels inside the existing filter metadata shape.
2. Add one nullable current actor name to the existing shared event summary.

The backend supplies authorized identity data and English fallback labels. The frontend owns
Vietnamese translation and locale formatting. Stable codes remain the filtering and integration
identifiers. A readable label is neither an authorization input nor a new business rule.

This completed checklist records the user-approved minimal backend delivery. The canonical
integration contract remains the released API authority; dated verification is
[recorded separately](../../evidence/audit/audit-read-usability-evidence.md). Frontend implementation,
deployment, and capacity claims remain deferred.

### Exact API delta

| Existing GET route | Planned response delta |
| --- | --- |
| `/api/v1/audit-events` | Add nullable `actorDisplayName` to each existing summary in `items` |
| `/api/v1/audit-events/{eventId}` | Add the same nullable member under `event`; all other detail members remain unchanged |
| `/api/v1/audit-events/actors` | No request, response, lookup, or pagination change |
| `/api/v1/audit-events/filter-options` | Improve `actions[].label` and `resourceTypes[].label`; preserve codes, ordering, collections, and the `{ code, label }` shape |

No new endpoint, query parameter, response wrapper, or API version is needed for this planned
additive field. Compatibility still requires tests; it is not guaranteed solely by calling
a change additive.

### Explicitly deferred

- `actorDisplay`, `propertyDisplay`, `resourceDisplay`, reference objects, and resolution-state models.
- Current Property/resource code/name enrichment and general User/Role/hierarchy reference resolution.
- `valueKind`, `valueDomain`, `beforeValue`, `afterValue`, typed value envelopes, and assignment decoding.
- New `reasonCodes`, `capabilities`, `fields`, or `valueDomains` metadata collections.
- New presentation provider interfaces, enrichment services, generic resolvers, or expanded read-store methods.
- Vietnamese backend resources, language negotiation, per-event repeated labels, and rendered UI sentences.
- Writer/producer changes, stored event rewrites, snapshots/backfills, migrations, retention, and new outcomes.
- Frontend implementation, i18n installation, UI redesign, live frontend acceptance, and deployment/capacity claims.

These deferred items are not follow-on checkpoints implicitly authorized by this plan. Revisit
a specific item only after identifying the affected workflow, existing data gap, smallest contract
delta, and applicable visibility requirement.

## 2. Sources, baseline, and compatibility boundaries

Use the [Audit API contract](../../integration/audit/audit-read-api-contract.md),
[audit core](../../architecture/audit-core-implementation.md),
[visibility policy](../../architecture/audit-visibility-policy.md),
[coding standard](../../development/coding-standard.md),
[contract-value ownership](../../development/contract-values-and-validation.md), and
[testing strategy](../../development/testing-strategy.md).

Source-confirmed baseline on 2026-10-24:

- `AuditSummaryResponse` / `AuditSummaryDto` contain actor identity but no actor name.
- Detail wraps the summary as `event` and separately exposes a masked historical actor access snapshot.
- `AuditContractCatalog` builds action/resource options using identical code and label values.
- The existing `/actors` directory already permits current display names of actors with scoped
  Audit evidence, including inactive accounts, without requiring account administration.
- Detail changes expose `name`, string/null `before` and `after`, and `isRedacted`.
- Event lists use scoped scalar reads and cursor pagination; details load stored evidence separately.

Relevant source areas are `src/Web/Contracts/AuditContracts.cs`,
`src/Application/Audit/AuditReadContracts.cs`, `AuditQueryHandlers.cs`,
`Visibility/AuditReadProjector.cs`, `src/Application/Common/Auditing/AuditContractCatalog.cs`,
and `src/Infrastructure/Auditing/AuditReadStore.cs`.

### Preserve without reinterpretation

- Every existing event/detail/directory member and evidence value, including casing, identifiers,
  raw before/after strings, null/empty distinctions, markers, and independent redaction flags.
- All four routes, request contracts, exact filters, status/error contracts, and GET-only behavior.
- Current `audit.read`, scope-first SQL, Owner-only global events, and final reader access-version checks.
- Cursor purpose/reader/access/filter binding, time/ID ordering, limits, date defaults, and exact
  resource/workflow history; do not add counts, page numbers, or a stronger snapshot guarantee.
- Historical actor role/capability snapshots, business reasons, safe recorded resource references,
  unknown-event masking, and inactive-actor directory behavior.
- Existing event persistence, mutation/audit atomicity, append-only protections, and no audit writes
  for reads or read rejections.
- `Cache-Control: private, no-store` and cancellation/exception handling.

The intentional exceptions are the new summary member and improved action/resource label text.
Outcome/actor-kind labels already contain readable English; retain their current wording.
Metadata codes, collection membership, and code-based ordering remain unchanged.

## 3. Minimal implementation design

### 3.1. Existing metadata shape, clearer English labels

Use the current `AuditOptionResponse { code, label }` and four metadata collections. Replace
code-like labels with explicit English descriptions, for example:

```json
{
  "code": "room.update",
  "label": "Update room"
}
```

- Cover every action and resource type derived from registered current Audit definitions.
  Do not turn metadata into a historical-code allowlist or change unknown-code filter behavior.
- Keep label mapping in the existing Audit metadata construction path. A small internal lookup
  backed by typed resources is sufficient; add no DI label service or presentation-provider framework.
- Add neutral English `AuditDisplayMessages.resx` with committed standard `.Designer.cs` accessors
  under Application Audit messages, following existing repository resource conventions.
- Reuse stable action/resource constants as mapping keys. Do not generate descriptions by splitting
  dotted codes, infer behavior from labels, or couple labels to error/exception text.
- English fallback text must remain English under `en` and `vi-VN` process UI cultures.
  Add no request locale or translations in this increment.
- Metadata remains static: no event-table aggregation, directory fetches, counts, or reader grants.
- Changing a label can be visible immediately in the current frontend because it uses API metadata.
  This is an intended wording change; Vietnamese presentation is covered by the future frontend plan.

### 3.2. One additive current actor field

Add `ActorDisplayName: string?` to `AuditSummaryDto` and `AuditSummaryResponse`, serialized as
`actorDisplayName`. Detail inherits it through its existing `event` summary.

Illustrative response fragment; all other existing summary members remain present:

```json
{
  "actorKind": "User",
  "actorId": "11111111-1111-1111-1111-111111111111",
  "actorDisplayName": "Nguyen An"
}
```

| Case | `actorDisplayName` |
| --- | --- |
| User actor with a usable current display name | Current `DisplayName`, preserved as stored |
| Inactive User actor with a usable name | Same current display name; inactivity does not hide historical participation |
| System actor, missing actor ID, unsupported actor kind, missing User row, or blank name | `null` |

Contract rules:

- The name is current at read time, not a name captured at event time. Document this invariant
  rather than introducing a source/status object. Renaming an actor may change this field on a later read.
- Preserve a usable name exactly; normalize only null/empty/whitespace-only names to null.
  Never substitute username, email, credentials, or other personal fields.
- Reuse the existing Audit directory disclosure policy: a name is eligible because the returned
  event is already within the reader's Audit scope. Do not require account administration or
  the actor's current Property membership; neither is required by the existing actor directory.
- Name resolution applies to scoped User actors even for unknown historical event definitions.
  It must not weaken the separate masking of unknown fields, references, reasons, or actor access.
- `null` makes no claim about whether a User was deleted, inaccessible elsewhere, or never named.
  Clients retain the existing system/actor-ID fallback; no resolution-state enum is added.
- The name does not authorize a reader, affect filtering/sorting, or replace historical access data.
  Name changes between separate list/detail requests are possible under the existing read consistency model.
- Preserve the existing raw `actorId` even if no name can be resolved.

### 3.3. Read-store-local bounded lookup

Implement name resolution inside the existing `AuditReadStore` methods. Keep `IAuditReadStore`
method signatures and handler/projector responsibilities unchanged; their summary DTO gains only
the new member. Add no `AuditReadEnricher`, `AuditValueProjector`, or generic reference operation.

List:

1. Execute the existing scoped, filtered, ordered, bounded scalar event query with `limit + 1`.
2. Take the first `limit` rows, collect distinct non-null User actor IDs, and issue at most one
   minimal no-tracking User projection selecting only ID/display name.
3. Populate the new summary member from that lookup. The extra lookahead row needs no name;
   it remains only the existing `hasMore`/continuation sentinel and is not returned to clients.
4. Continue through existing summary masking and final access-version revalidation.

Detail:

1. Read the event through existing `ScopedEvents`; return the existing not-found result when absent.
2. For a recorded User actor ID, use one ID-bounded scalar display-name query; otherwise skip it.
3. Populate the summary only. Keep detail deserialization, current-reader masking, and the final
   access-version check unchanged.

Use one small private adapter helper for shared name lookup if it reduces duplication. No current
role, membership, Property, resource, or capability reads are introduced by name enrichment.

Further constraints:

- Never run one User query per row, fetch the complete directory, or call `/actors` from the backend.
- Names are collected only from already-scoped events; client actor filters do not grant lookup access.
- Keep list SQL free of detail JSON, reasons, and historical actor snapshots.
- Missing actors must not remove events. Preserve page cardinality, ordering, cursor position,
  and all original summaries; an unavailable name is null.
- Keep a fixed maximum of one extra User query per event page and one per eligible detail.
  Repeated actors are deduplicated; empty/System-only pages require no extra query.
- Preserve cancellation and propagate actual database/provider faults through the existing exception
  boundary. Do not misrepresent an outage as a successful lookup of null names.
- Explicitly configure mapping/defaults so AutoMapper does not treat the new read-only name as an
  `AuditEvent` persistence member or require a navigation/model change.

## 4. Backend implementation checklist

The completed items below have implementation and acceptance evidence. Future work must continue
to separate code delivery from executed acceptance; a failed or unexecuted required check stays open.

### C0 - Baseline and compatibility inventory

- [x] Recheck branch/index/worktree, instructions, and current source; preserve unrelated changes
  and record the implementation baseline revision.
- [x] Confirm the exact response delta: one nullable summary field and changed English labels
  in two existing metadata collections; no other request/response additions.
- [x] Inventory registered action/resource codes and current option ordering; document intended
  label replacements without duplicating every producer in a manually maintained fixture.
- [x] Record baseline cases for known/unknown events, masking, System/missing/inactive actors,
  actor lookup, cursor behavior, and current HTTP/OpenAPI shapes.
- [x] Establish SQL capture that distinguishes existing event/access queries from the one planned
  name query; do not assume the event command will remain the last executed command.
- [x] Create/index dated implementation evidence under `docs/evidence/audit/` with actual baseline
  checks, revision, environment, and blockers. Plan revision checks are documentation evidence only.

**Exit:** baseline and the deliberately small contract delta are explicit; no deferred feature
has entered the implementation inventory.

### C1 - English labels in existing metadata

- [x] Add neutral English Audit display resources and committed standard Designer output;
  preserve existing error resources and all action/resource constants.
- [x] Connect explicit label lookup to existing catalog option construction with no new service,
  provider interface, collection, or dynamic database query.
- [x] Preserve option codes, membership, code ordering, outcome labels, actor-kind labels,
  endpoint authorization, and no-store headers.
- [x] Add discovery-based completeness tests for current action/resource definitions and a few
  independent exact code/label assertions; do not freeze an operation count.
- [x] Verify metadata remains English under `en` and `vi-VN`, and unknown historical event codes
  remain valid exact filter inputs rather than being rejected by the current label inventory.
- [x] Verify resource access, standard RESX headers, and direct `ResXResourceReader` source
  compatibility following the existing resource-check procedure.

**Exit:** labels are readable within the unchanged four-collection metadata response.

### C2 - Current actor name with bounded reads

- [x] Add nullable `ActorDisplayName` to the existing Application summary and Web response;
  update explicit mappings without changing `AuditChangeResponse` or historical `actor`.
- [x] Implement page-bounded, deduplicated name lookup inside the existing adapter, excluding
  lookahead-only actors; preserve the sentinel row and event query keys.
- [x] Implement detail lookup only after the event passes existing scope filtering; return null
  for System, absent, unsupported, missing, or blank-name cases.
- [x] Preserve inactive actor names and resolve unknown historical User actors consistently
  with the existing Audit directory policy, without new management/membership requirements.
- [x] Verify existing summary/detail masking and final reader access-version revalidation still
  run after the relevant name I/O; preserve cancellation and exceptional provider failures.
- [x] Prove null names do not remove events or overwrite any recorded identity/access/reference data.
- [x] Cover empty pages, repeated actors, System-only pages, actor rename, missing actor rows,
  blank names, and lookahead boundaries with focused tests.

**Exit:** the only new per-event data is a nullable current name, with no N+1 queries or additional
entity/permission-resolution framework.

### C3 - HTTP and PostgreSQL acceptance

- [x] Assert serialized list `items[].actorDisplayName` and detail `event.actorDisplayName`,
  including null cases, and the Web-owned runtime OpenAPI nullable-string schema.
- [x] Compare all pre-existing event/detail/directory fields against baseline expectations;
  compare metadata excluding only its intentionally changed action/resource label text.
- [x] Verify the same summary name semantics in list/detail; actor renames change current names
  without changing stored events. Document that independent requests are not one snapshot.
- [x] Assert all four routes remain authenticated GET-only endpoints with existing request
  shapes, errors, cache headers, redaction flags, and no read-triggered audit writes.
- [x] Verify Owner/global and staff/two-Property boundaries on real PostgreSQL; no actor names
  from unreturned out-of-scope events can be obtained through actor/workflow/resource filters.
- [x] Verify audit-only readers can see eligible actor names without account administration,
  inactive actors remain resolvable, and inactive/revoked readers remain denied.
- [x] Change reader access during the added lookup and verify the existing final version check
  rejects stale-authority responses; test adapter failure/cancellation without masking outages.
- [x] Capture SQL at event limits 1, 50, and 100: at most one extra User query, none for
  empty/System-only pages, no per-row query, no whole-directory fetch, and no lookahead-only ID.
- [x] Verify list SQL still avoids detail JSON, totals/count scans, and OFFSET; cursors,
  ordering, defaults, exact history, and missing-actor page cardinality remain unchanged.
- [x] Run affected Application unit, Web functional, PostgreSQL functional/integration suites;
  record executed bodies and environment limitations instead of reusing historical totals.

**Exit:** fresh HTTP and real-adapter evidence establishes the narrow response change and preserved
security/pagination mechanisms. Mock or unit results alone do not close PostgreSQL acceptance.

### C4 - Documentation and backend handoff

- [x] Update the canonical Audit contract with the one new field, current-name semantics,
  null behavior, intentional label wording changes, and unchanged endpoint/schema boundaries.
- [x] Document a minimal list/detail example and the existing `{ code, label }` translation
  handoff. Add neither a new metadata artifact pipeline nor an unreleased semantic schema.
- [x] Update this checklist and index dated evidence only for completed work; leave frontend,
  live integration, deployment, and performance acceptance explicitly separate.
- [x] Review the diff: no new endpoints, filters, metadata collections, typed values, resolver
  services, producer changes, persistence fields, migrations, or unrelated cleanup.
- [x] Run repository checks below and record exact results. Confirm release sequencing:
  existing consumers retain old fields, while future frontend adoption must handle older
  backends that omit the name; English label changes are already observable.
- [x] Confirm rollback only removes the new read field/restores label wording and requires no
  event rewrite or database rollback. Do not claim strict-client compatibility without tests.

**Exit:** the minimal backend increment is independently reviewable, with documented limits and
a short frontend direction rather than an expanded cross-repository delivery scope.

## 5. Verification and evidence

During implementation, use focused tests while iterating. Before final backend acceptance, build
once and run the affected suites sequentially. Restore dependencies/tools when required. Domain
and Infrastructure unit suites are added if production changes actually reach those boundaries.

```powershell
dotnet build BHMS_Backend.slnx -c Release --no-restore
dotnet test tests/Application.UnitTests -c Release --no-restore --no-build
dotnet test tests/Web.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Application.FunctionalTests -c Release --no-restore --no-build
dotnet test tests/Infrastructure.IntegrationTests -c Release --no-restore --no-build
dotnet csharpier check .
dotnet format style BHMS_Backend.slnx --diagnostics IDE0011 --severity info --no-restore --verify-no-changes
pwsh -File scripts/Test-Documentation.ps1
pwsh -File scripts/Test-Documentation.Tests.ps1
git diff --check
```

PostgreSQL suites require the documented Docker/Aspire environment. Record whether test bodies
actually executed; test discovery, host startup, skipped tests, and environment-blocked runs are
not PostgreSQL acceptance. Benchmarking and production capacity are outside this plan.

For new RESX sources, also run the direct Windows/.NET Framework `ResXResourceReader` probe in
[resource verification evidence](../../evidence/error-messages/centralized-error-messages-c4-evidence.md).
SDK compilation alone does not prove source/editor compatibility.

Each implementation checkpoint records source revision, commands/filters, actual outcomes,
SQL-query observations where relevant, and unresolved blockers in dated evidence. Do not count
documentation checks for this plan as backend implementation verification.

## 6. Frontend direction only and remaining limits

The future frontend plan should:

- Own Vietnamese labels in a centralized Audit resource/resolver, keyed by stable existing codes.
  Prefer Vietnamese translation, then English API label, then a safe code-based fallback.
- Read `actorDisplayName` when supplied; retain existing System/ID fallback for null names
  and older backends. Do not require actor-picker selection to display available names.
- Translate known field names, statuses, outcomes, and minimized markers using presentation
  knowledge; preserve original custom names, raw values, reasons, and redaction distinctions.
- Keep existing selected-Property context and safe recorded resource references. Current resource
  UUID fallbacks remain until a separate inventory justifies a small targeted addition.
- Keep packed assignment/identifier histories as an explicit usability limitation for now.
  The backend does not ask the frontend to parse storage delimiters as a workaround.
- Preserve current actor/access-revision/Property cache boundaries and plan frontend schema,
  fallback, mock/browser, and live integration acceptance separately.

This increment does not make every historical value human-readable. It addresses current actor
identity and code-like action/resource labels with minimal API change. Complex Access history,
resource/Property enrichment, and typed changes require separate evidence-driven scope decisions.

## 7. Status

| Item | Current status |
| --- | --- |
| Plan scope | Revised on 2026-10-24 to existing metadata labels plus one nullable actor name |
| Backend C0-C4 implementation/acceptance | Complete: all 35 checklist items closed; deferred scope remains excluded |
| Backend build/unit/HTTP/PostgreSQL verification for this increment | Release build passed; Application unit 394, Web functional 121, Infrastructure unit 69, PostgreSQL adapter 34, PostgreSQL application 355 passed |
| Plan/documentation verification | Documentation/resource/formatting checks and final diff review recorded in the evidence |
| Frontend implementation and acceptance | Deferred to a separate plan |
| Extended semantic contracts/reference resolution | Removed from this implementation scope; not implicitly approved future checkpoints |
| Deployment, benchmarks, production capacity | Outside this increment |
