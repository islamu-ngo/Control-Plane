// ABOUTME: Defines stable HAL link relation names used by shared control-plane UI.
// ABOUTME: Avoids duplicated action strings across embedded and separate Blazor hosts.

namespace Event.ControlPlane.Client.Contracts;

public static class ControlPlaneLinkRelations
{
    public const string Self = "self";
    public const string Bootstrap = "bootstrap";
    public const string Current = "current";
    public const string Plans = "plans";
    public const string Create = "create";
    public const string CreatePreview = "create-preview";
    public const string Edit = "edit";
    public const string Update = "update";
    public const string Delete = "delete";
    public const string Provision = "provision";
    public const string Restart = "restart";
    public const string Redeploy = "redeploy";
    public const string Activate = "activate";
    public const string Suspend = "suspend";
    public const string Archive = "archive";
    public const string Restore = "restore";
    public const string UpdateCapacity = "update-capacity-policy";
    public const string Purge = "purge";
    public const string Reactivate = "reactivate";
    public const string SchedulePurge = "schedule-purge";
    public const string Verify = "verify";
    public const string Retry = "retry";
    public const string Resolve = "resolve";
    public const string Test = "test";
    public const string DeploymentModeRunbook = "deployment-mode-runbook";
    public const string TransitionToMultiTenant = "transition-to-multi-tenant";
    public const string TransitionToSingleTenant = "transition-to-single-tenant";
    public const string Collection = "collection";
    public const string Publish = "publish";
    public const string CreateVersionDraft = "create-version-draft";
    public const string UpdateVersionDraft = "update-version-draft";
    public const string Validate = "validate";
    public const string Preview = "preview";
    public const string LatestRevision = "latest-revision";
    public const string LatestOperation = "latest-operation";
    public const string Approve = "approve";
    public const string Cancel = "cancel";
    public const string RotateCredential = "rotate-credential";
    public const string Disable = "disable";
    public const string Revoke = "revoke";
    public const string Projects = "projects";
    public const string ProjectEnvironments = "project-environments";
    public const string Services = "services";
    public const string RunningDeployments = "running-deployments";
    public const string Servers = "servers";
    public const string Adopt = "adopt";
    public const string BindProviderResources = "bind-provider-resources";
    public const string IssueRegistrationChallenge = "issue-registration-challenge";
    public const string RefreshStatus = "refresh-status";
    public const string PreviewDiff = "preview-diff";
    public const string Clone = "clone";
    public const string PlanAssignment = "plan-assignment";
    public const string Configuration = "configuration";
    public const string SwitchPlan = "switch-plan";
    public const string Apply = "apply";
    public const string Rollback = "rollback";
    public const string Override = "override";
    public const string Lock = "lock";
    public const string Unlock = "unlock";
}
