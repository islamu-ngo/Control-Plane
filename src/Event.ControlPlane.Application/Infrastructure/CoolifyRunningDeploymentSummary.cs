// ABOUTME: Represents a running deployment reported by Coolify.
// ABOUTME: Keeps provider response details outside Application contracts.

namespace Event.ControlPlane.Application.Infrastructure;

public sealed record CoolifyRunningDeploymentSummary(
    int Id,
    string DeploymentUuid,
    string ApplicationId,
    string Status,
    int? ServerId);
