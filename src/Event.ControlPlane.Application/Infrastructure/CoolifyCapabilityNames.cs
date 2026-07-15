// ABOUTME: Defines stable names for Coolify capabilities exposed to Control Plane use cases.
// ABOUTME: Maps each capability to the minimum declared Coolify token permission.

using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Infrastructure;

public static class CoolifyCapabilityNames
{
    public const int SnapshotVersion = 1;
    public const string VersionRead = "coolify.version.read";
    public const string TeamRead = "coolify.team.read";
    public const string ProjectsRead = "coolify.projects.read";
    public const string EnvironmentsRead = "coolify.environments.read";
    public const string ServicesRead = "coolify.services.read";
    public const string ServicesSensitiveRead = "coolify.services.sensitive.read";
    public const string DeploymentsRead = "coolify.deployments.read";
    public const string ServersRead = "coolify.servers.read";
    public const string ProjectsWrite = "coolify.projects.write";
    public const string EnvironmentsWrite = "coolify.environments.write";
    public const string ServicesWrite = "coolify.services.write";
    public const string DeploymentsTrigger = "coolify.deployments.trigger";
    public const string ResourcesStartStop = "coolify.resources.start_stop";
    public const string ServicesRestart = "coolify.services.restart";
    public const string ServicesRedeploy = "coolify.services.redeploy";

    internal static CoolifyTokenPermission RequiredPermission(string capability) =>
        capability switch
        {
            ServicesSensitiveRead => CoolifyTokenPermission.ReadSensitive,
            ProjectsWrite or EnvironmentsWrite or ServicesWrite => CoolifyTokenPermission.Write,
            DeploymentsTrigger or ResourcesStartStop or ServicesRestart or ServicesRedeploy =>
                CoolifyTokenPermission.Deploy,
            _ => CoolifyTokenPermission.Read
        };
}
