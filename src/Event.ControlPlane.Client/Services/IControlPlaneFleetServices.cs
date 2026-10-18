// ABOUTME: Defines host-provided transport boundaries for the managed Event fleet pages.
// ABOUTME: Keeps Razor components independent from generated HTTP clients and server-only authentication.

using Event.ControlPlane.Client.Contracts;

namespace Event.ControlPlane.Client.Services;

public interface IControlPlanePartnerService
{
    Task<ControlPlaneResult<ControlPlanePartnerContext>> GetContextAsync(
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlanePartner>> BootstrapAsync(
        ControlPlanePartnerBootstrapRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlanePartner>> UpdateCapacityPolicyAsync(
        ControlPlaneCapacityPolicyUpdateRequest request,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneCustomerService
{
    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCustomer>>> ListAsync(
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomer>> GetAsync(
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomer>> CreateAsync(
        ControlPlaneCustomerCreateRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomer>> UpdateAsync(
        Guid customerId,
        ControlPlaneCustomerUpdateRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomer>> ArchiveAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomer>> RestoreAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>> GetOperationsSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneFleetOperationsService
{
    Task<ControlPlaneResult<ControlPlaneFleetOperations>> GetAsync(
        ControlPlaneFleetFilter query,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneInfrastructureService
{
    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCoolifyConnection>>> ListAsync(
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> GetAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> CreateAsync(
        ControlPlaneCoolifyConnectionCreateRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> ValidateAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RotateCredentialAsync(
        Guid connectionId,
        ControlPlaneCoolifyCredentialRotationRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> DisableAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RevokeAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyProject>>> ListProjectsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyEnvironment>>> ListEnvironmentsAsync(
        Guid connectionId,
        string projectUuid,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyService>>> ListServicesAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyRunningDeployment>>> ListRunningDeploymentsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyServer>>> ListServersAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneDeploymentService
{
    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneDeployment>>> ListAsync(
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeployment>> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> CreatePreviewAsync(
        ControlPlaneDeploymentCreatePreviewRequest request,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> RepreviewAsync(
        Guid deploymentId,
        ControlPlaneDeploymentSpecification specification,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetRevisionAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetLatestRevisionAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetLatestOperationAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> ApproveAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> ProvisionAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> CancelOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneManagedInstanceService
{
    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneManagedEventInstanceSummary>>> ListAsync(
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneManagedEventInstance>> GetAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneManagedInstanceRegistrationChallenge>> IssueRegistrationChallengeAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneManagedEventInstanceStatus>> RefreshStatusAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RestartAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RedeployAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}

public interface IControlPlaneWebhookPublicationService
{
    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneWebhookPublication>>> ListAsync(
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> GetAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> RetryAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> ResolveAsync(
        Guid publicationId,
        string reason,
        CancellationToken cancellationToken = default);
}
