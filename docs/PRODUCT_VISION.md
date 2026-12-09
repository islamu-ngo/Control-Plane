<!-- ABOUTME: Authoritative product vision, purpose, and strategic direction for ISLAMU Control Plane. -->
<!-- ABOUTME: Defines how ICP transcends infrastructure deployment into a multi-product fleet intelligence and BYOC platform. -->

# ISLAMU Control Plane — Product Vision & Strategic Direction

Last Updated: 2026-10-19 Europe/Brussels

## 1. Executive Summary: Beyond the Deployment Wrapper

ISLAMU Control Plane (ECP) is **not** an alternate user interface on top of Coolify, Dokploy, Kamal, or Docker. 

If ECP were merely a web UI triggering API calls to provision containers and kick off backups, it would have no independent value — Coolify and Dokploy already provide robust interfaces for those infrastructure tasks.

Instead, ISLAMU Control Plane is a **Fleet Intelligence, Multi-Instance Governance, and Bring-Your-Own-Cloud (BYOC) Operator Platform** for the ISLAMU self-hosted software family, beginning with ISLAMU Event and extending to ISLAMU Asset and future approved products.

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                       EVENT CONTROL PLANE (THE BRAIN)                       │
│  Fleet Governance  │  Plans & Quotas  │  Analytics  │  Moderation  │  BYOC │
└──────────────────────────────────────┬──────────────────────────────────────┘
                                       │ Coordinates
         ┌─────────────────────────────┼─────────────────────────────┐
         ▼                             ▼                             ▼
┌──────────────────┐          ┌──────────────────┐          ┌──────────────────┐
│ 🕌 Main Instance  │          │ 🤝 Non-Profit    │          │ 🎮 Demo Instance  │
│ Single-Tenant    │          │ Multi-Tenant     │          │ Ephemeral        │
│ Islamic Events   │          │ Eligibility Tier │          │ Auto-Reset 24h   │
└────────┬─────────┘          └────────┬─────────┘          └────────┬─────────┘
         │                             │                             │
┌────────┴─────────────────────────────┴─────────────────────────────┴─────────┐
│              INFRASTRUCTURE ABSTRACTION LAYER (THE HANDS)                    │
│        Coolify Connector   │   Dokploy Connector   │   Bare Engine           │
└──────────────────────────────────────────────────────────────────────────────┘
```

> **The Fundamental Axiom:**
> *Coolify and Dokploy manage containers and servers.*
> *ISLAMU Control Plane manages the **business and governance of running ISLAMU Event fleets**.*

---

## 2. Core Strategic Pillars

### Pillar 1: Infrastructure Provider Agnosticism ("The Hands")
Coolify is one implementation of container orchestration. Dokploy, Kamal, or direct Docker APIs are others.
ECP decouples decision-making from infrastructure execution through an explicit provider abstraction layer (`IInfrastructureProvider`). ECP determines *what* must happen based on policy, capacity, and plan limits; the provider executes *how* it runs on compute.

### Pillar 2: Fleet-Level Plan & Quota Governance
Public Event manages tenants within a single deployment. ECP governs resource allocation across the entire fleet:
- Quota definitions: Storage limits (e.g., 5GB for starter non-profits vs. 500GB for regional hubs vs. 5TB for main production), active tenant counts, monthly event limits, and enabled feature modules.
- Hard, soft, and advisory enforcement models that prevent resource starvation and noisy-neighbor degradation.

### Pillar 3: Consolidated Cross-Instance Fleet Analytics
No single instance has visibility across organizational boundaries. ECP aggregates health, capacity, adoption, and event volume across all registered instances via authenticated management API reads — **without** direct database access, telemetry spyware, or privacy violations.

### Pillar 4: Non-Profit & Islamic Community Tenancy Program
A purpose-built governance workflow enabling verified mosques, Islamic centers, and charitable organizations to receive subsidized or free multi-tenant hosting with automated eligibility verification, time-bounded grants, and respectful renewal cycles.

### Pillar 5: Bring Your Own Cloud (BYOC) Enterprise Offering
External organizations, regional community federations, and enterprise partners can run ISLAMU Event on their own cloud infrastructure (Hetzner, AWS, GCP, on-premise) while connecting to ECP for centralized maintenance, verified compatibility upgrades, security patching, and health observation.

### Pillar 6: Cross-Instance Community Moderation & Safety
Centralized oversight enabling fleet operators to observe flagged content across instances, dispatch coordinated moderation actions, enforce community standards, and maintain an immutable compliance ledger aligned with Islamic values.

---

## 3. The Fleet Reality: Three Distinct Operating Profiles

ISLAMU operates diverse deployment topologies, each with distinct operational invariants:

| Axis | 🕌 Main Production Instance | 🤝 Non-Profit Fleet Instance | 🎮 Demo / Sandbox Instance |
|---|---|---|---|
| **Tenancy Model** | Single-Tenant (Dedicated) | Multi-Tenant (Partitioned) | Single or Multi-Tenant |
| **Target Community** | Primary ISLAMU Islamic Events | Verified Mosques, Charities, NGOs | Prospective Adopters, QA |
| **Storage Quota** | Multi-Terabyte (e.g., 5TB) | 5GB to 50GB per organization | 500MB (Ephemeral) |
| **Plan Tier** | `InternalEnterprise` | `NonProfitSubsidized` | `DemoSandbox` |
| **Backup Profile** | Extended 30-Day Retained | Standard 7-Day Retained | Disabled (Auto-purged daily) |
| **Lifecycle** | High-availability, zero-loss | Guarded tenancy, annual review | Disposable, nightly reset |
| **Erasure Authority** | Dedicated `RetainedAuthority` | Tenant-partitioned erasure | Application Database |

---

## 4. The Six Layers of Product Capability

```
┌────────────────────────────────────────────────────────────────────────┐
│ Layer 6: Partner Ecosystem & Machine Automation (Svix Webhooks, ERP)   │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 5: Bring Your Own Cloud (BYOC) Remote Instance Coordination      │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 4: Cross-Instance Content Moderation & Community Safety          │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 3: Consolidated Fleet Analytics & Capacity Forecasting           │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 2: Plan Catalog, Quotas & Non-Profit Eligibility Governance      │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 1: Instance Lifecycle, Mutual Trust & Compatibility Verification │
├────────────────────────────────────────────────────────────────────────┤
│ Layer 0: Infrastructure Provider Abstraction (Coolify, Dokploy, etc.)   │
└────────────────────────────────────────────────────────────────────────┘
```

### Layer 0: Infrastructure Provider Abstraction
Keeps infrastructure mechanics commodity-thin. The Control Plane application layer interacts solely with typed provider contracts (`IInfrastructureProvider`). Whether provisioning a service on Coolify via API, dispatching to Dokploy, or driving a container directly, the core Control Plane logic remains 100% identical.

### Layer 1: Instance Lifecycle & Mutual Trust
Manages the cryptographic onboarding of Event instances into the fleet:
- One-time registration challenges and directional credential pairing.
- Strict fail-closed compatibility gates (`EventCompatibilityPolicy`) ensuring deployments run only verified release tuples.
- Crash-resilient durable operations with distributed leases and lease-recovery workers.

### Layer 2: Plan & Resource Governance
Provides first-class service plan definitions:
- **Service Plan Catalog**: Operator-curated plans with defined storage boundaries, module allowances, and support levels.
- **Quota Monitoring**: Periodic comparison of actual instance resource consumption against assigned plan limits.
- **Eligibility Workflow**: Intake, evidence validation, approval, and annual audit for non-profit fee waivers.

### Layer 3: Consolidated Fleet Analytics
Aggregates operational metrics across all instances into an executive dashboard:
- Total events organized, registrations processed, and active attendees across the movement.
- Storage consumption and velocity trends (forecasting when a server or tenant will exhaust capacity).
- Version matrix showing fleet-wide upgrade adoption and unpatched security vulnerabilities.
- Backup freshness matrix verifying that every instance has a verifiable recovery point.

### Layer 4: Cross-Instance Moderation & Safety
Maintains community standards across all affiliated instances:
- Unified review queue for content flagged across connected instances.
- Coordinated response dispatch (quarantining events, issuing warnings, revoking tenant credentials).
- Tamper-evident audit logging of all moderation decisions.

### Layer 5: BYOC & Hybrid Management
Enables self-hosters and sovereign organizations to link their independently hosted Event instances to ISLAMU's Control Plane:
- The customer maintains ownership of their data and servers.
- ECP provides managed peace of mind: automated backups, release upgrades, security monitoring, and expert operational oversight.

### Layer 6: Partner Automation
The machine-to-machine API gateway:
- Client-credentials authentication via Keycloak service accounts.
- Automated customer provisioning and order tracking.
- Webhook dispatch via Svix with guaranteed delivery, replay protection, and partner self-service portals.

---

## 5. Islamic Value-Sensitive Design (I-VSD) Alignment

ISLAMU Control Plane embeds Islamic ethical principles into systems architecture:

- **Amanah (Trust & Stewardship):** Customer data and operator credentials are held under strict stewardship. Plaintext secrets are never stored in databases; Data Protection wrapping keys guard sessions; backups must have proven, isolated recovery drills before release claims.
- **Adl (Justice & Equity):** Quotas prevent any single tenant from starving community resources. Free tenancy is administered fairly through transparent eligibility criteria rather than arbitrary favoritism.
- **La Darar wa la Dirar (Harm Prevention):** Fail-closed authorization (Cerbos), verified compatibility gates, and retained privacy-erasure authorities prevent data resurrection and unexpected operational outages.
- **Sidq (Truthfulness in Operations):** Dashboards report actual observed state rather than optimistic assumptions. Reconciliation marks status as drifted or indeterminate when evidence is incomplete, refusing to claim false health.
- **Ihsan (Excellence in Service):** High-reliability architectures, accessible operator interfaces (WCAG 2.2 AA), and clear disaster recovery runbooks.

---

## 6. Implementation Roadmap

The product evolves through five distinct phases aligned with the production readiness release gates (G0–G6):

1. **Phase 1: Foundation & Audit Closure**
   - Satisfy all 17 Must-Fix findings from the I-VSD production readiness audit.
   - Separate runtime PostgreSQL privileges from migrator superusers.
   - Pin the first fully verified Event deployment tuple.
   - Establish native automated CI release verification.

2. **Phase 2: Fleet Plans & Non-Profit Program**
   - Introduce `ServicePlan` and `InstancePlanAssignment` domain entities.
   - Implement storage quota monitoring (5GB vs. 500GB vs. 5TB).
   - Launch the Non-Profit Eligibility verification intake and renewal workflow.

3. **Phase 3: Consolidated Fleet Analytics**
   - Implement privacy-preserving Event management API metric collectors.
   - Build the cross-instance executive dashboard (events, storage, health, version matrix).
   - Integrate capacity exhaustion forecasting and threshold alerts.

4. **Phase 4: Provider Abstraction (Coolify + Dokploy)**
   - Extract the `IInfrastructureProvider` port from the current Coolify client.
   - Implement the Dokploy provider connector.
   - Qualify multi-provider placement in integration tests.

5. **Phase 5: BYOC & Centralized Moderation**
   - Deliver remote agentless instance adoption for external customer clouds.
   - Implement the centralized cross-instance moderation queue and dispatch engine.
   - Expand the partner automation portal for enterprise BYOC onboarding.
