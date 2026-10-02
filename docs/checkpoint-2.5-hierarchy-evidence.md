# Checkpoint 2.5 hierarchy implementation and evidence

## Boundary

Building and Floor are optional hierarchy nodes. DEC-074 contextual role/grant access is authoritative.
Room persistence and Room-dependent descendant evidence belong to Checkpoint 2.6.

## Building slice

Implemented domain invariants, nested authenticated CRUD/lifecycle routes, scoped reads, serializable
authorization/parent checks, xmin concurrency, atomic/minimized audits, and Property's active-Building guard.
Migration: `20261002032811_BuildingHierarchy`. Reviewed SQL creates only Buildings and extends lifecycle audit checks.

Release outputs isolate verification from the running Debug Web host. Focused checks:

- Domain Building tests: 6 passed.
- Application Building command tests: 4 passed.
- Web Building route tests: 1 passed.
- PostgreSQL Building HTTP tests: 6 passed.
- PostgreSQL direct Building constraint tests: 1 passed.
- Coordinated Property-deactivation/Building-creation race: 1 passed.
- Build: 0 warnings/errors; EF pending-model check: no changes; migration SQL and diff reviewed.

The race exposed a failed Serializable COMMIT already completed by PostgreSQL. The transaction adapter
now preserves SQLSTATE 40001 instead of masking it with a second rollback; no business retry was added.

Floor implementation and final six-project verification follow in the second slice.
