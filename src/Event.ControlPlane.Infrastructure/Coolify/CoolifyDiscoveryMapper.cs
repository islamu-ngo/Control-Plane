// ABOUTME: Projects generated Coolify discovery DTOs into bounded secret-free Application summaries.
// ABOUTME: Rejects missing provider identities instead of inventing defaults or exposing additional data.

using Event.ControlPlane.Application.Infrastructure;
using CoolifyDeployment = Event.ControlPlane.Infrastructure.Coolify.Generated.ApplicationDeploymentQueue;
using CoolifyEnvironment = Event.ControlPlane.Infrastructure.Coolify.Generated.Environment;
using CoolifyProject = Event.ControlPlane.Infrastructure.Coolify.Generated.Project;
using CoolifyServer = Event.ControlPlane.Infrastructure.Coolify.Generated.Server;
using CoolifyService = Event.ControlPlane.Infrastructure.Coolify.Generated.Service;

namespace Event.ControlPlane.Infrastructure.Coolify;

internal static class CoolifyDiscoveryMapper
{
    public static bool TryMapProject(CoolifyProject? source, out CoolifyProjectSummary result)
    {
        result = default!;
        if (source?.Id is not > 0
            || !TryRequired(source.Uuid, 200, out var uuid)
            || !TryOptional(source.Name, 200, out var name))
        {
            return false;
        }

        result = new CoolifyProjectSummary(source.Id.Value, uuid, name);
        return true;
    }

    public static bool TryMapEnvironment(
        CoolifyEnvironment? source,
        string projectUuid,
        out CoolifyEnvironmentSummary result)
    {
        result = default!;
        if (source?.Id is not > 0
            || !TryRequired(source.Uuid, 200, out var uuid)
            || !TryRequired(projectUuid, 200, out var normalizedProjectUuid)
            || !TryOptional(source.Name, 200, out var name))
        {
            return false;
        }

        result = new CoolifyEnvironmentSummary(
            source.Id.Value,
            uuid,
            normalizedProjectUuid,
            name);
        return true;
    }

    public static bool TryMapService(CoolifyService? source, out CoolifyServiceSummary result)
    {
        result = default!;
        if (source?.Id is not > 0
            || source.Environment_id is not > 0
            || source.Server_id is not > 0
            || !TryRequired(source.Uuid, 200, out var uuid)
            || !TryOptional(source.Name, 200, out var name)
            || !TryOptional(source.Service_type, 100, out var serviceType))
        {
            return false;
        }

        result = new CoolifyServiceSummary(
            source.Id.Value,
            uuid,
            name,
            source.Environment_id.Value,
            source.Server_id.Value,
            serviceType);
        return true;
    }

    public static bool TryMapRunningDeployment(
        CoolifyDeployment? source,
        out CoolifyRunningDeploymentSummary result)
    {
        result = default!;
        if (source?.Id is not > 0
            || source.Server_id is <= 0
            || !TryRequired(source.Deployment_uuid, 200, out var deploymentUuid)
            || !TryRequired(source.Application_id, 200, out var applicationId)
            || !TryRequired(source.Status, 100, out var status))
        {
            return false;
        }

        result = new CoolifyRunningDeploymentSummary(
            source.Id.Value,
            deploymentUuid,
            applicationId,
            status,
            source.Server_id);
        return true;
    }

    public static bool TryMapServer(CoolifyServer? source, out CoolifyServerSummary result)
    {
        result = default!;
        if (source?.Id is not > 0
            || !TryRequired(source.Uuid, 200, out var uuid)
            || !TryOptional(source.Name, 200, out var name))
        {
            return false;
        }

        result = new CoolifyServerSummary(
            source.Id.Value,
            uuid,
            name,
            source.Settings?.Is_reachable,
            source.Settings?.Is_usable);
        return true;
    }

    private static bool TryRequired(string? value, int maximumLength, out string normalized)
    {
        normalized = value?.Trim() ?? string.Empty;
        return normalized.Length is > 0 && normalized.Length <= maximumLength;
    }

    private static bool TryOptional(string? value, int maximumLength, out string? normalized)
    {
        normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            normalized = null;
            return true;
        }

        return normalized.Length <= maximumLength;
    }
}
