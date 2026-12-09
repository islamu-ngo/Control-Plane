<!-- ABOUTME: Introduces ISLAMU Control Plane as the private operator platform and fleet orchestrator. -->
<!-- ABOUTME: Follows the ISLAMU README convention for project overview, docs, security, and ecosystem links. -->

<a name="readme-top"></a>

<div align="center">

<img src="https://raw.githubusercontent.com/islamu-ngo/Event/develop/assets/images/adopters/ISLAMU/islamu-logo-text-only-v2.png" alt="ISLAMU logo" width="200" />

# ISLAMU Control Plane

Open-source operator platform and fleet orchestrator for the ISLAMU self-hosted software family (in development).

ISLAMU Control Plane governs how ISLAMU software instances are deployed, upgraded, checked, and recovered across a distributed fleet — beginning with ISLAMU Event and extending to ISLAMU Asset and future approved ISLAMU products. It is a fleet intelligence, multi-instance governance, and Bring-Your-Own-Cloud (BYOC) operator platform, not a generic "deploy any Docker image" tool.

> 🚧 **Active Pre-Release Development:** ISLAMU Control Plane has **no official release yet**. We are actively building fleet governance, plan and quota management, consolidated analytics, cross-instance moderation, and BYOC coordination. Pre-built container images and release tags are not yet published.

![GitHub Workflow Status][github-workflow-status-shield]
[![GitHub License][github-license-shield]][github-license-link]
[![GitHub Repo Stars][github-stars-shield]][github-stars-link]
[![GitHub Last Commit][github-last-commit-shield]][github-last-commit-link]
[![Contributors][github-contributors-shield]][github-contributors-link]
[![Discussions][github-discussions-shield]][github-discussions-link]
[![Discord][discord-shield]][discord-link]
[![Documentation][docs-shield]][docs-link]
[![Donate via Stripe][stripe-shield]][stripe-donation-link]

[**Architecture**](docs/ARCHITECTURE.md) · [**Product Vision**](docs/PRODUCT_VISION.md) · [**Scope**](docs/CONTROL_PLANE_SCOPE.md) · [**Fleet Management**](docs/FLEET_MANAGEMENT.md) · [**Production Operations**](docs/PRODUCTION_OPERATIONS.md) · [**Testing**](docs/TESTING.md) · [**Sponsor**](#-sponsors)

</div>

## About ISLAMU Control Plane

ISLAMU Control Plane is a **private operator platform and fleet orchestrator** for the ISLAMU self-hosted software family. It is one application with a product-independent shared core (inventory, operations, scheduling, credentials, permissions, fleet management) and first-party product modules (ISLAMU Event today; ISLAMU Asset and future approved ISLAMU products next), backed by PaaS adapters (PaaSKit, a planned ISLAMU .NET library) that translate infrastructure operations into provider APIs.

It provides multi-instance fleet governance, service plan and storage quota management (for example 5 GB vs. 500 GB vs. 5 TB), a subsidized tenancy program for verified non-profit organizations, consolidated cross-instance analytics, centralized community moderation, and a Bring-Your-Own-Cloud (BYOC) offering — all while maintaining confidential Keycloak BFF security, fail-closed Cerbos authorization, durable operational evidence, and preserving each public product repository (starting with ISLAMU Event) as an independently self-hostable product.

ISLAMU Event is the first supported product module. Event remains the authority on its own business rules, local configuration, migrations, data integrity, and authorized product operations; the Control Plane coordinates how Event installations are deployed, upgraded, checked, and recovered. Asset and other future products will be added as bounded product modules without duplicating the scheduler, audit system, or operator application.

The public ISLAMU Event repository remains independently self-hostable and may not reference private Control Plane code. The private Control Plane may integrate with public Event through planned, explicit boundaries such as public contracts, APIs, or generated clients.

---

## ✨ Who It Serves

### Fleet Operators & Platform Owners

- **🧭 Multi-Instance Fleet Governance:** Register, observe, and govern every ISLAMU Event installation as a stable logical instance rather than a container or provider resource
- **📦 Service Plans & Quotas:** Operator-curated plans with defined storage boundaries (5 GB, 50 GB, 500 GB, 5 TB), active tenant counts, monthly event limits, and enabled feature modules
- **📊 Consolidated Fleet Analytics:** Cross-instance dashboards for events, registrations, storage velocity, version matrix, and backup freshness — without direct database access or telemetry spyware
- **🛡️ Cross-Instance Moderation:** Unified review queue, coordinated response dispatch, and tamper-evident audit logging aligned with Islamic values
- **☁️ Bring-Your-Own-Cloud (BYOC):** Managed peace of mind for sovereign, customer-owned infrastructure with automated compatibility upgrades, security patching, and health observation
- **💳 Non-Profit Tenancy Program:** Subsidized or free multi-tenant hosting for verified mosques, charities, and NGOs with transparent eligibility and renewal cycles
- **🔐 Confidential BFF Security:** Keycloak-owned credentials, Cerbos fail-closed authorization, and Data Protection-wrapped session and connector secrets

### Partners & Agencies

- **🤝 Partner Automation:** Client-credentials authentication via Keycloak service accounts with scoped onboarding, customer creation, and order tracking
- **📣 Outbound Webhooks:** Guaranteed delivery via Svix with stable event identity, replay protection, and partner self-service App Portal access
- **🧾 Operational Evidence Export:** Bounded, deterministic NDJSON exports with explicit count, byte, and truncation headers

### Non-Profit Communities

- **🆓 Fair Subsidized Tenancy:** Transparent eligibility criteria, time-bounded grants, and respectful renewal cycles rather than arbitrary favoritism
- **⚖️ Quota Fairness:** Hard, soft, and advisory enforcement models that prevent any single tenant from starving community resources
- **🕌 Islamic Value-Sensitive Design:** Amanah, Adl, La Darar wa la Dirar, Sidq, and Ihsan embedded into systems architecture

### BYOC Customers

- **🏠 Data Sovereignty:** Customer keeps ownership of compute, storage, and database credentials
- **🔄 Managed Reliability:** Automated backups, release upgrades, compatibility verification, and security monitoring
- **🚪 Emergency Disconnect:** Either party can terminate the management relationship without taking the Event instance offline

### Developers & Contributors

- **🧩 Product-Independent Shared Core:** Inventory, operations, scheduling, credentials, permissions, and fleet management reused across products
- **🔌 Provider-Neutral Adapters:** `IInfrastructureProvider` port keeps infrastructure mechanics commodity-thin and replaceable
- **🧪 Real-Provider Verification:** Serialized integration tests against real Keycloak, Cerbos, Svix, PostgreSQL, and optional Coolify endpoints

---

## 🚀 Deployment & Hosting Options

ISLAMU Control Plane is architected for sovereign self-hosting with explicit ownership boundaries:

| Mode | Target Use Case | Step-by-Step Documentation |
|---|---|---|
| **Production Compose** | PostgreSQL, additive Keycloak provisioner, migration service, API with durable workers, and Interactive Server Blazor BFF behind a reverse proxy. | 📖 **[compose.production.yaml](compose.production.yaml)** and [Production Operations](docs/PRODUCTION_OPERATIONS.md) |
| **Coolify (Managed or External)** | Versioned topology ownership blueprint with one `mandatory-v1` runtime contract; Coolify remains external connectivity only. | 📖 **[control-plane-topologies.json](deploy/coolify/control-plane-topologies.json)** and [Mandatory Stack Operations](docs/MANDATORY_STACK_OPERATIONS.md) |
| **Developer Orchestration** | Local development and cloud-native adaptation via .NET Aspire AppHost. | 📖 **[.NET Aspire AppHost](src/Event.ControlPlane.AppHost/Event.ControlPlane.AppHost.csproj)** |
| **Recovery & Restore** | Integrity-checked recovery set validation before any live mutation; no automated full restore drill. | 📖 **[Testing & Recovery](docs/TESTING.md)** and [Production Operations](docs/PRODUCTION_OPERATIONS.md) |

For hardware sizing, topology ownership, and mandatory dependency pins, consult the **[Mandatory Stack Operations](docs/MANDATORY_STACK_OPERATIONS.md)** and **[Version Compatibility](docs/VERSION_COMPATIBILITY.md)** guides.

---

## 🎨 Operator Console & Accessibility

ISLAMU Control Plane ships a quiet, operational console designed for calm under failure:

- **Design System:** Neutral work surface, dark mineral navigation rail, restrained green authority accents; see [DESIGN.md](DESIGN.md)
- **Accessibility Target:** WCAG 2.2 AA — body contrast ≥ 4.5:1, boundaries ≥ 3:1, complete keyboard operation, one main landmark, skip link, reduced-motion support
- **Fleet Records:** Unframed responsive rows with explicit text status labels; mutation buttons render only when the matching HAL relation is present
- **Command Status:** Stable live-region announcements plus focused non-live result summaries; circuit reconnection never replays a mutation

---

## 🛡️ Enterprise Security & Compliance

Security and privacy fail closed at every layer:

- **🔐 Authentication:** OAuth 2.0 / OIDC human login via Keycloak with MFA owned by the identity provider; service-account client credentials for partner automation — see [Security](docs/SECURITY.md)
- **🛡️ Authorization:** Fail-closed Cerbos PDP evaluation with a closed provider-neutral catalog; no local or Keycloak-role fallback — see [Architecture](docs/ARCHITECTURE.md)
- **🏢 Multi-Instance Isolation:** Directional credential separation between Control Plane → Event and Event → Control Plane; directional tokens scoped to a single instance
- **🗄️ Privacy Erasure:** Managed Event retained-erasure authority with independently retained authority databases; anti-resurrection tombstones
- **🗝️ Secrets Management:** ASP.NET Core Data Protection ciphertext for connector, machine, callback, and registration credentials; no plaintext secrets in PostgreSQL
- **📜 Audit & Provenance:** Immutable provenance manifests, generated-client markings, and fail-closed boundary verification
- **🌐 Public/Private Boundary:** Public Event remains buildable and self-hostable without this repository; dependency direction is enforced by tooling

---

## Roadmap

The product evolves through five distinct phases aligned with the production readiness release gates (G0–G6):

1. **Phase 1: Foundation & Audit Closure** — Satisfy production readiness Must-Fix findings, separate runtime PostgreSQL privileges from migrator superusers, pin the first verified Event deployment tuple, establish native automated CI release verification
2. **Phase 2: Fleet Plans & Non-Profit Program** — Introduce `ServicePlan` and `InstancePlanAssignment`, implement storage quota monitoring (5 GB vs. 500 GB vs. 5 TB), launch non-profit eligibility intake and renewal workflow
3. **Phase 3: Consolidated Fleet Analytics** — Privacy-preserving Event management API metric collectors, cross-instance executive dashboard, capacity exhaustion forecasting and threshold alerts
4. **Phase 4: Provider Abstraction (Coolify + Dokploy)** — Extract `IInfrastructureProvider` port, implement Dokploy connector, qualify multi-provider placement in integration tests
5. **Phase 5: BYOC & Centralized Moderation** — Remote agentless instance adoption for external customer clouds, centralized cross-instance moderation queue and dispatch engine, partner automation portal for enterprise BYOC onboarding

---

## 🤝 Contributing

There are many ways you can contribute to ISLAMU Control Plane:

**Non-Technical:**
- 🐛 [Report bugs][github-issues-link]
- 💡 [Suggest features][github-issues-link]
- 📖 [Improve documentation](docs/ARCHITECTURE.md)
- 📣 Spread the word in your community

**Technical:**
- 💻 Fix bugs & implement features
- 🧪 Author invariant-breaker test suites
- 📊 Profile & optimize durable operation and reconciliation paths
- 🎨 Enhance the operator console (MudBlazor / Blazor Interactive Server)

---

## Quick Start (For Developers & Contributors)

For local development and code contribution, install the .NET SDK pinned in `global.json` (**10.0.301**) and launch the .NET Aspire developer loop:

```bash
git clone https://github.com/islamu-ngo/Event-Control-Plane.git
cd Event-Control-Plane
cp .env.example .env
curl -sSL https://aspire.dev/install.sh | bash # only needed when aspire CLI is not installed
aspire run --apphost src/Event.ControlPlane.AppHost/Event.ControlPlane.AppHost.csproj
```

This orchestrates PostgreSQL, Keycloak, Cerbos, Svix, `src/Event.ControlPlane.API`, `src/Event.ControlPlane.Blazor`, and the Aspire dashboard.

For a locked, serial release verification run:

```bash
dotnet restore Event.ControlPlane.slnx --locked-mode
dotnet build Event.ControlPlane.slnx --configuration Release --no-restore -m:1
dotnet test --solution Event.ControlPlane.slnx --configuration Release --no-build --max-parallel-test-modules 1
```

Bundled Keycloak starts from the isolated development fixture realm. Use the setup-time operator panel to inspect and explicitly create absent realm/client resources. Production deployments must use the additive provisioner, never the development fixture.

### Contributor Onboarding Path
1. Review [`AGENTS.md`](AGENTS.md) and the private repository contract.
2. Read [Architecture](docs/ARCHITECTURE.md) and [Control Plane Scope](docs/CONTROL_PLANE_SCOPE.md) for the product boundary and target architecture guardrails.
3. Check the authoritative [Product Vision](docs/PRODUCT_VISION.md), [Fleet Management](docs/FLEET_MANAGEMENT.md), and [Public/Private Boundary](docs/PUBLIC_PRIVATE_BOUNDARY.md).
4. AI-assisted coding agents must strictly follow [`AGENTS.md`](AGENTS.md) and any repository contract files.

### ✍️ Contributor License Agreement

All non-bot contributors must sign the [ISLAMU Contributor License Agreement][cla-link] before a pull request can be merged. You keep ownership of your contributions, imported public files remain `AGPL-3.0-or-later`, and the CLA serves as the authoritative source for inbound licensing and cross-project open-source reuse terms.

---

## 📚 Documentation: Internal Specifications

ISLAMU Control Plane maintains authoritative in-repository specifications for developers, architecture reviewers, and AI agents:

| Engineering Concern | Authoritative In-Repository Markdown File | What You Will Learn |
|---|---|---|
| **Product Vision** | [`docs/PRODUCT_VISION.md`](docs/PRODUCT_VISION.md) | Fleet intelligence, multi-instance governance, BYOC, and strategic pillars. |
| **Scope & Modules** | [`docs/CONTROL_PLANE_SCOPE.md`](docs/CONTROL_PLANE_SCOPE.md) | Shared core, product modules, PaaS boundary, instance model. |
| **Architecture Boundary** | [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Public/private boundary, imported project shape, BFF and fleet shell. |
| **Fleet Management** | [`docs/FLEET_MANAGEMENT.md`](docs/FLEET_MANAGEMENT.md) | Topologies, registration trust, provider abstraction, reconciliation. |
| **Plans & Quotas** | [`docs/PLANS_AND_QUOTAS.md`](docs/PLANS_AND_QUOTAS.md) | Service plan catalog, quota dimensions, non-profit eligibility. |
| **Fleet Analytics** | [`docs/FLEET_ANALYTICS.md`](docs/FLEET_ANALYTICS.md) | Consolidated analytics, ethical telemetry, dashboards. |
| **BYOC Architecture** | [`docs/BYOC_ARCHITECTURE.md`](docs/BYOC_ARCHITECTURE.md) | Connection models, shared responsibility, data sovereignty. |
| **Cross-Instance Moderation** | [`docs/CROSS_INSTANCE_MODERATION.md`](docs/CROSS_INSTANCE_MODERATION.md) | Abuse reporting, action dispatch, Islamic due process. |
| **PaaSKit (Planned)** | [`docs/PAASKIT.md`](docs/PAASKIT.md) | Planned PaaS adapter library; not yet available. |
| **Security** | [`docs/SECURITY.md`](docs/SECURITY.md) | Security and provenance controls for the private Control Plane. |
| **API Contracts** | [`docs/API.md`](docs/API.md) | Inbound authentication, bootstrap HTTP contracts, HAL, stable errors. |
| **Operations** | [`docs/OPERATIONS.md`](docs/OPERATIONS.md) | Provenance, import readiness, cleanup, Keycloak provisioning. |
| **Testing** | [`docs/TESTING.md`](docs/TESTING.md) | Native .NET build, test, contract generation, boundary verification. |
| **Production Operations** | [`docs/PRODUCTION_OPERATIONS.md`](docs/PRODUCTION_OPERATIONS.md) | Compose/Coolify deployment, recovery, rotation, migration, upgrades. |
| **Mandatory Stack Operations** | [`docs/MANDATORY_STACK_OPERATIONS.md`](docs/MANDATORY_STACK_OPERATIONS.md) | Provider ownership, release gates, health, recovery, incident handoff. |
| **Public/Private Boundary** | [`docs/PUBLIC_PRIVATE_BOUNDARY.md`](docs/PUBLIC_PRIVATE_BOUNDARY.md) | Independent build graphs, immutable provenance, shared-extraction policy. |
| **Cerbos Policy Contributing** | [`docs/CERBOS_POLICY_CONTRIBUTING.md`](docs/CERBOS_POLICY_CONTRIBUTING.md) | Catalog, typed facts, policy review, validation, activation, rollback. |
| **Webhook Events** | [`docs/WEBHOOK_EVENTS.md`](docs/WEBHOOK_EVENTS.md) | Bounded outbound event catalog, canonical envelope, compatibility. |
| **Svix Reconciliation** | [`docs/SVIX_RECONCILIATION.md`](docs/SVIX_RECONCILIATION.md) | Same-identity lookup, retry, deadline, dead-letter contract. |
| **Secret Rotation** | [`docs/SECRET_ROTATION.md`](docs/SECRET_ROTATION.md) | Provider-specific credential rotation, verification, rollback. |
| **Version Compatibility** | [`docs/VERSION_COMPATIBILITY.md`](docs/VERSION_COMPATIBILITY.md) | Dependency ownership, pin consistency, compatibility gates. |
| **Provenance** | [`docs/provenance/import-decision.md`](docs/provenance/import-decision.md) | Approval basis, source facts, import decision, adversarial probes. |
| **AI Agent Contract** | [`AGENTS.md`](AGENTS.md) | Agent and maintainer rules for this private repository. |

---

## 🏗️ Technology Stack

| Layer | Technology |
|---|---|
| Runtime | .NET 10 |
| Architecture | Clean Architecture, native CQS, product-independent shared core |
| UI | Blazor Interactive Server, MudBlazor |
| API | ASP.NET Core, REST/HAL, OpenAPI, Swagger |
| Data | PostgreSQL, EF Core |
| Auth | Keycloak OIDC/OAuth2 |
| Authorization | Cerbos PDP (fail-closed, no fallback) |
| Webhooks | Svix (guaranteed delivery, replay protection) |
| Infrastructure | Coolify connector (provider-neutral `IInfrastructureProvider`), Docker Compose, .NET Aspire |
| Secrets | ASP.NET Core Data Protection ciphertext, environment variables |
| Observability | Serilog, OpenTelemetry |
| Tests | TUnit, bUnit, integration, architecture, and real-provider tests |

## Community

Join the ISLAMU community on [Discord][discord-link] and our [GitHub Discussions][github-discussions-link]. We follow a [Code of Conduct][code-of-conduct] in all our community channels.

Feel free to ask questions, report bugs, participate in discussions, share ideas, request features, or showcase. We would love to hear from you.

> Give us a Star ⭐️

## 🛡️ Security Disclosure

If you discover a security vulnerability in ISLAMU Control Plane, please report it responsibly instead of opening a public issue. We take all legitimate reports seriously and will investigate them promptly. See the [Security Policy][security-policy] for more info.

To disclose any security issues, please email us at [security@openislamu.org][security-email].

### Security fixes from forks

If you maintain a fork of ISLAMU Control Plane and discover or fix a security vulnerability, please report it privately first using the process in our Security Policy instead of opening a public issue or public pull request before coordination.

We are grateful for security fixes from forks. To merge an exact patch into the official ISLAMU Control Plane repository, every non-bot contributor must sign the ISLAMU Contributor License Agreement. This keeps the official codebase compatible with both the public `AGPL-3.0-or-later` release and ISLAMU's alternative licensing path.

If you cannot or do not want to sign the CLA, you can still help by privately sharing the vulnerability details, affected versions, reproduction steps, and the general remediation approach. The ISLAMU maintainers may then implement an independent fix.

## Contributors

### Core Maintainer

|                                                                                                                                                                            Amir Akrari                                                                                                                                                                             |
| :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------: |
|                                                                                                                                         <img src="https://github.com/amirakrari.png" width="200px" alt="Amir Akrari" />                                                                                                                                          |
| <a href="https://github.com/amirakrari"><img src="https://api.iconify.design/devicon:github.svg" width="25px"></a> <a href="https://bsky.app/profile/amirakrari.bsky.social"><img src="https://api.iconify.design/simple-icons:bluesky.svg" width="25px"></a> |

I am deeply grateful to all our amazing contributors.

[![Contributors Image][contributors-image]][contributors-link]

## 💖 Sponsors

Support ISLAMU Control Plane's ongoing development, infrastructure, and open-source mission by becoming a financial sponsor.

* **Monthly Support :** [👉 Support Monthly via Stripe][stripe-monthly-link]

* **One-Time Contribution:** [👉 Donate Once via Stripe][stripe-oneoff-link]

> 💼 To discuss corporate sponsorship, custom invoicing, or enterprise partnerships, email us at [contact@openislamu.org][contact-email].

## 🤝 In-Kind Supporters

Special thanks to the organizations providing free tooling, infrastructure, and licenses to support ISLAMU Control Plane's open-source development. If your organization would like to support ISLAMU Control Plane with in-kind tooling, infrastructure, or software licenses, please reach out to us at [contact@openislamu.org][contact-email].

## 🧰 Public-Repository Tools

We appreciate these generally available public-repository tools. They are not project-specific sponsorships.

- [CodeRabbit][coderabbit-link]: AI code reviews for pull requests.
- [Codecov][codecov-link]: Test coverage reporting.
- [Socket.dev][socket-link]: Dependency security analysis.
- [Imgbot][imgbot-link]: Automated image optimization.
- [Coverity][coverity-scan-link]: Static analysis code scanning you can trust.
- [SonarQube Cloud][sonarqube-cloud-link]: Code quality and security analysis.

## ISLAMU Solutions

- [ISLAMU Event][event-repo-link]: Event Platform & Management System.
- [ISLAMU Configurator][configurator-github-repo-link]: Universal, Offline-first Software Configuration Assistant.
- [I-VSD][ivsd-github-repo-link]: Islamic Value Sensitive Design: A Framework for Provider-Mediated Software Solutions
- [SecretKit][secretkit-repo-link]: Unified Secret Management SDK for .NET
- [ISLAMU Control Plane][github-repo-link]: Open-source operator platform and fleet orchestrator for the ISLAMU self-hosted software family (in development).
- [ISLAMU PaaSKit][paaskit-repo-link]: PaaS adapter library for ISLAMU Control Plane (in development).

## 🙏 Acknowledgement

- [Keycloak][keycloak-link]: An Open Source Identity and Access Management Provider.
- [Cerbos][cerbos-link]: An Open Source Policy Decision Point.
- [Svix][svix-link]: An Open Source Webhooks Service.
- [Coolify][coolify-link]: An Open Source Platform as a Service, alternative to Vercel, Heroku, Netlify, and Railway for easy deploying to your own servers.
- [MudBlazor][mudblazor-link]: An Open Source Blazor UI library that simplifies the creation of beautiful websites and webapps.
- [PostgreSQL][postgresql-link]: The database for the Control Plane.
- [Docker][docker-link]: Container runtime and deployment packaging.
- [.NET][dotnet-link]: The application runtime.

### Open-Source Libraries & Dependencies

Our codebase is enriched by dozens of community-crafted .NET libraries. For the complete, centrally managed dependency list and version pins, see [`Directory.Packages.props`](Directory.Packages.props).

- [.NET][dotnet-link]: The application runtime.
- [ASP.NET Core][aspnet-core-link]: The web and API framework.
- [Entity Framework Core][ef-core-link]: Data access and persistence.
- [TUnit][tunit-link]: Automated .NET tests.
- [bUnit][bunit-link]: Blazor component tests.

*A heartfelt thank you to every open-source author and maintainer whose work (direct or transitive) helps make this project possible.*

## 🌱 Sustainability

ISLAMU is built by one person — **Amir Akrari** — entirely on personal free time and personal funds.

**ISLAMU (ASBL en formation)** (Association Sans But Lucratif — a non-profit association in formation in Belgium) is being established as the operational and legal steward of all ISLAMU open-source projects and charitable activities. Once formally registered with legal personality, ISLAMU ASBL will assume full legal stewardship.

### How ISLAMU sustains itself

ISLAMU will not offer its open-source software as a hosted SaaS. Instead, sustainability is built on:

- **Fundraising & Grants:** Crowdfunding campaigns, foundation grants, and public-interest funding for open-source digital infrastructure
- **Sponsorships:** Ranked sponsorship tiers — sponsors receive recognition and visibility; every euro goes back into the non-profit
- **Official Partnerships & Fleet Tooling:** Organizations that want to offer ISLAMU software as a hosted service can become **Official ISLAMU Partners**. Partners are vetted, listed on the ISLAMU website, and actively recommended and marketed by ISLAMU. Official Partners receive access to fleet tooling. ISLAMU does not compete with its partners by running a commercial SaaS; we empower our partners with tooling and referrals
- **Consultation & Support** — professional consulting around ISLAMU software deployment, customization, and integration

If you are a company or institution that wants to support this work, reach out at [contact@openislamu.org][contact-email] or start a conversation in our [Discord][discord-link].

## 📞 Contact

For any question or problem reporting, please consider opening a [new issue][github-issues-link] or send an email to [contact@openislamu.org][contact-email] or create a new post in our [Discord Server][discord-link].

## Privacy Policy

You can find details [here][privacy-policy].

## 📄 License & Ecosystem Architecture

This project is licensed under the terms of [GNU AGPL-3.0-or-later][license-link].

Imported public Control Plane files preserve the actual license obligations and notices from the public ISLAMU Event repository (`AGPL-3.0-or-later`). This notice does not add new license terms and does not establish proprietary ownership, contributor ownership, revenue terms, or relicensing.

### 🌐 The Three-Pillar Ecosystem

ISLAMU Control Plane operates within ISLAMU's transparent three-pillar model for sustainable open-source governance:

1. **Community Commons (`AGPL-3.0-or-later`):** 100% Free & Open Source for everyone. Any organization or hoster can run a SaaS or self-host under AGPLv3. All SaaS modifications must be published openly, ensuring complete community parity.
2. **Organizational-Use License (Anti-SaaS):** For organizations seeking terms other than `AGPL-3.0-or-later`. Permits operating ISLAMU software for that organization's own operations without AGPL Section 13 network copyleft, while strictly forbidding multi-tenant SaaS or hosted cloud service delivery for third-party organizations.
3. **Official Partner Program:** Certified agencies, hosters, and integrators operating on the same 100% AGPLv3 codebase. Commercial value is generated through quality certification, trust branding, and official directory listings.

For inbound contributor terms and cross-project open-source reuse boundaries, see the [ISLAMU Contributor License Agreement][cla-link].

### Standalone Core And Optional Services

The Control Plane application coordinates fleet operations across supported ISLAMU products. PostgreSQL, Keycloak, Cerbos, Svix, Coolify, and external observability backends are required or optional capabilities depending on topology; see [Production Operations](docs/PRODUCTION_OPERATIONS.md) and [Mandatory Stack Operations](docs/MANDATORY_STACK_OPERATIONS.md). The AGPL-3.0-or-later license applies only to material that ISLAMU owns or is authorized to license; third-party libraries, container images, services, and assets retain their respective licenses.

<div align="right">

[![][back-to-top]][back-to-top-link]

</div>

<!-- LINK GROUP -->

[back-to-top]: https://img.shields.io/badge/-BACK_TO_TOP-151515?style=flat-square
[back-to-top-link]: #readme-top
[official-docs-link]: docs/ARCHITECTURE.md
[docs-link]: docs/ARCHITECTURE.md
[roadmap-link]: https://sites.plane.so/views/b8b7d9fced694f5a9d9a546e9d40d988
[code-of-conduct]: https://github.com/islamu-ngo/Event/blob/develop/CODE_OF_CONDUCT.md
[security-policy]: docs/SECURITY.md
[privacy-policy]: https://openislamu.org/privacy
[license-link]: https://github.com/islamu-ngo/Event/blob/develop/LICENSE
[contact-email]: mailto:contact@openislamu.org
[security-email]: mailto:security@openislamu.org

[github-repo-link]: https://github.com/islamu-ngo/Event-Control-Plane
[github-issues-link]: https://github.com/islamu-ngo/Event-Control-Plane/issues/new
[github-discussions-link]: https://github.com/islamu-ngo/Event-Control-Plane/discussions
[github-contributors-link]: https://github.com/islamu-ngo/Event-Control-Plane/graphs/contributors

[github-workflow-status-shield]: https://img.shields.io/github/actions/workflow/status/islamu-ngo/Event-Control-Plane/control-plane-ci.yml?branch=main&logo=github&style=flat-square
[coverity-scan-shield]: https://img.shields.io/coverity/scan/33311.svg
[coverity-scan-link]: https://scan.coverity.com/projects/islamu-ngo-event
[github-stars-shield]: https://img.shields.io/github/stars/islamu-ngo/Event-Control-Plane?color=594ae2&style=flat-square&logo=github
[github-stars-link]: https://github.com/islamu-ngo/Event-Control-Plane/stargazers
[github-license-shield]: https://img.shields.io/github/license/islamu-ngo/Event-Control-Plane?color=594ae2&logo=github&style=flat-square
[github-license-link]: https://github.com/islamu-ngo/Event-Control-Plane/blob/main/LICENSE
[github-last-commit-shield]: https://img.shields.io/github/last-commit/islamu-ngo/Event-Control-Plane?color=594ae2&style=flat-square&logo=github
[github-last-commit-link]: https://github.com/islamu-ngo/Event-Control-Plane
[github-contributors-shield]: https://img.shields.io/github/contributors/islamu-ngo/Event-Control-Plane?color=594ae2&style=flat-square&logo=github
[github-discussions-shield]: https://img.shields.io/github/discussions/islamu-ngo/Event-Control-Plane?color=594ae2&logo=github&style=flat-square
[discord-shield]: https://img.shields.io/discord/1357505436479131668?color=%237289da&label=Discord&logo=discord&logoColor=%237289da&style=flat-square
[discord-link]: https://discord.gg/wrkY824Yv5
[docs-shield]: https://img.shields.io/badge/Docs-Markdown-3884FF?style=flat-square&logo=markdown&logoColor=white
[stripe-shield]: https://img.shields.io/badge/Donate-Stripe-635BFF?style=flat-square&logo=stripe&logoColor=white

[repobeats-image]: https://repobeats.axiom.co/api/embed/a0f11a3d9b80342b5f5965127c2c45871c9d3397.svg
[contributors-image]: https://contrib.rocks/image?repo=islamu-ngo/Event-Control-Plane
[contributors-link]: https://github.com/islamu-ngo/Event-Control-Plane/graphs/contributors

[keycloak-link]: https://www.keycloak.org/
[cerbos-link]: https://www.cerbos.dev/
[svix-link]: https://www.svix.com/
[mudblazor-link]: https://www.mudblazor.com/
[coolify-link]: https://coolify.io/
[postgresql-link]: https://www.postgresql.org/
[docker-link]: https://www.docker.com/
[dotnet-link]: https://dotnet.microsoft.com/
[aspnet-core-link]: https://dotnet.microsoft.com/apps/aspnet
[ef-core-link]: https://learn.microsoft.com/ef/core/
[stripe-monthly-link]: https://donate.stripe.com/bJeeVeesc9kIdpCbMPaR201
[stripe-oneoff-link]: https://donate.stripe.com/14A6oIesc0Oc2KYg35aR200
[stripe-donation-link]: https://donate.stripe.com/bJeeVeesc9kIdpCbMPaR201

[event-repo-link]: https://github.com/islamu-ngo/Event
[configurator-github-repo-link]: https://github.com/islamu-ngo/Configurator
[ivsd-github-repo-link]: https://github.com/islamu-ngo/Islamic-Value-Sensitive-Design
[secretkit-repo-link]: https://github.com/islamu-ngo/SecretKit
[paaskit-repo-link]: https://github.com/islamu-ngo/PaaSKit

[cla-link]: https://github.com/islamu-ngo/Event/blob/develop/legal/CLA.md
[tunit-link]: https://tunit.dev/
[bunit-link]: https://bunit.dev/