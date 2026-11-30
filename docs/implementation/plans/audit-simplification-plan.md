# Audit Redesign Plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Binh Vo |
| Authority | [DEC-087](../../../../BHMS_Specifications/00-foundation/decision-log.md#dec-087--ba-vai-trò-cố-định-chỉ-owner-quản-trị-quyền); [access simplification plan](access-simplification-plan.md) |
| Last reviewed | 2026-11-29 (delivered; approved by the owner on 2026-11-27) |
| Parent plan | [Access simplification](access-simplification-plan.md), group 9 |
| Design | Pipeline recording with declarative change capture (option B + C below), chosen by the owner on 2026-11-26 |
| Scope | Audit writing and reading in Application, Infrastructure and Web; `docs/integration/audit/audit-read-api-contract.md`; `docs/architecture/audit-*.md` |
| Created | 2026-11-26 |

## 1. Outcome

One audit model from command to viewer:

- A command declares the action it audits. Nothing else about auditing lives on the request.
- The pipeline records every outcome: the success event before commit, the denial event after
  rollback, from one recorder.
- Changed fields of domain entities are captured from a declarative map; a handler adds only what
  no entity holds (a computed value, a workflow reference) or marks a no-op.
- Audit readers use the access the request already read; masking follows the reader's role at the
  event's Property.

Source rules: MG-06 `REQ-AUDIT-001`–`009`, `BR-AUDIT-001`–`008`, `WF-AUDIT-001`–`002`,
`REQ-PRIVACY-006`, `BR-PRIVACY-006`, `AC-MG06-005`–`006`; DEC-087 (fixed roles); D3 of the parent
plan (access is read once per request).

Constraints:

- The audit HTTP routes and response shapes do not change, so the frontend is not affected. Only
  cursor validity changes (decision R1).
- Stored events are never rewritten (`REQ-AUDIT-004`). Each migrated operation must produce the
  same action, resource, Property, actor, capability, changes, reason, reference and workflow
  reference as before; a difference is allowed only when this plan names it.
- Events written before DEC-087 (role ids, role operations) stay readable.

## 2. Current model and why it is replaced

Measured on 2026-11-26: about 4,900 lines of audit source and 5,800 lines of audit tests for 45
operations; 39 handlers carry audit code; 9 snapshot types exist only to compute changed fields.

| Concern | Today | Problem |
| --- | --- | --- |
| What a command audits | `IAuditedRequest`, 4–5 members on each of 39 commands | Boilerplate: 32 repeat `AuditPropertyId => PropertyId`, all 39 return a null workflow reference |
| Guarding capability | `[Authorize]` and `AuditOperationDefinition.RequiredCapability` | Two sources, never compared |
| Success event | 41 handler calls to `AuditEventFactory.Succeeded` or `UserAuditEvents` | Operation, actor and Property passed by hand; a new command can forget it |
| Changed fields | Snapshot types and module `*AuditEvents` helpers | Diff code per module |
| Denial event | `AuthorizationBehaviour` and `TransactionBehaviour` | Two builders; the own-account resource rule exists in one only |
| Reader access | `AuditReadAccess`, two enrichers, detail handler | Up to five access reads per list request and eleven per detail request, all already known |
| Role-era history | Mixed with live definitions | `access.roles.manage` still offered as a capability |

Designs considered (production references in brackets):

| Option | Idea | Verdict |
| --- | --- | --- |
| A. Explicit calls, consolidated | Keep handler calls, share builders | Least risk, but snapshot and diff code stay and a success event can still be forgotten |
| B. Pipeline recording [AWS CloudTrail, ABP audit logs] | The pipeline records every audited request; the handler adds details | One recorder, nothing to forget; changed fields still computed by hand |
| C. Declarative change capture [ABP entity changes, Audit.NET EF provider] | Entity changes captured against a map | Removes snapshot code; records data, not intent, so it needs B |
| D. Domain events projected to audit | Aggregates raise events; a projector writes audit | Largest change; worth it only with a second consumer of domain events |
| E. Database capture [triggers, CDC] | Rows changed in the database | Rejected: no actor, reason or denials |

**Chosen: B + C.** B owns the event and its metadata; C supplies changed fields of domain entities.
D stays possible later: a projector could write through the same recorder.

## 3. Target architecture

### 3.1 Components

| Component | Layer | Responsibility |
| --- | --- | --- |
| `[Audited(action)]` | Application, on the command | Names the operation; optional `ResourceIsActor` for own-account commands |
| `AuditOperationDefinition` | Application, per module | Action, resource type, recorded fields and their visibility; `scope` (Property, the default, or Global), `reason` (`AuditReason.None`, `Optional(visibility)` or `Required(visibility)`), `reference` and `variableFields`. Loses `RequiredCapability` |
| `AuditField` factories | Application, shared | `Text` (optionally with allowed values), `Canonical`, `Presence`, `Integer`, `Identifier`, `Boolean` and `NameList`: each recorded value format and its check written once |
| `AuditEntity<T>` map | Application, per module | Per domain entity: which properties are recorded, how (mode, encoder), which property is the resource reference |
| `IAuditScope` / `AuditScope` | Application, scoped | Per request: captured entity snapshots, handler additions (`Resource`, `Change`, `Workflow`, `Skip`) |
| Change capture hook | Infrastructure, `ApplicationDbContext` | On `ChangeTracker.Tracked`, hands each mapped entity to the scope, which snapshots its recorded fields |
| `AuditRecorder` | Application | Builds every event: `Succeeded(request)`, `Denied(request, reason)`, `System(...)`; validates against the definition; writes through `IAuditEventWriter` |
| `IAuditEventWriter` | Infrastructure, unchanged | Stages success in the business context; writes denial in its own `AuditDbContext` |
| `AuditCatalog` | Application | Definitions by action, the command type and `[Authorize]` capability of each action; validated at startup |

Removed: `IAuditedRequest`, `IAuditService`, `ApplicationAuditService`, `AuditEventFactory`,
module `*AuditEvents` helpers, the snapshot types, `AuditResourceIsActor`,
`AuditOperationDefinition.RequiredCapability`, the per-module `For(action)` lookups and the
per-operation static properties.

Every module declares its audit the same way: one `XAuditDefinitions` class per resource type
holding its fields, its `AuditEntity<T>` map where one applies, and one `Definitions` list. Lookup
by action belongs to `AuditCatalog` only.

### 3.2 Writing a successful command

```text
TransactionBehaviour (command has [Audited])
  1. begin Serializable transaction
  2. handler runs; every mapped entity it loads or adds is snapshotted when EF starts tracking it
  3. handler returns success
  4. AuditRecorder.Succeeded(request):
       skip if the handler called audit.Skip()
       resource id   = audit.Resource(...) if set
                     else request.<ResourceType>Id if the command has it
                     else the single added entity of the resource's mapped type
       changes       = diff of the resource entity's snapshot against its current state,
                       restricted to the operation's recorded fields, plus audit.Change(...)
       actor         = ICurrentAccess.AuditActor
       Property      = resource id when the resource is a Property, else request.PropertyId
       capability    = the command's [Authorize] capability
       reason        = request.Reason, trimmed, when the operation allows a reason
       reference     = the map's reference property of the resource entity, when allowed
       workflow ref  = audit.Workflow(...) if set
       validate against the definition (as ValidatedAuditEvent does today)
       stage the event in the business context
  5. SaveChanges, commit hook, commit
```

The diff uses the entity instance in memory, so it does not matter whether the handler already
saved. An entity tracked as `Added` has a null before value for every field.

### 3.3 Writing a denial

```text
AuthorizationBehaviour: missing capability or hidden Property → AuditRecorder.Denied(request, reason)
TransactionBehaviour:   rejection with DenialReasonCode, after rollback → AuditRecorder.Denied(request, reason)

Denied(request, reason):
  resource id = actor id when [Audited(ResourceIsActor = true)], else request.<ResourceType>Id, else null
  Property    = request.PropertyId (or the resource when it is a Property)
  actor, capability as for success; no changes, reason text or reference (as today)
  written in its own context, after the business transaction is gone
```

### 3.4 Declaring changes

Each recorded field is declared once, on the entity, and selected by operations:

```csharp
// Module map: how a Room field is read and encoded.
public static readonly AuditEntity<Room> RoomAudit = AuditEntity.For<Room>(AuditResourceType.Room)
    .Reference(room => room.Code.Value)
    .Field(RoomFields.Code, room => room.Code.Value)
    .Field(RoomFields.Status, room => room.Status.ToCanonicalValue())
    .Field(RoomFields.CurrentRentalAmount, room => room.CurrentRentalAmount.Amount);

// Operation: which fields it records (unchanged names and visibility).
public IEnumerable<AuditOperationDefinition> Definitions =>
[
    new(AuditAction.CreateRoom, AuditResourceType.Room, [RoomFields.Code, RoomFields.Status]),
    new(AuditAction.UpdateRoom, AuditResourceType.Room,
        [RoomFields.TypeLabel, RoomFields.Area, RoomFields.CurrentRentalAmount, RoomFields.Capacity,
         RoomFields.BuildingId, RoomFields.FloorId],
        variableFields: true),
    new(AuditAction.DeactivateRoom, AuditResourceType.Room, [RoomFields.Status],
        reason: AuditReason.Required(s_manage), reference: true),
];
```

Field modes:

| Mode | Recorded | Used by |
| --- | --- | --- |
| Value | before and after, encoded | Code, Status, Name, DisplayOrder, Room details, BuildingId, FloorId |
| Marker | `set`/`unset` or `Changed` | Property Address and Description |
| Name list | the field's name inside one list field (`ChangedFields`) | Tenant profile, Contract terms |
| Derived | a value computed from the entity | Tenant `HasIdentityDocument` |

Recorded through `audit.Change(...)` by the handler, because no single entity holds the value:
Access `IsGlobalOwner` and `Assignments`, account fields (the account entity is an Identity type
outside Application), Tenant `PreviousDocumentNumber`, attachment `Side`, deposit `Method`,
Contract closure `RoomTarget`, and the onboarding workflow reference.

A handler calls `audit.Skip()` where a repeated request must not add a second success event:
unchanged Tenant update, Tenant already active or inactive, account status already set.

### 3.5 Reading

```text
[Authorize(AuditRead, PropertyCollection)] → ICurrentAccess.Scope (Property ids and the reader's role at each)
Handler → normalize filters and cursor → store reads with the scope applied first
        → projector masks each field by AuditReaderContext(IsOwner, role capabilities at the event Property)
        → enrichers show current names allowed by the scope and the Owner flag
```

- The end-of-request version check is removed (D3); `AuditReadAccess` only checks the request's
  scope.
- An Owner's explicit `propertyId` that does not exist returns 404 from one existence check.
- `PropertyScope` carries the reader's role per Property, filled by the membership query that
  already builds it; masking uses that role's capability mapping, so a Manager sees what it sees
  today.
- The identity and reference enrichers derive their three scopes from the scope and the Owner flag
  (`property.read` is held wherever `audit.read` is; account and access administration are
  Owner-only).
- Cursor version 2 carries the reader, purpose and filters, not the access version (R1).

### 3.6 Visibility

Requirements stay capability-based (`Owner`, `AuditReader`, `OwnerOrAnyCapability(...)`,
`Denied`). Under the fixed roles their effect equals two levels, Owner and audit reader, but the
capability form follows the role mapping if a role ever changes.

### 3.7 Role-era operations

The system is in development and its database is recreated, not migrated, so no audit event of the
editable-role model needs to stay readable (H1). The role-era operations
(`access.role.create`, `access.role.capabilities.set`, `access.property.replace`), the `Role`
resource type, their display labels, the role-id branch of the reference enricher and the Role
identity lookup are removed. `access.roles.manage` leaves the capability catalogue and the
capabilities list.

## 4. Decisions

| ID | Decision | Recommendation | Owner choice |
| --- | --- | --- | --- |
| W1 | Resource and Property by convention (`<ResourceType>Id`, `PropertyId`, `Reason` on the request) | Yes; an architecture test checks every audited command | Approved 2026-11-27 |
| W2 | No-op success | Explicit `audit.Skip()` in the four no-op paths; no automatic skip | Approved 2026-11-27 |
| W3 | Account and access changes | Recorded by the handler through `audit.Change`, not the map | Approved 2026-11-27 |
| R1 | Cursor binding | Drop the access version; cursor version 2; version-1 cursors return `validation_failed` on `cursor` | Approved 2026-11-27 |
| R2 | Masking role source | Role per Property in `PropertyScope` | Approved 2026-11-27 |
| V1 | Visibility form | Keep capability-based requirements | Approved 2026-11-27 |
| H1 | Role-era history | Remove the role-era operations, as the development database is recreated; retire `access.roles.manage` | Read-only definitions approved 2026-11-27; replaced by removal on 2026-11-29 |
| D1 | Definition shape | One `Definitions` list per module, `AuditField` factories, `AuditOperationDefinition` options reduced to `scope`, `reason`, `reference` and `variableFields` | Approved 2026-11-27 |
| O1 | Outcome wording | Keep `Denied` for every rejected sensitive command and no event for technical failures, as the API contract states; ask the specification owner whether `BR-AUDIT-002` wording needs an amendment | Approved 2026-11-27 |

## 5. Delivery

Each item is one commit. A group ends with the Application unit tests, the audit and module
functional test classes it touched, and, because the pipeline changes, the full suite.

### Group 1 — Parity safety net

- [x] 1.1 `AuditParityTests`: for every live operation, send the command through the pipeline and
  assert the stored event (action, resource, Property, actor, capability, changes, reason,
  reference, workflow reference) and one denial where the operation has one. It runs green on the
  current code before any change.
  - 2026-11-27: one scenario sends every live command, then replays each authorized command as an
    unassigned user; it adds the handler denials (active descendants, stale Contract version,
    unknown Room, self-assignment, wrong current password) and a Cashier missing capability. The
    stored events, with ids replaced by names, are compared with approved files next to the test,
    105 events plus the bootstrap Owner event. A mismatch writes a `.received.txt` file to diff.

### Group 2 — Recorder and declaration (B)

- [x] 2.1 `[Audited]`, `AuditCatalog` with the command, capability and convention checks, and the
  architecture test (W1).
- [x] 2.2 `AuditRecorder` with `Succeeded`, `Denied` and `System`; `IAuditScope` with `Resource`,
  `Change`, `Workflow` and `Skip`. Unit tests cover resource, Property, reason and reference
  resolution, skip, and every validation failure.
- [x] 2.3 Both behaviours record through the recorder; `IAuditedRequest` remains only as the
  fallback for commands not yet moved.
- [x] 2.4–2.8 Move modules one commit each: Properties (Property, Building, Floor, Room), Tenants,
  Contracts, Users, Access. Each command gets `[Audited]`; handlers replace their success call
  with `audit.Change`, `Resource` or `Skip` where needed; snapshot diffs stay until group 3.
  Parity tests stay green.
- [x] 2.9 Bootstrap Owner records through `AuditRecorder.System`.
- [x] 2.10 Remove `IAuditedRequest`, `IAuditService`, `ApplicationAuditService`,
  `AuditEventFactory`, `UserAuditEvents.Succeeded` and `RequiredCapability` on definitions.
- 2026-11-27: group 2 delivered. Differences from the design above, all keeping the stored events
  equal (the parity tests pass unchanged):
  - A command that both deactivates and reactivates declares
    `[Audited(deactivate, Reactivation = reactivate)]`; the catalog requires its `Reactivate` flag.
  - `AuditContractCatalog` is renamed `AuditCatalog` and receives the command types to register.
  - With `RequiredCapability` gone, validation checks only that an event's capability is known.
  - `audit.Skip()` covers six no-op paths: the four named in 3.4 plus unchanged Contract terms and
    unchanged Contract participants.
  - Tests inject audit failures through the event writer (`TestAuditEventWriter`), which replaces
    the test audit service.

### Group 3 — Change capture (C)

- [x] 3.0 One definition shape (D1):
  - `AuditOperationDefinition` takes `scope`, `reason` and `reference` in place of
    `requiresProperty`, `globalOnly`, `requiresReason`, `allowsReason`, `businessReason`,
    `hasSafeResourceReference`, `requiresReference` and `allowsReference`. In the current
    definitions 38 operations are Property-bound and 7 global; the role-era
    `access.role.capabilities.set` is neither and takes `Any` until group 5 removes it.
    `hasSafeResourceReference` always comes with `requiresReference`, and `allowsReference` is
    never set, so no stored event changes.
  - `AuditField` factories replace the repeated encoders and checks: canonical `Status` in four
    modules, `ChangedFields` in Tenant and Contract, and the number, identifier and boolean
    lambdas.
  - Every module exposes one `Definitions` list; the `For(action)` lookups, their frozen
    dictionaries and the per-operation static properties are removed, and tests resolve
    definitions through `AuditCatalog`.
  - Parity tests stay green with unchanged approved files.
- [x] 3.1 `AuditEntity<T>` maps and the `ChangeTracker.Tracked` hook into the scope; unit tests for
  value, marker, name-list and derived fields, added entities, and an entity tracked twice.
- [x] 3.2–3.4 Move Properties (Property, Building, Floor, Room), Tenants and Contracts to maps one
  commit each, deleting their snapshot types and `*AuditEvents` helpers. Users and Access keep
  recording through `audit.Change` (W3) and lose `UserAuditEvents`, `AccessAuditEvents` and the
  access snapshot in favour of the definitions' fields. Parity tests stay green.
- 2026-11-27: group 3 delivered with the parity approved files unchanged. Differences from the
  design above:
  - 3.0 landed as one commit: the constructor change reaches every module at once. A dump of every
    definition (flags, reason and field visibility for each capability, allowed values, and the
    value checks on sample inputs) was identical before and after.
  - `OneOf` is `Text` with allowed values; Room `Area` and `CurrentRentalAmount`, Tenant
    `HasIdentityDocument` and `PreviousDocumentNumber`, Contract `RoomTarget` and the access list
    fields keep their own encoders because their formats are not shared.
  - Snapshots live in `AuditScope` and survive the request-start reset, so an entity first loaded
    by a validator keeps its loaded values. A success rebases them on the saved values;
    `ClearTracking` drops them, and another instance tracked with the same id replaces a detached
    one. An owned value tracked after its owner in the same query takes the
    owner's snapshot again, because EF tracks the owner first.
  - The map also gives the resource reference (the code) for operations that carry one, so
    status handlers no longer pass it.
  - `IAuditScope.Changed(entity)` lists the mapped values that differ. Tenant and Contract
    updates use it to skip unchanged requests; the Contract update now applies the terms first
    and clears tracking when nothing differs, as the Tenant update already did.
  - `UserAuditMarkers` stays: an architecture test requires the `Created` and `Changed` markers
    to come from it. The bootstrap Owner changes moved to `UserAuditDefinitions.Bootstrapped`.

### Group 4 — Reading

- [x] 4.1 Role per Property in `PropertyScope` (R2); `AccessReaderTests` cover Owner, Manager and
  Cashier.
- [x] 4.2 The four audit queries read `ICurrentAccess.Scope`; remove `AuditReadAccess` and the
  version re-check.
- [x] 4.3 Detail masking from the scope; enrichers from the scope and the Owner flag.
- [x] 4.4 Cursor version 2 (R1).
- 2026-11-28: group 4 delivered. Differences from the design above:
  - `PropertyScope` keeps `PropertyIds` and gains `Roles` and `CapabilitiesAt(propertyId)`; the
    role per Property comes from the membership query that already built the scope. The checks
    live in `PropertyScopePolicyTests` (no `AccessReaderTests` class exists): Manager and Cashier
    roles, a Cashier Property outside the `audit.read` scope, and the Owner's global scope.
  - `AuditReadAccess` and `AuditReaderSession` stay as the thin per-query check: they read the
    request's scope instead of resolving access again, and the session has no access version.
    The check still rejects an empty scope and a Property outside it, and an Owner's explicit
    Property still needs the one existence read.
  - The session gives the enrichers their name scopes: Property names from the `audit.read`
    scope, User and Role names only to the Owner.
  - 4.2 and 4.3 landed as one commit, since the session type change reaches both; 4.4 landed
    first so the handlers no longer passed an access version to the cursor.
  - `AuditActorNameRaceTests`, which checked the removed end-of-request revision check, is
    deleted; `AuditReadTests` now shows a cursor surviving an access version change and a
    Manager removed from a Property losing its events on the next page.

### Group 5 — Role-era removal and close-out

- [x] 5.1 Remove the role-era operations and retire `access.roles.manage` (H1).
- [x] 5.2 Docs: `audit-read-api-contract.md` (cursor, access change), `audit-core-implementation.md`,
  `audit-visibility-policy.md`, the coding standard's write row, `docs/development/new-module.md`
  (how a new command audits).
- [x] 5.3 Record the result in the parent plan.
- 2026-11-29: group 5 delivered. The owner decided the same day that, while the development
  database is recreated rather than migrated, audit keeps no support for retired event formats;
  H1 changed from read-only definitions to removal. Differences from the design above:
  - Removed with the role-era operations: `AuditOperationScope.Any`, the `Role` resource type and
    its labels, the role-id branch of the reference enricher (assignment references are now
    Property-only, since assignments record the role by name) and the Role identity lookup.
  - Retiring the capability removes it from the Owner's recorded capability snapshot, so the parity
    approved file changed in exactly that: 53 actor lines lose `access.roles.manage`. Nothing else
    in the stored events changed.
  - Tests of role-era events are removed; actor-snapshot visibility is now tested on a Property
    event.
  - The capability catalog query, guarded by `access.users.manage` now, stays for the frontend.
  - The frontend still checks `access.roles.manage`; the parent plan's frontend group removes
    those checks.

## 6. Tests

| Kind | Kept | Rewritten | Added |
| --- | --- | --- | --- |
| Writing | `ValidatedAuditEvent` rules, append-only storage, denial in its own context, rollback leaves no success event | Handler unit tests that mocked `IAuditService` assert `IAuditScope` calls instead | Parity tests (1.1), recorder and capture unit tests, convention architecture test |
| Reading | Masking matrix, scope filtering, 404 rules, cursor tamper, purpose and filter mismatch | Tests expecting rejection after an access change | Version-1 cursor rejected; a Manager removed from a Property loses its events on the next page |

## 7. Effect on the parent plan

- Groups 1–8 are delivered and unaffected.
- Group 9 is this plan.
- Group 10 (frontend) is unaffected while the audit responses keep their shape; it checks that the
  frontend no longer depends on `access.roles.manage`.
- Group 11 (close-out) no longer covers audit docs or `access.roles.manage`.

## 8. Risks

| Risk | Mitigation |
| --- | --- |
| A moved operation records a different event | Parity tests written first and kept green on every commit |
| Implicit recording is harder to follow | The recorder is the only writer; `[Audited]` and the operation definition sit next to each other; the architecture test lists unaudited commands |
| Unifying definitions changes a field name or encoding | Field names and encoders move unchanged into the factories; the parity approved files must not change |
| An entity is tracked before the scope can snapshot it | The hook snapshots from request start, not from the handler; a test loads an entity in a validator |
| Identity saves on its own | Account fields are recorded by the handler (W3), not the map |
| Masking changes for some reader | Role-based capabilities equal today's; the masking matrix runs unchanged |
| An open cursor shows events the reader lost | Scope applies on every page; tested |
| Scope creep into Meter, Invoice, Payment | Out of scope; they use this model when built |
