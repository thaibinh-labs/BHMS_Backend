# Audit read API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Audit / Web and query adapters |
| Authority | [Repository instructions](../../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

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

Summary fields are `id`, `occurredAtUtc`, `actorKind`, `actorId`, `action`, `resourceType`, `resourceId`, `propertyId`, safe `resourceReference`, `outcome`, `reasonCode`, and `workflowReference`. They exclude JSON payloads and business-reason text.

`AuditDetail` wraps that summary as `event`, with `requiredCapability`, historical `actor`, classified `changes`, `businessReason`, `isBusinessReasonRedacted`, `traceId`, and `isActorAccessRedacted`. Changes contain `name`, `before`, `after`, and `isRedacted`; redacted values are null. The response never exposes raw JSON columns.

`isActorAccessRedacted` is an additive detail flag introduced on 2026-10-13. It is true when stored role labels or capability keys are withheld or filtered, including unknown keys. Hidden labels are empty strings, capability keys are omitted, and stored role IDs remain available. An originally empty snapshot alone does not set the flag. This flag does not cover the independent change/reason redaction indicators.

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
- Do not persist or share user-specific audit responses across access changes. Cursor validation is not a replacement for request authentication.
- Use `isActorAccessRedacted` to label withheld historical access; do not present omitted capabilities as proof that the actor had no permissions. Local access values now require the current access-read capabilities described above, in addition to `audit.read`.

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
