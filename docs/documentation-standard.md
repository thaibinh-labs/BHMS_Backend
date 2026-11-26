# Backend documentation standard

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-10-19 (documentation/source review; application tests not rerun) |

## Authority and ownership

Approved BHMS specifications/decisions define business intent. Current backend source and contract
tests establish implemented behavior; record discrepancies rather than silently treating source
as a new business decision. Preserve DEC-074, public/persisted contracts, and explicit deferred work.
Use one canonical document for each rule and link to it from consumers. Owner is the person
accountable for keeping the page current, Binh Vo for every current page; the folder and title say
which module or layer the page covers. Archived pages keep their original metadata.

## Placement and lifecycle

| Category | Purpose |
| --- | --- |
| architecture | Responsibilities, dependency direction, shared implementation guidance |
| development | Contributor conventions, testing, mapping guidance |
| integration | Consumer-visible shared and module API contracts |
| operations | Configuration, deployment/migration, maintenance, observability runbooks |
| implementation/plans | Unfinished delivery and checkpoints |
| implementation/decisions | Accepted backend technical decisions; business decisions stay in Specifications |
| implementation/traceability | Executable requirements/acceptance ledger |
| evidence | Dated observations with commands, environment, results, and limits |
| archive/history and archive/plans | Historical narratives and completed plans |
| templates | Reusable writing skeletons |

Group module API contracts under integration/access, audit, properties, or users; add a new module
directory only with real approved content. Add evidence by owning module/initiative. Keep directory
depth purposeful. Do not create future-module placeholders. Archive completed plans with their
deferred follow-ups intact; archive placement does not imply all external acceptance was completed.

## Metadata and writing

Every docs Markdown page has one H1 followed by the Metadata/Value table used in the templates:
Type, Status, Owner, Authority, Last reviewed. Current pages use an ISO date and distinguish source
review from test execution. Evidence/historical pages explicitly say historical/not re-executed and
retain their original execution dates in the body. Do not assign today's date as the test date.

Permitted types: guide, contract, runbook, plan, decision, evidence, historical, index, redirect,
template. Permitted statuses: current, draft, active, accepted, complete, historical, superseded,
compatibility, template. Current guidance uses current; active delivery uses active; accepted
technical decisions use accepted; archived completed plans use complete; dated observations and
history use historical; forwarding pages use compatibility; templates use template.

Write maintained guidance in English with stable BHMS names. Historical prose/quoted output keeps
its original language. Use lowercase kebab-case files; README.md and repository AGENTS.md are
intentional naming exceptions. Use UTF-8, LF, a final newline, relative links, descriptive headings,
and fenced command examples. Source paths in backticks are repository-root-relative unless stated.
Use Markdown links for navigable references and keep important heading anchors stable.

## Self-contained content

A page must make sense to a reader who has only this repository and the specifications. Work done
with a coding agent follows the same rule; the conversation that produced a page is not part of the
repository.

- State the problem with its evidence (source paths, measurements, failing behavior), then the
  solution and its reason. Do not rely on knowledge the reader cannot find in the repository.
- Do not refer to a conversation, session, chat, prompt or agent, or to "the earlier analysis", "as
  discussed" or "the option above" when that option is not on the page.
- Record a decision as the owner's decision with its date, in a Decisions section, not as a question
  or an answer to someone.
- Do not include session artifacts: scratchpad or temporary paths, tool names, task or session IDs.
- Refer to code by path and behavior. Commit hashes belong in evidence and archived results, not in
  plans or guidance.
- Open questions go in the Decisions section with their status, phrased so a new reader can answer
  them.

## Templates and evidence boundaries

Use the appropriate [guide](templates/guide.md), [contract](templates/contract.md),
[runbook](templates/runbook.md), [plan](templates/plan.md), [evidence](templates/evidence.md), or
[technical-decision](templates/decision.md) template. Remove unused sections rather than shipping
empty placeholders. Contract pages identify routes, payload ownership, access/scope, errors,
concurrency/paging, and limitations. Runbooks state prerequisites, steps, expected outcomes,
failure/recovery, and environment restrictions. Plans separate implementation from acceptance.

Evidence states execution date/baseline, commands, environment, results, blockers, and exclusions.
Distinguish infrastructure-free tests, PostgreSQL test-body execution, benchmarks, live frontend,
and production deployment. A historical pass or a later unrelated suite does not close deferred
acceptance. Preserve original numerical outcomes and environment-blocked results when splitting docs.

## Maintenance and validation

Update the [central index](README.md), affected links, plan/traceability, and evidence when adding,
moving, or changing a document. Index links identify purpose; status authority remains in each
document. Non-Markdown evidence artifacts are indexed explicitly with provenance in their companion
record. Historical API snapshots are not the current runtime OpenAPI contract.

```powershell
pwsh -File scripts/Test-Documentation.ps1
pwsh -File scripts/Test-Documentation.Tests.ps1
git diff --check
```

The validator reads docs plus root README/AGENTS. It checks file/image/reference links and Markdown
heading/explicit-ID anchors outside code fences, required metadata and statuses, naming, index
coverage, forwarding targets, and legacy paths in maintained prose. It does not execute examples,
check remote URLs, validate API semantics, or infer requirement coverage. Commands remain manual.
Missing files/anchors in an available sibling repository fail; an entirely unavailable sibling
checkout produces a warning so a standalone backend checkout remains usable. Required repository
files and missing files inside this repository always fail. Absolute/parent escapes other than
BHMS_Frontend/BHMS_Specifications are not permitted as local documentation links.

The five former forwarding pages in the `docs/` root were removed on 2026-11-16 after frontend
links moved to canonical paths; the validator still recognizes their names only so the check stays
backward compatible. Backend navigation must use canonical paths. Do not create additional forwarding pages without documenting consumers
and updating the validator's explicit compatibility list. Historical captured paths are not
runtime imports and are exempt from the maintained-prose legacy-path check.
