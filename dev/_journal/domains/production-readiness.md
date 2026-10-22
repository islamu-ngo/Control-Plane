# Production readiness lessons

Last Updated: 2026-10-22 Europe/Brussels

## Evidence is not admission

Inspected `EventCompatibilityPolicy.Evaluate()` always refuses; `RecoverySetTests` verifies supplied-set integrity and explicitly restores nothing. A successful fixture, matching checksum or exit status cannot supply missing producer identity, required case execution or actual restore proof. Keep these evidence categories separate in native test tooling and release decisions.

## Graph gaps require bounded source inspection

The graph found tracked Operations tests but not the untracked compatibility policy. A zero-impact result on a dirty tree cannot establish absence of callers. Read the exact source/configuration/test owners when coverage is missing and record that limit.

## Greenfield freedom does not cancel recovery duties

There is no reason to carry legacy DTOs or write a plaintext-ring migration utility for disposable development state. This does not make unknown volumes disposable or permit an old backup to revive revoked credentials/erased records after launch. Repeated startup on the current schema and future captured-byte recovery test different properties from old-version compatibility.

## Qualify before admitting without a bypass

Keeping all runtime work refused until the last programme phase would make earlier live qualification unreachable. Implement one environment/resource-bound policy first, use it for isolated qualification, and require a separate production admission artifact later. Revalidate each remote effect; effects already sent remain reconciliation work.

The [ADR](../../../docs/internal/adr/ADR-001-production-admission-and-recovery.md) owns these decisions. The [required backlog](../../backlog/event-control-plane-production-readiness-follow-ups.md) retains the programme's full obligations. These are planning lessons from source inspection, not executed production findings.
