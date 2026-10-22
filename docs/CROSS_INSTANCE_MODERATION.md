<!-- ABOUTME: Architectural specification for cross-instance community moderation and content safety. -->
<!-- ABOUTME: Defines centralized abuse report aggregation, action dispatch, and Islamic ethical compliance. -->

# Cross-Instance Moderation & Community Safety

Last Updated: 2026-10-19 Europe/Brussels

## 1. Overview & Ethical Mission

ISLAMU Event is dedicated to serving community, religious, charitable, and cultural gatherings. 

When operating multiple instances (especially multi-tenant instances hosting dozens of public organizations, as well as connected BYOC nodes), fleet operators carry an **Amanah (Moral Trust)** to ensure platforms are not exploited for:
- Financial fraud, fake fundraisers, or unlicensed donation solicitations.
- Hate speech, harassment, sectarian incitement, or inappropriate content.
- Impersonation of verified mosques or community scholars.
- Spam, phishing, or credential harvesting.

**Cross-Instance Moderation** provides a centralized, privacy-respecting safety apparatus that aggregates abuse reports from across the fleet and dispatches coordinated protective interventions.

```
┌────────────────────────────────────────────────────────────────────────┐
│               CENTRAL CONTROL PLANE MODERATION CONSOLE                  │
│  - Unified Fleet Abuse Queue                                           │
│  - Policy Violation Assessment                                         │
│  - Coordinated Action Dispatch (Quarantine / Suspend / Block)          │
└──────────────▲──────────────────────────────────────────┬──────────────┘
               │ Reports Flagged Content                  │ Dispatches Signed Actions
     ┌─────────┴─────────┐                      ┌─────────┴─────────┐
     │                   │                      │                   │
┌────┴──────────────┐ ┌──┴───────────────┐ ┌────▼──────────────┐ ┌──▼───────────────┐
│ 🕌 Main Instance  │ │ 🤝 Non-Profit    │ │ 🕌 Main Instance  │ │ 🤝 Non-Profit    │
│ Event Flagged     │ │ Fake Charity Rpt │ │ Event Quarantined │ │ Tenant Suspended  │
└───────────────────┘ └──────────────────┘ └───────────────────┘ └───────────────────┘
```

---

## 2. Moderation Workflow & Life Cycle

```mermaid
sequenceDiagram
    autonumber
    participant Att as Attendee / User
    participant Inst as Event Instance
    participant CP as Control Plane
    participant Op as Fleet Moderator

    Att->>Inst: Report Event / Organizer ("Suspicious Charity")
    Inst->>Inst: Create Local FlaggedContent Entry
    Inst->>CP: POST /api/management/moderation-reports (Encrypted payload)
    CP->>CP: Ingest into Fleet Moderation Queue
    Op->>CP: Review Report in Central Blazor Console
    Op->>CP: Approve Moderation Action: "QuarantineEvent" (Reason: "Unverified Zakat Claim")
    CP->>Inst: POST /api/management/moderation-actions (Signed Directive)
    Inst->>Inst: Apply Action: Event unlisted, ticket sales halted
    Inst-->>CP: Acknowledge Execution Receipt
    CP->>CP: Append to Immutable Audit Trail
```

---

## 3. Moderation Action Catalog

Actions dispatched by the Control Plane to target instances are strictly typed:

| Action Identifier | Scope | Impact on Target Instance | Reversible? |
|---|---|---|---|
| `event.quarantine` | Single Event | Unlists event from discovery, disables ticket checkouts; organizers can view reason. | ✅ Yes |
| `event.takedown` | Single Event | Permanently removes event public pages; preserves audit evidence for law enforcement. | ⚠️ Operator Only |
| `organizer.suspend` | Organizer Account | Revokes event creation rights; existing published events enter quarantine. | ✅ Yes |
| `tenant.freeze` | Entire Tenant | Locks all tenant activity on multi-tenant instances; displays administrative contact notice. | ✅ Yes |
| `domain.blocklist` | Fleet-Wide | Prevents any organizer across the fleet from using specified malicious domains or emails. | ✅ Yes |

---

## 4. Principles of Justice (Adl) & Procedural Due Process

Islamic jurisprudence requires that accusations be investigated with proof (**Adl**) and that entities be given an opportunity to clarify misunderstandings.

1. **Mandatory Operator Attributions:**
   Automated algorithmic suspensions are prohibited for permanent actions. Every quarantine or suspension must be authorized by a named human operator (`OperatorAccount`) with an explicit typed rationale.
2. **Transparent Reason Notification:**
   When an event or tenant is quarantined, the affected organizer receives an automated, respectful notice explaining the policy violation and outlining the appeal process.
3. **Appeals & Rectification:**
   Organizers who provide missing verification documentation (e.g., charity registration certificates) can have their events restored with one-click resolution.
4. **Tamper-Evident Audit Ledger:**
   Every moderation action is recorded in the append-only `AuditEntry` database table, preserving the reporter's context, the operator's decision, and the exact timestamps of execution.
