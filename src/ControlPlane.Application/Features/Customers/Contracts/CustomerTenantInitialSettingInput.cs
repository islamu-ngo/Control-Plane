// ABOUTME: Defines one typed initial tenant setting for provisioning.
// ABOUTME: Preserves the setting key, value kind, and serialized value contract.

using ControlPlane.Domain.Onboarding;

namespace ControlPlane.Application.Features.Customers;

public sealed record CustomerTenantInitialSettingInput(
    string Key,
    EventTenantSettingValueKind ValueKind,
    string Value);
