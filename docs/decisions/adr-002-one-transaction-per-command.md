# ADR-002: One transaction per command

**Status:** Accepted

## Context

A business change and its audit record must not be saved one without the other, and every module
needs the same rollback and conflict behaviour.

## Decision

`TransactionBehaviour` runs each transactional command once, in one Serializable transaction. The
change and the success audit commit together. A failed result rolls back, and a rejection with a
reason code is then audited as denied. A concurrency conflict returns a neutral 409 and is not
retried.

## Consequences

Handlers do not open transactions or write audit records themselves. Clients decide whether to
try again after a conflict.
