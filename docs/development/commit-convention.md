# BHMS Commit Convention

| Metadata | Value |
| --- | --- |
| Type | guide |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../../AGENTS.md); moved from BHMS_Specifications DEC-081 |
| Last reviewed | 2026-11-16 (moved from the specification repository) |

## Purpose and boundary

This convention gives the BHMS frontend and backend a shared, searchable
history. A commit must state **what changed**, **where it changed**, and, when
the title is not enough, **why or what contract is affected**.

It is based on [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/).
That format is machine-readable, supports changelog/release tooling, and is
small enough to use for every normal Git commit. It applies to handwritten
commits and commits prepared by an AI or an IDE. It does not replace code
review, tests, or the release process.

## Required header

```text
<type>(<scope>): <imperative summary>
```

Rules:

- `type` and `scope` are required for BHMS commits.
- Write the summary in English, imperative mood, lowercase, and without a
  trailing period: `add`, `prevent`, `document`; not `added`, `fixes`, or
  `changes`.
- Keep the entire header at or below 72 characters; aim for a summary of about
  50 characters when practical.
- One commit delivers one coherent change. Split unrelated cleanup, generated
  files, dependency updates, and behavior changes into separate commits.
- Do not use vague titles such as `update`, `fix stuff`, `changes`, `wip`,
  `final`, or a ticket/checkpoint identifier by itself.

## Types

| Type | Use it when the commit primarily... |
|---|---|
| `feat` | adds user-visible or externally consumable behavior. |
| `fix` | corrects incorrect behavior. |
| `refactor` | restructures code without intentionally changing behavior. |
| `perf` | improves measured or intended performance. |
| `test` | adds, corrects, or reorganizes tests only. |
| `docs` | changes documentation only. |
| `build` | changes build tooling, packages, lockfiles, or generated build inputs. |
| `ci` | changes CI/CD workflows or release automation. |
| `chore` | performs necessary repository maintenance that fits no type above. |
| `revert` | reverses a prior commit; name the reverted behavior in the summary. |

Use the *primary intent* when a change touches several file kinds. For example,
a feature with its tests is `feat`, while a test-only regression reproduction is
`test`. Do not create a new type merely to name a module or technology.

## Scopes

Use the narrowest stable area affected. Prefer a business module where one is
clear; use a technical scope only for cross-cutting work. Use lowercase
`kebab-case` and one scope, not a comma-separated list.

| Area | Preferred scopes |
|---|---|
| Shared business modules | `properties`, `rooms`, `tenants`, `contracts`, `meters`, `services`, `invoices`, `payments`, `reports` |
| Access and operational concerns | `auth`, `identity`, `authorization`, `audit`, `session`, `api-client`, `shell`, `ui`, `observability` |
| Frontend tooling | `storybook`, `e2e`, `testing`, `tooling`, `deps` |
| Backend platform | `api`, `application`, `domain`, `infrastructure`, `database`, `migrations`, `config`, `testing`, `deps` |
| Cross-repository specifications | `spec`, or the relevant business-module scope |

For a backend feature, prefer `feat(properties)` over `feat(application)` when
the change implements the Properties capability. Use a layer scope such as
`infrastructure` only when no business module is the useful identifier.

## Body and footers

Use a body for a non-trivial change, a contract/data change, a security change,
or any change whose reason is not obvious from the header. Leave one blank line
after the header. Write the body as `- ` bullet points that start with a
capital letter. Explain the motivation, user/system impact, and important
constraints; do not repeat the diff. Wrap lines near 72 characters.

Do not add attribution of any kind: no `Co-Authored-By` trailer, no tool
footer and no session link, in commits, PR descriptions or comments.

Use Git-trailer-style footers when they help trace the work:

```text
Refs: REQ-PROP-001
Refs: MG-01
Tests: dotnet test tests/Application.UnitTests --no-build
```

`Refs` may point to a requirement, specification module, issue, or accepted
checkpoint. `Tests` records focused evidence when it is useful, but is not a
claim that unrun suites passed. Keep implementation evidence in PRs or the
project verification documents as well.

Mark an incompatible public, API, persisted-data, or workflow contract change
with `!` and a `BREAKING CHANGE:` footer:

```text
feat(api)!: remove legacy property status endpoint

BREAKING CHANGE: Clients must use GET /api/v1/properties/{id}/availability.
```

## Frontend rules

- Make a feature commit include its route/component/session/API-contract change
  and focused tests when they form one behavior.
- Use the business scope for an end-user journey: for example,
  `feat(properties): add create property form validation`.
- Use `api-client` or `session` for reusable transport/session mechanics, not
  the name of an individual React file.
- Keep visual-only component work separate from unrelated application behavior:
  `refactor(ui): extract status badge variants`.
- Do not label MSW-, Vitest-, Storybook-, or browser-blocked evidence as a
  live-backend result in the commit message.

## Backend rules

- Keep a vertical slice together when it is reviewable: command/query,
  authorization, API mapping, and focused tests for one behavior normally share
  one `feat(<module>)` or `fix(<module>)` commit.
- Include the EF migration that is required for a behavior in the same commit.
  Explain material schema/backfill risk in the body; do not hide it in a
  standalone generated-files commit.
- Use `database` or `migrations` only for database-platform work not owned by a
  business module.
- State changed API, authorization, validation, audit, concurrency, or error
  contracts in the body and add a `Refs` footer when a specification exists.
- Do not place credentials, access tokens, connection strings, or user-secret
  output in a commit message or commit body.

## Examples

```text
feat(properties): add create property command

- Validate the name and address before creating a property
- Emit the existing audit event inside the application transaction

Refs: REQ-PROP-001
Tests: dotnet test tests/Application.UnitTests --no-build
```

```text
fix(session): clear expired bearer token before route restore

Refs: MG-06
Tests: yarn vitest run src/lib/session
```

```text
refactor(ui): extract reusable empty-state component
```

```text
test(invoices): cover duplicate payment allocation conflict
```

```text
docs(spec): clarify room availability transition

Refs: MG-01
```

## Before committing

1. Review the staged diff and ensure it contains one coherent change.
2. Choose the type by primary intent and the scope by the affected capability.
3. Write a specific imperative header; add body/footers when risk or traceability
   requires them.
4. Run the focused checks appropriate to the changed area and report only the
   evidence actually obtained.
5. Use `git commit` only after the message accurately matches the staged diff.

Possible future automation: add `commitlint`/a `commit-msg` hook only after the
team has used this convention manually and agrees that enforcement improves the
workflow. The convention itself is immediately applicable without new tooling.
