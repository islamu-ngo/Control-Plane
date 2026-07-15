// ABOUTME: Defines one immutable operation entry in the Control Plane authorization catalog.
// ABOUTME: Carries the request, resource, action, classification, attributes, and optional HAL mutation relation.

namespace Event.ControlPlane.Application.Authorization;

public sealed record ControlPlaneAuthorizationCatalogEntry(
    string Operation,
    Type? RequestType,
    string ResourceKind,
    string Action,
    ControlPlaneAuthorizationClassification Classification,
    ControlPlanePrincipalAttributes PrincipalAttributes,
    ControlPlaneResourceAttributes ResourceAttributes,
    string? MutationRelation = null);
