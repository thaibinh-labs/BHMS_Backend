# Audit read API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Audit / Web and query adapters |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-03 (localized rejection boundary; neutral references and recorded values unchanged) |

Implemented routes use the existing authenticated `/api/v1` API and Problem Details taxonomy. The implementation checklist is [here](../../archive/plans/audit-read-api-implementation-plan.md); execution evidence is [recorded separately](../../evidence/audit/audit-read-api-evidence.md).

The [shared audit core](../../architecture/audit-core-implementation.md) supplies filter metadata and visibility definitions to reads and validates new writes. It preserves this HTTP contract and the masked fallback for historical events; strict new-write checks do not reject historical reads.

Application returns safe DTOs; Web maps them to Request/Response contracts with default OpenAPI
schema names. Stored detail never maps directly to a response. See [result handling](../../architecture/result-handling.md).

## Routes and request behavior

| GET route | Result |
| --- | --- |
| `/api/v1/audit-events` | `AuditPageResponse<AuditSummaryResponse>` |
| `/api/v1/audit-events/{eventId}` | `AuditDetailResponse` |
| `/api/v1/audit-events/actors` | `AuditPageResponse<AuditActorResponse>` |
| `/api/v1/audit-events/filter-options` | Static action/resource/outcome/actor-kind code-label lists |

All four routes require authentication and current audit access. No POST/PUT/PATCH/DELETE audit routes exist. Responses are private and use `Cache-Control: private, no-store`.

List filters are `propertyId`, `actorId`, `actorKind`, `action`, `resourceType`, `resourceId`, `outcome`, `reasonCode`, `workflowReference`, `fromUtc`, `toUtc`, `limit`, and `cursor`. IDs must be nonempty UUIDs; codes/references are exact and case-sensitive, with whitespace trimmed on normalization. A resource ID requires its type. System actors cannot have an actor ID. Unknown well-formed codes return empty results; static metadata is not a historical-code allowlist.

Dates accept ISO-8601 timestamps with offsets and normalize to UTC. Supply both boundaries or neither. The start is inclusive; the end is exclusive. The end must be after the start; no 90-day or retention restriction is imposed.

- Central lists without dates default to the last seven days.
- Exact resource/workflow lists without dates include all recorded history up to the first request time.
- Event pages default to 50 and allow 1–100 items.
- Actor lookup accepts `propertyId`, paired dates, `search`, `limit`, and `cursor`; defaults are seven days and 20 items, maximum 50. Search matches current display names case-insensitively. Empty search is permitted and bounded.

## Cursor pagination

```json
{
  "items": [],
  "hasMore": false,
  "nextCursor": null,
  "effectiveFromUtc": "2026-10-05T00:00:00+00:00",
  "effectiveToUtc": "2026-10-12T00:00:00+00:00"
}
```

There is no count, page number, or random page jump. Event order is time descending, then UUID descending in PostgreSQL. Actor order is current display name then UUID ascending in PostgreSQL. `effectiveFromUtc` is null for full resource/workflow history.

For continuation, send only `cursor`, or repeat matching filters and limit. Effective dates and defaults are carried in the encrypted/authenticated cursor. Changed filters, reader, access revision, token purpose, or invalid protection return `400 validation_failed` with a `cursor` field error. An invalidated bearer can return `401` earlier. Changing a filter starts a new search.

The time boundary is not a transaction snapshot. Later commits of previously staged events may require refresh. Actor display-name changes can also change directory ordering; names are current values, not historical snapshots.

## Scope and field visibility

Current `GetPropertyScopeAsync(..., audit.read)` scope is applied in SQL before filtering and paging. Active protected Owner access can include platform events with null Property. Staff only receive events at currently authorized Properties. Membership/grants/role changes invalidate stale access; historical event capabilities do not authorize the reader.

No audit access returns `403 forbidden`. Missing/inaccessible events and explicitly inaccessible Properties return `404 resource_not_found`. A scoped actor/workflow/resource filter cannot expand access. Directory actor choices require an authorized event within the lookup range, include inactive accounts, and expose only ID/current display name/active status.

## Nested event summary and detail

The v1 list/detail identity response was replaced in a coordinated breaking change on 2026-10-25.
List `items[]` and detail `event` use the same `AuditSummaryResponse`:

```json
{
  "id": "11111111-1111-4111-8111-111111111111",
  "occurredAtUtc": "2026-10-25T08:00:00Z",
  "actor": { "kind": "User", "id": "22222222-2222-4222-8222-222222222222", "currentDisplayName": "Synthetic actor" },
  "action": "room.deactivate",
  "resource": { "type": "Room", "id": "33333333-3333-4333-8333-333333333333", "reference": "P101", "current": { "code": "P101", "name": null } },
  "property": { "id": "44444444-4444-4444-8444-444444444444", "current": { "code": "AB", "name": "Synthetic property" } },
  "outcome": "Succeeded",
  "reasonCode": null,
  "workflowReference": null
}
```

Actor/resource objects always exist; their IDs retain nullable historical semantics. Property is
null only for global events. A scoped event retains its Property ID even when `property.current`
is null. Current identity objects contain nullable `code` and `name`; entirely unavailable values
produce null. All members are emitted, including nullable values. Flat `actorKind`, `actorId`,
`actorDisplayName`, `resourceType`, `resourceId`, `resourceReference` and `propertyId` response
members are removed. Request filters retain those existing flat names.

`actor.currentDisplayName` is the current account DisplayName, including inactive actors. It is
available from scoped Audit evidence without administration or current actor membership. System,
unsupported/missing actors and blank names yield null; no login/email fallback is used. Unknown
historical User events retain this actor-name behavior. The existing distinct-ID actor query
excludes list lookahead and selects only ID/DisplayName, at most once per page/scoped detail.

`resource.reference` is the existing masked recorded reference. `resource.current` and
`property.current` are separately authorized current values; renames can change them on later reads.
They do not replace evidence, imply deletion when absent, or provide an event-time snapshot.
Current Property and hierarchy labels require `property.read`, persisted ownership matching the
event Property, and matching target/event IDs for Property targets. Rooms return code only.
Resource enrichment additionally requires an exact known action/resource definition, Succeeded,
a supported type and valid ID/context; denied, unknown, mismatched and unsupported targets return
null without target lookup. Current Property labels can resolve independently on visible events.

Global target User discovery requires protected Owner and `access.users.manage`. Property User
targets require `access.users.manage` and active target membership at that Property, checked in
identity SQL; inactive accounts remain eligible. User labels use DisplayName only. Global Role
targets require protected Owner and `access.roles.manage`, and include only shared defaults.
Property Role targets require `access.roles.manage` or `access.users.manage`, include shared defaults
and roles owned by the Property, exclude protected roles even in Owner Property context, and include
inactive roles. Role labels use DisplayName ?? Name; blank values normalize to null.

Identity queries are batched by six supported types (at most six additional SQL commands), with
Property reused for both scope and target. Target map keys include type/ID/event Property; no
cross-context reuse is allowed. Capability scopes are evaluated once per needed capability,
independently of repeated rows. Event counts, order, cursors and lookahead remain unchanged.
The final reader access-version recheck follows enrichment. This is not a transaction snapshot:
target membership removal committed before identity SQL hides the name; later concurrent changes
retain ordinary read-time consistency. Infrastructure faults/cancellation retain existing handling.

Detail retains `event`, `requiredCapability`, `changes`, `businessReason`,
`isBusinessReasonRedacted` and `traceId`. Historical actor access is now `actorAccessSnapshot`
with `kind`, nullable `id`, `roles`, `capabilities` and `isRedacted`. The old root `actor` and
`isActorAccessRedacted` are removed. The snapshot is recorded evidence, distinct from current naming.

`actorAccessSnapshot.isRedacted` is true when stored role labels or capability keys are withheld
or filtered, including unknown keys. Hidden labels remain empty strings, capability keys are omitted,
and stored role IDs remain available. An originally empty snapshot alone does not set the flag.
Changes retain `name`, `before`, `after`, `isRedacted`; redacted values are null. Reason/change flags
remain independent. Raw JSON columns are never exposed. `requiredCapability` remains the stored
value, never inferred from the action or current catalog.

Current producer policy:

| Producer/field | Reader visibility |
| --- | --- |
| Hierarchy create `Code`/`Status`; lifecycle `Status` | Authorized audit reader |
| Property update `Name`/minimized `Address`/`Description`; Building update `Name`; Floor update `Name`/`DisplayOrder` | Owner or current `property.read` |
| Hierarchy lifecycle business reason | Owner or current `property.manage` |
| Global account/bootstrap/assignment/reset fields | Owner only; null-Property event itself is Owner-only |
| Property member `RoleId`/`Grants` changes | Owner or current `access.users.manage` at that Property |
| Local role `Capabilities`/`IsActive` changes | Owner or current `access.roles.manage` or `access.users.manage` at that Property |
| Actor historical role labels/capability keys | Same role-read requirement above; known keys only; hidden labels remain blank with retained IDs |
| Hierarchy resource reference | Deactivate/reactivate producers only; create producers store codes in changes |
| Unknown action/field/reference | Values/reason/reference redacted, including for Owner |

Current account-profile audit stores only a changed marker, not raw profile values. Masking cannot reconstruct data excluded by the write path. Historical actor/resource/workflow IDs remain usable when names/references are absent; no event is rewritten to enrich it. Global cross-Property assignment events remain Owner-only even when a staff Property appears inside their changes.

Rules are allowlisted per exact action/resource pair. An undeclared field or business reason is redacted even for Owner. Minimized fields accept only their declared markers: Property Address/Description `set`/`unset`, account Profile `Created`, and DisplayName `Changed`. Unexpected before or after values redact the entire change. See [module policy definitions and extension checklist](../../architecture/audit-visibility-policy.md) for the complete matrix and verification.

## Neutral detail references and Access values

Detail adds `references`, always an array (empty when no supported visible references exist).
`changes[].name`, `before`, `after` and `isRedacted` remain unchanged; Before/After values are the
original masked recorded strings, never localized prose or reconstructed effective permissions.
There is no `changes[].access` or structured Before/After payload. No storage or writer change is
required. Reference metadata retains neutral English fallback labels; business names are returned
as stored. API rejection messages follow the shared [localized error contract](../api-error-contract.md).

Each reference has this language-neutral shape:

```json
{
  "type": "Role",
  "id": "22222222-2222-4222-8222-222222222222",
  "propertyId": "11111111-1111-4111-8111-111111111111",
  "current": { "code": null, "name": "Cashier" }
}
```

References are deduplicated by `(type, id, propertyId)` and sorted by type (ordinal), Property and
ID. Property references use their own ID as `propertyId`; Role references use the recorded assignment
or event Property; development-reset User references use null. A Role ID alone is not a safe lookup
key. `current` contains the existing nullable code/name projection, or null when unavailable or
undisclosed, without explaining which case occurred. IDs are already present in visible evidence.
Names are current values, not historical snapshots; clients must not translate entity names.

| Exact successful action / resource / context | Fields contributing references |
| --- | --- |
| `identity.user.create` or `access.user.replace` / User / global | `Assignments` |
| `access.property.replace` / User / Property | `RoleId` |
| `access.development.reset` / User / global | `DeactivatedStaffIds` |

The module-owned `AccessAuditReferenceEnricher` consumes only masked detail. It validates both sides
of each supported field before contributing any reference from that field. Hidden, malformed,
unknown, denied, mismatched and unsupported fields contribute none; another independent visible
field may still reference the same ID. Unknown capability keys with valid token syntax do not
invalidate otherwise valid assignment identity evidence.

Recorded Access encodings are a deliberate client contract:

| Field | Encoding |
| --- | --- |
| `Assignments` | `propertyId:roleId:extraCapabilities`, with assignments separated by `;` |
| `RoleId` | One nonempty GUID in `D` format; null preserves absence/clearing |
| `Grants`, `Capabilities`, assignment extra capabilities | Comma-separated capability keys; empty string means recorded empty collection |
| `DeactivatedStaffIds` | Comma-separated nonempty GUIDs in `D` format; empty string means recorded empty collection |

Null always preserves absence. GUID text has exactly 36 characters and may use either hex case;
lookups use ID equality. Zero GUIDs, empty list tokens, extra assignment separators, and duplicate
Property assignments are malformed. Capability tokens contain only ASCII letters/digits, `.`, `_`
or `-`; unknown keys remain evidence without guessed labels. Repeated capability/user entries are
retained in values, while lookup keys are deduplicated. These read rules do not loosen new-write
validation, which still requires the existing known capabilities and approved encodings.

Directory authorization remains separate from field visibility: Property names require
`property.read`; Role names require contextual `access.users.manage` or `access.roles.manage`,
matching ownership/shared-role eligibility and protected-Role exclusions; global reset User names
require global Owner administration and use DisplayName only. Inactive eligible entities can
resolve. Unrequested identities cannot supply labels. References for permitted recorded IDs remain
present with null `current` if label discovery is denied. Hidden values expose no references.

Extraction/lookup follows masking and precedes the final reader revision check. Queries are batched
by needed entity type, independently of assignment count, and use the existing sequential adapter.
These additional reference queries are separate from summary identity enrichment. Faults and
cancellation propagate normally. Current directory values retain ordinary read-time consistency;
the revision recheck withholds the full response on reader access change, not on directory rename.

The frontend owns Vietnamese wording, empty states, capability labels, current-name notices and
plain-text rendering through the common Before/After table. It uses only returned contextual
references, never an administration request or other cached entity names. Missing names use recorded
IDs without claiming deletion. Explicit grant removal does not prove loss of effective permission;
current Role mappings must never reconstruct historical access.

Older clients may ignore the additive field. New clients default a missing reference array to empty
and can render supported raw values with ID-only fallback. Malformed or older prose-formatted fields
retain opaque fallback on both sides, without sentence parsing. Detail cache keys are revised;
requests, list/actor/filter contracts and cursors are unchanged. Reference metadata does not vary
by request language; no migration, backfill or rewritten event is required. Backend/frontend rollback does not alter stored
evidence and can temporarily produce ID-only/raw display until both artifacts are aligned.
See the [local verification record](../../evidence/audit/audit-neutral-reference-evidence.md).

## Client integration

Synthetic request examples (replace IDs with authorized resources):

```http
GET /api/v1/audit-events?propertyId=11111111-1111-1111-1111-111111111111&outcome=Denied&limit=50
GET /api/v1/audit-events?resourceType=Building&resourceId=22222222-2222-2222-2222-222222222222
GET /api/v1/audit-events?fromUtc=2025-01-01T00:00:00Z&toUtc=2026-01-01T00:00:00Z
GET /api/v1/audit-events/actors?propertyId=11111111-1111-1111-1111-111111111111&search=Synthetic&limit=20
```

URL-encode the returned cursor when sending `?cursor=...`; treat its contents as opaque.

- Central Audit: default seven-day range; use explicit ranges for older history.
- Property history: `propertyId=P` includes events recorded at P, including child hierarchy and local access actions. It does not imply a descendant-resource search by arbitrary parent IDs.
- Building/Floor/User/Role target history: exact `resourceType` and `resourceId`.
- User activity: `actorId`; keep it distinct from target User history.
- Workflow chain: `workflowReference`; display only the returned scoped subset. Empty references do not imply complete workflow coverage.
- Remember prior page cursors for Previous navigation; reset on filter changes. Cancel superseded calls and load event detail only when opened.
- Use audit actor lookup rather than an administration-only User directory. Debounce typed actor searches; keep actor IDs as selection keys.
- Use `actor.currentDisplayName` for current event names. `/actors` remains the filter-selection
  directory; event names do not depend on opening or selecting the picker. Do not reuse stale
  cached labels when current identities are null.
- Do not persist or share user-specific audit responses across access changes. Cursor validation is not a replacement for request authentication.
- Use `actorAccessSnapshot.isRedacted` to label withheld historical access; do not present omitted capabilities as proof that the actor had no permissions. Local access values now require the current access-read capabilities described above, in addition to `audit.read`.

### Display labels and translation boundary

Filter metadata retains exactly `actions`, `resourceTypes`, `outcomes`, and `actorKinds`, each
containing `{ code, label }`. Action/resource labels are readable English fallback text (for
example, `{ "code": "room.update", "label": "Update room" }`); codes, membership, and code-based
ordering are unchanged. Outcome/actor-kind label wording is preserved. Labels are static and do
not contain event counts, directories, or current reader grants. These fallback labels do not vary
with request-language negotiation for API errors.

Clients translate stable codes into Vietnamese or another UI language and can use English labels
as fallback. Never filter or authorize by label text. Custom names/business reasons retain their
original content. Unknown historical codes remain searchable and use code fallback where current
metadata has no entry. Frontend adoption is separate from backend verification.

Illustrative summary fragment (other existing members are omitted here for brevity):

```json
{
  "actor": {
    "kind": "User",
    "id": "11111111-1111-1111-1111-111111111111",
    "currentDisplayName": "Nguyen An"
  },
  "action": "room.update"
}
```

List items and detail's `event` use the same summary shape. Before/after strings, change names,
resource references, and all redaction flags keep their existing semantics; no typed values,
additional metadata collections, reference-resolution objects, or persistence changes are included.

## Production index deployment

Migration `20261012080105_AuditReadIndexes` creates seven replacement/additional indexes concurrently before removing five prior indexes. Forward migration `AuditDeniedReadIndexes` adds two sparse-denial partial indexes after the measured baseline exposed a broad scan. It does not update/delete events or change the UUID primary key, constraints, or append-only trigger.

Generate a reviewed **non-idempotent, nontransactional** SQL artifact from the verified previous migration:

```powershell
dotnet ef migrations script UserAccountProfile AuditDeniedReadIndexes --project src/Infrastructure --startup-project src/Web --context ApplicationDbContext --configuration Release --no-build --output artifacts/migrations/audit-read-indexes.sql
```

Confirm the target database is at `20261007125152_UserAccountProfile` before using this artifact. Do not wrap it in `BEGIN`, a transaction-scoped runner, `psql --single-transaction`, or an idempotent `DO` block. Follow the existing deployment identity, secret configuration, backup, and migration runbook.

Before deployment, inspect long transactions, disk/WAL headroom, and `pg_stat_progress_create_index`. Concurrent builds avoid the ordinary write-blocking index build but still consume CPU/I/O and wait for transactions. Set the deployment command timeout for the measured dataset; runtime API timeouts are independent.

Interrupted-build recovery:

1. Stop concurrent migration runners and inspect `__EFMigrationsHistory`; do not change its rows manually.
2. Inspect `pg_index.indisvalid/indisready` joined to `pg_class` for the nine names listed in the implementation plan. Confirm definitions, not only names.
3. For each migration not recorded, remove only the indexes owned by that migration (seven replacement indexes for AuditReadIndexes; two Denied indexes for AuditDeniedReadIndexes), retaining indexes from already recorded migrations. Remove its partially created indexes with individually executed `DROP INDEX CONCURRENTLY IF EXISTS` statements, covering valid partial builds as well as invalid ones. Rerun the reviewed migration. This handles duplicate-name failures because generated CREATE statements do not use `IF NOT EXISTS`.
4. If interruption happened after some old indexes were removed, restore the prior access paths concurrently using their definitions from the previous model before a retry that needs to preserve availability. Do not use event-table update/delete or disable its trigger.
5. If the migration is recorded but indexes are invalid/missing, treat that as a forward repair deployment; do not roll history back by hand. Verify all nine final definitions and no invalid indexes afterwards.

The automated recovery test covers an uncommitted first index build, removal, retry, upgrade/reapply, schema rollback/reapply, retained records, and the append-only trigger. It does not emulate every operational failure during a long production build.

Persist ASP.NET Data Protection keys across restarts/instances using the deployment's existing protected key store/volume. All instances serving these cursors need the same application discriminator and protected key ring. Local profile keys are development behavior, not a production storage guarantee. Never store keys or connection secrets in source control.


## Coordinated v1 cutover

Deploy backend and frontend together; old loaded bundles cannot consume this response. Reload
clients and clear incompatible Audit caches. The frontend versions event/detail query keys.
Rollback both applications together. No data migration is needed. Local code/test completion does
not establish deployment or authenticated browser acceptance. See the
[nested v1 implementation plan](../../implementation/plans/audit-business-readability-plan.md).
