// ABOUTME: Defines onboarding order, timeline, and provisioning-operation query requests.
// ABOUTME: Preserves partner-machine authorization facts and existing MediatR response contracts.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;
public sealed record GetClientOnboardingOrderQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record GetClientOnboardingEventsQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingEventCollectionView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

public sealed record GetClientOnboardingOperationQuery(Guid OnboardingOrderId)
    : IRequest<CommandResult<ClientOnboardingOperationView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingRead;
}

