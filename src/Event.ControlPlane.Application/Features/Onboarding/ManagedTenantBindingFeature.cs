// ABOUTME: Reads partner-owned references to Event-managed tenant outcomes without tenant business data.
// ABOUTME: Projects the registered Event entry point while leaving all tenant administration inside Event.

using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Onboarding;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;

public sealed record ManagedTenantBindingView(
    Guid Id,
    Guid CustomerAccountId,
    Guid ManagedEventInstanceId,
    Guid EventTenantId,
    string TenantSlug,
    Guid ProvisioningOperationId,
    Guid OnboardingOrderId,
    ManagedTenantBindingStatus Status,
    Uri InstanceAdministrationEntryUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastObservedAt,
    string CorrelationId);

public sealed record GetManagedTenantBindingQuery(Guid BindingId)
    : IRequest<CommandResult<ManagedTenantBindingView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed class GetManagedTenantBindingQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    IManagedTenantBindingRepository bindings,
    IManagedEventInstanceRepository managedInstances,
    IProvisioningOperationRepository operations,
    ICurrentActor currentActor,
    IRequestContext requestContext)
    : IRequestHandler<GetManagedTenantBindingQuery, CommandResult<ManagedTenantBindingView>>
{
    public async Task<CommandResult<ManagedTenantBindingView>> Handle(
        GetManagedTenantBindingQuery request,
        CancellationToken cancellationToken)
    {
        if (request.BindingId.Version != 7)
        {
            return Failed("managed_tenant_binding_not_found", "The managed tenant binding was not found.");
        }

        var partner = currentActor.PartnerAccountId is { Version: 7 } partnerId
            ? await partnerAccounts.GetByIdAsync(partnerId, cancellationToken)
            : null;
        var binding = partner?.Status == AccountStatus.Active
            ? await bindings.GetAsync(partner.Id, request.BindingId, cancellationToken)
            : null;
        var instance = binding is null
            ? null
            : await managedInstances.GetByIdAsync(binding.ManagedEventInstanceId, cancellationToken);
        var operation = binding is null
            ? null
            : await operations.GetByIdAsync(binding.ProvisioningOperationId, cancellationToken);
        if (binding is null
            || instance is null
            || operation?.ClientOnboardingOrderId is not { } orderId)
        {
            return Failed("managed_tenant_binding_not_found", "The managed tenant binding was not found.");
        }

        return CommandResult<ManagedTenantBindingView>.Succeeded(new(
            binding.Id,
            binding.CustomerAccountId,
            binding.ManagedEventInstanceId,
            binding.EventTenantId,
            binding.TenantSlug,
            binding.ProvisioningOperationId,
            orderId,
            binding.Status,
            instance.PublicEndpoint,
            binding.CreatedAt,
            binding.LastObservedAt,
            requestContext.CorrelationId));
    }

    private static CommandResult<ManagedTenantBindingView> Failed(string code, string message) =>
        CommandResult<ManagedTenantBindingView>.Failed(new ApplicationError(
            code,
            ApplicationErrorCategory.NotFound,
            message));
}
