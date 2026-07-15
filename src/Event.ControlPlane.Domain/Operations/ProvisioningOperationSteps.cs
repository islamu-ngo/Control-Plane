// ABOUTME: Defines the durable typed step names used by restart-safe provisioning workflows.
// ABOUTME: Keeps persisted operation-step values stable across provisioning, onboarding, and reconciliation.

namespace Event.ControlPlane.Domain.Operations;

public static class ProvisioningOperationSteps
{
    public const string Initialize = "initialize";
    public const string ReconcileProject = "project.reconcile";
    public const string ReconcileEnvironment = "environment.reconcile";
    public const string ReconcileEventStack = "event-stack.reconcile";
    public const string ConfigureEventStack = "event-stack.configure";
    public const string StartEventStack = "event-stack.start";
    public const string RestartEventStack = "event-stack.restart";
    public const string RedeployEventStack = "event-stack.redeploy";
    public const string ReconcileObservedState = "state.reconcile";
    public const string DispatchClientOnboarding = "client-onboarding.dispatch";
    public const string PrepareDedicatedRegistration = "dedicated.registration.prepare";
    public const string WaitForDedicatedProvisioning = "dedicated.provision.wait";
    public const string WaitForDedicatedRegistration = "dedicated.registration.wait";
    public const string VerifyDedicatedHealth = "dedicated.health.verify";
    public const string VerifyDedicatedPostflight = "dedicated.postflight.verify";
    public const string RevalidateTenantPreflight = "tenant.preflight.revalidate";
    public const string ScheduleTenantProvisioning = "tenant.provision.schedule";
    public const string WaitForTenantProvisioning = "tenant.provision.wait";
    public const string Completed = "completed";
}
