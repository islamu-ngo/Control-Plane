<!-- ABOUTME: Architectural specification for Bring Your Own Cloud (BYOC) managed offerings. -->
<!-- ABOUTME: Defines remote cloud connectivity, shared responsibility, and customer data sovereignty. -->

# Bring Your Own Cloud (BYOC) Architecture

Last Updated: 2026-10-19 Europe/Brussels

## 1. Overview & Business Value

Many organizations, regional Islamic councils, and non-profit federations require strict **data sovereignty**:
- Regulatory mandates (e.g., GDPR in Europe, state-level public records laws).
- Organizational mandates (hosting on dedicated national cloud providers like Hetzner, Scaleway, or OVH).
- Sovereign security requirements preventing third-party access to raw database files.

However, these organizations rarely have the in-house engineering capacity to manage database migrations, CVE security patching, compatibility verification, and backup drills.

The **Bring Your Own Cloud (BYOC)** offering solves this:
> The customer provides the compute, storage, and server infrastructure.
> The ISLAMU ISLAMU Control Plane provides the **management, updates, health monitoring, and operational intelligence**.

```
┌─────────────────────────────────┐
│   ISLAMU EVENT CONTROL PLANE    │
│  Central Operations & Updates   │
└────────────────┬────────────────┘
                 │ Secure TLS Management Channel
                 ▼
┌────────────────────────────────────────────────────────┐
│             CUSTOMER-OWNED CLOUD ENVIRONMENT           │
│   (Hetzner / AWS / Scaleway / On-Prem Private DC)      │
│                                                        │
│  ┌────────────────────────┐  ┌──────────────────────┐  │
│  │ Customer Infrastructure│  │ Customer Data Store  │  │
│  │ (Docker / Coolify / VM)│  │ (PostgreSQL Database)│  │
│  └───────────┬────────────┘  └──────────┬───────────┘  │
│              │                          │              │
│              ▼                          ▼              │
│  ┌──────────────────────────────────────────────────┐  │
│  │                ISLAMU EVENT INSTANCE             │  │
│  │          Runs on customer servers & data         │  │
│  └──────────────────────────────────────────────────┘  │
└────────────────────────────────────────────────────────┘
```

---

## 2. BYOC Connection Models

ECP supports two distinct connectivity patterns depending on the customer's technical preference:

### Model 1: Managed Provider Connector (Recommended)
- **Mechanism:** The customer provisions a server running Coolify or Dokploy in their own cloud account and provides the Control Plane with an encrypted API connector credential.
- **Benefits:** Full lifecycle control. ECP can trigger container redeployments, rolling upgrades, and environment configuration changes automatically.
- **Security:** Credentials stored using ASP.NET Core Data Protection ciphertext with restricted scopes. The customer can revoke the token in their provider panel at any second.

### Model 2: Autonomous Agentless Node (Maximum Sovereignty)
- **Mechanism:** The customer deploys ISLAMU Event manually (via Docker Compose or Kubernetes) and injects the Control Plane's registration endpoint and a one-time challenge token.
- **Handshake:** The instance calls outbound to ECP (`POST /api/management/register`).
- **Communication:** Pure outbound HTTPS from the customer's network to ECP. ECP never requires an open inbound port or SSH access into the customer's firewall.
- **Benefits:** Fits behind strict enterprise firewalls and private VPCs with zero inbound ingress.

---

## 3. Shared Responsibility Model

A clear demarcation of duties is essential for mutual operational success:

| Responsibility Domain | Customer Responsibility | Control Plane Responsibility |
|---|---|---|
| **Underlying Compute & OS** | Server provisioning, kernel patches, OS firewalls | ❌ None |
| **Cloud Billing & Bandwidth** | Provider invoices (Hetzner, AWS, etc.) | ❌ None |
| **Application Software** | ❌ Managed by ECP | Release builds, container images, verified dependencies |
| **Compatibility Verification** | ❌ Automated by ECP | Enforcing compatibility gates (`EventCompatibilityPolicy`) |
| **Schema Migrations** | ❌ Automated by ECP | One-shot migration execution, preflight safety checks |
| **Backup Storage** | Local storage / S3 bucket provisioning | Automated scheduling, verification, and freshness monitoring |
| **Disaster Recovery Drills** | Providing test sandbox environment | Runbook procedures and recovery-set verification |
| **Content Moderation** | First-line community review | Fleet-wide abuse coordination and policy enforcement |

---

## 4. Security & Isolation Guarantees

In accordance with Islamic and enterprise privacy principles:

1. **Zero Database Credential Exfiltration:**
   In the Agentless model, the Control Plane never knows or stores the customer's PostgreSQL credentials. Database passwords remain strictly local to the customer's `.env` configuration.
2. **Directional Token Scoping:**
   Tokens issued to BYOC instances grant access *only* to post telemetry and registration data for that specific instance ID. Compromise of an external customer instance cannot affect any other node in the fleet.
3. **Emergency Disconnect:**
   Either party can terminate the management relationship immediately:
   - The customer revokes the connector token or removes the `CONTROL_PLANE_URL` environment variable.
   - The Control Plane revokes the instance's machine credential, immediately halting all management operations.
   - Upon disconnection, the customer's Event instance **continues running smoothly** as a sovereign, self-hosted deployment.
