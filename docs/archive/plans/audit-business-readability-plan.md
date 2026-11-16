# Audit business readability - nested v1 implementation plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | User-approved coordinated breaking v1 replacement; current Audit authorization and evidence contracts |
| Last reviewed | 2026-11-16 (closed and archived; cutover rehearsal deferred) |

> Closed on 2026-11-16. The nested v1 Audit contract is implemented in backend and frontend.
> The only open item, a controlled production cutover and rollback rehearsal, has no deployment
> to run against and is deferred to Stage 8 release hardening.

## Approved contract and scope

Replace flat summary identities with required actor, resource and nullable property objects.
The [coordinated plan](../../../../BHMS_Frontend/docs/archive/plans/audit-business-readability-plan.md) uses the same contract. This supersedes the additive
currentProperty/currentResource wire design and older-response omission fallbacks.

- actor: kind, nullable id, nullable currentDisplayName.
- resource: type, nullable id, nullable reference (recorded), nullable current (code/name).
- property: null for global events; otherwise id and nullable current (code/name).
- Keep id, occurredAtUtc, action, outcome, reasonCode and workflowReference scalar.
- List items and detail.event share this summary. Detail actor becomes actorAccessSnapshot
  (kind, id, roles, capabilities, isRedacted). Remove isActorAccessRedacted at the root.
- Preserve detail requiredCapability, changes, businessReason, isBusinessReasonRedacted and traceId.
- Preserve routes, flat request filters, page envelopes, cursor payloads, errors and no-store headers.
  Actor directory/filter options remain unchanged. No migration, producer or snapshot changes.

## Backend implementation and security

Application composes identities after scoped event selection and detail masking, before the final
reader access-version check. Exclude list lookahead; preserve actor-name enrichment separately.
Use one Audit-specific batch store operation, at most one identity query per nonempty supported
type (Property, Building, Floor, Room, User, Role), and capability scopes evaluated once per request.
Target result keys include resource type, ID and event Property; never reuse names across contexts.
EF operations on the shared context are sequential. Infrastructure projects narrow columns.

Current Property/hierarchy labels require property.read and matching persisted Property ownership;
Property targets must match the event Property. Room has code only. Current target labels require
Succeeded, an exact known catalog pair, valid nonempty ID/context and a supported type. Unknown,
denied, mismatched and unsupported targets remain null. System actor kind does not suppress targets.

Global User/Role reads require protected Owner and the respective management capability. Property
User targets require access.users.manage and active target membership in identity SQL; inactive
accounts remain eligible. Property Role targets require access.roles.manage or access.users.manage;
include shared defaults or roles owned by that Property, exclude protected roles, include inactive
roles. Global roles include only shared defaults. User labels use DisplayName only; Role labels use
DisplayName ?? Name. Blank labels normalize to null; objects with no usable values become null.
Missing labels never remove events or replace recorded evidence. Current labels are read-time data.
The reader revision check is not a target-membership snapshot; removal committed before identity SQL
must hide the target name. Infrastructure/authentication errors and cancellation retain existing paths.

## Frontend implementation

Require nested response schemas; migrate presentation, context validation, navigation, mocks and
fixtures. Keep request filters flat. Use only returned current labels; no cache/directory fallback.
Mark current labels explicitly, preserve recorded references and visible independent masking notices.
Version Audit query keys to prevent reuse of incompatible in-memory query data.

## Acceptance and coordinated release

- [x] Nested Web/OpenAPI mappings and removed-field assertions; shared list/detail summary.
- [x] Application eligibility, permission gates, lookahead and final revision tests.
- [x] PostgreSQL batching, membership/ownership, inactive/missing/renamed identities and P/Q isolation.
- [x] Frontend schema, context, presentation, mock/workflow and browser acceptance.
- [x] Publish canonical contracts and dated verification with exact environment limits.
- [ ] Controlled backend/frontend cutover, client reload and joint rollback rehearsal.

Run affected backend unit/Web and real PostgreSQL suites, CSharpier and documentation checks;
run frontend type/lint/boundary/unit/build/production and Audit browser checks. Record actual results
separately. Test evidence is not live deployment evidence. Existing loaded old bundles cannot consume
the new contract: deploy together, clear incompatible Audit caches and require reload. Rollback both
versions together. No deployment is performed merely by completing local implementation.

Local implementation and verification are complete; see [dated evidence](../../evidence/audit/audit-nested-v1-evidence.md).
Authenticated live journeys, deployment/client reload and paired rollback rehearsal remain pending.
