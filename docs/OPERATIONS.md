<!-- ABOUTME: Defines operational checks for private Control Plane governance and provenance work. -->
<!-- ABOUTME: Gives reproducible commands for manifest validation, boundary checks, and cleanup evidence. -->

# Operations

Last Updated: 2026-07-10 Europe/Brussels

## Phase 0 verification commands

Run from `/home/amir/ISLAMU/Github/Event-Control-Plane` unless noted.

### Verify public source identity

```bash
git -C /home/amir/ISLAMU/Github/Event remote get-url origin
git -C /home/amir/ISLAMU/Github/Event branch --show-current
git -C /home/amir/ISLAMU/Github/Event rev-parse HEAD
```

Expected recorded values for this provenance snapshot:

- Remote: `https://github.com/islamu-ngo/Event.git`
- Branch: `develop`
- Commit: `14b03d485d06fd2296f44223565fa3ee0858da92`

### Verify manifests

Use a script that reads each CSV row, recomputes SHA-256 from `/home/amir/ISLAMU/Github/Event`, and fails if any tracked file is missing, hash-mismatched, or classification sample is unavailable.

### Verify private scope

```bash
git diff --check
git status --short
git -C /home/amir/ISLAMU/Github/Event status --short
```

Allowed changed paths for Phase 0 governance are limited to:

- `AGENTS.md`
- `README.md`
- `NOTICE*` or `LICENSE*` notice artifacts
- `docs/**`
- `.omo/start-work/artifacts/phase-0-governance/**`

## Cleanup receipt

Phase 0 governance work starts no long-lived processes, containers, services, or temp directories. Record that in `.omo/start-work/artifacts/phase-0-governance/cleanup.txt` after verification.
