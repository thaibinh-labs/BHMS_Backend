# Audit

Every change is recorded with its actor, time and Property. Records are append-only.

## Writing

```mermaid
flowchart TD
    C["Command with [Audited]"] --> A{Authorized?}
    A -->|no| D[Denied event, saved on its own]
    A -->|yes| H[Handler changes data]
    H -->|success| S[Success event, saved with the change]
    H -->|rejected with a reason| R[Roll back] --> D
```

- The success event is saved in the same transaction as the change. If it fails, nothing is saved.
- Denials carry a reason code and no values. Invalid input and unexpected errors are not denials.
- The database rejects `UPDATE` and `DELETE` on audit events.

## How values are captured

Each resource has an `*AuditDefinitions` class that lists its actions, the fields recorded and who
may see them. The pipeline compares entities before and after and records only those fields. An
event with an unknown action or field is rejected.

## Reading

The reader needs `audit.read`. Scope is applied in SQL before paging, then each field is masked for
that reader. See the [visibility policy](audit-visibility-policy.md) and the
[API](../integration/audit/audit-read-api-contract.md).

## Adding an audited operation

1. Add the action to `AuditAction` and its display label.
2. Declare the operation and its fields in the resource's `*AuditDefinitions`. Register a new
   provider in `DependencyInjection.CreateAuditCatalog`.
3. Put `[Audited(action)]` on the command. An architecture test fails without it.
4. In the handler use `audit.Resource` for a create, `audit.Change` for values no entity holds and
   `audit.Skip()` when nothing changed.
5. Test the recorded values and the masking.

The system is still in development and the database is recreated rather than migrated, so retired
audit formats are not kept. Before production, changing a recorded format needs a decision about
existing events.
