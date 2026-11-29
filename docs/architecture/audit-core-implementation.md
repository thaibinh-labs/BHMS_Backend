# Audit implementation

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-29 (pipeline recording, entity maps, scoped reads) |

Business authority remains [MG-06](../../../BHMS_Specifications/01-domain/user-permission-audit-specification.md)
and DEC-074. Read authorization and masking follow [the visibility policy](audit-visibility-policy.md);
public endpoints follow [the read contract](../integration/audit/audit-read-api-contract.md). The
design and its delivery are recorded in the
[audit redesign plan](../implementation/plans/audit-simplification-plan.md).

## Writing

```mermaid
flowchart TD
    C["Command: [Audited(action)] and [Authorize(capability)]"] --> A[AuthorizationBehaviour]
    A -->|missing capability or hidden Property| D[AuditRecorder.Denied]
    A --> T[TransactionBehaviour]
    T --> H[Handler: business change, IAuditScope additions]
    H --> T
    T -->|success, before SaveChanges| S[AuditRecorder.Succeeded]
    T -->|rejection with a reason code, after rollback| D
    E[ChangeTracker.Tracked] --> M[AuditScope snapshots of mapped entities]
    M --> S
    S --> V[ValidatedAuditEvent against AuditCatalog]
    D --> V
    V --> W[IAuditEventWriter]
    W --> B[Succeeded: staged in the business transaction]
    W --> N[Denied: own AuditDbContext]
```

| Component | Responsibility |
| --- | --- |
| `[Audited(action)]` on the command | Names the operation. `Reactivation` names the reactivate action of a command with a `Reactivate` flag; `ResourceIsActor` marks own-account commands |
| `AuditedCommand` | Reads the command by convention: `<ResourceType>Id`, `PropertyId`, `Reason` (trimmed, blank is none), the `Reactivate` flag and the one `[Authorize]` capability |
| `*AuditDefinitions` per resource | Fields with their visibility and encoding, the entity map where one applies, and one `Definitions` list of operations |
| `AuditOperationDefinition` | Action, resource type, recorded fields, `scope` (`Property` or `Global`), `reason` (`AuditReason.None`, `Optional` or `Required` with its visibility), `reference` and `variableFields` |
| `AuditField` factories | `Text` (optionally with allowed values), `Canonical`, `Presence`, `Integer`, `Identifier`, `Boolean` and `NameList`; fields with an unshared format keep their own encoder |
| `AuditEntity<T>` map | Which values of an entity are recorded: `Field` (before and after, encoded), `Names` (the names of changed members in one list field) and `Reference` (the safe code) |
| `AuditScope` / `IAuditScope` | Per request: snapshots of mapped entities and the handler's additions (`Resource`, `Change`, `Workflow`, `Skip`, `Changed(entity)`) |
| `AuditRecorder` | Builds every event (`Succeeded`, `Denied`, `System`), validates it and hands it to the writer |
| `AuditCatalog` | Definitions by action and resource type, entity maps and the declared commands; validated once at startup |
| `ValidatedAuditEvent` | Rejects unknown operations, bad metadata, undeclared or duplicate fields and badly encoded values; freezes a private copy |
| `Infrastructure/Auditing/AuditEventWriter.cs` | Adds the UUID v7 id, UTC time and trace id, then stages a success in the business context or writes a denial in its own context |

### Declaring a command

A transactional command carries `[Audited(action)]`; an architecture test fails for any that does
not. The resource is the command's `<ResourceType>Id`, or the id the handler gives with
`audit.Resource(id)` when the command creates it, or the current user for own-account commands. The
Property is the resource itself for Property events and the command's `PropertyId` otherwise. The
reason comes from the command's `Reason` when the operation records one; the catalog rejects a
command whose `Reason` does not match its operation.

### Recording changes

Persistence hands every entity it starts tracking to `AuditScope`, which keeps a snapshot of each
mapped one. The first snapshot of an instance wins, so an entity loaded by a validator keeps its
loaded values; another instance with the same id replaces a detached one; an owned value tracked
after its owner in the same query takes the owner's snapshot again. `ClearTracking` drops the
snapshots, and a success rebases them on the saved values.

At success the recorder compares the resource's snapshot with its current values and records every
mapped field the operation lists, followed by the handler's own changes. An added entity records
each listed field from null. Values no single entity holds stay with the handler: account and access
changes (Identity saves on its own), Tenant `PreviousDocumentNumber`, attachment `Side`, deposit
`Method`, Contract closure `RoomTarget` and the onboarding workflow reference.

A handler calls `audit.Skip()` where a repeated request must not add a second success event, such as
an unchanged Tenant or Contract update, a Tenant already in the requested state or an account status
already set. `audit.Changed(entity)` tells it which mapped values differ.

### Write rules

Every new event must match a registered operation. Successful
events need a resource id and no denial code; Property operations need a Property and global ones
must not have one. Denials need a bounded reason code and carry no changes, business reason or
reference. Fixed-field operations record their whole field set; `variableFields` operations record
any subset, including none. Nullable `RoleId` and `DisplayOrder` can be cleared; other fields need a
non-null after value.

Fields own their encoding: presence fields become `set`/`unset`, account profile markers are
`Created`/`Changed`, booleans `True`/`False`, identifiers use `D`, numbers use the invariant culture,
and capability, identifier and assignment lists keep their sorted formats. Presence fields compare
raw values, so a replaced address still records `set -> set`.

An invalid event raises `AuditContractViolationException`, a programming error that returns the
generic 500 and logs only the violation category. A failed success audit stops the business change
from committing.

### Transactions

`TransactionBehaviour` runs each transactional command in one Serializable transaction with one
attempt. The success event is staged before `SaveChanges`, so it commits with the business data.
Anything else rolls back and clears tracking; a business rejection that carries a reason code is then
written as a denial in its own context. A write conflict returns `409 concurrency_conflict` without a
denial. Malformed input, cancellation and unexpected failures never become denial events. See
[result handling](result-handling.md).

Audit events are append-only: both EF contexts reject modified or deleted events, and a PostgreSQL
trigger rejects direct `UPDATE` and `DELETE`. Historical actor and resource ids have no foreign key to
live rows.

## Reading

```text
Application/Audit/
  Queries/        GetAuditEvents, GetAuditActors, GetAuditDetail, GetAuditFilterOptions
  Pagination/     cursor document, purposes, codec port
  Visibility/     AuditReadProjector: pure historical masking
  AuditReadAccess.cs        checks a read against the request's audit.read scope
  AuditSearchNormalizer.cs  filter defaults and protected continuations
  AuditIdentityEnricher.cs  current labels the reader may see
  IAuditReadStore.cs        scoped read and identity lookup port
```

Each query declares `[Authorize(audit.read, PropertyCollection)]`; the authorization behaviour
resolves the reader's `PropertyScope` once, with the role at each Property. `AuditReadAccess` rejects
an empty scope (403) and a Property outside it (404); an Owner's explicit Property needs one existence
read. Nothing re-reads access later in the request, and access is checked again on every page.

Event and actor queries check access before decoding a cursor, then check any Property the cursor
carries. Cursors (version 2) bind the reader, purpose and filters; any other version returns
`validation_failed` on `cursor`. The store applies the scope before filters, ordering and paging.
Detail masks fields with the capabilities the reader's role grants at the event's Property. Current
labels follow the scope: Property names wherever `audit.read` is held, User names only for the
Owner. The Access-owned `AccessAuditReferenceEnricher` attaches current reference labels after
masking without changing recorded values. No read failure writes a denial event.

`AuditStoredDetail` stays behind the projection; Web maps only safe DTOs.

## Earlier event formats

The system is in development and its database is recreated rather than migrated, so audit keeps no
definitions for retired operations (owner decision, 2026-11-29). The editable-role operations and the
`Role` resource type were removed with role editing, and `access.roles.manage` is no longer a
capability. Unknown action and resource pairs and undeclared fields stay searchable with values,
reasons and references hidden, as a guard rather than a migration path. Before production, any change
to a recorded format needs its own decision on the events already stored.

## Adding an audited operation

1. Add the action to `AuditAction` and its label to the display messages.
2. In the resource's `*AuditDefinitions`, declare any new fields with the `AuditField` factories, add
   them to the entity map when one entity holds the value, and add the operation to `Definitions`.
   Register a new provider in `DependencyInjection.CreateAuditCatalog`.
3. Put `[Audited(action)]` on the command and follow the naming convention for the resource id,
   Property and reason.
4. In the handler, call `audit.Resource` for a create, `audit.Change` for values no entity holds and
   `audit.Skip()` for a no-op. Never call `IAuditEventWriter` directly.
5. Test the payload through the pipeline (the parity tests show the pattern), unsupported values and
   current-reader masking.

New events, sensitive fields or a `Failed` outcome need their owning business decision first.
