// ABOUTME: Projects bounded Event lifecycle, capacity, and tenant-provisioning management contracts.
// ABOUTME: Resolves the directional machine secret only while sending strict one-dispatch HTTPS requests.

using System.Collections.Frozen;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Observability;

namespace Event.ControlPlane.Infrastructure.EventManagement;

internal sealed class EventManagementClient(
    IHttpClientFactory httpClientFactory,
    IMachineCredentialStore credentialStore) : IEventManagementClient
{
    public const string HttpClientName = "event-management";
    private const string ApiKeyHeader = "X-Control-Plane-Key";
    private const int MaximumEventVersionLength = 100;
    private const int MaximumManagementApiVersionLength = 50;
    private const int MaximumResponseBytes = 64 * 1024;
    private const int TenantProvisioningSchemaVersion = 1;
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public Task<CommandResult<EventInstanceStatus>> GetStatusAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var instanceResult = await GetAsync<ManagedInstanceResponse>(
                    new Uri(endpoint, "instance"),
                    apiKey,
                    callbackCancellationToken);
                if (!instanceResult.IsSuccess)
                {
                    return CommandResult<EventInstanceStatus>.Failed(instanceResult.Error!);
                }

                var versionResult = await GetAsync<ManagementVersionResponse>(
                    new Uri(endpoint, "version"),
                    apiKey,
                    callbackCancellationToken);
                if (!versionResult.IsSuccess)
                {
                    return CommandResult<EventInstanceStatus>.Failed(versionResult.Error!);
                }

                var healthResult = await GetAsync<ManagementHealthResponse>(
                    new Uri(endpoint, "health"),
                    apiKey,
                    callbackCancellationToken);
                if (!healthResult.IsSuccess)
                {
                    return CommandResult<EventInstanceStatus>.Failed(healthResult.Error!);
                }

                var observed = instanceResult.Value!;
                var version = versionResult.Value!;
                if (observed.ManagedInstanceId != instance.Id
                    || !string.Equals(observed.EventVersion, version.EventVersion, StringComparison.Ordinal)
                    || !string.Equals(
                        observed.ManagementApiVersion,
                        version.ManagementApiVersion,
                        StringComparison.Ordinal))
                {
                    return Failed<EventInstanceStatus>(
                        "event_management_identity_mismatch",
                        ApplicationErrorCategory.Dependency,
                        "The Event management identity or version response is inconsistent.");
                }

                return CommandResult<EventInstanceStatus>.Succeeded(
                    new(
                        observed.EventInstanceId,
                        observed.DeploymentMode,
                        version.EventVersion,
                        version.ManagementApiVersion,
                        observed.RegistrationState,
                        HealthState(healthResult.Value!.Status),
                        new DateTimeOffset(healthResult.Value.ObservedAt)));
            },
            cancellationToken);

    public Task<CommandResult<EventUpgradePreflight>> GetUpgradePreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string targetEventVersion,
        string targetManagementApiVersion,
        CancellationToken cancellationToken)
    {
        var normalizedTargetEventVersion = NormalizeVersion(
            targetEventVersion,
            MaximumEventVersionLength,
            nameof(targetEventVersion));
        var normalizedTargetManagementApiVersion = NormalizeVersion(
            targetManagementApiVersion,
            MaximumManagementApiVersionLength,
            nameof(targetManagementApiVersion));
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await PostAsync<UpgradePreflightRequest, UpgradePreflightResponse>(
                    new Uri(endpoint, "upgrade/preflight"),
                    new(normalizedTargetEventVersion, normalizedTargetManagementApiVersion),
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventUpgradePreflight>.Failed(response.Error!);
                }

                var value = response.Value!;
                if (!HasRequiredUpgradeEvidence(
                        value.ManagedInstanceId,
                        value.EventInstanceId,
                        value.DeploymentMode,
                        value.CurrentEventVersion,
                        value.CurrentManagementApiVersion,
                        value.RegistrationState,
                        value.HealthStatus,
                        value.Ready,
                        value.Blockers,
                        value.ObservedAt)
                    || !string.Equals(
                        value.TargetEventVersion,
                        normalizedTargetEventVersion,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        value.TargetManagementApiVersion,
                        normalizedTargetManagementApiVersion,
                        StringComparison.Ordinal))
                {
                    return InvalidUpgradeResponse<EventUpgradePreflight>();
                }

                if (!HasExpectedIdentity(instance, value.ManagedInstanceId, value.EventInstanceId))
                {
                    return IdentityMismatch<EventUpgradePreflight>();
                }

                return CommandResult<EventUpgradePreflight>.Succeeded(
                    new(
                        value.ManagedInstanceId!.Value,
                        value.EventInstanceId!.Value,
                        value.DeploymentMode,
                        value.CurrentEventVersion!,
                        normalizedTargetEventVersion,
                        value.CurrentManagementApiVersion!,
                        normalizedTargetManagementApiVersion,
                        value.RegistrationState!,
                        HealthState(value.HealthStatus!),
                        value.Ready,
                        value.Blockers!.Select(blocker =>
                            new EventUpgradeBlocker(blocker!.Code!, blocker.Message!)).ToArray(),
                        new DateTimeOffset(value.ObservedAt)));
            },
            cancellationToken);
    }

    public Task<CommandResult<EventUpgradePostflight>> GetUpgradePostflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        string expectedEventVersion,
        string expectedManagementApiVersion,
        CancellationToken cancellationToken)
    {
        var normalizedExpectedEventVersion = NormalizeVersion(
            expectedEventVersion,
            MaximumEventVersionLength,
            nameof(expectedEventVersion));
        var normalizedExpectedManagementApiVersion = NormalizeVersion(
            expectedManagementApiVersion,
            MaximumManagementApiVersionLength,
            nameof(expectedManagementApiVersion));
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await PostAsync<UpgradePostflightRequest, UpgradePostflightResponse>(
                    new Uri(endpoint, "upgrade/postflight"),
                    new(normalizedExpectedEventVersion, normalizedExpectedManagementApiVersion),
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventUpgradePostflight>.Failed(response.Error!);
                }

                var value = response.Value!;
                if (!HasRequiredUpgradeEvidence(
                        value.ManagedInstanceId,
                        value.EventInstanceId,
                        value.DeploymentMode,
                        value.CurrentEventVersion,
                        value.CurrentManagementApiVersion,
                        value.RegistrationState,
                        value.HealthStatus,
                        value.Verified,
                        value.Blockers,
                        value.ObservedAt)
                    || !string.Equals(
                        value.ExpectedEventVersion,
                        normalizedExpectedEventVersion,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        value.ExpectedManagementApiVersion,
                        normalizedExpectedManagementApiVersion,
                        StringComparison.Ordinal))
                {
                    return InvalidUpgradeResponse<EventUpgradePostflight>();
                }

                if (!HasExpectedIdentity(instance, value.ManagedInstanceId, value.EventInstanceId))
                {
                    return IdentityMismatch<EventUpgradePostflight>();
                }

                return CommandResult<EventUpgradePostflight>.Succeeded(
                    new(
                        value.ManagedInstanceId!.Value,
                        value.EventInstanceId!.Value,
                        value.DeploymentMode,
                        value.CurrentEventVersion!,
                        normalizedExpectedEventVersion,
                        value.CurrentManagementApiVersion!,
                        normalizedExpectedManagementApiVersion,
                        value.RegistrationState!,
                        HealthState(value.HealthStatus!),
                        value.Verified,
                        value.Blockers!.Select(blocker =>
                            new EventUpgradeBlocker(blocker!.Code!, blocker.Message!)).ToArray(),
                        new DateTimeOffset(value.ObservedAt)));
            },
            cancellationToken);
    }

    public Task<CommandResult<EventManagementCapabilities>> GetCapabilitiesAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await GetAsync<ManagementCapabilitiesResponse>(
                    new Uri(endpoint, "capabilities"),
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventManagementCapabilities>.Failed(response.Error!);
                }

                var value = response.Value!;
                if (!TryMapCapabilities(instance, value, out EventManagementCapabilities? capabilities))
                {
                    return InvalidManagementResponse<EventManagementCapabilities>(
                        "The Event management endpoint returned inconsistent capability or capacity evidence.");
                }

                return CommandResult<EventManagementCapabilities>.Succeeded(capabilities!);
            },
            cancellationToken);

    public Task<CommandResult<EventTenantProvisioningOperation>> ProvisionTenantAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken)
    {
        TenantProvisioningRequest body = NormalizeProvisioningRequest(request);
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await PostAsync<TenantProvisioningRequest, TenantProvisioningOperationResponse>(
                    new Uri(endpoint, "tenants/provision"),
                    body,
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventTenantProvisioningOperation>.Failed(response.Error!);
                }

                if (!TryMapOperation(
                        response.Value!,
                        expectedOperationId: null,
                        body.ExternalRequestId,
                        body.ExternalCustomerReference,
                        body.TenantSlug,
                        body.Callback?.CorrelationId,
                        out EventTenantProvisioningOperation? operation))
                {
                    return InvalidManagementResponse<EventTenantProvisioningOperation>(
                        "The Event management endpoint returned inconsistent tenant provisioning evidence.");
                }

                return CommandResult<EventTenantProvisioningOperation>.Succeeded(operation!);
            },
            cancellationToken);
    }

    public Task<CommandResult<EventTenantProvisioningPreflight>> EvaluateTenantProvisioningPreflightAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        EventTenantProvisioningRequest request,
        CancellationToken cancellationToken)
    {
        TenantProvisioningRequest body = NormalizeProvisioningRequest(request);
        string expectedHash = Convert.ToHexString(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body, SerializerOptions)))
            .ToLowerInvariant();
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await PostAsync<
                    TenantProvisioningRequest,
                    TenantProvisioningPreflightResponse>(
                    new Uri(endpoint, "tenants/preflight"),
                    body,
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventTenantProvisioningPreflight>.Failed(response.Error!);
                }

                return TryMapPreflight(instance, body, expectedHash, response.Value!, out var preflight)
                    ? CommandResult<EventTenantProvisioningPreflight>.Succeeded(preflight!)
                    : InvalidManagementResponse<EventTenantProvisioningPreflight>(
                        "The Event management endpoint returned inconsistent tenant preflight evidence.");
            },
            cancellationToken);
    }

    public Task<CommandResult<EventTenantProvisioningOperation>> GetTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        RequireIdentifier(operationId, nameof(operationId));
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await GetAsync<TenantProvisioningOperationResponse>(
                    new Uri(endpoint, $"tenant-provisioning/{operationId:D}"),
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventTenantProvisioningOperation>.Failed(response.Error!);
                }

                if (!TryMapOperation(
                        response.Value!,
                        operationId,
                        expectedExternalRequestId: null,
                        expectedExternalCustomerReference: null,
                        expectedTenantSlug: null,
                        expectedCorrelationId: null,
                        out EventTenantProvisioningOperation? operation))
                {
                    return InvalidManagementResponse<EventTenantProvisioningOperation>(
                        "The Event management endpoint returned inconsistent tenant provisioning evidence.");
                }

                return CommandResult<EventTenantProvisioningOperation>.Succeeded(operation!);
            },
            cancellationToken);
    }

    public Task<CommandResult<EventTenantProvisioningOperation>> CancelTenantProvisioningOperationAsync(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        RequireIdentifier(operationId, nameof(operationId));
        return ExecuteAsync(
            instance,
            credential,
            async (endpoint, apiKey, callbackCancellationToken) =>
            {
                var response = await PostAsync<TenantProvisioningOperationResponse>(
                    new Uri(endpoint, $"tenant-provisioning/{operationId:D}/cancel"),
                    apiKey,
                    callbackCancellationToken);
                if (!response.IsSuccess)
                {
                    return CommandResult<EventTenantProvisioningOperation>.Failed(response.Error!);
                }

                if (!TryMapOperation(
                        response.Value!,
                        operationId,
                        expectedExternalRequestId: null,
                        expectedExternalCustomerReference: null,
                        expectedTenantSlug: null,
                        expectedCorrelationId: null,
                        out EventTenantProvisioningOperation? operation)
                    || operation is null
                    || operation.Status != EventTenantProvisioningStatus.Cancelled)
                {
                    return InvalidManagementResponse<EventTenantProvisioningOperation>(
                        "The Event management endpoint returned inconsistent cancellation evidence.");
                }

                return CommandResult<EventTenantProvisioningOperation>.Succeeded(operation);
            },
            cancellationToken);
    }

    private static bool TryMapCapabilities(
        ManagedEventInstance instance,
        ManagementCapabilitiesResponse value,
        out EventManagementCapabilities? result)
    {
        result = null;
        EventTenantProvisioningCapacity? capacity = null;
        if (!value.ManagedModeEnabled
            || value.EventInstanceId is not { } eventInstanceId
            || eventInstanceId == Guid.Empty
            || eventInstanceId != instance.EventInstanceId
            || !Enum.IsDefined(value.DeploymentMode)
            || value.DeploymentMode != instance.EventDeploymentMode
            || !HasRequiredText(value.ManagementApiVersion, MaximumManagementApiVersionLength)
            || !HasRequiredText(value.EventVersion, MaximumEventVersionLength)
            || !string.Equals(
                value.RegistrationState,
                instance.RegistrationState.ToString(),
                StringComparison.Ordinal)
            || value.Capabilities is null
            || value.Capabilities.Count is 0 or > 32
            || value.Capabilities.Any(capability =>
                !HasRequiredText(capability, 100)
                || !EventManagementCapabilityNames.Known.Contains(capability!))
            || value.Capabilities.Distinct(StringComparer.Ordinal).Count() != value.Capabilities.Count
            || !RequiredBaseCapabilities.All(value.Capabilities.Contains))
        {
            return false;
        }

        if (value.TenantProvisioningCapacity is not null
            && (value.DeploymentMode != EventDeploymentMode.MultiTenant
                || value.TenantProvisioningCapacity.MaximumTenants <= 0
                || !TryMapCapacity(value.TenantProvisioningCapacity, out capacity)))
        {
            return false;
        }

        var capabilitySet = value.Capabilities!
            .Select(capability => capability!)
            .ToFrozenSet(StringComparer.Ordinal);
        bool hasAnyTenantCapability = TenantProvisioningCapabilities.Any(capabilitySet.Contains);
        bool hasAllTenantCapabilities = TenantProvisioningCapabilities.All(capabilitySet.Contains);
        bool shouldAdvertiseTenantProvisioning = value.DeploymentMode == EventDeploymentMode.MultiTenant
            && capacity is { MaximumTenants: > 0 };
        if (hasAnyTenantCapability != hasAllTenantCapabilities
            || hasAllTenantCapabilities != shouldAdvertiseTenantProvisioning)
        {
            return false;
        }

        result = new EventManagementCapabilities(
            value.ManagementApiVersion!,
            value.EventVersion!,
            value.DeploymentMode,
            eventInstanceId,
            value.RegistrationState!,
            capabilitySet,
            capacity);
        return true;
    }

    private static bool TryMapCapacity(
        TenantProvisioningCapacityResponse value,
        out EventTenantProvisioningCapacity? result)
    {
        result = null;
        if (value.MaximumTenants < 0
            || value.ActiveTenants < 0
            || value.ReservedOperations < 0
            || value.AvailableSlots < 0)
        {
            return false;
        }

        int expectedAvailable = (int)Math.Max(
            0L,
            (long)value.MaximumTenants - value.ActiveTenants - value.ReservedOperations);
        string? expectedBlocker = expectedAvailable == 0
            ? "tenant_provisioning_capacity_exhausted"
            : null;
        if (value.AvailableSlots != expectedAvailable
            || value.ProvisioningAvailable != (expectedBlocker is null)
            || !string.Equals(value.BlockerCode, expectedBlocker, StringComparison.Ordinal))
        {
            return false;
        }

        result = new EventTenantProvisioningCapacity(
            value.MaximumTenants,
            value.ActiveTenants,
            value.ReservedOperations,
            value.AvailableSlots,
            value.ProvisioningAvailable,
            value.BlockerCode);
        return true;
    }

    private static bool TryMapPreflight(
        ManagedEventInstance instance,
        TenantProvisioningRequest request,
        string expectedRequestHash,
        TenantProvisioningPreflightResponse value,
        out EventTenantProvisioningPreflight? result)
    {
        result = null;
        if (value.SchemaVersion != TenantProvisioningSchemaVersion
            || value.ManagedInstanceId != instance.Id
            || !HasRequiredText(value.ManagementApiVersion, MaximumManagementApiVersionLength)
            || !HasRequiredText(value.EventVersion, MaximumEventVersionLength)
            || !HasRequiredText(value.RegistrationState, 40)
            || !Enum.IsDefined(value.DeploymentMode)
            || !string.Equals(value.NormalizedRequestHash, expectedRequestHash, StringComparison.Ordinal)
            || !string.Equals(value.TenantSlug, request.TenantSlug, StringComparison.Ordinal)
            || !value.RequiresSchedulingRevalidation
            || value.Blockers is null
            || value.Blockers.Count > 32
            || value.Blockers.Any(blocker => blocker is null
                || !HasRequiredText(blocker.Code, 100)
                || !HasRequiredText(blocker.Message, 500))
            || value.Blockers.Select(blocker => blocker!.Code)
                .Distinct(StringComparer.Ordinal).Count() != value.Blockers.Count
            || value.Ready != (value.Blockers.Count == 0)
            || !IsUtc(value.AssessedAt)
            || !string.Equals(value.CorrelationId, request.Callback?.CorrelationId, StringComparison.Ordinal))
        {
            return false;
        }

        EventTenantProvisioningCapacity? capacity = null;
        EventTenantPlan? plan = null;
        if (value.Capacity is not null && !TryMapCapacity(value.Capacity, out capacity)
            || value.ResolvedPlan is not null && !TryMapPlan(value.ResolvedPlan, out plan)
            || !TryMapModules(value.AcceptedModules, out var modules)
            || !TryMapDomain(value.AcceptedDomain, out var domain)
            || !TryMapBranding(value.AcceptedBranding, out var branding)
            || !TryMapSettings(value.AcceptedSettings, out var settings))
        {
            return false;
        }

        if (value.Ready
            && (value.EventInstanceId is not { } eventInstanceId
                || eventInstanceId != instance.EventInstanceId
                || value.DeploymentMode != EventDeploymentMode.MultiTenant
                || !string.Equals(value.RegistrationState, "Registered", StringComparison.Ordinal)
                || capacity is null
                || plan is null))
        {
            return false;
        }

        result = new EventTenantProvisioningPreflight(
            value.SchemaVersion,
            value.ManagementApiVersion!,
            value.EventVersion!,
            value.ManagedInstanceId,
            value.EventInstanceId,
            value.DeploymentMode,
            value.RegistrationState!,
            value.NormalizedRequestHash!,
            value.TenantSlug!,
            value.Ready,
            value.RequiresSchedulingRevalidation,
            value.Blockers.Select(blocker =>
                new EventTenantProvisioningBlocker(blocker!.Code!, blocker.Message!)).ToArray(),
            capacity,
            plan,
            modules,
            domain,
            branding,
            settings,
            value.CorrelationId,
            value.AssessedAt);
        return true;
    }

    private static bool TryMapPlan(TenantPlanResponse value, out EventTenantPlan? result)
    {
        result = null;
        if (!HasRequiredText(value.Key, 100)
            || value.VersionId == Guid.Empty
            || value.Quotas is null
            || value.Quotas.Count > 16
            || value.Quotas.Any(quota => quota is null
                || !HasRequiredText(quota.Key, 128)
                || quota.Limit < 0)
            || value.Quotas.Select(quota => quota!.Key)
                .Distinct(StringComparer.Ordinal).Count() != value.Quotas.Count)
        {
            return false;
        }

        result = new EventTenantPlan(
            value.Key!,
            value.VersionId,
            value.Quotas.Select(quota => new EventTenantQuota(quota!.Key!, quota.Limit)).ToArray());
        return true;
    }

    private static bool TryMapModules(
        IReadOnlyList<string?>? values,
        out IReadOnlyList<string> result)
    {
        result = [];
        if (values is null
            || values.Count > 32
            || values.Any(value => !HasRequiredText(value, 100))
            || values.Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            return false;
        }

        result = values.Select(value => value!).ToArray();
        return true;
    }

    private static bool TryMapDomain(
        TenantDomainIntentResponse? value,
        out EventTenantDomainIntent? result)
    {
        result = null;
        if (value is null)
        {
            return true;
        }

        if (!HasOptionalText(value.Subdomain, 100)
            || !HasOptionalText(value.CustomDomain, 253))
        {
            return false;
        }

        result = new(value.Subdomain, value.CustomDomain);
        return true;
    }

    private static bool TryMapBranding(
        TenantBrandingIntentResponse? value,
        out EventTenantBrandingIntent? result)
    {
        result = null;
        if (value is null)
        {
            return true;
        }

        if (!HasOptionalText(value.DisplayName, 200)
            || !TryHttpsUri(value.LogoUrl, out var logo)
            || !TryHttpsUri(value.FaviconUrl, out var favicon)
            || !TryHttpsUri(value.CustomCssUrl, out var css))
        {
            return false;
        }

        result = new(value.DisplayName, logo, favicon, css);
        return true;
    }

    private static bool TryMapSettings(
        IReadOnlyList<TenantResolvedSettingResponse?>? values,
        out IReadOnlyList<EventTenantResolvedSetting> result)
    {
        result = [];
        if (values is null
            || values.Count > 64
            || values.Any(value => value is null
                || !HasRequiredText(value.Key, 200)
                || !HasRequiredText(value.JsonValue, 4096)
                || !IsJson(value.JsonValue!))
            || values.Select(value => value!.Key)
                .Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            return false;
        }

        result = values.Select(value =>
            new EventTenantResolvedSetting(value!.Key!, value.JsonValue!, value.IsLocked)).ToArray();
        return true;
    }

    private static bool TryHttpsUri(string? value, out Uri? result)
    {
        result = null;
        if (value is null)
        {
            return true;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsoluteUri.Length > 2_048)
        {
            return false;
        }

        result = uri;
        return true;
    }

    private static bool IsJson(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind != JsonValueKind.Undefined;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryMapOperation(
        TenantProvisioningOperationResponse value,
        Guid? expectedOperationId,
        string? expectedExternalRequestId,
        string? expectedExternalCustomerReference,
        string? expectedTenantSlug,
        string? expectedCorrelationId,
        out EventTenantProvisioningOperation? result)
    {
        result = null;
        if (value.OperationId == Guid.Empty
            || expectedOperationId is { } operationId && value.OperationId != operationId
            || !HasRequiredText(value.ExternalRequestId, 100)
            || !HasRequiredText(value.ExternalCustomerReference, 200)
            || !HasRequiredText(value.TenantSlug, 100)
            || !IsSlug(value.TenantSlug!)
            || !TryParseStatus(value.Status, out EventTenantProvisioningStatus status)
            || value.TenantId == Guid.Empty
            || value.TenantAdministratorUserId == Guid.Empty
            || !HasOptionalText(value.FailureCode, 100)
            || !HasOptionalText(value.CorrelationId, 100)
            || !IsUtc(value.CreatedAt)
            || value.StartedAt is { } startedAt && !IsUtcAfter(startedAt, value.CreatedAt)
            || value.CompletedAt is { } completedAt && !IsUtcAfter(completedAt, value.StartedAt ?? value.CreatedAt)
            || value.FailedAt is { } failedAt && !IsUtcAfter(failedAt, value.StartedAt ?? value.CreatedAt)
            || value.CancelledAt is { } cancelledAt && !IsUtcAfter(cancelledAt, value.CreatedAt)
            || !HasValidLifecycle(value, status))
        {
            return false;
        }

        if (expectedExternalRequestId is not null
            && (!string.Equals(value.ExternalRequestId, expectedExternalRequestId, StringComparison.Ordinal)
                || !string.Equals(
                    value.ExternalCustomerReference,
                    expectedExternalCustomerReference,
                    StringComparison.Ordinal)
                || !string.Equals(value.TenantSlug, expectedTenantSlug, StringComparison.Ordinal)
                || !string.Equals(value.CorrelationId, expectedCorrelationId, StringComparison.Ordinal)))
        {
            return false;
        }

        result = new EventTenantProvisioningOperation(
            value.OperationId,
            value.ExternalRequestId!,
            value.ExternalCustomerReference!,
            value.TenantSlug!,
            status,
            value.TenantId,
            value.TenantAdministratorUserId,
            value.FailureCode,
            value.CorrelationId,
            value.CanCancel,
            value.CreatedAt,
            value.StartedAt,
            value.CompletedAt,
            value.FailedAt,
            value.CancelledAt);
        return true;
    }

    private static bool HasValidLifecycle(
        TenantProvisioningOperationResponse value,
        EventTenantProvisioningStatus status) =>
        status switch
        {
            EventTenantProvisioningStatus.Pending =>
                value.CanCancel
                && value.TenantId is null
                && value.TenantAdministratorUserId is null
                && value.FailureCode is null
                && value.StartedAt is null
                && value.CompletedAt is null
                && value.FailedAt is null
                && value.CancelledAt is null,
            EventTenantProvisioningStatus.Processing =>
                !value.CanCancel
                && value.TenantId is null
                && value.TenantAdministratorUserId is null
                && value.FailureCode is null
                && value.StartedAt is not null
                && value.CompletedAt is null
                && value.FailedAt is null
                && value.CancelledAt is null,
            EventTenantProvisioningStatus.Succeeded =>
                !value.CanCancel
                && value.TenantId is not null
                && value.TenantAdministratorUserId is not null
                && value.FailureCode is null
                && value.StartedAt is not null
                && value.CompletedAt is not null
                && value.FailedAt is null
                && value.CancelledAt is null,
            EventTenantProvisioningStatus.Failed =>
                !value.CanCancel
                && value.TenantId is null
                && value.TenantAdministratorUserId is null
                && HasRequiredText(value.FailureCode, 100)
                && value.CompletedAt is null
                && value.FailedAt is not null
                && value.CancelledAt is null,
            EventTenantProvisioningStatus.Cancelled =>
                !value.CanCancel
                && value.TenantId is null
                && value.TenantAdministratorUserId is null
                && value.FailureCode is null
                && value.StartedAt is null
                && value.CompletedAt is null
                && value.FailedAt is null
                && value.CancelledAt is not null,
            _ => false
        };

    private static TenantProvisioningRequest NormalizeProvisioningRequest(
        EventTenantProvisioningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Administrator);
        ArgumentNullException.ThrowIfNull(request.Plan);
        ArgumentNullException.ThrowIfNull(request.ApprovedModules);
        ArgumentNullException.ThrowIfNull(request.InitialSettings);
        bool hasExternalIdentity = request.Administrator.ExternalIdentity is not null;
        bool hasInvitation = request.Administrator.Invitation is not null;
        if (hasExternalIdentity == hasInvitation)
        {
            throw new ArgumentException(
                "Administrator must contain exactly one external identity or invitation.",
                nameof(request));
        }

        TenantExternalIdentityRequest? externalIdentity = request.Administrator.ExternalIdentity is { } identity
            ? new(
                NormalizeRequired(identity.IdentityProvider, 100, nameof(identity.IdentityProvider)),
                NormalizeRequired(identity.Subject, 200, nameof(identity.Subject)),
                NormalizeEmail(identity.Email, nameof(identity.Email)),
                NormalizeRequired(identity.FirstName, 100, nameof(identity.FirstName)),
                NormalizeRequired(identity.LastName, 100, nameof(identity.LastName)),
                NormalizeOptional(identity.DisplayName, 200, nameof(identity.DisplayName)),
                identity.EmailVerified)
            : null;
        TenantAdministratorInvitationRequest? invitation = request.Administrator.Invitation is { } invited
            ? new(
                NormalizeEmail(invited.Email, nameof(invited.Email)),
                NormalizeRequired(invited.FirstName, 100, nameof(invited.FirstName)),
                NormalizeRequired(invited.LastName, 100, nameof(invited.LastName)),
                NormalizeOptional(invited.DisplayName, 200, nameof(invited.DisplayName)))
            : null;

        if (request.Plan.VersionId == Guid.Empty)
        {
            throw new ArgumentException("A plan version identifier is required.", nameof(request));
        }

        ArgumentNullException.ThrowIfNull(request.Plan.Quotas);
        if (request.Plan.Quotas.Count > 16)
        {
            throw new ArgumentException("Plan quotas cannot exceed 16 entries.", nameof(request));
        }

        TenantQuotaRequest[] quotas = request.Plan.Quotas
            .Select(quota =>
            {
                ArgumentNullException.ThrowIfNull(quota);
                if (quota.Limit < 0)
                {
                    throw new ArgumentException("Plan quota limits cannot be negative.", nameof(request));
                }

                return new TenantQuotaRequest(
                    NormalizeRequired(quota.Key, 128, nameof(quota.Key)),
                    quota.Limit);
            })
            .OrderBy(quota => quota.Key, StringComparer.Ordinal)
            .ToArray();
        RequireUnique(quotas.Select(quota => quota.Key), "Plan quotas", nameof(request));

        if (request.ApprovedModules.Count > 32)
        {
            throw new ArgumentException("Approved modules cannot exceed 32 entries.", nameof(request));
        }

        string[] approvedModules = request.ApprovedModules
            .Select(module => NormalizeRequired(module, 100, nameof(request.ApprovedModules)))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (approvedModules.Any(module => !module.All(IsModuleKeyCharacter)))
        {
            throw new ArgumentException("Approved module keys contain invalid characters.", nameof(request));
        }

        RequireUnique(approvedModules, "Approved modules", nameof(request));

        if (request.InitialSettings.Count > 32)
        {
            throw new ArgumentException("Initial settings cannot exceed 32 entries.", nameof(request));
        }

        TenantInitialSettingRequest[] initialSettings = request.InitialSettings
            .Select(setting =>
            {
                ArgumentNullException.ThrowIfNull(setting);
                string jsonValue = NormalizeJson(setting.JsonValue, nameof(setting.JsonValue));
                return new TenantInitialSettingRequest(
                    NormalizeRequired(setting.Key, 200, nameof(setting.Key)),
                    jsonValue);
            })
            .OrderBy(setting => setting.Key, StringComparer.Ordinal)
            .ToArray();
        RequireUnique(initialSettings.Select(setting => setting.Key), "Initial settings", nameof(request));

        string externalRequestId = NormalizeRequired(
            request.ExternalRequestId,
            100,
            nameof(request.ExternalRequestId));
        if (!externalRequestId.All(IsExternalRequestIdCharacter))
        {
            throw new ArgumentException("External request id contains invalid characters.", nameof(request));
        }

        string tenantSlug = NormalizeRequired(request.TenantSlug, 100, nameof(request.TenantSlug))
            .ToLowerInvariant();
        if (!IsSlug(tenantSlug))
        {
            throw new ArgumentException("Tenant slug is invalid.", nameof(request));
        }

        TenantDomainIntentRequest? domain = request.Domain is null
            ? null
            : NormalizeDomain(request.Domain);
        TenantBrandingIntentRequest? branding = request.Branding is null
            ? null
            : new(
                NormalizeOptional(request.Branding.DisplayName, 200, nameof(request.Branding.DisplayName)),
                NormalizeHttpsUri(request.Branding.LogoUrl, nameof(request.Branding.LogoUrl)),
                NormalizeHttpsUri(request.Branding.FaviconUrl, nameof(request.Branding.FaviconUrl)),
                NormalizeHttpsUri(request.Branding.CustomCssUrl, nameof(request.Branding.CustomCssUrl)));
        TenantProvisioningCallbackRequest? callback = request.Callback is null
            ? null
            : new(
                NormalizeOptional(request.Callback.CorrelationId, 100, nameof(request.Callback.CorrelationId)),
                NormalizeOptional(request.Callback.CallbackReference, 200, nameof(request.Callback.CallbackReference)));

        var normalizedRequest = new TenantProvisioningRequest(
            TenantProvisioningSchemaVersion,
            externalRequestId,
            NormalizeRequired(
                request.ExternalCustomerReference,
                200,
                nameof(request.ExternalCustomerReference)),
            NormalizeRequired(request.TenantName, 200, nameof(request.TenantName)),
            tenantSlug,
            new TenantAdministratorRequest(externalIdentity, invitation),
            new TenantPlanRequest(
                NormalizeRequired(request.Plan.Key, 100, nameof(request.Plan.Key)),
                request.Plan.VersionId,
                quotas),
            approvedModules,
            domain,
            branding,
            initialSettings,
            callback);
        if (JsonSerializer.SerializeToUtf8Bytes(normalizedRequest, SerializerOptions).Length
            > MaximumResponseBytes)
        {
            throw new ArgumentException(
                "The tenant provisioning request cannot exceed 64 KiB.",
                nameof(request));
        }

        return normalizedRequest;
    }

    private static TenantDomainIntentRequest NormalizeDomain(EventTenantDomainIntent domain)
    {
        string? subdomain = NormalizeOptional(domain.Subdomain, 100, nameof(domain.Subdomain))?.ToLowerInvariant();
        if (subdomain is not null && !IsSlug(subdomain))
        {
            throw new ArgumentException("Tenant subdomain is invalid.", nameof(domain));
        }

        string? customDomain = NormalizeOptional(domain.CustomDomain, 253, nameof(domain.CustomDomain))?
            .TrimEnd('.')
            .ToLowerInvariant();
        if (customDomain is not null && Uri.CheckHostName(customDomain) != UriHostNameType.Dns)
        {
            throw new ArgumentException("Tenant custom domain is invalid.", nameof(domain));
        }

        return new TenantDomainIntentRequest(subdomain, customDomain);
    }

    private static string NormalizeJson(string value, string parameterName)
    {
        string normalized = NormalizeRequired(value, 4096, parameterName);
        try
        {
            using JsonDocument document = JsonDocument.Parse(normalized);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                WriteCanonicalJson(writer, document.RootElement);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("Initial setting values must be valid JSON.", parameterName, exception);
        }
    }

    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var property in element.EnumerateObject().OrderBy(
                         property => property.Name,
                         StringComparer.Ordinal))
            {
                writer.WritePropertyName(property.Name);
                WriteCanonicalJson(writer, property.Value);
            }

            writer.WriteEndObject();
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var item in element.EnumerateArray())
            {
                WriteCanonicalJson(writer, item);
            }

            writer.WriteEndArray();
            return;
        }

        element.WriteTo(writer);
    }

    private static string NormalizeEmail(string value, string parameterName)
    {
        string normalized = NormalizeRequired(value, 320, parameterName).ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(normalized, out var address)
            || !string.Equals(address.Address, normalized, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A valid email address is required.", parameterName);
        }

        return normalized;
    }

    private static string? NormalizeHttpsUri(Uri? value, string parameterName)
    {
        if (value is null)
        {
            return null;
        }

        if (!value.IsAbsoluteUri
            || value.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(value.UserInfo)
            || value.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("An HTTPS URL without embedded credentials is required.", parameterName);
        }

        return value.AbsoluteUri;
    }

    private static string NormalizeRequired(string value, int maximumLength, string parameterName)
    {
        string? normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"A non-empty value of at most {maximumLength} characters is required.",
                parameterName);
        }

        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maximumLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"The value cannot exceed {maximumLength} characters.",
                parameterName);
        }

        return normalized;
    }

    private static void RequireUnique(
        IEnumerable<string> values,
        string description,
        string parameterName)
    {
        string[] materialized = values.ToArray();
        if (materialized.Distinct(StringComparer.Ordinal).Count() != materialized.Length)
        {
            throw new ArgumentException($"{description} cannot contain duplicates.", parameterName);
        }
    }

    private static bool IsExternalRequestIdCharacter(char value) =>
        char.IsAsciiLetterOrDigit(value) || value is '.' or '_' or ':' or '-';

    private static bool IsModuleKeyCharacter(char value) =>
        char.IsAsciiLetterOrDigit(value) || value is '.' or '_' or '-';

    private static bool IsSlug(string value)
    {
        if (value.Length == 0 || value[0] == '-' || value[^1] == '-')
        {
            return false;
        }

        bool previousWasHyphen = false;
        foreach (char character in value)
        {
            if (character == '-')
            {
                if (previousWasHyphen)
                {
                    return false;
                }

                previousWasHyphen = true;
                continue;
            }

            if (!char.IsAsciiLetterOrDigit(character) || char.IsAsciiLetterUpper(character))
            {
                return false;
            }

            previousWasHyphen = false;
        }

        return true;
    }

    private static bool TryParseStatus(
        string? value,
        out EventTenantProvisioningStatus status)
    {
        status = value switch
        {
            "Pending" => EventTenantProvisioningStatus.Pending,
            "Processing" => EventTenantProvisioningStatus.Processing,
            "Succeeded" => EventTenantProvisioningStatus.Succeeded,
            "Failed" => EventTenantProvisioningStatus.Failed,
            "Cancelled" => EventTenantProvisioningStatus.Cancelled,
            _ => default
        };
        return status != default;
    }

    private static bool HasOptionalText(string? value, int maximumLength) =>
        value is null || HasRequiredText(value, maximumLength);

    private static bool IsUtc(DateTimeOffset value) =>
        value != default && value.Offset == TimeSpan.Zero;

    private static bool IsUtcAfter(DateTimeOffset value, DateTimeOffset minimum) =>
        IsUtc(value) && value >= minimum;

    private static void RequireIdentifier(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A non-empty identifier is required.", parameterName);
        }
    }

    private static CommandResult<T> InvalidManagementResponse<T>(string message) =>
        Failed<T>(
            "event_management_response_invalid",
            ApplicationErrorCategory.Dependency,
            message);

    private static readonly string[] RequiredBaseCapabilities =
    [
        EventManagementCapabilityNames.InstanceRegistration,
        EventManagementCapabilityNames.InstanceRead,
        EventManagementCapabilityNames.InstanceHealthRead,
        EventManagementCapabilityNames.InstanceVersionRead,
        EventManagementCapabilityNames.InstanceUpgradePreflight,
        EventManagementCapabilityNames.InstanceUpgradePostflight,
        EventManagementCapabilityNames.DirectionalCredentials
    ];

    private static readonly string[] TenantProvisioningCapabilities =
    [
        EventManagementCapabilityNames.TenantProvision,
        EventManagementCapabilityNames.TenantProvisionStatus,
        EventManagementCapabilityNames.TenantProvisionCancel
    ];

    private async Task<CommandResult<TResult>> ExecuteAsync<TResult>(
        ManagedEventInstance instance,
        EventMachineCredential credential,
        Func<Uri, string, CancellationToken, Task<CommandResult<TResult>>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(credential);
        if (instance.ManagementEndpoint is null)
        {
            return Failed<TResult>(
                "event_management_endpoint_unavailable",
                ApplicationErrorCategory.Conflict,
                "The Event management endpoint is unavailable.");
        }

        try
        {
            return await credentialStore.UseAsync(
                credential.Reference,
                async (secret, callbackCancellationToken) =>
                {
                    var apiKey = $"{credential.KeyId}.{new string(secret.Span)}";
                    return await operation(
                        instance.ManagementEndpoint,
                        apiKey,
                        callbackCancellationToken);
                },
                cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed<TResult>(
                "event_management_timeout",
                ApplicationErrorCategory.Dependency,
                "The Event management endpoint timed out.");
        }
        catch (Exception exception) when (IsDependencyFailure(exception))
        {
            return Failed<TResult>(
                "event_management_unavailable",
                ApplicationErrorCategory.Dependency,
                "The Event management endpoint or credential is unavailable.");
        }
    }

    private Task<CommandResult<T>> GetAsync<T>(
        Uri endpoint,
        string apiKey,
        CancellationToken cancellationToken) =>
        SendAsync<T>(new HttpRequestMessage(HttpMethod.Get, endpoint), apiKey, cancellationToken);

    private Task<CommandResult<TResponse>> PostAsync<TRequest, TResponse>(
        Uri endpoint,
        TRequest body,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(body, options: SerializerOptions)
        };
        return SendAsync<TResponse>(request, apiKey, cancellationToken);
    }

    private Task<CommandResult<TResponse>> PostAsync<TResponse>(
        Uri endpoint,
        string apiKey,
        CancellationToken cancellationToken) =>
        SendAsync<TResponse>(
            new HttpRequestMessage(HttpMethod.Post, endpoint),
            apiKey,
            cancellationToken);

    private async Task<CommandResult<T>> SendAsync<T>(
        HttpRequestMessage request,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using (request)
        {
            request.Headers.TryAddWithoutValidation(ApiKeyHeader, apiKey);
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            request.Headers.Remove(ApiKeyHeader);
            if (!response.IsSuccessStatusCode)
            {
                var category = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? ApplicationErrorCategory.Authentication
                    : ApplicationErrorCategory.Dependency;
                return Failed<T>(
                    "event_management_request_rejected",
                    category,
                    "The Event management endpoint rejected the request.");
            }

            await response.Content.LoadIntoBufferAsync(MaximumResponseBytes, cancellationToken);
            var value = await response.Content.ReadFromJsonAsync<T>(
                SerializerOptions,
                cancellationToken);
            return value is null
                ? Failed<T>(
                    "event_management_response_invalid",
                    ApplicationErrorCategory.Dependency,
                    "The Event management endpoint returned an invalid response.")
                : CommandResult<T>.Succeeded(value);
        }
    }

    private static string NormalizeVersion(
        string value,
        int maximumLength,
        string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"{parameterName} cannot exceed {maximumLength} characters.",
                parameterName);
        }

        return normalized;
    }

    private static bool HasRequiredUpgradeEvidence(
        Guid? managedInstanceId,
        Guid? eventInstanceId,
        EventDeploymentMode deploymentMode,
        string? currentEventVersion,
        string? currentManagementApiVersion,
        string? registrationState,
        string? healthStatus,
        bool succeeded,
        IReadOnlyList<UpgradeBlockerResponse?>? blockers,
        DateTime observedAt) =>
        managedInstanceId is not null
        && eventInstanceId is not null
        && Enum.IsDefined(deploymentMode)
        && HasRequiredText(currentEventVersion, MaximumEventVersionLength)
        && HasRequiredText(currentManagementApiVersion, MaximumManagementApiVersionLength)
        && HasRequiredText(registrationState)
        && IsKnownHealthStatus(healthStatus)
        && observedAt != default
        && blockers is not null
        && blockers.All(blocker =>
            blocker is not null
            && HasRequiredText(blocker.Code)
            && HasRequiredText(blocker.Message))
        && succeeded == (blockers.Count == 0);

    private static bool IsKnownHealthStatus(string? value) =>
        value is "Healthy" or "Degraded" or "Unhealthy";

    private static bool HasRequiredText(string? value, int maximumLength = int.MaxValue) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= maximumLength
        && string.Equals(value, value.Trim(), StringComparison.Ordinal);

    private static bool HasExpectedIdentity(
        ManagedEventInstance instance,
        Guid? managedInstanceId,
        Guid? eventInstanceId) =>
        managedInstanceId is { } observedManagedInstanceId
        && eventInstanceId is { } observedEventInstanceId
        && observedManagedInstanceId == instance.Id
        && observedEventInstanceId == instance.EventInstanceId;

    private static CommandResult<T> IdentityMismatch<T>() =>
        Failed<T>(
            "event_management_identity_mismatch",
            ApplicationErrorCategory.Dependency,
            "The Event management response belongs to a different managed instance.");

    private static CommandResult<T> InvalidUpgradeResponse<T>() =>
        Failed<T>(
            "event_management_response_invalid",
            ApplicationErrorCategory.Dependency,
            "The Event management endpoint returned incomplete or inconsistent upgrade evidence.");

    private static InstanceHealthState HealthState(string value) =>
        value switch
        {
            "Healthy" => InstanceHealthState.Healthy,
            "Degraded" => InstanceHealthState.Degraded,
            "Unhealthy" => InstanceHealthState.Unavailable,
            _ => InstanceHealthState.Unknown
        };

    private static bool IsDependencyFailure(Exception exception) =>
        exception is HttpRequestException
            or IOException
            or JsonException
            or KeyNotFoundException
            or CryptographicException
            or UnauthorizedAccessException;

    private static CommandResult<T> Failed<T>(
        string code,
        ApplicationErrorCategory category,
        string message) =>
        CommandResult<T>.Failed(new ApplicationError(code, category, message));

    private sealed record ManagedInstanceResponse(
        Guid ManagedInstanceId,
        Guid EventInstanceId,
        EventDeploymentMode DeploymentMode,
        string EventVersion,
        string ManagementApiVersion,
        string RegistrationState,
        DateTime? RegisteredAt,
        DateTime EventToControlPlaneCredentialExpiresAt,
        DateTime ControlPlaneToEventCredentialExpiresAt);

    private sealed record ManagementVersionResponse(
        string EventVersion,
        string ManagementApiVersion);

    private sealed record ManagementHealthResponse(string Status, DateTime ObservedAt);

    private sealed record UpgradePreflightRequest(
        string TargetEventVersion,
        string TargetManagementApiVersion);

    private sealed record UpgradePostflightRequest(
        string ExpectedEventVersion,
        string ExpectedManagementApiVersion);

    private sealed record UpgradeBlockerResponse(string? Code, string? Message);

    private sealed record UpgradePreflightResponse(
        Guid? ManagedInstanceId,
        Guid? EventInstanceId,
        EventDeploymentMode DeploymentMode,
        string? CurrentEventVersion,
        string? TargetEventVersion,
        string? CurrentManagementApiVersion,
        string? TargetManagementApiVersion,
        string? RegistrationState,
        string? HealthStatus,
        bool Ready,
        IReadOnlyList<UpgradeBlockerResponse?>? Blockers,
        DateTime ObservedAt);

    private sealed record UpgradePostflightResponse(
        Guid? ManagedInstanceId,
        Guid? EventInstanceId,
        EventDeploymentMode DeploymentMode,
        string? CurrentEventVersion,
        string? ExpectedEventVersion,
        string? CurrentManagementApiVersion,
        string? ExpectedManagementApiVersion,
        string? RegistrationState,
        string? HealthStatus,
        bool Verified,
        IReadOnlyList<UpgradeBlockerResponse?>? Blockers,
        DateTime ObservedAt);

    private sealed record ManagementCapabilitiesResponse(
        bool ManagedModeEnabled,
        string? ManagementApiVersion,
        string? EventVersion,
        EventDeploymentMode DeploymentMode,
        Guid? EventInstanceId,
        string? RegistrationState,
        IReadOnlyList<string?>? Capabilities,
        TenantProvisioningCapacityResponse? TenantProvisioningCapacity);

    private sealed record TenantProvisioningCapacityResponse(
        int MaximumTenants,
        int ActiveTenants,
        int ReservedOperations,
        int AvailableSlots,
        bool ProvisioningAvailable,
        string? BlockerCode);

    private sealed record TenantProvisioningBlockerResponse(string? Code, string? Message);

    private sealed record TenantPlanResponse(
        string? Key,
        Guid VersionId,
        IReadOnlyList<TenantQuotaResponse?>? Quotas);

    private sealed record TenantQuotaResponse(string? Key, long Limit);

    private sealed record TenantDomainIntentResponse(string? Subdomain, string? CustomDomain);

    private sealed record TenantBrandingIntentResponse(
        string? DisplayName,
        string? LogoUrl,
        string? FaviconUrl,
        string? CustomCssUrl);

    private sealed record TenantResolvedSettingResponse(
        string? Key,
        string? JsonValue,
        bool IsLocked);

    private sealed record TenantProvisioningPreflightResponse(
        int SchemaVersion,
        string? ManagementApiVersion,
        string? EventVersion,
        Guid ManagedInstanceId,
        Guid? EventInstanceId,
        string? RegistrationState,
        EventDeploymentMode DeploymentMode,
        string? NormalizedRequestHash,
        string? TenantSlug,
        bool Ready,
        bool RequiresSchedulingRevalidation,
        IReadOnlyList<TenantProvisioningBlockerResponse?>? Blockers,
        TenantProvisioningCapacityResponse? Capacity,
        TenantPlanResponse? ResolvedPlan,
        IReadOnlyList<string?>? AcceptedModules,
        TenantDomainIntentResponse? AcceptedDomain,
        TenantBrandingIntentResponse? AcceptedBranding,
        IReadOnlyList<TenantResolvedSettingResponse?>? AcceptedSettings,
        string? CorrelationId,
        DateTimeOffset AssessedAt);

    private sealed record TenantProvisioningRequest(
        int SchemaVersion,
        string ExternalRequestId,
        string ExternalCustomerReference,
        string TenantName,
        string TenantSlug,
        TenantAdministratorRequest Administrator,
        TenantPlanRequest Plan,
        IReadOnlyList<string> ApprovedModules,
        TenantDomainIntentRequest? Domain,
        TenantBrandingIntentRequest? Branding,
        IReadOnlyList<TenantInitialSettingRequest> InitialSettings,
        TenantProvisioningCallbackRequest? Callback);

    private sealed record TenantAdministratorRequest(
        TenantExternalIdentityRequest? ExternalIdentity,
        TenantAdministratorInvitationRequest? Invitation);

    private sealed record TenantExternalIdentityRequest(
        string IdentityProvider,
        string Subject,
        string Email,
        string FirstName,
        string LastName,
        string? DisplayName,
        bool EmailVerified);

    private sealed record TenantAdministratorInvitationRequest(
        string Email,
        string FirstName,
        string LastName,
        string? DisplayName);

    private sealed record TenantPlanRequest(
        string Key,
        Guid VersionId,
        IReadOnlyList<TenantQuotaRequest> Quotas);

    private sealed record TenantQuotaRequest(string Key, long Limit);

    private sealed record TenantDomainIntentRequest(string? Subdomain, string? CustomDomain);

    private sealed record TenantBrandingIntentRequest(
        string? DisplayName,
        string? LogoUrl,
        string? FaviconUrl,
        string? CustomCssUrl);

    private sealed record TenantInitialSettingRequest(string Key, string JsonValue);

    private sealed record TenantProvisioningCallbackRequest(
        string? CorrelationId,
        string? CallbackReference);

    private sealed record TenantProvisioningOperationResponse(
        Guid OperationId,
        string? ExternalRequestId,
        string? ExternalCustomerReference,
        string? TenantSlug,
        string? Status,
        Guid? TenantId,
        Guid? TenantAdministratorUserId,
        string? FailureCode,
        string? CorrelationId,
        bool CanCancel,
        DateTimeOffset CreatedAt,
        DateTimeOffset? StartedAt,
        DateTimeOffset? CompletedAt,
        DateTimeOffset? FailedAt,
        DateTimeOffset? CancelledAt);
}
