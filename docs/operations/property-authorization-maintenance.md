# Property authorization maintenance

| Metadata | Value |
| --- | --- |
| Type | runbook |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

## Recovery and verification

Before maintenance, retain a restorable backup and the protected Owner identifiers. If rebuilding
memberships fails, keep affected staff inactive and reconcile as Owner; never infer roles or
restore a legacy global union. An unexpected failure requires inspection of safe diagnostics and
the transaction outcome before retry. Verify Owner login, staff membership/role/grants, account
reactivation, and new-session behavior after rebuilding. This runbook does not authorize executing
a reset as part of ordinary documentation work. Production conversion requires its own reviewed
strategy. See [current access contract](../integration/access/property-authorization.md).
