# Documentation restructuring evidence

| Metadata | Value |
| --- | --- |
| Type | evidence |
| Status | historical |
| Owner | Backend engineering |
| Authority | [Repository instructions](../../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation validation only; application tests not rerun) |

## Execution context

Documentation migration date: 2026-10-19. Source baseline commit: `7b9cbb74c211f7571ebcec10145dacc00a4e844f`. The initial worktree
was clean. Scope is Backend docs, root contributor references, and local documentation tooling;
Frontend, Specifications, application code, migrations, and API contracts are unchanged.

## Inventory and disposition

All 34 original artifacts are accounted for below. Hashes describe their exact original bytes,
not the rebased/normalized Markdown outputs. Full original mixed historical narratives are retained
under archive/history; extracted evidence preserves dates, results, and blocked acceptance.

| Original docs filename | Primary destination | Disposition | Original SHA-256 |
| --- | --- | --- | --- |
| `api-error-contract.md` | [integration/api-error-contract.md](../integration/api-error-contract.md) | Move and rebase links | `f65c97817cda100482e38bca2575d0268f3c847b4d24c85a129d2f7f833b76af` |
| `audit-core-implementation.md` | [architecture/audit-core-implementation.md](../architecture/audit-core-implementation.md) | Split/normalize | `6e270c743422d3c0c6231466e034870f797cccacba69a518abcc0d0bd9ad4dd9` |
| `audit-foundation.md` | [archive/history/audit-foundation.md](../archive/history/audit-foundation.md) | Archive; maintained successor linked | `b990d1f6514167a2717a43942ae355258597783affc5744a71582996af44c271` |
| `audit-read-api-contract.md` | [integration/audit/audit-read-api-contract.md](../integration/audit/audit-read-api-contract.md) | Move and rebase links | `6682c6fcfe26f26e6d0e310eea1003d080c27a09500dc4629b43cfc7078735af` |
| `audit-read-api-evidence.md` | [evidence/audit/audit-read-api-evidence.md](../evidence/audit/audit-read-api-evidence.md) | Move and rebase links | `325f4790815b85551dfb2dfbafd9fce4b3b5a858fe72f543edbac0ef57d76ef4` |
| `audit-read-api-implementation-plan.md` | [archive/plans/audit-read-api-implementation-plan.md](../archive/plans/audit-read-api-implementation-plan.md) | Archive completed plan; preserve follow-up limits | `97f613bc630fe6e20cec0f9a49d150fca867a0f898dfc908cc31b3533377852f` |
| `audit-visibility-policy.md` | [architecture/audit-visibility-policy.md](../architecture/audit-visibility-policy.md) | Split/normalize | `ca5fab36de13b73b50586ddb8318ca4d84250cdd2bfe7109ade55281f4aaecc5` |
| `automapper-guidance.md` | [development/automapper-guidance.md](../development/automapper-guidance.md) | Move and rebase links | `e87a9c0d28d403c26e8ef2e090021bbd1e0b146f3947a6a994c274c418284eef` |
| `automapper-implementation-plan.md` | [archive/plans/automapper-implementation-plan.md](../archive/plans/automapper-implementation-plan.md) | Archive completed plan; preserve follow-up limits | `ddbb71033864bf61a4a836f43a171dc9bcb4c8aecbc1e433f6271705d2ed8e33` |
| `backend-implementation-strategy.md` | [implementation/plans/backend-implementation-strategy.md](../implementation/plans/backend-implementation-strategy.md) | Split/normalize | `d7e7f0cc35ebbb87d6b112cfb98517f32344fe9ba0b531f5fec442ceada18d9c` |
| `capability-authorization.md` | [archive/history/capability-authorization.md](../archive/history/capability-authorization.md) | Archive; maintained successor linked | `bf361b061ee66d434ec551d53fe27cb48dbbab4306cc60a78b75bc7228513040` |
| `checkpoint-2.5-hierarchy-evidence.md` | [evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md](../evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md) | Move and rebase links | `a1f27777d02300673949c74dd418be6beb31ea8ecb3f5290538af3ab5d2afad9` |
| `coding-standard.md` | [development/coding-standard.md](../development/coding-standard.md) | Move and rebase links | `b6515fb749efb9e66ff5933402d8cc7ac499c009c3d51398144745d94c8fbdfe` |
| `configuration-and-secrets.md` | [operations/configuration-and-secrets.md](../operations/configuration-and-secrets.md) | Split/normalize | `9c7ba120968a004fb178cfeb693b87a1be798689204b431e3b1c696ef0ace395` |
| `database-migrations.md` | [operations/database-migrations.md](../operations/database-migrations.md) | Split/normalize | `00dd65088316b721136b0d9d07f0930ba7f82701b5ecfcc4e31196b9cf42517b` |
| `identity-p1.md` | [archive/history/identity-p1.md](../archive/history/identity-p1.md) | Archive; maintained successor linked | `c518f3f664fab6f5d67594cc8d2b7422d7e61285b58b9126267ba5ffaf8eb60e` |
| `pagination.md` | [integration/pagination.md](../integration/pagination.md) | Split/normalize | `94d3ef1f5fed2d88676f8fc55f1db1e756980fc03b0c424f8f829a6aea89f969` |
| `property-authorization-plan.md` | [archive/plans/property-authorization-plan.md](../archive/plans/property-authorization-plan.md) | Archive completed plan; preserve follow-up limits | `587851bd9f5c9aab03a9b0cd60cbb9ce78dd48ae5acb1f68b32a8010d5f0c626` |
| `result-handling-c0-baseline.md` | [evidence/result-handling/result-handling-c0-baseline.md](../evidence/result-handling/result-handling-c0-baseline.md) | Move and rebase links | `614261f4354a15ddbfd585bcd029d5b8e6dd424c2bae540ffda6e1015c3bab35` |
| `result-handling-c0-openapi.json` | [evidence/result-handling/contracts/result-handling-c0-openapi.json](../evidence/result-handling/contracts/result-handling-c0-openapi.json) | Move historical snapshot unchanged | `7a2d37086d617c0ae03937242784661f11ca363f6c08fd422ac8560545dcbafb` |
| `result-handling-c1-evidence.md` | [evidence/result-handling/result-handling-c1-evidence.md](../evidence/result-handling/result-handling-c1-evidence.md) | Move and rebase links | `8538b9f912a6ef1929bf9aab97d65d545ee3935142a71fceacdf65f411c74534` |
| `result-handling-c2-evidence.md` | [evidence/result-handling/result-handling-c2-evidence.md](../evidence/result-handling/result-handling-c2-evidence.md) | Move and rebase links | `1061b2a8a807b6fae83564a850bb42dd24efb3caa829997d6955fca7bf292b3e` |
| `result-handling-c3-evidence.md` | [evidence/result-handling/result-handling-c3-evidence.md](../evidence/result-handling/result-handling-c3-evidence.md) | Move and rebase links | `277f0ac6a5ae234bbb64e86e3ffac0622e17d526ab7a5fb339c833625ea2a212` |
| `result-handling-c4-evidence.md` | [evidence/result-handling/result-handling-c4-evidence.md](../evidence/result-handling/result-handling-c4-evidence.md) | Move and rebase links | `50d03867c4d953d0900f463837882f08563f68622e7bc2f0d4cf43438bb12052` |
| `result-handling-c5-evidence.md` | [evidence/result-handling/result-handling-c5-evidence.md](../evidence/result-handling/result-handling-c5-evidence.md) | Move and rebase links | `36fe33ce446514ec7e873c167329b9f4fe39ad5cfeb362cb1e7ef153863e97b1` |
| `result-handling-refactor-plan.md` | [archive/plans/result-handling-refactor-plan.md](../archive/plans/result-handling-refactor-plan.md) | Archive completed plan; preserve follow-up limits | `e261f519d8e4ae1d31108eb17a1a6547178aeaf8948c725bdbcd4b38a260b51d` |
| `result-handling.md` | [architecture/result-handling.md](../architecture/result-handling.md) | Move and rebase links | `d9805331709e0cd062b30eccabf92f91ee7be8b8ea80220fe8a1cd03b0a615cc` |
| `safe-observability.md` | [operations/safe-observability.md](../operations/safe-observability.md) | Split/normalize | `a96db47acc82288c30589c01faf17e8468f4beccb4ac7adfcaa697556659adec` |
| `stage-2-entry-gate-and-decisions.md` | [implementation/decisions/stage-2-entry-gate-and-decisions.md](../implementation/decisions/stage-2-entry-gate-and-decisions.md) | Split/normalize | `34a44e5156d6f01c47ec20fda2b19fc99cbd7cabccad33366eb02e591e3dbef9` |
| `stage-2-implementation-plan.md` | [implementation/plans/stage-2-implementation-plan.md](../implementation/plans/stage-2-implementation-plan.md) | Split/normalize | `e98cce5ab13bbb94cec2552535de210dfa21a0e3fc44af6ff6539198be4314ff` |
| `stage-2-traceability-checklist.md` | [implementation/traceability/stage-2-traceability-checklist.md](../implementation/traceability/stage-2-traceability-checklist.md) | Move and rebase links | `3f33296e29646e0dfda62ab3b3c3aa206ff0f68b53373cf1d195d8c185fa579b` |
| `testing-strategy.md` | [development/testing-strategy.md](../development/testing-strategy.md) | Move and rebase links | `f52f4750eb384ea50d99535ce84d2a26403e42ec3ed9a5f29d11b0d0b96126f8` |
| `user-account-management.md` | [integration/users/user-account-management.md](../integration/users/user-account-management.md) | Split/normalize | `7a3598e587ce167a3f39ccfd65ec4540520ab01e995bbcf06a508c35f3f7830d` |
| `web-security-and-health.md` | [operations/web-security-and-health.md](../operations/web-security-and-health.md) | Split/normalize | `cdb243ba68c74265a1e900687c81448ff71142b4b8ce64fdf295fdda94d6124c` |

The C0 OpenAPI snapshot hash remains `7a2d37086d617c0ae03937242784661f11ca363f6c08fd422ac8560545dcbafb` after its move. This is historical
compatibility evidence; current schema remains `/openapi/v1.json`.

## Baseline and corrections

- Baseline inspection: 33 Markdown documents plus one JSON snapshot, all at docs root.
- 170 local Markdown link targets in docs/root README/AGENTS had no missing files; that initial
  check did not certify anchors.
- Five incoming frontend document links remain valid through explicit compatibility pages.
- Current session guidance now uses /api/v1/users; historical /api/Users statements stay historical.
- Current contextual access guidance follows DEC-074 rather than legacy global staff unions.
- Current CORS documentation now matches GET/POST/PUT/DELETE and X-Correlation-ID in source.
- Dated results are separated from maintained audit, visibility, pagination, account, and entry-gate guidance.
- The maintained roadmap no longer presents template risks or old proposals as current work.

## Verification

| Checkpoint | Result |
| --- | --- |
| DOC-0 inventory and compatibility | Complete: all 34 original artifacts have existing primary destinations; original hashes are recorded above |
| DOC-1 structure and navigation | Complete: purpose-based categories, central index, root README/AGENTS references, and five compatibility pages |
| DOC-2 current-content normalization | Complete: English maintained guidance, separated dated evidence, current session/access/CORS descriptions, preserved historical narratives |
| DOC-3 local validation and review | Complete for the documentation-only scope below |

Executed from the repository root:

```powershell
pwsh -NoProfile -File scripts/Test-Documentation.ps1
pwsh -NoProfile -File scripts/Test-Documentation.Tests.ps1
git diff --check
```

| Verification | Observed result |
| --- | --- |
| Read-only documentation validator | 63 Markdown pages and 435 local targets validated; zero errors and zero warnings, including available sibling-repository anchors |
| Validator fixture suite | 25 cases passed; each case also asserts unchanged fixture file inventory and SHA-256 hashes |
| Existing tracked diff whitespace | git diff --check passed |
| New-file whitespace | All 61 new files checked with git diff --no-index --check against the empty file; no whitespace diagnostics |
| Migration inventory | 34 of 34 primary destinations exist |
| C0 OpenAPI integrity | Exact original working-file SHA-256 unchanged; JSON remains historical compatibility evidence |
| Incoming frontend links | All five existing targets still resolve; no sibling repository edits |
| Stage 2 traceability | Original checkbox sequence unchanged, including deferred Room acceptance |
| Approved technical decisions | All 16 original S2 decision table rows unchanged; current supersession/context notes are outside the table |
| Scope review | Only docs, root README/AGENTS, and the two documentation scripts changed; no application or migration edits |

The snapshot retains its original CRLF working-file bytes to preserve its hash. Git may report
its existing LF-normalization warning during an add/diff; no snapshot content was regenerated.
The validator and its fixtures require PowerShell 7 and no external modules. The commands above
are the maintained verification interface; the inventory/hash audit was a one-time migration check.

## Boundaries and unresolved items

No application build, test suite, database, benchmark, reset, bootstrap, or deployment command was
executed for this documentation migration. Prior results are not recertified. Room-dependent
Stage 2 acceptance remains open. AutoMapper real-license acceptance remains an external follow-up.
Production hosting/Data Protection and data-conversion decisions remain outside this work.
The archived foundation's temporary legacy Result descriptions are superseded by current guidance;
they are preserved as history rather than silently rewritten. Incoming frontend links prevent
removal of the five compatibility pages until those consumers migrate.
