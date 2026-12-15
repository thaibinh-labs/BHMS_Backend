# Backend documentation

| Metadata | Value |
| --- | --- |
| Type | index |
| Status | current |
| Owner | Binh Vo |
| Authority | [Repository instructions](../AGENTS.md); relevant approved BHMS specifications and current source |
| Last reviewed | 2026-11-16 (checkpoint 3.1 traceability indexed) |

## Reading paths

- **Onboarding:** application overview → coding/testing standards → relevant module contract.
- **Implementing a module:** approved Specifications/decisions → current contract and shared guides → active plan/traceability → dated evidence.
- **Consuming APIs:** integration contracts → endpoint/Web contracts and runtime /openapi/v1.json (Development, or `OpenApi:Enabled`) → recorded HTTP/OpenAPI evidence.
- **Operating:** configuration → migration lifecycle → Web security/health → explicit maintenance runbooks.

BHMS_Specifications owns business intent. Current source and contract tests establish implemented
behavior. Plans are not release contracts, snapshots are historical, and previous test results
do not establish current runtime/deployment acceptance. Follow the
[documentation standard](documentation-standard.md). The root [contributor instructions](../AGENTS.md)
and [repository README](../README.md) provide working commands.

## Documentation governance

- [Documentation standard](documentation-standard.md) — placement, authority, ownership, status, templates, and checks.

## Architecture

Responsibilities and shared implementation rules.

- [Backend application overview](architecture/application-overview.md)
- [Shared audit core implementation](architecture/audit-core-implementation.md)
- [Modular audit visibility policy](architecture/audit-visibility-policy.md)
- [Application result handling - contributor guidance](architecture/result-handling.md)
- [Backend localization](architecture/backend-localization.md) — bounded header negotiation, resource ownership, invariant data, and localized errors.
- [Rate limiting](architecture/rate-limiting.md) — one catalogue of policies, global limit, partitions and the single-replica boundary.

## Development

Contributor conventions and verification boundaries.

- [Adding a module](development/new-module.md) — the Rooms slice layout and every place a new module touches.
- [AutoMapper contributor guidance](development/automapper-guidance.md)
- [Contract values and validation ownership](development/contract-values-and-validation.md) — canonical values, field paths, limits and parser guards.
- [BHMS Backend Coding Standard](development/coding-standard.md)
- [Commit convention](development/commit-convention.md) — commit header, scopes, bullet body and no attribution.
- [Testing strategy](development/testing-strategy.md)

## Integration

Shared and module-specific consumer contracts.

- [Property authorization and access API contract](integration/access/property-authorization.md) — `integration/access`
- [API Problem Details contract](integration/api-error-contract.md)
- [Audit read API contract](integration/audit/audit-read-api-contract.md) — `integration/audit`
- [Pagination conventions](integration/pagination.md)
- [Property hierarchy API contract](integration/properties/hierarchy-contract.md) — `integration/properties`
- [Room API contract](integration/properties/room-contract.md) — scoped CRUD/lifecycle, availability and parent protection.
- [Tenant API contract](integration/tenants/tenant-contract.md) — checkpoint 3.1 create, search and detail in Property context.
- [Contract API contract](integration/contracts/contract-contract.md) — Stage 4 slice A: Contract draft create, update, submit, revise, search and detail.
- [Meter API contract](integration/billing/meter-contract.md) — Meters with initial and replacement readings, coverage and status.
- [Billing period and reading API contract](integration/billing/billing-period-contract.md) — periods, reading sheet, periodic readings and corrections.
- [Service and price API contract](integration/billing/service-contract.md) — services, price series and versions.
- [Contract service API contract](integration/billing/contract-service-contract.md) — the series a Contract uses per service and month.
- [Charge API contract](integration/billing/charge-contract.md) — service usage, the calculator and the arrears charges of a period.
- [Invoice API contract](integration/billing/invoice-contract.md) — base invoice drafts, edit, issue, cancel, search and detail.
- [Payment and debt API contract](integration/billing/payment-contract.md) — manual payments, allocation, search, totals and derived debt.
- [Report API contract](integration/reports/report-contract.md) — operational summary and drilldown lists, financial summary, revenue series, Debt breakdown and drilldown lists.
- [Search API contract](integration/reports/search-contract.md) — cross-module search by Room, Tenant, Contract, Invoice and Debt state.
- [Authentication and current-user contract](integration/users/identity.md) — `integration/users`
- [User account management APIs](integration/users/user-account-management.md) — `integration/users`

## Operations

Configuration, maintenance, and operational procedures.

- [Configuration and secret boundary](operations/configuration-and-secrets.md)
- [Database migration lifecycle](operations/database-migrations.md)
- [Property authorization maintenance](operations/property-authorization-maintenance.md)
- [Safe logging and observability](operations/safe-observability.md)
- [Web security and health boundaries](operations/web-security-and-health.md)

## Implementation

Remaining delivery, accepted technical decisions, and traceability.

- [Stage 2 approved technical decisions](implementation/decisions/stage-2-entry-gate-and-decisions.md) — `implementation/decisions`
- [Shared mutation execution decision](implementation/decisions/shared-mutation-execution.md) — accepted lifecycle and failure policy; all current mutation modules adopted it.
- [Backend implementation strategy](implementation/plans/backend-implementation-strategy.md) — `implementation/plans`
- [Stage 3 implementation plan](implementation/plans/stage-3-implementation-plan.md) — Tenant checkpoints; 3.1 authorized by DEC-082
- [Tenant update, linking and attachments plan](implementation/plans/tenant-update-linking-attachments-plan.md) — three PRs authorized by DEC-083 and DEC-084
- [Stage 4 implementation plan](implementation/plans/stage-4-implementation-plan.md) — Contract and Deposit; authorized by DEC-086
- [Stage 5 implementation plan](implementation/plans/stage-5-implementation-plan.md) — Meter and Service under DEC-088 and DEC-089; checkpoints 5.1 to 5.3 implemented under DEC-090 to DEC-092
- [Stage 6 implementation plan](implementation/plans/stage-6-implementation-plan.md) — Invoice, Payment and Debt under DEC-094 and DEC-095: invoices, payments and Debt, owner corrections, checkout settlement
- [Stage 7 implementation plan](implementation/plans/stage-7-implementation-plan.md) — Dashboard, Reports and Search: cross-Property read queries, query-time budgets, indexes and checkpoints (complete)
- [Access simplification plan](implementation/plans/access-simplification-plan.md) — fixed roles and pipeline-owned authorization, transaction and audit; draft
- [Audit redesign plan](implementation/plans/audit-simplification-plan.md) — one recorder in the pipeline, declarative change capture, reads on the request access; complete
- [Status change plan](implementation/plans/status-change-plan.md) — one shape for the activate and deactivate commands, routes and audit of six resources; complete
- [S3-compatible file storage plan](implementation/plans/s3-file-storage-plan.md) — second `IFileStore` for the demo; active
- [Access contract cleanup plan](implementation/plans/access-contract-cleanup-plan.md) — access API reshaped for three fixed roles; complete
- [Stage 2 executable traceability checklist](implementation/traceability/stage-2-traceability-checklist.md) — `implementation/traceability`
- [Checkpoint 3.1 traceability](implementation/traceability/stage-3-1-traceability.md) — Tenant create, search and detail, with dated local evidence.
- [Stage 4 traceability](implementation/traceability/stage-4-traceability.md) — Contract and Deposit slices A to G mapped to acceptance criteria and tests.

## Evidence

Dated observations; past passes do not certify current deployment.

- [Backend localization verification](evidence/localization/backend-localization-verification.md) — resource, HTTP, Identity, PostgreSQL, and publish checks with acceptance limits.

- [Stage 7 report performance evidence](evidence/stage-7/report-performance.md) — seed, timings before and after the indexes, plans, budgets not met.
- [Audit nested v1 evidence](evidence/audit/audit-nested-v1-evidence.md) — coordinated contract replacement, identity enrichment, local verification and release limits.
- [Audit read refactoring evidence](evidence/audit/audit-read-refactoring-evidence.md) — use-case organization, access/search separation, cursor compatibility and local verification limits.
- [Neutral Audit reference evidence](evidence/audit/audit-neutral-reference-evidence.md) — unchanged raw values, authorized contextual references, frontend language ownership and executed checks.

- [Contract values centralization evidence](evidence/platform/contract-values-centralization-evidence.md) — baseline, occurrence inventory and final verification.
- [Contract values baseline inventory](evidence/platform/contract-values-inventory.csv) — original source locations and ownership dispositions.
- [Quality standards verification](evidence/platform/quality-standards-verification.md) — gates, test counts and limits for the quality standards branch.

- [Centralized error messages C0 baseline](evidence/error-messages/centralized-error-messages-c0-baseline.md) — message inventory, compatibility expectations, focused baseline assertions, and execution limits.
- [Centralized error messages C1 evidence](evidence/error-messages/centralized-error-messages-c1-evidence.md) — typed resource foundation, neutral fallback/formatting checks, and infrastructure-free regression results.
- [Centralized error messages C2 evidence](evidence/error-messages/centralized-error-messages-c2-evidence.md) — Application consumer/factory migration, validation compatibility, and fresh local regression results.
- [Centralized error messages C3 evidence](evidence/error-messages/centralized-error-messages-c3-evidence.md) — Identity/Access and Web migration, HTTP precedence, safe-message checks, and local regression results.
- [Centralized error messages C4 evidence](evidence/error-messages/centralized-error-messages-c4-evidence.md) — all six regression suites, real PostgreSQL acceptance, resource-reader compatibility, and repository checks.
- [Standard RESX Designer migration](evidence/error-messages/standard-resx-designer-migration.md) — generated resource properties, invariant formatting, compatibility tests, and generation limits.
- [Shared audit core verification evidence](evidence/audit/audit-core-evidence.md) — `evidence/audit`
- [Audit read API implementation evidence](evidence/audit/audit-read-api-evidence.md) — `evidence/audit`
- [Minimal Audit read usability evidence](evidence/audit/audit-read-usability-evidence.md) — current actor names, English fallback labels, compatibility, and executed verification.
- [Audit visibility policy evidence](evidence/audit/audit-visibility-evidence.md) — `evidence/audit`
- [Documentation restructuring evidence](evidence/documentation-restructure-evidence.md)
- [Pagination implementation evidence](evidence/platform/pagination-evidence.md) — `evidence/platform`
- [Shared mutation C1 evidence](evidence/platform/shared-mutation-c1-evidence.md) — foundation checks; PostgreSQL and module acceptance remain open.
- [Shared mutation C2 evidence](evidence/platform/shared-mutation-c2-evidence.md) — Property/hierarchy migration, conflict metadata, denial audits, and PostgreSQL acceptance.
- [Shared mutation C3 evidence](evidence/platform/shared-mutation-c3-evidence.md) — Users/Access coordinators, Identity conflicts, retry rollback, and staged acceptance.
- [Shared mutation C5 evidence](evidence/platform/shared-mutation-c5-evidence.md) — consolidated backend acceptance, PostgreSQL execution, final review, and explicit exclusions.
- [Shared mutation C4 evidence](evidence/platform/shared-mutation-c4-evidence.md) — optional-version compatibility, current contract/audit guidance, and source review; C5 remains open.
- [C0 historical OpenAPI snapshot](evidence/result-handling/contracts/result-handling-c0-openapi.json) — `evidence/result-handling/contracts`
- [Result refactor C0 — baseline and compatibility record](evidence/result-handling/result-handling-c0-baseline.md) — `evidence/result-handling`
- [Result refactor C1 — foundation and compatibility evidence](evidence/result-handling/result-handling-c1-evidence.md) — `evidence/result-handling`
- [C2 — Properties, Buildings, and Floors evidence](evidence/result-handling/result-handling-c2-evidence.md) — `evidence/result-handling`
- [C3 — Users and Identity evidence](evidence/result-handling/result-handling-c3-evidence.md) — `evidence/result-handling`
- [C4 - Access administration evidence](evidence/result-handling/result-handling-c4-evidence.md) — `evidence/result-handling`
- [C5 - Audit reads and final enforcement evidence](evidence/result-handling/result-handling-c5-evidence.md) — `evidence/result-handling`
- [Checkpoint 2.5 hierarchy implementation and evidence](evidence/stage-2/checkpoint-2.5-hierarchy-evidence.md) — `evidence/stage-2`
- [Checkpoint 2.6 Room implementation and evidence](evidence/stage-2/checkpoint-2.6-room-evidence.md) — creation, persistence, audit and parent protections.
- [Checkpoint 2.7 Room mutation evidence](evidence/stage-2/checkpoint-2.7-room-evidence.md) — update, lifecycle, audit and concurrency.
- [Checkpoint 2.8 Room read evidence](evidence/stage-2/checkpoint-2.8-room-evidence.md) — scoped SQL search/detail and availability.
- [Room Property context correction](evidence/stage-2/room-property-context-correction-evidence.md) — explicit route scope and regression verification.
- [Paired Room location evidence](evidence/stage-2/paired-room-location-evidence.md) — paired writes/database constraint, independent filtering, migration recovery and verification limits.
- [Checkpoint 2.9 Stage 2 release evidence](evidence/stage-2/checkpoint-2.9-release-evidence.md) — consolidated acceptance and downstream exclusions.
- [Stage 2 entry gate evidence](evidence/stage-2/stage-2-entry-gate-evidence.md) — `evidence/stage-2`
- [User account management evidence](evidence/users/user-account-management-evidence.md) — `evidence/users`

## Archive

Historical narratives and completed plans; follow current successors.

- [Contract values centralization — completed plan](archive/plans/contract-values-centralization-plan.md) — all checkpoints and backend acceptance.

- [Audit foundation](archive/history/audit-foundation.md) — `archive/history`
- [BHMS Backend — Business Analysis và Implementation Strategy](archive/history/backend-implementation-strategy.md) — `archive/history`
- [Capability authorization: data-driven RBAC trước PropertyScope](archive/history/capability-authorization.md) — `archive/history`
- [Configuration và secret boundary](archive/history/configuration-and-secrets.md) — `archive/history`
- [Database migration lifecycle](archive/history/database-migrations.md) — `archive/history`
- [Identity P1: authentication, bootstrap và account lifecycle](archive/history/identity-p1.md) — `archive/history`
- [Safe logging and observability](archive/history/safe-observability.md) — `archive/history`
- [Stage 2 implementation plan — MG-01 Property/Room and MG-06 PropertyScope](archive/history/stage-2-implementation-plan.md) — `archive/history`
- [Web security and health boundaries](archive/history/web-security-and-health.md) — `archive/history`
- [Stage 2 delivery plan — complete](archive/plans/stage-2-implementation-plan.md) — completed backend delivery and downstream exclusions.
- [Shared mutation execution — completed checklist](archive/plans/shared-mutation-execution-plan.md) — C1–C5 delivery and backend acceptance; `archive/plans`
- [Audit read APIs — implementation checklist](archive/plans/audit-read-api-implementation-plan.md) — `archive/plans`
- [Minimal Audit read usability — completed plan](archive/plans/audit-read-usability-plan.md) — C0-C4 complete: current actor names and existing English metadata labels; frontend implementation deferred.
- [AutoMapper adoption — implementation checklist](archive/plans/automapper-implementation-plan.md) — `archive/plans`
- [Property authorization — DEC-074 implementation and verification plan](archive/plans/property-authorization-plan.md) — `archive/plans`
- [Backend result and data contract refactor — implementation checklist](archive/plans/result-handling-refactor-plan.md) — `archive/plans`
- [Audit business readability — completed plan](archive/plans/audit-business-readability-plan.md) — nested v1 identities delivered; cutover rehearsal deferred to release hardening.
- [Centralized error messages — completed plan](archive/plans/centralized-error-messages-plan.md) — typed `.resx` messages delivered; closure checks not re-run.
- [Rate limiting — completed plan](archive/plans/rate-limiting-plan.md) — one policy catalogue replacing the Identity and Tenant limiters; full suite left to the PR.
- [Folder organization — completed plan](archive/plans/folder-organization-plan.md) — Web infrastructure, EF configurations and functional test projects grouped by concern; moves only.
- [Access administration in Application — completed plan](archive/plans/access-application-plan.md) — AccessService replaced by commands, queries, a reader and a store; one commit.

## Templates

Reusable skeletons; these are not approved BHMS contracts.

- [Contract document template](templates/contract.md)
- [Decision document template](templates/decision.md)
- [Evidence document template](templates/evidence.md)
- [Guide document template](templates/guide.md)
- [Plan document template](templates/plan.md)
- [Runbook document template](templates/runbook.md)
