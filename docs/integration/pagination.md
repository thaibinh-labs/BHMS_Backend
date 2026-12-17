# Pagination

## Page numbers

Most lists take `page` (default 1) and `pageSize` (default 20, at most 100) and return:

```json
{ "items": [], "totalCount": 0, "page": 1, "pageSize": 20 }
```

Invalid values return `400 validation_failed`. A page past the end has no items.

In code, a query inherits `PagedQuery<TItem>`, its validator includes `PageRequestValidator<T>`,
and the handler calls `ToPagedResultAsync`. Before that call:

- Apply authorization scope and filters, so totals never reveal hidden rows.
- Order by a unique key.

Count and rows are read separately, so they can differ under concurrent changes.

## Cursors

Audit history uses an opaque cursor instead, with no total. See the
[audit page](audit/audit-read-api-contract.md).
