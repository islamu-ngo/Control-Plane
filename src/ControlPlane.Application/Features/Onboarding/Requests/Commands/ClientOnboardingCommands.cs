// ABOUTME: Defines preview, create, approve, execute, cancel, and retry onboarding mutation requests.
// ABOUTME: Preserves partner-machine authorization facts, MediatR responses, and idempotency inputs.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Infrastructure;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Onboarding;
using ControlPlane.Domain.Operations;
using MediatR;

namespace ControlPlane.Application.Features.Onboarding;
public sealed record PreviewClientOnboardingCommand(
    ClientOnboardingRequestInput? Request,
    string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingPreviewView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record CreateClientOnboardingCommand(
    ClientOnboardingRequestInput? Request,
    string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}


public sealed record ApproveClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record ExecuteClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record CancelClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCancel;
}

public sealed record RetryClientOnboardingCommand(Guid OnboardingOrderId, string IdempotencyKey)
    : IRequest<CommandResult<ClientOnboardingOrderView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

