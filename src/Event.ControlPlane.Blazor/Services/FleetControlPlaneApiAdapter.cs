// ABOUTME: Adapts the generated private Control Plane API client to transport-neutral fleet UI services.
// ABOUTME: Preserves server HAL affordances and maps failures without exposing response or credential details.

using System.Text.Json;
using Event.ControlPlane.Client.Contracts;
using Event.ControlPlane.Client.Services;
using Api = Event.ControlPlane.Blazor.Api;

namespace Event.ControlPlane.Blazor.Services;

public sealed class FleetControlPlaneApiAdapter(
    Api.IControlPlaneApiClient apiClient,
    ILogger<FleetControlPlaneApiAdapter> logger) :
    IControlPlanePartnerService,
    IControlPlaneCustomerService,
    IControlPlaneInfrastructureService,
    IControlPlaneDeploymentService,
    IControlPlaneManagedInstanceService,
    IControlPlaneFleetOperationsService,
    IControlPlaneWebhookPublicationService
{
    public Task<ControlPlaneResult<ControlPlanePartnerContext>> GetContextAsync(
        CancellationToken cancellationToken = default) =>
        SendAsync(
            apiClient.GetPartnerAccountContextAsync,
            context => new ControlPlanePartnerContext(
                context.Partner is null ? null : MapPartner(context.Partner),
                MapLinks(context._links)),
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlanePartner>> BootstrapAsync(
        ControlPlanePartnerBootstrapRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.BootstrapPartnerAccountAsync(
                new Api.BootstrapPartnerAccountRequest { DisplayName = request.DisplayName },
                token),
            MapPartner,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlanePartner>> UpdateCapacityPolicyAsync(
        ControlPlaneCapacityPolicyUpdateRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.UpdateControlPlaneCapacityPolicyAsync(
                new Api.UpdateControlPlaneCapacityPolicyRequest
                {
                    ExpectedRevision = request.ExpectedRevision,
                    MaximumActiveCustomers = request.Policy.MaximumActiveCustomers,
                    MaximumManagedInstancesPerCustomer = request.Policy.MaximumManagedInstancesPerCustomer,
                    MaximumActiveOperations = request.Policy.MaximumActiveOperations,
                    MaximumActiveOnboardingPerCustomer = request.Policy.MaximumActiveOnboardingPerCustomer,
                    MaximumProviderProfilesPerCustomer = request.Policy.MaximumProviderProfilesPerCustomer,
                    MaximumActiveOperationsPerDeployment = request.Policy.MaximumActiveOperationsPerDeployment
                },
                token),
            MapPartner,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCustomer>>> IControlPlaneCustomerService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ListCustomerAccountsAsync(pageNumber, pageSize, token),
            page => new ControlPlanePage<ControlPlaneCustomer>(
                [.. page.Items.Select(MapCustomer)],
                page.PageNumber,
                page.PageSize,
                page.TotalCount,
                page.TotalPages,
                MapLinks(page._links)),
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneCustomer>> IControlPlaneCustomerService.GetAsync(
        Guid customerId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.GetCustomerAccountAsync(customerId, token),
            MapCustomer,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCustomer>> CreateAsync(
        ControlPlaneCustomerCreateRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.CreateCustomerAccountAsync(
                Guid.CreateVersion7().ToString("N"),
                new Api.CreateCustomerAccountRequest
                {
                    DisplayName = request.DisplayName,
                    ExternalReference = request.ExternalReference,
                    CommercialAttributionReference = request.CommercialAttributionReference
                },
                token),
            MapCustomer,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCustomer>> UpdateAsync(
        Guid customerId,
        ControlPlaneCustomerUpdateRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.UpdateCustomerAccountAsync(
                customerId,
                Guid.CreateVersion7().ToString("N"),
                new Api.UpdateCustomerAccountRequest
                {
                    ExpectedRevision = request.ExpectedRevision,
                    DisplayName = request.DisplayName,
                    ExternalReference = request.ExternalReference,
                    CommercialAttributionReference = request.CommercialAttributionReference
                },
                token),
            MapCustomer,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCustomer>> ArchiveAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ArchiveCustomerAccountAsync(
                customerId,
                Guid.CreateVersion7().ToString("N"),
                new Api.CustomerLifecycleRequest { ExpectedRevision = expectedRevision },
                token),
            MapCustomer,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCustomer>> RestoreAsync(
        Guid customerId,
        long expectedRevision,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RestoreCustomerAccountAsync(
                customerId,
                Guid.CreateVersion7().ToString("N"),
                new Api.CustomerLifecycleRequest { ExpectedRevision = expectedRevision },
                token),
            MapCustomer,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCustomerOperationsSummary>> GetOperationsSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetCustomerOperationsSummaryAsync(customerId, token),
            MapCustomerSummary,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneFleetOperations>> GetAsync(
        ControlPlaneFleetFilter query,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetFleetOperationsAsync(
                query.CustomerAccountId,
                query.RegistrationState is null ? null : MapRegistration(query.RegistrationState.Value),
                query.EventDeploymentMode is null ? null : MapEventDeploymentMode(query.EventDeploymentMode.Value),
                query.HealthState is null ? null : MapHealth(query.HealthState.Value),
                query.ProviderState is null ? null : MapProviderState(query.ProviderState.Value),
                query.HasOpenIncident,
                query.FreshnessState is null ? null : MapFreshnessState(query.FreshnessState.Value),
                MapFleetSort(query.Sort),
                query.PageNumber,
                query.PageSize,
                token),
            MapFleet,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneCoolifyConnection>>> IControlPlaneInfrastructureService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ListInfrastructureConnectionsAsync(pageNumber, pageSize, token),
            page => new ControlPlanePage<ControlPlaneCoolifyConnection>(
                [.. page.Items.Select(MapConnection)],
                page.PageNumber,
                page.PageSize,
                page.TotalCount,
                page.TotalPages,
                MapLinks(page._links)),
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> IControlPlaneInfrastructureService.GetAsync(
        Guid connectionId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.GetCoolifyConnectionAsync(connectionId, token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> CreateAsync(
        ControlPlaneCoolifyConnectionCreateRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.CreateCoolifyConnectionAsync(
                new Api.CreateCoolifyConnectionRequest
                {
                    Endpoint = request.Endpoint,
                    TeamReference = request.TeamReference,
                    TokenPermissions = [.. request.TokenPermissions.Select(MapTokenPermission)],
                    Credential = request.Credential
                },
                token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> ValidateAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ValidateCoolifyConnectionAsync(connectionId, token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RotateCredentialAsync(
        Guid connectionId,
        ControlPlaneCoolifyCredentialRotationRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RotateCoolifyCredentialAsync(
                connectionId,
                new Api.RotateCoolifyCredentialRequest
                {
                    TokenPermissions = [.. request.TokenPermissions.Select(MapTokenPermission)],
                    Credential = request.Credential
                },
                token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> DisableAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.DisableCoolifyConnectionAsync(connectionId, token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneCoolifyConnection>> RevokeAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RevokeCoolifyConnectionAsync(connectionId, token),
            MapConnection,
            cancellationToken);

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyProject>>> ListProjectsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ListCoolifyProjectsAsync(connectionId, token),
            projects => (IReadOnlyList<ControlPlaneCoolifyProject>)[.. projects.Select(project =>
                new ControlPlaneCoolifyProject(project.Id, project.Uuid, project.Name))],
            cancellationToken);

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyEnvironment>>> ListEnvironmentsAsync(
        Guid connectionId,
        string projectUuid,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ListCoolifyEnvironmentsAsync(connectionId, projectUuid, token),
            environments => (IReadOnlyList<ControlPlaneCoolifyEnvironment>)[.. environments.Select(environment =>
                new ControlPlaneCoolifyEnvironment(
                    environment.Id,
                    environment.Uuid,
                    environment.ProjectUuid,
                    environment.Name))],
            cancellationToken);

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyService>>> ListServicesAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ListCoolifyServicesAsync(connectionId, token),
            services => (IReadOnlyList<ControlPlaneCoolifyService>)[.. services.Select(service =>
                new ControlPlaneCoolifyService(
                    service.Id,
                    service.Uuid,
                    service.Name,
                    service.EnvironmentId,
                    service.ServerId,
                    service.ServiceType))],
            cancellationToken);

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyRunningDeployment>>> ListRunningDeploymentsAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ListCoolifyRunningDeploymentsAsync(connectionId, token),
            deployments => (IReadOnlyList<ControlPlaneCoolifyRunningDeployment>)[.. deployments.Select(deployment =>
                new ControlPlaneCoolifyRunningDeployment(
                    deployment.Id,
                    deployment.DeploymentUuid,
                    deployment.ApplicationId,
                    deployment.Status,
                    deployment.ServerId))],
            cancellationToken);

    public Task<ControlPlaneResult<IReadOnlyList<ControlPlaneCoolifyServer>>> ListServersAsync(
        Guid connectionId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ListCoolifyServersAsync(connectionId, token),
            servers => (IReadOnlyList<ControlPlaneCoolifyServer>)[.. servers.Select(server =>
                new ControlPlaneCoolifyServer(
                    server.Id,
                    server.Uuid,
                    server.Name,
                    server.IsReachable,
                    server.IsUsable))],
            cancellationToken);

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneDeployment>>> IControlPlaneDeploymentService.ListAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ListEventDeploymentsAsync(pageNumber, pageSize, token),
            page => new ControlPlanePage<ControlPlaneDeployment>(
                [.. page.Items.Select(MapDeployment)],
                page.PageNumber,
                page.PageSize,
                page.TotalCount,
                page.TotalPages,
                MapLinks(page._links)),
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneDeployment>> IControlPlaneDeploymentService.GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.GetEventDeploymentAsync(deploymentId, token),
            MapDeployment,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> CreatePreviewAsync(
        ControlPlaneDeploymentCreatePreviewRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.CreateEventDeploymentPreviewAsync(
                new Api.CreateEventDeploymentPreviewRequest
                {
                    CustomerAccountId = request.CustomerAccountId,
                    InfrastructureConnectionId = request.InfrastructureConnectionId,
                    DisplayName = request.DisplayName,
                    Specification = MapSpecification(request.Specification)
                },
                token),
            MapPreview,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneDeploymentPreview>> RepreviewAsync(
        Guid deploymentId,
        ControlPlaneDeploymentSpecification specification,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.UpdateEventDeploymentPreviewAsync(
                deploymentId,
                new Api.UpdateEventDeploymentPreviewRequest
                {
                    Specification = MapSpecification(specification)
                },
                token),
            MapPreview,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetRevisionAsync(
        Guid deploymentId,
        long revision,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetEventDeploymentRevisionAsync(deploymentId, revision, token),
            MapRevision,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> GetLatestRevisionAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetLatestEventDeploymentRevisionAsync(deploymentId, token),
            MapRevision,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetLatestOperationAsync(
        Guid deploymentId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetLatestEventDeploymentOperationAsync(deploymentId, token),
            MapOperation,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneDeploymentRevision>> ApproveAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ApproveEventDeploymentRevisionAsync(
                deploymentId,
                revision,
                new Api.ApproveEventDeploymentRevisionRequest
                {
                    SpecificationHash = specificationHash,
                    PreviewHash = previewHash
                },
                token),
            MapRevision,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> ProvisionAsync(
        Guid deploymentId,
        long revision,
        string specificationHash,
        string previewHash,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.ProvisionEventDeploymentRevisionAsync(
                deploymentId,
                revision,
                idempotencyKey,
                new Api.ProvisionEventDeploymentRequest
                {
                    SpecificationHash = specificationHash,
                    PreviewHash = previewHash
                },
                token),
            MapOperation,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> GetOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.GetProvisioningOperationAsync(
                operationId,
                cancellationToken: token),
            MapOperation,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> CancelOperationAsync(
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.CancelProvisioningOperationAsync(operationId, token),
            MapOperation,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneManagedEventInstanceSummary>>>
        IControlPlaneManagedInstanceService.ListAsync(
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ListManagedEventInstancesAsync(pageNumber, pageSize, token),
            page => new ControlPlanePage<ControlPlaneManagedEventInstanceSummary>(
                [.. page.Items.Select(MapManagedInstanceSummary)],
                page.PageNumber,
                page.PageSize,
                page.TotalCount,
                page.TotalPages,
                MapLinks(page._links)),
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneManagedEventInstance>> IControlPlaneManagedInstanceService.GetAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.GetManagedEventInstanceAsync(
                managedEventInstanceId,
                cancellationToken: token),
            MapManagedInstance,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneManagedInstanceRegistrationChallenge>>
        IssueRegistrationChallengeAsync(
            Guid managedEventInstanceId,
            CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.IssueManagedInstanceRegistrationChallengeAsync(
                managedEventInstanceId,
                token),
            challenge => new ControlPlaneManagedInstanceRegistrationChallenge(
                challenge.ManagedEventInstanceId,
                challenge.RegistrationToken,
                challenge.ExpiresAt,
                new Dictionary<string, string>(challenge.EnvironmentVariables, StringComparer.Ordinal),
                MapLinks(challenge._links)),
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneManagedEventInstanceStatus>> RefreshStatusAsync(
        Guid managedEventInstanceId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RefreshManagedEventInstanceStatusAsync(
                managedEventInstanceId,
                cancellationToken: token),
            status => new ControlPlaneManagedEventInstanceStatus(
                status.ManagedEventInstanceId,
                status.EventInstanceId,
                MapEventDeploymentMode(status.DeploymentMode),
                status.EventVersion,
                status.ManagementApiVersion,
                MapCompatibility(status.CompatibilityState),
                MapHealth(status.HealthState),
                status.ObservedAt,
                status.RefreshedAt,
                MapLinks(status._links)),
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RestartAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RestartManagedEventInstanceAsync(
                managedEventInstanceId,
                idempotencyKey,
                token),
            MapOperation,
            cancellationToken);

    public Task<ControlPlaneResult<ControlPlaneProvisioningOperation>> RedeployAsync(
        Guid managedEventInstanceId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            token => apiClient.RedeployManagedEventInstanceAsync(
                managedEventInstanceId,
                idempotencyKey,
                token),
            MapOperation,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlanePage<ControlPlaneWebhookPublication>>>
        IControlPlaneWebhookPublicationService.ListAsync(
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ListOutboundWebhookPublicationsAsync(pageNumber, pageSize, token),
            page => new ControlPlanePage<ControlPlaneWebhookPublication>(
                [.. page.Items.Select(MapWebhookPublication)],
                page.PageNumber,
                page.PageSize,
                page.TotalCount,
                page.TotalPages,
                MapLinks(page._links)),
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.GetAsync(
        Guid publicationId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.GetOutboundWebhookPublicationAsync(publicationId, token),
            MapWebhookPublication,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.RetryAsync(
        Guid publicationId,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.RetryOutboundWebhookPublicationAsync(publicationId, token),
            MapWebhookPublication,
            cancellationToken);

    Task<ControlPlaneResult<ControlPlaneWebhookPublication>> IControlPlaneWebhookPublicationService.ResolveAsync(
        Guid publicationId,
        string reason,
        CancellationToken cancellationToken) =>
        SendAsync(
            token => apiClient.ResolveOutboundWebhookPublicationAsync(
                publicationId,
                new Api.ResolveOutboundWebhookPublicationRequest { Reason = reason },
                token),
            MapWebhookPublication,
            cancellationToken);

    private async Task<ControlPlaneResult<TModel>> SendAsync<TResponse, TModel>(
        Func<CancellationToken, Task<TResponse>> send,
        Func<TResponse, TModel> map,
        CancellationToken cancellationToken)
    {
        try
        {
            return ControlPlaneResult.Success(map(await send(cancellationToken)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Api.ControlPlaneApiException<Api.ProblemDetails> exception)
        {
            return ApiFailure<TModel>(exception.StatusCode, exception.Result);
        }
        catch (Api.ControlPlaneApiException exception)
        {
            return ApiFailure<TModel>(exception.StatusCode);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Control Plane API adapter failed before receiving a usable response ({ExceptionType}).",
                exception.GetType().FullName);
            return ControlPlaneResult.Failure<TModel>(
                ControlPlaneResultKind.Unavailable,
                new ControlPlaneProblem(
                    "control_plane_api_unavailable",
                    "The control-plane API is temporarily unavailable."));
        }
    }

    private ControlPlaneResult<T> ApiFailure<T>(
        int statusCode,
        Api.ProblemDetails? problem = null)
    {
        var descriptor = DescribeFailure(statusCode);
        var code = ReadProblemCode(problem) ?? descriptor.Code;
        var message = problem?.Detail is { Length: > 0 and <= 512 } detail
            ? detail
            : descriptor.Message;
        logger.LogWarning(
            "Control Plane API request failed with status {StatusCode} and code {ProblemCode}.",
            statusCode,
            code);
        return ControlPlaneResult.Failure<T>(
            descriptor.Kind,
            new ControlPlaneProblem(
                code,
                message,
                statusCode,
                ReadValidationErrors(problem)));
    }

    private static (ControlPlaneResultKind Kind, string Code, string Message) DescribeFailure(int statusCode) =>
        statusCode switch
        {
            400 or 422 => (
                ControlPlaneResultKind.ValidationFailed,
                "control_plane_api_validation_failed",
                "The control-plane API rejected the request."),
            401 => (
                ControlPlaneResultKind.Unauthenticated,
                "control_plane_api_unauthenticated",
                "Sign in to access the control-plane API."),
            403 => (
                ControlPlaneResultKind.Forbidden,
                "control_plane_api_forbidden",
                "You are not allowed to access the control-plane API."),
            404 => (
                ControlPlaneResultKind.NotFound,
                "control_plane_api_not_found",
                "The control-plane API resource was not found."),
            409 => (
                ControlPlaneResultKind.Conflict,
                "control_plane_api_conflict",
                "The request conflicted with the current control-plane state."),
            429 => (
                ControlPlaneResultKind.RateLimited,
                "control_plane_api_rate_limited",
                "The control-plane API rate limit was reached."),
            502 or 503 or 504 => (
                ControlPlaneResultKind.Unavailable,
                "control_plane_api_unavailable",
                "The control-plane API is temporarily unavailable."),
            _ => (
                ControlPlaneResultKind.Failed,
                "control_plane_api_failed",
                "The control-plane API request failed.")
        };

    private static string? ReadProblemCode(Api.ProblemDetails? problem)
    {
        if (problem?.AdditionalProperties.TryGetValue("code", out var value) != true
            || value is not JsonElement { ValueKind: JsonValueKind.String } element)
        {
            return null;
        }

        var code = element.GetString();
        return code is { Length: > 0 and <= 128 }
               && code.All(character =>
                   char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.')
            ? code
            : null;
    }

    private static IReadOnlyList<string> ReadValidationErrors(Api.ProblemDetails? problem)
    {
        if (problem?.AdditionalProperties.TryGetValue("errors", out var value) != true
            || value is not JsonElement { ValueKind: JsonValueKind.Object } errors)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var property in errors.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in property.Value.EnumerateArray())
            {
                var message = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (message is { Length: > 0 and <= 512 })
                {
                    result.Add($"{property.Name}: {message}");
                }

                if (result.Count == 32)
                {
                    return result;
                }
            }
        }

        return result;
    }

    private static ControlPlanePartner MapPartner(Api.PartnerAccountView partner) =>
        new(
            partner.Id,
            partner.DisplayName,
            MapAccountStatus(partner.Status),
            partner.Revision,
            new ControlPlaneCapacityPolicy(
                Required(partner.CapacityPolicy.MaximumActiveCustomers, "capacityPolicy.maximumActiveCustomers"),
                Required(partner.CapacityPolicy.MaximumManagedInstancesPerCustomer, "capacityPolicy.maximumManagedInstancesPerCustomer"),
                Required(partner.CapacityPolicy.MaximumActiveOperations, "capacityPolicy.maximumActiveOperations"),
                Required(partner.CapacityPolicy.MaximumActiveOnboardingPerCustomer, "capacityPolicy.maximumActiveOnboardingPerCustomer"),
                Required(partner.CapacityPolicy.MaximumProviderProfilesPerCustomer, "capacityPolicy.maximumProviderProfilesPerCustomer"),
                Required(partner.CapacityPolicy.MaximumActiveOperationsPerDeployment, "capacityPolicy.maximumActiveOperationsPerDeployment")),
            partner.CreatedAt,
            partner.UpdatedAt);

    private static ControlPlaneCustomer MapCustomer(Api.CustomerAccountResource customer) =>
        new(
            customer.Id,
            customer.PartnerAccountId,
            customer.DisplayName,
            customer.ExternalReference,
            customer.CommercialAttributionReference,
            MapAccountStatus(customer.Status),
            customer.Revision,
            customer.CreatedAt,
            customer.UpdatedAt,
            MapLinks(customer._links));

    private static ControlPlaneCustomerOperationsSummary MapCustomerSummary(
        Api.CustomerOperationsSummaryResource resource)
    {
        var summary = resource.Summary;
        var customer = summary.Customer;
        return new(
            new ControlPlaneCustomer(
                customer.Id,
                customer.PartnerAccountId,
                customer.DisplayName,
                customer.ExternalReference,
                customer.CommercialAttributionReference,
                MapAccountStatus(customer.Status),
                customer.Revision,
                customer.CreatedAt,
                customer.UpdatedAt,
                ControlPlaneHal.EmptyLinks),
            summary.DeploymentCount,
            summary.ManagedInstanceCount,
            summary.OperationCount,
            summary.IncidentCount,
            summary.SupportGrantCount,
            [.. summary.Deployments.Select(deployment => new ControlPlaneCustomerDeployment(
                deployment.Id,
                deployment.DisplayName,
                deployment.Status.ToString(),
                MapEventDeploymentMode(deployment.EventDeploymentMode),
                deployment.UpdatedAt))],
            [.. summary.ManagedInstances.Select(instance => new ControlPlaneCustomerManagedInstance(
                instance.Id,
                instance.DeploymentId,
                instance.DisplayName,
                MapEventDeploymentMode(instance.EventDeploymentMode),
                MapRegistration(instance.RegistrationState),
                MapTrust(instance.TrustState),
                MapCompatibility(instance.CompatibilityState),
                MapHealth(instance.HealthState),
                instance.ProviderState,
                instance.ObservedAt,
                instance.IsFresh,
                instance.UpdatedAt))],
            [.. summary.Operations.Select(operation => new ControlPlaneCustomerOperation(
                operation.Id,
                operation.Kind.ToString(),
                operation.Status.ToString(),
                operation.DeploymentId,
                operation.ManagedEventInstanceId,
                operation.ClientOnboardingOrderId,
                operation.CurrentStep,
                operation.TerminalErrorCode,
                operation.UpdatedAt))],
            [.. summary.Incidents.Select(incident => new ControlPlaneCustomerIncident(
                incident.Id,
                incident.ManagedEventInstanceId,
                incident.DeploymentId,
                incident.Code,
                incident.Severity.ToString(),
                incident.Status.ToString(),
                incident.UpdatedAt))],
            [.. summary.SupportGrants.Select(grant => new ControlPlaneCustomerSupportGrant(
                grant.Id,
                grant.ManagedEventInstanceId,
                grant.AccessMode.ToString(),
                grant.Status.ToString(),
                grant.ExpiresAt))],
            MapLinks(resource._links));
    }

    private static ControlPlaneFleetOperations MapFleet(Api.FleetOperationsResource resource) =>
        new(
            [.. resource.Items.Select(instance => new ControlPlaneFleetInstance(
                instance.Id,
                instance.CustomerAccountId,
                instance.CustomerDisplayName,
                MapAccountStatus(instance.CustomerStatus),
                instance.DeploymentId,
                instance.DisplayName,
                MapEventDeploymentMode(instance.EventDeploymentMode),
                MapEnvironment(instance.Environment),
                MapRegistration(instance.RegistrationState),
                MapTrust(instance.TrustState),
                MapCompatibility(instance.CompatibilityState),
                MapHealth(instance.HealthState),
                MapProviderState(instance.ProviderState),
                MapFreshnessState(instance.FreshnessState),
                instance.OpenIncidentCount,
                instance.ObservedAt,
                instance.UpdatedAt))],
            new ControlPlaneFleetSummary(
                resource.Summary.Total,
                resource.Summary.Healthy,
                resource.Summary.Degraded,
                resource.Summary.Unavailable,
                resource.Summary.UnknownHealth,
                resource.Summary.ProviderDrifted,
                resource.Summary.ProviderIndeterminate,
                resource.Summary.Stale,
                resource.Summary.WithOpenIncidents),
            resource.PageNumber,
            resource.PageSize,
            resource.TotalCount,
            resource.TotalPages,
            resource.IsTruncated,
            MapLinks(resource._links));

    private static ControlPlaneManagedEventInstanceSummary MapManagedInstanceSummary(
        Api.ManagedEventInstanceSummaryResource instance) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DisplayName,
            MapEventDeploymentMode(instance.EventDeploymentMode),
            MapEnvironment(instance.Environment),
            MapOrigin(instance.Origin),
            instance.PublicEndpoint,
            instance.EventVersion,
            MapRegistration(instance.RegistrationState),
            MapTrust(instance.TrustState),
            MapCompatibility(instance.CompatibilityState),
            instance.UpdatedAt,
            MapLinks(instance._links));

    private static ControlPlaneManagedEventInstance MapManagedInstance(
        Api.ManagedEventInstanceResource instance) =>
        new(
            instance.Id,
            instance.CustomerAccountId,
            instance.DeploymentId,
            instance.DisplayName,
            MapEventDeploymentMode(instance.EventDeploymentMode),
            MapEnvironment(instance.Environment),
            MapOrigin(instance.Origin),
            instance.PublicEndpoint,
            instance.ManagementEndpoint,
            instance.EventInstanceId,
            instance.EventVersion,
            instance.ManagementApiVersion,
            MapRegistration(instance.RegistrationState),
            MapTrust(instance.TrustState),
            MapCompatibility(instance.CompatibilityState),
            [.. instance.ProviderBindings.Select(MapProviderBinding)],
            instance.LatestHealth is null
                ? null
                : new ControlPlaneManagedEventInstanceHealth(
                    MapHealth(instance.LatestHealth.HealthState),
                    MapCompatibility(instance.LatestHealth.CompatibilityState),
                    instance.LatestHealth.EventVersion,
                    instance.LatestHealth.ObservedAt,
                    instance.LatestHealth.ReceivedAt),
            [.. instance.OperationalCapabilities.Select(capability => new ControlPlaneOperationalCapability(
                capability.Capability,
                capability.State switch
                {
                    Api.ManagedInstanceOperationalCapabilityState.Available =>
                        ControlPlaneOperationalCapabilityState.Available,
                    Api.ManagedInstanceOperationalCapabilityState.Unavailable =>
                        ControlPlaneOperationalCapabilityState.Unavailable,
                    Api.ManagedInstanceOperationalCapabilityState.ManualActionRequired =>
                        ControlPlaneOperationalCapabilityState.ManualActionRequired,
                    _ => throw new InvalidOperationException("Unknown operational capability state.")
                },
                capability.ReasonCode,
                capability.Description,
                capability.DeepLink))],
            [.. instance.OperationalWarnings.Select(warning => new ControlPlaneOperationalWarning(
                warning.Code,
                MapIncidentSeverity(warning.Severity),
                warning.Message,
                warning.ObservedAt))],
            [.. instance.Incidents.Select(incident => new ControlPlaneOperationalIncident(
                incident.Id,
                incident.Code,
                MapIncidentSeverity(incident.Severity),
                incident.Status switch
                {
                    Api.IncidentStatus.Open => ControlPlaneIncidentStatus.Open,
                    Api.IncidentStatus.Acknowledged => ControlPlaneIncidentStatus.Acknowledged,
                    Api.IncidentStatus.Resolved => ControlPlaneIncidentStatus.Resolved,
                    _ => throw new InvalidOperationException("Unknown incident status.")
                },
                incident.Title,
                incident.OpenedAt,
                incident.UpdatedAt))],
            [.. instance.OperationalEvents.Select(operationEvent => new ControlPlaneOperationalEvent(
                operationEvent.Category,
                operationEvent.Code,
                operationEvent.State,
                operationEvent.DetailCode,
                operationEvent.OperationId,
                operationEvent.OccurredAt))],
            instance.CreatedAt,
            instance.UpdatedAt,
            MapLinks(instance._links));

    private static ControlPlaneWebhookPublication MapWebhookPublication(
        Api.OutboundWebhookPublicationResource publication) =>
        new(
            publication.Id,
            publication.PartnerAccountId,
            publication.CustomerAccountId,
            publication.OwnerType,
            publication.OwnerId,
            publication.EventType,
            publication.SchemaVersion,
            publication.PayloadHash,
            publication.PayloadLength,
            publication.Status switch
            {
                Api.OutboundWebhookPublicationStatus.Pending => ControlPlaneWebhookPublicationStatus.Pending,
                Api.OutboundWebhookPublicationStatus.Claimed => ControlPlaneWebhookPublicationStatus.Claimed,
                Api.OutboundWebhookPublicationStatus.RetryScheduled =>
                    ControlPlaneWebhookPublicationStatus.RetryScheduled,
                Api.OutboundWebhookPublicationStatus.Ambiguous => ControlPlaneWebhookPublicationStatus.Ambiguous,
                Api.OutboundWebhookPublicationStatus.Published => ControlPlaneWebhookPublicationStatus.Published,
                Api.OutboundWebhookPublicationStatus.DeadLettered =>
                    ControlPlaneWebhookPublicationStatus.DeadLettered,
                _ => throw new InvalidOperationException("Unknown outbound webhook publication status.")
            },
            publication.AttemptCount,
            publication.OccurredAt,
            publication.CreatedAt,
            publication.LastAttemptAt,
            publication.NextAttemptAt,
            publication.FailureCode,
            publication.PublishedAt,
            publication.DeadLetteredAt,
            publication.ResolvedByOperatorAccountId,
            publication.ResolutionReason,
            publication.ResolvedAt,
            publication.PayloadPurgedAt,
            MapLinks(publication._links));

    private static ControlPlaneIncidentSeverity MapIncidentSeverity(Api.IncidentSeverity severity) =>
        severity switch
        {
            Api.IncidentSeverity.Low => ControlPlaneIncidentSeverity.Low,
            Api.IncidentSeverity.Medium => ControlPlaneIncidentSeverity.Medium,
            Api.IncidentSeverity.High => ControlPlaneIncidentSeverity.High,
            Api.IncidentSeverity.Critical => ControlPlaneIncidentSeverity.Critical,
            _ => throw new InvalidOperationException("Unknown incident severity.")
        };

    private static ControlPlaneProviderResourceBinding MapProviderBinding(
        Api.ManagedInstanceProviderBindingResource binding) =>
        new(
            binding.Id,
            binding.InfrastructureConnectionId,
            binding.Kind switch
            {
                Api.ManagedInstanceProviderResourceKind.Server => ControlPlaneProviderResourceKind.Server,
                Api.ManagedInstanceProviderResourceKind.Project => ControlPlaneProviderResourceKind.Project,
                Api.ManagedInstanceProviderResourceKind.Environment => ControlPlaneProviderResourceKind.Environment,
                Api.ManagedInstanceProviderResourceKind.Service => ControlPlaneProviderResourceKind.Service,
                Api.ManagedInstanceProviderResourceKind.Database => ControlPlaneProviderResourceKind.Database,
                _ => throw new InvalidOperationException("Unknown provider resource kind.")
            },
            binding.Role switch
            {
                Api.ManagedInstanceProviderResourceRole.Placement => ControlPlaneProviderResourceRole.Placement,
                Api.ManagedInstanceProviderResourceRole.Runtime => ControlPlaneProviderResourceRole.Runtime,
                Api.ManagedInstanceProviderResourceRole.Data => ControlPlaneProviderResourceRole.Data,
                _ => throw new InvalidOperationException("Unknown provider resource role.")
            },
            binding.ExternalReference,
            binding.Ownership switch
            {
                Api.ProviderResourceOwnership.PreExisting => ControlPlaneProviderResourceOwnership.PreExisting,
                Api.ProviderResourceOwnership.CreatedByControlPlane =>
                    ControlPlaneProviderResourceOwnership.CreatedByControlPlane,
                _ => throw new InvalidOperationException("Unknown provider resource ownership.")
            },
            binding.FirstObservedAt,
            binding.LastObservedAt);

    private static ControlPlaneCoolifyConnection MapConnection(Api.CoolifyConnectionResource connection) =>
        new(
            connection.Id,
            connection.Endpoint,
            connection.TeamReference,
            connection.Status switch
            {
                Api.InfrastructureConnectionStatus.Enabled => ControlPlaneInfrastructureConnectionStatus.Enabled,
                Api.InfrastructureConnectionStatus.Disabled => ControlPlaneInfrastructureConnectionStatus.Disabled,
                Api.InfrastructureConnectionStatus.Revoked => ControlPlaneInfrastructureConnectionStatus.Revoked,
                _ => throw new InvalidOperationException("Unknown infrastructure connection status.")
            },
            connection.LastValidatedAt,
            connection.LastSuccessfulValidationAt,
            connection.LastValidationSucceeded,
            connection.LastValidationErrorCode,
            connection.ProviderVersion,
            connection.CapabilitySnapshotVersion,
            connection.CapabilitySnapshotObservedAt,
            [.. connection.DeclaredTokenPermissions.Select(MapTokenPermission)],
            [.. connection.Capabilities],
            connection.UpdatedAt,
            MapLinks(connection._links));

    private static ControlPlaneCoolifyTokenPermission MapTokenPermission(
        Api.CoolifyTokenPermission permission) =>
        permission switch
        {
            Api.CoolifyTokenPermission.Read => ControlPlaneCoolifyTokenPermission.Read,
            Api.CoolifyTokenPermission.ReadSensitive => ControlPlaneCoolifyTokenPermission.ReadSensitive,
            Api.CoolifyTokenPermission.Write => ControlPlaneCoolifyTokenPermission.Write,
            Api.CoolifyTokenPermission.Deploy => ControlPlaneCoolifyTokenPermission.Deploy,
            _ => throw new InvalidOperationException("Unknown Coolify token permission.")
        };

    private static Api.CoolifyTokenPermission MapTokenPermission(
        ControlPlaneCoolifyTokenPermission permission) =>
        permission switch
        {
            ControlPlaneCoolifyTokenPermission.Read => Api.CoolifyTokenPermission.Read,
            ControlPlaneCoolifyTokenPermission.ReadSensitive => Api.CoolifyTokenPermission.ReadSensitive,
            ControlPlaneCoolifyTokenPermission.Write => Api.CoolifyTokenPermission.Write,
            ControlPlaneCoolifyTokenPermission.Deploy => Api.CoolifyTokenPermission.Deploy,
            _ => throw new InvalidOperationException("Unknown Coolify token permission.")
        };

    private static ControlPlaneDeploymentPreview MapPreview(Api.EventDeploymentPreviewResource preview) =>
        new(MapDeployment(preview.Deployment), MapRevision(preview.Revision));

    private static ControlPlaneDeployment MapDeployment(Api.EventDeploymentResource deployment) =>
        new(
            deployment.Id,
            deployment.CustomerAccountId,
            deployment.InfrastructureConnectionId,
            deployment.DisplayName,
            deployment.Status switch
            {
                Api.EventDeploymentStatus.Draft => ControlPlaneDeploymentStatus.Draft,
                Api.EventDeploymentStatus.Active => ControlPlaneDeploymentStatus.Active,
                Api.EventDeploymentStatus.Archived => ControlPlaneDeploymentStatus.Archived,
                _ => throw new InvalidOperationException("Unknown deployment status.")
            },
            deployment.DesiredStateVersion,
            MapSpecification(deployment.Specification),
            deployment.CreatedAt,
            deployment.UpdatedAt,
            MapLinks(deployment._links));

    private static ControlPlaneDeploymentRevision MapRevision(Api.EventDeploymentRevisionResource revision) =>
        new(
            revision.Id,
            revision.DeploymentId,
            revision.Revision,
            revision.Status switch
            {
                Api.EventDeploymentRevisionStatus.Draft => ControlPlaneDeploymentRevisionStatus.Draft,
                Api.EventDeploymentRevisionStatus.Approved => ControlPlaneDeploymentRevisionStatus.Approved,
                _ => throw new InvalidOperationException("Unknown deployment revision status.")
            },
            revision.SpecificationHash,
            revision.PreviewHash,
            revision.HasBlockedSteps,
            MapPreviewDocument(revision.Preview),
            revision.CreatedAt,
            revision.ApprovedAt,
            MapLinks(revision._links));

    private static ControlPlaneProvisioningOperation MapOperation(
        Api.ProvisioningOperationResource operation) =>
        new(
            operation.Id,
            operation.DeploymentId,
            operation.ManagedEventInstanceId,
            operation.Kind switch
            {
                Api.ProvisioningOperationKind.Provision => ControlPlaneProvisioningOperationKind.Provision,
                Api.ProvisioningOperationKind.Reconcile => ControlPlaneProvisioningOperationKind.Reconcile,
                Api.ProvisioningOperationKind.Restart => ControlPlaneProvisioningOperationKind.Restart,
                Api.ProvisioningOperationKind.Redeploy => ControlPlaneProvisioningOperationKind.Redeploy,
                Api.ProvisioningOperationKind.Upgrade => ControlPlaneProvisioningOperationKind.Upgrade,
                Api.ProvisioningOperationKind.Backup => ControlPlaneProvisioningOperationKind.Backup,
                _ => throw new InvalidOperationException("Unknown provisioning operation kind.")
            },
            operation.Status switch
            {
                Api.ProvisioningOperationStatus.Pending => ControlPlaneProvisioningOperationStatus.Pending,
                Api.ProvisioningOperationStatus.Running => ControlPlaneProvisioningOperationStatus.Running,
                Api.ProvisioningOperationStatus.Succeeded => ControlPlaneProvisioningOperationStatus.Succeeded,
                Api.ProvisioningOperationStatus.Failed => ControlPlaneProvisioningOperationStatus.Failed,
                Api.ProvisioningOperationStatus.Cancelled => ControlPlaneProvisioningOperationStatus.Cancelled,
                _ => throw new InvalidOperationException("Unknown provisioning operation status.")
            },
            operation.DesiredStateVersion,
            operation.ApprovedRevision,
            operation.SpecificationHash,
            operation.DesiredStateHash,
            operation.ObservedStateHash,
            operation.CurrentStep,
            operation.ReconciliationStatus switch
            {
                Api.OperationReconciliationStatus.NotStarted => ControlPlaneOperationReconciliationStatus.NotStarted,
                Api.OperationReconciliationStatus.Pending => ControlPlaneOperationReconciliationStatus.Pending,
                Api.OperationReconciliationStatus.InSync => ControlPlaneOperationReconciliationStatus.InSync,
                Api.OperationReconciliationStatus.Drifted => ControlPlaneOperationReconciliationStatus.Drifted,
                Api.OperationReconciliationStatus.Unobservable => ControlPlaneOperationReconciliationStatus.Unobservable,
                _ => throw new InvalidOperationException("Unknown operation reconciliation status.")
            },
            operation.NextAttemptAt,
            operation.CancellationRequestedAt,
            operation.TerminalErrorCode,
            operation.CreatedAt,
            operation.UpdatedAt,
            operation.CompletedAt,
            [.. operation.Attempts.Select(attempt => new ControlPlaneOperationAttempt(
                attempt.Id,
                attempt.Number,
                attempt.Step,
                attempt.Status switch
                {
                    Api.OperationAttemptStatus.Running => ControlPlaneOperationAttemptStatus.Running,
                    Api.OperationAttemptStatus.Succeeded => ControlPlaneOperationAttemptStatus.Succeeded,
                    Api.OperationAttemptStatus.Failed => ControlPlaneOperationAttemptStatus.Failed,
                    Api.OperationAttemptStatus.Abandoned => ControlPlaneOperationAttemptStatus.Abandoned,
                    _ => throw new InvalidOperationException("Unknown operation attempt status.")
                },
                attempt.StartedAt,
                attempt.CompletedAt,
                attempt.ErrorCode,
                attempt.ExternalCorrelationReference))],
            MapLinks(operation._links));

    private static ControlPlaneDeploymentPreviewDocument MapPreviewDocument(Api.DeploymentPreviewDocument preview) =>
        new(
            preview.SpecificationHash,
            MapEventDeploymentMode(preview.EventDeploymentMode),
            MapInfrastructurePlacement(Required(
                preview.InfrastructurePlacement,
                "infrastructurePlacement")),
            MapRisk(preview.OverallRisk),
            new ControlPlaneResourceAllocation(
                MapResourceProfile(Required(
                    preview.ResourceAllocation.Profile,
                    "resourceProfile")),
                preview.ResourceAllocation.ApiCpuMillicores,
                preview.ResourceAllocation.ApiMemoryMiB,
                preview.ResourceAllocation.UiCpuMillicores,
                preview.ResourceAllocation.UiMemoryMiB,
                preview.ResourceAllocation.DatabaseCpuMillicores,
                preview.ResourceAllocation.DatabaseMemoryMiB,
                preview.ResourceAllocation.DatabaseStorageGiB,
                preview.ResourceAllocation.RedisMemoryMiB,
                preview.ResourceAllocation.BackupRetentionDays),
            [.. preview.Compatibility.Select(compatibility => new ControlPlaneDeploymentCompatibility(
                compatibility.Component,
                compatibility.State switch
                {
                    Api.DeploymentCompatibilityState.Compatible => ControlPlaneDeploymentCompatibilityState.Compatible,
                    Api.DeploymentCompatibilityState.Warning => ControlPlaneDeploymentCompatibilityState.Warning,
                    Api.DeploymentCompatibilityState.Blocked => ControlPlaneDeploymentCompatibilityState.Blocked,
                    _ => throw new InvalidOperationException("Unknown deployment compatibility state.")
                },
                compatibility.Code))],
            [.. preview.Warnings],
            [.. preview.Steps.Select(step => new ControlPlaneDeploymentPreviewStep(
                step.ResourceKind,
                step.ResourceKey,
                step.Action switch
                {
                    Api.DeploymentPreviewAction.Create => ControlPlaneDeploymentPreviewAction.Create,
                    Api.DeploymentPreviewAction.Update => ControlPlaneDeploymentPreviewAction.Update,
                    Api.DeploymentPreviewAction.NoOp => ControlPlaneDeploymentPreviewAction.NoOp,
                    Api.DeploymentPreviewAction.Blocked => ControlPlaneDeploymentPreviewAction.Blocked,
                    _ => throw new InvalidOperationException("Unknown deployment preview action.")
                },
                MapRisk(step.Risk),
                step.ReasonCode,
                step.DesiredVersion,
                [.. step.SecretReferencePurposes],
                step.RollbackCode))],
            [.. preview.RollbackNotes]);

    private static ControlPlaneDeploymentSpecification MapSpecification(Api.EventDeploymentSpecification specification)
    {
        var domains = Required(specification.Domains, "domains");
        var identity = Required(specification.Identity, "identity");
        var storage = Required(specification.Storage, "storage");
        var email = Required(specification.Email, "email");
        var secrets = Required(specification.Secrets, "secrets");
        return new ControlPlaneDeploymentSpecification(
            Required(specification.SchemaVersion, "schemaVersion"),
            MapEventDeploymentMode(Required(
                specification.EventDeploymentMode,
                "eventDeploymentMode")),
            MapInfrastructurePlacement(Required(
                specification.InfrastructurePlacement,
                "infrastructurePlacement")),
            specification.ReleaseChannel switch
            {
                Api.EventReleaseChannel.Stable => ControlPlaneReleaseChannel.Stable,
                Api.EventReleaseChannel.Preview => ControlPlaneReleaseChannel.Preview,
                _ => throw new InvalidOperationException("Missing or unknown release channel.")
            },
            Required(specification.EventVersion, "eventVersion"),
            Required(domains.PublicBaseUri, "domains.publicBaseUri"),
            Required(domains.TenantHostname, "domains.tenantHostname"),
            domains.AdminHostname,
            Required(specification.TargetServerUuid, "targetServerUuid"),
            specification.ExistingProjectUuid,
            MapResourceProfile(Required(specification.ResourceProfile, "resourceProfile")),
            identity.Mode switch
            {
                Api.EventKeycloakMode.External => ControlPlaneKeycloakMode.External,
                Api.EventKeycloakMode.Managed => ControlPlaneKeycloakMode.Managed,
                _ => throw new InvalidOperationException("Missing or unknown Keycloak mode.")
            },
            identity.ExternalEndpoint,
            identity.ExternalRealm,
            storage.Mode switch
            {
                Api.EventStorageMode.LocalPersistent => ControlPlaneStorageMode.LocalPersistent,
                Api.EventStorageMode.S3Compatible => ControlPlaneStorageMode.S3Compatible,
                _ => throw new InvalidOperationException("Missing or unknown storage mode.")
            },
            storage.ExternalEndpoint,
            email.Mode switch
            {
                Api.EventEmailMode.Disabled => ControlPlaneEmailMode.Disabled,
                Api.EventEmailMode.ExternalSmtp => ControlPlaneEmailMode.ExternalSmtp,
                _ => throw new InvalidOperationException("Missing or unknown email mode.")
            },
            email.Host,
            email.Port,
            specification.BackupProfile switch
            {
                Api.EventBackupProfile.Standard7Days => ControlPlaneBackupProfile.Standard7Days,
                Api.EventBackupProfile.Extended30Days => ControlPlaneBackupProfile.Extended30Days,
                _ => throw new InvalidOperationException("Missing or unknown backup profile.")
            },
            new ControlPlaneSecretReferences(
                Required(secrets.DatabaseCredentials, "secrets.databaseCredentials"),
                Required(secrets.SetupToken, "secrets.setupToken"),
                Required(secrets.KeycloakClientSecret, "secrets.keycloakClientSecret"),
                secrets.KeycloakAdmin,
                secrets.KeycloakDatabase,
                secrets.ObjectStorage,
                secrets.Smtp,
                secrets.Redis,
                null),
            Required(
                specification.LocationPrivacyErasureDurabilityMode,
                "locationPrivacyErasureDurabilityMode") switch
            {
                Api.LocationPrivacyErasureDurabilityMode.ApplicationDatabase =>
                    ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                Api.LocationPrivacyErasureDurabilityMode.RetainedAuthority =>
                    ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority,
                _ => throw new InvalidOperationException(
                    "Unknown location privacy erasure durability mode.")
            });
    }

    private static Api.EventDeploymentSpecificationRequest MapSpecification(
        ControlPlaneDeploymentSpecification specification) =>
        new()
        {
            SchemaVersion = specification.SchemaVersion,
            EventDeploymentMode = specification.EventDeploymentMode switch
            {
                ControlPlaneEventDeploymentMode.SingleTenant => Api.EventDeploymentMode.SingleTenant,
                ControlPlaneEventDeploymentMode.MultiTenant => Api.EventDeploymentMode.MultiTenant,
                _ => throw new InvalidOperationException("Unknown Event deployment mode.")
            },
            InfrastructurePlacement = specification.InfrastructurePlacement switch
            {
                ControlPlaneInfrastructurePlacement.ExistingManagedResources =>
                    Api.InfrastructurePlacement.ExistingManagedResources,
                ControlPlaneInfrastructurePlacement.IsolatedProjectOnSharedServer =>
                    Api.InfrastructurePlacement.IsolatedProjectOnSharedServer,
                ControlPlaneInfrastructurePlacement.DedicatedServer =>
                    Api.InfrastructurePlacement.DedicatedServer,
                _ => throw new InvalidOperationException("Unknown infrastructure placement.")
            },
            ReleaseChannel = specification.ReleaseChannel switch
            {
                ControlPlaneReleaseChannel.Stable => Api.EventReleaseChannel.Stable,
                ControlPlaneReleaseChannel.Preview => Api.EventReleaseChannel.Preview,
                _ => throw new InvalidOperationException("Unknown release channel.")
            },
            EventVersion = specification.EventVersion,
            PublicBaseUri = specification.PublicBaseUri,
            TenantHostname = specification.TenantHostname,
            AdminHostname = specification.AdminHostname,
            TargetServerUuid = specification.TargetServerUuid,
            ExistingProjectUuid = specification.ExistingProjectUuid,
            ResourceProfile = specification.ResourceProfile switch
            {
                ControlPlaneResourceProfile.Small => Api.EventResourceProfile.Small,
                ControlPlaneResourceProfile.Standard => Api.EventResourceProfile.Standard,
                ControlPlaneResourceProfile.Large => Api.EventResourceProfile.Large,
                _ => throw new InvalidOperationException("Unknown resource profile.")
            },
            KeycloakMode = specification.KeycloakMode switch
            {
                ControlPlaneKeycloakMode.External => Api.EventKeycloakMode.External,
                ControlPlaneKeycloakMode.Managed => Api.EventKeycloakMode.Managed,
                _ => throw new InvalidOperationException("Unknown Keycloak mode.")
            },
            ExternalKeycloakEndpoint = specification.ExternalKeycloakEndpoint,
            ExternalKeycloakRealm = specification.ExternalKeycloakRealm,
            StorageMode = specification.StorageMode switch
            {
                ControlPlaneStorageMode.LocalPersistent => Api.EventStorageMode.LocalPersistent,
                ControlPlaneStorageMode.S3Compatible => Api.EventStorageMode.S3Compatible,
                _ => throw new InvalidOperationException("Unknown storage mode.")
            },
            ExternalStorageEndpoint = specification.ExternalStorageEndpoint,
            EmailMode = specification.EmailMode switch
            {
                ControlPlaneEmailMode.Disabled => Api.EventEmailMode.Disabled,
                ControlPlaneEmailMode.ExternalSmtp => Api.EventEmailMode.ExternalSmtp,
                _ => throw new InvalidOperationException("Unknown email mode.")
            },
            SmtpHost = specification.SmtpHost,
            SmtpPort = specification.SmtpPort,
            BackupProfile = specification.BackupProfile switch
            {
                ControlPlaneBackupProfile.Standard7Days => Api.EventBackupProfile.Standard7Days,
                ControlPlaneBackupProfile.Extended30Days => Api.EventBackupProfile.Extended30Days,
                _ => throw new InvalidOperationException("Unknown backup profile.")
            },
            Secrets = new Api.EventSecretReferencesRequest
            {
                DatabaseCredentials = specification.Secrets.DatabaseCredentials,
                SetupToken = specification.Secrets.SetupToken,
                KeycloakClientSecret = specification.Secrets.KeycloakClientSecret,
                KeycloakAdmin = specification.Secrets.KeycloakAdmin,
                KeycloakDatabase = specification.Secrets.KeycloakDatabase,
                ObjectStorage = specification.Secrets.ObjectStorage,
                Smtp = specification.Secrets.Smtp,
                Redis = specification.Secrets.Redis,
                LocationPrivacyAuthority = specification.Secrets.LocationPrivacyAuthority
            },
            LocationPrivacyErasureDurabilityMode =
                specification.LocationPrivacyErasureDurabilityMode switch
                {
                    ControlPlaneLocationPrivacyErasureDurabilityMode.ApplicationDatabase =>
                        Api.LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                    ControlPlaneLocationPrivacyErasureDurabilityMode.RetainedAuthority =>
                        Api.LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                    _ => throw new InvalidOperationException(
                        "Unknown location privacy erasure durability mode.")
                }
        };

    private static ControlPlaneAccountStatus MapAccountStatus(Api.AccountStatus status) =>
        status switch
        {
            Api.AccountStatus.Active => ControlPlaneAccountStatus.Active,
            Api.AccountStatus.Inactive => ControlPlaneAccountStatus.Inactive,
            _ => throw new InvalidOperationException("Unknown account status.")
        };

    private static ControlPlaneEventDeploymentMode MapEventDeploymentMode(
        Api.EventDeploymentMode eventDeploymentMode) =>
        eventDeploymentMode switch
        {
            Api.EventDeploymentMode.SingleTenant => ControlPlaneEventDeploymentMode.SingleTenant,
            Api.EventDeploymentMode.MultiTenant => ControlPlaneEventDeploymentMode.MultiTenant,
            _ => throw new InvalidOperationException("Unknown Event deployment mode.")
        };

    private static Api.EventDeploymentMode MapEventDeploymentMode(
        ControlPlaneEventDeploymentMode eventDeploymentMode) =>
        eventDeploymentMode switch
        {
            ControlPlaneEventDeploymentMode.SingleTenant => Api.EventDeploymentMode.SingleTenant,
            ControlPlaneEventDeploymentMode.MultiTenant => Api.EventDeploymentMode.MultiTenant,
            _ => throw new InvalidOperationException("Unknown Event deployment mode.")
        };

    private static ControlPlaneManagedEventEnvironment MapEnvironment(
        Api.ManagedEventEnvironment environment) =>
        environment switch
        {
            Api.ManagedEventEnvironment.Production => ControlPlaneManagedEventEnvironment.Production,
            Api.ManagedEventEnvironment.Staging => ControlPlaneManagedEventEnvironment.Staging,
            _ => throw new InvalidOperationException("Unknown managed Event environment.")
        };

    private static ControlPlaneManagedEventInstanceOrigin MapOrigin(
        Api.ManagedEventInstanceOrigin origin) =>
        origin switch
        {
            Api.ManagedEventInstanceOrigin.Provisioned => ControlPlaneManagedEventInstanceOrigin.Provisioned,
            Api.ManagedEventInstanceOrigin.Adopted => ControlPlaneManagedEventInstanceOrigin.Adopted,
            _ => throw new InvalidOperationException("Unknown managed Event instance origin.")
        };

    private static ControlPlaneInstanceRegistrationState MapRegistration(
        Api.InstanceRegistrationState state) =>
        state switch
        {
            Api.InstanceRegistrationState.Pending => ControlPlaneInstanceRegistrationState.Pending,
            Api.InstanceRegistrationState.Registered => ControlPlaneInstanceRegistrationState.Registered,
            Api.InstanceRegistrationState.Revoked => ControlPlaneInstanceRegistrationState.Revoked,
            _ => throw new InvalidOperationException("Unknown instance registration state.")
        };

    private static Api.InstanceRegistrationState MapRegistration(
        ControlPlaneInstanceRegistrationState state) =>
        state switch
        {
            ControlPlaneInstanceRegistrationState.Pending => Api.InstanceRegistrationState.Pending,
            ControlPlaneInstanceRegistrationState.Registered => Api.InstanceRegistrationState.Registered,
            ControlPlaneInstanceRegistrationState.Revoked => Api.InstanceRegistrationState.Revoked,
            _ => throw new InvalidOperationException("Unknown instance registration state.")
        };

    private static ControlPlaneInstanceTrustState MapTrust(Api.InstanceTrustState state) =>
        state switch
        {
            Api.InstanceTrustState.Untrusted => ControlPlaneInstanceTrustState.Untrusted,
            Api.InstanceTrustState.Trusted => ControlPlaneInstanceTrustState.Trusted,
            Api.InstanceTrustState.Revoked => ControlPlaneInstanceTrustState.Revoked,
            _ => throw new InvalidOperationException("Unknown instance trust state.")
        };

    private static ControlPlaneInstanceCompatibilityState MapCompatibility(
        Api.InstanceCompatibilityState state) =>
        state switch
        {
            Api.InstanceCompatibilityState.Unknown => ControlPlaneInstanceCompatibilityState.Unknown,
            Api.InstanceCompatibilityState.Compatible => ControlPlaneInstanceCompatibilityState.Compatible,
            Api.InstanceCompatibilityState.UpgradeRequired =>
                ControlPlaneInstanceCompatibilityState.UpgradeRequired,
            Api.InstanceCompatibilityState.Unsupported => ControlPlaneInstanceCompatibilityState.Unsupported,
            _ => throw new InvalidOperationException("Unknown instance compatibility state.")
        };

    private static ControlPlaneInstanceHealthState MapHealth(Api.InstanceHealthState state) =>
        state switch
        {
            Api.InstanceHealthState.Unknown => ControlPlaneInstanceHealthState.Unknown,
            Api.InstanceHealthState.Healthy => ControlPlaneInstanceHealthState.Healthy,
            Api.InstanceHealthState.Degraded => ControlPlaneInstanceHealthState.Degraded,
            Api.InstanceHealthState.Unavailable => ControlPlaneInstanceHealthState.Unavailable,
            _ => throw new InvalidOperationException("Unknown instance health state.")
        };

    private static Api.InstanceHealthState MapHealth(ControlPlaneInstanceHealthState state) =>
        state switch
        {
            ControlPlaneInstanceHealthState.Unknown => Api.InstanceHealthState.Unknown,
            ControlPlaneInstanceHealthState.Healthy => Api.InstanceHealthState.Healthy,
            ControlPlaneInstanceHealthState.Degraded => Api.InstanceHealthState.Degraded,
            ControlPlaneInstanceHealthState.Unavailable => Api.InstanceHealthState.Unavailable,
            _ => throw new InvalidOperationException("Unknown instance health state.")
        };

    private static Api.FleetProviderState MapProviderState(ControlPlaneFleetProviderState state) =>
        state switch
        {
            ControlPlaneFleetProviderState.Unknown => Api.FleetProviderState.Unknown,
            ControlPlaneFleetProviderState.Matched => Api.FleetProviderState.Matched,
            ControlPlaneFleetProviderState.Drifted => Api.FleetProviderState.Drifted,
            ControlPlaneFleetProviderState.Indeterminate => Api.FleetProviderState.Indeterminate,
            _ => throw new InvalidOperationException("Unknown fleet provider state.")
        };

    private static ControlPlaneFleetProviderState MapProviderState(Api.FleetProviderState state) =>
        state switch
        {
            Api.FleetProviderState.Unknown => ControlPlaneFleetProviderState.Unknown,
            Api.FleetProviderState.Matched => ControlPlaneFleetProviderState.Matched,
            Api.FleetProviderState.Drifted => ControlPlaneFleetProviderState.Drifted,
            Api.FleetProviderState.Indeterminate => ControlPlaneFleetProviderState.Indeterminate,
            _ => throw new InvalidOperationException("Unknown fleet provider state.")
        };

    private static Api.FleetFreshnessState MapFreshnessState(ControlPlaneFleetFreshnessState state) =>
        state switch
        {
            ControlPlaneFleetFreshnessState.Unknown => Api.FleetFreshnessState.Unknown,
            ControlPlaneFleetFreshnessState.Fresh => Api.FleetFreshnessState.Fresh,
            ControlPlaneFleetFreshnessState.Stale => Api.FleetFreshnessState.Stale,
            _ => throw new InvalidOperationException("Unknown fleet freshness state.")
        };

    private static ControlPlaneFleetFreshnessState MapFreshnessState(Api.FleetFreshnessState state) =>
        state switch
        {
            Api.FleetFreshnessState.Unknown => ControlPlaneFleetFreshnessState.Unknown,
            Api.FleetFreshnessState.Fresh => ControlPlaneFleetFreshnessState.Fresh,
            Api.FleetFreshnessState.Stale => ControlPlaneFleetFreshnessState.Stale,
            _ => throw new InvalidOperationException("Unknown fleet freshness state.")
        };

    private static Api.FleetSort MapFleetSort(ControlPlaneFleetSort sort) =>
        sort switch
        {
            ControlPlaneFleetSort.UpdatedDescending => Api.FleetSort.UpdatedDescending,
            ControlPlaneFleetSort.NameAscending => Api.FleetSort.NameAscending,
            ControlPlaneFleetSort.HealthAscending => Api.FleetSort.HealthAscending,
            _ => throw new InvalidOperationException("Unknown fleet sort.")
        };

    private static ControlPlaneInfrastructurePlacement MapInfrastructurePlacement(
        Api.InfrastructurePlacement infrastructurePlacement) =>
        infrastructurePlacement switch
        {
            Api.InfrastructurePlacement.ExistingManagedResources =>
                ControlPlaneInfrastructurePlacement.ExistingManagedResources,
            Api.InfrastructurePlacement.IsolatedProjectOnSharedServer =>
                ControlPlaneInfrastructurePlacement.IsolatedProjectOnSharedServer,
            Api.InfrastructurePlacement.DedicatedServer =>
                ControlPlaneInfrastructurePlacement.DedicatedServer,
            _ => throw new InvalidOperationException("Unknown infrastructure placement.")
        };

    private static ControlPlaneResourceProfile MapResourceProfile(Api.EventResourceProfile profile) =>
        profile switch
        {
            Api.EventResourceProfile.Small => ControlPlaneResourceProfile.Small,
            Api.EventResourceProfile.Standard => ControlPlaneResourceProfile.Standard,
            Api.EventResourceProfile.Large => ControlPlaneResourceProfile.Large,
            _ => throw new InvalidOperationException("Unknown resource profile.")
        };

    private static ControlPlaneDeploymentPreviewRisk MapRisk(Api.DeploymentPreviewRisk risk) =>
        risk switch
        {
            Api.DeploymentPreviewRisk.None => ControlPlaneDeploymentPreviewRisk.None,
            Api.DeploymentPreviewRisk.Low => ControlPlaneDeploymentPreviewRisk.Low,
            Api.DeploymentPreviewRisk.Medium => ControlPlaneDeploymentPreviewRisk.Medium,
            Api.DeploymentPreviewRisk.High => ControlPlaneDeploymentPreviewRisk.High,
            _ => throw new InvalidOperationException("Unknown deployment preview risk.")
        };

    private static IReadOnlyDictionary<string, ControlPlaneHalLink> MapLinks(
        IDictionary<string, Api.ControlPlaneHalLink>? links)
    {
        if (links is null || links.Count == 0)
        {
            return ControlPlaneHal.EmptyLinks;
        }

        var mapped = new Dictionary<string, ControlPlaneHalLink>(StringComparer.Ordinal);
        foreach (var (relation, link) in links)
        {
            if (string.IsNullOrWhiteSpace(relation) || string.IsNullOrWhiteSpace(link?.Href))
            {
                return ControlPlaneHal.EmptyLinks;
            }

            mapped[relation] = new ControlPlaneHalLink(
                link.Href,
                link.Method,
                Templated: link.Templated);
        }

        return mapped.Count == 0 ? ControlPlaneHal.EmptyLinks : mapped;
    }

    private static T Required<T>(T? value, string propertyName) where T : class =>
        value ?? throw new InvalidOperationException($"API response omitted required property '{propertyName}'.");

    private static T Required<T>(T? value, string propertyName) where T : struct =>
        value ?? throw new InvalidOperationException($"API response omitted required property '{propertyName}'.");
}
