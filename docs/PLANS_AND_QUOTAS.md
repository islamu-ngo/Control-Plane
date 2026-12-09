<!-- ABOUTME: Authoritative specification for Service Plans, Resource Quotas, and the Non-Profit Eligibility Program. -->
<!-- ABOUTME: Defines storage limits, enforcement tiers, and community subsidy governance. -->

# Plans, Quotas & Non-Profit Governance

Last Updated: 2026-10-19 Europe/Brussels

## 1. Overview & Conceptual Boundary

Resource management in the ISLAMU Event ecosystem operates at two distinct levels:

1. **Instance-Level Administration (Owned by Public Event):**
   Within a single Multi-Tenant Event deployment, instance administrators define tenant configurations, local branding, and feature toggles.
2. **Fleet-Level Service Governance (Owned by ISLAMU Control Plane):**
   The Control Plane defines and enforces the overarching **Service Plans** and **Resource Quotas** allocated to instances and tenants across the fleet.

```
┌────────────────────────────────────────────────────────────────────────┐
│                   CONTROL PLANE SERVICE PLAN CATALOG                    │
│  [Demo: 500MB]   [Non-Profit: 5-50GB]   [Standard: 500GB]   [Prod: 5TB]│
└───────────────────────────────────┬────────────────────────────────────┘
                                    │ Assigns to Instances / Tenants
          ┌─────────────────────────┴─────────────────────────┐
          ▼                                                   ▼
┌─────────────────────────────────┐         ┌─────────────────────────────────┐
│     Dedicated Instance Plan     │         │       Tenant-Level Plan         │
│ Example: 🕌 Main Islamic Events │         │ Example: 🤝 Community Mosque   │
│ - Storage: 5TB Dedicated Volume │         │ - Storage: 10GB Partition       │
│ - Custom Domain: Included       │         │ - Monthly Events: 100           │
│ - Backup: 30-Day Retained       │         │ - Modules: Core Community Only  │
│ - Modules: All Active           │         │ - Subsidy: 100% Eligible NGO    │
└─────────────────────────────────┘         └─────────────────────────────────┘
```

---

## 2. Service Plan Catalog

Service Plans are operator-curated aggregate specifications defining the resource boundaries, feature modules, and operational parameters for a workload.

### Plan Tiers

| Plan Tier | Target Consumer | Storage Quota | Monthly Event Cap | Backup Retention | Cost / Model |
|---|---|---|---|---|---|
| `DemoSandbox` | Prospective users, testing | 500 MB | 10 events | None (Ephemeral) | Free (24h purge) |
| `NonProfitFree` | Small mosques, grassroots NGOs | 5 GB | 50 events | 7-day standard | 100% Subsidized |
| `NonProfitPlus` | Regional centers, active charities | 25 GB | 250 events | 14-day standard | 100% Subsidized |
| `Standard` | Commercial community organizers | 100 GB | 1,000 events | 30-day extended | Commercial |
| `Professional` | High-volume conference operators | 500 GB | Unlimited | 30-day extended | Commercial |
| `InternalEnterprise` | ISLAMU Primary Infrastructure | 5 TB | Unlimited | 30-day retained | Internal Operational |

### Quota Dimensions

Plans define limits along four orthogonal dimensions:

1. **Storage Quota (`storage.total.bytes`):**
   Governs the cumulative disk allocation for uploads, flyer images, audio recordings, and attendee exports.
2. **Tenant Density (`tenants.active.count`):**
   On multi-tenant instances, bounds how many independent tenant organizations can be provisioned.
3. **Event Velocity (`events.monthly.count`):**
   Bounds the number of active, published events created within a 30-day calendar rolling window.
4. **Module Allowlist (`modules.allowed.keys`):**
   Controls which product modules are enabled (e.g., `ticketing.stripe_connect`, `notifications.listmonk`, `ai.copilot`, `federation.atproto`).

---

## 3. Quota Enforcement Mechanisms

To balance platform stability with user dignity, ECP supports three enforcement modes:

```mermaid
flowchart LR
    Usage["Observed Resource Usage"]
    
    Usage -->|< 80%| Normal["🟢 Normal State<br/>No Action"]
    Usage -->|80% - 99%| Advisory["🟡 Soft Warning<br/>Banner Notification in Admin"]
    Usage -->|100% - 110%| Soft["🟠 Grace Window<br/>Warn Operators; 7-Day Grace"]
    Usage -->|> 110%| Hard["🔴 Hard Enforcement<br/>Block New Uploads & Events"]
```

### 1. Advisory Mode (Informational)
- **Trigger:** Consumption reaches 80% of quota limit.
- **Action:** ECP flags the instance in fleet overview; Event instance displays an informational warning to the tenant administrator. No functional restrictions are applied.

### 2. Soft Enforcement (Grace Period)
- **Trigger:** Consumption exceeds 100% up to 110% of quota limit.
- **Action:** Tenant enters a 7-day grace period. Operators are notified via webhook. Existing events and attendee registrations continue uninterrupted, but new media uploads prompt for quota expansion or cleanup.

### 3. Hard Enforcement (Strict Protection)
- **Trigger:** Exceeds 110% of quota or grace period expires without resolution.
- **Action:** The instance management API enforces a write-lock on storage-heavy operations (new event creation and media uploads fail with RFC 7807 `quota_exceeded`). Read-only access, existing ticket verification, and attendee check-ins remain 100% functional.

---

## 4. The Non-Profit Tenancy Program

A core differentiator of ISLAMU Event is providing free, high-quality, privacy-respecting event infrastructure to non-profit Islamic and charitable organizations.

### Eligible Organizations
- Mosques and Islamic Centers
- Non-Profit Charitable Foundations (Zakat/Sadaqah organizations)
- Community Welfare Associations
- Non-Profit Educational & Youth Centers

### Governance Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Applied: Organization submits application
    Applied --> UnderReview: Document hash verified
    UnderReview --> Approved: Eligibility confirmed
    UnderReview --> Rejected: Ineligible criteria
    
    Approved --> Active: NonProfit plan provisioned (1-Year Validity)
    Active --> RenewalDue: 30 days before expiration
    
    RenewalDue --> Active: Annual re-verification approved
    RenewalDue --> GracePeriod: Verification pending at expiry
    
    GracePeriod --> Active: Late verification accepted
    GracePeriod --> Offboarded: No response after 60 days grace
    
    Rejected --> [*]
    Offboarded --> [*]
```

### Verification & Documentation Principles
- **Amanah & Privacy:** ECP does *not* store sensitive non-profit tax or identity documents directly in the database. Applications record the organization's registration number and a cryptographic SHA-256 hash of the verification evidence file stored in encrypted operator object storage.
- **Annual Re-verification:** To prevent dormant tenant sprawl and ensure community resources are actively serving beneficiaries, eligibility grants are valid for 12 months.
- **Dignified Offboarding:** If an organization ceases activity or loses eligibility:
  1. A 30-day notice is dispatched before expiry.
  2. A 30-day grace period follows with full data export tooling enabled.
  3. Archives are preserved for 90 days before secure cryptographic deletion, ensuring no organization loses historical community records.

---

## 5. Domain Model Integration

In the Control Plane domain model, plans integrate with existing customer onboarding structures:

```csharp
// Domain/Plans/ServicePlan.cs
public sealed class ServicePlan
{
    public Guid Id { get; }
    public string Key { get; }
    public string DisplayName { get; }
    public ServicePlanTier Tier { get; }
    public IReadOnlyList<ServicePlanQuotaDefinition> Quotas { get; }
    public IReadOnlyList<EventModulePolicy> AllowedModules { get; }
    public EventResourceProfile ResourceProfile { get; }
    public EventBackupProfile BackupProfile { get; }
    public long Revision { get; }
    public ServicePlanStatus Status { get; }
}

// Domain/Plans/InstancePlanAssignment.cs
public sealed class InstancePlanAssignment
{
    public Guid Id { get; }
    public Guid ManagedEventInstanceId { get; }
    public Guid ServicePlanId { get; }
    public DateTimeOffset EffectiveFrom { get; }
    public DateTimeOffset? ExpiresAt { get; }
    public InstancePlanAssignmentStatus Status { get; }
    public Guid? EligibilityApplicationId { get; }
}
```

The existing `CustomerProvisioningProfile.TenantDefaults.PlanKey` references these catalog definitions, linking onboarding orders directly to fleet-wide quota governance.
