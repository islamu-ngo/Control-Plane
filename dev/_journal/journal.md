<!-- ABOUTME: Records durable private Control Plane findings that should survive implementation sessions. -->
<!-- ABOUTME: Captures non-obvious root causes, resolutions, and reusable verification constraints. -->

[2026-07-16 Europe/Brussels] — Provider test lock does not cross process boundaries

**Context**: While verifying the controller-first Phase S architecture gates, a real Keycloak readiness test failed although the same provider configuration was green under exclusive execution.

**Symptom / Observation**: Docker events showed another Aspire test process terminate the verifier's Keycloak container with exit 143 six seconds after startup. The verifier then timed out waiting for readiness.

**Root Cause**: `PlatformTestLock` uses a static `SemaphoreSlim`, which serializes tests only inside one process. Separate project-test or guard processes can still share and tear down the same fixed provider ports and Docker resources.

**Resolution**: Keep provider-backed project tests and canonical guards serialized across processes. Under exclusive execution, the focused Keycloak test passed 1/1 and each platform-dependency guard passed 2/2 without retries, timeout changes, or weakened assertions. A repository-wide lock is deferred until concurrent provider execution is required.

**Why This Matters for Future Work**: A provider readiness timeout can be cross-process teardown rather than product, configuration, Docker-capacity, or flakiness drift. Check Docker event chronology and competing Aspire processes before changing timeouts or retrying.

**References**:
- `tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/PlatformTestLock.cs:6`
- `.omo/evidence/task-20-control-plane-structure-mvc-alignment.txt:313`
- `dev/active/event-reference-alignment/event-reference-alignment-context.md:100`
- Commit: `ba3d3e0630094c5470286780ddc1a51a81a98fb7`

**Promotion Consideration**:
- [ ] Candidate for `docs/QUICK_REFERENCE.md` (new non-inferable rule)
- [ ] Candidate for new `.claude/rules/*.md` entry
- [ ] Candidate for skill update: `<skill name>`
- [ ] Candidate for ADR / `MAJOR_DECISIONS.md`
- [x] Stays in journal only (one-off debugging lesson)

---
