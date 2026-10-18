// ABOUTME: Provides fail-closed fleet service defaults until a Blazor host registers its API adapter.
// ABOUTME: Prevents shared pages from inventing local data, links, authority, or provider behavior.

using Event.ControlPlane.Client.Contracts;

namespace Event.ControlPlane.Client.Services;

internal sealed class UnconfiguredFleetClient :
    IControlPlanePartnerService,
    IControlPlaneCustomerService,
    IControlPlaneInfrastructureService,
    IControlPlaneDeploymentService,
    IControlPlaneManagedInstanceService,
    IControlPlaneFleetOperationsService,
    IControlPlaneWebhookPublicationService
{
    private static readonly ControlPlaneProblem Problem = new(
        "control_plane_adapter_not_configured",
        "The control-plane API adapter is not configured for this host.");

    public Task<ControlPlaneResult<ControlPlanePartnerContext>> GetContextAsync(
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlanePartnerContext>();

    public Task<ControlPlaneResult<ControlPlanePartner>> BootstrapAsync(
        ControlPlanePartnerBootstrapRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlanePartner>();

    public Task<ControlPlaneResult<ControlPlanePartner>> UpdateCapacityPolicyAsync(
        ControlPlaneCapacityPolicyUpdateRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlanePartner>();

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCustomer>>> IControlPlaneCustomerService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlanePage<ControlPlaneCustomer>>();

    Task<ControlPlaneResult<ControlPlaneCustomer>> IControlPlaneCustomerService.GetAsync(
        Guid customerId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneCustomer>();

    public Task<ControlPlaneResult<ControlPlaneCustomer>> CreateAsync(
        ControlPlaneCustomerCreateRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCustomer>();

    public Task<ControlPlaneResult<ControlPlaneCustomer>> UpdateAsync(
        Guid customerId,
        ControlPlaneCustomerUpdateRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCustomer>();

    public Task<ControlPlaneResult<ControlPlaneCustomer>> ArchiveAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCustomer>();

    public Task<ControlPlaneResult<ControlPlaneCustomer>> RestoreAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCustomer>();

    public Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>> GetOperationsSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCustomerOperationsSummary>();

    public Task<ControlPlaneResult<ControlPlaneFleetOperations>> GetAsync(
        ControlPlaneFleetFilter query,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneFleetOperations>();

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCoolifyConnection>>> IControlPlaneInfrastructureService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlanePage<ControlPlaneCoolifyConnection>>();

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> IControlPlaneInfrastructureService.GetAsync(
        Guid connectionId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> CreateAsync(
        ControlPlaneCoolifyConnectionCreateRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> ValidateAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RotateCredentialAsync(
        Guid connectionId,
        ControlPlaneCoolifyCredentialRotationRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> DisableAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RevokeAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneCoolifyConnection>();

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyProject>>> ListProjectsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<IReadOnlyList<ControlPlaneCoolifyProject>>();

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyEnvironment>>> ListEnvironmentsAsync(
        Guid connectionId,
        string projectUuid,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<IReadOnlyList<ControlPlaneCoolifyEnvironment>>();

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyService>>> ListServicesAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<IReadOnlyList<ControlPlaneCoolifyService>>();

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyRunningDeployment>>> ListRunningDeploymentsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<IReadOnlyList<ControlPlaneCoolifyRunningDeployment>>();

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyServer>>> ListServersAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<IReadOnlyList<ControlPlaneCoolifyServer>>();

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneDeployment>>> IControlPlaneDeploymentService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlanePage<ControlPlaneDeployment>>();

    Task<ControlPlaneResult<ControlPlaneDeployment>> IControlPlaneDeploymentService.GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneDeployment>();

    public Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> CreatePreviewAsync(
        ControlPlaneDeploymentCreatePreviewRequest request,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneDeploymentPreview>();

    public Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> RepreviewAsync(
        Guid deploymentId,
        ControlPlaneDeploymentSpecification specification,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneDeploymentPreview>();

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetRevisionAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneDeploymentRevision>();

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetLatestRevisionAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneDeploymentRevision>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetLatestOperationAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> ApproveAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneDeploymentRevision>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> ProvisionAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> CancelOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneManagedEventInstanceSummary>>>
        IControlPlaneManagedInstanceService.ListAsync(
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlanePage<ControlPlaneManagedEventInstanceSummary>>();

    Task<ControlPlaneResult<ControlPlaneManagedEventInstance>> IControlPlaneManagedInstanceService.GetAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneManagedEventInstance>();

    public Task<ControlPlaneResult<ControlPlaneManagedInstanceRegistrationChallenge>>
        IssueRegistrationChallengeAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneManagedInstanceRegistrationChallenge>();

    public Task<ControlPlaneResult<ControlPlaneManagedEventInstanceStatus>> RefreshStatusAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneManagedEventInstanceStatus>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RestartAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RedeployAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        NotConfiguredAsync<ControlPlaneProvisioningOperation>();

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneWebhookPublication>>>
        IControlPlaneWebhookPublicationService.ListAsync(
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlanePage<ControlPlaneWebhookPublication>>();

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.GetAsync(
        Guid publicationId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneWebhookPublication>();

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.RetryAsync(
        Guid publicationId,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneWebhookPublication>();

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.ResolveAsync(
        Guid publicationId,
        string reason,
        CancellationToken cancellationToken) =>
        NotConfiguredAsync<ControlPlaneWebhookPublication>();

    private static Task<ControlPlaneResult<T>> NotConfiguredAsync<T>() =>
        Task.FromResult(ControlPlaneResult.Failure<T>(ControlPlaneResultKind.NotConfigured, Problem));
}
