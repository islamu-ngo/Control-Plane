<!-- ABOUTME: Architectural specification for privacy-preserving, consolidated cross-instance fleet analytics. -->
<!-- ABOUTME: Defines telemetry aggregation via management APIs without database access or attendee tracking. -->

# Consolidated Fleet Analytics & Intelligence

Last Updated: 2026-10-19 Europe/Brussels

## 1. Architectural Philosophy: Ethical, Zero-Spyware Intelligence

Most commercial control planes operate telemetry by installing invasive background agents that scrape user databases, log IP addresses, and phone home attendee activities.

In adherence to Islamic Value-Sensitive Design principles (**Avoiding Tajassus / Anti-Surveillance** and **Amanah / Data Stewardship**), ISLAMU Control Plane implements an **ethical, aggregate-only observability architecture**:

```
[❌ FORBIDDEN: Direct DB Scraping or Attendee Telemetry]
ISLAMU Control Plane ───X───> Event Instance Database (PostgreSQL / SQLite)
ISLAMU Control Plane ───X───> Attendee Browser Sessions / IP Logs

[✅ APPROVED: Bounded Management API Aggregation]
ISLAMU Control Plane ───────> GET /api/management/telemetry/summary ───> Event Instance
                             - Total Events (Count)
                             - Active Tenants (Count)
                             - Storage Bytes Consumed (Integer)
                             - System Uptime & Version
```

### Core Invariants
1. **Zero Database Ingestion:** ECP never connects directly to an Event instance's PostgreSQL or SQLite databases.
2. **Zero Personal Data:** Telemetry payloads contain only coarse integer counters, byte sizes, and version strings. No names, email addresses, phone numbers, or event titles enter the Control Plane.
3. **Pull-over-Push Management:** The Control Plane queries instances using authenticated management credentials or accepts bounded health heartbeats via directional tokens.

---

## 2. Aggregated Fleet Telemetry Contract

Instances expose an authenticated management endpoint returning coarse metrics:

```json
{
  "instanceId": "01980000-0000-7000-8000-000000000042",
  "observedAt": "2026-10-19T18:00:00Z",
  "version": "2.4.1",
  "uptimeSeconds": 1209600,
  "metrics": {
    "activeTenantsCount": 42,
    "activeOrganizationsCount": 118,
    "totalEventsPublished": 3241,
    "eventsThisMonth": 218,
    "totalRegistrationsProcessed": 14200,
    "storageUsedBytes": 42949672960,
    "storageQuotaBytes": 107374182400
  },
  "subsystems": {
    "database": "Healthy",
    "storage": "Healthy",
    "keycloak": "Healthy",
    "email": "Healthy"
  }
}
```

---

## 3. Executive Fleet Dashboards

Consolidated analytics enables operators and community leadership to observe the movement's overall impact:

```
┌─────────────────────────────────────────────────────────────────────────────┐
│  ISLAMU EVENT FLEET OBSERVATORY                                 Oct 2026   │
├─────────────────────────────────────────────────────────────────────────────┤
│  INSTANCES          TENANTS               TOTAL EVENTS       ATTENDEES      │
│  4 Active           47 Organizations      3,241 Published    14,200 Served  │
├─────────────────────────────────────────────────────────────────────────────┤
│  FLEET DISTRIBUTION BY WORKLOAD:                                            │
│                                                                             │
│  🕌 Main Production       🤝 Non-Profit Fleet      🎮 Demo Sandboxes        │
│  Events: 2,108            Events: 1,089           Sessions: 89             │
│  Storage: 2.1 TB / 5 TB   Storage: 38 GB / 100 GB Storage: 450 MB / 500 MB │
│  Version: 2.4.1 (Latest)  Version: 2.4.0 (Update) Version: 2.4.1 (Latest)  │
│  Health: 🟢 Healthy       Health: 🟡 2 Quota Warn Health: 🟢 Healthy       │
├─────────────────────────────────────────────────────────────────────────────┤
│  FLEET BACKUP FRESHNESS MATRIX:                                             │
│  - Main Production:       Backup completed 2 hours ago   ✅ VERIFIED        │
│  - Non-Profit Fleet:      Backup completed 14 hours ago  ✅ VERIFIED        │
│  - BYOC Region North:     Backup completed 6 hours ago   ✅ VERIFIED        │
│  - Demo Sandbox:          Backup disabled by policy      ⚪ BY DESIGN       │
└─────────────────────────────────────────────────────────────────────────────┘
```

---

## 4. Operational Intelligence Capabilities

### A. Version Matrix & Security Vulnerability Tracking
The Control Plane correlates the reported `EventVersion` of each instance against the known security advisory database:
- Identifies out-of-date instances requiring CVE patches.
- Evaluates upgrade preflight readiness before operators trigger deployments.
- Ensures fleet nodes remain within supported schema migration boundaries.

### B. Capacity Forecasting & Storage Velocity
By recording periodic storage snapshots in `InstanceSnapshot` records, ECP computes the daily byte growth velocity ($v = \frac{\Delta \text{bytes}}{\Delta \text{time}}$):
- **Exhaustion Prediction:** Estimates the calendar date on which a server or tenant partition will hit 100% capacity.
- **Proactive Alerts:** Dispatches warnings to operators 30 days before estimated disk exhaustion, allowing non-emergency volume expansion.

### C. Fleet Backup Freshness Matrix
Coolify and server panels show raw cron jobs, but cannot tell if an Event application backup actually completed cleanly. ECP tracks:
- Timestamp of latest successful snapshot.
- Archive byte size and checksum verification.
- SLA violation alerts if an active instance has not produced a valid backup within its configured RPO (e.g. 24 hours).

---

## 5. Application Layer Implementation

In `Event.ControlPlane.Application`, analytics is implemented as a read-only query service aggregating existing repository data and management reads:

- `GetFleetOverviewQuery`: Returns cluster-wide totals, instance health breakdowns, and overall storage utilization.
- `GetFleetVersionMatrixQuery`: Groups instances by installed release version and flags upgrade recommendations.
- `GetCapacityForecastQuery`: Calculates historical growth velocity and projected saturation dates.
- `GetBackupStatusMatrixQuery`: Consolidates backup health across all registered nodes.
