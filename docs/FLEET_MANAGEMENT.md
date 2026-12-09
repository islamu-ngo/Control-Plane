<!-- ABOUTME: Authoritative guide for multi-instance fleet topologies, registration trust, and provider operations. -->
<!-- ABOUTME: Details lifecycle management, reconciliation loops, and provider abstraction across Coolify and Dokploy. -->

# Multi-Instance Fleet Management Architecture

Last Updated: 2026-10-19 Europe/Brussels

## 1. Fleet Architecture Overview

The ISLAMU Control Plane operates as the central control tower for a distributed, heterogeneous fleet of ISLAMU Event instances.

Unlike traditional single-instance consoles, ECP treats every managed Event installation as an autonomous managed node bound to a central authority through directional cryptographic trust.

```mermaid
flowchart TD
    subgraph CP["ISLAMU Control Plane (Central Brain)"]
        Registry["Fleet Registry"]
        Policy["Compatibility & Plan Policy"]
        Ops["Durable Operations Engine"]
        Analytics["Consolidated Analytics Aggregator"]
    end

    subgraph Adapters["Infrastructure Provider Adapters"]
        Coolify["Coolify Provider Adapter"]
        Dokploy["Dokploy Provider Adapter"]
        Direct["Direct Agentless Connector"]
    end

    subgraph Fleet["Managed Fleet Nodes"]
        Inst1["🕌 Main Production Instance<br/>(Dedicated, Single-Tenant)"]
        Inst2["🤝 Non-Profit Fleet Instance<br/>(Multi-Tenant, Free Program)"]
        Inst3["🎮 Demo Sandbox Instance<br/>(Ephemeral, Auto-Purge)"]
        Inst4["🏢 BYOC External Instance<br/>(Customer Cloud, Remote)"]
    end

    CP --> Adapters
    Coolify --> Inst1
    Coolify --> Inst2
    Dokploy --> Inst3
    Direct --> Inst4

    Inst1 -.->|Registration & Health Callbacks| CP
    Inst2 -.->|Registration & Health Callbacks| CP
    Inst3 -.->|Registration & Health Callbacks| CP
    Inst4 -.->|Registration & Health Callbacks| CP
```

---

## 2. Fleet Taxonomy & Instance Profiles

Each instance managed by the Control Plane conforms to a formal domain profile:

### Profile A: Main Production (Islamic Events)
- **Deployment Mode:** `SingleTenant`
- **Infrastructure Placement:** `DedicatedServer`
- **Resource Sizing:** `Large` (Multi-core, dedicated memory, high IOPS)
- **Storage Profile:** `S3Compatible` or high-capacity persistent volume (e.g., 5TB)
- **Erasure Mode:** `RetainedAuthority` (Dedicated PostgreSQL container ensuring GDPR/Islamic privacy erasure guarantees cannot be undone by application backup restores)
- **Operational Goal:** Maximum performance, zero data loss, 99.9% uptime.

### Profile B: Non-Profit Community Fleet
- **Deployment Mode:** `MultiTenant`
- **Infrastructure Placement:** `IsolatedProjectOnSharedServer`
- **Resource Sizing:** `Standard`
- **Storage Profile:** Partitioned multi-tenant storage with quotas (5GB to 50GB per organization)
- **Erasure Mode:** Tenant-scoped transactional erasure
- **Operational Goal:** High density, fair resource sharing, strict tenant isolation, zero noisy-neighbor degradation.

### Profile C: Demo / Evaluation Sandboxes
- **Deployment Mode:** `SingleTenant` or `MultiTenant`
- **Infrastructure Placement:** `ExistingManagedResources`
- **Resource Sizing:** `Small`
- **Storage Profile:** `LocalPersistent` (500MB cap)
- **Backup Policy:** `Disabled`
- **Operational Goal:** Fast provisioning, zero production risk, automatic nightly reset with synthetic test fixtures.

### Profile D: BYOC (Bring Your Own Cloud) External Nodes
- **Deployment Mode:** Governed by customer specification
- **Infrastructure Placement:** Customer-owned infrastructure (Hetzner, AWS, GCP, Bare Metal)
- **Network Topology:** Egress-restricted outbound HTTPS calling ECP; or ECP dispatching via authenticated customer provider connector.
- **Operational Goal:** Complete customer data sovereignty with managed platform reliability.

---

## 3. Mutual Trust & Registration Lifecycle

Instances do not automatically trust the Control Plane, nor does the Control Plane blindly trust connecting containers. Mutual trust is established via a two-phase cryptographic registration ceremony:

```mermaid
sequenceDiagram
    autonumber
    participant CP as Control Plane
    participant Prov as Provider (Coolify/Dokploy)
    participant Inst as Event Instance

    Note over CP,Prov: Phase 1: Injection & Provisioning
    CP->>CP: Generate RegistrationChallenge (Hash-only, 15m TTL)
    CP->>Prov: Dispatch stack manifest with bootstrap token
    Prov->>Inst: Start container with CONTROL_PLANE_URL & CHALLENGE_TOKEN

    Note over Inst,CP: Phase 2: Mutual Trust Handshake
    Inst->>CP: POST /api/management/register (Challenge Token + Public Key)
    CP->>CP: Validate Challenge Token (Constant-time hash comparison)
    CP->>CP: Store Instance Machine Credential
    CP-->>Inst: Issue Signed Directional Access Token (Audience: Event Instance)
    
    Note over CP,Inst: Phase 3: Steady-State Operations
    CP->>Inst: Authenticated Management API Reads (Directional Bearer)
    Inst->>CP: Periodic Health & Quota Telemetry (Directional Bearer)
```

### Directional Credential Separation
To prevent credential confusion and limit the blast radius of any compromised node:
1. **Control Plane → Event Direction:** The Control Plane holds an encrypted client secret or key pair used exclusively to call the instance's `/api/management/*` endpoints.
2. **Event → Control Plane Direction:** The instance holds an issued token used exclusively to post health snapshots, telemetry, and moderation flags back to the Control Plane.

Neither credential grants access to human operator roles or other instances.

---

## 4. Provider Abstraction Architecture (`IInfrastructureProvider`)

To ensure that the Control Plane remains an independent product rather than a vendor-locked Coolify wrapper, all compute orchestration is accessed through the `IInfrastructureProvider` port:

```csharp
namespace Event.ControlPlane.Application.Infrastructure;

public interface IInfrastructureProvider
{
    string ProviderKind { get; } // "coolify", "dokploy", "kamal", "agentless"

    // Connection Health & Validation
    Task<ProviderConnectionResult> ValidateConnectionAsync(
        InfrastructureConnection connection,
        CancellationToken cancellationToken);

    // Deployment Lifecycle
    Task<ProviderDeploymentResult> DeployStackAsync(
        InfrastructureConnection connection,
        EventStackManifest manifest,
        CancellationToken cancellationToken);

    Task<ProviderActionResult> RestartServiceAsync(
        InfrastructureConnection connection,
        string externalServiceIdentifier,
        CancellationToken cancellationToken);

    Task<ProviderActionResult> StopServiceAsync(
        InfrastructureConnection connection,
        string externalServiceIdentifier,
        CancellationToken cancellationToken);

    // Readback & Observation (Pure Reads)
    Task<ProviderServiceObservation> ObserveServiceStateAsync(
        InfrastructureConnection connection,
        string externalServiceIdentifier,
        CancellationToken cancellationToken);

    // Backup Management
    Task<ProviderBackupResult?> TriggerBackupAsync(
        InfrastructureConnection connection,
        string externalServiceIdentifier,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ProviderBackupRecord>> ListBackupsAsync(
        InfrastructureConnection connection,
        string externalServiceIdentifier,
        CancellationToken cancellationToken);
}
```

### Supported Provider Matrix

| Capability | Coolify Connector | Dokploy Connector | Agentless Remote |
|---|---|---|---|
| Stack Deployment | ✅ Supported via API | ✅ Supported via API | ❌ Customer Manages |
| Service Restart | ✅ Supported via API | ✅ Supported via API | ⚠️ Via In-Band Management |
| Service Stop | ✅ Supported via API | ✅ Supported via API | ⚠️ Via In-Band Management |
| Observation Readback | ✅ Container State | ✅ Container State | ✅ Via Health Heartbeat |
| Backup Trigger | ⚠️ Unproven in v1 API | ⚠️ Pending evaluation | ❌ Delegated to Host |
| Backup Listing | ⚠️ Unproven in v1 API | ⚠️ Pending evaluation | ✅ Via Event Manifest |

---

## 5. Durable Operations & At-Most-Once Reconciliation

Infrastructure mutations (deployments, restarts, upgrades) are inherently prone to network timeouts, process crashes, and transient provider outages. 

ECP handles these with a **Durable Operation Engine**:
- **At-Most-Once Execution:** Mutations are claimed with exclusive 60-second distributed leases (`IOperationLeaseManager`).
- **Two-Phase Completion:** A successful provider API response does *not* mark an operation complete; it moves the operation to `state.reconcile`.
- **Truthful Readback:** The reconciliation worker queries the instance's `/api/management/status` endpoint. The operation is marked `InSync` only when the instance reports a fresh, healthy state running the exact desired version.
- **Drift Detection:** If the provider reports healthy containers but the instance cannot answer health probes, the state is recorded as `Drifted` or `Indeterminate`, generating an operational `Incident`.

---

## 6. Rolling Fleet Upgrades & Compatibility Policy

Upgrading a fleet of Event instances requires strict coordination to avoid breaking changes:

1. **Compatibility Gate (`EventCompatibilityPolicy`):** ECP strictly enforces that no deployment or upgrade can proceed unless the target `EventVersion` belongs to an approved, fully qualified tuple (source commit, schema migration lineage, immutable image digest, Keycloak schema, and Cerbos bundle).
2. **Staged Canary Rollout:**
   - **Stage 1 (Canary):** Deploy to Demo Sandbox instances. Execute synthetic health probes and functional test suites.
   - **Stage 2 (Non-Profit Fleet):** Deploy to the multi-tenant instance during approved maintenance windows.
   - **Stage 3 (Production):** Deploy to the primary Islamic Events production instance with pre-flight database backup verification.
   - **Stage 4 (BYOC Fleet):** Notify external BYOC operators of verified upgrade availability or dispatch automated updates for participating nodes.
