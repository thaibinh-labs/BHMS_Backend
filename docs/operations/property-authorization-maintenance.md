# Property authorization maintenance

| Metadata | Value |
| --- | --- |
| Type | runbook |
| Status | current |
| Owner | Access / operations |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

## Development reset and rebuild

Migration PropertyRolesAndDelegatedAccess adds ownership/revisions/DisplayName, required membership RoleId and grants, with restrictive role/property and grant/membership/permission foreign keys. Composite membership identity permits one role at a time. No migration guesses roles from legacy unions, deletes history or resets accounts. Existing business/audit records are preserved. Review generated SQL before deployment; this is not a production conversion strategy.

Back up the Development database and record protected Owner IDs before maintenance. Configure the existing connection through local secrets/environment, then explicitly run:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/Web --no-launch-profile -- --reset-development-access=<protected-owner-guid>
```

The command applies normal Development migrations/seeding, validates active protected Owner authority, performs the reset in one transaction, then exits before listening. It is rejected outside Development. Normal startup never resets access.

Reset preserves accounts, business records, audit history and protected Owner assignments, including inactive Owners. It deactivates legacy staff global assignments, memberships/grants and non-Owner accounts. Unsupported global custom roles are archived/inactive, retaining definitions/mappings/history. It rotates affected access revisions/security stamps and appends minimized audit. Default seeding initializes missing mappings and preserves editable mappings; protected Owner invariants remain enforced.

Rebuild each staff user with Owner full-access writes using explicit default/local RoleIds and grants, while the account remains inactive. Reactivate only after valid readable memberships exist. Never restore global staff unions. Do not execute this Development reset against production; production conversion requires a separately reviewed strategy.


## Recovery and verification

Before maintenance, retain a restorable backup and the protected Owner identifiers. If rebuilding
memberships fails, keep affected staff inactive and reconcile as Owner; never infer roles or
restore a legacy global union. An unexpected failure requires inspection of safe diagnostics and
the transaction outcome before retry. Verify Owner login, staff membership/role/grants, account
reactivation, and new-session behavior after rebuilding. This runbook does not authorize executing
a reset as part of ordinary documentation work. Production conversion requires its own reviewed
strategy. See [current access contract](../integration/access/property-authorization.md).
