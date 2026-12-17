# Backend documentation

Business rules are defined by the BHMS specifications. These pages describe how the backend works.

## Architecture

- [Application overview](architecture/application-overview.md)
- [Result handling](architecture/result-handling.md)
- [Audit implementation](architecture/audit-core-implementation.md)
- [Audit visibility](architecture/audit-visibility-policy.md)
- [Localisation](architecture/backend-localization.md)
- [Rate limiting](architecture/rate-limiting.md)

## Decisions

| Record | Decision |
|---|---|
| [ADR-001](decisions/adr-001-data-rules.md) | Rules for business records |
| [ADR-002](decisions/adr-002-one-transaction-per-command.md) | One transaction per command |

## Development

- [Coding standard](development/coding-standard.md)
- [Adding a module](development/new-module.md)
- [Testing strategy](development/testing-strategy.md)
- [Commit convention](development/commit-convention.md)

## Integration

- [Errors](integration/api-error-contract.md) and [pagination](integration/pagination.md)
- Users and access: [identity](integration/users/identity.md),
  [user accounts](integration/users/user-account-management.md),
  [property access](integration/access/property-authorization.md)
- Properties: [hierarchy](integration/properties/hierarchy-contract.md),
  [rooms](integration/properties/room-contract.md)
- [Tenants](integration/tenants/tenant-contract.md) and
  [contracts](integration/contracts/contract-contract.md)
- Billing: [services and prices](integration/billing/service-contract.md),
  [contract services](integration/billing/contract-service-contract.md),
  [meters](integration/billing/meter-contract.md),
  [periods and readings](integration/billing/billing-period-contract.md),
  [charges](integration/billing/charge-contract.md),
  [invoices](integration/billing/invoice-contract.md),
  [payments and debt](integration/billing/payment-contract.md)
- [Reports](integration/reports/report-contract.md) and
  [search](integration/reports/search-contract.md)
- [Audit](integration/audit/audit-read-api-contract.md)

## Operations

- [Deployment](operations/deployment.md)
- [Configuration and secrets](operations/configuration-and-secrets.md)
- [Database migrations](operations/database-migrations.md)
- [Web security and health](operations/web-security-and-health.md)
- [Logging and observability](operations/safe-observability.md)
- [Property access maintenance](operations/property-authorization-maintenance.md)
