<!-- ABOUTME: Describes the private Control Plane architecture boundary before source import. -->
<!-- ABOUTME: Keeps public Event self-hostability separate from private operator tooling. -->

# Architecture

Last Updated: 2026-07-10 Europe/Brussels

## Boundary

Event Control Plane is private operator tooling for ISLAMU Event. The public Event repository remains the self-hostable product and must not depend on private code from this repository.

## Planned source movement

The approved technical move targets these public projects only:

- `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Blazor`
- `/home/amir/ISLAMU/Github/Event/Event.ControlPlane.Client`

Phase 0 does not copy source. It records provenance and governance so a later worker can import the projects intact and verify hashes.

## Current public project shape

`Event.ControlPlane.Blazor` is a Blazor web host. Its public project file references `Event.ControlPlane.Client`, `Event.Web.BffHosting`, `Explore.Secrets`, and `Explore.ServiceDefaults`, and package references for NSwag client generation, MudBlazor, container tooling, and Serilog.

`Event.ControlPlane.Client` is a host-neutral Razor class library for shared components and contracts. Its public project file references `Microsoft.AspNetCore.Components.Web` and `MudBlazor`.

## Generated source

`Event.ControlPlane.Blazor/Clients/EventApiClient.g.cs` is generated. The public Blazor project defines a `GenerateApiClient` MSBuild target that runs `dotnet nswag run nswag.json` when `../schemas/openapi.json` exists, then patches NSwag void returns and trailing whitespace. Future import and review must treat this file as generated.

## Dependency direction

Until a later plan changes it explicitly:

1. Public Event remains buildable and self-hostable without this repository.
2. Private Control Plane may consume public Event APIs/contracts through explicit references.
3. Public Event must not reference private Control Plane projects, packages, or paths.
