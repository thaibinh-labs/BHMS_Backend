# Contract values and validation centralization

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | complete |
| Owner | Backend engineering |
| Authority | User-approved project-wide plan; [coding standard](../../development/coding-standard.md); approved BHMS specifications |
| Last reviewed | 2026-10-23 (all checkpoints complete; local acceptance passed) |

## Outcome and authority

Centralize shared business canonical values in `Domain.Constants`, module values with their
Domain owner, and technical contracts in their existing layers. Reuse equivalent pure validation
mechanics without changing observable validation behavior. Apply across all production projects,
not only the Users/Room examples. Follow the [owning guide](../../development/contract-values-and-validation.md).

Preserve public/persisted spellings, field names, validation messages/grouping, Domain invariants,
authorization order, scope, transactions, audit semantics and retries. No endpoint, permission,
translation, schema or migration change is intended. Preserve the pre-existing error-resource
working-tree changes as a separate initiative.

## Checkpoints

- [x] C0: capture source/build/test baseline and inventory canonical/field/limit consumers.
- [x] C1: introduce shared canonical constants and reusable Domain predicates.
- [x] C2: migrate Application and Identity/Access adapter consumers, retaining semantics.
- [x] C3: migrate live persistence, Web and hosting contracts without model changes.
- [x] C4: finish parser guards, documentation and all required execution evidence.

## Status and evidence

Implementation and local acceptance are complete. Final acceptance is recorded independently in the
[dated evidence](../../evidence/platform/contract-values-centralization-evidence.md), including the
[baseline occurrence inventory](../../evidence/platform/contract-values-inventory.csv).
All production projects are covered; generated files and migration history are excluded.
No deployment or frontend acceptance is claimed.
