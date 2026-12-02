# Contract service API contract

| Metadata | Value |
| --- | --- |
| Type | contract |
| Status | current |
| Owner | Binh Vo |
| Authority | [MG-04 specification](../../../../BHMS_Specifications/01-domain/meter-service-specification.md) sections 13.3 and 13.7; [MG-03 specification](../../../../BHMS_Specifications/01-domain/contract-deposit-specification.md) section 15.2; DEC-088 and DEC-091 in the [decision log](../../../../BHMS_Specifications/00-foundation/decision-log.md) |
| Last reviewed | 2026-11-30 (slice E implemented: Contract assignments and the policy resolver) |

Covers which price series a Contract uses for each service, month by month
(`REQ-CONTRACT-006`, `REQ-SERVICE-003`). Services, series and versions are in the
[service contract](service-contract.md). Errors follow the
[Problem Details contract](../api-error-contract.md).

## Concepts

- **Default:** a Contract with no assignment for a service uses the service's default series.
- **Assignment:** a record that, from a start month (`YYYY-MM`) on, makes the Contract use another
  series of the same service (`series`), no charge for the service (`not_applicable`), or the
  default series again (`default`). It is not part of the Contract terms, so it can change while
  the Contract is active.
- **History:** assignments are never edited or deleted. For a month the latest assignment whose
  start month is not after it wins; among two of the same month, the later one.
- **Resolution:** after picking the series, the month uses its `active` version with the latest
  start month not after the month. A series without such a version resolves to `version: null`;
  charge calculation treats that as missing.

## Capabilities

| Route | Needs |
| --- | --- |
| Set an assignment | `billing.manage` (Owner and Manager) |
| Read | `billing.read` (Owner, Manager and Cashier) |

## Routes

Base: `/api/v1/properties/{propertyId}/contracts/{contractId}/services`. A Contract of another
Property returns `404 resource_not_found`.

| Method and path | Purpose | Success |
| --- | --- | --- |
| `GET /?month=YYYY-MM` | What the Contract uses in a month, and every assignment | `200` |
| `POST /` | Add an assignment | `201`, the assignment |

### Set an assignment

Body: `serviceId`, `startMonth`, `choice` (`series`, `not_applicable` or `default`), `seriesId`
(only and always for `series`; a series of the same service) and `reason` (required).

| Check | Error |
| --- | --- |
| `startMonth` not `YYYY-MM`, or `seriesId` given or missing against the choice | `400 validation_failed` |
| A service or series of another Property, or a series of another service | `404 resource_not_found` |
| The Contract is `ended` or `cancelled` | `409 lifecycle_conflict` |
| `startMonth` is not after the last month the Contract's charges are final | `409 lifecycle_conflict` |

Response: `id`, `serviceId`, `startMonth`, `choice`, `seriesId`, `seriesName`, `reason`,
`createdAt`.

### Read

`month` defaults to the current business month. Response: `month`, `services` and
`assignments` (oldest first, each as in the set response). Each service, by code: `serviceId`,
`serviceCode`, `serviceName`, `category`, `source` (`default` while the Contract follows the default series, including after choosing `default`; `assignment` when it is pinned to another series or not charged), `applies`
(`false` for `not_applicable`, by assignment or by a `not_applicable` version), `seriesId`,
`seriesName`, `timing` and `version` (as in the service list, or `null`).

## Audit

`contract.service_assign` on the Contract records the service `Code`, `StartMonth` and `Choice`,
with the reason.
